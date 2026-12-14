using System;
using System.Collections.Generic;
using System.Windows;
using DesktopFX.Engine;

namespace DesktopFX.Rendering;

internal enum GlowFilter
{
    All,
    Only,
    Exclude,
}

/// <summary>
/// 直接把粒子画进 WriteableBitmap 的 BGRA 缓冲区(Pbgra32,预乘 Alpha)。
/// </summary>
internal static unsafe class PixelPainter
{
    public static Rect Draw(
        uint* buffer,
        int width,
        int height,
        int stride,
        double scale,
        double sizeScale,
        double opacity,
        IReadOnlyList<Particle> ambient,
        IReadOnlyList<Particle> trails,
        Particle? pet = null,
        double offsetX = 0,
        double offsetY = 0,
        GlowFilter glowFilter = GlowFilter.All,
        IReadOnlyList<Particle>? texts = null,
        double tintR = 1.0,
        double tintG = 1.0,
        double tintB = 1.0,
        double opacityMultiplier = 1.0)
    {
        Rect dirty = Rect.Empty;

        for (int i = 0; i < ambient.Count; i++)
        {
            if (!IncludeShape(ambient[i].Shape, glowFilter)) continue;

            dirty = Rect.Union(dirty, DrawParticle(buffer, width, height, stride, scale, sizeScale,
                opacity, ambient[i], offsetX, offsetY, tintR, tintG, tintB, opacityMultiplier));
        }

        for (int i = 0; i < trails.Count; i++)
        {
            if (!IncludeShape(trails[i].Shape, glowFilter)) continue;

            dirty = Rect.Union(dirty, DrawParticle(buffer, width, height, stride, scale, sizeScale,
                opacity, trails[i], offsetX, offsetY, tintR, tintG, tintB, opacityMultiplier));
        }

        if (texts != null)
        {
            for (int i = 0; i < texts.Count; i++)
            {
                if (!IncludeShape(texts[i].Shape, glowFilter)) continue;

                dirty = Rect.Union(dirty, DrawParticle(buffer, width, height, stride, scale, sizeScale,
                    opacity, texts[i], offsetX, offsetY, tintR, tintG, tintB, opacityMultiplier));
            }
        }

        if (pet != null && IncludeShape(pet.Shape, glowFilter))
        {
            dirty = Rect.Union(dirty, DrawParticle(buffer, width, height, stride, scale, sizeScale,
                opacity, pet, offsetX, offsetY, tintR, tintG, tintB, opacityMultiplier));
        }

        return dirty;
    }

    private static uint TintColor(uint color, double tintR, double tintG, double tintB)
    {
        if (tintR >= 0.999 && tintG >= 0.999 && tintB >= 0.999)
        {
            return color;
        }

        uint r = (uint)Math.Clamp((int)(((color >> 16) & 0xFF) * tintR), 0, 255);
        uint g = (uint)Math.Clamp((int)(((color >> 8) & 0xFF) * tintG), 0, 255);
        uint b = (uint)Math.Clamp((int)((color & 0xFF) * tintB), 0, 255);
        return (color & 0xFF000000) | (r << 16) | (g << 8) | b;
    }

    internal static bool IncludeShape(ShapeKind shape, GlowFilter filter)
    {
        bool isGlow = shape == ShapeKind.Glow;
        bool isFog = shape == ShapeKind.SpriteSoft;
        return filter switch
        {
            GlowFilter.Only => isGlow,
            GlowFilter.Exclude => !isGlow && !isFog,
            _ => true,
        };
    }

    private static Rect DrawParticle(
        uint* buffer, int width, int height, int stride,
        double scale, double sizeScale, double opacity, Particle p,
        double offsetX, double offsetY,
        double tintR, double tintG, double tintB, double opacityMultiplier)
    {
        double cx = p.X * scale + offsetX;
        double cy = p.Y * scale + offsetY;
        double r = Math.Max(0.6, p.Size * Math.Max(0.1, sizeScale) * scale);
        double alpha = Math.Clamp(p.Alpha * opacity * opacityMultiplier, 0, 1);
        uint color = TintColor(p.Color, tintR, tintG, tintB);

        if (alpha <= 0.004) return Rect.Empty;

        return p.Shape switch
        {
            ShapeKind.Streak => DrawStreak(buffer, width, height, stride, cx, cy, r, p.VX, p.VY, scale, color, alpha),
            ShapeKind.Petal => DrawEllipse(buffer, width, height, stride, cx, cy, r, r * 0.62, p.Rotation, color, alpha),
            ShapeKind.Leaf => DrawEllipse(buffer, width, height, stride, cx, cy, r * 0.55, r, p.Rotation, color, alpha),
            ShapeKind.Glow => DrawGlow(buffer, width, height, stride, cx, cy, r, color, alpha),
            ShapeKind.Sparkle => DrawSparkle(buffer, width, height, stride, cx, cy, r, color, alpha),
            ShapeKind.Ring => DrawRing(buffer, width, height, stride, cx, cy, r, color, alpha),
            ShapeKind.Rect => DrawRectangle(buffer, width, height, stride, cx, cy, r, p.Rotation, color, alpha),
            ShapeKind.Snowflake => DrawSnowflake(buffer, width, height, stride, cx, cy, r, p.Rotation, color, alpha),
            ShapeKind.Band => DrawBand(buffer, width, height, stride, cx, cy, r, p.Rotation, color, alpha),
            ShapeKind.Cloud => DrawCloud(buffer, width, height, stride, cx, cy, r, p, color, alpha),
            ShapeKind.Butterfly => DrawButterfly(buffer, width, height, stride, cx, cy, r, p, color, alpha),
            ShapeKind.Jellyfish => DrawJellyfish(buffer, width, height, stride, cx, cy, r, p, color, alpha),
            ShapeKind.Bolt => DrawBolt(buffer, width, height, stride, cx, cy, r, p, color, alpha),
            ShapeKind.Ribbon => DrawRibbon(buffer, width, height, stride, cx, cy, r, p.Rotation, color, alpha),
            ShapeKind.Sprite => DrawSprite(buffer, width, height, stride, cx, cy, r, p, color, alpha),
            ShapeKind.SpriteSoft => DrawSprite(buffer, width, height, stride, cx, cy, r, p, color, alpha),
            _ => DrawDot(buffer, width, height, stride, cx, cy, r, color, alpha),
        };
    }

    private static Rect DrawDot(
        uint* buffer, int width, int height, int stride,
        double cx, double cy, double radius, uint color, double alpha)
    {
        if (!Clip(cx, cy, radius, width, height, out int x0, out int y0, out int x1, out int y1))
            return Rect.Empty;

        double inv = 1.0 / (radius * radius);

        for (int y = y0; y <= y1; y++)
        {
            double dy = y + 0.5 - cy;
            uint* row = buffer + y * stride;

            for (int x = x0; x <= x1; x++)
            {
                double dx = x + 0.5 - cx;
                double d2 = (dx * dx + dy * dy) * inv;
                if (d2 >= 1) continue;

                double coverage = 1 - d2;
                coverage *= coverage;
                Blend(row + x, color, coverage * alpha);
            }
        }

        return Box(x0, y0, x1, y1);
    }

    private const int FalloffSize = 1024;
    private static readonly float[] Falloff13 = BuildFalloff(1.3);
    private static readonly float[] Falloff22 = BuildFalloff(2.2);

    private static float[] BuildFalloff(double power)
    {
        var table = new float[FalloffSize + 1];
        for (int i = 0; i <= FalloffSize; i++)
        {
            table[i] = (float)Math.Pow(i / (double)FalloffSize, power);
        }

        return table;
    }

    private static Rect DrawGlow(
        uint* buffer, int width, int height, int stride,
        double cx, double cy, double radius, uint color, double alpha)
    {
        Rect halo = DrawSoftCircle(buffer, width, height, stride, cx, cy,
            radius * 2.6, color, alpha * 0.35, 2.2);
        Rect core = DrawSoftCircle(buffer, width, height, stride, cx, cy,
            radius, color, alpha, 1.3);
        return Rect.Union(halo, core);
    }

    private static Rect DrawSoftCircle(
        uint* buffer, int width, int height, int stride,
        double cx, double cy, double radius, uint color, double alpha, double power)
    {
        int colorAlpha = (int)((color >> 24) & 0xFF);
        if (colorAlpha <= 0 || alpha <= 0) return Rect.Empty;

        // 外圈覆盖率低到混合后为 0 的像素不必绘制,直接收缩采样半径
        double minCoverage = 1.0 / colorAlpha - 0.5 / 255.0;
        if (minCoverage <= 0) minCoverage = 0;

        double tMin = Math.Pow(Math.Min(1.0, minCoverage / alpha), 1.0 / power);
        if (tMin >= 1.0) return Rect.Empty;

        double visibleRadius = radius * Math.Sqrt(1.0 - tMin);
        if (!Clip(cx, cy, visibleRadius, width, height, out int x0, out int y0, out int x1, out int y1))
            return Rect.Empty;

        double inv = 1.0 / (radius * radius);
        float[]? lut = Math.Abs(power - 1.3) < 0.01 ? Falloff13
            : Math.Abs(power - 2.2) < 0.01 ? Falloff22
            : null;

        for (int y = y0; y <= y1; y++)
        {
            double dy = y + 0.5 - cy;
            double dy2 = dy * dy;
            uint* row = buffer + y * stride;

            double dx = x0 + 0.5 - cx;
            double d2 = (dx * dx + dy2) * inv;
            double d2Step = (2 * dx + 1) * inv;
            double d2Step2 = 2 * inv;

            for (int x = x0; x <= x1; x++)
            {
                if (d2 < 1)
                {
                    double t = 1 - d2;
                    double coverage;
                    if (lut != null)
                    {
                        int index = (int)(t * FalloffSize);
                        if (index < 0) index = 0;
                        else if (index > FalloffSize) index = FalloffSize;
                        coverage = lut[index];
                    }
                    else
                    {
                        coverage = Math.Pow(t, power);
                    }

                    coverage *= alpha;
                    if (coverage > 0) Blend(row + x, color, coverage);
                }

                d2 += d2Step;
                d2Step += d2Step2;
            }
        }

        return Box(x0, y0, x1, y1);
    }

    private static Rect DrawEllipse(
        uint* buffer, int width, int height, int stride,
        double cx, double cy, double rx, double ry, double rotation, uint color, double alpha)
    {
        double reach = Math.Max(rx, ry);
        if (!Clip(cx, cy, reach, width, height, out int x0, out int y0, out int x1, out int y1))
            return Rect.Empty;

        double cos = Math.Cos(rotation);
        double sin = Math.Sin(rotation);
        double invRx = 1.0 / (rx * rx);
        double invRy = 1.0 / (ry * ry);

        for (int y = y0; y <= y1; y++)
        {
            double dy = y + 0.5 - cy;
            uint* row = buffer + y * stride;

            for (int x = x0; x <= x1; x++)
            {
                double dx = x + 0.5 - cx;
                double tx = dx * cos + dy * sin;
                double ty = -dx * sin + dy * cos;
                double d2 = tx * tx * invRx + ty * ty * invRy;
                if (d2 >= 1) continue;

                double coverage = Math.Sqrt(1 - d2);
                Blend(row + x, color, coverage * alpha);
            }
        }

        return Box(x0, y0, x1, y1);
    }

    private static Rect DrawStreak(
        uint* buffer, int width, int height, int stride,
        double cx, double cy, double radius, double vx, double vy, double scale,
        uint color, double alpha)
    {
        double speedPx = Math.Sqrt(vx * vx + vy * vy) * scale;
        double length = Math.Clamp(speedPx * 0.032, 2, 42 * scale);

        double dirX = 0;
        double dirY = 1;
        double magnitude = Math.Sqrt(vx * vx + vy * vy);
        if (magnitude > 0.0001)
        {
            dirX = vx / magnitude;
            dirY = vy / magnitude;
        }

        double ax = cx - dirX * length;
        double ay = cy - dirY * length;
        double bx = cx;
        double by = cy;

        if (!Clip((ax + bx) / 2, (ay + by) / 2, length / 2 + radius, width, height,
                out int x0, out int y0, out int x1, out int y1))
            return Rect.Empty;

        double abx = bx - ax;
        double aby = by - ay;
        double abLen2 = abx * abx + aby * aby;

        for (int y = y0; y <= y1; y++)
        {
            uint* row = buffer + y * stride;
            double py = y + 0.5;

            for (int x = x0; x <= x1; x++)
            {
                double px = x + 0.5;
                double t = abLen2 > 0.0001
                    ? ((px - ax) * abx + (py - ay) * aby) / abLen2
                    : 0;
                t = Math.Clamp(t, 0, 1);

                double dx = px - (ax + abx * t);
                double dy = py - (ay + aby * t);
                double dist = Math.Sqrt(dx * dx + dy * dy);

                if (dist >= radius) continue;

                double coverage = 1 - dist / radius;
                coverage *= coverage;
                Blend(row + x, color, coverage * alpha);
            }
        }

        return Box(x0, y0, x1, y1);
    }

    private static Rect DrawSparkle(
        uint* buffer, int width, int height, int stride,
        double cx, double cy, double radius, uint color, double alpha)
    {
        double reach = radius * 1.6;
        if (!Clip(cx, cy, reach, width, height, out int x0, out int y0, out int x1, out int y1))
            return Rect.Empty;

        for (int y = y0; y <= y1; y++)
        {
            uint* row = buffer + y * stride;
            double ay = Math.Abs(y + 0.5 - cy) / reach;

            for (int x = x0; x <= x1; x++)
            {
                double ax = Math.Abs(x + 0.5 - cx) / reach;
                if (ax > 1 || ay > 1) continue;

                double horizontal = Math.Max(0, 1 - ax) * Math.Max(0, 1 - ay * 7);
                double vertical = Math.Max(0, 1 - ay) * Math.Max(0, 1 - ax * 7);
                double core = Math.Max(0, 1 - (ax * ax + ay * ay) * 2.2);
                double coverage = Math.Max(Math.Max(horizontal, vertical), core);
                if (coverage <= 0) continue;

                Blend(row + x, color, coverage * alpha);
            }
        }

        return Box(x0, y0, x1, y1);
    }

    private static Rect DrawRing(
        uint* buffer, int width, int height, int stride,
        double cx, double cy, double radius, uint color, double alpha)
    {
        if (!Clip(cx, cy, radius, width, height, out int x0, out int y0, out int x1, out int y1))
            return Rect.Empty;

        double inv = 1.0 / radius;

        for (int y = y0; y <= y1; y++)
        {
            uint* row = buffer + y * stride;
            double dy = y + 0.5 - cy;

            for (int x = x0; x <= x1; x++)
            {
                double dx = x + 0.5 - cx;
                double d = Math.Sqrt(dx * dx + dy * dy) * inv;
                if (d >= 1) continue;

                double band = 1 - Math.Abs(d - 0.82) / 0.18;
                if (band < 0) band = 0;
                band *= band;

                double fill = (1 - d) * 0.10;
                double coverage = Math.Max(band * 0.9, fill);
                if (coverage <= 0) continue;

                Blend(row + x, color, coverage * alpha);
            }
        }

        return Box(x0, y0, x1, y1);
    }

    private static Rect DrawSnowflake(
        uint* buffer, int width, int height, int stride,
        double cx, double cy, double radius, double rotation, uint color, double alpha)
    {
        if (!Clip(cx, cy, radius, width, height, out _, out _, out _, out _))
            return Rect.Empty;

        double thickness = Math.Max(0.8, radius * 0.09);
        double armLength = radius * 0.95;
        Rect dirty = DrawDot(buffer, width, height, stride, cx, cy,
            Math.Max(0.6, radius * 0.18), color, alpha);

        for (int arm = 0; arm < 6; arm++)
        {
            double angle = rotation + arm * Math.PI / 3.0;
            double ca = Math.Cos(angle);
            double sa = Math.Sin(angle);

            double endX = cx + ca * armLength;
            double endY = cy + sa * armLength;
            dirty = Rect.Union(dirty, DrawSoftSegment(
                buffer, width, height, stride, cx, cy, endX, endY, thickness, color, alpha));

            double branchX = cx + ca * armLength * 0.55;
            double branchY = cy + sa * armLength * 0.55;

            for (int side = -1; side <= 1; side += 2)
            {
                double branchAngle = angle + side * 0.6;
                double tipX = branchX + Math.Cos(branchAngle) * armLength * 0.34;
                double tipY = branchY + Math.Sin(branchAngle) * armLength * 0.34;
                dirty = Rect.Union(dirty, DrawSoftSegment(
                    buffer, width, height, stride, branchX, branchY, tipX, tipY,
                    thickness * 0.8, color, alpha * 0.9));
            }
        }

        return dirty;
    }

    private static Rect DrawSoftSegment(
        uint* buffer, int width, int height, int stride,
        double ax, double ay, double bx, double by, double thickness, uint color, double alpha)
    {
        double abx = bx - ax;
        double aby = by - ay;
        double abLength = Math.Sqrt(abx * abx + aby * aby);

        if (!Clip((ax + bx) * 0.5, (ay + by) * 0.5, abLength * 0.5 + thickness,
                width, height, out int x0, out int y0, out int x1, out int y1))
        {
            return Rect.Empty;
        }

        double abLengthSq = abx * abx + aby * aby;

        for (int y = y0; y <= y1; y++)
        {
            uint* row = buffer + y * stride;
            double py = y + 0.5;

            for (int x = x0; x <= x1; x++)
            {
                double px = x + 0.5;
                double t = abLengthSq > 0.0001
                    ? ((px - ax) * abx + (py - ay) * aby) / abLengthSq
                    : 0;
                t = Math.Clamp(t, 0, 1);

                double dx = px - (ax + abx * t);
                double dy = py - (ay + aby * t);
                double distance = Math.Sqrt(dx * dx + dy * dy);

                if (distance >= thickness) continue;

                double coverage = 1 - distance / thickness;
                coverage *= coverage;
                Blend(row + x, color, coverage * alpha);
            }
        }

        return Box(x0, y0, x1, y1);
    }

    private static Rect DrawBand(
        uint* buffer, int width, int height, int stride,
        double cx, double cy, double radius, double rotation, uint color, double alpha)
    {
        double rx = radius * 3.0;
        double ry = Math.Max(1.0, radius * 0.35);

        int colorAlpha = (int)((color >> 24) & 0xFF);
        if (colorAlpha <= 0 || alpha <= 0) return Rect.Empty;

        // 混合结果会舍入为 0 的外圈像素直接不绘制
        double minCoverage = 1.0 / colorAlpha - 0.5 / 255.0;
        if (minCoverage < 0) minCoverage = 0;

        double tMin = Math.Pow(Math.Min(1.0, minCoverage / alpha), 1.0 / 3.0);
        if (tMin >= 1.0) return Rect.Empty;

        double keep = 1.0 - tMin;
        double shrink = Math.Sqrt(keep);
        if (!Clip(cx, cy, rx * shrink, width, height, out int x0, out int y0, out int x1, out int y1))
            return Rect.Empty;

        double cos = Math.Cos(rotation);
        double sin = Math.Sin(rotation);
        double invRx = 1.0 / (rx * shrink * rx * shrink);
        double invRy = 1.0 / (ry * shrink * ry * shrink);

        // 旋转椭圆的二次式系数,逐行解出 x 区间,避免扫描整个包围盒
        double cos2 = cos * cos;
        double sin2 = sin * sin;
        double ab2 = 2 * cos * sin;
        double a = cos2 * invRx + sin2 * invRy;
        double twoA = 2 * a;
        double diff = invRx - invRy;

        for (int y = y0; y <= y1; y++)
        {
            double dy = y + 0.5 - cy;
            double b = ab2 * dy * diff;
            double c = (sin2 * dy * dy * invRx) + (cos2 * dy * dy * invRy) - 1;
            double disc = b * b - 4 * a * c;
            if (disc < 0) continue;

            double sqrtDisc = Math.Sqrt(disc);
            double dxMin = (-b - sqrtDisc) / twoA;
            double dxMax = (-b + sqrtDisc) / twoA;

            int xs = (int)Math.Ceiling(cx + dxMin - 0.5);
            int xe = (int)Math.Floor(cx + dxMax - 0.5);
            if (xs < x0) xs = x0;
            if (xe > x1) xe = x1;
            if (xe < xs) continue;

            double dx = xs + 0.5 - cx;
            double d2 = a * dx * dx + b * dx + c;
            double d2Step = twoA * dx + a + b;
            uint* row = buffer + y * stride;

            for (int x = xs; x <= xe; x++)
            {
                if (d2 < 1)
                {
                    double coverage = 1 - keep * d2;
                    coverage = coverage * coverage * coverage;
                    Blend(row + x, color, coverage * alpha);
                }

                d2 += d2Step;
                d2Step += twoA;
            }
        }

        return Box(x0, y0, x1, y1);
    }

    private static Rect DrawCloud(
        uint* buffer, int width, int height, int stride,
        double cx, double cy, double radius, Particle p, uint color, double alpha)
    {
        // 每朵云略微镜像/拉伸,避免所有云长一个样。
        double mirror = (((int)(p.Phase * 13.0) & 1) == 0) ? 1.0 : -1.0;
        double stretch = 0.92 + 0.16 * Math.Abs(Math.Sin(p.Phase * 1.7));
        Rect dirty = Rect.Empty;

        // 底部平缓的云体
        dirty = Rect.Union(dirty, DrawEllipse(buffer, width, height, stride,
            cx, cy + radius * 0.26, radius * 1.38 * stretch, radius * 0.58,
            0, color, alpha * 0.55));

        // 顶部和两侧蓬松的云团(软圆叠加出明暗层次)
        dirty = Rect.Union(dirty, DrawSoftCircle(buffer, width, height, stride,
            cx + mirror * -0.80 * radius * stretch, cy + radius * 0.05, radius * 0.64,
            color, alpha * 0.5, 1.3));
        dirty = Rect.Union(dirty, DrawSoftCircle(buffer, width, height, stride,
            cx + mirror * 0.80 * radius * stretch, cy + radius * 0.05, radius * 0.64,
            color, alpha * 0.5, 1.3));
        dirty = Rect.Union(dirty, DrawSoftCircle(buffer, width, height, stride,
            cx + mirror * -0.38 * radius * stretch, cy - radius * 0.26, radius * 0.68,
            color, alpha * 0.55, 1.3));
        dirty = Rect.Union(dirty, DrawSoftCircle(buffer, width, height, stride,
            cx + mirror * 0.32 * radius * stretch, cy - radius * 0.30, radius * 0.60,
            color, alpha * 0.55, 1.3));
        dirty = Rect.Union(dirty, DrawSoftCircle(buffer, width, height, stride,
            cx + mirror * -0.04 * radius * stretch, cy - radius * 0.60, radius * 0.48,
            color, alpha * 0.45, 1.3));

        return dirty;
    }

    private static Rect DrawButterfly(
        uint* buffer, int width, int height, int stride,
        double cx, double cy, double radius, Particle p, uint color, double alpha)
    {
        double flap = Math.Clamp(p.Flap, 0.2, 1.0);
        double cos = Math.Cos(p.Rotation);
        double sin = Math.Sin(p.Rotation);
        double offset = radius * 0.5;
        double wingRx = radius * 0.75;
        double wingRy = Math.Max(0.8, radius * (0.2 + 0.5 * flap));

        Rect rightWing = DrawEllipse(buffer, width, height, stride,
            cx + cos * offset, cy + sin * offset, wingRx, wingRy, p.Rotation, color, alpha * 0.85);
        Rect leftWing = DrawEllipse(buffer, width, height, stride,
            cx - cos * offset, cy - sin * offset, wingRx, wingRy, p.Rotation, color, alpha * 0.85);
        Rect body = DrawEllipse(buffer, width, height, stride,
            cx, cy, Math.Max(0.5, radius * 0.14), Math.Max(1.0, radius * 0.55),
            p.Rotation, color, alpha);

        return Rect.Union(Rect.Union(rightWing, leftWing), body);
    }

    private static Rect DrawBolt(
        uint* buffer, int width, int height, int stride,
        double cx, double cy, double length, Particle p, uint color, double alpha)
    {
        double thickness = Math.Max(1.0, length * 0.012);
        double x = cx;
        double y = cy;
        Rect dirty = Rect.Empty;
        const int segments = 8;

        for (int i = 1; i <= segments; i++)
        {
            double t = i / (double)segments;
            double nx = cx + Math.Sin(p.Phase + i * 1.9) * length * 0.06;
            double ny = cy + length * t;

            dirty = Rect.Union(dirty, DrawSoftSegment(
                buffer, width, height, stride, x, y, nx, ny,
                thickness, color, alpha));

            if (i == 3 || i == 6)
            {
                double side = i == 3 ? 1 : -1;
                double bx = nx + side * length * 0.16;
                double by = ny + length * 0.12;
                dirty = Rect.Union(dirty, DrawSoftSegment(
                    buffer, width, height, stride, nx, ny, bx, by,
                    thickness * 0.7, color, alpha * 0.8));
            }

            x = nx;
            y = ny;
        }

        return dirty;
    }

    private static Rect DrawRibbon(
        uint* buffer, int width, int height, int stride,
        double cx, double cy, double radius, double rotation, uint color, double alpha)
    {
        double halfWidth = radius * 1.9;
        double halfHeight = Math.Max(0.6, radius * 0.16);
        double reach = Math.Sqrt(halfWidth * halfWidth + halfHeight * halfHeight);

        if (!Clip(cx, cy, reach, width, height, out int x0, out int y0, out int x1, out int y1))
            return Rect.Empty;

        double cos = Math.Cos(rotation);
        double sin = Math.Sin(rotation);

        for (int y = y0; y <= y1; y++)
        {
            uint* row = buffer + y * stride;
            double dy = y + 0.5 - cy;

            for (int x = x0; x <= x1; x++)
            {
                double dx = x + 0.5 - cx;
                double tx = dx * cos + dy * sin;
                double ty = -dx * sin + dy * cos;

                double edge = Math.Min(halfWidth - Math.Abs(tx), halfHeight - Math.Abs(ty));
                if (edge < 0) continue;

                double coverage = Math.Min(1.0, edge / 1.2);
                Blend(row + x, color, coverage * alpha);
            }
        }

        return Box(x0, y0, x1, y1);
    }

    private static Rect DrawJellyfish(
        uint* buffer, int width, int height, int stride,
        double cx, double cy, double radius, Particle p, uint color, double alpha)
    {
        double bellRx = radius * 0.85;
        double bellRy = radius * 0.55;
        double bellY = cy - radius * 0.2;

        Rect dirty = DrawEllipse(buffer, width, height, stride,
            cx, bellY, bellRx, bellRy, 0, color, alpha * 0.75);

        double thickness = Math.Max(0.7, radius * 0.06);
        const int tentacles = 5;

        for (int i = 0; i < tentacles; i++)
        {
            double offset = (i - (tentacles - 1) * 0.5) / 2.0 * bellRx * 0.7;
            double startX = cx + offset;
            double startY = bellY + bellRy * 0.55;
            double sway = Math.Sin(p.Phase + i * 0.9) * radius * 0.12;
            double endX = startX + sway;
            double endY = startY + radius * (0.9 + 0.12 * i);

            dirty = Rect.Union(dirty, DrawSoftSegment(
                buffer, width, height, stride,
                startX, startY, endX, endY,
                thickness, color, alpha * 0.5));
        }

        return dirty;
    }

    private static Rect DrawRectangle(
        uint* buffer, int width, int height, int stride,
        double cx, double cy, double halfWidth, double rotation, uint color, double alpha)
    {
        double halfHeight = Math.Max(0.5, halfWidth * 0.55);
        double reach = Math.Sqrt(halfWidth * halfWidth + halfHeight * halfHeight);

        if (!Clip(cx, cy, reach, width, height, out int x0, out int y0, out int x1, out int y1))
            return Rect.Empty;

        double cos = Math.Cos(rotation);
        double sin = Math.Sin(rotation);

        for (int y = y0; y <= y1; y++)
        {
            uint* row = buffer + y * stride;
            double dy = y + 0.5 - cy;

            for (int x = x0; x <= x1; x++)
            {
                double dx = x + 0.5 - cx;
                double tx = dx * cos + dy * sin;
                double ty = -dx * sin + dy * cos;

                double edge = Math.Min(halfWidth - Math.Abs(tx), halfHeight - Math.Abs(ty));
                if (edge < 0) continue;

                double coverage = Math.Min(1.0, edge / 1.5);
                Blend(row + x, color, coverage * alpha);
            }
        }

        return Box(x0, y0, x1, y1);
    }

    private static readonly Dictionary<(SpriteData Sprite, int Width, int Height), SpriteData> ScaledSprites = new();
    private const int MaxScaledSprites = 128;

    /// <summary>
    /// 生成指定目标尺寸的预缩放贴图(2x2 超采样双线性),按 8px 档位缓存。
    /// 云朵等轴对齐大贴图用它逐像素 1:1 混合,避免每帧做四邻域双线性采样。
    /// </summary>
    private static SpriteData GetScaledSprite(SpriteData sprite, int width, int height)
    {
        var key = (sprite, width, height);
        if (ScaledSprites.TryGetValue(key, out SpriteData? existing)) return existing;
        if (ScaledSprites.Count >= MaxScaledSprites) ScaledSprites.Clear();

        uint[] src = sprite.Pixels;
        int sw = sprite.Width;
        int sh = sprite.Height;
        var dst = new uint[width * height];
        double sxStep = sw / (double)width;
        double syStep = sh / (double)height;
        // 缩小倍数较大时(如柔光层 0.4 分辨率)使用 4x4 采样,避免细节闪烁
        int tapsX = sxStep > 2.5 ? 4 : 2;
        int tapsY = syStep > 2.5 ? 4 : 2;
        double invTaps = 1.0 / (tapsX * tapsY);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                double a = 0, r = 0, g = 0, b = 0;
                for (int oy = 0; oy < tapsY; oy++)
                {
                    double v = (y + (oy + 0.5) / tapsY) * syStep - 0.5;
                    if (v < 0) v = 0;
                    else if (v > sh - 1) v = sh - 1;
                    int ya = (int)v;
                    int yb = ya + 1 < sh ? ya + 1 : ya;
                    double fy = v - ya;
                    int rowA = ya * sw;
                    int rowB = yb * sw;

                    for (int ox = 0; ox < tapsX; ox++)
                    {
                        double u = (x + (ox + 0.5) / tapsX) * sxStep - 0.5;
                        if (u < 0) u = 0;
                        else if (u > sw - 1) u = sw - 1;
                        int xa = (int)u;
                        int xb = xa + 1 < sw ? xa + 1 : xa;
                        double fx = u - xa;

                        uint p00 = src[rowA + xa];
                        uint p10 = src[rowA + xb];
                        uint p01 = src[rowB + xa];
                        uint p11 = src[rowB + xb];

                        a += Lerp(Lerp((p00 >> 24) & 0xFF, (p10 >> 24) & 0xFF, fx),
                                  Lerp((p01 >> 24) & 0xFF, (p11 >> 24) & 0xFF, fx), fy);
                        r += Lerp(Lerp((p00 >> 16) & 0xFF, (p10 >> 16) & 0xFF, fx),
                                  Lerp((p01 >> 16) & 0xFF, (p11 >> 16) & 0xFF, fx), fy);
                        g += Lerp(Lerp((p00 >> 8) & 0xFF, (p10 >> 8) & 0xFF, fx),
                                  Lerp((p01 >> 8) & 0xFF, (p11 >> 8) & 0xFF, fx), fy);
                        b += Lerp(Lerp(p00 & 0xFF, p10 & 0xFF, fx),
                                  Lerp(p01 & 0xFF, p11 & 0xFF, fx), fy);
                    }
                }

                // 按采样数归一化并保持预乘关系(四舍五入)
                double aAvg = a * invTaps;
                double rAvg = r * invTaps;
                double gAvg = g * invTaps;
                double bAvg = b * invTaps;
                int ia = (int)(aAvg + 0.5);
                int ir = (int)(rAvg + 0.5);
                int ig = (int)(gAvg + 0.5);
                int ib = (int)(bAvg + 0.5);
                if (ia > 255) ia = 255;
                if (ir > ia) ir = ia;
                if (ig > ia) ig = ia;
                if (ib > ia) ib = ia;
                dst[y * width + x] = ((uint)ia << 24) | ((uint)ir << 16) | ((uint)ig << 8) | (uint)ib;
            }
        }

        var scaled = new SpriteData(width, height, dst);
        ScaledSprites[key] = scaled;
        return scaled;
    }

    private static Rect DrawSprite(
        uint* buffer, int width, int height, int stride,
        double cx, double cy, double halfExtent, Particle p, uint color, double opacity)
    {
        SpriteData? sprite = p.Sprite;
        if (sprite == null || sprite.Width <= 0 || sprite.Height <= 0 || sprite.Pixels.Length == 0)
        {
            return DrawDot(buffer, width, height, stride, cx, cy, halfExtent, color, opacity);
        }

        double maxSize = Math.Max(1.0, halfExtent * 2.0);
        double aspect = sprite.Width / (double)sprite.Height;
        double drawWidth = aspect >= 1 ? maxSize : maxSize * aspect;
        double drawHeight = aspect >= 1 ? maxSize / aspect : maxSize;

        double cos = Math.Cos(p.Rotation);
        double sin = Math.Sin(p.Rotation);

        // 非中心锚点:把绘制中心换算到贴图中心
        if (p.PivotX != 0.5 || p.PivotY != 0.5)
        {
            double offX = (0.5 - p.PivotX) * drawWidth;
            double offY = (0.5 - p.PivotY) * drawHeight;
            cx += offX * cos - offY * sin;
            cy += offX * sin + offY * cos;
        }

        // 轴对齐贴图(如固定朝向的云朵):按 8px 档位缓存预缩放图,再 1:1 混合。
        bool axisAligned = cos > 0.999999 && Math.Abs(sin) < 1e-6;
        if (axisAligned)
        {
            int op = (int)(opacity * 255 + 0.5);
            if (op <= 0) return Rect.Empty;
            if (op > 255) op = 255;

            int bucketW = Math.Max(8, (int)Math.Round(drawWidth / 8.0) * 8);
            int bucketH = Math.Max(4, (int)Math.Round(bucketW / aspect));
            SpriteData scaled = GetScaledSprite(sprite, bucketW, bucketH);
            double halfW = bucketW * 0.5;
            double halfH = bucketH * 0.5;
            double radius = Math.Sqrt(halfW * halfW + halfH * halfH);
            if (!Clip(cx, cy, radius, width, height, out int bx0, out int by0, out int bx1, out int by1))
                return Rect.Empty;

            uint[] sp = scaled.Pixels;
            fixed (uint* spPtr = sp)
            {
                for (int y = by0; y <= by1; y++)
                {
                    double dy = y + 0.5 - cy;
                    if (dy < -halfH || dy >= halfH) continue;
                    int v = (int)(dy + halfH);
                    if (v < 0) v = 0;
                    else if (v >= bucketH) v = bucketH - 1;
                    uint* srow = spPtr + v * bucketW;
                    uint* row = buffer + y * stride;

                    for (int x = bx0; x <= bx1; x++)
                    {
                        double dx = x + 0.5 - cx;
                        if (dx < -halfW || dx >= halfW) continue;
                        int u = (int)(dx + halfW);
                        if (u < 0) u = 0;
                        else if (u >= bucketW) u = bucketW - 1;

                        uint s = srow[u];
                        int sa = (int)(s >> 24);
                        if (sa == 0) continue;

                        int a, r, g, b;
                        if (op == 255)
                        {
                            a = sa;
                            r = (int)((s >> 16) & 0xFF);
                            g = (int)((s >> 8) & 0xFF);
                            b = (int)(s & 0xFF);
                        }
                        else
                        {
                            a = (sa * op + 127) / 255;
                            if (a <= 0) continue;
                            r = (int)(((s >> 16) & 0xFF) * op + 127) / 255;
                            g = (int)(((s >> 8) & 0xFF) * op + 127) / 255;
                            b = (int)((s & 0xFF) * op + 127) / 255;
                        }

                        BlendPremultipliedBytes(row + x, a, r, g, b);
                    }
                }
            }

            return Box(bx0, by0, bx1, by1);
        }

        double boundRadius = Math.Sqrt(
            drawWidth * 0.5 * (drawWidth * 0.5) + drawHeight * 0.5 * (drawHeight * 0.5));

        if (!Clip(cx, cy, boundRadius, width, height, out int x0, out int y0, out int x1, out int y1))
            return Rect.Empty;

        double halfWidth = drawWidth * 0.5;
        double halfHeight = drawHeight * 0.5;
        int spriteWidth = sprite.Width;
        int spriteHeight = sprite.Height;
        uint[] pixels = sprite.Pixels;

        double invDrawWidth = 1.0 / drawWidth;
        double invDrawHeight = 1.0 / drawHeight;
        double uScale = spriteWidth - 1;
        double vScale = spriteHeight - 1;
        double alphaCut = opacity > 0.0001 ? 0.45 / opacity : 1.0;

        fixed (uint* pix = pixels)
        {
            for (int y = y0; y <= y1; y++)
            {
                uint* row = buffer + y * stride;
                double dy = y + 0.5 - cy;

                for (int x = x0; x <= x1; x++)
                {
                    double dx = x + 0.5 - cx;

                    // 逆旋转到图片空间
                    double sx = dx * cos + dy * sin;
                    double sy = -dx * sin + dy * cos;

                    if (sx < -halfWidth || sx > halfWidth || sy < -halfHeight || sy > halfHeight)
                        continue;

                    double u = (sx * invDrawWidth + 0.5) * uScale;
                    double v = (sy * invDrawHeight + 0.5) * vScale;
                    if (u < 0 || v < 0 || u > uScale || v > vScale) continue;

                    int xa = (int)u;
                    int ya = (int)v;
                    int xb = xa + 1 < spriteWidth ? xa + 1 : xa;
                    int yb = ya + 1 < spriteHeight ? ya + 1 : ya;
                    double fx = u - xa;
                    double fy = v - ya;

                    uint p00 = pix[ya * spriteWidth + xa];
                    uint p10 = pix[ya * spriteWidth + xb];
                    uint p01 = pix[yb * spriteWidth + xa];
                    uint p11 = pix[yb * spriteWidth + xb];

                    double a = Lerp(Lerp((p00 >> 24) & 0xFF, (p10 >> 24) & 0xFF, fx),
                                    Lerp((p01 >> 24) & 0xFF, (p11 >> 24) & 0xFF, fx), fy);
                    if (a <= alphaCut) continue;

                    double r = Lerp(Lerp((p00 >> 16) & 0xFF, (p10 >> 16) & 0xFF, fx),
                                    Lerp((p01 >> 16) & 0xFF, (p11 >> 16) & 0xFF, fx), fy);
                    double g = Lerp(Lerp((p00 >> 8) & 0xFF, (p10 >> 8) & 0xFF, fx),
                                    Lerp((p01 >> 8) & 0xFF, (p11 >> 8) & 0xFF, fx), fy);
                    double b = Lerp(Lerp(p00 & 0xFF, p10 & 0xFF, fx),
                                    Lerp(p01 & 0xFF, p11 & 0xFF, fx), fy);

                    BlendPremultiplied(row + x, a * opacity, r * opacity, g * opacity, b * opacity);
                }
            }
        }

        return Box(x0, y0, x1, y1);
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static void BlendPremultiplied(uint* dst, double a, double r, double g, double b)
    {
        int alpha = (int)(a + 0.5);
        if (alpha <= 0) return;
        if (alpha > 255) alpha = 255;

        int red = (int)(r + 0.5);
        int green = (int)(g + 0.5);
        int blue = (int)(b + 0.5);
        if (red > 255) red = 255;
        if (green > 255) green = 255;
        if (blue > 255) blue = 255;

        BlendPremultipliedBytes(dst, alpha, red, green, blue);
    }

    private static void BlendPremultipliedBytes(uint* dst, int alpha, int r, int g, int b)
    {
        if (alpha <= 0) return;

        uint packed = *dst;
        int dstA = (int)((packed >> 24) & 0xFF);
        int dstR = (int)((packed >> 16) & 0xFF);
        int dstG = (int)((packed >> 8) & 0xFF);
        int dstB = (int)(packed & 0xFF);

        int inv = 255 - alpha;
        int outA = alpha + dstA * inv / 255;
        int outR = r + dstR * inv / 255;
        int outG = g + dstG * inv / 255;
        int outB = b + dstB * inv / 255;

        if (outA > 255) outA = 255;
        if (outR > 255) outR = 255;
        if (outG > 255) outG = 255;
        if (outB > 255) outB = 255;

        *dst = ((uint)outA << 24) | ((uint)outR << 16) | ((uint)outG << 8) | (uint)outB;
    }

    private static void Blend(uint* dst, uint color, double coverage)
    {
        if (coverage <= 0) return;
        if (coverage > 1) coverage = 1;

        int coverageByte = (int)(coverage * 255 + 0.5);
        int sa = (int)((color >> 24) & 0xFF);
        int a = sa * coverageByte / 255;
        if (a <= 0) return;

        int sr = (int)((color >> 16) & 0xFF);
        int sg = (int)((color >> 8) & 0xFF);
        int sb = (int)(color & 0xFF);

        uint packed = *dst;
        int da = (int)((packed >> 24) & 0xFF);
        int dr = (int)((packed >> 16) & 0xFF);
        int dg = (int)((packed >> 8) & 0xFF);
        int db = (int)(packed & 0xFF);

        int inv = 255 - a;
        int outA = a + da * inv / 255;
        int outR = sr * a / 255 + dr * inv / 255;
        int outG = sg * a / 255 + dg * inv / 255;
        int outB = sb * a / 255 + db * inv / 255;

        *dst = ((uint)outA << 24) | ((uint)outR << 16) | ((uint)outG << 8) | (uint)outB;
    }

    private static bool Clip(
        double cx, double cy, double radius, int width, int height,
        out int x0, out int y0, out int x1, out int y1)
    {
        x0 = (int)Math.Floor(cx - radius);
        y0 = (int)Math.Floor(cy - radius);
        x1 = (int)Math.Ceiling(cx + radius);
        y1 = (int)Math.Ceiling(cy + radius);

        if (x0 < 0) x0 = 0;
        if (y0 < 0) y0 = 0;
        if (x1 > width - 1) x1 = width - 1;
        if (y1 > height - 1) y1 = height - 1;

        return x0 <= x1 && y0 <= y1;
    }

    private static Rect Box(int x0, int y0, int x1, int y1) =>
        new(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
}
