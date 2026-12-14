using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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
    private readonly AmbientSoundService _ambientSound = new();
    private WallpaperInfo _wallpaperInfo;
    private readonly TrayService _tray;
    private readonly DispatcherTimer _saveTimer;
    private readonly DispatcherTimer _watchTimer;
    private readonly DispatcherTimer _frameTimer;
    private readonly DispatcherTimer _trimTimer;
    private readonly DispatcherTimer _weatherRefreshTimer;
    private readonly DispatcherTimer _systemMonitorTimer;
    private readonly HotkeyWindow? _hotkeySource;
    private WeatherWindow? _weatherWindow;
    private WeatherReport? _weatherReport;
    private readonly SystemMetrics _systemMetrics = new();
    private SystemMonitorWindow? _systemMonitorWindow;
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
    private double _lastLeftClickTime;
    private int _lastClickX;
    private int _lastClickY;

    private static readonly Dictionary<string, (string Name, ThemeKind Theme)> Festivals = new()
    {
        ["2024-02-10"] = ("春节", ThemeKind.Fireworks),
        ["2025-01-29"] = ("春节", ThemeKind.Fireworks),
        ["2026-02-17"] = ("春节", ThemeKind.Fireworks),
        ["2027-02-06"] = ("春节", ThemeKind.Fireworks),
        ["2028-01-26"] = ("春节", ThemeKind.Fireworks),
        ["2029-02-13"] = ("春节", ThemeKind.Fireworks),
        ["2030-02-03"] = ("春节", ThemeKind.Fireworks),
        ["2024-09-17"] = ("中秋节", ThemeKind.Firefly),
        ["2025-10-06"] = ("中秋节", ThemeKind.Firefly),
        ["2026-09-25"] = ("中秋节", ThemeKind.Firefly),
        ["2027-09-15"] = ("中秋节", ThemeKind.Firefly),
        ["2028-10-03"] = ("中秋节", ThemeKind.Firefly),
        ["2029-09-22"] = ("中秋节", ThemeKind.Firefly),
        ["2030-09-12"] = ("中秋节", ThemeKind.Firefly),
    };
    private bool _visible = true;
    private bool _fallbackOverlay;
    private int _fallbackRetrySeconds;
    private bool _rotationInitialized;
    private string _weatherSceneKey = string.Empty;
    private bool _applyingScene;
    private DateTime _temporaryPauseUntil = DateTime.MinValue;
    private bool _temporaryPaused;
    private bool _highResolutionTimer;
    private int _displayRefreshRate;
    private bool _disposed;

    private double _lastTick;
    private int _frameCounter;
    private double _fpsWindowStart;
    private double _lastRenderedAt;
    private int _effectiveFps = 60;

    public AppSettings Settings => _settings;

    /// <summary>最近一秒实际渲染帧率。</summary>
    public double ActualFps { get; private set; }

    /// <summary>经过刷新率/省电/设置面板限制后的目标帧率。</summary>
    public int EffectiveFps => _effectiveFps;

    public int DisplayRefreshRate => _displayRefreshRate;

    public bool BatterySaverActive => _batterySaverActive;

    public SpriteStore Sprites => _sprites;

    public string AudioStatus => _settings.MusicReactive
        ? (_audio.IsAvailable ? "已就绪,正在监听系统声音" : _audio.Status)
        : "未启用";

    /// <summary>当前壁纸检测结果,用于设置页提示。</summary>
    public string WallpaperStatus
    {
        get
        {
            if (!_wallpaperInfo.Valid) return string.Empty;
            string tone = _wallpaperInfo.Luminance < 0.40 ? "深色"
                : _wallpaperInfo.Luminance > 0.55 ? "浅色" : "中性";
            return $"当前壁纸:{tone}(亮度 {_wallpaperInfo.Luminance * 100:0}%)";
        }
    }

    public string AmbientSoundStatus => _settings.AmbientSoundEnabled ? _ambientSound.Status : "未启用";

    public void RefreshWallpaperAdaptation() => UpdateWallpaperAnalysis(force: true);

    public void RefreshAmbientSound() => UpdateAmbientSound();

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

        _weatherRefreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(30) };
        _weatherRefreshTimer.Tick += (_, _) => _ = RefreshWeatherSilentlyAsync();

        _systemMonitorTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _systemMonitorTimer.Tick += (_, _) => UpdateSystemMonitor();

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
        UpdateWallpaperAnalysis(force: true);
        BuildWindow();
        ApplyPowerProfile();
        CheckFestival();
        _fpsWindowStart = Now;
        _lastRenderedAt = Now;
        _weatherRefreshTimer.Start();
        if (_settings.WeatherEnabled) _ = RefreshWeatherSilentlyAsync();
        UpdateWeatherWindow();
        _systemMonitorTimer.Start();
        UpdateSystemMonitor();
        _watchTimer.Start();
        _trimTimer.Start();
        ScheduleWorkingSetTrim(TimeSpan.FromSeconds(10));
        UpdateAmbientSound();
        _lastTick = Now;
    }

    private void UpdateWallpaperAnalysis(bool force = false)
    {
        _wallpaperInfo = WallpaperAnalyzer.Get(force);
    }

    private double ComputeWallpaperOpacity(ThemeDefinition theme, WallpaperInfo info)
    {
        if (!_settings.WallpaperAdaptive || !info.Valid) return 1.0;
        double lum = info.Luminance;

        if (theme.BuiltInSprites == BuiltInSpriteSet.Ink)
        {
            // 深色壁纸:浅墨 + 稍微加浓;浅色壁纸:维持墨色浓度
            if (lum < 0.40) return 1.0 + Math.Min(0.25, (0.40 - lum) * 0.8);
            return lum > 0.78 ? 0.94 : 1.0;
        }

        // 浅色壁纸:提高不透明度,让星云/极光/光束等更明显
        if (lum > 0.45) return 1.0 + Math.Min(0.35, (lum - 0.45) * 0.65);
        // 极深色壁纸:略提一点亮度
        if (lum < 0.20) return 1.0 + Math.Min(0.10, (0.20 - lum) * 0.5);
        return 1.0;
    }

    private void UpdateAmbientSound()
    {
        bool enabled = _settings.Enabled && _settings.AmbientSoundEnabled &&
                       _visible && !_fullscreenPaused && !_nightPaused && !_temporaryPaused;
        AmbientScene scene = AmbientSoundService.ForTheme(_settings.Theme);
        _ambientSound.Update(scene, enabled,
            (float)Math.Clamp(_settings.AmbientVolume / 100.0, 0.0, 1.0));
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

            _tray.ShowBalloon("拾光桌", "桌面层初始化失败,已临时切换到覆盖层。");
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
                    _tray.ShowBalloon("拾光桌", "挂载桌面层失败,已临时切换到覆盖模式。");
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

        bool wallpaperAdaptive = _settings.WallpaperAdaptive && _wallpaperInfo.Valid;
        bool darkBackdrop = wallpaperAdaptive && _wallpaperInfo.Luminance < 0.40;
        bool brightBackdrop = wallpaperAdaptive && _wallpaperInfo.Luminance > 0.50;

        for (int i = 0; i < _monitorEffects.Count; i++)
        {
            MonitorEffect effect = _monitorEffects[i];
            if (!effect.Enabled) continue;

            BuiltInSpriteSet spriteSet = effect.Engine.Theme.BuiltInSprites;
            effect.Engine.LightBackdrop = darkBackdrop && spriteSet == BuiltInSpriteSet.Ink;
            effect.Engine.BrightBackdrop = brightBackdrop &&
                                           spriteSet != BuiltInSpriteSet.None &&
                                           spriteSet != BuiltInSpriteSet.Ink;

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

        _frameCounter++;
        _lastRenderedAt = Now;
        double fpsElapsed = _lastRenderedAt - _fpsWindowStart;
        if (fpsElapsed >= 1.0)
        {
            ActualFps = _frameCounter / fpsElapsed;
            _frameCounter = 0;
            _fpsWindowStart = _lastRenderedAt;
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

        GetTimeMood(out double tintR, out double tintG, out double tintB, out double opacityMultiplier);

        for (int i = 0; i < _monitorEffects.Count; i++)
        {
            MonitorEffect effect = _monitorEffects[i];
            if (!effect.Enabled) continue;

            double wallpaperOpacity = ComputeWallpaperOpacity(effect.Engine.Theme, _wallpaperInfo);
            layers.Add(new EffectLayer(
                effect.Engine,
                _settings,
                effect.Info.Left - originX,
                effect.Info.Top - originY,
                effect.Scale,
                tintR,
                tintG,
                tintB,
                opacityMultiplier * wallpaperOpacity));
        }

        return layers;
    }

    private void GetTimeMood(out double r, out double g, out double b, out double opacity)
    {
        r = g = b = opacity = 1.0;
        if (!_settings.TimeMood) return;

        int hour = DateTime.Now.Hour;
        if (hour >= 5 && hour < 8)
        {
            r = 1.0; g = 0.98; b = 0.93;
        }
        else if (hour >= 8 && hour < 17)
        {
            // 白天保持原色
        }
        else if (hour >= 17 && hour < 20)
        {
            r = 1.0; g = 0.92; b = 0.78;
        }
        else if (hour >= 20)
        {
            r = 0.82; g = 0.88; b = 1.0; opacity = 0.88;
        }
        else
        {
            r = 0.72; g = 0.80; b = 1.0; opacity = 0.78;
        }
    }

    /// <summary>更新天气数据并刷新桌面天气浮窗。</summary>
    public void UpdateWeatherReport(WeatherReport? report)
    {
        _weatherReport = report;
        UpdateWeatherWindow();
        ApplyWeatherThemeIfNeeded(force: false);
    }

    /// <summary>重新应用天气联动主题(设置开关变化时调用)。</summary>
    public void RefreshWeatherTheme()
    {
        _weatherSceneKey = string.Empty;
        ApplyWeatherThemeIfNeeded(force: true);
    }

    /// <summary>根据实时天气与昼夜自动切换主题。</summary>
    private void ApplyWeatherThemeIfNeeded(bool force)
    {
        if (!_settings.WeatherThemeEnabled) return;
        if (_settings.ThemeRotationEnabled) return;
        if (_settings.ScenePreset != ScenePreset.None) return;
        if (_weatherReport == null) return;
        if (IsFestivalThemeActiveToday()) return;

        DateTime now = DateTime.Now;
        string text = _weatherReport.Now.Text;
        string key = WeatherThemeScene.GetSceneKey(text, now);
        if (string.IsNullOrEmpty(key)) return;
        if (!force && key == _weatherSceneKey) return;

        _weatherSceneKey = key;
        ThemeKind? target = WeatherThemeScene.Resolve(text, now);
        if (!target.HasValue || _settings.Theme == target.Value) return;

        SwitchTheme(target.Value);
        _settingsWindow?.RefreshFromSettings();
    }

    private bool IsFestivalThemeActiveToday()
    {
        if (!_settings.FestivalMode) return false;
        DateTime today = DateTime.Today;
        if (_settings.FestivalLastDate != today.ToString("yyyy-MM-dd")) return false;
        return TryGetFestival(today, out _, out _);
    }

    /// <summary>重新应用桌面天气浮窗的开关与位置。</summary>
    public void RefreshWeatherWindow() => UpdateWeatherWindow();

    /// <summary>立即刷新任务栏系统监控的显示与位置。</summary>
    public void RefreshSystemMonitor() => UpdateSystemMonitor();

    /// <summary>重新检测刷新率并应用帧率上限。</summary>
    public void RefreshFrameRate() => ApplyPowerProfile();

    private bool _cleanupRunning;

    /// <summary>
    /// 点击任务栏监控小条时执行内存清理。
    /// 先做一次无需管理员权限的工作集回收,再启动管理员助手做系统级深度清理;
    /// 清理完成后在任务栏小条内显示前后对比,不再弹托盘通知。
    /// </summary>
    private async void RequestMemoryCleanup()
    {
        if (_cleanupRunning) return;
        _cleanupRunning = true;

        try
        {
            var before = new SystemMetrics();
            before.Refresh();
            double beforePercent = before.MemoryPercent;
            double beforeUsed = before.UsedGb;
            double totalGb = before.TotalGb;

            _systemMonitorWindow?.ShowCleaning();

            bool helperStarted = false;
            try
            {
                string exe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Glimmer.exe");
                var startInfo = new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = "--memclean-helper",
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden,
                };

                // ShellExecute/runas 放到后台线程,避免阻塞 UI 线程造成特效掉帧。
                Process? process = await Task.Run(() => Process.Start(startInfo));
                if (process != null)
                {
                    helperStarted = true;
                    await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
                }
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // UAC 被取消:回退到基础清理。
            }
            catch (TimeoutException)
            {
                // 助手超时不阻塞结果展示。
            }
            catch (Exception ex)
            {
                Log.Write(ex);
            }

            if (!helperStarted)
            {
                try { await Task.Run(() => MemoryCleanup.TrimWorkingSets()); }
                catch { }
            }

            // 清理效果会持续几秒,采样一段时间取最低值作为"清理后"。
            var sampler = new SystemMetrics();
            double bestUsed = double.MaxValue;
            for (int i = 0; i < 20; i++)
            {
                await Task.Delay(350);
                sampler.Refresh();
                if (sampler.TotalGb > 0 && sampler.UsedGb < bestUsed)
                {
                    bestUsed = sampler.UsedGb;
                    totalGb = sampler.TotalGb;
                }
            }

            if (bestUsed == double.MaxValue) bestUsed = beforeUsed;
            double afterPercent = totalGb > 0 ? bestUsed / totalGb * 100.0 : beforePercent;
            double freed = Math.Max(0, beforeUsed - bestUsed);
            double improve = beforeUsed > 0.01 ? freed / beforeUsed * 100.0 : 0;

            _systemMonitorWindow?.ShowCleanupResult(beforePercent, afterPercent, improve, freed);
        }
        catch (Exception ex)
        {
            Log.Write(ex);
            _systemMonitorWindow?.CancelCleanup();
        }
        finally
        {
            _cleanupRunning = false;
        }
    }

    private void UpdateSystemMonitor()
    {
        _tray.SetFps(ActualFps);

        // 全屏应用(游戏/视频)前台时隐藏任务栏小条,避免置顶挡住全屏内容。
        if (!_settings.SystemMonitorEnabled || FullscreenDetector.IsFullscreenActive())
        {
            _systemMonitorWindow?.Hide();
            return;
        }

        _systemMetrics.Refresh();

        if (_systemMonitorWindow == null)
        {
            _systemMonitorWindow = new SystemMonitorWindow();
            _systemMonitorWindow.CleanupRequested += () =>
                _dispatcher.BeginInvoke(new Action(RequestMemoryCleanup));
            _systemMonitorWindow.OpenSettingsRequested += () =>
                _dispatcher.BeginInvoke(new Action(ShowSettings));
            _systemMonitorWindow.PauseRequested += () =>
                _dispatcher.BeginInvoke(new Action(ToggleTemporaryPause));
            _systemMonitorWindow.ThemeSelected += kind =>
                _dispatcher.BeginInvoke(new Action(() => SetTheme(kind)));
            _systemMonitorWindow.OffsetChanged += offset =>
                _dispatcher.BeginInvoke(new Action(() => OnMonitorOffsetChanged(offset)));
            _systemMonitorWindow.SetCurrentTheme(_settings.Theme);
            _systemMonitorWindow.SetTemporaryPause(_temporaryPaused);
        }

        _systemMonitorWindow.ApplySkin(_settings.SystemMonitorSkin);
        _systemMonitorWindow.ApplyScale(_settings.SystemMonitorScale);
        _systemMonitorWindow.SetValues(
            _systemMetrics.CpuPercent,
            _systemMetrics.MemoryPercent,
            _systemMetrics.UsedGb,
            _systemMetrics.TotalGb);

        _systemMonitorWindow.ApplyPosition(_settings.SystemMonitorOffsetX);

        if (!_systemMonitorWindow.IsVisible)
        {
            _systemMonitorWindow.Show();
        }

        _systemMonitorWindow.EnsureTopmost();
    }

    private void UpdateWeatherWindow()
    {
        bool show = _settings.WeatherEnabled && _settings.WeatherOnDesktop && _weatherReport != null;

        if (!show)
        {
            _weatherWindow?.Hide();
            return;
        }

        if (_weatherWindow == null)
        {
            _weatherWindow = new WeatherWindow();
        }

        _weatherWindow.SetReport(_weatherReport!);
        _weatherWindow.ApplyAppearance(_settings.WeatherDesktopSkin, _settings.WeatherDesktopOpacity);
        _weatherWindow.ApplyScale(_settings.WeatherDesktopScale);
        _weatherWindow.ApplyPosition(_settings.WeatherDesktopX, _settings.WeatherDesktopY);

        if (!_weatherWindow.IsVisible)
        {
            _weatherWindow.Show();
            _weatherWindow.SendToBottom();
        }
    }

    private async Task RefreshWeatherSilentlyAsync()
    {
        if (!_settings.WeatherEnabled) return;
        if (string.IsNullOrWhiteSpace(_settings.WeatherApiKey) ||
            string.IsNullOrWhiteSpace(_settings.WeatherProvince) ||
            string.IsNullOrWhiteSpace(_settings.WeatherCity) ||
            string.IsNullOrWhiteSpace(_settings.WeatherDistrict))
        {
            return;
        }

        try
        {
            WeatherReport report = await WeatherService.FetchAsync(
                _settings.WeatherApiKey,
                _settings.WeatherProvince,
                _settings.WeatherCity,
                _settings.WeatherDistrict,
                CancellationToken.None);

            UpdateWeatherReport(report);
        }
        catch
        {
            // 后台刷新失败时保留上一次的天气
        }
    }

    /// <summary>在每块显示器中央用粒子拼出文字。</summary>
    public void ShowParticleText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;

        for (int i = 0; i < _monitorEffects.Count; i++)
        {
            MonitorEffect effect = _monitorEffects[i];
            if (!effect.Enabled) continue;

            effect.Engine.SpawnText(text, _settings, effect.WidthDip, effect.HeightDip);
        }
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
        // 手动修改任何参数/主题后,场景预设回到"自定义"。
        if (!_applyingScene && _settings.ScenePreset != ScenePreset.None)
        {
            _settings.ScenePreset = ScenePreset.None;
            _settingsWindow?.RefreshScenePresetUi();
        }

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

        _tray.SetPaused(!_settings.Enabled || _temporaryPaused);
        _tray.SetCurrentTheme(_settings.Theme);
        _tray.SetIcon(_settings.TrayIcon);
        _systemMonitorWindow?.SetCurrentTheme(_settings.Theme);
        _systemMonitorWindow?.SetTemporaryPause(_temporaryPaused);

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

    private sealed record ScenePresetDefinition(
        ThemeKind Theme,
        double SizeScale,
        int Density,
        double Speed,
        double Opacity,
        int Fps,
        bool TrailEnabled,
        double TrailSize,
        double TrailDensity,
        double TrailLife,
        double TrailOpacity,
        bool ClickEffects,
        double ClickBurstSize,
        double ClickBurstCount,
        double ClickBurstSpeed,
        double ClickBurstLife,
        bool MusicReactive,
        bool PetEnabled);

    private static ScenePresetDefinition GetScenePreset(ScenePreset preset) => preset switch
    {
        ScenePreset.Focus => new ScenePresetDefinition(
            ThemeKind.Ink, 0.9, 80, 0.8, 0.55, 60,
            true, 0.8, 0.5, 1.0, 0.6,
            false, 1, 1, 1, 1,
            false, false),

        ScenePreset.Night => new ScenePresetDefinition(
            ThemeKind.StarTrails, 1.0, 110, 0.8, 0.75, 60,
            true, 0.9, 0.9, 1.2, 0.8,
            true, 1, 1, 1, 1,
            false, false),

        ScenePreset.Party => new ScenePresetDefinition(
            ThemeKind.Fireworks, 1.2, 230, 1.3, 0.95, 120,
            true, 1.2, 1.2, 1.0, 1.0,
            true, 1.5, 1.6, 1.3, 1.2,
            true, false),

        ScenePreset.Rainy => new ScenePresetDefinition(
            ThemeKind.Rain, 1.0, 180, 1.1, 0.85, 60,
            true, 1.0, 1.0, 1.0, 0.9,
            true, 1, 1, 1, 1,
            false, false),

        ScenePreset.Minimal => new ScenePresetDefinition(
            ThemeKind.Starlight, 0.8, 45, 0.7, 0.5, 60,
            false, 0.8, 0.5, 1.0, 0.5,
            false, 1, 1, 1, 1,
            false, false),

        _ => new ScenePresetDefinition(
            ThemeKind.Snow, 1.0, 140, 1.0, 0.9, 60,
            true, 1.0, 1.0, 1.0, 1.0,
            true, 1, 1, 1, 1,
            false, false),
    };

    /// <summary>套用一键场景预设(主题 + 粒子 + 轨迹 + 点击 + 帧率)。</summary>
    public void ApplyScenePreset(ScenePreset preset)
    {
        if (preset == ScenePreset.None)
        {
            _settings.ScenePreset = ScenePreset.None;
            SaveNow();
            _settingsWindow?.RefreshScenePresetUi();
            return;
        }

        _applyingScene = true;
        try
        {
            _settings.SaveThemeProfile(_settings.Theme);
            ScenePresetDefinition p = GetScenePreset(preset);

            _settings.Theme = p.Theme;
            _settings.SizeScale = p.SizeScale;
            _settings.Density = p.Density;
            _settings.Speed = p.Speed;
            _settings.Opacity = p.Opacity;
            _settings.Fps = p.Fps;
            _settings.TrailEnabled = p.TrailEnabled;
            _settings.TrailSize = p.TrailSize;
            _settings.TrailDensity = p.TrailDensity;
            _settings.TrailLife = p.TrailLife;
            _settings.TrailOpacity = p.TrailOpacity;
            _settings.ClickEffects = p.ClickEffects;
            _settings.ClickBurstSize = p.ClickBurstSize;
            _settings.ClickBurstCount = p.ClickBurstCount;
            _settings.ClickBurstSpeed = p.ClickBurstSpeed;
            _settings.ClickBurstLife = p.ClickBurstLife;
            _settings.MusicReactive = p.MusicReactive;
            _settings.PetEnabled = p.PetEnabled;
            _settings.ScenePreset = preset;

            ApplySettings();
            SaveNow();
        }
        finally
        {
            _applyingScene = false;
        }

        _settingsWindow?.RefreshFromSettings();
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
        if (_displayRefreshRate > 0 && _settings.CapToRefreshRate)
        {
            // 渲染超过屏幕刷新率只会白费 CPU/GPU,按实际刷新率封顶
            fps = Math.Min(fps, _displayRefreshRate);
        }

        if (_batterySaverActive)
        {
            fps = Math.Min(fps, 30);
        }
        else if (_settingsWindow != null && _settings.CapToRefreshRate)
        {
            // 默认在设置面板打开时把渲染降到 60 帧,给 UI 线程留出交互余量。
            // 用户主动关闭"按屏幕刷新率封顶"时不再限制,方便直接观察目标帧率。
            fps = Math.Min(fps, 60);
        }

        _effectiveFps = fps;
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
        int best = 0;

        try
        {
            IntPtr dc = NativeMethods.GetDC(IntPtr.Zero);
            if (dc != IntPtr.Zero)
            {
                int refresh = NativeMethods.GetDeviceCaps(dc, NativeMethods.VREFRESH);
                NativeMethods.ReleaseDC(IntPtr.Zero, dc);
                if (refresh is >= 24 and <= 500) best = refresh;
            }
        }
        catch
        {
            // 忽略
        }

        // 多显示器时只取主屏会漏掉高刷副屏,这里取所有活动显示器中的最高刷新率。
        try
        {
            foreach (System.Windows.Forms.Screen screen in System.Windows.Forms.Screen.AllScreens)
            {
                IntPtr dc = NativeMethods.CreateDC("DISPLAY", screen.DeviceName, null, IntPtr.Zero);
                if (dc == IntPtr.Zero) continue;

                int refresh = NativeMethods.GetDeviceCaps(dc, NativeMethods.VREFRESH);
                NativeMethods.DeleteDC(dc);
                if (refresh is >= 24 and <= 500 && refresh > best) best = refresh;
            }
        }
        catch
        {
            // 忽略
        }

        if (best > 0) _displayRefreshRate = best;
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

    /// <summary>暂停特效一段时间,到时自动恢复。</summary>
    public void PauseFor(TimeSpan duration)
    {
        _temporaryPauseUntil = DateTime.UtcNow + duration;
        UpdateTemporaryPauseState(force: true);
    }

    public void ResumeTemporaryPause()
    {
        _temporaryPauseUntil = DateTime.MinValue;
        UpdateTemporaryPauseState(force: true);
    }

    private void UpdateTemporaryPauseState(bool force = false)
    {
        bool paused = DateTime.UtcNow < _temporaryPauseUntil;
        if (!force && paused == _temporaryPaused) return;

        _temporaryPaused = paused;
        UpdateVisibility();
        _systemMonitorWindow?.SetTemporaryPause(paused);
    }

    private void ToggleEnabled()
    {
        if (_temporaryPaused)
        {
            ResumeTemporaryPause();
            return;
        }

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
                   && !_fullscreenPaused && !_nightPaused && !_temporaryPaused;
        _compositor?.SetVisible(_visible);
        _window?.SetVisible(_visible);
        _tray.SetPaused(!_settings.Enabled || _temporaryPaused);
        _lastTick = Now;
        UpdateAmbientSound();
    }

    private void PollClicks(int cursorX, int cursorY)
    {
        bool left = (NativeMethods.GetAsyncKeyState(NativeMethods.VK_LBUTTON) & 0x8000) != 0;
        bool right = (NativeMethods.GetAsyncKeyState(NativeMethods.VK_RBUTTON) & 0x8000) != 0;

        bool leftPressed = left && !_leftDown;
        bool rightPressed = right && !_rightDown;

        // 默认左键炸开、右键涟漪;开启"交换左右键特效"后对调。
        bool burstPressed = _settings.SwapClickEffects ? rightPressed : leftPressed;
        bool ripplePressed = _settings.SwapClickEffects ? leftPressed : rightPressed;

        // “点击特效”是总开关:关闭后炸开、双击烟花、右键涟漪都不应再触发。
        if (burstPressed && _settings.ClickEffects)
        {
            double now = Now;
            bool isDouble = now - _lastLeftClickTime <= 0.35 &&
                            Math.Abs(cursorX - _lastClickX) <= 6 &&
                            Math.Abs(cursorY - _lastClickY) <= 6;

            _lastClickX = cursorX;
            _lastClickY = cursorY;
            _lastLeftClickTime = isDouble ? 0 : now;

            if (isDouble && _settings.GestureDoubleClick)
            {
                SpawnGestureAtCursor(cursorX, cursorY, firework: true);
            }
            else
            {
                SpawnClickAtCursor(cursorX, cursorY, 1.0);
            }
        }

        if (ripplePressed && _settings.ClickEffects)
        {
            if (_settings.GestureRightRipple)
            {
                SpawnGestureAtCursor(cursorX, cursorY, firework: false);
            }
            else
            {
                SpawnClickAtCursor(cursorX, cursorY, 1.4);
            }
        }

        _leftDown = left;
        _rightDown = right;

        // 拖拽光带仍然跟随物理左键,不受交换开关影响。
        for (int i = 0; i < _monitorEffects.Count; i++)
        {
            MonitorEffect effect = _monitorEffects[i];
            effect.Engine.TrailBoost = _settings.GestureDragRibbon && left && effect.Enabled;
        }
    }

    private void SpawnGestureAtCursor(int x, int y, bool firework)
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

            if (firework)
            {
                effect.Engine.SpawnDoubleClickBurst(local, _settings);
            }
            else
            {
                effect.Engine.SpawnRightClickRipple(local, _settings);
            }

            return;
        }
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

    private void ToggleTemporaryPause()
    {
        if (_temporaryPaused) ResumeTemporaryPause();
        else PauseFor(TimeSpan.FromMinutes(30));
    }

    private void OnMonitorOffsetChanged(double offset)
    {
        _settings.SystemMonitorOffsetX = Math.Clamp(Math.Round(offset), 0, 1200);
        _systemMonitorWindow?.ApplyPosition(_settings.SystemMonitorOffsetX);
        _settingsWindow?.RefreshSystemMonitorPosition();
        SaveNow();
    }

    private void CheckFestival()
    {
        if (!_settings.FestivalMode) return;

        DateTime today = DateTime.Today;
        string key = today.ToString("yyyy-MM-dd");
        if (_settings.FestivalLastDate == key) return;
        if (!TryGetFestival(today, out string name, out ThemeKind theme)) return;

        _settings.FestivalLastDate = key;
        SwitchTheme(theme);
        _tray.ShowBalloon("节日彩蛋", $"今天是{name},已切换到「{ThemeCatalog.Get(theme).Name}」。");
        SaveNow();
    }

    private static bool TryGetFestival(DateTime date, out string name, out ThemeKind theme)
    {
        if (Festivals.TryGetValue(date.ToString("yyyy-MM-dd"), out var festival))
        {
            name = festival.Name;
            theme = festival.Theme;
            return true;
        }

        int month = date.Month;
        int day = date.Day;

        if (month == 1 && day == 1) { name = "元旦"; theme = ThemeKind.Fireworks; return true; }
        if (month == 2 && day == 14) { name = "情人节"; theme = ThemeKind.Sakura; return true; }
        if (month == 10 && day >= 1 && day <= 7) { name = "国庆节"; theme = ThemeKind.Fireworks; return true; }
        if (month == 10 && day == 31) { name = "万圣夜"; theme = ThemeKind.Ember; return true; }
        if (month == 12 && (day == 24 || day == 25)) { name = "圣诞节"; theme = ThemeKind.Snow; return true; }
        if (month == 12 && day == 31) { name = "跨年夜"; theme = ThemeKind.Fireworks; return true; }

        name = string.Empty;
        theme = default;
        return false;
    }

    private void Watch()
    {
        if (_disposed) return;

        // 超过 1.5 秒没有渲染(暂停/夜间/全屏)时把实际帧率归零
        if (Now - _lastRenderedAt > 1.5)
        {
            ActualFps = 0;
            _frameCounter = 0;
            _fpsWindowStart = Now;
        }

        CheckFestival();
        UpdateScenarios();
        CheckThemeRotation();
        ApplyWeatherThemeIfNeeded(force: false);
        UpdateTemporaryPauseState();
        UpdateWallpaperAnalysis();
        UpdateAmbientSound();

        // 用户可能在系统设置里把显示器切到 120/144Hz,这里定期重新检测,
        // 避免启动时读到 60Hz 后一直按 60 帧封顶。
        int previousRefresh = _displayRefreshRate;
        UpdateDisplayRefreshRate();
        if (_displayRefreshRate != previousRefresh && _settings.CapToRefreshRate)
        {
            ApplyPowerProfile();
        }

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
        _weatherRefreshTimer.Stop();
        _systemMonitorTimer.Stop();
        SetHighResolutionTimer(false);

        _weatherWindow?.Close();
        _weatherWindow = null;

        _systemMonitorWindow?.Close();
        _systemMonitorWindow = null;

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

        _ambientSound.Dispose();
        _audio.Dispose();
        _tray.Dispose();
        SettingsStore.Save(_settings);
    }
}
