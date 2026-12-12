using System;
using System.Threading;

namespace DesktopFX.Services;

internal static class SingleInstance
{
    private const string MutexName = "Local\\DesktopFX.SingleInstance.9F2A7C31";
    private const string EventName = "Local\\DesktopFX.ShowSettings.9F2A7C31";

    private static Mutex? _mutex;
    private static EventWaitHandle? _signal;

    public static bool TryAcquire()
    {
        _mutex = new Mutex(true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            _mutex.Dispose();
            _mutex = null;
            return false;
        }

        _signal = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
        return true;
    }

    public static void Listen(Action onSignal)
    {
        if (_signal == null) return;

        var thread = new Thread(() =>
        {
            while (true)
            {
                try
                {
                    _signal.WaitOne();
                }
                catch
                {
                    return;
                }

                try
                {
                    onSignal();
                }
                catch
                {
                    // 忽略
                }
            }
        })
        {
            IsBackground = true,
            Name = "DesktopFX.SingleInstance",
        };

        thread.Start();
    }

    public static void SignalExisting()
    {
        try
        {
            if (EventWaitHandle.TryOpenExisting(EventName, out var handle))
            {
                handle.Set();
                handle.Dispose();
            }
        }
        catch
        {
            // 忽略
        }
    }
}
