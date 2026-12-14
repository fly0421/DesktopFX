using System;
using DesktopFX.Engine;

namespace DesktopFX.Services;

/// <summary>
/// 把和风天气的实时天气描述和昼夜映射成桌面主题。
/// </summary>
internal static class WeatherThemeScene
{
    public enum SceneCategory
    {
        Unknown = 0,
        Clear,
        Cloudy,
        Rain,
        Thunder,
        Snow,
        Fog,
        Haze,
        Wind,
    }

    public static bool IsNight(DateTime now) => now.Hour >= 19 || now.Hour < 6;

    public static SceneCategory Categorize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return SceneCategory.Unknown;

        string t = text.Trim();
        if (t.Contains("雷")) return SceneCategory.Thunder;
        if (t.Contains("雪") || t.Contains("冰雹")) return SceneCategory.Snow;
        if (t.Contains("雨")) return SceneCategory.Rain;
        if (t.Contains("霾")) return SceneCategory.Haze;
        if (t.Contains("雾") || t.Contains("沙") || t.Contains("尘") || t.Contains("烟")) return SceneCategory.Fog;
        if (t.Contains("风")) return SceneCategory.Wind;
        if (t.Contains("晴")) return SceneCategory.Clear;
        if (t.Contains("云") || t.Contains("阴")) return SceneCategory.Cloudy;
        return SceneCategory.Unknown;
    }

    /// <summary>天气场景键,用于判断场景是否发生变化。</summary>
    public static string GetSceneKey(string? text, DateTime now)
    {
        SceneCategory category = Categorize(text);
        if (category == SceneCategory.Unknown) return string.Empty;
        return $"{category}|{(IsNight(now) ? "night" : "day")}";
    }

    /// <summary>解析天气场景对应的主题,无法识别时返回 null。</summary>
    public static ThemeKind? Resolve(string? text, DateTime now)
    {
        bool night = IsNight(now);

        switch (Categorize(text))
        {
            case SceneCategory.Thunder:
                return ThemeKind.Thunderstorm;

            case SceneCategory.Rain:
                return night ? ThemeKind.NeonRain : ThemeKind.Rain;

            case SceneCategory.Snow:
                return ThemeKind.Snow;

            case SceneCategory.Haze:
                return ThemeKind.Ink;

            case SceneCategory.Fog:
                return ThemeKind.CloudSea;

            case SceneCategory.Wind:
                return ThemeKind.Dandelion;

            case SceneCategory.Clear:
                return night ? ThemeKind.StarTrails : ThemeKind.GodRays;

            case SceneCategory.Cloudy:
                return night ? ThemeKind.Nebula : ThemeKind.CloudSea;

            default:
                return null;
        }
    }
}
