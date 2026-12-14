param(
    [string]$OutDir = "$PSScriptRoot\..\src\DesktopFX\data\light"
)

Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

public static class LightGen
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

    private static void MakeBeam(string path, int W, int H, int seed,
        float taper0, float taper1, float softPower, float alphaPeak, float noiseAmp, float meander)
    {
        int stride = W * 4;
        byte[] px = new byte[stride * H];
        for (int y = 0; y < H; y++)
        {
            float t = (y + 0.5f) / H;
            float halfW = taper0 + (taper1 - taper0) * Smooth(0f, 1f, t);
            float cx = (ValueNoise(t * 2.6f + 3.1f, 0.37f, seed + 5) - 0.5f) * 2f * meander * t;
            float nearFade = Smooth(0f, 0.035f, t);
            float farFade = (float)Math.Pow(1f - t, 1.15f);
            float lengthProfile = nearFade * farFade;
            int row = y * stride;

            for (int x = 0; x < W; x++)
            {
                float nx = (x + 0.5f) / W * 2f - 1f;
                float q = Math.Abs(nx - cx) / halfW;
                if (q >= 1f) continue;

                float profile = (float)Math.Pow(1f - q * q, softPower);
                float streak = Fbm(nx * 3.1f + seed * 0.11f, t * 2.4f + 1.7f, seed + 11, 3) - 0.5f;
                profile *= Clamp(1f + streak * noiseAmp, 0.35f, 1.55f);

                float alpha = profile * lengthProfile * alphaPeak;
                if (alpha <= 0.003f) continue;

                float heat = Clamp(profile * (1f - 0.45f * t), 0f, 1f);
                byte r = 255;
                byte g = (byte)(214f + 40f * heat);
                byte b = (byte)(150f + 88f * heat);
                byte a = (byte)(Clamp(alpha, 0f, 1f) * 255f + 0.5f);

                int p = row + x * 4;
                px[p] = b; px[p + 1] = g; px[p + 2] = r; px[p + 3] = a;
            }
        }
        WritePng(path, W, H, px, stride);
    }

    private static void MakeGlow(string path, int S)
    {
        int stride = S * 4;
        byte[] px = new byte[stride * S];
        for (int y = 0; y < S; y++)
        {
            float dy = (y + 0.5f) / S * 2f - 1f;
            int row = y * stride;
            for (int x = 0; x < S; x++)
            {
                float dx = (x + 0.5f) / S * 2f - 1f;
                float r = (float)Math.Sqrt(dx * dx + dy * dy);
                if (r >= 1f) continue;

                float core = (float)Math.Exp(-(r / 0.14f) * (r / 0.14f));
                float mid = (float)Math.Exp(-(r / 0.34f) * (r / 0.34f));
                float wide = (float)Math.Exp(-(r / 0.62f) * (r / 0.62f));
                float alpha = (0.55f * core + 0.30f * mid + 0.15f * wide) * Smooth(0f, 0.18f, 1f - r);
                alpha = Clamp(alpha * 1.15f, 0f, 1f) * 0.95f;
                if (alpha <= 0.002f) continue;

                float heat = Clamp(core + 0.5f * mid, 0f, 1f);
                byte red = 255;
                byte green = (byte)(214f + 38f * heat);
                byte blue = (byte)(150f + 88f * heat);
                byte a = (byte)(alpha * 255f + 0.5f);

                int p = row + x * 4;
                px[p] = blue; px[p + 1] = green; px[p + 2] = red; px[p + 3] = a;
            }
        }
        WritePng(path, S, S, px, stride);
    }

    public static void Make(string dir)
    {
        Directory.CreateDirectory(dir);
        MakeBeam(Path.Combine(dir, "beam1.png"), 192, 1152, 101, 0.50f, 0.96f, 1.9f, 0.82f, 0.50f, 0.18f);
        MakeBeam(Path.Combine(dir, "beam2.png"), 192, 1152, 211, 0.42f, 0.90f, 2.3f, 0.86f, 0.60f, 0.25f);
        MakeBeam(Path.Combine(dir, "beam3.png"), 192, 1152, 337, 0.62f, 0.98f, 1.6f, 0.70f, 0.42f, 0.14f);
        MakeBeam(Path.Combine(dir, "streak.png"), 128, 1152, 419, 0.22f, 0.78f, 2.0f, 0.90f, 0.45f, 0.22f);
        MakeGlow(Path.Combine(dir, "glow.png"), 512);
    }
}
"@

[LightGen]::Make($OutDir)
Get-ChildItem $OutDir -Filter "*.png" | ForEach-Object { Write-Host ("wrote " + $_.FullName + " (" + $_.Length + " bytes)") }
