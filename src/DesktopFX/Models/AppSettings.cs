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
    Green = 2,
    Sunset = 3,
    Ocean = 4,
    Lavender = 5,
    Midnight = 6,
    Sakura = 7,
    Forest = 8,
    Coffee = 9,
    Cyber = 10,
    Aurora = 11,
}

public enum TrayIconKind
{
    Snowflake = 0,
    Sparkle = 1,
    Firefly = 2,
    Leaf = 3,
    Bubble = 4,
    Planet = 5,
    Moon = 6,
    Cloud = 7,
    Heart = 8,
    Diamond = 9,
    Flame = 10,
    Bolt = 11,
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

/// <summary>单个主题对应的粒子与轨迹参数。</summary>
public sealed class ThemeProfile
{
    public ThemeKind Theme { get; set; }

    public double SizeScale { get; set; } = 1.0;

    public int Density { get; set; } = 140;

    public double Speed { get; set; } = 1.0;

    public double WindAngle { get; set; } = 15;

    public double Opacity { get; set; } = 0.9;

    public double TrailSize { get; set; } = 1.0;

    public double TrailDensity { get; set; } = 1.0;

    public double TrailLife { get; set; } = 1.0;

    public double TrailOpacity { get; set; } = 1.0;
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

    /// <summary>轨迹密度倍率 0.2 - 3.0</summary>
    public double TrailDensity { get; set; } = 1.0;

    /// <summary>轨迹存活时间倍率 0.3 - 2.0</summary>
    public double TrailLife { get; set; } = 1.0;

    /// <summary>轨迹不透明度 0.1 - 1.0</summary>
    public double TrailOpacity { get; set; } = 1.0;

    /// <summary>鼠标按下时在光标处炸开粒子</summary>
    public bool ClickEffects { get; set; } = true;

    /// <summary>点击粒子的尺寸倍率。</summary>
    public double ClickBurstSize { get; set; } = 1.0;

    /// <summary>点击粒子的数量倍率。</summary>
    public double ClickBurstCount { get; set; } = 1.0;

    /// <summary>点击粒子的扩散速度倍率。</summary>
    public double ClickBurstSpeed { get; set; } = 1.0;

    /// <summary>点击粒子的存活时间倍率。</summary>
    public double ClickBurstLife { get; set; } = 1.0;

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

    /// <summary>音乐节拍粒子的尺寸倍率。</summary>
    public double MusicBurstSize { get; set; } = 1.0;

    /// <summary>音乐节拍粒子的数量倍率。</summary>
    public double MusicBurstCount { get; set; } = 1.0;

    /// <summary>音乐节拍粒子的存活时间倍率。</summary>
    public double MusicBurstLife { get; set; } = 1.0;

    /// <summary>跟随光标的光灵宠物</summary>
    public bool PetEnabled { get; set; } = false;

    public double PetSize { get; set; } = 18;

    /// <summary>光灵跟随光标的速度倍率。</summary>
    public double PetFollowSpeed { get; set; } = 1.0;

    /// <summary>光灵亮度(透明度)0.1 - 1.0。</summary>
    public double PetOpacity { get; set; } = 1.0;

    /// <summary>光灵拖尾强度倍率。</summary>
    public double PetTrailAmount { get; set; } = 1.0;

    /// <summary>节日自动主题。</summary>
    public bool FestivalMode { get; set; } = true;

    /// <summary>已应用节日主题的日期(yyyy-MM-dd)。</summary>
    public string FestivalLastDate { get; set; } = string.Empty;

    /// <summary>按时间段调整特效色调与亮度。</summary>
    public bool TimeMood { get; set; } = true;

    /// <summary>双击桌面放烟花。</summary>
    public bool GestureDoubleClick { get; set; } = true;

    /// <summary>按住左键拖拽时加强光带。</summary>
    public bool GestureDragRibbon { get; set; } = true;

    /// <summary>右键点击时生成涟漪。</summary>
    public bool GestureRightRipple { get; set; } = true;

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

    /// <summary>系统托盘图标。</summary>
    public TrayIconKind TrayIcon { get; set; } = TrayIconKind.Snowflake;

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

    /// <summary>每个主题单独记忆的粒子/轨迹参数。</summary>
    public List<ThemeProfile> ThemeProfiles { get; set; } = new();

    public ThemeProfile? FindThemeProfile(ThemeKind theme) =>
        ThemeProfiles.FirstOrDefault(p => p.Theme == theme);

    /// <summary>把当前生效的粒子/轨迹参数保存到指定主题。</summary>
    public void SaveThemeProfile(ThemeKind theme)
    {
        ThemeProfile? profile = FindThemeProfile(theme);
        if (profile == null)
        {
            profile = new ThemeProfile { Theme = theme };
            ThemeProfiles.Add(profile);
        }

        profile.SizeScale = SizeScale;
        profile.Density = Density;
        profile.Speed = Speed;
        profile.WindAngle = WindAngle;
        profile.Opacity = Opacity;
        profile.TrailSize = TrailSize;
        profile.TrailDensity = TrailDensity;
        profile.TrailLife = TrailLife;
        profile.TrailOpacity = TrailOpacity;
    }

    /// <summary>应用指定主题保存的参数;首次进入时继承当前参数。</summary>
    public void ApplyThemeProfile(ThemeKind theme)
    {
        ThemeProfile? profile = FindThemeProfile(theme);
        if (profile == null)
        {
            SaveThemeProfile(theme);
            return;
        }

        SizeScale = profile.SizeScale;
        Density = profile.Density;
        Speed = profile.Speed;
        WindAngle = profile.WindAngle;
        Opacity = profile.Opacity;
        TrailSize = profile.TrailSize;
        TrailDensity = profile.TrailDensity;
        TrailLife = profile.TrailLife;
        TrailOpacity = profile.TrailOpacity;
    }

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
        TrailDensity = other.TrailDensity;
        TrailLife = other.TrailLife;
        TrailOpacity = other.TrailOpacity;
        ClickEffects = other.ClickEffects;
        ClickBurstSize = other.ClickBurstSize;
        ClickBurstCount = other.ClickBurstCount;
        ClickBurstSpeed = other.ClickBurstSpeed;
        ClickBurstLife = other.ClickBurstLife;
        NightPauseEnabled = other.NightPauseEnabled;
        NightStart = other.NightStart;
        NightEnd = other.NightEnd;
        BatterySaver = other.BatterySaver;
        UseCustomParticles = other.UseCustomParticles;
        SpriteSize = other.SpriteSize;
        MusicReactive = other.MusicReactive;
        MusicSensitivity = other.MusicSensitivity;
        MusicBurstSize = other.MusicBurstSize;
        MusicBurstCount = other.MusicBurstCount;
        MusicBurstLife = other.MusicBurstLife;
        PetEnabled = other.PetEnabled;
        PetSize = other.PetSize;
        PetFollowSpeed = other.PetFollowSpeed;
        PetOpacity = other.PetOpacity;
        PetTrailAmount = other.PetTrailAmount;
        FestivalMode = other.FestivalMode;
        FestivalLastDate = other.FestivalLastDate;
        TimeMood = other.TimeMood;
        GestureDoubleClick = other.GestureDoubleClick;
        GestureDragRibbon = other.GestureDragRibbon;
        GestureRightRipple = other.GestureRightRipple;
        AutoStart = other.AutoStart;
        PauseOnFullscreen = other.PauseOnFullscreen;
        ThemeRotationEnabled = other.ThemeRotationEnabled;
        RotationInterval = other.RotationInterval;
        RotationThemes = other.RotationThemes.ToList();
        RotationIndex = other.RotationIndex;
        RotationLastUtc = other.RotationLastUtc;
        UiTheme = other.UiTheme;
        TrayIcon = other.TrayIcon;
        Monitors = other.Monitors
            .Select(m => new MonitorConfig
            {
                DeviceName = m.DeviceName,
                Enabled = m.Enabled,
                Theme = m.Theme,
                DensityScale = m.DensityScale,
            })
            .ToList();

        ThemeProfiles = other.ThemeProfiles
            .Select(p => new ThemeProfile
            {
                Theme = p.Theme,
                SizeScale = p.SizeScale,
                Density = p.Density,
                Speed = p.Speed,
                WindAngle = p.WindAngle,
                Opacity = p.Opacity,
                TrailSize = p.TrailSize,
                TrailDensity = p.TrailDensity,
                TrailLife = p.TrailLife,
                TrailOpacity = p.TrailOpacity,
            })
            .ToList();
    }
}
