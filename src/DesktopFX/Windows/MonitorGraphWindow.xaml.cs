using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using DesktopFX.Interop;

namespace DesktopFX.Windows;

/// <summary>
/// 悬停任务栏监控小条时显示的最近 60 秒 CPU / 内存迷你曲线。
/// </summary>
public partial class MonitorGraphWindow : Window
{
    private const double ChartWidth = 168;
    private const double ChartHeight = 38;
    private const int MaxPoints = 60;

    private IntPtr _hwnd;

    public MonitorGraphWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        int exStyle = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
        exStyle |= NativeMethods.WS_EX_TRANSPARENT
                   | NativeMethods.WS_EX_TOOLWINDOW
                   | NativeMethods.WS_EX_NOACTIVATE;
        NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, exStyle);
    }

    public void EnsureTopmost()
    {
        if (_hwnd == IntPtr.Zero) return;

        NativeMethods.SetWindowPos(
            _hwnd,
            NativeMethods.HWND_TOPMOST,
            0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
    }

    public void ApplyColors(Brush background, Brush border, Brush label, Brush cpu, Brush memory)
    {
        Card.Background = background;
        Card.BorderBrush = border;
        CpuText.Foreground = cpu;
        MemText.Foreground = memory;
        CpuLine.Stroke = cpu;
        MemLine.Stroke = memory;

        Color lineColor = label is SolidColorBrush solid
            ? Color.FromArgb(0x33, solid.Color.R, solid.Color.G, solid.Color.B)
            : Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF);
        var gridBrush = new SolidColorBrush(lineColor);
        GridTop.Stroke = gridBrush;
        GridMid.Stroke = gridBrush;
        GridBottom.Stroke = gridBrush;
    }

    public void Update(double cpuPercent, double memoryPercent,
        IReadOnlyList<double> cpuHistory, IReadOnlyList<double> memoryHistory)
    {
        CpuText.Text = $"CPU {Math.Clamp(cpuPercent, 0.0, 100.0):00}%";
        MemText.Text = $"内存 {Math.Clamp(memoryPercent, 0.0, 100.0):00}%";

        CpuLine.Points = BuildPoints(cpuHistory);
        MemLine.Points = BuildPoints(memoryHistory);
    }

    private static PointCollection BuildPoints(IReadOnlyList<double> values)
    {
        var points = new PointCollection();
        int count = Math.Min(values.Count, MaxPoints);
        if (count <= 0) return points;

        double step = ChartWidth / (MaxPoints - 1);
        double top = 1.0;
        double bottom = ChartHeight - 1.0;

        for (int i = 0; i < count; i++)
        {
            double value = Math.Clamp(values[values.Count - count + i], 0.0, 100.0);
            double x = ChartWidth - (count - 1 - i) * step;
            double y = bottom - (value / 100.0) * (bottom - top);
            points.Add(new Point(x, y));
        }

        return points;
    }
}
