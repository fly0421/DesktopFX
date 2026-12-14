param(
    [string]$OutDir = "$PSScriptRoot\..\src\DesktopFX\data\ink"
)

Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

public static class InkGen
{
    private static float Hash(int x, int y, int seed)
    {
        uint h = (uint)(x * 374761393 + y * 668265263 + seed * 144665 + 1274126177);
        h = (h ^ (h >> 13)) * 1274126177u;
        h ^= h >> 16;
        return (h & 0xFFFFFF) / (float)0xFFFFFF;
    }

    private static float ValueNoise(float x, float y, int seed)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
        float fx = x - xi, fy = y - yi;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        float a = Hash(xi, yi, seed), b = Hash(xi + 1, yi, seed);
        float c = Hash(xi, yi + 1, seed), d = Hash(xi + 1, yi + 1, seed);
        return (a + (b - a) * fx) + ((c + (d - c) * fx) - (a + (b - a) * fx)) * fy;
    }

    private static float Fbm(float x, float y, int seed, int octaves)
    {
        float sum = 0f, amp = 0.5f, freq = 1f;
        for (int i = 0; i < octaves; i++)
        {
            sum += ValueNoise(x * freq, y * freq, seed + i * 131) * amp;
            freq *= 2f; amp *= 0.5f;
        }
        return sum;
    }

    private static float Smooth(float edge0, float edge1, float x)
    {
        float t = (x - edge0) / (edge1 - edge0);
        if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
        return t * t * (3f - 2f * t);
    }

    private static float Clamp(float v, float lo, float hi) { return v < lo ? lo : (v > hi ? hi : v); }

    private static void MakeInk(string path, int W, int H, int seed, float warp, float noiseAmp, float streakX)
    {
        int stride = W * 4;
        byte[] px = new byte[stride * H];
        for (int y = 0; y < H; y++)
        {
            float ny = (y + 0.5f) / H * 2f - 1f;
            int row = y * stride;
            for (int x = 0; x < W; x++)
            {
                float nx = (x + 0.5f) / W * 2f - 1f;
                float edge = 1f - Math.Max(Math.Abs(nx), Math.Abs(ny));
                float fade = Smooth(0f, 0.14f, edge);
                if (fade <= 0.001f) continue;

                float sx = nx * streakX;
                float q1 = Fbm(sx * 1.5f + 3.1f, ny * 1.5f + 7.4f, seed + 3, 3) - 0.5f;
                float q2 = Fbm(sx * 1.5f + 9.3f, ny * 1.5f + 1.8f, seed + 19, 3) - 0.5f;
                float wx = nx + q1 * warp;
                float wy = ny + q2 * warp;

                float n = Fbm(wx * streakX * 2.1f + 5f, wy * 2.1f + 2f, seed, 5);
                float n2 = Fbm(wx * streakX * 4.6f + 2f, wy * 4.6f + 8f, seed + 41, 3) - 0.5f;

                float rW = (float)Math.Sqrt(wx * wx + wy * wy);
                float F = (1f - rW) + (n - 0.5f) * noiseAmp + n2 * noiseAmp * 0.42f;

                float body = Smooth(0f, 0.40f, F);
                float core = Smooth(0.32f, 0.78f, F);
                float alpha = (body * 0.72f + core * 0.28f) * fade;

                float gran = Fbm(nx * streakX * 13f, ny * 13f, seed + 63, 2) - 0.5f;
                alpha *= Clamp(0.90f + gran * 0.24f, 0.45f, 1.15f);
                alpha = Clamp(alpha, 0f, 1f) * 0.84f;
                if (alpha <= 0.003f) continue;

                // dilute ink at the fringe, dense black ink in the core
                float dark = Smooth(0.25f, 0.80f, F);
                float r = 66f + (14f - 66f) * dark;
                float g = 72f + (15f - 72f) * dark;
                float b = 84f + (21f - 84f) * dark;
                byte a = (byte)(alpha * 255f + 0.5f);

                int p = row + x * 4;
                px[p] = (byte)b; px[p + 1] = (byte)g; px[p + 2] = (byte)r; px[p + 3] = a;
            }
        }
        WritePng(path, W, H, px, stride);
    }

    private static void WritePng(string path, int W, int H, byte[] bgra, int stride)
    {
        using (var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb))
        {
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            for (int y = 0; y < H; y++)
            {
                Marshal.Copy(bgra, y * stride, IntPtr.Add(data.Scan0, y * data.Stride), stride);
            }
            bmp.UnlockBits(data);
            bmp.Save(path, ImageFormat.Png);
        }
    }

    public static void Make(string dir)
    {
        Directory.CreateDirectory(dir);
        MakeInk(Path.Combine(dir, "ink1.png"), 512, 512, 11, 0.85f, 1.00f, 1.0f);
        MakeInk(Path.Combine(dir, "ink2.png"), 512, 512, 29, 1.10f, 1.10f, 1.0f);
        MakeInk(Path.Combine(dir, "ink3.png"), 512, 512, 53, 0.70f, 1.20f, 1.0f);
        MakeInk(Path.Combine(dir, "ink4.png"), 768, 384, 71, 0.90f, 1.05f, 0.72f);
        MakeInk(Path.Combine(dir, "ink5.png"), 768, 448, 97, 1.00f, 1.12f, 0.80f);
    }
}
"@

[InkGen]::Make($OutDir)
Get-ChildItem $OutDir -Filter "ink*.png" | ForEach-Object { Write-Host ("wrote " + $_.FullName + " (" + $_.Length + " bytes)") }
