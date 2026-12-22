using System.Runtime.InteropServices;

namespace ProjectIntercept.Native;

/// <summary>The few user32 calls the bot needs: synthetic mouse/keyboard input, window focus and client-area geometry.</summary>
internal static class Win32
{
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(int flags, int dx, int dy, int data, int extra);
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, int flags, int extra);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint type);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] public static extern int GetDpiForSystem();
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out int x, out int y);

    /// <summary>Windows scaling in % right now on the screen showing <paramref name="h"/> (primary screen for 0). Asked per-monitor aware, so it is not the value from when the app started.</summary>
    public static int ScalePercent(IntPtr h)
    {
        var old = SetThreadDpiAwarenessContext(-4);
        try { return GetDpiForMonitor(MonitorFromWindow(h, 1), 0, out var x, out _) == 0 ? x * 100 / 96 : 100; }
        finally { SetThreadDpiAwarenessContext(old); }
    }
    [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint ms);
    [DllImport("kernel32.dll")] public static extern bool AttachConsole(int pid);

    public const int VK_RBUTTON = 2, VK_END = 0x23, VK_F6 = 0x75, VK_F7 = 0x76, VK_F11 = 0x7A;
    public const int SW_RESTORE = 9, SW_MAXIMIZE = 3;

    /// <summary>True while the key is held down.</summary>
    public static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    /// <summary>True if the key was pressed since the last call for this key (bit 0 of GetAsyncKeyState).</summary>
    public static bool Pressed(int vk) => (GetAsyncKeyState(vk) & 1) != 0;
}
