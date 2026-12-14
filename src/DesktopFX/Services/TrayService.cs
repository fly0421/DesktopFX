using System;
using System.Collections.Generic;
using System.Windows;
using DesktopFX.Engine;
using DesktopFX.Models;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace DesktopFX.Services;

public sealed class TrayService : IDisposable
{
    private readonly WinForms.NotifyIcon _icon;
    private readonly WinForms.ToolStripMenuItem _pauseItem;
    private readonly Dictionary<ThemeKind, WinForms.ToolStripMenuItem> _themeItems = new();
    private readonly ProcessPerformance _performance = new();
    private readonly WinForms.Timer _perfTimer;
    private ThemeKind _currentTheme = ThemeKind.Snow;
    private TrayIconKind _iconKind = TrayIconKind.Snowflake;
    private bool _paused;

    public event Action? ShowSettingsRequested;
    public event Action? ToggleRequested;
    public event Action<ThemeKind>? ThemeSelected;
    public event Action? ExitRequested;

    public TrayService()
    {
        var menu = new WinForms.ContextMenuStrip();

        var showItem = new WinForms.ToolStripMenuItem("显示设置");
        showItem.Font = new Drawing.Font(showItem.Font, Drawing.FontStyle.Bold);
        showItem.Click += (_, _) => ShowSettingsRequested?.Invoke();

        _pauseItem = new WinForms.ToolStripMenuItem("暂停特效");
        _pauseItem.Click += (_, _) => ToggleRequested?.Invoke();

        var themeMenu = new WinForms.ToolStripMenuItem("主题");
        foreach (ThemeKind kind in ThemeCatalog.Order)
        {
            ThemeDefinition definition = ThemeCatalog.Get(kind);
            var themeItem = new WinForms.ToolStripMenuItem(definition.Name) { Tag = kind };
            themeItem.Click += (sender, _) =>
            {
                if (sender is WinForms.ToolStripMenuItem item && item.Tag is ThemeKind selected)
                {
                    ThemeSelected?.Invoke(selected);
                }
            };

            _themeItems[kind] = themeItem;
            themeMenu.DropDownItems.Add(themeItem);
        }

        var exitItem = new WinForms.ToolStripMenuItem("退出");
        exitItem.Click += (_, _) => ExitRequested?.Invoke();

        menu.Items.Add(showItem);
        menu.Items.Add(_pauseItem);
        menu.Items.Add(themeMenu);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(exitItem);

        _icon = new WinForms.NotifyIcon
        {
            Icon = LoadIcon(_iconKind),
            Text = "拾光桌",
            Visible = true,
            ContextMenuStrip = menu,
        };

        _icon.DoubleClick += (_, _) => ShowSettingsRequested?.Invoke();

        _perfTimer = new WinForms.Timer { Interval = 1000 };
        _perfTimer.Tick += (_, _) => UpdateTooltip();
        _perfTimer.Start();
        UpdateTooltip();
    }

    private double _fps;

    /// <summary>把当前实际帧率同步到托盘悬浮提示,方便关闭设置面板后查看。</summary>
    public void SetFps(double fps) => _fps = fps;

    private void UpdateTooltip()
    {
        _performance.Update();
        string state = _paused ? "已暂停" : ThemeCatalog.Get(_currentTheme).Name;
        string text = $"拾光桌 · {state} · {_performance.DescribeCompact()}";
        if (_fps > 0.5)
        {
            text += $" · {_fps:0} FPS";
        }

        try
        {
            _icon.Text = text;
        }
        catch
        {
            // 忽略
        }
    }

    public void SetPaused(bool paused)
    {
        _paused = paused;
        _pauseItem.Checked = paused;
        _pauseItem.Text = paused ? "恢复特效" : "暂停特效";
        UpdateTooltip();
    }

    public void SetCurrentTheme(ThemeKind current)
    {
        _currentTheme = current;
        foreach (KeyValuePair<ThemeKind, WinForms.ToolStripMenuItem> pair in _themeItems)
        {
            pair.Value.Checked = pair.Key == current;
        }

        UpdateTooltip();
    }

    public void SetIcon(TrayIconKind kind)
    {
        if (kind == _iconKind) return;

        try
        {
            _icon.Icon = LoadIcon(kind);
            _iconKind = kind;
        }
        catch
        {
            // 忽略,保留原图标
        }
    }

    public void ShowBalloon(string title, string text)
    {
        try
        {
            _icon.ShowBalloonTip(2500, title, text, WinForms.ToolTipIcon.Info);
        }
        catch
        {
            // 忽略
        }
    }

    private static Drawing.Icon LoadIcon(TrayIconKind kind)
    {
        try
        {
            string path = kind switch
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

            var resource = Application.GetResourceStream(new Uri(path));
            if (resource?.Stream != null)
            {
                return new Drawing.Icon(resource.Stream);
            }
        }
        catch
        {
            // 回退到系统图标
        }

        return Drawing.SystemIcons.Application;
    }

    public void Dispose()
    {
        try
        {
            _perfTimer.Stop();
            _perfTimer.Dispose();
            _performance.Dispose();
            _icon.Visible = false;
            _icon.Dispose();
        }
        catch
        {
            // 忽略
        }
    }
}
