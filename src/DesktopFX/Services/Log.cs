using System;
using System.IO;
using DesktopFX.Models;

namespace DesktopFX.Services;

internal static class Log
{
    private static readonly object Gate = new();

    public static void Write(Exception? exception)
    {
        if (exception == null) return;

        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(SettingsStore.Dir);
                File.AppendAllText(
                    Path.Combine(SettingsStore.Dir, "error.log"),
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {exception}{Environment.NewLine}{Environment.NewLine}");
            }
        }
        catch
        {
            // 日志失败不影响主流程
        }
    }
}
