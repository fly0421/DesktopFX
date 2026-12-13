using System;
using System.Collections.Generic;
using System.Linq;
using DesktopFX.Engine;

namespace DesktopFX.Models;

public enum DisplayMode
{
    /// <summary>挂到 Explorer 的 WorkerW,只显示在桌面,位于图标下方。</summary>
    DesktopLayer = 0,

    /// <summary>置顶全屏、点击穿透,所有窗口上方都可见。</summary>
    Overlay = 1,
}

public enum RotationInterval
{
    Launch = 0,
    Hourly = 1,
    Daily = 2,
}

public enum UiTheme
{
    Dark = 0,
    Light = 1,
}

public sealed class MonitorConfig
{
    /// <summary>显示器设备名(如 \\.\DISPLAY1)。</summary>
    public string DeviceName { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    /// <summary>为 null 时跟随全局主题。</summary>
    public ThemeKind? Theme { get; set; }

    /// <summary>相对全局密度的倍率。</summary>
    public double DensityScale { get; set; } = 1.0;
}

public sealed class AppSettings
{
    public bool Enabled { get; set; } = true;

    public DisplayMode Mode { get; set; } = DisplayMode.DesktopLayer;

    public ThemeKind Theme { get; set; } = ThemeKind.Snow;

    /// <summary>粒子大小倍率 0.3 - 3.0</summary>
    public double SizeScale { get; set; } = 1.0;

    /// <summary>粒子数量 20 - 600</summary>
    public int Density { get; set; } = 140;

    /// <summary>速度倍率 0.2 - 3.0</summary>
    public double Speed { get; set; } = 1.0;

    /// <summary>风向角度,0=向下,90=向右,180=向上,270=向左</summary>
    public double WindAngle { get; set; } = 15;

    /// <summary>整体不透明度 0.1 - 1.0</summary>
    public double Opacity { get; set; } = 0.9;

    /// <summary>帧率上限 30 / 60 / 120 / 240</summary>
    public int Fps { get; set; } = 60;

    public bool TrailEnabled { get; set; } = true;

    /// <summary>轨迹粒子大小倍率 0.3 - 3.0</summary>
    public double TrailSize { get; set; } = 1.0;

    /// <summary>鼠标按下时在光标处炸开粒子</summary>
    public bool ClickEffects { get; set; } = true;

    /// <summary>夜间时间段内暂停全部特效</summary>
    public bool NightPauseEnabled { get; set; } = false;

    public string NightStart { get; set; } = "23:00";

    public string NightEnd { get; set; } = "07:00";

    /// <summary>电池供电时降低帧率与粒子密度</summary>
    public bool BatterySaver { get; set; } = true;

    /// <summary>使用 PNG 图片作为飘落粒子</summary>
    public bool UseCustomParticles { get; set; } = false;

    /// <summary>自定义粒子图片的显示尺寸(DIP)</summary>
    public double SpriteSize { get; set; } = 32;

    /// <summary>跟随系统音频节拍</summary>
    public bool MusicReactive { get; set; } = false;

    public double MusicSensitivity { get; set; } = 1.0;

    /// <summary>跟随光标的光灵宠物</summary>
    public bool PetEnabled { get; set; } = false;

    public double PetSize { get; set; } = 18;

    public bool AutoStart { get; set; } = false;

    public bool PauseOnFullscreen { get; set; } = true;

    /// <summary>主题轮换开关。</summary>
    public bool ThemeRotationEnabled { get; set; } = false;

    public RotationInterval RotationInterval { get; set; } = RotationInterval.Hourly;

    /// <summary>参与轮换的主题列表。</summary>
    public List<ThemeKind> RotationThemes { get; set; } = new();

    public int RotationIndex { get; set; }

    public DateTime RotationLastUtc { get; set; }

    /// <summary>设置界面主题:深色 / 白色。</summary>
    public UiTheme UiTheme { get; set; } = UiTheme.Dark;

    /// <summary>设置窗口上次的宽度(DIP)。</summary>
    public double WindowWidth { get; set; } = 880;

    /// <summary>设置窗口上次的高度(DIP)。</summary>
    public double WindowHeight { get; set; } = 600;

    /// <summary>设置窗口上次的位置;为 null 时居中显示。</summary>
    public double? WindowLeft { get; set; }

    public double? WindowTop { get; set; }

    /// <summary>设置窗口上次停留的页面:Theme / Particles / Interaction / Schedule / Display / System。</summary>
    public string WindowPage { get; set; } = "Theme";

    /// <summary>每台显示器的独立配置。没有配置的显示器默认启用并跟随全局主题。</summary>
    public List<MonitorConfig> Monitors { get; set; } = new();

    public void CopyFrom(AppSettings other)
    {
        Enabled = other.Enabled;
        Mode = other.Mode;
        Theme = other.Theme;
        SizeScale = other.SizeScale;
        Density = other.Density;
        Speed = other.Speed;
        WindAngle = other.WindAngle;
        Opacity = other.Opacity;
        Fps = other.Fps;
        TrailEnabled = other.TrailEnabled;
        TrailSize = other.TrailSize;
        ClickEffects = other.ClickEffects;
        NightPauseEnabled = other.NightPauseEnabled;
        NightStart = other.NightStart;
        NightEnd = other.NightEnd;
        BatterySaver = other.BatterySaver;
        UseCustomParticles = other.UseCustomParticles;
        SpriteSize = other.SpriteSize;
        MusicReactive = other.MusicReactive;
        MusicSensitivity = other.MusicSensitivity;
        PetEnabled = other.PetEnabled;
        PetSize = other.PetSize;
        AutoStart = other.AutoStart;
        PauseOnFullscreen = other.PauseOnFullscreen;
        ThemeRotationEnabled = other.ThemeRotationEnabled;
        RotationInterval = other.RotationInterval;
        RotationThemes = other.RotationThemes.ToList();
        RotationIndex = other.RotationIndex;
        RotationLastUtc = other.RotationLastUtc;
        UiTheme = other.UiTheme;
        Monitors = other.Monitors
            .Select(m => new MonitorConfig
            {
                DeviceName = m.DeviceName,
                Enabled = m.Enabled,
                Theme = m.Theme,
                DensityScale = m.DensityScale,
            })
            .ToList();
    }
}
