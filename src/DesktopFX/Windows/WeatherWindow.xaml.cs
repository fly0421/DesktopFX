using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using DesktopFX.Interop;
using DesktopFX.Models;
using DesktopFX.Services;

namespace DesktopFX.Windows;

/// <summary>
/// 桌面天气浮窗:无边框、点击穿透、不抢焦点,显示在桌面图标上方、普通窗口下方。
/// </summary>
public partial class WeatherWindow : Window
{
    private double _fractionX = 0.72;
    private double _fractionY = 0.10;
    private double _scale = 1.0;
    private IntPtr _hwnd;

    public WeatherWindow()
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
        SendToBottom();
    }

    /// <summary>压到普通窗口的最底层,避免浮在正在使用的应用上面。</summary>
    public void SendToBottom()
    {
        if (_hwnd == IntPtr.Zero) return;

        NativeMethods.SetWindowPos(
            _hwnd,
            NativeMethods.HWND_BOTTOM,
            0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
    }

    public void SetReport(WeatherReport report)
    {
        CityText.Text = report.Now.City;
        ConditionText.Text = report.Now.Text;
        TempText.Text = $"{report.Now.Temp}°";
        DetailText.Text =
            $"体感 {report.Now.FeelsLike}° · {report.Now.WindDir} {report.Now.WindScale} 级 · 湿度 {report.Now.Humidity}%";

        UpdateLayout();
        ApplyPosition(_fractionX, _fractionY);
    }

    /// <summary>整体缩放天气卡片 0.6-2.5 倍。</summary>
    public void ApplyScale(double scale)
    {
        scale = Math.Clamp(scale, 0.6, 2.5);
        if (Math.Abs(scale - _scale) < 0.001) return;

        _scale = scale;
        CardScale.ScaleX = scale;
        CardScale.ScaleY = scale;
        UpdateLayout();
    }

    public void ApplyAppearance(WeatherSkin skin, double opacity)
    {
        Card.Opacity = Math.Clamp(opacity, 0.2, 1.0);

        bool shadowText = false;

        switch (skin)
        {
            case WeatherSkin.Light:
                Card.Background = Brush("#E6FFFFFF");
                Card.BorderBrush = Brush("#5599A3B0");
                CityText.Foreground = Brush("#FF1A1F2B");
                ConditionText.Foreground = Brush("#FF5B6475");
                TempText.Foreground = Brush("#FF2563EB");
                DetailText.Foreground = Brush("#FF667085");
                break;

            case WeatherSkin.Neon:
                Card.Background = new LinearGradientBrush(
                    Color.FromArgb(0xE6, 10, 10, 18),
                    Color.FromArgb(0xE6, 26, 15, 46), 45);
                Card.BorderBrush = Brush("#CC2EE6C5");
                CityText.Foreground = Brush("#FFFFFFFF");
                ConditionText.Foreground = Brush("#FFB8A6FF");
                TempText.Foreground = Brush("#FF2EE6C5");
                DetailText.Foreground = Brush("#FF7CD8D0");
                break;

            case WeatherSkin.Warm:
                Card.Background = Brush("#E62A1D16");
                Card.BorderBrush = Brush("#66FFB86B");
                CityText.Foreground = Brush("#FFF4E8DE");
                ConditionText.Foreground = Brush("#FFD8BFA8");
                TempText.Foreground = Brush("#FFFFB866");
                DetailText.Foreground = Brush("#FFB99C84");
                break;

            case WeatherSkin.Minimal:
                Card.Background = Brushes.Transparent;
                Card.BorderBrush = Brushes.Transparent;
                CityText.Foreground = Brush("#FFFFFFFF");
                ConditionText.Foreground = Brush("#FFE2E8F5");
                TempText.Foreground = Brush("#FF8FD0FF");
                DetailText.Foreground = Brush("#FFD6DEEC");
                shadowText = true;
                break;

            case WeatherSkin.Aurora:
                Card.Background = new LinearGradientBrush(
                    Color.FromArgb(0xE6, 10, 31, 28),
                    Color.FromArgb(0xE6, 18, 46, 42), 45);
                Card.BorderBrush = Brush("#662EE6C5");
                CityText.Foreground = Brush("#FFF0FFFB");
                ConditionText.Foreground = Brush("#FFA8D8CE");
                TempText.Foreground = Brush("#FF2EE6C5");
                DetailText.Foreground = Brush("#FF86BDB4");
                break;

            case WeatherSkin.Sakura:
                Card.Background = Brush("#E6FFF5F8");
                Card.BorderBrush = Brush("#66F0A6C0");
                CityText.Foreground = Brush("#FF4A2B38");
                ConditionText.Foreground = Brush("#FF9A6478");
                TempText.Foreground = Brush("#FFE85D9E");
                DetailText.Foreground = Brush("#FF8C6A7B");
                break;

            case WeatherSkin.Ocean:
                Card.Background = new LinearGradientBrush(
                    Color.FromArgb(0xE6, 10, 34, 51),
                    Color.FromArgb(0xE6, 15, 53, 80), 45);
                Card.BorderBrush = Brush("#664FC3F7");
                CityText.Foreground = Brush("#FFFFFFFF");
                ConditionText.Foreground = Brush("#FFB3D9F5");
                TempText.Foreground = Brush("#FF4FC3F7");
                DetailText.Foreground = Brush("#FF8FB8D8");
                break;

            case WeatherSkin.Cyber:
                Card.Background = new LinearGradientBrush(
                    Color.FromArgb(0xE6, 10, 10, 18),
                    Color.FromArgb(0xE6, 36, 10, 46), 45);
                Card.BorderBrush = Brush("#66FF3DCB");
                CityText.Foreground = Brush("#FFF6EAFF");
                ConditionText.Foreground = Brush("#FFC9A8FF");
                TempText.Foreground = Brush("#FFFF3DCB");
                DetailText.Foreground = Brush("#FFB98FD8");
                break;

            case WeatherSkin.Starry:
                Card.Background = new LinearGradientBrush(
                    Color.FromArgb(0xE6, 8, 13, 26),
                    Color.FromArgb(0xE6, 26, 33, 64), 45);
                Card.BorderBrush = Brush("#66FFD166");
                CityText.Foreground = Brush("#FFF5F7FF");
                ConditionText.Foreground = Brush("#FFC3CBE8");
                TempText.Foreground = Brush("#FFFFD166");
                DetailText.Foreground = Brush("#FF9AA6C9");
                break;

            default:
                Card.Background = Brush("#CC0F1115");
                Card.BorderBrush = Brush("#553A4355");
                CityText.Foreground = Brush("#FFFFFFFF");
                ConditionText.Foreground = Brush("#FFB8C4DA");
                TempText.Foreground = Brush("#FF6EA8FE");
                DetailText.Foreground = Brush("#FF8B93A7");
                break;
        }

        TextBlock[] texts = { CityText, ConditionText, TempText, DetailText };
        foreach (TextBlock text in texts)
        {
            text.Effect = shadowText
                ? new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 6,
                    ShadowDepth = 0,
                    Opacity = 0.9,
                }
                : null;
        }
    }

    private static SolidColorBrush Brush(string hex) =>
        new((Color)ColorConverter.ConvertFromString(hex));

    public void ApplyPosition(double x, double y)
    {
        _fractionX = Math.Clamp(x, 0.0, 1.0);
        _fractionY = Math.Clamp(y, 0.0, 1.0);

        Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double width = ActualWidth > 0 ? ActualWidth : DesiredSize.Width;
        double height = ActualHeight > 0 ? ActualHeight : DesiredSize.Height;

        Rect work = SystemParameters.WorkArea;
        Left = work.Left + _fractionX * Math.Max(0, work.Width - width);
        Top = work.Top + _fractionY * Math.Max(0, work.Height - height);
    }
}
