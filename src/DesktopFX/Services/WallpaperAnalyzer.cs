using System;
using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopFX.Interop;
using Microsoft.Win32;

namespace DesktopFX.Services;

public readonly record struct WallpaperInfo(bool Valid, double Luminance, double Saturation, byte R, byte G, byte B);

/// <summary>
/// 读取当前桌面壁纸(或纯色桌面背景),缩略解码后计算整体明暗与平均色彩。
/// </summary>
public static class WallpaperAnalyzer
{
    private const uint SPI_GETDESKWALLPAPER = 0x0073;

    private static string _lastKey = string.Empty;
    private static WallpaperInfo _lastInfo;

    public static WallpaperInfo Get(bool force = false)
    {
        string? path = FindWallpaperPath();
        string key;
        if (path != null)
        {
            DateTime stamp = DateTime.MinValue;
            try { stamp = File.GetLastWriteTimeUtc(path); } catch { }
            key = path + "|" + stamp.Ticks;
        }
        else
        {
            key = "solid|" + (DateTime.UtcNow.Ticks / TimeSpan.TicksPerSecond / 30);
        }

        if (!force && key == _lastKey) return _lastInfo;

        WallpaperInfo info = path != null ? AnalyzeFile(path) : default;
        if (!info.Valid) info = AnalyzeSolidColor();
        _lastKey = key;
        _lastInfo = info;
        return info;
    }

    private static string? FindWallpaperPath()
    {
        try
        {
            var sb = new StringBuilder(1024);
            if (NativeMethods.SystemParametersInfo(SPI_GETDESKWALLPAPER, (uint)sb.Capacity, sb, 0))
            {
                string p = sb.ToString();
                if (!string.IsNullOrWhiteSpace(p) && File.Exists(p)) return p;
            }
        }
        catch
        {
            // 忽略
        }

        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
            if (key?.GetValue("WallPaper") is string p && !string.IsNullOrWhiteSpace(p) && File.Exists(p))
            {
                return p;
            }
        }
        catch
        {
            // 忽略
        }

        try
        {
            string themes = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                @"Microsoft\Windows\Themes");
            string transcoded = Path.Combine(themes, "TranscodedWallpaper");
            if (File.Exists(transcoded)) return transcoded;

            string cached = Path.Combine(themes, "CachedFiles");
            if (Directory.Exists(cached))
            {
                string? newest = null;
                DateTime newestTime = DateTime.MinValue;
                foreach (string file in Directory.EnumerateFiles(cached))
                {
                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    if (ext != ".jpg" && ext != ".jpeg" && ext != ".png" && ext != ".bmp") continue;
                    DateTime t = File.GetLastWriteTimeUtc(file);
                    if (t > newestTime)
                    {
                        newestTime = t;
                        newest = file;
                    }
                }

                if (newest != null) return newest;
            }
        }
        catch
        {
            // 忽略
        }

        return null;
    }

    private static WallpaperInfo AnalyzeFile(string path)
    {
        try
        {
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bitmap.DecodePixelWidth = 64;
            bitmap.StreamSource = stream;
            bitmap.EndInit();

            var bgra = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
            int width = bgra.PixelWidth;
            int height = bgra.PixelHeight;
            if (width <= 0 || height <= 0) return default;

            uint[] pixels = new uint[width * height];
            bgra.CopyPixels(pixels, width * 4, 0);

            double sumLum = 0;
            double sumSat = 0;
            double sumR = 0, sumG = 0, sumB = 0;
            int count = 0;

            foreach (uint px in pixels)
            {
                uint a = px >> 24;
                if (a < 128) continue;
                int b = (int)(px & 0xFF);
                int g = (int)((px >> 8) & 0xFF);
                int r = (int)((px >> 16) & 0xFF);
                if (r == 0 && g == 0 && b == 0)
                {
                    // 透明区域按黑色处理
                }

                double lum = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
                int mx = Math.Max(r, Math.Max(g, b));
                int mn = Math.Min(r, Math.Min(g, b));
                double sat = mx > 0 ? (mx - mn) / (double)mx : 0;

                sumLum += lum;
                sumSat += sat;
                sumR += r;
                sumG += g;
                sumB += b;
                count++;
            }

            if (count == 0) return default;

            return new WallpaperInfo(
                true,
                Math.Clamp(sumLum / count, 0.0, 1.0),
                Math.Clamp(sumSat / count, 0.0, 1.0),
                (byte)Math.Round(sumR / count),
                (byte)Math.Round(sumG / count),
                (byte)Math.Round(sumB / count));
        }
        catch
        {
            return default;
        }
    }

    private static WallpaperInfo AnalyzeSolidColor()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Colors");
            if (key?.GetValue("Background") is string bg)
            {
                string[] parts = bg.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 3 &&
                    byte.TryParse(parts[0], out byte r) &&
                    byte.TryParse(parts[1], out byte g) &&
                    byte.TryParse(parts[2], out byte b))
                {
                    double lum = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
                    int mx = Math.Max(r, Math.Max(g, b));
                    int mn = Math.Min(r, Math.Min(g, b));
                    double sat = mx > 0 ? (mx - mn) / (double)mx : 0;
                    return new WallpaperInfo(true, lum, sat, r, g, b);
                }
            }
        }
        catch
        {
            // 忽略
        }

        return default;
    }
}
