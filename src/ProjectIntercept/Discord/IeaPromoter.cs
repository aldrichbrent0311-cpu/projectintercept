using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Forms;

namespace ProjectIntercept.Discord;

public sealed class IeaPromoter : NativeWindow, IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const int HOTKEY_ID = 0x4EA4;
    private const uint MOD_NOREPEAT = 0x4000;
    private const uint VK_NUMPAD4 = 0x64;
    private const uint SW_RESTORE = 9;

    private readonly string _posFilePath;
    private bool _registered;

    public sealed class WindowPos
    {
        public int Left { get; set; }
        public int Top { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
    }

    public IeaPromoter()
    {
        var baseDir = AppContext.BaseDirectory;
        _posFilePath = Path.Combine(baseDir, "discord_pos.json");

        CreateHandle(new CreateParams());
        _registered = RegisterHotKey(Handle, HOTKEY_ID, MOD_NOREPEAT, VK_NUMPAD4);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_ID)
        {
            SetDiscordHalfTab();
            return;
        }
        base.WndProc(ref m);
    }

    private void SetDiscordHalfTab()
    {
        var hwnd = FindDiscordWindow();
        if (hwnd == IntPtr.Zero)
            return;

        ShowWindow(hwnd, SW_RESTORE);

        var workArea = Screen.PrimaryScreen.WorkingArea;
        var halfWidth = workArea.Width / 2;

        MoveWindow(hwnd, workArea.Left, workArea.Top, halfWidth, workArea.Height, true);

        var pos = new WindowPos
        {
            Left = workArea.Left,
            Top = workArea.Top,
            Width = halfWidth,
            Height = workArea.Height
        };

        try
        {
            File.WriteAllText(_posFilePath, JsonSerializer.Serialize(pos));
        }
        catch
        {
            // Ignore disk write errors during gameplay
        }
    }

    private static IntPtr FindDiscordWindow()
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((hWnd, _) =>
        {
            if (!IsWindowVisible(hWnd))
                return true;

            var title = GetWindowTitle(hWnd);
            if (title.Contains("Discord", StringComparison.OrdinalIgnoreCase))
            {
                found = hWnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);

        return found;
    }

    private static string GetWindowTitle(IntPtr hWnd)
    {
        int len = GetWindowTextLength(hWnd);
        if (len <= 0)
            return string.Empty;

        var buffer = new char[len + 1];
        int copied = GetWindowText(hWnd, buffer, buffer.Length);
        return copied > 0 ? new string(buffer, 0, copied) : string.Empty;
    }

    public void Dispose()
    {
        if (_registered)
        {
            UnregisterHotKey(Handle, HOTKEY_ID);
            _registered = false;
        }
        if (Handle != IntPtr.Zero)
            DestroyHandle();
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, char[] lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, uint nCmdShow);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MoveWindow(IntPtr hWnd, int X, int Y, int nWidth, int nHeight, bool bRepaint);
}
