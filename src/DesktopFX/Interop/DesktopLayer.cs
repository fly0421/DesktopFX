using System;
using System.Runtime.InteropServices;

namespace DesktopFX.Interop;

internal static class DesktopLayer
{
    private const uint WM_SPAWN_WORKER = 0x052C;

    /// <summary>
    /// Windows 11 24H2+ 的 raised desktop:Progman 带 WS_EX_NOREDIRECTIONBITMAP,
    /// 旧的 WorkerW + GDI 分层子窗口方案不再参与合成。
    /// </summary>
    public static bool IsRaisedDesktop()
    {
        IntPtr progman = NativeMethods.FindWindow("Progman", null);
        if (progman == IntPtr.Zero) return false;

        int exStyle = NativeMethods.GetWindowLong(progman, NativeMethods.GWL_EXSTYLE);
        return (exStyle & NativeMethods.WS_EX_NOREDIRECTIONBITMAP) != 0;
    }

    /// <summary>
    /// 找到可以承载壁纸特效的窗口(经典拓扑):
    /// 图标层 SHELLDLL_DefView 的下一个 WorkerW 兄弟。
    /// </summary>
    public static IntPtr FindWallpaperHost()
    {
        IntPtr progman = NativeMethods.FindWindow("Progman", null);
        if (progman != IntPtr.Zero)
        {
            NativeMethods.SendMessageTimeout(progman, WM_SPAWN_WORKER,
                new IntPtr(0xD), new IntPtr(0x1), NativeMethods.SMTO_NORMAL, 1000, out _);
        }

        IntPtr workerw = IntPtr.Zero;
        NativeMethods.EnumWindows((top, _) =>
        {
            IntPtr shellView = NativeMethods.FindWindowEx(top, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (shellView != IntPtr.Zero)
            {
                IntPtr worker = NativeMethods.FindWindowEx(IntPtr.Zero, top, "WorkerW", null);
                if (worker != IntPtr.Zero)
                {
                    workerw = worker;
                    return false;
                }
            }

            return true;
        }, IntPtr.Zero);

        if (workerw != IntPtr.Zero) return workerw;

        // Progman 自己承载 SHELLDLL_DefView 的情况(Win11 某些版本)
        if (progman != IntPtr.Zero &&
            NativeMethods.FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
        {
            return progman;
        }

        return IntPtr.Zero;
    }
}

internal static class FullscreenDetector
{
    public static bool IsFullscreenActive()
    {
        try
        {
            // 不使用 SHQueryUserNotificationState:我们自己的全屏 DComp/覆盖窗口
            // 会让系统返回 QUNS_BUSY/D3D 全屏,造成自激式的隐藏/显示。
            // 只根据前台窗口的真实可见边界判断。
            IntPtr foreground = NativeMethods.GetForegroundWindow();
            if (foreground == IntPtr.Zero || foreground == NativeMethods.GetDesktopWindow()) return false;

            // 忽略本程序自己的窗口
            NativeMethods.GetWindowThreadProcessId(foreground, out uint pid);
            if (pid == (uint)Environment.ProcessId) return false;

            // 排除桌面/任务栏/开始菜单等系统外壳窗口(它们可能铺满屏幕但不是全屏应用)
            string cls = NativeMethods.GetWindowClass(foreground);
            if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd"
                or "XamlExplorerHostIslandWindow" or "TopLevelWindowForOverflowXamlIsland"
                or "Windows.UI.Core.CoreWindow" or "MultitaskingViewFrame"
                or "ForegroundStaging" or "ApplicationManager_DesktopShellWindow")
            {
                return false;
            }

            // 用 DWM 的真实可见边界,避免把"最大化"窗口误判成全屏
            if (NativeMethods.DwmGetWindowAttribute(
                    foreground,
                    NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS,
                    out RECT rect,
                    Marshal.SizeOf<RECT>()) != 0)
            {
                if (!NativeMethods.GetWindowRect(foreground, out rect)) return false;
            }

            IntPtr monitor = NativeMethods.MonitorFromWindow(foreground, NativeMethods.MONITOR_DEFAULTTONEAREST);
            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!NativeMethods.GetMonitorInfo(monitor, ref info)) return false;

            RECT m = info.rcMonitor;
            return rect.Left <= m.Left && rect.Top <= m.Top &&
                   rect.Right >= m.Right && rect.Bottom >= m.Bottom;
        }
        catch
        {
            return false;
        }
    }
}
