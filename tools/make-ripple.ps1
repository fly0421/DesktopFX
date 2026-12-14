param(
    [string]$OutDir = "$PSScriptRoot\..\src\DesktopFX\data\ripples"
)

Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

public static class RippleGen
{
    public static void Make(string path, int S)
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

                float ang = (float)Math.Atan2(dy, dx);
                float sheen = 0.86f + 0.14f * (float)Math.Cos(ang - 0.7f);

                float ring1 = (float)Math.Exp(-Square((r - 0.80f) / 0.050f));
                float ring2 = (float)Math.Exp(-Square((r - 0.56f) / 0.042f)) * 0.42f;
                float ring3 = (float)Math.Exp(-Square((r - 0.34f) / 0.034f)) * 0.20f;
                float halo = (float)Math.Exp(-Square((r - 0.80f) / 0.13f)) * 0.22f;
                float fill = Math.Max(0f, 1f - r) * 0.05f;

                float edge = Smooth(1.0f, 0.92f, r) * Smooth(0.0f, 0.05f, r);
                float alpha = (ring1 + ring2 + ring3 + halo + fill) * sheen * edge * 0.92f;
                if (alpha <= 0.003f) continue;

                float glow = Clamp(ring1 + halo * 1.2f, 0f, 1f);
                float red = 165f + (240f - 165f) * glow;
                float green = 220f + (250f - 220f) * glow;
                float blue = 255f;
                byte a = (byte)(Clamp(alpha, 0f, 1f) * 255f + 0.5f);

                int p = row + x * 4;
                px[p] = (byte)blue; px[p + 1] = (byte)green; px[p + 2] = (byte)red; px[p + 3] = a;
            }
        }
        WritePng(path, S, S, px, stride);
    }

    private static float Square(float v) { return v * v; }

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
}
"@

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
[RippleGen]::Make((Join-Path $OutDir "ripple1.png"), 384)
Get-ChildItem $OutDir -Filter "ripple*.png" | ForEach-Object { Write-Host ("wrote " + $_.FullName + " (" + $_.Length + " bytes)") }
