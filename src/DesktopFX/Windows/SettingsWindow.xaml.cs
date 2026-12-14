using System;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DesktopFX.Engine;
using DesktopFX.Interop;
using DesktopFX.Models;
using DesktopFX.Services;

namespace DesktopFX.Windows;

public partial class SettingsWindow : Window
{
    private sealed record RegionChoice(string Display, RegionNode Node)
    {
        public override string ToString() => Display;
    }

    private readonly EffectHost _host;
    private bool _regionUpdating;
    private readonly AppSettings _settings;
    private readonly ProcessPerformance _performance = new();
    private readonly DispatcherTimer _perfTimer;
    private readonly DispatcherTimer _weatherTimer;
    private CancellationTokenSource? _weatherCts;
    private bool _loading = true;

    public SettingsWindow(EffectHost host)
    {
        _host = host;
        _settings = host.Settings;

        InitializeComponent();
        RestoreWindowPlacement();
        InitializeWeatherRegions();
        ApplyWindowIcon();
        ApplyUiTheme();
        BuildThemeChips();
        BuildMonitorRows();
        BuildRotationChips();
        LoadValues();
        RestorePage();
        SubTrail.IsChecked = true;
        _loading = false;

        _perfTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(1),
        };
        _perfTimer.Tick += (_, _) =>
        {
            _performance.Update();
            PerfText.Text = _performance.Describe();
            FpsText.Text = BuildFpsText();
        };
        _perfTimer.Start();

        _weatherTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(30) };
        _weatherTimer.Tick += (_, _) => _ = RefreshWeatherAsync();
        if (_settings.WeatherEnabled)
        {
            _weatherTimer.Start();
            _ = RefreshWeatherAsync();
        }
    }

    private void RestoreWindowPlacement()
    {
        double maxWidth = Math.Max(MinWidth, SystemParameters.VirtualScreenWidth);
        double maxHeight = Math.Max(MinHeight, SystemParameters.VirtualScreenHeight);
        Width = Math.Clamp(_settings.WindowWidth, MinWidth, maxWidth);
        Height = Math.Clamp(_settings.WindowHeight, MinHeight, maxHeight);

        if (_settings.WindowLeft is not double left ||
            _settings.WindowTop is not double top ||
            double.IsNaN(left) || double.IsNaN(top))
        {
            return;
        }

        double minLeft = SystemParameters.VirtualScreenLeft;
        double minTop = SystemParameters.VirtualScreenTop;
        double maxLeft = Math.Max(minLeft, minLeft + SystemParameters.VirtualScreenWidth - Width);
        double maxTop = Math.Max(minTop, minTop + SystemParameters.VirtualScreenHeight - Height);

        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = Math.Clamp(left, minLeft, maxLeft);
        Top = Math.Clamp(top, minTop, maxTop);
    }

    private void SaveWindowPlacement()
    {
        Rect bounds = WindowState == WindowState.Normal
            ? new Rect(Left, Top, Width, Height)
            : RestoreBounds;

        if (bounds.Width >= MinWidth &&
            bounds.Height >= MinHeight &&
            !double.IsNaN(bounds.Left) &&
            !double.IsNaN(bounds.Top))
        {
            _settings.WindowWidth = bounds.Width;
            _settings.WindowHeight = bounds.Height;
            _settings.WindowLeft = bounds.Left;
            _settings.WindowTop = bounds.Top;
        }

        _settings.WindowPage = CurrentPageTag();
    }

    private void RestorePage()
    {
        RadioButton nav = _settings.WindowPage switch
        {
            "Particles" => NavParticles,
            "Interaction" => NavInteraction,
            "Schedule" => NavSchedule,
            "Weather" => NavWeather,
            "Display" => NavDisplay,
            "System" => NavSystem,
            _ => NavTheme,
        };

        nav.IsChecked = true;
        ShowPage(_settings.WindowPage switch
        {
            "Particles" => PageParticles,
            "Interaction" => PageInteraction,
            "Schedule" => PageSchedule,
            "Weather" => PageWeather,
            "Display" => PageDisplay,
            "System" => PageSystem,
            _ => PageTheme,
        });
    }

    private string CurrentPageTag()
    {
        if (NavParticles.IsChecked == true) return "Particles";
        if (NavInteraction.IsChecked == true) return "Interaction";
        if (NavSchedule.IsChecked == true) return "Schedule";
        if (NavWeather.IsChecked == true) return "Weather";
        if (NavDisplay.IsChecked == true) return "Display";
        if (NavSystem.IsChecked == true) return "System";
        return "Theme";
    }

    private sealed record UiPalette(
        string WindowBg, string Text, string SubText, string Accent,
        string Card, string Line, string Chip, string ChipLine,
        string NavBg, string NavHover, string NavSelected,
        string ChipHover, string ChipSelected, string Track, string Knob,
        string ButtonHover, string ButtonPressed, string Row, bool IsDark);

    private static readonly UiPalette DarkPalette = new(
        "#0F1115", "#E8ECF4", "#8B93A7", "#6EA8FE",
        "#171A21", "#262B36", "#1D212B", "#2A3040",
        "#12151C", "#1B1F29", "#22345A",
        "#232833", "#22345A", "#2A3040", "#8B93A7",
        "#252A36", "#2E3544", "#14171F", true);

    private static readonly UiPalette LightPalette = new(
        "#F4F6FB", "#1A1F2B", "#667085", "#3B82F6",
        "#FFFFFF", "#E3E7F0", "#F0F2F8", "#D9DEEA",
        "#ECEFF7", "#E3E8F4", "#DCE8FF",
        "#E8ECF5", "#DCE8FF", "#D5DBE8", "#98A2B3",
        "#E9EDF5", "#DDE3EE", "#F7F8FC", false);

    private static readonly UiPalette GreenPalette = new(
        "#EEF3EC", "#1D2B22", "#5E7367", "#2E9E62",
        "#FFFFFF", "#DCE5DA", "#E7EFE5", "#D3E0D1",
        "#E6EEE3", "#DDE8DA", "#CDE8D8",
        "#E1EBDF", "#CDE8D8", "#CFDCCB", "#8AA396",
        "#E3EDE0", "#D8E5D4", "#F4F8F2", false);

    private static readonly UiPalette SunsetPalette = new(
        "#1A1412", "#F4E8DE", "#B9A79A", "#FF9F5A",
        "#241C18", "#3A2E27", "#2B211C", "#44362E",
        "#211914", "#2A201A", "#4A2E1E",
        "#33271F", "#4A2E1E", "#44362E", "#B9A79A",
        "#33261E", "#3D2E24", "#1F1815", true);

    private static readonly UiPalette OceanPalette = new(
        "#0B1420", "#E4F1FF", "#8FA8C0", "#4FC3F7",
        "#121F2E", "#22344A", "#172636", "#273C54",
        "#0E1A28", "#162637", "#173F5C",
        "#1D3042", "#173F5C", "#273C54", "#8FA8C0",
        "#1B2D3F", "#233A50", "#0F1B29", true);

    private static readonly UiPalette LavenderPalette = new(
        "#F5F1FA", "#251E33", "#6E6185", "#8B5CF6",
        "#FFFFFF", "#E6DDF4", "#F0EAF8", "#DFD3F0",
        "#EFE8F7", "#E7DDF4", "#E2D5FB",
        "#ECE3F6", "#E2D5FB", "#DDD2EE", "#9A8BB5",
        "#EEE6F7", "#E4D9F2", "#F9F6FD", false);

    private static readonly UiPalette MidnightPalette = new(
        "#0B0F1A", "#E6ECFF", "#8B96B8", "#7C9EFF",
        "#121829", "#232C45", "#182036", "#2A3452",
        "#0E1424", "#172038", "#223262",
        "#1D2742", "#223262", "#2A3452", "#8B96B8",
        "#1D2740", "#263252", "#101625", true);

    private static readonly UiPalette SakuraPalette = new(
        "#FDF4F7", "#3A2230", "#8C6A7B", "#E85D9E",
        "#FFFFFF", "#F2DCE5", "#FAE8EF", "#F0D2DF",
        "#FBEFF4", "#F7E3EC", "#F9D7E6",
        "#F7E5EE", "#F9D7E6", "#EFD5E0", "#A98A99",
        "#F9E9F0", "#F2DAE5", "#FEF7FA", false);

    private static readonly UiPalette ForestPalette = new(
        "#0E1512", "#E3EFE7", "#93A99C", "#4ADE80",
        "#14201A", "#24352C", "#18271F", "#2A4034",
        "#101A15", "#18271F", "#1C4632",
        "#1D3026", "#1C4632", "#2A4034", "#93A99C",
        "#1C2E24", "#253B2F", "#111C16", true);

    private static readonly UiPalette CoffeePalette = new(
        "#F6F1EA", "#2E241C", "#7D6A58", "#B07D46",
        "#FFFDF9", "#E8DED2", "#F1E9DF", "#E2D4C4",
        "#F2ECE3", "#EBE2D6", "#EBD9C2",
        "#EEE5D9", "#EBD9C2", "#E0D2C1", "#9C8772",
        "#F1E9DE", "#E7DCCB", "#FAF6F0", false);

    private static readonly UiPalette CyberPalette = new(
        "#0A0A12", "#F0E9FF", "#9A8FB8", "#FF3DCB",
        "#131120", "#2A2340", "#1A1629", "#332A50",
        "#0E0C18", "#1A162C", "#3A1856",
        "#221B38", "#3A1856", "#332A50", "#9A8FB8",
        "#211A38", "#2C224A", "#100E1B", true);

    private static readonly UiPalette AuroraPalette = new(
        "#07161A", "#DFF7F4", "#82AFAE", "#2EE6C5",
        "#0D2126", "#17363B", "#102B30", "#1C4449",
        "#091D22", "#112A2F", "#0F4A4A",
        "#143338", "#0F4A4A", "#1C4449", "#82AFAE",
        "#123034", "#1A4145", "#0A1C21", true);

    private void ApplyUiTheme()
    {
        UiPalette p = _settings.UiTheme switch
        {
            UiTheme.Light => LightPalette,
            UiTheme.Green => GreenPalette,
            UiTheme.Sunset => SunsetPalette,
            UiTheme.Ocean => OceanPalette,
            UiTheme.Lavender => LavenderPalette,
            UiTheme.Midnight => MidnightPalette,
            UiTheme.Sakura => SakuraPalette,
            UiTheme.Forest => ForestPalette,
            UiTheme.Coffee => CoffeePalette,
            UiTheme.Cyber => CyberPalette,
            UiTheme.Aurora => AuroraPalette,
            _ => DarkPalette,
        };

        SetBrush("WindowBgBrush", p.WindowBg);
        SetBrush("TextBrush", p.Text);
        SetBrush("SubTextBrush", p.SubText);
        SetBrush("AccentBrush", p.Accent);
        SetBrush("CardBrush", p.Card);
        SetBrush("LineBrush", p.Line);
        SetBrush("ChipBrush", p.Chip);
        SetBrush("ChipLineBrush", p.ChipLine);
        SetBrush("NavBgBrush", p.NavBg);
        SetBrush("NavHoverBrush", p.NavHover);
        SetBrush("NavSelectedBrush", p.NavSelected);
        SetBrush("ChipHoverBrush", p.ChipHover);
        SetBrush("ChipSelectedBrush", p.ChipSelected);
        SetBrush("TrackBrush", p.Track);
        SetBrush("KnobBrush", p.Knob);
        SetBrush("ButtonHoverBrush", p.ButtonHover);
        SetBrush("ButtonPressedBrush", p.ButtonPressed);
        SetBrush("RowBrush", p.Row);

        ApplyTitleBarTheme(!p.IsDark);
    }

    private void SetBrush(string key, string hex)
    {
        Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    }

    private void ApplyTitleBarTheme(bool light)
    {
        try
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;

            int value = light ? 0 : 1;
            if (NativeMethods.DwmSetWindowAttribute(hwnd, 20, ref value, sizeof(int)) != 0)
            {
                NativeMethods.DwmSetWindowAttribute(hwnd, 19, ref value, sizeof(int));
            }
        }
        catch
        {
            // 忽略
        }
    }

    private void LoadAmbienceUi()
    {
        FestivalToggle.IsChecked = _settings.FestivalMode;
        TimeMoodToggle.IsChecked = _settings.TimeMood;
        GestureDoubleClickToggle.IsChecked = _settings.GestureDoubleClick;
        GestureDragToggle.IsChecked = _settings.GestureDragRibbon;
        GestureRippleToggle.IsChecked = _settings.GestureRightRipple;
        SwapClickToggle.IsChecked = _settings.SwapClickEffects;
    }

    private void FestivalToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.FestivalMode = FestivalToggle.IsChecked == true;
        _host.ApplySettings();
    }

    private void TimeMoodToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.TimeMood = TimeMoodToggle.IsChecked == true;
        _host.ApplySettings();
    }

    private void GestureDoubleClickToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.GestureDoubleClick = GestureDoubleClickToggle.IsChecked == true;
        _host.ApplySettings();
    }

    private void GestureDragToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.GestureDragRibbon = GestureDragToggle.IsChecked == true;
        _host.ApplySettings();
    }

    private void GestureRippleToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.GestureRightRipple = GestureRippleToggle.IsChecked == true;
        _host.ApplySettings();
    }

    private void SwapClickToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.SwapClickEffects = SwapClickToggle.IsChecked == true;
        _host.ApplySettings();
    }

    private void ShowParticleText_Click(object sender, RoutedEventArgs e)
    {
        _host.ShowParticleText(ParticleTextBox.Text);
    }

    private void WeatherToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;

        _settings.WeatherEnabled = WeatherToggle.IsChecked == true;
        _host.SaveNow();

        if (_settings.WeatherEnabled)
        {
            _weatherTimer.Start();
            _ = RefreshWeatherAsync();
        }
        else
        {
            _weatherTimer.Stop();
            _weatherCts?.Cancel();
            WeatherText.Text = "未启用";
            _host.RefreshWeatherWindow();
        }
    }

    private void WallpaperAdaptiveToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.WallpaperAdaptive = WallpaperAdaptiveToggle.IsChecked == true;
        _host.RefreshWallpaperAdaptation();
        UpdateWallpaperHint();
        _host.SaveNow();
    }

    private void AmbientSoundToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.AmbientSoundEnabled = AmbientSoundToggle.IsChecked == true;
        AmbientVolumeSlider.IsEnabled = _settings.AmbientSoundEnabled;
        _host.RefreshAmbientSound();
        UpdateAmbientSoundStatus();
        _host.SaveNow();
    }

    private void AmbientVolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.AmbientVolume = (int)Math.Round(AmbientVolumeSlider.Value);
        AmbientVolumeValue.Text = $"{_settings.AmbientVolume}";
        _host.RefreshAmbientSound();
        _host.SaveNow();
    }

    private void UpdateWallpaperHint()
    {
        string status = _host.WallpaperStatus;
        string text = "根据桌面壁纸明暗自动调整特效浓度与配色:深色壁纸下水墨自动变为浅墨,浅色壁纸上星云、极光、光束等自动加浓。";
        if (!string.IsNullOrEmpty(status)) text += "\n" + status;
        WallpaperAdaptiveHint.Text = text;
    }

    private void LoadAdaptiveAndAmbientUi()
    {
        WallpaperAdaptiveToggle.IsChecked = _settings.WallpaperAdaptive;
        AmbientSoundToggle.IsChecked = _settings.AmbientSoundEnabled;
        AmbientVolumeSlider.Value = _settings.AmbientVolume;
        AmbientVolumeValue.Text = $"{_settings.AmbientVolume}";
        AmbientVolumeSlider.IsEnabled = _settings.AmbientSoundEnabled;
        UpdateAmbientSoundStatus();
        UpdateWallpaperHint();
    }

    private void UpdateAmbientSoundStatus()
    {
        AmbientSoundStatus.Text = _host.AmbientSoundStatus;
    }

    private void WeatherThemeToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;

        _settings.WeatherThemeEnabled = WeatherThemeToggle.IsChecked == true;
        _host.SaveNow();
        _host.RefreshWeatherTheme();
    }

    private void ScenePreset_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;

        ScenePreset preset = sender switch
        {
            _ when sender == SceneFocus => ScenePreset.Focus,
            _ when sender == SceneNight => ScenePreset.Night,
            _ when sender == SceneParty => ScenePreset.Party,
            _ when sender == SceneRainy => ScenePreset.Rainy,
            _ when sender == SceneMinimal => ScenePreset.Minimal,
            _ => ScenePreset.None,
        };

        _host.ApplyScenePreset(preset);
    }

    private void SetScenePresetUi()
    {
        SceneNone.IsChecked = _settings.ScenePreset == ScenePreset.None;
        SceneFocus.IsChecked = _settings.ScenePreset == ScenePreset.Focus;
        SceneNight.IsChecked = _settings.ScenePreset == ScenePreset.Night;
        SceneParty.IsChecked = _settings.ScenePreset == ScenePreset.Party;
        SceneRainy.IsChecked = _settings.ScenePreset == ScenePreset.Rainy;
        SceneMinimal.IsChecked = _settings.ScenePreset == ScenePreset.Minimal;
    }

    /// <summary>只刷新场景预设的选中状态,不重建整个设置页。</summary>
    public void RefreshScenePresetUi()
    {
        _loading = true;
        SetScenePresetUi();
        _loading = false;
    }

    /// <summary>拖动任务栏小条后同步"距右侧"滑块。</summary>
    public void RefreshSystemMonitorPosition()
    {
        _loading = true;
        SystemMonitorOffsetSlider.Value = Math.Round(_settings.SystemMonitorOffsetX);
        SystemMonitorOffsetValue.Text = $"{_settings.SystemMonitorOffsetX:0}";
        _loading = false;
    }

    private void WeatherDesktopToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;

        _settings.WeatherOnDesktop = WeatherDesktopToggle.IsChecked == true;
        _host.SaveNow();
        _host.RefreshWeatherWindow();
    }

    private void WeatherPosXSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;

        _settings.WeatherDesktopX = Math.Round(WeatherPosXSlider.Value / 100.0, 3);
        WeatherPosXValue.Text = $"{WeatherPosXSlider.Value:0}%";
        _host.SaveNow();
        _host.RefreshWeatherWindow();
    }

    private void WeatherPosYSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;

        _settings.WeatherDesktopY = Math.Round(WeatherPosYSlider.Value / 100.0, 3);
        WeatherPosYValue.Text = $"{WeatherPosYSlider.Value:0}%";
        _host.SaveNow();
        _host.RefreshWeatherWindow();
    }

    private void WeatherOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;

        _settings.WeatherDesktopOpacity = Math.Round(WeatherOpacitySlider.Value / 100.0, 3);
        WeatherOpacityValue.Text = $"{WeatherOpacitySlider.Value:0}%";
        _host.SaveNow();
        _host.RefreshWeatherWindow();
    }

    private void WeatherScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;

        _settings.WeatherDesktopScale = Math.Round(WeatherScaleSlider.Value / 100.0, 2);
        WeatherScaleValue.Text = $"{WeatherScaleSlider.Value:0}%";
        _host.SaveNow();
        _host.RefreshWeatherWindow();
    }

    private void SetWeatherSkinUi()
    {
        WeatherSkinDark.IsChecked = _settings.WeatherDesktopSkin == WeatherSkin.Dark;
        WeatherSkinLight.IsChecked = _settings.WeatherDesktopSkin == WeatherSkin.Light;
        WeatherSkinNeon.IsChecked = _settings.WeatherDesktopSkin == WeatherSkin.Neon;
        WeatherSkinWarm.IsChecked = _settings.WeatherDesktopSkin == WeatherSkin.Warm;
        WeatherSkinMinimal.IsChecked = _settings.WeatherDesktopSkin == WeatherSkin.Minimal;
        WeatherSkinAurora.IsChecked = _settings.WeatherDesktopSkin == WeatherSkin.Aurora;
        WeatherSkinSakura.IsChecked = _settings.WeatherDesktopSkin == WeatherSkin.Sakura;
        WeatherSkinOcean.IsChecked = _settings.WeatherDesktopSkin == WeatherSkin.Ocean;
        WeatherSkinCyber.IsChecked = _settings.WeatherDesktopSkin == WeatherSkin.Cyber;
        WeatherSkinStarry.IsChecked = _settings.WeatherDesktopSkin == WeatherSkin.Starry;
    }

    private void WeatherSkin_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;

        _settings.WeatherDesktopSkin = sender switch
        {
            _ when sender == WeatherSkinLight => WeatherSkin.Light,
            _ when sender == WeatherSkinNeon => WeatherSkin.Neon,
            _ when sender == WeatherSkinWarm => WeatherSkin.Warm,
            _ when sender == WeatherSkinMinimal => WeatherSkin.Minimal,
            _ when sender == WeatherSkinAurora => WeatherSkin.Aurora,
            _ when sender == WeatherSkinSakura => WeatherSkin.Sakura,
            _ when sender == WeatherSkinOcean => WeatherSkin.Ocean,
            _ when sender == WeatherSkinCyber => WeatherSkin.Cyber,
            _ when sender == WeatherSkinStarry => WeatherSkin.Starry,
            _ => WeatherSkin.Dark,
        };

        _host.SaveNow();
        _host.RefreshWeatherWindow();
    }

    private void SetSystemMonitorSkinUi()
    {
        MonitorSkinDark.IsChecked = _settings.SystemMonitorSkin == SystemMonitorSkin.Dark;
        MonitorSkinLight.IsChecked = _settings.SystemMonitorSkin == SystemMonitorSkin.Light;
        MonitorSkinNeon.IsChecked = _settings.SystemMonitorSkin == SystemMonitorSkin.Neon;
        MonitorSkinSakura.IsChecked = _settings.SystemMonitorSkin == SystemMonitorSkin.Sakura;
        MonitorSkinOcean.IsChecked = _settings.SystemMonitorSkin == SystemMonitorSkin.Ocean;
        MonitorSkinForest.IsChecked = _settings.SystemMonitorSkin == SystemMonitorSkin.Forest;
        MonitorSkinSunset.IsChecked = _settings.SystemMonitorSkin == SystemMonitorSkin.Sunset;
        MonitorSkinCyber.IsChecked = _settings.SystemMonitorSkin == SystemMonitorSkin.Cyber;
        MonitorSkinGlass.IsChecked = _settings.SystemMonitorSkin == SystemMonitorSkin.Glass;
        MonitorSkinTransparent.IsChecked = _settings.SystemMonitorSkin == SystemMonitorSkin.Transparent;
    }

    private void SystemMonitorSkin_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;

        _settings.SystemMonitorSkin = sender switch
        {
            _ when sender == MonitorSkinLight => SystemMonitorSkin.Light,
            _ when sender == MonitorSkinNeon => SystemMonitorSkin.Neon,
            _ when sender == MonitorSkinSakura => SystemMonitorSkin.Sakura,
            _ when sender == MonitorSkinOcean => SystemMonitorSkin.Ocean,
            _ when sender == MonitorSkinForest => SystemMonitorSkin.Forest,
            _ when sender == MonitorSkinSunset => SystemMonitorSkin.Sunset,
            _ when sender == MonitorSkinCyber => SystemMonitorSkin.Cyber,
            _ when sender == MonitorSkinGlass => SystemMonitorSkin.Glass,
            _ when sender == MonitorSkinTransparent => SystemMonitorSkin.Transparent,
            _ => SystemMonitorSkin.Dark,
        };

        _host.SaveNow();
        _host.RefreshSystemMonitor();
    }

    private void WeatherKeyBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading) return;

        _settings.WeatherApiKey = WeatherKeyBox.Password.Trim();
        _host.SaveNow();

        if (_settings.WeatherEnabled) _ = RefreshWeatherAsync();
    }

    private void InitializeWeatherRegions()
    {
        _regionUpdating = true;
        WeatherProvinceCombo.Items.Clear();
        foreach (RegionNode province in ChinaRegions.Provinces)
        {
            WeatherProvinceCombo.Items.Add(province);
        }

        _regionUpdating = false;
        SelectWeatherRegionFromSettings();
        SyncWeatherRegion();
    }

    private void SelectWeatherRegionFromSettings()
    {
        _regionUpdating = true;

        RegionNode? province = ChinaRegions.FindProvince(_settings.WeatherProvince);
        if (province == null && _settings.WeatherCity.Length > 0)
        {
            province = ChinaRegions.Provinces.FirstOrDefault(p =>
                p.Children.Any(c => CityMatches(CityDisplayName(p, c), _settings.WeatherCity) ||
                                    CityMatches(c.Name, _settings.WeatherCity)));
        }

        province ??= ChinaRegions.Provinces.FirstOrDefault();
        WeatherProvinceCombo.SelectedItem = province;
        PopulateCities(province, _settings.WeatherCity, _settings.WeatherDistrict);

        _regionUpdating = false;
    }

    private static string CityDisplayName(RegionNode province, RegionNode city) =>
        city.Name == "市辖区" ? province.Name : city.Name;

    private static bool CityMatches(string a, string? b) =>
        b != null && (a == b || a.TrimEnd('市') == b.TrimEnd('市'));

    private void PopulateCities(RegionNode? province, string? cityName, string? districtName)
    {
        WeatherCityCombo.Items.Clear();
        WeatherDistrictCombo.Items.Clear();
        if (province == null) return;

        RegionChoice? selected = null;
        foreach (RegionNode city in province.Children)
        {
            var choice = new RegionChoice(CityDisplayName(province, city), city);
            WeatherCityCombo.Items.Add(choice);

            if (selected == null && (city.Name == cityName || CityMatches(choice.Display, cityName)))
            {
                selected = choice;
            }
        }

        if (selected == null && WeatherCityCombo.Items.Count > 0)
        {
            selected = (RegionChoice)WeatherCityCombo.Items[0];
        }

        if (selected != null) WeatherCityCombo.SelectedItem = selected;
        else WeatherCityCombo.SelectedIndex = -1;

        PopulateDistricts(selected?.Node, districtName);
    }

    private void PopulateDistricts(RegionNode? city, string? districtName)
    {
        WeatherDistrictCombo.Items.Clear();
        if (city == null) return;

        RegionNode? selected = null;
        foreach (RegionNode district in city.Children)
        {
            WeatherDistrictCombo.Items.Add(district);

            if (selected == null && district.Name == districtName)
            {
                selected = district;
            }
        }

        if (selected == null && WeatherDistrictCombo.Items.Count > 0)
        {
            selected = (RegionNode)WeatherDistrictCombo.Items[0];
        }

        if (selected != null) WeatherDistrictCombo.SelectedItem = selected;
        else WeatherDistrictCombo.SelectedIndex = -1;
    }

    private void WeatherProvince_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_regionUpdating) return;
        if (WeatherProvinceCombo.SelectedItem is not RegionNode province) return;

        _regionUpdating = true;
        PopulateCities(province, _settings.WeatherCity, null);
        _regionUpdating = false;
        OnWeatherRegionChanged();
    }

    private void WeatherCity_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_regionUpdating) return;
        if (WeatherCityCombo.SelectedItem is not RegionChoice choice) return;

        _regionUpdating = true;
        PopulateDistricts(choice.Node, null);
        _regionUpdating = false;
        OnWeatherRegionChanged();
    }

    private void WeatherDistrict_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_regionUpdating) return;
        OnWeatherRegionChanged();
    }

    private void OnWeatherRegionChanged()
    {
        SyncWeatherRegion();
        _host.SaveNow();

        if (_settings.WeatherEnabled) _ = RefreshWeatherAsync();
    }

    private void SyncWeatherRegion()
    {
        if (WeatherProvinceCombo.SelectedItem is not RegionNode province) return;
        if (WeatherCityCombo.SelectedItem is not RegionChoice city) return;

        _settings.WeatherProvince = province.Name;
        _settings.WeatherCity = city.Node.Name;
        _settings.WeatherDistrict = WeatherDistrictCombo.SelectedItem is RegionNode district
            ? district.Name
            : string.Empty;
    }

    private void RefreshWeather_Click(object sender, RoutedEventArgs e)
    {
        _settings.WeatherApiKey = WeatherKeyBox.Password.Trim();
        SyncWeatherRegion();
        _host.SaveNow();

        if (!_settings.WeatherEnabled)
        {
            WeatherText.Text = "请先打开天气预报开关。";
            return;
        }

        _ = RefreshWeatherAsync();
    }

    private async Task RefreshWeatherAsync()
    {
        if (!_settings.WeatherEnabled)
        {
            WeatherText.Text = "未启用";
            return;
        }

        string key = WeatherKeyBox.Password.Trim();
        SyncWeatherRegion();

        string province = _settings.WeatherProvince;
        string city = _settings.WeatherCity;
        string district = _settings.WeatherDistrict;
        _settings.WeatherApiKey = key;

        if (key.Length == 0)
        {
            WeatherText.Text = "请填写和风天气 API Key。";
            return;
        }

        if (province.Length == 0 || city.Length == 0)
        {
            WeatherText.Text = "请选择省份和城市。";
            return;
        }

        if (district.Length == 0)
        {
            WeatherText.Text = "请选择区县。";
            return;
        }

        _weatherCts?.Cancel();
        var cts = new CancellationTokenSource();
        _weatherCts = cts;

        WeatherText.Text = "正在获取天气…";

        try
        {
            WeatherReport report = await WeatherService.FetchAsync(key, province, city, district, cts.Token);
            if (cts.IsCancellationRequested) return;
            WeatherText.Text = FormatWeather(report);
            _host.UpdateWeatherReport(report);
        }
        catch (OperationCanceledException)
        {
            // 窗口关闭或发起了新请求
        }
        catch (WeatherException ex)
        {
            if (!cts.IsCancellationRequested)
            {
                WeatherText.Text = "天气获取失败:" + ex.Message;
            }
        }
        catch (Exception)
        {
            if (!cts.IsCancellationRequested)
            {
                WeatherText.Text = "天气获取失败,请稍后重试。";
            }
        }
        finally
        {
            if (ReferenceEquals(_weatherCts, cts))
            {
                _weatherCts = null;
            }

            cts.Dispose();
        }
    }

    private static string FormatWeather(WeatherReport report)
    {
        WeatherNow now = report.Now;
        var sb = new StringBuilder();
        sb.AppendLine($"{now.City} · {now.Text} {now.Temp}°C(体感 {now.FeelsLike}°C)");
        sb.AppendLine($"{now.WindDir} {now.WindScale} 级 · 湿度 {now.Humidity}%");

        if (report.Days.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("未来三天:");
            foreach (WeatherDay day in report.Days)
            {
                sb.AppendLine($"{day.Date}  {day.TextDay}  {day.TempMin}~{day.TempMax}°C");
            }
        }

        return sb.ToString().TrimEnd();
    }

    private void LoadTrayIconUi()
    {
        IconSnowflake.IsChecked = _settings.TrayIcon == TrayIconKind.Snowflake;
        IconSparkle.IsChecked = _settings.TrayIcon == TrayIconKind.Sparkle;
        IconFirefly.IsChecked = _settings.TrayIcon == TrayIconKind.Firefly;
        IconLeaf.IsChecked = _settings.TrayIcon == TrayIconKind.Leaf;
        IconBubble.IsChecked = _settings.TrayIcon == TrayIconKind.Bubble;
        IconPlanet.IsChecked = _settings.TrayIcon == TrayIconKind.Planet;
        IconMoon.IsChecked = _settings.TrayIcon == TrayIconKind.Moon;
        IconCloud.IsChecked = _settings.TrayIcon == TrayIconKind.Cloud;
        IconHeart.IsChecked = _settings.TrayIcon == TrayIconKind.Heart;
        IconDiamond.IsChecked = _settings.TrayIcon == TrayIconKind.Diamond;
        IconFlame.IsChecked = _settings.TrayIcon == TrayIconKind.Flame;
        IconBolt.IsChecked = _settings.TrayIcon == TrayIconKind.Bolt;
        ApplyWindowIcon();
    }

    private void ApplyWindowIcon()
    {
        string path = _settings.TrayIcon switch
        {
            TrayIconKind.Sparkle => "pack://application:,,,/icons/sparkle.ico",
            TrayIconKind.Firefly => "pack://application:,,,/icons/firefly.ico",
            TrayIconKind.Leaf => "pack://application:,,,/icons/leaf.ico",
            TrayIconKind.Bubble => "pack://application:,,,/icons/bubble.ico",
            TrayIconKind.Planet => "pack://application:,,,/icons/planet.ico",
            TrayIconKind.Moon => "pack://application:,,,/icons/moon.ico",
            TrayIconKind.Cloud => "pack://application:,,,/icons/cloud.ico",
            TrayIconKind.Heart => "pack://application:,,,/icons/heart.ico",
            TrayIconKind.Diamond => "pack://application:,,,/icons/diamond.ico",
            TrayIconKind.Flame => "pack://application:,,,/icons/flame.ico",
            TrayIconKind.Bolt => "pack://application:,,,/icons/bolt.ico",
            _ => "pack://application:,,,/app.ico",
        };

        try
        {
            Icon = BitmapFrame.Create(new Uri(path));
        }
        catch
        {
            // 忽略,保留默认窗口图标
        }
    }

    private void TrayIcon_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;

        TrayIconKind kind;
        if (sender == IconSnowflake) kind = TrayIconKind.Snowflake;
        else if (sender == IconSparkle) kind = TrayIconKind.Sparkle;
        else if (sender == IconFirefly) kind = TrayIconKind.Firefly;
        else if (sender == IconLeaf) kind = TrayIconKind.Leaf;
        else if (sender == IconBubble) kind = TrayIconKind.Bubble;
        else if (sender == IconPlanet) kind = TrayIconKind.Planet;
        else if (sender == IconMoon) kind = TrayIconKind.Moon;
        else if (sender == IconCloud) kind = TrayIconKind.Cloud;
        else if (sender == IconHeart) kind = TrayIconKind.Heart;
        else if (sender == IconDiamond) kind = TrayIconKind.Diamond;
        else if (sender == IconFlame) kind = TrayIconKind.Flame;
        else if (sender == IconBolt) kind = TrayIconKind.Bolt;
        else return;

        _settings.TrayIcon = kind;
        ApplyWindowIcon();
        _host.ApplySettings();
    }

    private void UiTheme_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;

        _settings.UiTheme = sender switch
        {
            _ when sender == UiLight => UiTheme.Light,
            _ when sender == UiGreen => UiTheme.Green,
            _ when sender == UiSunset => UiTheme.Sunset,
            _ when sender == UiOcean => UiTheme.Ocean,
            _ when sender == UiLavender => UiTheme.Lavender,
            _ when sender == UiMidnight => UiTheme.Midnight,
            _ when sender == UiSakura => UiTheme.Sakura,
            _ when sender == UiForest => UiTheme.Forest,
            _ when sender == UiCoffee => UiTheme.Coffee,
            _ when sender == UiCyber => UiTheme.Cyber,
            _ when sender == UiAurora => UiTheme.Aurora,
            _ => UiTheme.Dark,
        };

        ApplyUiTheme();
        // 主题块与轮换块使用动态资源自动换色,不必重建;
        // 只刷新使用静态画刷的显示器行。
        BuildMonitorRows();
        _host.ApplySettings();
    }

    private void InteractionTab_Checked(object sender, RoutedEventArgs e)
    {
        if (InteractionTrail == null) return;

        InteractionTrail.Visibility = sender == SubTrail ? Visibility.Visible : Visibility.Collapsed;
        InteractionClick.Visibility = sender == SubClick ? Visibility.Visible : Visibility.Collapsed;
        InteractionGesture.Visibility = sender == SubGesture ? Visibility.Visible : Visibility.Collapsed;
        InteractionMusic.Visibility = sender == SubMusic ? Visibility.Visible : Visibility.Collapsed;
        InteractionPet.Visibility = sender == SubPet ? Visibility.Visible : Visibility.Collapsed;
        InteractionText.Visibility = sender == SubText ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (sender is not FrameworkElement element || element.Tag is not string tag) return;

        switch (tag)
        {
            case "Theme":
                ShowPage(PageTheme);
                break;
            case "Particles":
                ShowPage(PageParticles);
                break;
            case "Interaction":
                ShowPage(PageInteraction);
                break;
            case "Schedule":
                ShowPage(PageSchedule);
                break;
            case "Weather":
                ShowPage(PageWeather);
                break;
            case "Display":
                ShowPage(PageDisplay);
                break;
            case "System":
                ShowPage(PageSystem);
                break;
        }
    }

    private void ShowPage(FrameworkElement page)
    {
        PageTheme.Visibility = page == PageTheme ? Visibility.Visible : Visibility.Collapsed;
        PageParticles.Visibility = page == PageParticles ? Visibility.Visible : Visibility.Collapsed;
        PageInteraction.Visibility = page == PageInteraction ? Visibility.Visible : Visibility.Collapsed;
        PageSchedule.Visibility = page == PageSchedule ? Visibility.Visible : Visibility.Collapsed;
        PageWeather.Visibility = page == PageWeather ? Visibility.Visible : Visibility.Collapsed;
        PageDisplay.Visibility = page == PageDisplay ? Visibility.Visible : Visibility.Collapsed;
        PageSystem.Visibility = page == PageSystem ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BuildRotationChips()
    {
        RotationPanel.Children.Clear();
        var style = (Style)FindResource("ChipCheck");

        foreach (ThemeKind kind in ThemeCatalog.Order)
        {
            var chip = new CheckBox
            {
                Style = style,
                Content = ThemeCatalog.Get(kind).Name,
                Tag = kind,
                Margin = new Thickness(0, 0, 6, 6),
                IsChecked = _settings.RotationThemes.Contains(kind),
            };

            chip.Checked += RotationChip_Changed;
            chip.Unchecked += RotationChip_Changed;
            RotationPanel.Children.Add(chip);
        }
    }

    private void RotationChip_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (sender is not CheckBox chip || chip.Tag is not ThemeKind kind) return;

        if (chip.IsChecked == true)
        {
            if (!_settings.RotationThemes.Contains(kind))
            {
                _settings.RotationThemes.Add(kind);
            }
        }
        else
        {
            _settings.RotationThemes.Remove(kind);
        }

        _host.ApplySettings();
    }

    private void RotationToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.ThemeRotationEnabled = RotationToggle.IsChecked == true;
        _host.ApplySettings();
    }

    private void RotationInterval_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;

        if (RotLaunch.IsChecked == true)
        {
            _settings.RotationInterval = RotationInterval.Launch;
        }
        else if (RotDaily.IsChecked == true)
        {
            _settings.RotationInterval = RotationInterval.Daily;
        }
        else
        {
            _settings.RotationInterval = RotationInterval.Hourly;
        }

        _host.ApplySettings();
    }

    private void BuildMonitorRows()
    {
        MonitorPanel.Children.Clear();

        var switchStyle = (Style)FindResource("Switch");
        var sliderStyle = (Style)FindResource("SlimSlider");
        var buttonStyle = (Style)FindResource("GhostButton");
        var subText = (Brush)FindResource("SubTextBrush");
        var textBrush = (Brush)FindResource("TextBrush");

        foreach (MonitorInfo monitor in MonitorLayout.GetMonitors())
        {
            MonitorConfig config = _settings.Monitors
                .FirstOrDefault(m => m.DeviceName == monitor.DeviceName)
                ?? new MonitorConfig { DeviceName = monitor.DeviceName };

            if (!_settings.Monitors.Contains(config))
            {
                _settings.Monitors.Add(config);
            }

            var row = new Border
            {
                Background = (Brush)FindResource("RowBrush"),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10),
                Margin = new Thickness(0, 0, 0, 8),
            };

            var stack = new StackPanel();

            var header = new Grid();
            header.Children.Add(new TextBlock
            {
                Text = $"{monitor.DisplayName}   {monitor.DeviceName}",
                Foreground = textBrush,
                FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center,
            });

            var toggle = new CheckBox
            {
                Style = switchStyle,
                IsChecked = config.Enabled,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
            };
            toggle.Checked += (_, _) =>
            {
                if (_loading) return;
                config.Enabled = true;
                _host.ApplySettings();
            };
            toggle.Unchecked += (_, _) =>
            {
                if (_loading) return;
                config.Enabled = false;
                _host.ApplySettings();
            };
            header.Children.Add(toggle);
            stack.Children.Add(header);

            var controls = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 8, 0, 0),
            };

            var themeButton = new Button
            {
                Style = buttonStyle,
                Padding = new Thickness(10, 5, 10, 5),
                FontSize = 12,
                Content = "主题:" + (config.Theme == null
                    ? "跟随全局"
                    : ThemeCatalog.Get(config.Theme.Value).Name),
            };
            themeButton.Click += (_, _) =>
            {
                if (_loading) return;

                int index = config.Theme == null ? 0 : (int)config.Theme.Value + 1;
                int total = ThemeCatalog.Order.Length + 1;
                int next = (index + 1) % total;
                config.Theme = next == 0 ? null : ThemeCatalog.Order[next - 1];

                themeButton.Content = "主题:" + (config.Theme == null
                    ? "跟随全局"
                    : ThemeCatalog.Get(config.Theme.Value).Name);
                _host.ApplySettings();
            };
            controls.Children.Add(themeButton);

            controls.Children.Add(new TextBlock
            {
                Text = "密度",
                Foreground = subText,
                FontSize = 12,
                Margin = new Thickness(12, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
            });

            var densitySlider = new Slider
            {
                Style = sliderStyle,
                Width = 90,
                Minimum = 0.2,
                Maximum = 2.0,
                Value = config.DensityScale,
                VerticalAlignment = VerticalAlignment.Center,
            };

            var densityLabel = new TextBlock
            {
                Text = $"×{config.DensityScale:0.0}",
                Foreground = subText,
                FontSize = 12,
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };

            densitySlider.ValueChanged += (_, args) =>
            {
                if (_loading) return;
                config.DensityScale = Math.Round(args.NewValue, 2);
                densityLabel.Text = $"×{config.DensityScale:0.0}";
                _host.ApplySettings();
            };

            controls.Children.Add(densitySlider);
            controls.Children.Add(densityLabel);
            stack.Children.Add(controls);
            row.Child = stack;
            MonitorPanel.Children.Add(row);
        }
    }

    private void BuildThemeChips()
    {
        ThemePanel.Children.Clear();
        var chipStyle = (Style)FindResource("ChipRadio");

        foreach (ThemeKind kind in ThemeCatalog.Order)
        {
            ThemeDefinition definition = ThemeCatalog.Get(kind);

            var content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
            };

            content.Children.Add(new Border
            {
                Width = 8,
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(ToColor(definition.Colors[0])),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
            });

            content.Children.Add(new TextBlock
            {
                Text = definition.Name,
                FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center,
            });

            var chip = new RadioButton
            {
                GroupName = "Theme",
                Style = chipStyle,
                Tag = kind,
                Content = content,
                Margin = new Thickness(0, 0, 8, 8),
            };

            chip.Checked += ThemeChip_Checked;
            ThemePanel.Children.Add(chip);

            if (kind == _settings.Theme)
            {
                chip.IsChecked = true;
            }
        }
    }

    private void LoadValues()
    {
        MasterToggle.IsChecked = _settings.Enabled;

        ModeLayer.IsChecked = _settings.Mode == DisplayMode.DesktopLayer;
        ModeOverlay.IsChecked = _settings.Mode == DisplayMode.Overlay;

        SizeSlider.Value = _settings.SizeScale;
        DensitySlider.Value = _settings.Density;
        SpeedSlider.Value = _settings.Speed;
        WindSlider.Value = _settings.WindAngle;
        OpacitySlider.Value = _settings.Opacity;

        TrailToggle.IsChecked = _settings.TrailEnabled;
        TrailSizeSlider.Value = _settings.TrailSize;
        TrailDensitySlider.Value = _settings.TrailDensity;
        TrailLifeSlider.Value = _settings.TrailLife;
        TrailOpacitySlider.Value = _settings.TrailOpacity;
        TrailSizeSlider.IsEnabled = _settings.TrailEnabled;
        TrailDensitySlider.IsEnabled = _settings.TrailEnabled;
        TrailLifeSlider.IsEnabled = _settings.TrailEnabled;
        TrailOpacitySlider.IsEnabled = _settings.TrailEnabled;

        ClickToggle.IsChecked = _settings.ClickEffects;
        ClickSizeSlider.Value = _settings.ClickBurstSize;
        ClickCountSlider.Value = _settings.ClickBurstCount;
        ClickSpeedSlider.Value = _settings.ClickBurstSpeed;
        ClickLifeSlider.Value = _settings.ClickBurstLife;

        NightToggle.IsChecked = _settings.NightPauseEnabled;
        NightStartBox.Text = _settings.NightStart;
        NightEndBox.Text = _settings.NightEnd;
        NightStartBox.IsEnabled = _settings.NightPauseEnabled;
        NightEndBox.IsEnabled = _settings.NightPauseEnabled;

        BatteryToggle.IsChecked = _settings.BatterySaver;

        CustomToggle.IsChecked = _settings.UseCustomParticles;
        SpriteSizeSlider.Value = _settings.SpriteSize;
        SpriteSizeValue.Text = $"{_settings.SpriteSize:0}";
        UpdateSpriteCount();

        MusicToggle.IsChecked = _settings.MusicReactive;
        MusicSensitivitySlider.Value = _settings.MusicSensitivity;
        MusicSensitivityValue.Text = $"{_settings.MusicSensitivity:0.0}×";
        MusicSizeSlider.Value = _settings.MusicBurstSize;
        MusicCountSlider.Value = _settings.MusicBurstCount;
        MusicLifeSlider.Value = _settings.MusicBurstLife;
        UpdateMusicStatus();

        PetToggle.IsChecked = _settings.PetEnabled;
        PetSizeSlider.Value = _settings.PetSize;
        PetSizeValue.Text = $"{_settings.PetSize:0}";
        PetSpeedSlider.Value = _settings.PetFollowSpeed;
        PetOpacitySlider.Value = _settings.PetOpacity;
        PetTrailSlider.Value = _settings.PetTrailAmount;

        RotationToggle.IsChecked = _settings.ThemeRotationEnabled;
        RotLaunch.IsChecked = _settings.RotationInterval == RotationInterval.Launch;
        RotHourly.IsChecked = _settings.RotationInterval == RotationInterval.Hourly;
        RotDaily.IsChecked = _settings.RotationInterval == RotationInterval.Daily;

        UiDark.IsChecked = _settings.UiTheme == UiTheme.Dark;
        UiLight.IsChecked = _settings.UiTheme == UiTheme.Light;
        UiGreen.IsChecked = _settings.UiTheme == UiTheme.Green;
        UiSunset.IsChecked = _settings.UiTheme == UiTheme.Sunset;
        UiOcean.IsChecked = _settings.UiTheme == UiTheme.Ocean;
        UiLavender.IsChecked = _settings.UiTheme == UiTheme.Lavender;
        UiMidnight.IsChecked = _settings.UiTheme == UiTheme.Midnight;
        UiSakura.IsChecked = _settings.UiTheme == UiTheme.Sakura;
        UiForest.IsChecked = _settings.UiTheme == UiTheme.Forest;
        UiCoffee.IsChecked = _settings.UiTheme == UiTheme.Coffee;
        UiCyber.IsChecked = _settings.UiTheme == UiTheme.Cyber;
        UiAurora.IsChecked = _settings.UiTheme == UiTheme.Aurora;
        LoadTrayIconUi();
        LoadAmbienceUi();

        bool autoStart = AutostartService.IsEnabled();
        AutoStartToggle.IsChecked = autoStart;
        AutoStartHint.Text = autoStart
            ? "已随 Windows 启动(移动程序位置后需重新勾选)"
            : "勾选后随 Windows 启动";

        PauseFsToggle.IsChecked = _settings.PauseOnFullscreen;
        SystemMonitorToggle.IsChecked = _settings.SystemMonitorEnabled;
        SystemMonitorOffsetSlider.Value = Math.Round(_settings.SystemMonitorOffsetX);
        SystemMonitorOffsetValue.Text = $"{_settings.SystemMonitorOffsetX:0}";
        SystemMonitorScaleSlider.Value = Math.Round(_settings.SystemMonitorScale * 100);

        WeatherToggle.IsChecked = _settings.WeatherEnabled;
        WeatherThemeToggle.IsChecked = _settings.WeatherThemeEnabled;
        WeatherKeyBox.Password = _settings.WeatherApiKey;
        SelectWeatherRegionFromSettings();
        WeatherText.Text = _settings.WeatherEnabled ? "正在获取天气…" : "未启用";
        WeatherDesktopToggle.IsChecked = _settings.WeatherOnDesktop;
        WeatherPosXSlider.Value = Math.Round(_settings.WeatherDesktopX * 100);
        WeatherPosYSlider.Value = Math.Round(_settings.WeatherDesktopY * 100);
        WeatherOpacitySlider.Value = Math.Round(_settings.WeatherDesktopOpacity * 100);
        WeatherScaleSlider.Value = Math.Round(_settings.WeatherDesktopScale * 100);
        SetWeatherSkinUi();
        SetSystemMonitorSkinUi();
        SetScenePresetUi();
        LoadAdaptiveAndAmbientUi();

        Fps30.IsChecked = _settings.Fps == 30;
        Fps60.IsChecked = _settings.Fps == 60;
        Fps120.IsChecked = _settings.Fps == 120;
        Fps240.IsChecked = _settings.Fps == 240;
        CapToRefreshToggle.IsChecked = _settings.CapToRefreshRate;

        UpdateLabels();
    }

    private string BuildFpsText()
    {
        double actual = _host.ActualFps;
        int target = _settings.Fps;
        int effective = _host.EffectiveFps;

        string text = $"FPS {actual:0.0} / 目标 {target}";
        if (effective >= target)
        {
            return text + " · 无封顶";
        }

        string reason;
        if (_host.BatterySaverActive)
        {
            reason = "电池省电";
        }
        else if (_settings.CapToRefreshRate && _host.DisplayRefreshRate > 0 && _host.DisplayRefreshRate < target)
        {
            reason = $"屏幕 {_host.DisplayRefreshRate}Hz";
        }
        else
        {
            reason = "设置面板打开";
        }

        return text + $" · 上限 {effective}({reason})";
    }

    private void UpdateLabels()
    {
        SizeValue.Text = $"{_settings.SizeScale:0.0}×";
        DensityValue.Text = _settings.Density.ToString();
        SpeedValue.Text = $"{_settings.Speed:0.0}×";
        WindValue.Text = $"{_settings.WindAngle:0}°";
        OpacityValue.Text = $"{_settings.Opacity * 100:0}%";
        TrailSizeValue.Text = $"{_settings.TrailSize:0.0}×";
        TrailDensityValue.Text = $"{_settings.TrailDensity:0.0}×";
        TrailLifeValue.Text = $"{_settings.TrailLife:0.0}×";
        TrailOpacityValue.Text = $"{_settings.TrailOpacity * 100:0}%";
        ClickSizeValue.Text = $"{_settings.ClickBurstSize:0.0}×";
        ClickCountValue.Text = $"{_settings.ClickBurstCount:0.0}×";
        ClickSpeedValue.Text = $"{_settings.ClickBurstSpeed:0.0}×";
        ClickLifeValue.Text = $"{_settings.ClickBurstLife:0.0}×";
        MusicSizeValue.Text = $"{_settings.MusicBurstSize:0.0}×";
        MusicCountValue.Text = $"{_settings.MusicBurstCount:0.0}×";
        MusicSensitivityValue.Text = $"{_settings.MusicSensitivity:0.0}×";
        MusicLifeValue.Text = $"{_settings.MusicBurstLife:0.0}×";
        PetSizeValue.Text = $"{_settings.PetSize:0}";
        PetSpeedValue.Text = $"{_settings.PetFollowSpeed:0.0}×";
        PetOpacityValue.Text = $"{_settings.PetOpacity * 100:0}%";
        PetTrailValue.Text = $"{_settings.PetTrailAmount:0.0}×";
        WeatherPosXValue.Text = $"{_settings.WeatherDesktopX * 100:0}%";
        WeatherPosYValue.Text = $"{_settings.WeatherDesktopY * 100:0}%";
        WeatherOpacityValue.Text = $"{_settings.WeatherDesktopOpacity * 100:0}%";
        WeatherScaleValue.Text = $"{_settings.WeatherDesktopScale * 100:0}%";
        SystemMonitorOffsetValue.Text = $"{_settings.SystemMonitorOffsetX:0}";
        SystemMonitorScaleValue.Text = $"{_settings.SystemMonitorScale * 100:0}%";
    }

    public void RefreshFromSettings()
    {
        _loading = true;

        MasterToggle.IsChecked = _settings.Enabled;
        ModeLayer.IsChecked = _settings.Mode == DisplayMode.DesktopLayer;
        ModeOverlay.IsChecked = _settings.Mode == DisplayMode.Overlay;

        SizeSlider.Value = _settings.SizeScale;
        DensitySlider.Value = _settings.Density;
        SpeedSlider.Value = _settings.Speed;
        WindSlider.Value = _settings.WindAngle;
        OpacitySlider.Value = _settings.Opacity;

        TrailToggle.IsChecked = _settings.TrailEnabled;
        TrailSizeSlider.Value = _settings.TrailSize;
        TrailDensitySlider.Value = _settings.TrailDensity;
        TrailLifeSlider.Value = _settings.TrailLife;
        TrailOpacitySlider.Value = _settings.TrailOpacity;
        TrailSizeSlider.IsEnabled = _settings.TrailEnabled;
        TrailDensitySlider.IsEnabled = _settings.TrailEnabled;
        TrailLifeSlider.IsEnabled = _settings.TrailEnabled;
        TrailOpacitySlider.IsEnabled = _settings.TrailEnabled;

        ClickToggle.IsChecked = _settings.ClickEffects;
        ClickSizeSlider.Value = _settings.ClickBurstSize;
        ClickCountSlider.Value = _settings.ClickBurstCount;
        ClickSpeedSlider.Value = _settings.ClickBurstSpeed;
        ClickLifeSlider.Value = _settings.ClickBurstLife;

        NightToggle.IsChecked = _settings.NightPauseEnabled;
        NightStartBox.Text = _settings.NightStart;
        NightEndBox.Text = _settings.NightEnd;
        NightStartBox.IsEnabled = _settings.NightPauseEnabled;
        NightEndBox.IsEnabled = _settings.NightPauseEnabled;
        BatteryToggle.IsChecked = _settings.BatterySaver;

        CustomToggle.IsChecked = _settings.UseCustomParticles;
        SpriteSizeSlider.Value = _settings.SpriteSize;
        SpriteSizeValue.Text = $"{_settings.SpriteSize:0}";
        UpdateSpriteCount();

        MusicToggle.IsChecked = _settings.MusicReactive;
        MusicSensitivitySlider.Value = _settings.MusicSensitivity;
        MusicSensitivityValue.Text = $"{_settings.MusicSensitivity:0.0}×";
        MusicSizeSlider.Value = _settings.MusicBurstSize;
        MusicCountSlider.Value = _settings.MusicBurstCount;
        MusicLifeSlider.Value = _settings.MusicBurstLife;
        UpdateMusicStatus();

        PetToggle.IsChecked = _settings.PetEnabled;
        PetSizeSlider.Value = _settings.PetSize;
        PetSizeValue.Text = $"{_settings.PetSize:0}";
        PetSpeedSlider.Value = _settings.PetFollowSpeed;
        PetOpacitySlider.Value = _settings.PetOpacity;
        PetTrailSlider.Value = _settings.PetTrailAmount;

        RotationToggle.IsChecked = _settings.ThemeRotationEnabled;
        RotLaunch.IsChecked = _settings.RotationInterval == RotationInterval.Launch;
        RotHourly.IsChecked = _settings.RotationInterval == RotationInterval.Hourly;
        RotDaily.IsChecked = _settings.RotationInterval == RotationInterval.Daily;

        UiDark.IsChecked = _settings.UiTheme == UiTheme.Dark;
        UiLight.IsChecked = _settings.UiTheme == UiTheme.Light;
        UiGreen.IsChecked = _settings.UiTheme == UiTheme.Green;
        UiSunset.IsChecked = _settings.UiTheme == UiTheme.Sunset;
        UiOcean.IsChecked = _settings.UiTheme == UiTheme.Ocean;
        UiLavender.IsChecked = _settings.UiTheme == UiTheme.Lavender;
        UiMidnight.IsChecked = _settings.UiTheme == UiTheme.Midnight;
        UiSakura.IsChecked = _settings.UiTheme == UiTheme.Sakura;
        UiForest.IsChecked = _settings.UiTheme == UiTheme.Forest;
        UiCoffee.IsChecked = _settings.UiTheme == UiTheme.Coffee;
        UiCyber.IsChecked = _settings.UiTheme == UiTheme.Cyber;
        UiAurora.IsChecked = _settings.UiTheme == UiTheme.Aurora;
        LoadTrayIconUi();
        LoadAmbienceUi();

        WeatherToggle.IsChecked = _settings.WeatherEnabled;
        WeatherThemeToggle.IsChecked = _settings.WeatherThemeEnabled;
        WeatherKeyBox.Password = _settings.WeatherApiKey;
        SelectWeatherRegionFromSettings();
        WeatherText.Text = _settings.WeatherEnabled ? "正在获取天气…" : "未启用";
        WeatherDesktopToggle.IsChecked = _settings.WeatherOnDesktop;
        WeatherPosXSlider.Value = Math.Round(_settings.WeatherDesktopX * 100);
        WeatherPosYSlider.Value = Math.Round(_settings.WeatherDesktopY * 100);
        WeatherOpacitySlider.Value = Math.Round(_settings.WeatherDesktopOpacity * 100);
        WeatherScaleSlider.Value = Math.Round(_settings.WeatherDesktopScale * 100);
        SystemMonitorOffsetSlider.Value = Math.Round(_settings.SystemMonitorOffsetX);
        SystemMonitorScaleSlider.Value = Math.Round(_settings.SystemMonitorScale * 100);
        SetWeatherSkinUi();
        SetSystemMonitorSkinUi();
        SetScenePresetUi();
        LoadAdaptiveAndAmbientUi();

        ApplyUiTheme();
        BuildThemeChips();
        BuildRotationChips();
        BuildMonitorRows();

        _loading = false;
        UpdateLabels();
    }

    private void MasterToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.Enabled = MasterToggle.IsChecked == true;
        _host.ApplySettings();
    }

    private void Mode_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.Mode = ModeOverlay.IsChecked == true ? DisplayMode.Overlay : DisplayMode.DesktopLayer;
        _host.ApplySettings();
    }

    private void ThemeChip_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (sender is RadioButton chip && chip.Tag is ThemeKind kind)
        {
            _host.SwitchTheme(kind);
            RefreshParticleTrailValues();
        }
    }

    private void RefreshParticleTrailValues()
    {
        _loading = true;

        SizeSlider.Value = _settings.SizeScale;
        DensitySlider.Value = _settings.Density;
        SpeedSlider.Value = _settings.Speed;
        WindSlider.Value = _settings.WindAngle;
        OpacitySlider.Value = _settings.Opacity;
        TrailSizeSlider.Value = _settings.TrailSize;
        TrailDensitySlider.Value = _settings.TrailDensity;
        TrailLifeSlider.Value = _settings.TrailLife;
        TrailOpacitySlider.Value = _settings.TrailOpacity;

        ClickSizeSlider.Value = _settings.ClickBurstSize;
        ClickCountSlider.Value = _settings.ClickBurstCount;
        ClickSpeedSlider.Value = _settings.ClickBurstSpeed;
        ClickLifeSlider.Value = _settings.ClickBurstLife;
        MusicSensitivitySlider.Value = _settings.MusicSensitivity;
        MusicSizeSlider.Value = _settings.MusicBurstSize;
        MusicCountSlider.Value = _settings.MusicBurstCount;
        MusicLifeSlider.Value = _settings.MusicBurstLife;
        PetSizeSlider.Value = _settings.PetSize;
        PetSpeedSlider.Value = _settings.PetFollowSpeed;
        PetOpacitySlider.Value = _settings.PetOpacity;
        PetTrailSlider.Value = _settings.PetTrailAmount;

        LoadAmbienceUi();
        UpdateLabels();
        _loading = false;
    }

    private void SizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.SizeScale = Math.Round(SizeSlider.Value, 2);
        SizeValue.Text = $"{_settings.SizeScale:0.0}×";
        _host.ApplySettings();
    }

    private void DensitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.Density = (int)Math.Round(DensitySlider.Value);
        DensityValue.Text = _settings.Density.ToString();
        _host.ApplySettings();
    }

    private void SpeedSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.Speed = Math.Round(SpeedSlider.Value, 2);
        SpeedValue.Text = $"{_settings.Speed:0.0}×";
        _host.ApplySettings();
    }

    private void WindSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.WindAngle = Math.Round(WindSlider.Value);
        WindValue.Text = $"{_settings.WindAngle:0}°";
        _host.ApplySettings();
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.Opacity = Math.Round(OpacitySlider.Value, 2);
        OpacityValue.Text = $"{_settings.Opacity * 100:0}%";
        _host.ApplySettings();
    }

    private void Fps_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.Fps = sender == Fps30 ? 30
            : sender == Fps120 ? 120
            : sender == Fps240 ? 240
            : 60;
        _host.ApplySettings();
    }

    private void CapToRefresh_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;

        _settings.CapToRefreshRate = CapToRefreshToggle.IsChecked == true;
        _host.SaveNow();
        _host.RefreshFrameRate();
    }

    private void TrailToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.TrailEnabled = TrailToggle.IsChecked == true;
        TrailSizeSlider.IsEnabled = _settings.TrailEnabled;
        TrailDensitySlider.IsEnabled = _settings.TrailEnabled;
        TrailLifeSlider.IsEnabled = _settings.TrailEnabled;
        TrailOpacitySlider.IsEnabled = _settings.TrailEnabled;
        _host.ApplySettings();
    }

    private void TrailSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.TrailSize = Math.Round(TrailSizeSlider.Value, 2);
        TrailSizeValue.Text = $"{_settings.TrailSize:0.0}×";
        _host.ApplySettings();
    }

    private void TrailDensitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.TrailDensity = Math.Round(TrailDensitySlider.Value, 2);
        TrailDensityValue.Text = $"{_settings.TrailDensity:0.0}×";
        _host.ApplySettings();
    }

    private void TrailLifeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.TrailLife = Math.Round(TrailLifeSlider.Value, 2);
        TrailLifeValue.Text = $"{_settings.TrailLife:0.0}×";
        _host.ApplySettings();
    }

    private void TrailOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.TrailOpacity = Math.Round(TrailOpacitySlider.Value, 2);
        TrailOpacityValue.Text = $"{_settings.TrailOpacity * 100:0}%";
        _host.ApplySettings();
    }

    private void ResetParticleParams_Click(object sender, RoutedEventArgs e)
    {
        _loading = true;

        _settings.SizeScale = 1.0;
        _settings.Density = 140;
        _settings.Speed = 1.0;
        _settings.WindAngle = 15;
        _settings.Opacity = 0.9;
        _settings.Fps = 60;

        SizeSlider.Value = _settings.SizeScale;
        DensitySlider.Value = _settings.Density;
        SpeedSlider.Value = _settings.Speed;
        WindSlider.Value = _settings.WindAngle;
        OpacitySlider.Value = _settings.Opacity;
        Fps60.IsChecked = true;

        UpdateLabels();
        _loading = false;
        _host.ApplySettings();
    }

    private void ResetTrailParams_Click(object sender, RoutedEventArgs e)
    {
        _loading = true;

        _settings.TrailSize = 1.0;
        _settings.TrailDensity = 1.0;
        _settings.TrailLife = 1.0;
        _settings.TrailOpacity = 1.0;

        TrailSizeSlider.Value = _settings.TrailSize;
        TrailDensitySlider.Value = _settings.TrailDensity;
        TrailLifeSlider.Value = _settings.TrailLife;
        TrailOpacitySlider.Value = _settings.TrailOpacity;

        UpdateLabels();
        _loading = false;
        _host.ApplySettings();
    }

    private void ResetClickParams_Click(object sender, RoutedEventArgs e)
    {
        _loading = true;

        _settings.ClickBurstSize = 1.0;
        _settings.ClickBurstCount = 1.0;
        _settings.ClickBurstSpeed = 1.0;
        _settings.ClickBurstLife = 1.0;

        ClickSizeSlider.Value = _settings.ClickBurstSize;
        ClickCountSlider.Value = _settings.ClickBurstCount;
        ClickSpeedSlider.Value = _settings.ClickBurstSpeed;
        ClickLifeSlider.Value = _settings.ClickBurstLife;

        UpdateLabels();
        _loading = false;
        _host.ApplySettings();
    }

    private void ResetMusicParams_Click(object sender, RoutedEventArgs e)
    {
        _loading = true;

        _settings.MusicSensitivity = 1.0;
        _settings.MusicBurstSize = 1.0;
        _settings.MusicBurstCount = 1.0;
        _settings.MusicBurstLife = 1.0;

        MusicSensitivitySlider.Value = _settings.MusicSensitivity;
        MusicSizeSlider.Value = _settings.MusicBurstSize;
        MusicCountSlider.Value = _settings.MusicBurstCount;
        MusicLifeSlider.Value = _settings.MusicBurstLife;

        UpdateLabels();
        _loading = false;
        _host.ApplySettings();
    }

    private void ResetPetParams_Click(object sender, RoutedEventArgs e)
    {
        _loading = true;

        _settings.PetSize = 18;
        _settings.PetFollowSpeed = 1.0;
        _settings.PetOpacity = 1.0;
        _settings.PetTrailAmount = 1.0;

        PetSizeSlider.Value = _settings.PetSize;
        PetSpeedSlider.Value = _settings.PetFollowSpeed;
        PetOpacitySlider.Value = _settings.PetOpacity;
        PetTrailSlider.Value = _settings.PetTrailAmount;

        UpdateLabels();
        _loading = false;
        _host.ApplySettings();
    }

    private void ClickToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.ClickEffects = ClickToggle.IsChecked == true;
        _host.ApplySettings();
    }

    private void ClickSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.ClickBurstSize = Math.Round(ClickSizeSlider.Value, 2);
        ClickSizeValue.Text = $"{_settings.ClickBurstSize:0.0}×";
        _host.ApplySettings();
    }

    private void ClickCountSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.ClickBurstCount = Math.Round(ClickCountSlider.Value, 2);
        ClickCountValue.Text = $"{_settings.ClickBurstCount:0.0}×";
        _host.ApplySettings();
    }

    private void ClickSpeedSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.ClickBurstSpeed = Math.Round(ClickSpeedSlider.Value, 2);
        ClickSpeedValue.Text = $"{_settings.ClickBurstSpeed:0.0}×";
        _host.ApplySettings();
    }

    private void ClickLifeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.ClickBurstLife = Math.Round(ClickLifeSlider.Value, 2);
        ClickLifeValue.Text = $"{_settings.ClickBurstLife:0.0}×";
        _host.ApplySettings();
    }

    private void NightToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.NightPauseEnabled = NightToggle.IsChecked == true;
        NightStartBox.IsEnabled = _settings.NightPauseEnabled;
        NightEndBox.IsEnabled = _settings.NightPauseEnabled;
        _host.ApplySettings();
    }

    private void NightBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading) return;

        if (TryNormalizeTime(NightStartBox.Text, out string start))
        {
            _settings.NightStart = start;
        }

        if (TryNormalizeTime(NightEndBox.Text, out string end))
        {
            _settings.NightEnd = end;
        }

        NightStartBox.Text = _settings.NightStart;
        NightEndBox.Text = _settings.NightEnd;
        _host.ApplySettings();
    }

    private void BatteryToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.BatterySaver = BatteryToggle.IsChecked == true;
        _host.ApplySettings();
    }

    private void CustomToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.UseCustomParticles = CustomToggle.IsChecked == true;
        _host.ApplySettings();
    }

    private void SpriteSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.SpriteSize = Math.Round(SpriteSizeSlider.Value);
        SpriteSizeValue.Text = $"{_settings.SpriteSize:0}";
        _host.ApplySettings();
    }

    private void AddImages_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择粒子图片",
            Filter = "PNG 图片|*.png",
            Multiselect = true,
        };

        if (dialog.ShowDialog(this) != true) return;

        int added = _host.Sprites.ImportFiles(dialog.FileNames);
        _host.ReloadSprites();
        UpdateSpriteCount();

        if (added > 0 && !_settings.UseCustomParticles)
        {
            _settings.UseCustomParticles = true;
            _loading = true;
            CustomToggle.IsChecked = true;
            _loading = false;
        }

        _host.ApplySettings();

        if (added == 0)
        {
            MessageBox.Show(this, "没有添加任何图片(仅支持 PNG)。", "拾光桌",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void OpenParticlesFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.IO.Directory.CreateDirectory(SpriteStore.Folder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{SpriteStore.Folder}\"")
            {
                UseShellExecute = true,
            });
        }
        catch
        {
            // 忽略
        }
    }

    private void ClearParticles_Click(object sender, RoutedEventArgs e)
    {
        MessageBoxResult result = MessageBox.Show(this,
            "确定清空所有自定义粒子图片吗?此操作不可恢复。", "拾光桌",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        _host.Sprites.Clear();
        _host.ReloadSprites();
        UpdateSpriteCount();
        _host.ApplySettings();
    }

    private void ExportPack_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "导出主题包",
            Filter = "拾光桌 主题包|*.dfxpack",
            FileName = "desktopfx-theme.dfxpack",
        };

        if (dialog.ShowDialog(this) != true) return;

        try
        {
            ThemePackService.Export(dialog.FileName, _settings);
            MessageBox.Show(this, "主题包已导出。", "拾光桌",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "导出失败:" + ex.Message, "拾光桌",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ImportPack_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "导入主题包",
            Filter = "拾光桌 主题包|*.dfxpack;*.zip",
        };

        if (dialog.ShowDialog(this) != true) return;

        if (!ThemePackService.Import(dialog.FileName, _host.Sprites, out AppSettings? imported, out string error))
        {
            MessageBox.Show(this, "导入失败:" + error, "拾光桌",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (imported != null)
        {
            _host.ImportSettings(imported);
        }

        _host.ReloadSprites();
        UpdateSpriteCount();
        RefreshFromSettings();

        MessageBox.Show(this, "主题包已导入。", "拾光桌",
            MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void UpdateSpriteCount()
    {
        SpriteCountText.Text = $"已加载 {_host.Sprites.Count} 张图片";
    }

    private void MusicToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.MusicReactive = MusicToggle.IsChecked == true;
        _host.ApplySettings();
        UpdateMusicStatus();
    }

    private void MusicSensitivitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.MusicSensitivity = Math.Round(MusicSensitivitySlider.Value, 2);
        MusicSensitivityValue.Text = $"{_settings.MusicSensitivity:0.0}×";
        _host.ApplySettings();
    }

    private void MusicSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.MusicBurstSize = Math.Round(MusicSizeSlider.Value, 2);
        MusicSizeValue.Text = $"{_settings.MusicBurstSize:0.0}×";
        _host.ApplySettings();
    }

    private void MusicCountSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.MusicBurstCount = Math.Round(MusicCountSlider.Value, 2);
        MusicCountValue.Text = $"{_settings.MusicBurstCount:0.0}×";
        _host.ApplySettings();
    }

    private void MusicLifeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.MusicBurstLife = Math.Round(MusicLifeSlider.Value, 2);
        MusicLifeValue.Text = $"{_settings.MusicBurstLife:0.0}×";
        _host.ApplySettings();
    }

    private void UpdateMusicStatus()
    {
        MusicStatusText.Text = _host.AudioStatus;
    }

    private void PetToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.PetEnabled = PetToggle.IsChecked == true;
        _host.ApplySettings();
    }

    private void PetSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.PetSize = Math.Round(PetSizeSlider.Value);
        PetSizeValue.Text = $"{_settings.PetSize:0}";
        _host.ApplySettings();
    }

    private void PetSpeedSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.PetFollowSpeed = Math.Round(PetSpeedSlider.Value, 2);
        PetSpeedValue.Text = $"{_settings.PetFollowSpeed:0.0}×";
        _host.ApplySettings();
    }

    private void PetOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.PetOpacity = Math.Round(PetOpacitySlider.Value, 2);
        PetOpacityValue.Text = $"{_settings.PetOpacity * 100:0}%";
        _host.ApplySettings();
    }

    private void PetTrailSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.PetTrailAmount = Math.Round(PetTrailSlider.Value, 2);
        PetTrailValue.Text = $"{_settings.PetTrailAmount:0.0}×";
        _host.ApplySettings();
    }

    private void AutoStart_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;

        bool enabled = AutoStartToggle.IsChecked == true;
        if (!AutostartService.SetEnabled(enabled))
        {
            MessageBox.Show(this, "写入开机启动项失败,请检查权限或杀毒软件设置。",
                "拾光桌", MessageBoxButton.OK, MessageBoxImage.Warning);

            _loading = true;
            AutoStartToggle.IsChecked = !enabled;
            _loading = false;
            return;
        }

        _settings.AutoStart = enabled;
        AutoStartHint.Text = enabled
            ? "已随 Windows 启动(移动程序位置后需重新勾选)"
            : "勾选后随 Windows 启动";
        _host.ApplySettings();
    }

    private void PauseFs_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.PauseOnFullscreen = PauseFsToggle.IsChecked == true;
        _host.ApplySettings();
    }

    private void SystemMonitorToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.SystemMonitorEnabled = SystemMonitorToggle.IsChecked == true;
        _host.SaveNow();
        _host.RefreshSystemMonitor();
    }

    private void SystemMonitorOffsetSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.SystemMonitorOffsetX = Math.Round(SystemMonitorOffsetSlider.Value);
        SystemMonitorOffsetValue.Text = $"{_settings.SystemMonitorOffsetX:0}";
        _host.SaveNow();
        _host.RefreshSystemMonitor();
    }

    private void SystemMonitorScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.SystemMonitorScale = Math.Round(SystemMonitorScaleSlider.Value / 100.0, 2);
        SystemMonitorScaleValue.Text = $"{SystemMonitorScaleSlider.Value:0}%";
        _host.SaveNow();
        _host.RefreshSystemMonitor();
    }

    private void OpenConfigFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.IO.Directory.CreateDirectory(SettingsStore.Dir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{SettingsStore.Dir}\"")
            {
                UseShellExecute = true,
            });
        }
        catch
        {
            // 忽略
        }
    }

    private void ResetDefaults_Click(object sender, RoutedEventArgs e)
    {
        MessageBoxResult result = MessageBox.Show(this,
            "确定恢复所有设置为默认值吗?自定义粒子图片不会被删除。", "拾光桌",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        _host.ImportSettings(new AppSettings());
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    private void Exit_Click(object sender, RoutedEventArgs e)
    {
        _host.RequestExit();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyTitleBarTheme(_settings.UiTheme == UiTheme.Light);
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        SaveWindowPlacement();
        _settings.WeatherApiKey = WeatherKeyBox.Password.Trim();
        SyncWeatherRegion();
        _host.SaveNow();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _perfTimer.Stop();
        _weatherTimer.Stop();
        _weatherCts?.Cancel();
        _performance.Dispose();
        base.OnClosed(e);
    }

    private static bool TryNormalizeTime(string? text, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(text)) return false;

        string[] parts = text.Trim().Split(':');
        if (parts.Length != 2) return false;
        if (!int.TryParse(parts[0], out int hour) || hour is < 0 or > 23) return false;
        if (!int.TryParse(parts[1], out int minute) || minute is < 0 or > 59) return false;

        normalized = $"{hour:00}:{minute:00}";
        return true;
    }

    private static Color ToColor(uint argb) =>
        Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
}
