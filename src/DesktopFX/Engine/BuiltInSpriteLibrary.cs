using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesktopFX.Engine;

/// <summary>
/// 程序内置的 PNG 粒子贴图(作为 WPF 资源打包)。加载失败时返回空列表,调用方回退到程序化形状。
/// </summary>
internal sealed class LightSpriteSet
{
    public SpriteData? Glow { get; init; }
    public SpriteData? Streak { get; init; }
    public IReadOnlyList<SpriteData> Beams { get; init; } = Array.Empty<SpriteData>();
}

internal static class BuiltInSpriteLibrary
{
    private static List<SpriteData>? _mist;
    private static List<SpriteData>? _mistBright;
    private static List<SpriteData>? _ink;
    private static List<SpriteData>? _inkLight;
    private static List<SpriteData>? _nebula;
    private static List<SpriteData>? _nebulaBright;
    private static List<SpriteData>? _aurora;
    private static List<SpriteData>? _auroraBright;
    private static List<SpriteData>? _ripples;
    private static List<SpriteData>? _ripplesBright;
    private static LightSpriteSet? _light;
    private static LightSpriteSet? _lightBright;

    private const double BrightBoost = 1.35;

    public static IReadOnlyList<SpriteData> GetMist(bool bright)
    {
        List<SpriteData> list = _mist ??= LoadNumbered("mist", "mist", 4);
        return bright ? (_mistBright ??= BoostList(list, BrightBoost)) : list;
    }

    public static IReadOnlyList<SpriteData> GetNebula(bool bright)
    {
        List<SpriteData> list = _nebula ??= LoadNumbered("nebula", "nebula", 4);
        return bright ? (_nebulaBright ??= BoostList(list, BrightBoost)) : list;
    }

    public static IReadOnlyList<SpriteData> GetAurora(bool bright)
    {
        List<SpriteData> list = _aurora ??= LoadNumbered("aurora", "aurora", 3);
        return bright ? (_auroraBright ??= BoostList(list, BrightBoost)) : list;
    }

    public static IReadOnlyList<SpriteData> GetRipples(bool bright)
    {
        List<SpriteData> list = _ripples ??= LoadNumbered("ripples", "ripple", 1);
        return bright ? (_ripplesBright ??= BoostList(list, BrightBoost)) : list;
    }

    public static IReadOnlyList<SpriteData> GetInk(bool lightBackdrop)
    {
        List<SpriteData> dark = _ink ??= LoadNumbered("ink", "ink", 5);
        if (!lightBackdrop) return dark;
        if (_inkLight != null) return _inkLight;

        var light = new List<SpriteData>(dark.Count);
        foreach (SpriteData sprite in dark) light.Add(RecolorLightInk(sprite));
        _inkLight = light;
        return light;
    }

    public static LightSpriteSet GetLight(bool bright)
    {
        LightSpriteSet normal = _light ??= LoadLight();
        if (!bright) return normal;
        if (_lightBright != null) return _lightBright;

        var beams = new List<SpriteData>(normal.Beams.Count);
        foreach (SpriteData sprite in normal.Beams) beams.Add(Boost(sprite, BrightBoost));
        _lightBright = new LightSpriteSet
        {
            Glow = normal.Glow != null ? Boost(normal.Glow, BrightBoost) : null,
            Streak = normal.Streak != null ? Boost(normal.Streak, BrightBoost) : null,
            Beams = beams,
        };
        return _lightBright;
    }

    private static SpriteData Boost(SpriteData sprite, double factor)
    {
        uint[] src = sprite.Pixels;
        uint[] dst = new uint[src.Length];
        for (int i = 0; i < src.Length; i++)
        {
            uint px = src[i];
            if (px == 0) continue;
            uint a = (uint)Math.Min(255.0, Math.Round(((px >> 24) & 0xFF) * factor));
            uint r = (uint)Math.Min(255.0, Math.Round(((px >> 16) & 0xFF) * factor));
            uint g = (uint)Math.Min(255.0, Math.Round(((px >> 8) & 0xFF) * factor));
            uint b = (uint)Math.Min(255.0, Math.Round((px & 0xFF) * factor));
            dst[i] = (a << 24) | (r << 16) | (g << 8) | b;
        }

        return new SpriteData(sprite.Width, sprite.Height, dst);
    }

    private static List<SpriteData> BoostList(List<SpriteData> list, double factor)
    {
        var result = new List<SpriteData>(list.Count);
        foreach (SpriteData sprite in list) result.Add(Boost(sprite, factor));
        return result;
    }

    /// <summary>深色壁纸下把浓墨重彩的墨色反相为浅墨(白墨),保证水墨主题在深色壁纸上依然清晰。</summary>
    private static SpriteData RecolorLightInk(SpriteData sprite)
    {
        uint[] src = sprite.Pixels;
        uint[] dst = new uint[src.Length];
        for (int i = 0; i < src.Length; i++)
        {
            uint px = src[i];
            uint alpha = px >> 24;
            if (alpha == 0) continue;

            double r = ((px >> 16) & 0xFF) * 255.0 / alpha;
            double g = ((px >> 8) & 0xFF) * 255.0 / alpha;
            double b = (px & 0xFF) * 255.0 / alpha;
            double lum = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
            double density = Math.Clamp((0.34 - lum) / 0.26, 0.0, 1.0);

            double lr = 205.0 + 50.0 * density;
            double lg = 220.0 + 32.0 * density;
            double lb = 238.0 + 17.0 * density;

            uint outR = (uint)Math.Min(255.0, alpha * lr / 255.0 + 0.5);
            uint outG = (uint)Math.Min(255.0, alpha * lg / 255.0 + 0.5);
            uint outB = (uint)Math.Min(255.0, alpha * lb / 255.0 + 0.5);
            dst[i] = (alpha << 24) | (outR << 16) | (outG << 8) | outB;
        }

        return new SpriteData(sprite.Width, sprite.Height, dst);
    }

    private static LightSpriteSet LoadLight()
    {
        var beams = new List<SpriteData>();
        for (int i = 1; i <= 3; i++)
        {
            SpriteData? beam = LoadResource($"pack://application:,,,/data/light/beam{i}.png");
            if (beam != null) beams.Add(beam);
        }

        return new LightSpriteSet
        {
            Glow = LoadResource("pack://application:,,,/data/light/glow.png"),
            Streak = LoadResource("pack://application:,,,/data/light/streak.png"),
            Beams = beams,
        };
    }

    public static IReadOnlyList<SpriteData> Mist => _mist ??= LoadMist();

    private static List<SpriteData> LoadMist() => LoadNumbered("mist", "mist", 4);

    private static List<SpriteData> LoadNumbered(string folder, string prefix, int count)
    {
        var list = new List<SpriteData>();
        for (int i = 1; i <= count; i++)
        {
            SpriteData? sprite = LoadResource($"pack://application:,,,/data/{folder}/{prefix}{i}.png");
            if (sprite != null) list.Add(sprite);
        }

        return list;
    }

    private static SpriteData? LoadResource(string uri)
    {
        try
        {
            var info = Application.GetResourceStream(new Uri(uri, UriKind.Absolute));
            if (info == null) return null;

            using Stream stream = info.Stream;
            BitmapDecoder decoder = BitmapDecoder.Create(stream,
                BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count == 0) return null;

            BitmapSource frame = decoder.Frames[0];
            BitmapSource source = frame.Format == PixelFormats.Bgra32
                ? frame
                : new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);

            int width = source.PixelWidth;
            int height = source.PixelHeight;
            if (width <= 0 || height <= 0) return null;

            var pixels = new uint[width * height];
            source.CopyPixels(pixels, width * 4, 0);

            // 资源 PNG 使用直通 alpha,渲染器按预乘 alpha 混合,这里做一次预乘。
            for (int i = 0; i < pixels.Length; i++)
            {
                uint pixel = pixels[i];
                uint alpha = pixel >> 24;
                if (alpha == 255) continue;
                if (alpha == 0)
                {
                    pixels[i] = 0;
                    continue;
                }

                uint red = (((pixel >> 16) & 0xFF) * alpha + 127) / 255;
                uint green = (((pixel >> 8) & 0xFF) * alpha + 127) / 255;
                uint blue = ((pixel & 0xFF) * alpha + 127) / 255;
                pixels[i] = (alpha << 24) | (red << 16) | (green << 8) | blue;
            }

            return new SpriteData(width, height, pixels);
        }
        catch
        {
            return null;
        }
    }
}
