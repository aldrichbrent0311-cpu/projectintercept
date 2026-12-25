using System.Drawing;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Forms;

namespace ProjectIntercept.Discord;

public sealed class IeaPromoter : NativeWindow, IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const int HOTKEY_ID_TEXTBOX = 0x4EA4;
    private const int HOTKEY_ID_WINDOW = 0x4EA5;
    private const uint MOD_NOREPEAT = 0x4000;
    private const uint VK_NUMPAD4 = 0x64;
    private const uint VK_NUMPAD5 = 0x65;
    private const uint SW_RESTORE = 9;

    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;

    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan WaitBeforeSend = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan StepDelay = TimeSpan.FromSeconds(1);

    private static readonly string ConfigPath = Path.Combine(AppContext.BaseDirectory, "discord_pos.json");

    private readonly CancellationTokenSource _cts = new();
    private bool _reg4;
    private bool _reg5;
    private bool _busy;

    private SavedPositions _positions = new();

    private const string MessageText = """
INTERCONTINENTAL ELITE ALLIANCE (IEA)
> Tired of getting YOUR ASS BEATEN? It’s time to join something bigger something that can actually help you for once.
> 
Introducing the Intercontinental Elite Alliance (IEA), built on BY THE POWER OF FRIENDSHIP!
Our mission: Protect our members, **KILL THE OPPS**, and Give you a fighting chance.
WHY JOIN THE IEA?
🛡️ PROTECTION & SECURITY
> • Strong connections between alliances
> • Ping us in the channel and we got your back
> 
💰 FINANCIAL SUPPORT
> • Funding to help you FIGHT against the opps
> • Resources to help you grow stronger
> 
🎮 EXCLUSIVE BENEFITS
> • Free private server WHERE YOU CAN AFK for once WITHOUT GETTING **OBLITERATED**
> • Free GamePass giveaways every 3 days
> • Experienced players ready to help with whatever you need
> 
🤝 DIPLOMACY & COMMUNITY
> • Strong diplomatic relationships
> • Active community to chat with when you're lonely
> • Support whenever you need it
> 
WHY STAND ALONE?
**Stand up with the people who are ready to protect you and give their bases away for you**

Joining the IEA means gaining protection, resources, connections, and a POWERFUL ASS ALLIANCE to back you up.    


**📩 INTERESTED? DM me to join!** 



YOUR SUCCESS IS OUR STRENGTH. OUR UNITY IS TO FIGHT AGAINST THE OPPS AND BE THE BEST WE CAN.
""";

    public IeaPromoter()
    {
        LoadPositions();
        CreateHandle(new CreateParams());

        // Numpad 4 = save Discord message text box coordinate
        _reg4 = RegisterHotKey(Handle, HOTKEY_ID_TEXTBOX, MOD_NOREPEAT, VK_NUMPAD4);
        // Numpad 5 = save Chrome/Discord tab or window click coordinate
        _reg5 = RegisterHotKey(Handle, HOTKEY_ID_WINDOW, MOD_NOREPEAT, VK_NUMPAD5);

        // Automatically start the 5-minute loop on launch
        _ = Task.Run(() => RunLoopAsync(_cts.Token));
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY)
        {
            int id = m.WParam.ToInt32();
            if (id == HOTKEY_ID_TEXTBOX)
            {
                var pt = Cursor.Position;
                _positions.TextBoxX = pt.X;
                _positions.TextBoxY = pt.Y;
                _positions.HasTextBox = true;
                SavePositions();
                Console.Beep(900, 120); // Quick high beep = Text box saved
                return;
            }
            if (id == HOTKEY_ID_WINDOW)
            {
                var pt = Cursor.Position;
                _positions.WindowX = pt.X;
                _positions.WindowY = pt.Y;
                _positions.HasWindow = true;
                SavePositions();
                Console.Beep(600, 120); // Quick low beep = Window click saved
                return;
            }
        }
        base.WndProc(ref m);
    }

    private async Task RunLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(Interval);
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                if (_busy)
                    continue;

                // Wait until both coordinates have been saved at least once
                if (!_positions.HasTextBox || !_positions.HasWindow)
                    continue;

                _busy = true;
                try
                {
                    await SendViaChromeAsync(ct);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[IEA Promoter] Safe recovery: {ex.Message}");
                }
                finally
                {
                    _busy = false;
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task SendViaChromeAsync(CancellationToken ct)
    {
        var robloxHwnd = FindWindowByTitle("Roblox");

        // 1. Pause ProjectIntercept with F7
        SafeSendKeys("{F7}");
        await Task.Delay(StepDelay, ct);

        // 2. Copy message safely
        CopyToClipboardSafe(MessageText);
        await Task.Delay(StepDelay, ct);

        // 3. Click saved Chrome / Discord window spot (Numpad 5)
        ClickAt(_positions.WindowX, _positions.WindowY);
        await Task.Delay(WaitBeforeSend, ct);

        // 4. Click saved Discord message text box (Numpad 4)
        ClickAt(_positions.TextBoxX, _positions.TextBoxY);
        await Task.Delay(StepDelay, ct);

        // 5. Paste and send with 1s intervals
        SafeSendKeys("^v");
        await Task.Delay(StepDelay, ct);

        SafeSendKeys("{ENTER}");
        await Task.Delay(StepDelay, ct);

        // 6. Switch back to Roblox
        if (robloxHwnd != IntPtr.Zero)
        {
            ShowWindow(robloxHwnd, SW_RESTORE);
            SetForegroundWindow(robloxHwnd);
            await Task.Delay(StepDelay, ct);
        }

        // 7. Resume ProjectIntercept with F7
        SafeSendKeys("{F7}");
    }

    private static void ClickAt(int x, int y)
    {
        SetCursorPos(x, y);
        Thread.Sleep(100);
        mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(50);
        mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
    }

    private void LoadPositions()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var json = File.ReadAllText(ConfigPath);
                var loaded = JsonSerializer.Deserialize<SavedPositions>(json);
                if (loaded != null)
                    _positions = loaded;
            }
        }
        catch { }
    }

    private void SavePositions()
    {
        try
        {
            var json = JsonSerializer.Serialize(_positions, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(ConfigPath, json);
        }
        catch { }
    }

    private static void CopyToClipboardSafe(string text)
    {
        var t = new Thread(() =>
        {
            for (int i = 0; i < 3; i++)
            {
                try
                {
                    Clipboard.SetText(text);
                    return;
                }
                catch
                {
                    Thread.Sleep(150);
                }
            }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join(2000);
    }

    private static void SafeSendKeys(string keys)
    {
        try
        {
            SendKeys.SendWait(keys);
        }
        catch { }
    }

    private static IntPtr FindWindowByTitle(string keyword)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((hWnd, _) =>
        {
            if (!IsWindowVisible(hWnd))
                return true;

            int len = GetWindowTextLength(hWnd);
            if (len <= 0)
                return true;

            var buffer = new char[len + 1];
            int copied = GetWindowText(hWnd, buffer, buffer.Length);
            var title = copied > 0 ? new string(buffer, 0, copied) : string.Empty;

            if (title.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                found = hWnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);

        return found;
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
        if (_reg4) { UnregisterHotKey(Handle, HOTKEY_ID_TEXTBOX); _reg4 = false; }
        if (_reg5) { UnregisterHotKey(Handle, HOTKEY_ID_WINDOW); _reg5 = false; }
        if (Handle != IntPtr.Zero) DestroyHandle();
    }

    private sealed class SavedPositions
    {
        public bool HasTextBox { get; set; }
        public int TextBoxX { get; set; }
        public int TextBoxY { get; set; }

        public bool HasWindow { get; set; }
        public int WindowX { get; set; }
        public int WindowY { get; set; }
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int X, int Y);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, UIntPtr dwExtraInfo);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, char[] lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, uint nCmdShow);
}
