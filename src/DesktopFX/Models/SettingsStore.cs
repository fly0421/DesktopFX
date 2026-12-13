using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using DesktopFX.Engine;

namespace DesktopFX.Models;

public static class SettingsStore
{
    public static string Dir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DesktopFX");

    public static string FilePath => Path.Combine(Dir, "settings.json");

    public static bool Exists => File.Exists(FilePath);

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new AppSettings();
            return FromJson(File.ReadAllText(FilePath));
        }
        catch
        {
            return new AppSettings();
        }
    }

    public static AppSettings FromJson(string json)
    {
        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(json, Options);
            return Sanitize(settings ?? new AppSettings());
        }
        catch
        {
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, Options));
        }
        catch
        {
            // 忽略配置写入失败(只读目录等),不影响运行
        }
    }

    private static AppSettings Sanitize(AppSettings s)
    {
        s.SizeScale = Clamp(s.SizeScale, 0.3, 3.0, 1.0);
        s.Density = (int)Clamp(s.Density, 0, 600, 140);
        s.Speed = Clamp(s.Speed, 0.2, 3.0, 1.0);
        s.WindAngle = Clamp(s.WindAngle, 0, 360, 15);
        s.Opacity = Clamp(s.Opacity, 0.1, 1.0, 0.9);
        s.TrailSize = Clamp(s.TrailSize, 0.3, 3.0, 1.0);
        s.TrailDensity = Clamp(s.TrailDensity, 0.2, 3.0, 1.0);
        s.TrailLife = Clamp(s.TrailLife, 0.3, 2.0, 1.0);
        s.TrailOpacity = Clamp(s.TrailOpacity, 0.1, 1.0, 1.0);
        s.SpriteSize = Clamp(s.SpriteSize, 8, 128, 32);
        s.MusicSensitivity = Clamp(s.MusicSensitivity, 0.3, 3.0, 1.0);
        s.MusicBurstSize = Clamp(s.MusicBurstSize, 0.3, 3.0, 1.0);
        s.MusicBurstCount = Clamp(s.MusicBurstCount, 0.2, 3.0, 1.0);
        s.MusicBurstLife = Clamp(s.MusicBurstLife, 0.3, 2.0, 1.0);
        s.ClickBurstSize = Clamp(s.ClickBurstSize, 0.3, 3.0, 1.0);
        s.ClickBurstCount = Clamp(s.ClickBurstCount, 0.2, 3.0, 1.0);
        s.ClickBurstSpeed = Clamp(s.ClickBurstSpeed, 0.3, 3.0, 1.0);
        s.ClickBurstLife = Clamp(s.ClickBurstLife, 0.3, 2.0, 1.0);
        s.PetSize = Clamp(s.PetSize, 6, 64, 18);
        s.PetFollowSpeed = Clamp(s.PetFollowSpeed, 0.3, 3.0, 1.0);
        s.PetOpacity = Clamp(s.PetOpacity, 0.1, 1.0, 1.0);
        s.PetTrailAmount = Clamp(s.PetTrailAmount, 0.2, 3.0, 1.0);
        s.FestivalLastDate ??= string.Empty;
        s.WindowWidth = Clamp(s.WindowWidth, 720, 10000, 880);
        s.WindowHeight = Clamp(s.WindowHeight, 560, 10000, 600);
        s.NightStart = NormalizeTime(s.NightStart, "23:00");
        s.NightEnd = NormalizeTime(s.NightEnd, "07:00");
        if (s.Fps != 30 && s.Fps != 60 && s.Fps != 120 && s.Fps != 240) s.Fps = 60;
        if (!System.Enum.IsDefined(typeof(TrayIconKind), s.TrayIcon)) s.TrayIcon = TrayIconKind.Snowflake;
        if (!System.Enum.IsDefined(typeof(UiTheme), s.UiTheme)) s.UiTheme = UiTheme.Dark;

        s.RotationThemes ??= new System.Collections.Generic.List<ThemeKind>();
        s.RotationThemes = s.RotationThemes
            .Where(t => System.Enum.IsDefined(typeof(ThemeKind), t))
            .Distinct()
            .ToList();
        if (s.RotationThemes.Count > 0 && (s.RotationIndex < 0 || s.RotationIndex >= s.RotationThemes.Count))
        {
            s.RotationIndex = 0;
        }

        s.Monitors ??= new System.Collections.Generic.List<MonitorConfig>();
        s.Monitors.RemoveAll(m => string.IsNullOrWhiteSpace(m.DeviceName));
        foreach (MonitorConfig monitor in s.Monitors)
        {
            monitor.DensityScale = Clamp(monitor.DensityScale, 0.1, 3.0, 1.0);
        }

        s.ThemeProfiles ??= new System.Collections.Generic.List<ThemeProfile>();
        s.ThemeProfiles = s.ThemeProfiles
            .Where(p => p != null && System.Enum.IsDefined(typeof(ThemeKind), p.Theme))
            .GroupBy(p => p.Theme)
            .Select(g => g.First())
            .ToList();

        foreach (ThemeProfile profile in s.ThemeProfiles)
        {
            profile.SizeScale = Clamp(profile.SizeScale, 0.3, 3.0, 1.0);
            profile.Density = (int)Clamp(profile.Density, 0, 600, 140);
            profile.Speed = Clamp(profile.Speed, 0.2, 3.0, 1.0);
            profile.WindAngle = Clamp(profile.WindAngle, 0, 360, 15);
            profile.Opacity = Clamp(profile.Opacity, 0.1, 1.0, 0.9);
            profile.TrailSize = Clamp(profile.TrailSize, 0.3, 3.0, 1.0);
            profile.TrailDensity = Clamp(profile.TrailDensity, 0.2, 3.0, 1.0);
            profile.TrailLife = Clamp(profile.TrailLife, 0.3, 2.0, 1.0);
            profile.TrailOpacity = Clamp(profile.TrailOpacity, 0.1, 1.0, 1.0);
        }

        return s;
    }

    private static string NormalizeTime(string? value, string fallback)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            string[] parts = value.Trim().Split(':');
            if (parts.Length == 2 &&
                int.TryParse(parts[0], out int hour) && hour is >= 0 and <= 23 &&
                int.TryParse(parts[1], out int minute) && minute is >= 0 and <= 59)
            {
                return $"{hour:00}:{minute:00}";
            }
        }

        return fallback;
    }

    private static double Clamp(double value, double min, double max, double fallback)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return fallback;
        return Math.Clamp(value, min, max);
    }
}
