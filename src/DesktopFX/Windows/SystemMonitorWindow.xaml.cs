using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using DesktopFX.Engine;
using DesktopFX.Interop;
using DesktopFX.Models;

namespace DesktopFX.Windows;

/// <summary>
/// 置顶的系统监控小条,覆盖在任务栏托盘左侧。
/// 支持点击清理内存、悬停查看曲线、右键菜单、拖动调整位置。
/// </summary>
public partial class SystemMonitorWindow : Window
{
    private const int HistoryCapacity = 60;

    private IntPtr _hwnd;
    private NativeMethods.WinEventProc? _foregroundHook;
    private IntPtr _foregroundHookHandle;
    private readonly DispatcherTimer _topmostTimer;
    private readonly DispatcherTimer _resultTimer;
    private SystemMonitorSkin _skin = (SystemMonitorSkin)(-1);
    private double _scale = 1.0;
    private double _lastOffset = 240;

    private readonly List<double> _cpuHistory = new();
    private readonly List<double> _memHistory = new();
    private double _lastCpu;
    private double _lastMem;
    private MonitorGraphWindow? _graphWindow;
    private bool _hovering;

    private ContextMenu? _menu;
    private ThemeKind _currentTheme = ThemeKind.Snow;
    private bool _tempPaused;

    private bool _dragging;
    private bool _dragMoved;
    private Point _dragStart;
    private double _dragStartLeft;

    /// <summary>点击监控小条时触发(用于执行内存清理)。</summary>
    public event Action? CleanupRequested;

    /// <summary>右键菜单"打开设置"。</summary>
    public event Action? OpenSettingsRequested;

    /// <summary>右键菜单"暂停 30 分钟 / 恢复特效"。</summary>
    public event Action? PauseRequested;

    /// <summary>右键菜单选择主题。</summary>
    public event Action<ThemeKind>? ThemeSelected;

    /// <summary>拖动小条后新的"距右侧"偏移。</summary>
    public event Action<double>? OffsetChanged;

    public SystemMonitorWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;

        Pill.MouseLeftButtonDown += OnPillMouseLeftButtonDown;
        Pill.MouseMove += OnPillMouseMove;
        Pill.MouseLeftButtonUp += OnPillMouseLeftButtonUp;
        Pill.LostMouseCapture += (_, _) =>
        {
            if (_dragging)
            {
                _dragging = false;
                _dragMoved = false;
            }
        };

        Pill.MouseEnter += (_, _) => ShowGraph();
        Pill.MouseLeave += (_, _) => HideGraph();
        Pill.ContextMenu = CreateContextMenu();

        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) HideGraph();
        };

        // 任务栏激活后会把自身提到置顶窗口的上方。定时轻量地重新置顶,
        // 保证小条在任务栏区域的任何点击后都能立刻回到最上层。
        _topmostTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _topmostTimer.Tick += (_, _) => EnsureTopmost();

        // 清理结果展示几秒后自动恢复 CPU/内存显示。
        _resultTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        _resultTimer.Tick += (_, _) => RestoreNormal();
    }

    private ContextMenu CreateContextMenu()
    {
        _menu = new ContextMenu
        {
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 12.5,
        };
        _menu.Opened += (_, _) => BuildMenuItems();
        BuildMenuItems();
        return _menu;
    }

    private void BuildMenuItems()
    {
        if (_menu == null) return;
        _menu.Items.Clear();

        var clean = new MenuItem { Header = "清理内存" };
        clean.Click += (_, _) => CleanupRequested?.Invoke();
        _menu.Items.Add(clean);

        var pause = new MenuItem { Header = _tempPaused ? "恢复特效" : "暂停 30 分钟" };
        pause.Click += (_, _) => PauseRequested?.Invoke();
        _menu.Items.Add(pause);

        var settings = new MenuItem { Header = "打开设置" };
        settings.Click += (_, _) => OpenSettingsRequested?.Invoke();
        _menu.Items.Add(settings);

        _menu.Items.Add(new Separator());

        var themeRoot = new MenuItem { Header = "切换主题" };
        foreach (ThemeKind kind in ThemeCatalog.Order)
        {
            var item = new MenuItem
            {
                Header = ThemeCatalog.Get(kind).Name,
                IsCheckable = true,
                IsChecked = kind == _currentTheme,
                Tag = kind,
            };
            item.Click += (sender, _) =>
            {
                if (sender is MenuItem mi && mi.Tag is ThemeKind k)
                {
                    ThemeSelected?.Invoke(k);
                }
            };
            themeRoot.Items.Add(item);
        }

        _menu.Items.Add(themeRoot);
    }

    public void SetCurrentTheme(ThemeKind kind) => _currentTheme = kind;

    public void SetTemporaryPause(bool paused) => _tempPaused = paused;

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        int exStyle = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
        // 需要接收点击来执行内存清理,因此不再设置 WS_EX_TRANSPARENT。
        exStyle |= NativeMethods.WS_EX_TOOLWINDOW
                   | NativeMethods.WS_EX_NOACTIVATE;
        NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, exStyle);

        // 任务栏本身也是 Topmost,点击任务栏会把它抬到我们上面。
        // 监听前台窗口变化,一旦有窗口(尤其是任务栏)被激活就把小条重新抬到最上层。
        _foregroundHook = OnForegroundChanged;
        _foregroundHookHandle = NativeMethods.SetWinEventHook(
            NativeMethods.EVENT_SYSTEM_FOREGROUND,
            NativeMethods.EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero,
            _foregroundHook,
            0,
            0,
            NativeMethods.WINEVENT_OUTOFCONTEXT | NativeMethods.WINEVENT_SKIPOWNPROCESS);

        _topmostTimer.Start();

        Closed += (_, _) =>
        {
            _topmostTimer.Stop();
            _resultTimer.Stop();

            _graphWindow?.Close();
            _graphWindow = null;

            if (_foregroundHookHandle != IntPtr.Zero)
            {
                NativeMethods.UnhookWinEvent(_foregroundHookHandle);
                _foregroundHookHandle = IntPtr.Zero;
            }

            _foregroundHook = null;
            _hwnd = IntPtr.Zero;
        };
    }

    private void OnForegroundChanged(IntPtr hook, uint eventType, IntPtr hwnd,
        int idObject, int idChild, uint thread, uint time)
    {
        EnsureTopmost();
    }

    /// <summary>重新置顶,避免被任务栏或其他置顶窗口压住。</summary>
    public void EnsureTopmost()
    {
        if (_hwnd == IntPtr.Zero) return;

        NativeMethods.SetWindowPos(
            _hwnd,
            NativeMethods.HWND_TOPMOST,
            0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
    }

    public void SetValues(double cpuPercent, double memoryPercent, double usedGb, double totalGb)
    {
        double cpu = Math.Clamp(cpuPercent, 0.0, 100.0);
        double mem = Math.Clamp(memoryPercent, 0.0, 100.0);
        _lastCpu = cpu;
        _lastMem = mem;

        AppendHistory(_cpuHistory, cpu);
        AppendHistory(_memHistory, mem);

        // 固定两位显示:5% 显示为 05%,10% 显示为 10%,宽度不会跳动。
        CpuText.Text = $"{cpu:00}%";
        MemText.Text = $"{mem:00}%";
        ToolTip = $"CPU {cpu:0}% · 内存 {usedGb:0.0} / {totalGb:0.0} GB · 点击清理 · 拖动调整位置 · 右键菜单";

        if (_hovering) UpdateGraph();
    }

    private static void AppendHistory(List<double> history, double value)
    {
        history.Add(value);
        if (history.Count > HistoryCapacity)
        {
            history.RemoveAt(0);
        }
    }

    private void ShowGraph()
    {
        _hovering = true;
        if (_dragging) return;

        if (_graphWindow == null)
        {
            _graphWindow = new MonitorGraphWindow();
        }

        UpdateGraph();
        PositionGraph();
        if (!_graphWindow.IsVisible)
        {
            _graphWindow.Show();
        }

        PositionGraph();
        _graphWindow.EnsureTopmost();
    }

    private void HideGraph()
    {
        _hovering = false;
        _graphWindow?.Hide();
    }

    private void UpdateGraph()
    {
        if (_graphWindow == null) return;
        UpdateGraphColors();
        _graphWindow.Update(_lastCpu, _lastMem, _cpuHistory, _memHistory);
    }

    private void UpdateGraphColors()
    {
        if (_graphWindow == null) return;

        Brush background = Pill.Background;
        Brush border = Pill.BorderBrush;
        if (_skin == SystemMonitorSkin.Transparent)
        {
            background = new SolidColorBrush(Color.FromArgb(0xE6, 0x11, 0x16, 0x20));
            border = new SolidColorBrush(Color.FromArgb(0x66, 0x3A, 0x43, 0x55));
        }

        _graphWindow.ApplyColors(background, border, CpuLabel.Foreground, CpuText.Foreground, MemText.Foreground);
    }

    private void PositionGraph()
    {
        if (_graphWindow == null) return;

        _graphWindow.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double width = _graphWindow.DesiredSize.Width > 0 ? _graphWindow.DesiredSize.Width : 190;
        double height = _graphWindow.DesiredSize.Height > 0 ? _graphWindow.DesiredSize.Height : 74;

        double screenWidth = SystemParameters.PrimaryScreenWidth;
        double left = Left + (ActualWidth - width) / 2.0;
        left = Math.Clamp(left, 4, Math.Max(4, screenWidth - width - 4));

        double top = Top - height - 8;
        if (top < 4) top = Top + ActualHeight + 8;

        _graphWindow.Left = left;
        _graphWindow.Top = top;
    }

    private Point GetScreenDip(MouseEventArgs e)
    {
        Point p = PointToScreen(e.GetPosition(this));
        PresentationSource? source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget != null)
        {
            p = source.CompositionTarget.TransformFromDevice.Transform(p);
        }

        return p;
    }

    private void OnPillMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragging = true;
        _dragMoved = false;
        _dragStart = GetScreenDip(e);
        _dragStartLeft = Left;
        HideGraph();
        Pill.CaptureMouse();
        e.Handled = true;
    }

    private void OnPillMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging) return;

        Point p = GetScreenDip(e);
        double dx = p.X - _dragStart.X;
        if (!_dragMoved && Math.Abs(dx) < 4) return;

        _dragMoved = true;
        double screenWidth = SystemParameters.PrimaryScreenWidth;
        double maxLeft = Math.Max(0, screenWidth - ActualWidth);
        Left = Math.Clamp(_dragStartLeft + dx, 0, maxLeft);
        e.Handled = true;
    }

    private void OnPillMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;

        _dragging = false;
        Pill.ReleaseMouseCapture();

        if (_dragMoved)
        {
            double screenWidth = SystemParameters.PrimaryScreenWidth;
            double newOffset = Math.Clamp(screenWidth - (Left + ActualWidth), 0, 1200);
            _lastOffset = newOffset;
            OffsetChanged?.Invoke(newOffset);
        }
        else
        {
            CleanupRequested?.Invoke();
        }

        e.Handled = true;
    }

    /// <summary>整体缩放监控小条 0.6-2.0 倍。</summary>
    public void ApplyScale(double scale)
    {
        scale = Math.Clamp(scale, 0.6, 2.0);
        if (Math.Abs(scale - _scale) < 0.001) return;

        _scale = scale;
        PillScale.ScaleX = scale;
        PillScale.ScaleY = scale;
        UpdateLayout();
    }

    /// <summary>应用任务栏监控皮肤。</summary>
    public void ApplySkin(SystemMonitorSkin skin)
    {
        if (_skin == skin) return;
        _skin = skin;

        string background;
        string border;
        string label;
        string cpu;
        string memory;
        Color? glow = null;

        switch (skin)
        {
            case SystemMonitorSkin.Light:
                background = "#EAF7F8FA";
                border = "#33000000";
                label = "#FF5B6472";
                cpu = "#FF2563EB";
                memory = "#FF16A34A";
                break;

            case SystemMonitorSkin.Neon:
                background = "#E60A0A12";
                border = "#CC22D3EE";
                label = "#FF7DD3FC";
                cpu = "#FF22D3EE";
                memory = "#FFF472B6";
                glow = Color.FromRgb(0x22, 0xD3, 0xEE);
                break;

            case SystemMonitorSkin.Sakura:
                background = "#E6FFF1F5";
                border = "#CCF9A8D4";
                label = "#FF9D5B72";
                cpu = "#FFEC4899";
                memory = "#FFF472B6";
                break;

            case SystemMonitorSkin.Ocean:
                background = "#E6082237";
                border = "#CC38BDF8";
                label = "#FF7DD3FC";
                cpu = "#FF38BDF8";
                memory = "#FF34D399";
                break;

            case SystemMonitorSkin.Forest:
                background = "#E60C2218";
                border = "#CC4ADE80";
                label = "#FF86EFAC";
                cpu = "#FF4ADE80";
                memory = "#FFA3E635";
                break;

            case SystemMonitorSkin.Sunset:
                background = "#E61F0F14";
                border = "#CCFB923C";
                label = "#FFFDBA74";
                cpu = "#FFFB923C";
                memory = "#FFF472B6";
                break;

            case SystemMonitorSkin.Cyber:
                background = "#E612001F";
                border = "#CCE879F9";
                label = "#FFC084FC";
                cpu = "#FF22D3EE";
                memory = "#FFE879F9";
                glow = Color.FromRgb(0xE8, 0x79, 0xF9);
                break;

            case SystemMonitorSkin.Glass:
                background = "#99161A22";
                border = "#99FFFFFF";
                label = "#FFCBD5E1";
                cpu = "#FF93C5FD";
                memory = "#FF86EFAC";
                break;

            case SystemMonitorSkin.Transparent:
                // 视觉上透明,但保留 alpha=1 的底色,让整个小条区域都能接收点击。
                background = "#01000000";
                border = "#01000000";
                label = "#FFE5E7EB";
                cpu = "#FF60A5FA";
                memory = "#FF34D399";
                break;

            default:
                background = "#CC0F1115";
                border = "#553A4355";
                label = "#FF8B93A7";
                cpu = "#FF6EA8FE";
                memory = "#FF4ADE80";
                break;
        }

        Pill.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(background));
        Pill.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(border));
        CpuLabel.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(label));
        MemLabel.Foreground = CpuLabel.Foreground;
        CpuText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(cpu));
        MemText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(memory));

        ResultCaption.Foreground = CpuLabel.Foreground;
        ResultComparison.Foreground = CpuText.Foreground;
        ResultImprove.Foreground = MemText.Foreground;
        ResultFreed.Foreground = CpuLabel.Foreground;

        Pill.Effect = glow.HasValue
            ? new DropShadowEffect
            {
                Color = glow.Value,
                BlurRadius = 14,
                ShadowDepth = 0,
                Opacity = 0.7,
            }
            : null;

        if (_graphWindow != null)
        {
            UpdateGraphColors();
        }
    }

    /// <summary>点击后立即在任务栏小条内显示清理状态。</summary>
    public void ShowCleaning()
    {
        _resultTimer.Stop();
        NormalPanel.Visibility = Visibility.Collapsed;
        ResultPanel.Visibility = Visibility.Visible;
        ResultCaption.Text = "正在清理内存…";
        ResultComparison.Text = string.Empty;
        ResultComparison.Visibility = Visibility.Collapsed;
        ResultImprove.Text = string.Empty;
        ResultImprove.Visibility = Visibility.Collapsed;
        ResultFreed.Text = string.Empty;
        ResultFreed.Visibility = Visibility.Collapsed;

        UpdateLayout();
        ApplyPosition(_lastOffset);
    }

    /// <summary>显示清理前后对比,几秒后自动恢复。</summary>
    public void ShowCleanupResult(double beforePercent, double afterPercent, double improvePercent, double freedGb)
    {
        _resultTimer.Stop();
        NormalPanel.Visibility = Visibility.Collapsed;
        ResultPanel.Visibility = Visibility.Visible;

        ResultCaption.Text = "内存";
        ResultComparison.Text = $"{beforePercent:0.#}%→{afterPercent:0.#}%";
        ResultComparison.Visibility = Visibility.Visible;

        ResultImprove.Text = improvePercent >= 0.1
            ? $"优化 {improvePercent:0.#}%"
            : "已清理";
        ResultImprove.Visibility = Visibility.Visible;

        if (freedGb >= 0.05)
        {
            ResultFreed.Text = $"释放 {freedGb:0.0}G";
            ResultFreed.Visibility = Visibility.Visible;
        }
        else
        {
            ResultFreed.Visibility = Visibility.Collapsed;
        }

        UpdateLayout();
        ApplyPosition(_lastOffset);
        _resultTimer.Start();
    }

    /// <summary>清理流程异常时恢复普通显示。</summary>
    public void CancelCleanup() => RestoreNormal();

    private void RestoreNormal()
    {
        _resultTimer.Stop();
        ResultPanel.Visibility = Visibility.Collapsed;
        NormalPanel.Visibility = Visibility.Visible;

        UpdateLayout();
        ApplyPosition(_lastOffset);
    }

    public void ApplyPosition(double offsetFromRightDip)
    {
        _lastOffset = offsetFromRightDip;
        if (_dragging) return;

        Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double width = ActualWidth > 0 ? ActualWidth : DesiredSize.Width;
        double height = ActualHeight > 0 ? ActualHeight : DesiredSize.Height;

        Rect work = SystemParameters.WorkArea;
        double screenWidth = SystemParameters.PrimaryScreenWidth;
        double screenHeight = SystemParameters.PrimaryScreenHeight;
        double taskbarHeight = Math.Max(0, screenHeight - work.Bottom);

        Left = Math.Max(0, screenWidth - Math.Max(0, offsetFromRightDip) - width);
        Top = taskbarHeight > 8
            ? work.Bottom + Math.Max(0, (taskbarHeight - height) / 2)
            : work.Bottom - height - 4;

        if (_hovering)
        {
            PositionGraph();
        }
    }
}
