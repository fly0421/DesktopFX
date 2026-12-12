using System;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.Wave;

namespace DesktopFX.Services;

/// <summary>
/// 用 WASAPI 回环采集系统正在播放的声音,做简单的能量节拍检测。
/// </summary>
public sealed class AudioReactiveService : IDisposable
{
    private WasapiLoopbackCapture? _capture;
    private double _energy;
    private long _lastBeatTicks;
    private double _pendingBeat;
    private bool _disposed;

    public bool IsAvailable { get; private set; }

    public string Status { get; private set; } = "未启用";

    public void Start()
    {
        if (_disposed || _capture != null) return;

        try
        {
            _capture = new WasapiLoopbackCapture();
            _capture.DataAvailable += OnDataAvailable;
            _capture.RecordingStopped += OnRecordingStopped;
            _capture.StartRecording();
            IsAvailable = true;
            Status = "正在监听系统声音";
        }
        catch (Exception ex)
        {
            Status = "不可用:" + ex.Message;
            IsAvailable = false;
            CleanupCapture();
        }
    }

    private void CleanupCapture()
    {
        WasapiLoopbackCapture? capture = _capture;
        _capture = null;
        if (capture == null) return;

        try
        {
            capture.DataAvailable -= OnDataAvailable;
            capture.RecordingStopped -= OnRecordingStopped;
            capture.Dispose();
        }
        catch
        {
            // 忽略
        }
    }

    private static void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        // 音频设备变化时停止;下次启用会重新创建
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (e.BytesRecorded <= 0) return;

        WaveFormat? format = _capture?.WaveFormat;
        if (format == null) return;

        double rms;
        try
        {
            if (format.Encoding == WaveFormatEncoding.IeeeFloat && format.BitsPerSample == 32)
            {
                ReadOnlySpan<float> samples =
                    MemoryMarshal.Cast<byte, float>(e.Buffer.AsSpan(0, e.BytesRecorded));
                if (samples.Length == 0) return;

                double sum = 0;
                for (int i = 0; i < samples.Length; i++)
                {
                    double sample = samples[i];
                    sum += sample * sample;
                }

                rms = Math.Sqrt(sum / samples.Length);
            }
            else if (format.BitsPerSample == 16)
            {
                ReadOnlySpan<short> samples =
                    MemoryMarshal.Cast<byte, short>(e.Buffer.AsSpan(0, e.BytesRecorded));
                if (samples.Length == 0) return;

                double sum = 0;
                for (int i = 0; i < samples.Length; i++)
                {
                    double sample = samples[i] / 32768.0;
                    sum += sample * sample;
                }

                rms = Math.Sqrt(sum / samples.Length);
            }
            else
            {
                return;
            }
        }
        catch
        {
            return;
        }

        _energy = _energy <= 0 ? rms : _energy * 0.92 + rms * 0.08;

        long now = Environment.TickCount64;
        if (rms > 0.012 && rms > _energy * 1.45 && now - _lastBeatTicks > 200)
        {
            _lastBeatTicks = now;
            double strength = Math.Clamp(rms * 9.0, 0.6, 2.5);
            Interlocked.Exchange(ref _pendingBeat, strength);
        }
    }

    public double ConsumeBeat()
    {
        return Interlocked.Exchange(ref _pendingBeat, 0.0);
    }

    public void Stop()
    {
        CleanupCapture();
        IsAvailable = false;
        Status = "已关闭";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CleanupCapture();
    }
}
