namespace DesktopFX.Engine;

/// <summary>
/// 预乘 Alpha 的 BGRA 图片数据(行优先),供粒子渲染器直接采样。
/// </summary>
public sealed class SpriteData
{
    public int Width { get; }
    public int Height { get; }
    public uint[] Pixels { get; }

    public SpriteData(int width, int height, uint[] pixels)
    {
        Width = width;
        Height = height;
        Pixels = pixels;
    }
}
