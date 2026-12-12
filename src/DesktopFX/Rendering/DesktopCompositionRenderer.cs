using System;
using System.Collections.Generic;
using System.ComponentModel;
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

    private IntPtr _hwnd;
    private readonly IntPtr _progman;
    private readonly IntPtr _shellView;
    private readonly IntPtr _worker;

    private int _pixelWidth;
    private int _pixelHeight;
    private double _scale = 1.0;
    private IntPtr _buffer;
    private bool _visible = true;
    private bool _disposed;

    private ID3D11Device? _d3dDevice;
    private ID3D11DeviceContext? _d3dContext;
    private IDXGIDevice? _dxgiDevice;
    private ID3D11Texture2D? _uploadTexture;
    private IDCompositionDevice? _compositionDevice;
    private IDCompositionTarget? _compositionTarget;
    private IDCompositionVisual? _visual;
    private IDCompositionVirtualSurface? _surface;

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

        InitializeComposition();
        AttachToDesktop();
        InitializeDrawing();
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

        _visual = _compositionDevice.CreateVisual();
        _surface = _compositionDevice.CreateVirtualSurface(
            (uint)_pixelWidth,
            (uint)_pixelHeight,
            Format.B8G8R8A8_UNorm,
            Vortice.DXGI.AlphaMode.Premultiplied);

        _visual.SetContent(_surface);
        _compositionTarget.SetRoot(_visual);
        _compositionDevice.Commit();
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

    private void InitializeDrawing()
    {
        uint dpi = NativeMethods.GetDpiForWindow(_hwnd);
        _scale = dpi > 0 ? dpi / 96.0 : 1.0;

        long bytes = (long)_pixelWidth * _pixelHeight * 4;
        _buffer = Marshal.AllocHGlobal((IntPtr)bytes);
        new Span<uint>((void*)_buffer, _pixelWidth * _pixelHeight).Clear();

        var description = new Texture2DDescription
        {
            Width = (uint)_pixelWidth,
            Height = (uint)_pixelHeight,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Default,
            BindFlags = BindFlags.None,
            CPUAccessFlags = CpuAccessFlags.None,
            MiscFlags = ResourceOptionFlags.None,
        };

        _uploadTexture = _d3dDevice!.CreateTexture2D(description);
    }

    public void Render(IReadOnlyList<EffectLayer> layers)
    {
        if (_disposed || !_visible || _buffer == IntPtr.Zero ||
            _surface == null || _uploadTexture == null ||
            _d3dContext == null || _compositionDevice == null)
        {
            return;
        }

        new Span<uint>((void*)_buffer, _pixelWidth * _pixelHeight).Clear();

        for (int i = 0; i < layers.Count; i++)
        {
            EffectLayer layer = layers[i];
            PixelPainter.Draw(
                (uint*)_buffer,
                _pixelWidth,
                _pixelHeight,
                _pixelWidth,
                layer.Scale,
                layer.Settings.SizeScale,
                layer.Settings.Opacity,
                layer.Engine.Particles,
                layer.Engine.Trails,
                layer.Engine.Pet,
                layer.OffsetX,
                layer.OffsetY);
        }

        _d3dContext.UpdateSubresource(
            new ReadOnlySpan<uint>((void*)_buffer, _pixelWidth * _pixelHeight),
            _uploadTexture,
            0,
            (uint)(_pixelWidth * 4),
            0,
            null);

        using (IDXGISurface dxgiSurface = _surface.BeginDraw<IDXGISurface>(null, out Int2 updateOffset))
        using (ID3D11Texture2D targetTexture = dxgiSurface.QueryInterface<ID3D11Texture2D>())
        {
            _d3dContext.CopySubresourceRegion(
                targetTexture,
                0,
                (uint)updateOffset.X,
                (uint)updateOffset.Y,
                0,
                _uploadTexture,
                0,
                null);
        }

        _surface.EndDraw();
        _compositionDevice.Commit();
        _compositionDevice.WaitForCommitCompletion();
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

        DisposeQuietly(_uploadTexture);
        DisposeQuietly(_surface);
        DisposeQuietly(_visual);
        DisposeQuietly(_compositionTarget);
        DisposeQuietly(_compositionDevice);
        DisposeQuietly(_dxgiDevice);
        DisposeQuietly(_d3dContext);
        DisposeQuietly(_d3dDevice);

        _uploadTexture = null;
        _surface = null;
        _visual = null;
        _compositionTarget = null;
        _compositionDevice = null;
        _dxgiDevice = null;
        _d3dDevice = null;

        if (_buffer != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_buffer);
            _buffer = IntPtr.Zero;
        }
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
