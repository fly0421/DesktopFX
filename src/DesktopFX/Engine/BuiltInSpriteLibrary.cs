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
    private static List<SpriteData>? _ink;
    private static List<SpriteData>? _nebula;
    private static List<SpriteData>? _aurora;
    private static List<SpriteData>? _ripples;
    private static LightSpriteSet? _light;

    public static IReadOnlyList<SpriteData> Ink => _ink ??= LoadNumbered("ink", "ink", 5);

    public static IReadOnlyList<SpriteData> Nebula => _nebula ??= LoadNumbered("nebula", "nebula", 4);

    public static IReadOnlyList<SpriteData> Aurora => _aurora ??= LoadNumbered("aurora", "aurora", 3);

    public static IReadOnlyList<SpriteData> Ripples => _ripples ??= LoadNumbered("ripples", "ripple", 1);

    public static LightSpriteSet Light => _light ??= LoadLight();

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
