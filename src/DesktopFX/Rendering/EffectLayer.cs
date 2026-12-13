using DesktopFX.Engine;
using DesktopFX.Models;

namespace DesktopFX.Rendering;

/// <summary>
/// 一块显示器对应的渲染层。OffsetX/OffsetY 是相对渲染表面原点的物理像素偏移,
/// Scale 是该显示器的 DPI 缩放(DIP -> 物理像素)。
/// </summary>
public readonly record struct EffectLayer(
    ParticleEngine Engine,
    AppSettings Settings,
    double OffsetX,
    double OffsetY,
    double Scale,
    double TintR,
    double TintG,
    double TintB,
    double OpacityMultiplier);
