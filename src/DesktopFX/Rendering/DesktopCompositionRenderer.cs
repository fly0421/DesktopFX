using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Numerics;
using System.Runtime.InteropServices;
using DesktopFX.Engine;
using DesktopFX.Interop;
using DesktopFX.Models;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace DesktopFX.Rendering;

/// <summary>
/// Windows 11 24H2+ "raised desktop" 下的桌面层渲染器。
/// 用 DirectComposition 表面绘制,窗口挂在 Progman 下、图标层 DefView 之后、壁纸 WorkerW 之前。
///
/// 渲染分两层 + GPU 薄雾:
///  - 清晰层:非柔光(非 Glow)粒子,按物理分辨率绘制,保持原始锐度;
///  - 柔光层:Glow 粒子(轨迹、散景等),按 0.4 分辨率绘制后由 GPU 线性放大;
///  - 薄雾:内置雾贴图直接作为 DirectComposition 子视觉提交,GPU 原分辨率线性采样合成,
///    每帧只更新位置/透明度,没有 CPU 像素绘制,画面最顺滑。
/// </summary>
public sealed unsafe class DesktopCompositionRenderer : IDisposable
{
    private const int GWL_STYLE = -16;
    private const int WS_CHILD = 0x40000000;
    private const int WS_VISIBLE = 0x10000000;
    private const int WS_POPUP = unchecked((int)0x80000000);
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    private const double SoftScale = 0.4;

    private sealed class RenderTarget : IDisposable
    {
        public int Width;
        public int Height;
        public double ResolutionScale;
        public IntPtr Buffer;
        public ID3D11Texture2D? Upload;
        public IDCompositionVirtualSurface? Surface;

        public void Dispose()
        {
            try { Upload?.Dispose(); } catch { }
            try { Surface?.Dispose(); } catch { }

            Upload = null;
            Surface = null;

            if (Buffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(Buffer);
                Buffer = IntPtr.Zero;
            }
        }
    }

    private IntPtr _hwnd;
    private readonly IntPtr _progman;
    private readonly IntPtr _shellView;
    private readonly IntPtr _worker;

    private int _pixelWidth;
    private int _pixelHeight;
    private double _scale = 1.0;
    private bool _visible = true;
    private bool _disposed;

    private ID3D11Device? _d3dDevice;
    private ID3D11DeviceContext? _d3dContext;
    private IDXGIDevice? _dxgiDevice;
    private IDCompositionDevice? _compositionDevice;
    private IDCompositionTarget? _compositionTarget;
    private IDCompositionVisual? _rootVisual;
    private IDCompositionVisual? _sharpVisual;
    private IDCompositionVisual? _softVisual;
    private IDCompositionVisual? _fogRootVisual;

    private RenderTarget? _sharpTarget;
    private RenderTarget? _softTarget;
    private bool _sharpEmpty = true;
    private bool _softEmpty = true;

    private readonly List<IDCompositionVisual3> _mistVisualPool = new();
    private readonly List<SpriteData?> _mistVisualSprite = new();
    private readonly Dictionary<SpriteData, IDCompositionVirtualSurface> _mistSurfaceCache = new();
    private int _mistVisibleCount;
    private bool _mistWasActive;

    public IntPtr Handle => _hwnd;

    public bool Attached =>
        _hwnd != IntPtr.Zero &&
        _progman != IntPtr.Zero &&
        NativeMethods.IsWindow(_hwnd) &&
        NativeMethods.IsWindow(_progman) &&
        NativeMethods.GetParent(_hwnd) == _progman;

    /// <summary>画布宽度(DIP)</summary>
    public double WidthDip => _pixelWidth / _scale;

    /// <summary>画布高度(DIP)</summary>
    public double HeightDip => _pixelHeight / _scale;

    public DesktopCompositionRenderer()
    {
        _progman = NativeMethods.FindWindow("Progman", null);
        if (_progman == IntPtr.Zero) throw new InvalidOperationException("找不到 Progman 窗口。");

        _shellView = NativeMethods.FindWindowEx(_progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        _worker = NativeMethods.FindWindowEx(_progman, IntPtr.Zero, "WorkerW", null);

        if (!NativeMethods.GetClientRect(_progman, out RECT rect))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "读取桌面尺寸失败。");

        _pixelWidth = Math.Max(1, rect.Width);
        _pixelHeight = Math.Max(1, rect.Height);

        _hwnd = NativeMethods.CreateWindowEx(
            WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW,
            "STATIC", string.Empty, WS_POPUP | WS_VISIBLE,
            0, 0, _pixelWidth, _pixelHeight,
            IntPtr.Zero, IntPtr.Zero, NativeMethods.GetModuleHandle(null), IntPtr.Zero);

        if (_hwnd == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "创建桌面层窗口失败。");

        NativeMethods.SetLayeredWindowAttributes(_hwnd, 0, 255, NativeMethods.LWA_ALPHA);

        uint dpi = NativeMethods.GetDpiForWindow(_hwnd);
        _scale = dpi > 0 ? dpi / 96.0 : 1.0;

        InitializeComposition();
        AttachToDesktop();
    }

    private void InitializeComposition()
    {
        var result = D3D11.D3D11CreateDevice(
            null,
            DriverType.Hardware,
            DeviceCreationFlags.BgraSupport,
            featureLevels: [],
            out ID3D11Device device,
            out _,
            out ID3D11DeviceContext context);
        result.CheckError();

        _d3dDevice = device;
        _d3dContext = context;
        _dxgiDevice = device.QueryInterface<IDXGIDevice>();

        _compositionDevice = DComp.DCompositionCreateDevice3<IDCompositionDevice>(device);
        _compositionDevice.CreateTargetForHwnd(_hwnd, true, out IDCompositionTarget target);
        _compositionTarget = target;

        _rootVisual = _compositionDevice.CreateVisual();
        _compositionTarget.SetRoot(_rootVisual);

        _sharpTarget = CreateTarget(1.0);
        _softTarget = CreateTarget(SoftScale);

        _sharpVisual = _compositionDevice.CreateVisual();
        _sharpVisual.SetContent(_sharpTarget.Surface);
        _rootVisual.AddVisual(_sharpVisual, true, null);

        _fogRootVisual = _compositionDevice.CreateVisual();
        _rootVisual.AddVisual(_fogRootVisual, true, null);

        _softVisual = _compositionDevice.CreateVisual();
        _softVisual.SetContent(_softTarget.Surface);
        _softVisual.SetBitmapInterpolationMode(BitmapInterpolationMode.Linear);
        _softVisual.SetTransform(Matrix3x2.CreateScale((float)(1.0 / SoftScale)));
        _rootVisual.AddVisual(_softVisual, true, null);

        _compositionDevice.Commit();
    }

    private RenderTarget CreateTarget(double resolutionScale)
    {
        int width = Math.Max(1, (int)Math.Round(_pixelWidth * resolutionScale));
        int height = Math.Max(1, (int)Math.Round(_pixelHeight * resolutionScale));

        var description = new Texture2DDescription
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Default,
            BindFlags = BindFlags.None,
            CPUAccessFlags = CpuAccessFlags.None,
            MiscFlags = ResourceOptionFlags.None,
        };

        var target = new RenderTarget
        {
            Width = width,
            Height = height,
            ResolutionScale = resolutionScale,
            Upload = _d3dDevice!.CreateTexture2D(description),
            Surface = _compositionDevice!.CreateVirtualSurface(
                (uint)width,
                (uint)height,
                Format.B8G8R8A8_UNorm,
                Vortice.DXGI.AlphaMode.Premultiplied),
        };

        target.Buffer = Marshal.AllocHGlobal((IntPtr)((long)width * height * 4));
        new Span<uint>((void*)target.Buffer, width * height).Clear();
        return target;
    }

    private void AttachToDesktop()
    {
        NativeMethods.SetParent(_hwnd, _progman);

        int style = NativeMethods.GetWindowLong(_hwnd, GWL_STYLE);
        style &= ~WS_POPUP;
        style |= WS_CHILD | WS_VISIBLE;
        NativeMethods.SetWindowLong(_hwnd, GWL_STYLE, style);

        NativeMethods.SetWindowPos(
            _hwnd, _shellView, 0, 0, _pixelWidth, _pixelHeight,
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);

        if (_worker != IntPtr.Zero)
        {
            NativeMethods.SetWindowPos(
                _worker, NativeMethods.HWND_BOTTOM, 0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
        }
    }

    public void Render(IReadOnlyList<EffectLayer> layers)
    {
        if (_disposed || !_visible ||
            _d3dContext == null || _compositionDevice == null ||
            _sharpTarget == null || _softTarget == null || _fogRootVisual == null)
        {
            return;
        }

        // 某一层没有对应粒子时跳过整层(必须在其由有变空时再清一次)
        bool sharpHas = HasShapes(layers, GlowFilter.Exclude);
        bool softHas = HasShapes(layers, GlowFilter.Only);
        bool rendered = false;

        if (sharpHas || !_sharpEmpty)
        {
            RenderPass(_sharpTarget, layers, GlowFilter.Exclude);
            _sharpEmpty = !sharpHas;
            rendered = true;
        }

        if (softHas || !_softEmpty)
        {
            RenderPass(_softTarget, layers, GlowFilter.Only);
            _softEmpty = !softHas;
            rendered = true;
        }

        bool mistChanged = UpdateMistVisuals(layers);

        if (rendered || mistChanged)
        {
            _compositionDevice.Commit();
            // 不每帧等待合成器完成:该等待会把帧率锁死在显示器刷新率,
            // 并在 120 帧下引入约 12ms 的阻塞。合成器会自行按垂直同步呈现。
        }
    }

    /// <summary>
    /// 把内置薄雾粒子同步为 DirectComposition 子视觉:每个雾团复用一个带雾贴图的虚拟表面,
    /// 每帧只更新变换矩阵与不透明度,由 GPU 按屏幕原生分辨率做线性过滤合成。
    /// </summary>
    private bool UpdateMistVisuals(IReadOnlyList<EffectLayer> layers)
    {
        if (_compositionDevice == null || _fogRootVisual == null) return false;

        int used = 0;
        for (int li = 0; li < layers.Count; li++)
        {
            EffectLayer layer = layers[li];
            double scale = layer.Scale;
            double sizeScale = Math.Max(0.1, layer.Settings.SizeScale);
            double layerOpacity = Math.Clamp(layer.Settings.Opacity * layer.OpacityMultiplier, 0.0, 1.0);
            IReadOnlyList<Particle> particles = layer.Engine.Particles;

            for (int i = 0; i < particles.Count; i++)
            {
                Particle p = particles[i];
                if (p.Shape != ShapeKind.SpriteSoft) continue;

                SpriteData? sprite = p.Sprite;
                if (sprite == null || sprite.Width <= 0 || sprite.Height <= 0) continue;

                double alpha = Math.Clamp(p.Alpha * layerOpacity, 0.0, 1.0);
                if (alpha <= 0.004) continue;

                // 与 PixelPainter.DrawSprite 一致:Size 是较长边的半长
                double maxSize = 2.0 * p.Size * sizeScale * scale;
                double aspect = sprite.Width / (double)sprite.Height;
                double drawWidth = aspect >= 1.0 ? maxSize : maxSize * aspect;
                double drawHeight = aspect >= 1.0 ? maxSize / aspect : maxSize;
                if (drawWidth < 1.0 || drawHeight < 1.0) continue;

                double cx = p.X * scale + layer.OffsetX;
                double cy = p.Y * scale + layer.OffsetY;

                IDCompositionVisual3 visual = EnsureMistVisual(used);
                if (!ReferenceEquals(_mistVisualSprite[used], sprite))
                {
                    try
                    {
                        visual.SetContent(GetMistSurface(sprite));
                        _mistVisualSprite[used] = sprite;
                    }
                    catch (Exception ex)
                    {
                        DesktopFX.Services.Log.Write(ex);
                        _mistVisualSprite[used] = sprite;
                        continue;
                    }
                }

                float sx = (float)(drawWidth / sprite.Width);
                float sy = (float)(drawHeight / sprite.Height);
                Matrix3x2 transform =
                    Matrix3x2.CreateTranslation((float)(-sprite.Width * p.PivotX), (float)(-sprite.Height * p.PivotY))
                    * Matrix3x2.CreateScale(sx, sy)
                    * Matrix3x2.CreateRotation((float)p.Rotation)
                    * Matrix3x2.CreateTranslation((float)cx, (float)cy);
                visual.SetTransform(transform);
                visual.SetOpacity((float)alpha);
                used++;
            }
        }

        bool changed = used > 0;
        if (used < _mistVisibleCount)
        {
            for (int i = used; i < _mistVisibleCount; i++)
            {
                _mistVisualPool[i].SetOpacity(0f);
            }
            changed = true;
        }
        else if (used > _mistVisibleCount)
        {
            changed = true;
        }
        _mistVisibleCount = used;

        if (_mistWasActive && used == 0) changed = true;
        _mistWasActive = used > 0;
        return changed;
    }

    private IDCompositionVisual3 EnsureMistVisual(int index)
    {
        while (_mistVisualPool.Count <= index)
        {
            IDCompositionVisual baseVisual = _compositionDevice!.CreateVisual();
            IDCompositionVisual3 visual = baseVisual.QueryInterface<IDCompositionVisual3>();
            visual.SetBitmapInterpolationMode(BitmapInterpolationMode.Linear);
            _fogRootVisual!.AddVisual(visual, false, null);
            _mistVisualPool.Add(visual);
            _mistVisualSprite.Add(null);
            baseVisual.Dispose();
        }

        return _mistVisualPool[index];
    }

    private IDCompositionVirtualSurface GetMistSurface(SpriteData sprite)
    {
        if (_mistSurfaceCache.TryGetValue(sprite, out IDCompositionVirtualSurface? existing))
        {
            return existing;
        }

        int width = sprite.Width;
        int height = sprite.Height;
        IDCompositionVirtualSurface surface = _compositionDevice!.CreateVirtualSurface(
            (uint)width,
            (uint)height,
            Format.B8G8R8A8_UNorm,
            Vortice.DXGI.AlphaMode.Premultiplied);

        try
        {
            var description = new Texture2DDescription
            {
                Width = (uint)width,
                Height = (uint)height,
                MipLevels = 1,
                ArraySize = 1,
                Format = Format.B8G8R8A8_UNorm,
                SampleDescription = new SampleDescription(1, 0),
                Usage = ResourceUsage.Default,
                BindFlags = BindFlags.None,
                CPUAccessFlags = CpuAccessFlags.None,
                MiscFlags = ResourceOptionFlags.None,
            };
            using ID3D11Texture2D upload = _d3dDevice!.CreateTexture2D(description);

            uint[] pixels = sprite.Pixels;
            fixed (uint* ptr = pixels)
            {
                _d3dContext!.UpdateSubresource(
                    new ReadOnlySpan<uint>(ptr, width * height),
                    upload,
                    0,
                    (uint)(width * 4),
                    0,
                    null);
            }

            using (IDXGISurface dxgiSurface = surface.BeginDraw<IDXGISurface>(null, out Int2 updateOffset))
            using (ID3D11Texture2D targetTexture = dxgiSurface.QueryInterface<ID3D11Texture2D>())
            {
                _d3dContext!.CopySubresourceRegion(
                    targetTexture,
                    0,
                    (uint)updateOffset.X,
                    (uint)updateOffset.Y,
                    0,
                    upload,
                    0,
                    null);
            }

            surface.EndDraw();
            _mistSurfaceCache[sprite] = surface;
            return surface;
        }
        catch
        {
            surface.Dispose();
            throw;
        }
    }

    private static bool HasShapes(IReadOnlyList<EffectLayer> layers, GlowFilter filter)
    {
        for (int i = 0; i < layers.Count; i++)
        {
            EffectLayer layer = layers[i];

            for (int j = 0; j < layer.Engine.Particles.Count; j++)
            {
                if (PixelPainter.IncludeShape(layer.Engine.Particles[j].Shape, filter)) return true;
            }

            for (int j = 0; j < layer.Engine.Trails.Count; j++)
            {
                if (PixelPainter.IncludeShape(layer.Engine.Trails[j].Shape, filter)) return true;
            }

            if (layer.Engine.Pet is Particle pet && PixelPainter.IncludeShape(pet.Shape, filter))
            {
                return true;
            }
        }

        return false;
    }

    private void RenderPass(RenderTarget target, IReadOnlyList<EffectLayer> layers, GlowFilter filter)
    {
        if (target.Surface == null || target.Upload == null || target.Buffer == IntPtr.Zero) return;

        int width = target.Width;
        int height = target.Height;
        double resolutionScale = target.ResolutionScale;

        new Span<uint>((void*)target.Buffer, width * height).Clear();

        for (int i = 0; i < layers.Count; i++)
        {
            EffectLayer layer = layers[i];
            PixelPainter.Draw(
                (uint*)target.Buffer,
                width,
                height,
                width,
                layer.Scale * resolutionScale,
                layer.Settings.SizeScale,
                layer.Settings.Opacity,
                layer.Engine.Particles,
                layer.Engine.Trails,
                layer.Engine.Pet,
                layer.OffsetX * resolutionScale,
                layer.OffsetY * resolutionScale,
                filter,
                layer.Engine.Texts,
                layer.TintR,
                layer.TintG,
                layer.TintB,
                layer.OpacityMultiplier);
        }

        _d3dContext!.UpdateSubresource(
            new ReadOnlySpan<uint>((void*)target.Buffer, width * height),
            target.Upload,
            0,
            (uint)(width * 4),
            0,
            null);

        using (IDXGISurface dxgiSurface = target.Surface.BeginDraw<IDXGISurface>(null, out Int2 updateOffset))
        using (ID3D11Texture2D targetTexture = dxgiSurface.QueryInterface<ID3D11Texture2D>())
        {
            _d3dContext.CopySubresourceRegion(
                targetTexture,
                0,
                (uint)updateOffset.X,
                (uint)updateOffset.Y,
                0,
                target.Upload,
                0,
                null);
        }

        target.Surface.EndDraw();
    }

    public CursorInfo ReadCursor()
    {
        if (_hwnd == IntPtr.Zero) return default;

        if (!NativeMethods.GetCursorPos(out POINT point)) return default;
        if (!NativeMethods.GetWindowRect(_hwnd, out RECT rect)) return default;

        return new CursorInfo(
            Valid: true,
            X: (point.X - rect.Left) / _scale,
            Y: (point.Y - rect.Top) / _scale);
    }

    public void SetVisible(bool visible)
    {
        _visible = visible;
        if (_hwnd == IntPtr.Zero) return;

        NativeMethods.ShowWindow(
            _hwnd,
            visible ? NativeMethods.SW_SHOWNOACTIVATE : NativeMethods.SW_HIDE);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try
        {
            _compositionDevice?.WaitForCommitCompletion();
        }
        catch
        {
            // 忽略
        }

        if (_hwnd != IntPtr.Zero)
        {
            try
            {
                NativeMethods.DestroyWindow(_hwnd);
            }
            catch
            {
                // 忽略
            }

            _hwnd = IntPtr.Zero;
        }

        for (int i = 0; i < _mistVisualPool.Count; i++)
        {
            DisposeQuietly(_mistVisualPool[i]);
        }
        _mistVisualPool.Clear();
        _mistVisualSprite.Clear();
        foreach (IDCompositionVirtualSurface surface in _mistSurfaceCache.Values)
        {
            DisposeQuietly(surface);
        }
        _mistSurfaceCache.Clear();
        _mistVisibleCount = 0;

        _sharpTarget?.Dispose();
        _softTarget?.Dispose();
        _sharpTarget = null;
        _softTarget = null;

        DisposeQuietly(_sharpVisual);
        DisposeQuietly(_softVisual);
        DisposeQuietly(_fogRootVisual);
        DisposeQuietly(_rootVisual);
        DisposeQuietly(_compositionTarget);
        DisposeQuietly(_compositionDevice);
        DisposeQuietly(_dxgiDevice);
        DisposeQuietly(_d3dContext);
        DisposeQuietly(_d3dDevice);

        _sharpVisual = null;
        _softVisual = null;
        _fogRootVisual = null;
        _rootVisual = null;
        _compositionTarget = null;
        _compositionDevice = null;
        _dxgiDevice = null;
        _d3dContext = null;
        _d3dDevice = null;
    }

    private static void DisposeQuietly(IDisposable? disposable)
    {
        try
        {
            disposable?.Dispose();
        }
        catch
        {
            // 忽略
        }
    }
}
