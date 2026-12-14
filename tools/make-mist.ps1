param(
    [string]$OutDir = "$PSScriptRoot\..\src\DesktopFX\data\mist"
)

Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

public static class MistGen
{
    private struct Variant
    {
        public int seed;
        public float sx, sy, warp, thr0, thr1;
        public Variant(int seed, float sx, float sy, float warp, float thr0, float thr1)
        { this.seed = seed; this.sx = sx; this.sy = sy; this.warp = warp; this.thr0 = thr0; this.thr1 = thr1; }
    }

    private static readonly Variant[] Variants = new Variant[]
    {
        new Variant(211, 230f, 84f, 0.9f, 0.38f, 0.72f),
        new Variant(331, 280f, 92f, 1.1f, 0.40f, 0.74f),
        new Variant(457, 200f, 74f, 0.8f, 0.40f, 0.72f),
        new Variant(563, 310f, 104f, 1.2f, 0.38f, 0.72f),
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

    public static void Make(string dir)
    {
        Directory.CreateDirectory(dir);
        const int W = 1200, H = 480;
        const float GS = 1.875f; // design-space scale (W/640)
        for (int v = 0; v < Variants.Length; v++)
        {
            Variant var = Variants[v];
            int seed = var.seed;

            using (var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb))
            {
                BitmapData data = bmp.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                int stride = data.Stride;
                byte[] px = new byte[stride * H];

                for (int y = 0; y < H; y++)
                {
                    int row = y * stride;
                    float ny = y / (float)(H - 1);
                    float wy = Smooth(0f, 0.42f, ny) * Smooth(0f, 0.42f, 1f - ny);

                    for (int x = 0; x < W; x++)
                    {
                        float nx = x / (float)(W - 1);
                        float wx = Smooth(0f, 0.38f, nx) * Smooth(0f, 0.38f, 1f - nx);
                        float window = wx * wy;
                        float gx = x * GS;
                        float gy = y * GS;

                        // domain-warped horizontally stretched fbm for wispy mist
                        float q1 = Fbm(gx / 150f + 17.3f, gy / 90f + 4.2f, seed + 31, 3) - 0.5f;
                        float q2 = Fbm(gx / 150f + 3.7f, gy / 90f + 11.1f, seed + 67, 3) - 0.5f;
                        float u = gx / var.sx + q1 * var.warp;
                        float vv = gy / var.sy + q2 * var.warp * 0.65f;

                        float n = Fbm(u, vv, seed, 4);
                        float big = Fbm(gx / 250f, gy / 140f, seed + 17, 3);
                        float dens = n * 0.78f + big * 0.22f;

                        float wisp = Smooth(var.thr0, var.thr1, dens);
                        // low-contrast haze + wisps, multiplied by edge window (transparent borders)
                        float alpha = (wisp * 0.64f + (0.14f + 0.20f * big)) * window;
                        if (alpha <= 0.003f) continue;

                        float detail = Fbm(gx / 60f, gy / 40f, seed + 5, 2) - 0.5f;
                        float light = 0.60f + (n - 0.5f) * 0.66f + (0.45f - ny) * 0.22f + detail * 0.08f;
                        light = Clamp(light, 0.20f, 0.95f);

                        byte r = (byte)(198f + (255f - 198f) * light);
                        byte g = (byte)(214f + (254f - 214f) * light);
                        byte b = (byte)(234f + (255f - 234f) * light);
                        byte a = (byte)(Clamp(alpha, 0f, 1f) * 225f + 0.5f);

                        int p = row + x * 4;
                        px[p] = b; px[p + 1] = g; px[p + 2] = r; px[p + 3] = a;
                    }
                }

                Marshal.Copy(px, 0, data.Scan0, px.Length);
                bmp.UnlockBits(data);
                string path = Path.Combine(dir, "mist" + (v + 1) + ".png");
                bmp.Save(path, ImageFormat.Png);
            }
        }
    }
}
"@

[MistGen]::Make($OutDir)
Get-ChildItem $OutDir -Filter "mist*.png" | ForEach-Object { Write-Host ("wrote " + $_.FullName + " (" + $_.Length + " bytes)") }
