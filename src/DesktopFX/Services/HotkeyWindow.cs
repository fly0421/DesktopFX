using System;
using System.Windows.Forms;

namespace DesktopFX.Services;

/// <summary>
/// 隐藏的 Win32 消息窗口,用于接收全局热键。
/// 相比 HwndSource,它不会初始化 WPF 渲染栈,可显著降低待机内存。
/// </summary>
internal sealed class HotkeyWindow : NativeWindow, IDisposable
{
    private const int WM_HOTKEY = 0x0312;

    public event Action<int>? HotkeyPressed;

    public HotkeyWindow()
    {
        CreateHandle(new CreateParams
        {
            Caption = "DesktopFX.HotkeyWindow",
            Style = 0,
            ExStyle = 0,
        });
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY)
        {
            HotkeyPressed?.Invoke(m.WParam.ToInt32());
        }

        base.WndProc(ref m);
    }

    public void Dispose()
    {
        DestroyHandle();
    }
}
