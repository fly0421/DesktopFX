namespace DesktopFX.Engine;

public sealed class Particle
{
    public double X;
    public double Y;
    public double VX;
    public double VY;

    /// <summary>基础半径(DIP),实际绘制时再乘大小倍率。</summary>
    public double Size;

    public double Rotation;
    public double RotationSpeed;

    public double Phase;
    public double PhaseSpeed;
    public double WobbleAmp;

    /// <summary>主题基础速度(DIP/秒)。</summary>
    public double BaseSpeed;

    public double Alpha;
    public double BaseAlpha;

    /// <summary>剩余寿命(秒)。环境粒子为无穷大。</summary>
    public double Life = double.PositiveInfinity;

    public double MaxLife = double.PositiveInfinity;

    /// <summary>ARGB(非预乘)。</summary>
    public uint Color;

    public ShapeKind Shape;

    /// <summary>蝴蝶翅膀开合程度 0.2 - 1.0。</summary>
    public double Flap = 1.0;

    /// <summary>使用自定义 PNG 粒子时对应的图片数据。</summary>
    public SpriteData? Sprite;

    public bool IsTrail;
}

public readonly record struct CursorInfo(bool Valid, double X, double Y);
