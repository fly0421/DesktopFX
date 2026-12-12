using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopFX.Engine;
using DesktopFX.Models;

namespace DesktopFX.Services;

/// <summary>
/// 管理 %AppData%\DesktopFX\particles 下的 PNG 粒子图片。
/// </summary>
public sealed class SpriteStore
{
    private const int MaxSide = 512;

    private readonly List<SpriteData> _sprites = new();

    public static string Folder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "DesktopFX", "particles");

    public IReadOnlyList<SpriteData> Sprites => _sprites;

    public int Count => _sprites.Count;

    public void Reload()
    {
        _sprites.Clear();

        try
        {
            Directory.CreateDirectory(Folder);
            foreach (string file in Directory.EnumerateFiles(Folder, "*.png"))
            {
                SpriteData? sprite = Load(file);
                if (sprite != null)
                {
                    _sprites.Add(sprite);
                }
            }
        }
        catch
        {
            // 忽略损坏目录/图片
        }
    }

    public static SpriteData? Load(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            BitmapDecoder decoder = BitmapDecoder.Create(
                stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count == 0) return null;

            BitmapSource frame = decoder.Frames[0];
            int width = frame.PixelWidth;
            int height = frame.PixelHeight;
            if (width <= 0 || height <= 0) return null;

            if (Math.Max(width, height) > MaxSide)
            {
                double scale = MaxSide / (double)Math.Max(width, height);
                frame = new TransformedBitmap(frame, new ScaleTransform(scale, scale));
            }

            BitmapSource source = frame.Format == PixelFormats.Bgra32
                ? frame
                : new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);

            int pixelWidth = source.PixelWidth;
            int pixelHeight = source.PixelHeight;
            var pixels = new uint[pixelWidth * pixelHeight];
            source.CopyPixels(pixels, pixelWidth * 4, 0);

            // 转成预乘 Alpha
            for (int i = 0; i < pixels.Length; i++)
            {
                uint pixel = pixels[i];
                uint alpha = pixel >> 24;
                if (alpha == 255) continue;

                uint red = ((pixel >> 16) & 0xFF) * alpha / 255;
                uint green = ((pixel >> 8) & 0xFF) * alpha / 255;
                uint blue = (pixel & 0xFF) * alpha / 255;
                pixels[i] = (alpha << 24) | (red << 16) | (green << 8) | blue;
            }

            return new SpriteData(pixelWidth, pixelHeight, pixels);
        }
        catch
        {
            return null;
        }
    }

    public int ImportFiles(IEnumerable<string> files)
    {
        Directory.CreateDirectory(Folder);
        int added = 0;

        foreach (string file in files)
        {
            try
            {
                string name = Path.GetFileName(file);
                if (!name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) continue;

                string target = Path.Combine(Folder, name);
                int index = 1;
                while (File.Exists(target))
                {
                    target = Path.Combine(Folder,
                        $"{Path.GetFileNameWithoutExtension(name)}_{index++}.png");
                }

                File.Copy(file, target);
                added++;
            }
            catch
            {
                // 跳过无法复制的文件
            }
        }

        return added;
    }

    public void Clear()
    {
        try
        {
            foreach (string file in Directory.EnumerateFiles(Folder, "*.png"))
            {
                File.Delete(file);
            }
        }
        catch
        {
            // 忽略
        }
    }
}
