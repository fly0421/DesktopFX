using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopFX.Engine;
using DesktopFX.Interop;
using DesktopFX.Models;
using DesktopFX.Rendering;
using DesktopFX.Windows;

namespace DesktopFX.Services;

public sealed class EffectHost : IDisposable
{
    private sealed class MonitorEffect
    {
        public MonitorInfo Info = null!;
        public ParticleEngine Engine { get; } = new();
        public ThemeKind Theme;
        public bool Enabled;
        public double Scale;
        public double WidthDip;
        public double HeightDip;
        public double DensityScale = 1.0;
    }

    private readonly Dispatcher _dispatcher;
    private readonly AppSettings _settings;
    private readonly List<MonitorEffect> _monitorEffects = new();
    private string _monitorSignature = string.Empty;
    private readonly SpriteStore _sprites = new();
    private readonly AudioReactiveService _audio = new();
    private readonly TrayService _tray;
    private readonly DispatcherTimer _saveTimer;
    private readonly DispatcherTimer _watchTimer;
    private readonly DispatcherTimer _frameTimer;
    private readonly DispatcherTimer _trimTimer;
    private readonly HotkeyWindow? _hotkeySource;
    private uint _frameTimerId;
    private int _framePeriodMs;
    private NativeMethods.MultimediaTimerCallback? _frameTimerCallback;
    private int _tickQueued;

    private EffectWindow? _window;
    private DesktopCompositionRenderer? _compositor;
    private SettingsWindow? _settingsWindow;

    private DisplayMode _appliedMode;
    private bool _appliedEnabled;
    private bool _appliedTrailEnabled;
    private bool _appliedClickEffects;
    private bool _appliedCustomParticles;
    private bool _appliedMusicReactive;
    private bool _appliedPetEnabled;

    private bool _fullscreenPaused;
    private int _fullscreenTrueHits;
    private int _fullscreenFalseHits;
    private bool _nightPaused;
    private bool _batterySaverActive;
    private bool _leftDown;
    private bool _rightDown;
    private bool _visible = true;
    private bool _fallbackOverlay;
    private int _fallbackRetrySeconds;
    private bool _rotationInitialized;
    private bool _highResolutionTimer;
    private int _displayRefreshRate;
    private bool _disposed;

    private double _lastTick;

    public AppSettings Settings => _settings;

    public SpriteStore Sprites => _sprites;

    public string AudioStatus => _settings.MusicReactive
        ? (_audio.IsAvailable ? "已就绪,正在监听系统声音" : _audio.Status)
        : "未启用";

    public void ReloadSprites()
    {
        _sprites.Reload();
        foreach (MonitorEffect effect in _monitorEffects)
        {
            effect.Engine.SetSprites(_sprites.Sprites);
            effect.Engine.Reset(effect.Theme);
        }
    }

    public void ImportSettings(AppSettings imported)
    {
        _settings.CopyFrom(imported);
        _settings.AutoStart = AutostartService.IsEnabled();
        ApplySettings();
        BuildMonitorEffects();
        UpdateVisibility();
        _settingsWindow?.RefreshFromSettings();
        SaveNow();
    }

    public EffectHost()
    {
        _dispatcher = Dispatcher.CurrentDispatcher;
        _settings = SettingsStore.Load();
        _settings.AutoStart = AutostartService.IsEnabled();
        _settings.ApplyThemeProfile(_settings.Theme);

        _appliedMode = _settings.Mode;
        _appliedEnabled = _settings.Enabled;
        _appliedTrailEnabled = _settings.TrailEnabled;
        _appliedClickEffects = _settings.ClickEffects;
        _appliedCustomParticles = _settings.UseCustomParticles;
        _appliedMusicReactive = _settings.MusicReactive;
        _appliedPetEnabled = _settings.PetEnabled;

        _sprites.Reload();

        if (_settings.MusicReactive)
        {
            _audio.Start();
        }

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            SettingsStore.Save(_settings);
        };

        _watchTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _watchTimer.Tick += (_, _) => Watch();

        _trimTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
        _trimTimer.Tick += (_, _) =>
        {
            if (_settingsWindow == null) TrimWorkingSet();
        };

        _frameTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(1000.0 / Math.Clamp(_settings.Fps, 15, 240)),
        };
        _frameTimer.Tick += (_, _) => Tick();

        _tray = new TrayService();
        _tray.ShowSettingsRequested += () => _dispatcher.BeginInvoke(new Action(ShowSettings));
        _tray.ToggleRequested += () => _dispatcher.BeginInvoke(new Action(ToggleEnabled));
        _tray.ThemeSelected += kind => _dispatcher.BeginInvoke(new Action(() => SetTheme(kind)));
        _tray.ExitRequested += () => _dispatcher.BeginInvoke(new Action(RequestExit));
        _tray.SetPaused(!_settings.Enabled);
        _tray.SetCurrentTheme(_settings.Theme);
        _tray.SetIcon(_settings.TrayIcon);

        _hotkeySource = CreateHotkeySource();
    }

    public void Start()
    {
        BuildWindow();
        ApplyPowerProfile();
        _watchTimer.Start();
        _trimTimer.Start();
        ScheduleWorkingSetTrim(TimeSpan.FromSeconds(10));
        _lastTick = Now;
    }

    private HotkeyWindow? CreateHotkeySource()
    {
        try
        {
            var source = new HotkeyWindow();
            source.HotkeyPressed += OnHotkeyPressed;
            NativeMethods.RegisterHotKey(
                source.Handle,
                1,
                NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT,
                NativeMethods.VK_S);

            // Ctrl+Alt+1..9、0 切换前 10 个主题
            int hotkeyCount = Math.Min(ThemeCatalog.Order.Length, 10);
            for (int i = 0; i < hotkeyCount; i++)
            {
                uint virtualKey = i < 9 ? (uint)(0x31 + i) : 0x30;
                NativeMethods.RegisterHotKey(
                    source.Handle,
                    2 + i,
                    NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT,
                    virtualKey);
            }

            return source;
        }
        catch
        {
            return null;
        }
    }

    private void OnHotkeyPressed(int id)
    {
        if (id == 1)
        {
            ToggleEnabled();
        }
        else if (id >= 2 && id < 2 + Math.Min(ThemeCatalog.Order.Length, 10))
        {
            SetTheme(ThemeCatalog.Order[id - 2]);
        }
    }

    private void BuildWindow()
    {
        CloseWindow();
        BuildMonitorEffects();
        _fallbackOverlay = false;
        _fallbackRetrySeconds = 0;

        if (_settings.Mode == DisplayMode.DesktopLayer && DesktopLayer.IsRaisedDesktop())
        {
            // Windows 11 24H2+ 新拓扑:用 DirectComposition 渲染到 Progman 的子窗口
            if (TryCreateCompositor())
            {
                UpdateVisibility();
                return;
            }

            _fallbackOverlay = true;
            try
            {
                _window = CreateOverlayWindow();
            }
            catch (Exception ex)
            {
                Log.Write(ex);
                _window = null;
            }

            _tray.ShowBalloon("桌面特效", "桌面层初始化失败,已临时切换到覆盖层。");
            UpdateVisibility();
            return;
        }

        try
        {
            if (_settings.Mode == DisplayMode.DesktopLayer)
            {
                var layer = new EffectWindow(desktopLayer: true);
                layer.Show();

                if (layer.LayerAttached)
                {
                    _window = layer;
                }
                else
                {
                    TryClose(layer);
                    _fallbackOverlay = true;
                    _window = CreateOverlayWindow();
                    _tray.ShowBalloon("桌面特效", "挂载桌面层失败,已临时切换到覆盖模式。");
                }
            }
            else
            {
                _window = CreateOverlayWindow();
            }
        }
        catch (Exception ex)
        {
            Log.Write(ex);
            _fallbackOverlay = true;
            try
            {
                _window = CreateOverlayWindow();
            }
            catch (Exception inner)
            {
                Log.Write(inner);
                _window = null;
            }
        }

        UpdateVisibility();
    }

    private bool TryCreateCompositor()
    {
        try
        {
            var renderer = new DesktopCompositionRenderer();
            if (renderer.Attached)
            {
                _compositor = renderer;
                return true;
            }

            renderer.Dispose();
        }
        catch (Exception ex)
        {
            Log.Write(ex);
        }

        return false;
    }

    private static EffectWindow CreateOverlayWindow()
    {
        var window = new EffectWindow(desktopLayer: false);
        window.Show();
        return window;
    }

    private void CloseWindow()
    {
        var compositor = _compositor;
        _compositor = null;
        if (compositor != null)
        {
            try
            {
                compositor.Dispose();
            }
            catch
            {
                // 忽略
            }
        }

        EffectWindow? window = _window;
        _window = null;
        if (window == null) return;
        TryClose(window);
    }

    private static void TryClose(Window window)
    {
        try
        {
            window.Close();
        }
        catch
        {
            // 挂到 WorkerW 的窗口在 Explorer 重启时可能已被销毁
        }
    }

    private void BuildMonitorEffects()
    {
        List<MonitorInfo> monitors = MonitorLayout.GetMonitors();
        _monitorSignature = MonitorLayout.Signature(monitors);

        _monitorEffects.Clear();

        foreach (MonitorInfo info in monitors)
        {
            MonitorConfig config = GetOrCreateMonitorConfig(info.DeviceName);
            var effect = new MonitorEffect
            {
                Info = info,
                Theme = config.Theme ?? _settings.Theme,
                Enabled = config.Enabled,
                Scale = info.Scale,
                WidthDip = info.Width / info.Scale,
                HeightDip = info.Height / info.Scale,
                DensityScale = config.DensityScale,
            };

            effect.Engine.SetSprites(_sprites.Sprites);
            effect.Engine.Reset(effect.Theme);
            effect.Engine.DensityOverride = ComputeDensity(effect);
            effect.Engine.DensityScale = _batterySaverActive ? 0.55 : 1.0;
            _monitorEffects.Add(effect);
        }
    }

    private MonitorConfig GetOrCreateMonitorConfig(string deviceName)
    {
        MonitorConfig? config = _settings.Monitors
            .FirstOrDefault(m => m.DeviceName == deviceName);

        if (config == null)
        {
            config = new MonitorConfig { DeviceName = deviceName };
            _settings.Monitors.Add(config);
        }

        return config;
    }

    private int ComputeDensity(MonitorEffect effect)
    {
        double value = _settings.Density * Math.Clamp(effect.DensityScale, 0.1, 3.0);
        return Math.Clamp((int)Math.Round(value), 0, 800);
    }

    private void UpdateMonitorEffects()
    {
        for (int i = 0; i < _monitorEffects.Count; i++)
        {
            MonitorEffect effect = _monitorEffects[i];
            MonitorConfig? config = _settings.Monitors
                .FirstOrDefault(m => m.DeviceName == effect.Info.DeviceName);

            if (config != null)
            {
                effect.Enabled = config.Enabled;
                effect.DensityScale = config.DensityScale;
            }

            ThemeKind theme = config?.Theme ?? _settings.Theme;
            if (effect.Theme != theme)
            {
                effect.Theme = theme;
                effect.Engine.Reset(theme);
            }

            effect.Engine.DensityOverride = ComputeDensity(effect);
            effect.Engine.DensityScale = _batterySaverActive ? 0.55 : 1.0;
        }
    }

    private void Tick()
    {
        if (_disposed) return;

        double now = Now;
        double dt = now - _lastTick;
        _lastTick = now;

        if (!_visible || dt <= 0) return;
        if (dt > 0.12) dt = 0.12;

        if (_compositor == null && _window == null) return;

        bool hasCursor = NativeMethods.GetCursorPos(out POINT point);
        int cursorX = point.X;
        int cursorY = point.Y;

        for (int i = 0; i < _monitorEffects.Count; i++)
        {
            MonitorEffect effect = _monitorEffects[i];
            if (!effect.Enabled) continue;

            bool inside = hasCursor &&
                          cursorX >= effect.Info.Left &&
                          cursorX < effect.Info.Left + effect.Info.Width &&
                          cursorY >= effect.Info.Top &&
                          cursorY < effect.Info.Top + effect.Info.Height;

            CursorInfo local = inside
                ? new CursorInfo(
                    true,
                    (cursorX - effect.Info.Left) / effect.Scale,
                    (cursorY - effect.Info.Top) / effect.Scale)
                : default;

            effect.Engine.Update(dt, _settings, effect.WidthDip, effect.HeightDip, local);
        }

        if (hasCursor)
        {
            PollClicks(cursorX, cursorY);
        }

        ApplyAudioPulse();

        List<EffectLayer> layers = BuildLayers();
        if (_compositor != null)
        {
            _compositor.Render(layers);
        }
        else if (_window != null)
        {
            _window.Canvas.RenderFrame(layers);
        }
    }

    private List<EffectLayer> BuildLayers()
    {
        var layers = new List<EffectLayer>(_monitorEffects.Count);
        if (_monitorEffects.Count == 0) return layers;

        IntPtr hwnd = _compositor?.Handle ?? _window?.Handle ?? IntPtr.Zero;
        int originX = 0;
        int originY = 0;
        if (hwnd != IntPtr.Zero && NativeMethods.GetWindowRect(hwnd, out RECT rect))
        {
            originX = rect.Left;
            originY = rect.Top;
        }

        for (int i = 0; i < _monitorEffects.Count; i++)
        {
            MonitorEffect effect = _monitorEffects[i];
            if (!effect.Enabled) continue;

            layers.Add(new EffectLayer(
                effect.Engine,
                _settings,
                effect.Info.Left - originX,
                effect.Info.Top - originY,
                effect.Scale));
        }

        return layers;
    }

    public void ShowSettings()
    {
        if (_disposed) return;

        if (_settingsWindow != null)
        {
            if (_settingsWindow.WindowState == WindowState.Minimized)
                _settingsWindow.WindowState = WindowState.Normal;
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(this);
        _settingsWindow.Closed += (_, _) =>
        {
            _settingsWindow = null;
            ApplyPowerProfile();
            ScheduleWorkingSetTrim(TimeSpan.FromSeconds(3));
        };
        _settingsWindow.Show();
        _settingsWindow.Activate();
        ApplyPowerProfile();
    }

    public void ApplySettings()
    {
        bool modeChanged = _settings.Mode != _appliedMode;
        bool enabledChanged = _settings.Enabled != _appliedEnabled;
        bool trailChanged = _settings.TrailEnabled != _appliedTrailEnabled;
        bool clickChanged = _settings.ClickEffects != _appliedClickEffects;
        bool customChanged = _settings.UseCustomParticles != _appliedCustomParticles;
        bool musicChanged = _settings.MusicReactive != _appliedMusicReactive;
        bool petChanged = _settings.PetEnabled != _appliedPetEnabled;

        _appliedMode = _settings.Mode;
        _appliedEnabled = _settings.Enabled;
        _appliedTrailEnabled = _settings.TrailEnabled;
        _appliedClickEffects = _settings.ClickEffects;
        _appliedCustomParticles = _settings.UseCustomParticles;
        _appliedMusicReactive = _settings.MusicReactive;
        _appliedPetEnabled = _settings.PetEnabled;

        if (customChanged)
        {
            ReloadSprites();
        }

        UpdateMonitorEffects();

        if (musicChanged)
        {
            if (_settings.MusicReactive) _audio.Start();
            else _audio.Stop();
        }

        UpdateScenarios();
        ApplyPowerProfile();

        if (modeChanged)
        {
            BuildWindow();
        }
        else if (enabledChanged || trailChanged || clickChanged || musicChanged || petChanged)
        {
            UpdateVisibility();
        }
        else
        {
            // 显示器配置/主题/密度变化后也要刷新可见性
            UpdateVisibility();
        }

        _tray.SetPaused(!_settings.Enabled);
        _tray.SetCurrentTheme(_settings.Theme);
        _tray.SetIcon(_settings.TrayIcon);

        // 当前生效的参数始终同步到当前主题,切换主题时再取回对应配置
        _settings.SaveThemeProfile(_settings.Theme);
        ScheduleSave();
    }

    /// <summary>切换主题,并保存/恢复该主题独立的粒子与轨迹参数。</summary>
    public void SwitchTheme(ThemeKind kind)
    {
        if (_settings.Theme == kind) return;

        _settings.SaveThemeProfile(_settings.Theme);
        _settings.Theme = kind;
        _settings.ApplyThemeProfile(kind);
        ApplySettings();
        _tray.SetCurrentTheme(kind);
    }

    private void ApplyPowerProfile()
    {
        double batteryDensity = _batterySaverActive ? 0.55 : 1.0;
        for (int i = 0; i < _monitorEffects.Count; i++)
        {
            _monitorEffects[i].Engine.DensityScale = batteryDensity;
        }

        UpdateDisplayRefreshRate();

        int fps = Math.Clamp(_settings.Fps, 15, 240);
        if (_displayRefreshRate > 0)
        {
            // 渲染超过屏幕刷新率只会白费 CPU/GPU,按实际刷新率封顶
            fps = Math.Min(fps, _displayRefreshRate);
        }

        if (_batterySaverActive)
        {
            fps = Math.Min(fps, 30);
        }
        else if (_settingsWindow != null)
        {
            // 设置面板打开时把渲染降到 60 帧,给 UI 线程留出交互余量
            fps = Math.Min(fps, 60);
        }

        StartFrameClock(fps);
        SetHighResolutionTimer(fps > 60);
    }

    /// <summary>
    /// 用多媒体定时器驱动渲染。DispatcherTimer 基于 WM_TIMER,
    /// 实际只有约 30-60Hz,无法稳定跑满 120/240 帧。
    /// </summary>
    private void StartFrameClock(int fps)
    {
        int periodMs = Math.Max(1, (int)Math.Floor(1000.0 / fps));
        if (periodMs == _framePeriodMs) return;

        StopFrameClock();
        _framePeriodMs = periodMs;
        _frameTimerCallback = OnFrameTimer;
        _frameTimerId = NativeMethods.timeSetEvent(
            (uint)periodMs, 1, _frameTimerCallback, IntPtr.Zero, NativeMethods.TIME_PERIODIC);

        if (_frameTimerId == 0)
        {
            // 极端情况下的回退:旧的可变间隔定时器
            _frameTimer.Interval = TimeSpan.FromMilliseconds(1000.0 / fps);
            _frameTimer.Start();
        }
    }

    private void StopFrameClock()
    {
        _framePeriodMs = 0;

        if (_frameTimerId != 0)
        {
            try { NativeMethods.timeKillEvent(_frameTimerId); } catch { }
            _frameTimerId = 0;
        }

        _frameTimer.Stop();
    }

    private void OnFrameTimer(uint id, uint msg, IntPtr user, IntPtr param1, IntPtr param2)
    {
        if (_disposed || !_visible || Interlocked.Exchange(ref _tickQueued, 1) != 0) return;

        try
        {
            // 用 Background 优先级:渲染不能压过鼠标/键盘输入,
            // 否则设置界面拖动、点选时会有明显延迟。
            _dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                Interlocked.Exchange(ref _tickQueued, 0);
                Tick();
            }));
        }
        catch
        {
            Interlocked.Exchange(ref _tickQueued, 0);
        }
    }

    private void UpdateDisplayRefreshRate()
    {
        try
        {
            IntPtr dc = NativeMethods.GetDC(IntPtr.Zero);
            if (dc == IntPtr.Zero) return;

            int refresh = NativeMethods.GetDeviceCaps(dc, NativeMethods.VREFRESH);
            NativeMethods.ReleaseDC(IntPtr.Zero, dc);
            if (refresh is >= 24 and <= 500) _displayRefreshRate = refresh;
        }
        catch
        {
            // 忽略
        }
    }

    /// <summary>
    /// 高帧率(120/240)下把系统定时器精度提到 1ms,
    /// 否则 DispatcherTimer 实际只能跑到约 64Hz。
    /// </summary>
    private void SetHighResolutionTimer(bool enabled)
    {
        if (_highResolutionTimer == enabled) return;
        _highResolutionTimer = enabled;

        try
        {
            if (enabled) NativeMethods.timeBeginPeriod(1);
            else NativeMethods.timeEndPeriod(1);
        }
        catch
        {
            // 忽略
        }
    }

    private void UpdateScenarios()
    {
        bool night = false;
        if (_settings.NightPauseEnabled &&
            TryParseMinutes(_settings.NightStart, out int start) &&
            TryParseMinutes(_settings.NightEnd, out int end) &&
            start != end)
        {
            int nowMinutes = DateTime.Now.Hour * 60 + DateTime.Now.Minute;
            night = start < end
                ? nowMinutes >= start && nowMinutes < end
                : nowMinutes >= start || nowMinutes < end;
        }

        bool battery = false;
        if (_settings.BatterySaver &&
            NativeMethods.GetSystemPowerStatus(out NativeMethods.SYSTEM_POWER_STATUS power) &&
            power.ACLineStatus == 0)
        {
            battery = true;
        }

        if (night != _nightPaused || battery != _batterySaverActive)
        {
            _nightPaused = night;
            _batterySaverActive = battery;
            ApplyPowerProfile();
            UpdateVisibility();
        }
    }

    private void CheckThemeRotation()
    {
        if (!_settings.ThemeRotationEnabled) return;

        List<ThemeKind> themes = _settings.RotationThemes;
        if (themes.Count == 0) return;

        DateTime now = DateTime.UtcNow;
        bool due;
        switch (_settings.RotationInterval)
        {
            case RotationInterval.Launch:
                due = !_rotationInitialized;
                break;
            case RotationInterval.Hourly:
                due = _settings.RotationLastUtc == default ||
                      now - _settings.RotationLastUtc >= TimeSpan.FromHours(1);
                break;
            case RotationInterval.Daily:
                due = _settings.RotationLastUtc == default ||
                      now.ToLocalTime().Date > _settings.RotationLastUtc.ToLocalTime().Date;
                break;
            default:
                due = false;
                break;
        }

        if (!due) return;

        int current = themes.IndexOf(_settings.Theme);
        int next = current >= 0 ? (current + 1) % themes.Count : 0;

        _rotationInitialized = true;
        _settings.RotationIndex = next;
        _settings.RotationLastUtc = now;

        SwitchTheme(themes[next]);
        _settingsWindow?.RefreshFromSettings();
    }

    private static bool TryParseMinutes(string? text, out int minutes)
    {
        minutes = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;

        string[] parts = text.Trim().Split(':');
        if (parts.Length != 2) return false;
        if (!int.TryParse(parts[0], out int hour) || hour is < 0 or > 23) return false;
        if (!int.TryParse(parts[1], out int minute) || minute is < 0 or > 59) return false;

        minutes = hour * 60 + minute;
        return true;
    }

    private void ToggleEnabled()
    {
        _settings.Enabled = !_settings.Enabled;
        _appliedEnabled = _settings.Enabled;
        UpdateVisibility();
        _tray.SetPaused(!_settings.Enabled);
        _settingsWindow?.RefreshFromSettings();
        ScheduleSave();
    }

    private void UpdateVisibility()
    {
        // 至少有一块显示器启用,且任意一种特效开着,窗口才需要可见
        bool anyMonitor = _monitorEffects.Any(effect => effect.Enabled);
        bool musicVisible = _settings.MusicReactive && _audio.IsAvailable;
        _visible = anyMonitor &&
                   (_settings.Enabled || _settings.TrailEnabled || _settings.ClickEffects ||
                    _settings.PetEnabled || musicVisible)
                   && !_fullscreenPaused && !_nightPaused;
        _compositor?.SetVisible(_visible);
        _window?.SetVisible(_visible);
        _tray.SetPaused(!_settings.Enabled);
        _lastTick = Now;
    }

    private void PollClicks(int cursorX, int cursorY)
    {
        if (!_settings.ClickEffects)
        {
            _leftDown = false;
            _rightDown = false;
            return;
        }

        bool left = (NativeMethods.GetAsyncKeyState(NativeMethods.VK_LBUTTON) & 0x8000) != 0;
        bool right = (NativeMethods.GetAsyncKeyState(NativeMethods.VK_RBUTTON) & 0x8000) != 0;

        if (left && !_leftDown)
        {
            SpawnClickAtCursor(cursorX, cursorY, 1.0);
        }

        if (right && !_rightDown)
        {
            SpawnClickAtCursor(cursorX, cursorY, 1.4);
        }

        _leftDown = left;
        _rightDown = right;
    }

    private void SpawnClickAtCursor(int x, int y, double strength)
    {
        for (int i = 0; i < _monitorEffects.Count; i++)
        {
            MonitorEffect effect = _monitorEffects[i];
            if (!effect.Enabled) continue;
            if (x < effect.Info.Left || x >= effect.Info.Left + effect.Info.Width ||
                y < effect.Info.Top || y >= effect.Info.Top + effect.Info.Height)
            {
                continue;
            }

            var local = new CursorInfo(
                true,
                (x - effect.Info.Left) / effect.Scale,
                (y - effect.Info.Top) / effect.Scale);
            effect.Engine.SpawnClickBurst(local, strength, _settings);
            return;
        }
    }

    private void ApplyAudioPulse()
    {
        if (!_settings.MusicReactive || !_audio.IsAvailable) return;

        double beat = _audio.ConsumeBeat();
        if (beat <= 0.01) return;

        double strength = beat * Math.Clamp(_settings.MusicSensitivity, 0.3, 3.0);
        for (int i = 0; i < _monitorEffects.Count; i++)
        {
            if (_monitorEffects[i].Enabled)
            {
                _monitorEffects[i].Engine.Pulse(strength, _settings);
            }
        }
    }

    private void SetTheme(ThemeKind kind)
    {
        SwitchTheme(kind);
        _settingsWindow?.RefreshFromSettings();
    }

    private void Watch()
    {
        if (_disposed) return;

        UpdateScenarios();
        CheckThemeRotation();

        if (MonitorLayout.Signature(MonitorLayout.GetMonitors()) != _monitorSignature)
        {
            BuildWindow();
            return;
        }

        if (_settings.PauseOnFullscreen)
        {
            // 连续两次(约 4 秒)确认后才切换,避免状态抖动导致闪烁
            bool fullscreen = FullscreenDetector.IsFullscreenActive();
            if (fullscreen)
            {
                _fullscreenTrueHits++;
                _fullscreenFalseHits = 0;
            }
            else
            {
                _fullscreenFalseHits++;
                _fullscreenTrueHits = 0;
            }

            if (!_fullscreenPaused && _fullscreenTrueHits >= 2)
            {
                _fullscreenPaused = true;
                _fullscreenTrueHits = 0;
                UpdateVisibility();
            }
            else if (_fullscreenPaused && _fullscreenFalseHits >= 2)
            {
                _fullscreenPaused = false;
                _fullscreenFalseHits = 0;
                UpdateVisibility();
            }
        }
        else
        {
            _fullscreenTrueHits = 0;
            _fullscreenFalseHits = 0;
            if (_fullscreenPaused)
            {
                _fullscreenPaused = false;
                UpdateVisibility();
            }
        }

        if (_settings.Mode != DisplayMode.DesktopLayer) return;

        if (DesktopLayer.IsRaisedDesktop())
        {
            if (_compositor != null)
            {
                if (!_compositor.Attached)
                {
                    BuildWindow();
                }

                return;
            }

            // 桌面层初始化失败,当前是覆盖层兜底,定期重试
            _fallbackRetrySeconds += 2;
            if (_fallbackRetrySeconds >= 30)
            {
                _fallbackRetrySeconds = 0;
                BuildWindow();
            }

            return;
        }

        if (_window == null)
        {
            BuildWindow();
            return;
        }

        if (!_fallbackOverlay)
        {
            if (!_window.LayerAttached || !NativeMethods.IsWindow(_window.Handle))
            {
                BuildWindow();
            }
        }
        else
        {
            // Explorer 启动得比程序晚等情况下,定期重试挂载桌面层
            _fallbackRetrySeconds += 2;
            if (_fallbackRetrySeconds >= 30)
            {
                _fallbackRetrySeconds = 0;
                BuildWindow();
            }
        }
    }

    private void ScheduleSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public void SaveNow()
    {
        _saveTimer.Stop();
        SettingsStore.Save(_settings);
    }

    private void ScheduleWorkingSetTrim(TimeSpan delay)
    {
        var timer = new DispatcherTimer { Interval = delay };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (_settingsWindow == null) TrimWorkingSet();
        };
        timer.Start();
    }

    private static void TrimWorkingSet()
    {
        try
        {
            using Process process = Process.GetCurrentProcess();
            NativeMethods.EmptyWorkingSet(process.Handle);
        }
        catch
        {
            // 忽略
        }
    }

    public void RequestExit()
    {
        SaveNow();
        Dispose();
        Application.Current.Shutdown();
    }

    private static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        StopFrameClock();
        _watchTimer.Stop();
        _saveTimer.Stop();
        _trimTimer.Stop();
        SetHighResolutionTimer(false);

        if (_hotkeySource != null)
        {
            try
            {
                int hotkeyCount = Math.Min(ThemeCatalog.Order.Length, 10);
                for (int id = 1; id <= 1 + hotkeyCount; id++)
                {
                    NativeMethods.UnregisterHotKey(_hotkeySource.Handle, id);
                }
            }
            catch
            {
                // 忽略
            }

            try
            {
                _hotkeySource.Dispose();
            }
            catch
            {
                // 忽略
            }
        }

        CloseWindow();

        var settingsWindow = _settingsWindow;
        _settingsWindow = null;
        if (settingsWindow != null)
        {
            try
            {
                settingsWindow.Close();
            }
            catch
            {
                // 忽略
            }
        }

        _audio.Dispose();
        _tray.Dispose();
        SettingsStore.Save(_settings);
    }
}
