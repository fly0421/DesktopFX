using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopFX.Engine;

namespace DesktopFX.Rendering;

/// <summary>
/// 透明画布:把粒子引擎绘制到一张与物理像素 1:1 的 WriteableBitmap 上。
/// </summary>
public sealed class EffectCanvas : FrameworkElement
{
    private WriteableBitmap? _bitmap;
    private int _pixelWidth;
    private int _pixelHeight;
    private Rect _lastDirtyPx = Rect.Empty;

    public EffectCanvas()
    {
        IsHitTestVisible = false;
        SnapsToDevicePixels = false;
    }

    protected override void OnRender(DrawingContext dc)
    {
        EnsureBitmap();
        if (_bitmap != null)
        {
            dc.DrawImage(_bitmap, new Rect(0, 0, ActualWidth, ActualHeight));
        }
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        EnsureBitmap();
        InvalidateVisual();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        _bitmap = null;
        _lastDirtyPx = Rect.Empty;
        InvalidateVisual();
    }

    private void EnsureBitmap()
    {
        if (ActualWidth <= 0.5 || ActualHeight <= 0.5) return;

        DpiScale dpi = VisualTreeHelper.GetDpi(this);

        int pw = Math.Max(1, (int)Math.Round(ActualWidth * dpi.DpiScaleX));
        int ph = Math.Max(1, (int)Math.Round(ActualHeight * dpi.DpiScaleY));

        if (_bitmap == null || pw != _pixelWidth || ph != _pixelHeight)
        {
            _pixelWidth = pw;
            _pixelHeight = ph;
            _bitmap = new WriteableBitmap(
                pw, ph,
                96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY,
                PixelFormats.Pbgra32, null);
            _lastDirtyPx = Rect.Empty;
        }
    }

    public void RenderFrame(IReadOnlyList<EffectLayer> layers)
    {
        EnsureBitmap();
        if (_bitmap == null) return;

        Rect previousDirty = _lastDirtyPx;
        Rect drawn = Rect.Empty;

        _bitmap.Lock();
        try
        {
            unsafe
            {
                uint* buffer = (uint*)_bitmap.BackBuffer;
                int stride = _bitmap.BackBufferStride / 4;

                if (!previousDirty.IsEmpty)
                {
                    ClearRect(buffer, stride, _pixelWidth, _pixelHeight, previousDirty);
                }

                for (int i = 0; i < layers.Count; i++)
                {
                    EffectLayer layer = layers[i];
                    Rect layerDirty = PixelPainter.Draw(
                        buffer,
                        _pixelWidth,
                        _pixelHeight,
                        stride,
                        layer.Scale,
                        layer.Settings.SizeScale,
                        layer.Settings.Opacity,
                        layer.Engine.Particles,
                        layer.Engine.Trails,
                        layer.Engine.Pet,
                        layer.OffsetX,
                        layer.OffsetY,
                        GlowFilter.All,
                        layer.Engine.Texts,
                        layer.TintR,
                        layer.TintG,
                        layer.TintB,
                        layer.OpacityMultiplier);
                    drawn = Rect.Union(drawn, layerDirty);
                }
            }

            // AddDirtyRect 必须在 Lock 期间调用
            Rect dirty = Rect.Union(previousDirty, drawn);
            dirty.Intersect(new Rect(0, 0, _pixelWidth, _pixelHeight));

            if (!dirty.IsEmpty && dirty.Width >= 1 && dirty.Height >= 1)
            {
                _bitmap.AddDirtyRect(new Int32Rect(
                    (int)dirty.X,
                    (int)dirty.Y,
                    Math.Max(1, (int)dirty.Width),
                    Math.Max(1, (int)dirty.Height)));
            }
        }
        finally
        {
            _bitmap.Unlock();
        }

        _lastDirtyPx = drawn;
        InvalidateVisual();
    }

    private static unsafe void ClearRect(uint* buffer, int stride, int width, int height, Rect rect)
    {
        int x0 = Math.Max(0, (int)Math.Floor(rect.X));
        int y0 = Math.Max(0, (int)Math.Floor(rect.Y));
        int x1 = Math.Min(width, (int)Math.Ceiling(rect.Right));
        int y1 = Math.Min(height, (int)Math.Ceiling(rect.Bottom));

        if (x1 <= x0 || y1 <= y0) return;

        for (int y = y0; y < y1; y++)
        {
            uint* row = buffer + y * stride;
            new Span<uint>(row + x0, x1 - x0).Clear();
        }
    }
}
