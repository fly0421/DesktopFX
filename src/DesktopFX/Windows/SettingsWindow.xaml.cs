using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopFX.Engine;
using DesktopFX.Interop;
using DesktopFX.Models;
using DesktopFX.Services;

namespace DesktopFX.Windows;

public partial class SettingsWindow : Window
{
    private readonly EffectHost _host;
    private readonly AppSettings _settings;
    private readonly ProcessPerformance _performance = new();
    private readonly DispatcherTimer _perfTimer;
    private bool _loading = true;

    public SettingsWindow(EffectHost host)
    {
        _host = host;
        _settings = host.Settings;

        InitializeComponent();
        RestoreWindowPlacement();
        ApplyUiTheme();
        BuildThemeChips();
        BuildMonitorRows();
        BuildRotationChips();
        LoadValues();
        RestorePage();
        _loading = false;

        _perfTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(1),
        };
        _perfTimer.Tick += (_, _) =>
        {
            _performance.Update();
            PerfText.Text = _performance.Describe();
        };
        _perfTimer.Start();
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
        if (NavDisplay.IsChecked == true) return "Display";
        if (NavSystem.IsChecked == true) return "System";
        return "Theme";
    }

    private void ApplyUiTheme()
    {
        bool light = _settings.UiTheme == UiTheme.Light;

        SetBrush("WindowBgBrush", light ? "#F4F6FB" : "#0F1115");
        SetBrush("TextBrush", light ? "#1A1F2B" : "#E8ECF4");
        SetBrush("SubTextBrush", light ? "#667085" : "#8B93A7");
        SetBrush("AccentBrush", light ? "#3B82F6" : "#6EA8FE");
        SetBrush("CardBrush", light ? "#FFFFFF" : "#171A21");
        SetBrush("LineBrush", light ? "#E3E7F0" : "#262B36");
        SetBrush("ChipBrush", light ? "#F0F2F8" : "#1D212B");
        SetBrush("ChipLineBrush", light ? "#D9DEEA" : "#2A3040");
        SetBrush("NavBgBrush", light ? "#ECEFF7" : "#12151C");
        SetBrush("NavHoverBrush", light ? "#E3E8F4" : "#1B1F29");
        SetBrush("NavSelectedBrush", light ? "#DCE8FF" : "#22345A");
        SetBrush("ChipHoverBrush", light ? "#E8ECF5" : "#232833");
        SetBrush("ChipSelectedBrush", light ? "#DCE8FF" : "#22345A");
        SetBrush("TrackBrush", light ? "#D5DBE8" : "#2A3040");
        SetBrush("KnobBrush", light ? "#98A2B3" : "#8B93A7");
        SetBrush("ButtonHoverBrush", light ? "#E9EDF5" : "#252A36");
        SetBrush("ButtonPressedBrush", light ? "#DDE3EE" : "#2E3544");
        SetBrush("RowBrush", light ? "#F7F8FC" : "#14171F");

        ApplyTitleBarTheme(light);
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

    private void UiTheme_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;

        _settings.UiTheme = UiLight.IsChecked == true ? UiTheme.Light : UiTheme.Dark;
        ApplyUiTheme();
        // 主题块与轮换块使用动态资源自动换色,不必重建;
        // 只刷新使用静态画刷的显示器行。
        BuildMonitorRows();
        _host.ApplySettings();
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
        TrailSizeSlider.IsEnabled = _settings.TrailEnabled;

        ClickToggle.IsChecked = _settings.ClickEffects;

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
        UpdateMusicStatus();

        PetToggle.IsChecked = _settings.PetEnabled;
        PetSizeSlider.Value = _settings.PetSize;
        PetSizeValue.Text = $"{_settings.PetSize:0}";

        RotationToggle.IsChecked = _settings.ThemeRotationEnabled;
        RotLaunch.IsChecked = _settings.RotationInterval == RotationInterval.Launch;
        RotHourly.IsChecked = _settings.RotationInterval == RotationInterval.Hourly;
        RotDaily.IsChecked = _settings.RotationInterval == RotationInterval.Daily;

        UiDark.IsChecked = _settings.UiTheme == UiTheme.Dark;
        UiLight.IsChecked = _settings.UiTheme == UiTheme.Light;

        bool autoStart = AutostartService.IsEnabled();
        AutoStartToggle.IsChecked = autoStart;
        AutoStartHint.Text = autoStart
            ? "已随 Windows 启动(移动程序位置后需重新勾选)"
            : "勾选后随 Windows 启动";

        PauseFsToggle.IsChecked = _settings.PauseOnFullscreen;

        Fps30.IsChecked = _settings.Fps == 30;
        Fps60.IsChecked = _settings.Fps == 60;
        Fps120.IsChecked = _settings.Fps == 120;
        Fps240.IsChecked = _settings.Fps == 240;

        UpdateLabels();
    }

    private void UpdateLabels()
    {
        SizeValue.Text = $"{_settings.SizeScale:0.0}×";
        DensityValue.Text = _settings.Density.ToString();
        SpeedValue.Text = $"{_settings.Speed:0.0}×";
        WindValue.Text = $"{_settings.WindAngle:0}°";
        OpacityValue.Text = $"{_settings.Opacity * 100:0}%";
        TrailSizeValue.Text = $"{_settings.TrailSize:0.0}×";
    }

    public void RefreshFromSettings()
    {
        _loading = true;

        MasterToggle.IsChecked = _settings.Enabled;
        ModeLayer.IsChecked = _settings.Mode == DisplayMode.DesktopLayer;
        ModeOverlay.IsChecked = _settings.Mode == DisplayMode.Overlay;

        ClickToggle.IsChecked = _settings.ClickEffects;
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
        UpdateMusicStatus();

        PetToggle.IsChecked = _settings.PetEnabled;
        PetSizeSlider.Value = _settings.PetSize;
        PetSizeValue.Text = $"{_settings.PetSize:0}";

        RotationToggle.IsChecked = _settings.ThemeRotationEnabled;
        RotLaunch.IsChecked = _settings.RotationInterval == RotationInterval.Launch;
        RotHourly.IsChecked = _settings.RotationInterval == RotationInterval.Hourly;
        RotDaily.IsChecked = _settings.RotationInterval == RotationInterval.Daily;

        UiDark.IsChecked = _settings.UiTheme == UiTheme.Dark;
        UiLight.IsChecked = _settings.UiTheme == UiTheme.Light;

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
            _settings.Theme = kind;
            _host.ApplySettings();
        }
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

    private void TrailToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.TrailEnabled = TrailToggle.IsChecked == true;
        TrailSizeSlider.IsEnabled = _settings.TrailEnabled;
        _host.ApplySettings();
    }

    private void TrailSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _settings.TrailSize = Math.Round(TrailSizeSlider.Value, 2);
        TrailSizeValue.Text = $"{_settings.TrailSize:0.0}×";
        _host.ApplySettings();
    }

    private void ClickToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.ClickEffects = ClickToggle.IsChecked == true;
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
            MessageBox.Show(this, "没有添加任何图片(仅支持 PNG)。", "桌面特效",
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
            "确定清空所有自定义粒子图片吗?此操作不可恢复。", "桌面特效",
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
            Filter = "DesktopFX 主题包|*.dfxpack",
            FileName = "desktopfx-theme.dfxpack",
        };

        if (dialog.ShowDialog(this) != true) return;

        try
        {
            ThemePackService.Export(dialog.FileName, _settings);
            MessageBox.Show(this, "主题包已导出。", "桌面特效",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "导出失败:" + ex.Message, "桌面特效",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ImportPack_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "导入主题包",
            Filter = "DesktopFX 主题包|*.dfxpack;*.zip",
        };

        if (dialog.ShowDialog(this) != true) return;

        if (!ThemePackService.Import(dialog.FileName, _host.Sprites, out AppSettings? imported, out string error))
        {
            MessageBox.Show(this, "导入失败:" + error, "桌面特效",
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

        MessageBox.Show(this, "主题包已导入。", "桌面特效",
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

    private void AutoStart_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;

        bool enabled = AutoStartToggle.IsChecked == true;
        if (!AutostartService.SetEnabled(enabled))
        {
            MessageBox.Show(this, "写入开机启动项失败,请检查权限或杀毒软件设置。",
                "桌面特效", MessageBoxButton.OK, MessageBoxImage.Warning);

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
            "确定恢复所有设置为默认值吗?自定义粒子图片不会被删除。", "桌面特效",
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
        _host.SaveNow();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _perfTimer.Stop();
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
