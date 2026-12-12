using System;
using System.Diagnostics;

namespace DesktopFX.Services;

/// <summary>采样当前进程的 CPU 占用(整机百分比)与内存(MB)。</summary>
public sealed class ProcessPerformance : IDisposable
{
    private readonly Process _process = Process.GetCurrentProcess();
    private TimeSpan _lastCpuTime;
    private DateTime _lastSampleUtc;

    public ProcessPerformance()
    {
        _lastCpuTime = _process.TotalProcessorTime;
        _lastSampleUtc = DateTime.UtcNow;
    }

    /// <summary>CPU 占用百分比;首次采样前为 -1。</summary>
    public double CpuPercent { get; private set; } = -1;

    /// <summary>工作集内存(MB)。</summary>
    public double MemoryMb { get; private set; }

    public void Update()
    {
        DateTime now = DateTime.UtcNow;
        TimeSpan cpuTime = _process.TotalProcessorTime;
        double elapsedMs = (now - _lastSampleUtc).TotalMilliseconds;

        if (elapsedMs >= 100)
        {
            double cpuMs = (cpuTime - _lastCpuTime).TotalMilliseconds;
            CpuPercent = Math.Clamp(cpuMs / elapsedMs / Environment.ProcessorCount * 100.0, 0, 100);
            _lastCpuTime = cpuTime;
            _lastSampleUtc = now;
        }

        MemoryMb = _process.WorkingSet64 / 1048576.0;
    }

    /// <summary>设置页状态栏用的详细文本。</summary>
    public string Describe()
    {
        string cpu = CpuPercent < 0 ? "--" : $"{CpuPercent:0.0}%";
        return $"CPU {cpu}   ·   内存 {MemoryMb:0} MB";
    }

    /// <summary>托盘悬浮提示用的紧凑文本。</summary>
    public string DescribeCompact()
    {
        string cpu = CpuPercent < 0 ? "--" : $"{CpuPercent:0.0}%";
        return $"CPU {cpu} · 内存 {MemoryMb:0} MB";
    }

    public void Dispose() => _process.Dispose();
}
