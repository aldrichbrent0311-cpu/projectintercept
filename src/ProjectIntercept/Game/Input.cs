using ProjectIntercept.Native;

namespace ProjectIntercept.Game;

/// <summary>OS-level mouse and keyboard input only (SendInput-style events). Coordinates are Roblox client coordinates. Nothing here touches the game process.</summary>
public static class Input
{
    /// <summary>Roblox ignores a click unless the pointer moved a hair first, hence the 1px jiggle.</summary>
    public static void MoveTo(int x, int y)
    {
        RunControl.RememberPos(x, y);
        Win32.SetCursorPos(x + Roblox.OX, y + Roblox.OY); Thread.Sleep(50);
        Win32.mouse_event(1, 1, 0, 0, 0); Thread.Sleep(30); Win32.mouse_event(1, -1, 0, 0, 0); Thread.Sleep(80);
    }

    public static void Click(int x, int y)
    {
        RunControl.StopCheck(); RunControl.Act($"CLICK at ({x},{y})"); Roblox.Focus(); MoveTo(x, y);
        Win32.mouse_event(2, 0, 0, 0, 0); Thread.Sleep(50); Win32.mouse_event(4, 0, 0, 0, 0); Thread.Sleep(350);
    }

    public static void BurstClick(int x, int y, int n, int gapMs = 90)
    {
        RunControl.Act($"MOUSE: move to ({x},{y}), then click x{n}"); Roblox.Focus(); MoveTo(x, y);
        for (int i = 0; i < n; i++) { RunControl.StopCheck(); Win32.mouse_event(2, 0, 0, 0, 0); Thread.Sleep(25); Win32.mouse_event(4, 0, 0, 0, 0); Thread.Sleep(gapMs); }
    }

    public static void Scroll(int x, int y, int delta)
    {
        RunControl.StopCheck(); RunControl.Act($"MOUSE: scroll {delta} at ({x},{y})"); Roblox.Focus(); MoveTo(x, y);
        Win32.mouse_event(0x800, 0, 0, delta, 0); Thread.Sleep(600);
    }

    static byte VkOf(string k) => k.ToUpperInvariant() switch
    {
        "SPACE" => 0x20, "ESC" => 0x1B, "TAB" => 0x09, "ENTER" => 0x0D, "F11" => 0x7A, "/" => 0xBF,
        var s when s.Length == 1 => (byte)s[0],
        _ => throw new ArgumentException("unknown key " + k)
    };

    public static void Press(string key)
    {
        RunControl.StopCheck(); RunControl.Act($"KEY: press {key}"); Roblox.Focus();
        var vk = VkOf(key); var sc = (byte)Win32.MapVirtualKey(vk, 0);
        Win32.keybd_event(vk, sc, 8, 0); Thread.Sleep(80); Win32.keybd_event(vk, sc, 10, 0); Thread.Sleep(800);   // 8 = scancode, 2 = key up
    }

    /// <summary>Holds a key for <paramref name="ms"/> (walking, camera turn). Arrow keys (VK 37-40) need the extended flag.</summary>
    public static void Hold(int vk, int ms)
    {
        RunControl.Touch(); Roblox.Focus();
        int ext = vk is >= 37 and <= 40 ? 1 : 0; var sc = (byte)Win32.MapVirtualKey((uint)vk, 0);
        Win32.keybd_event((byte)vk, sc, 8 | ext, 0); Thread.Sleep(ms); Win32.keybd_event((byte)vk, sc, 10 | ext, 0); Thread.Sleep(150);
    }

    public static void Hold(char key, int ms) => Hold((int)char.ToUpperInvariant(key), ms);

    /// <summary>Raw key event used when replaying a recorded walk.</summary>
    public static void Raw(int vk, bool down)
    {
        int ext = vk is >= 37 and <= 40 ? 1 : 0;
        Win32.keybd_event((byte)vk, (byte)Win32.MapVirtualKey((uint)vk, 0), 8 | ext | (down ? 0 : 2), 0);
    }

    /// <summary>Stopping mid-walk or mid-click must not leave a key or the mouse button held down.</summary>
    public static void ReleaseAll()
    {
        foreach (var vk in new[] { 'W', 'A', 'S', 'D', 0x20, 0x10, 0xA0, 37, 38, 39, 40 }) if (Win32.IsDown(vk)) Raw(vk, false);
        if (Win32.IsDown(1)) Win32.mouse_event(4, 0, 0, 0, 0);
        if (Win32.IsDown(Win32.VK_RBUTTON)) Win32.mouse_event(16, 0, 0, 0, 0);
    }
}
