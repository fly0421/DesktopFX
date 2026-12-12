using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using DesktopFX.Interop;

namespace DesktopFX.Services;

public sealed class MonitorInfo
{
    public string DeviceName { get; init; } = string.Empty;
    public bool Primary { get; init; }
    public int Left { get; init; }
    public int Top { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
    public uint DpiX { get; init; }
    public uint DpiY { get; init; }

    public double Scale => DpiX > 0 ? DpiX / 96.0 : 1.0;

    public string DisplayName =>
        $"{(Primary ? "主屏" : "副屏")}  {Width}×{Height}";
}

public static class MonitorLayout
{
    public static List<MonitorInfo> GetMonitors()
    {
        var monitors = new List<MonitorInfo>();

        try
        {
            NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero,
                (hMonitor, hdc, lprc, data) =>
                {
                    var info = new MONITORINFOEX
                    {
                        cbSize = Marshal.SizeOf<MONITORINFOEX>(),
                        szDevice = string.Empty,
                    };

                    if (NativeMethods.GetMonitorInfoEx(hMonitor, ref info))
                    {
                        uint dpiX = 96;
                        uint dpiY = 96;
                        try
                        {
                            NativeMethods.GetDpiForMonitor(
                                hMonitor, NativeMethods.MDT_EFFECTIVE_DPI, out dpiX, out dpiY);
                        }
                        catch
                        {
                            // 老系统/失败时按 100% 处理
                        }

                        monitors.Add(new MonitorInfo
                        {
                            DeviceName = string.IsNullOrEmpty(info.szDevice)
                                ? $"MONITOR{monitors.Count + 1}"
                                : info.szDevice,
                            Primary = (info.dwFlags & 1) != 0,
                            Left = info.rcMonitor.Left,
                            Top = info.rcMonitor.Top,
                            Width = info.rcMonitor.Right - info.rcMonitor.Left,
                            Height = info.rcMonitor.Bottom - info.rcMonitor.Top,
                            DpiX = dpiX > 0 ? dpiX : 96,
                            DpiY = dpiY > 0 ? dpiY : 96,
                        });
                    }

                    return true;
                }, IntPtr.Zero);
        }
        catch
        {
            // 回退到虚拟屏幕
        }

        if (monitors.Count == 0)
        {
            int x = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
            int y = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
            int width = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
            int height = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);

            monitors.Add(new MonitorInfo
            {
                DeviceName = "VIRTUAL",
                Primary = true,
                Left = x,
                Top = y,
                Width = Math.Max(1, width),
                Height = Math.Max(1, height),
                DpiX = 96,
                DpiY = 96,
            });
        }

        monitors.Sort((a, b) => a.Left != b.Left ? a.Left.CompareTo(b.Left) : a.Top.CompareTo(b.Top));
        return monitors;
    }

    public static string Signature(IReadOnlyList<MonitorInfo> monitors)
    {
        var parts = new string[monitors.Count];
        for (int i = 0; i < monitors.Count; i++)
        {
            MonitorInfo m = monitors[i];
            parts[i] = $"{m.DeviceName}:{m.Left},{m.Top},{m.Width},{m.Height},{m.DpiX}";
        }

        return string.Join("|", parts);
    }
}
