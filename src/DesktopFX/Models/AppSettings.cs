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

public enum ScenePreset
{
    None = 0,
    Focus = 1,
    Night = 2,
    Party = 3,
    Rainy = 4,
    Minimal = 5,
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

public enum WeatherSkin
{
    Dark = 0,
    Light = 1,
    Neon = 2,
    Warm = 3,
    Minimal = 4,
    Aurora = 5,
    Sakura = 6,
    Ocean = 7,
    Cyber = 8,
    Starry = 9,
}

public enum SystemMonitorSkin
{
    Dark = 0,
    Light = 1,
    Neon = 2,
    Sakura = 3,
    Ocean = 4,
    Forest = 5,
    Sunset = 6,
    Cyber = 7,
    Glass = 8,
    Transparent = 9,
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

    public double ClickBurstSize { get; set; } = 1.0;

    public double ClickBurstCount { get; set; } = 1.0;

    public double ClickBurstSpeed { get; set; } = 1.0;

    public double ClickBurstLife { get; set; } = 1.0;

    public double MusicSensitivity { get; set; } = 1.0;

    public double MusicBurstSize { get; set; } = 1.0;

    public double MusicBurstCount { get; set; } = 1.0;

    public double MusicBurstLife { get; set; } = 1.0;

    public double PetSize { get; set; } = 18;

    public double PetFollowSpeed { get; set; } = 1.0;

    public double PetOpacity { get; set; } = 1.0;

    public double PetTrailAmount { get; set; } = 1.0;

    public bool GestureDoubleClick { get; set; } = true;

    public bool GestureDragRibbon { get; set; } = true;

    public bool GestureRightRipple { get; set; } = true;

    public bool TimeMood { get; set; } = true;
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

    /// <summary>交换左右键点击特效:开启后左键涟漪、右键炸开。</summary>
    public bool SwapClickEffects { get; set; }

    /// <summary>天气预报开关。</summary>
    public bool WeatherEnabled { get; set; }

    /// <summary>根据实时天气与昼夜自动切换主题。</summary>
    public bool WeatherThemeEnabled { get; set; }

    /// <summary>和风天气 API Key(仅保存在本机配置中)。</summary>
    public string WeatherApiKey { get; set; } = string.Empty;

    /// <summary>天气查询省份。</summary>
    public string WeatherProvince { get; set; } = string.Empty;

    /// <summary>天气查询城市。</summary>
    public string WeatherCity { get; set; } = string.Empty;

    /// <summary>天气查询区县。</summary>
    public string WeatherDistrict { get; set; } = string.Empty;

    /// <summary>在桌面显示天气浮窗。</summary>
    public bool WeatherOnDesktop { get; set; }

    /// <summary>天气浮窗水平位置(0-1,相对主屏工作区)。</summary>
    public double WeatherDesktopX { get; set; } = 0.72;

    /// <summary>天气浮窗垂直位置(0-1,相对主屏工作区)。</summary>
    public double WeatherDesktopY { get; set; } = 0.10;

    /// <summary>天气浮窗不透明度 0.2-1.0。</summary>
    public double WeatherDesktopOpacity { get; set; } = 0.92;

    /// <summary>天气浮窗大小倍率 0.6-2.5。</summary>
    public double WeatherDesktopScale { get; set; } = 1.0;

    /// <summary>天气浮窗皮肤。</summary>
    public WeatherSkin WeatherDesktopSkin { get; set; } = WeatherSkin.Dark;

    /// <summary>在任务栏显示系统 CPU/内存监控。</summary>
    public bool SystemMonitorEnabled { get; set; }

    /// <summary>系统监控距屏幕右侧的距离(DIP)。</summary>
    public double SystemMonitorOffsetX { get; set; } = 240;

    /// <summary>任务栏系统监控的皮肤。</summary>
    public SystemMonitorSkin SystemMonitorSkin { get; set; } = SystemMonitorSkin.Dark;

    /// <summary>任务栏系统监控的大小倍率 0.6-2.0。</summary>
    public double SystemMonitorScale { get; set; } = 1.0;

    /// <summary>按屏幕实际刷新率限制帧率(关闭后可强制使用设定的帧率上限)。</summary>
    public bool CapToRefreshRate { get; set; } = true;

    public bool AutoStart { get; set; } = false;

    public bool PauseOnFullscreen { get; set; } = true;

    /// <summary>主题轮换开关。</summary>
    public bool ThemeRotationEnabled { get; set; } = false;

    /// <summary>当前套用的场景预设(手动修改设置后回到 None)。</summary>
    public ScenePreset ScenePreset { get; set; } = ScenePreset.None;

    /// <summary>壁纸自适应:根据桌面壁纸明暗调整特效浓度与配色。</summary>
    public bool WallpaperAdaptive { get; set; } = true;

    /// <summary>环境音联动:随当前主题播放对应的环境音。</summary>
    public bool AmbientSoundEnabled { get; set; } = false;

    /// <summary>环境音音量 0 - 100。</summary>
    public int AmbientVolume { get; set; } = 45;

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
        profile.ClickBurstSize = ClickBurstSize;
        profile.ClickBurstCount = ClickBurstCount;
        profile.ClickBurstSpeed = ClickBurstSpeed;
        profile.ClickBurstLife = ClickBurstLife;
        profile.MusicSensitivity = MusicSensitivity;
        profile.MusicBurstSize = MusicBurstSize;
        profile.MusicBurstCount = MusicBurstCount;
        profile.MusicBurstLife = MusicBurstLife;
        profile.PetSize = PetSize;
        profile.PetFollowSpeed = PetFollowSpeed;
        profile.PetOpacity = PetOpacity;
        profile.PetTrailAmount = PetTrailAmount;
        profile.GestureDoubleClick = GestureDoubleClick;
        profile.GestureDragRibbon = GestureDragRibbon;
        profile.GestureRightRipple = GestureRightRipple;
        profile.TimeMood = TimeMood;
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
        ClickBurstSize = profile.ClickBurstSize;
        ClickBurstCount = profile.ClickBurstCount;
        ClickBurstSpeed = profile.ClickBurstSpeed;
        ClickBurstLife = profile.ClickBurstLife;
        MusicSensitivity = profile.MusicSensitivity;
        MusicBurstSize = profile.MusicBurstSize;
        MusicBurstCount = profile.MusicBurstCount;
        MusicBurstLife = profile.MusicBurstLife;
        PetSize = profile.PetSize;
        PetFollowSpeed = profile.PetFollowSpeed;
        PetOpacity = profile.PetOpacity;
        PetTrailAmount = profile.PetTrailAmount;
        GestureDoubleClick = profile.GestureDoubleClick;
        GestureDragRibbon = profile.GestureDragRibbon;
        GestureRightRipple = profile.GestureRightRipple;
        TimeMood = profile.TimeMood;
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
        SwapClickEffects = other.SwapClickEffects;
        AutoStart = other.AutoStart;
        PauseOnFullscreen = other.PauseOnFullscreen;
        ThemeRotationEnabled = other.ThemeRotationEnabled;
        RotationInterval = other.RotationInterval;
        RotationThemes = other.RotationThemes.ToList();
        RotationIndex = other.RotationIndex;
        RotationLastUtc = other.RotationLastUtc;
        UiTheme = other.UiTheme;
        TrayIcon = other.TrayIcon;
        ScenePreset = ScenePreset.None;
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
                ClickBurstSize = p.ClickBurstSize,
                ClickBurstCount = p.ClickBurstCount,
                ClickBurstSpeed = p.ClickBurstSpeed,
                ClickBurstLife = p.ClickBurstLife,
                MusicSensitivity = p.MusicSensitivity,
                MusicBurstSize = p.MusicBurstSize,
                MusicBurstCount = p.MusicBurstCount,
                MusicBurstLife = p.MusicBurstLife,
                PetSize = p.PetSize,
                PetFollowSpeed = p.PetFollowSpeed,
                PetOpacity = p.PetOpacity,
                PetTrailAmount = p.PetTrailAmount,
                GestureDoubleClick = p.GestureDoubleClick,
                GestureDragRibbon = p.GestureDragRibbon,
                GestureRightRipple = p.GestureRightRipple,
                TimeMood = p.TimeMood,
            })
            .ToList();
    }
}
