using System;
using System.Runtime.InteropServices;

namespace DesktopFX.Services;

/// <summary>整机 CPU 与内存占用采样。</summary>
public sealed class SystemMetrics
{
    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME
    {
        public uint Low;
        public uint High;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX buffer);

    private bool _hasBaseline;
    private ulong _lastIdle;
    private ulong _lastKernel;
    private ulong _lastUser;

    public double CpuPercent { get; private set; }

    public double MemoryPercent { get; private set; }

    public double UsedGb { get; private set; }

    public double TotalGb { get; private set; }

    public void Refresh()
    {
        if (GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user))
        {
            ulong idleTime = ToUInt64(idle);
            ulong kernelTime = ToUInt64(kernel);
            ulong userTime = ToUInt64(user);

            if (_hasBaseline)
            {
                ulong idleDelta = idleTime - _lastIdle;
                ulong totalDelta = (kernelTime - _lastKernel) + (userTime - _lastUser);
                if (totalDelta > 0)
                {
                    CpuPercent = Math.Clamp((1.0 - (double)idleDelta / totalDelta) * 100.0, 0, 100);
                }
            }

            _lastIdle = idleTime;
            _lastKernel = kernelTime;
            _lastUser = userTime;
            _hasBaseline = true;
        }

        var status = new MEMORYSTATUSEX { Length = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (GlobalMemoryStatusEx(ref status) && status.TotalPhys > 0)
        {
            ulong used = status.TotalPhys - status.AvailPhys;
            MemoryPercent = used * 100.0 / status.TotalPhys;
            UsedGb = used / 1073741824.0;
            TotalGb = status.TotalPhys / 1073741824.0;
        }
    }

    private static ulong ToUInt64(FILETIME time) =>
        ((ulong)time.High << 32) | time.Low;
}
