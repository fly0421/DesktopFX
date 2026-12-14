param(
    [string]$OutDir = "$PSScriptRoot\..\src\DesktopFX\data\aurora"
)

Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

public static class AuroraGen
{
    private struct Palette
    {
        public int seed;
        public float topR, topG, topB;
        public float midR, midG, midB;
        public float botR, botG, botB;
        public Palette(int seed, float topR, float topG, float topB, float midR, float midG, float midB, float botR, float botG, float botB)
        {
            this.seed = seed;
            this.topR = topR; this.topG = topG; this.topB = topB;
            this.midR = midR; this.midG = midG; this.midB = midB;
            this.botR = botR; this.botG = botG; this.botB = botB;
        }
    }

    private static readonly Palette[] Variants = new Palette[]
    {
        new Palette(23,  150, 75, 255,   40, 220, 190,   70, 255, 150),
        new Palette(47,   110, 90, 255,  40, 205, 235,   80, 255, 190),
        new Palette(89,  225, 80, 255,   50, 235, 200,  150, 255, 130),
    };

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
    private static float Mix(float a, float b, float t) { return a + (b - a) * t; }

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

    private static void MakeAurora(string path, int W, int H, Palette pal)
    {
        int seed = pal.seed;
        int stride = W * 4;
        byte[] px = new byte[stride * H];

        float[] center = new float[W];
        float[] band = new float[W];
        for (int x = 0; x < W; x++)
        {
            float nx = (x + 0.5f) / W;
            float ph = (float)(nx * Math.PI * 2.0);
            center[x] = 0.70f + 0.09f * (float)Math.Sin(ph * 0.9f + seed * 0.7f)
                              + 0.045f * (float)Math.Sin(ph * 2.3f + seed * 1.9f)
                              + 0.03f * (Fbm(nx * 5.5f + seed, 0.5f, seed + 3, 3) - 0.5f);
            band[x] = 0.62f + 0.10f * (float)Math.Sin(ph * 0.55f + seed * 0.4f)
                             + 0.06f * (Fbm(nx * 3.1f + 4.2f, 1.5f, seed + 7, 3) - 0.5f);
        }

        for (int y = 0; y < H; y++)
        {
            float ny = (y + 0.5f) / H;
            int row = y * stride;
            for (int x = 0; x < W; x++)
            {
                float nx = (x + 0.5f) / W;
                float top = center[x] - band[x];
                float t = (ny - top) / band[x];
                if (t <= 0.04f || t >= 0.999f) continue;

                float hfade = Smooth(0f, 0.12f, nx) * Smooth(0f, 0.12f, 1f - nx);

                // bright lower hem, long rays fading upward
                float profile = (float)Math.Pow(t, 0.9f) * Smooth(1.0f, 0.88f, t);

                float r1 = Fbm(nx * 22f + seed * 0.13f, ny * 0.9f + seed, seed + 13, 4);
                float r2 = Fbm(nx * 48f + seed * 0.21f, ny * 1.8f + seed * 2f, seed + 17, 3);
                float rays = Smooth(0.26f, 0.74f, r1) * 0.72f + Smooth(0.30f, 0.70f, r2) * 0.28f;
                float rayMod = 0.26f + 1.08f * rays;

                float b = Fbm(nx * 3.3f + seed * 0.17f, 1.7f, seed + 9, 3);
                float bundle = 0.42f + 1.02f * Smooth(0.28f, 0.72f, b);

                float alpha = profile * rayMod * bundle * hfade * 0.86f;
                if (alpha <= 0.003f) continue;

                float r, g, bl;
                if (t > 0.45f)
                {
                    float k = Clamp((t - 0.45f) / 0.40f, 0f, 1f);
                    r = Mix(pal.midR, pal.botR, k);
                    g = Mix(pal.midG, pal.botG, k);
                    bl = Mix(pal.midB, pal.botB, k);
                }
                else
                {
                    float k = t / 0.45f;
                    r = Mix(pal.topR, pal.midR, k);
                    g = Mix(pal.topG, pal.midG, k);
                    bl = Mix(pal.topB, pal.midB, k);
                }

                float hem = Smooth(0.70f, 0.84f, t) * Smooth(0.99f, 0.90f, t) * 0.38f;
                r = Mix(r, 235f, hem);
                g = Mix(g, 255f, hem);
                bl = Mix(bl, 235f, hem);

                float bright = 0.78f + 0.32f * rays;
                r = Clamp(r * bright, 0f, 255f);
                g = Clamp(g * bright, 0f, 255f);
                bl = Clamp(bl * bright, 0f, 255f);

                float a = Clamp(alpha, 0f, 1f);
                byte ia = (byte)(a * 255f + 0.5f);

                int p = row + x * 4;
                px[p] = (byte)bl; px[p + 1] = (byte)g; px[p + 2] = (byte)r; px[p + 3] = ia;
            }
        }
        WritePng(path, W, H, px, stride);
    }

    public static void Make(string dir)
    {
        Directory.CreateDirectory(dir);
        for (int i = 0; i < Variants.Length; i++)
        {
            MakeAurora(Path.Combine(dir, "aurora" + (i + 1) + ".png"), 1024, 512, Variants[i]);
        }
    }
}
"@

[AuroraGen]::Make($OutDir)
Get-ChildItem $OutDir -Filter "aurora*.png" | ForEach-Object { Write-Host ("wrote " + $_.FullName + " (" + $_.Length + " bytes)") }
