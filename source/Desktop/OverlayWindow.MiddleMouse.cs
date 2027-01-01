using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace MROToolkit.Desktop;

public partial class OverlayWindow
{
    private delegate nint MouseHookCallback(int code, nint message, nint data);
    private MouseHookCallback? _middleMouseCallback;
    private nint _middleMouseHook;
    private bool _middleMouseCaptured;

    private void UpdateMiddleMouseHook()
    {
        nint window = new WindowInteropHelper(this).Handle;
        if (!IsVisible || window == 0)
        {
            ReleaseMiddleMouseHook();
            return;
        }
        if (_middleMouseHook != 0) return;
        _middleMouseCallback = HandleMiddleMouse;
        _middleMouseHook = SetWindowsHookEx(14, _middleMouseCallback, GetModuleHandle(null), 0);
        if (_middleMouseHook == 0)
            Logger.WriteError("[overlay] 中键监听启动失败：" + Marshal.GetLastWin32Error());
    }

    private void ReleaseMiddleMouseHook()
    {
        if (_middleMouseHook != 0) UnhookWindowsHookEx(_middleMouseHook);
        _middleMouseHook = 0;
        _middleMouseCaptured = false;
    }

    private nint HandleMiddleMouse(int code, nint message, nint data)
    {
        if (code >= 0 && message == 0x0208 && _middleMouseCaptured)
        {
            _middleMouseCaptured = false;
            return 1;
        }
        if (code >= 0 && message == 0x0207 && IsVisible)
        {
            var point = Marshal.PtrToStructure<MouseHookPoint>(data);
            if (GetWindowRect(new WindowInteropHelper(this).Handle, out MouseHookRect bounds)
                && point.X >= bounds.Left && point.X < bounds.Right
                && point.Y >= bounds.Top && point.Y < bounds.Bottom)
            {
                _middleMouseCaptured = true;
                // 延后保存与提示，尽快返回鼠标钩子。
                Dispatcher.BeginInvoke(new Action(ToggleMiddleMouseLock));
                return 1;
            }
        }
        return CallNextHookEx(_middleMouseHook, code, message, data);
    }

    private void ToggleMiddleMouseLock()
    {
        if (!IsVisible) return;
        _pressed = false;
        _dragging = false;
        ReleaseMouseCapture();
        SetLocked(!_locked);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseHookPoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseHookRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetWindowsHookEx(int hook, MouseHookCallback callback, nint module, uint thread);
    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")]
    private static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint window, out MouseHookRect bounds);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandle(string? name);
}
