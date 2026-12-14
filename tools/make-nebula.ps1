param(
    [string]$OutDir = "$PSScriptRoot\..\src\DesktopFX\data\nebula"
)

Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

public static class NebulaGen
{
    private struct Palette
    {
        public int seed;
        public float lowR, lowG, lowB;
        public float midR, midG, midB;
        public float highR, highG, highB;
        public float hotR, hotG, hotB;
        public Palette(int seed,
            float lowR, float lowG, float lowB,
            float midR, float midG, float midB,
            float highR, float highG, float highB,
            float hotR, float hotG, float hotB)
        {
            this.seed = seed;
            this.lowR = lowR; this.lowG = lowG; this.lowB = lowB;
            this.midR = midR; this.midG = midG; this.midB = midB;
            this.highR = highR; this.highG = highG; this.highB = highB;
            this.hotR = hotR; this.hotG = hotG; this.hotB = hotB;
        }
    }

    private static readonly Palette[] Variants = new Palette[]
    {
        new Palette(113,  72,38,165,   210,60,200,   70,180,255,   255,228,255),
        new Palette(227,  48,50,170,   235,70,150,   95,120,255,   255,232,238),
        new Palette(349,  20,120,150,   50,210,220,  140,80,230,   240,255,255),
        new Palette(461,  64,44,170,   238,72,168,  255,162,104,   255,242,226),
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

    private static void MakeNebula(string path, int W, int H, Palette pal)
    {
        int seed = pal.seed;
        int stride = W * 4;
        byte[] px = new byte[stride * H];
        for (int y = 0; y < H; y++)
        {
            float ny = (y + 0.5f) / H * 2f - 1f;
            int row = y * stride;
            for (int x = 0; x < W; x++)
            {
                float nx = (x + 0.5f) / W * 2f - 1f;

                // soft oval window so every border pixel is transparent
                float box = 1f - Math.Max(Math.Abs(nx), Math.Abs(ny));
                float oval = 1f - (float)Math.Sqrt(nx * nx * 0.82f + ny * ny * 0.95f);
                float window = Smooth(0f, 0.13f, box) * Smooth(0f, 0.42f, oval);
                if (window <= 0.001f) continue;

                float q1 = Fbm(nx * 1.3f + 2.1f, ny * 1.3f + 6.4f, seed + 3, 3) - 0.5f;
                float q2 = Fbm(nx * 1.3f + 8.7f, ny * 1.3f + 1.3f, seed + 19, 3) - 0.5f;
                float wx = nx + q1 * 1.15f;
                float wy = ny + q2 * 1.15f;

                float f1 = Fbm(wx * 1.9f + 3f, wy * 1.9f + 5f, seed, 5);
                float f2 = Fbm(wx * 3.7f + 1f, wy * 3.7f + 9f, seed + 41, 4);
                float ridgeN = Fbm(wx * 2.6f + 7f, wy * 2.6f + 2f, seed + 77, 4);
                float ridge = 1f - Math.Abs(2f * ridgeN - 1f);
                ridge *= ridge;

                float dens = f1 * 0.62f + f2 * 0.18f + ridge * 0.20f;
                float shape = Smooth(0.36f, 0.60f, dens);

                // dark dust lanes cutting through the clouds
                float laneN = Fbm(wx * 2.4f + 13f, wy * 2.4f + 6f, seed + 113, 4);
                float lane = Smooth(0.42f, 0.30f, laneN);
                shape *= 1f - lane * 0.55f;

                float alpha = shape * window;
                if (alpha <= 0.003f) continue;

                float t1 = Fbm(wx * 1.15f + 21f, wy * 1.15f + 4f, seed + 151, 3);
                float r, g, b;
                if (t1 < 0.5f)
                {
                    float k = t1 * 2f;
                    r = Mix(pal.lowR, pal.midR, k);
                    g = Mix(pal.lowG, pal.midG, k);
                    b = Mix(pal.lowB, pal.midB, k);
                }
                else
                {
                    float k = (t1 - 0.5f) * 2f;
                    r = Mix(pal.midR, pal.highR, k);
                    g = Mix(pal.midG, pal.highG, k);
                    b = Mix(pal.midB, pal.highB, k);
                }

                float core = Smooth(0.46f, 0.80f, dens);
                float hot = core * core * 0.55f;
                r = Mix(r, pal.hotR, hot);
                g = Mix(g, pal.hotG, hot);
                b = Mix(b, pal.hotB, hot);

                float bright = 0.56f + 0.60f * Smooth(0.40f, 0.78f, dens);
                r = Clamp(r * bright, 0f, 255f);
                g = Clamp(g * bright, 0f, 255f);
                b = Clamp(b * bright, 0f, 255f);

                float a = Clamp(alpha * 1.02f, 0f, 1f) * 0.95f;
                byte ia = (byte)(a * 255f + 0.5f);

                int p = row + x * 4;
                px[p] = (byte)b; px[p + 1] = (byte)g; px[p + 2] = (byte)r; px[p + 3] = ia;
            }
        }
        WritePng(path, W, H, px, stride);
    }

    public static void Make(string dir)
    {
        Directory.CreateDirectory(dir);
        for (int i = 0; i < Variants.Length; i++)
        {
            MakeNebula(Path.Combine(dir, "nebula" + (i + 1) + ".png"), 768, 512, Variants[i]);
        }
    }
}
"@

[NebulaGen]::Make($OutDir)
Get-ChildItem $OutDir -Filter "nebula*.png" | ForEach-Object { Write-Host ("wrote " + $_.FullName + " (" + $_.Length + " bytes)") }
