using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using DesktopFX.Interop;
using DesktopFX.Rendering;

namespace DesktopFX.Windows;

/// <summary>
/// 全屏透明特效窗口。两种宿主方式:
/// 1) Overlay:置顶、点击穿透,所有窗口上方都可见;
/// 2) DesktopLayer:挂到 Explorer 的 WorkerW,只显示在桌面、位于图标下方(经典桌面拓扑)。
/// </summary>
public sealed class EffectWindow : Window
{
    private IntPtr _hwnd;
    private IntPtr _host;

    public EffectCanvas Canvas { get; }
    public bool IsDesktopLayer { get; }
    public IntPtr Handle => _hwnd;

    public bool LayerAttached =>
        IsDesktopLayer && _host != IntPtr.Zero &&
        NativeMethods.IsWindow(_host) && NativeMethods.IsWindow(_hwnd);

    public EffectWindow(bool desktopLayer)
    {
        IsDesktopLayer = desktopLayer;
        Canvas = new EffectCanvas();

        Content = Canvas;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        WindowStartupLocation = WindowStartupLocation.Manual;

        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
        Topmost = !desktopLayer;

        SourceInitialized += OnSourceInitialized;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;

        int exStyle = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
        exStyle |= NativeMethods.WS_EX_TRANSPARENT
                   | NativeMethods.WS_EX_TOOLWINDOW
                   | NativeMethods.WS_EX_NOACTIVATE
                   | NativeMethods.WS_EX_LAYERED;
        NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, exStyle);

        if (IsDesktopLayer)
        {
            TryAttachToDesktop();
        }
    }

    private void TryAttachToDesktop()
    {
        IntPtr host = DesktopLayer.FindWallpaperHost();
        if (host == IntPtr.Zero) return;

        NativeMethods.SetParent(_hwnd, host);

        int style = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_STYLE);
        style &= ~NativeMethods.WS_POPUP;
        style |= NativeMethods.WS_CHILD | NativeMethods.WS_VISIBLE;
        NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_STYLE, style);

        NativeMethods.GetClientRect(host, out RECT client);
        NativeMethods.SetWindowPos(
            _hwnd, NativeMethods.HWND_TOP, 0, 0, client.Width, client.Height,
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_FRAMECHANGED | NativeMethods.SWP_SHOWWINDOW);

        _host = host;
    }

    public void SetVisible(bool visible)
    {
        if (_hwnd == IntPtr.Zero) return;
        NativeMethods.ShowWindow(_hwnd, visible ? NativeMethods.SW_SHOWNOACTIVATE : NativeMethods.SW_HIDE);
    }
}
