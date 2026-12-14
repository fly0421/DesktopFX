using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using DesktopFX.Interop;
using DesktopFX.Models;

namespace DesktopFX.Windows;

/// <summary>
/// 置顶、点击穿透的系统监控小条,覆盖在任务栏托盘左侧。
/// </summary>
public partial class SystemMonitorWindow : Window
{
    private IntPtr _hwnd;
    private NativeMethods.WinEventProc? _foregroundHook;
    private IntPtr _foregroundHookHandle;
    private readonly DispatcherTimer _topmostTimer;
    private readonly DispatcherTimer _resultTimer;
    private SystemMonitorSkin _skin = (SystemMonitorSkin)(-1);
    private double _scale = 1.0;
    private double _lastOffset = 240;

    /// <summary>点击监控小条时触发(用于执行内存清理)。</summary>
    public event Action? CleanupRequested;

    public SystemMonitorWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;

        Pill.MouseLeftButtonUp += (_, _) => CleanupRequested?.Invoke();

        // 任务栏激活后会把自身提到置顶窗口的上方。定时轻量地重新置顶,
        // 保证小条在任务栏区域的任何点击后都能立刻回到最上层。
        _topmostTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _topmostTimer.Tick += (_, _) => EnsureTopmost();

        // 清理结果展示几秒后自动恢复 CPU/内存显示。
        _resultTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        _resultTimer.Tick += (_, _) => RestoreNormal();
    }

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
        // 固定两位显示:5% 显示为 05%,10% 显示为 10%,宽度不会跳动。
        CpuText.Text = $"{Math.Clamp(cpuPercent, 0.0, 100.0):00}%";
        MemText.Text = $"{Math.Clamp(memoryPercent, 0.0, 100.0):00}%";
        ToolTip = $"CPU {Math.Clamp(cpuPercent, 0.0, 100.0):0}% · 内存 {usedGb:0.0} / {totalGb:0.0} GB · 点击清理内存";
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
    }
}
