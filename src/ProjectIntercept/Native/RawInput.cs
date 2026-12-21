using System.Runtime.InteropServices;

namespace ProjectIntercept.Native;

/// <summary>Windows Raw Input: the mouse and keyboard events themselves, delivered to our window even while the game is in front. Read-only.</summary>
internal static class RawInput
{
    public const int WM_INPUT = 0xFF;
    [StructLayout(LayoutKind.Sequential)] struct RAWINPUTDEVICE { public ushort Page, Usage; public uint Flags; public IntPtr Target; }
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] d, uint n, uint size);
    [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h, uint cmd, byte[] data, ref uint size, uint headerSize);

    /// <summary>A key/button change (Vk, Down), a relative move, or a wheel turn. Absolute = a remote-desktop/tablet pointer that has no relative moves.</summary>
    public readonly record struct Event(int Vk, bool Down, int Dx, int Dy, int Wheel, bool Absolute);

    public static bool Listen(IntPtr window) => Register(0x100, window);        // INPUTSINK: also when not focused
    public static void Unlisten() => Register(1, IntPtr.Zero);                   // REMOVE

    static bool Register(uint flags, IntPtr w)
    {
        var d = new[] { new RAWINPUTDEVICE { Page = 1, Usage = 2, Flags = flags, Target = w }, new RAWINPUTDEVICE { Page = 1, Usage = 6, Flags = flags, Target = w } };   // mouse, keyboard
        return RegisterRawInputDevices(d, 2, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
    }

    public static List<Event> Read(IntPtr lParam)
    {
        uint header = (uint)(8 + 2 * IntPtr.Size), size = 0; GetRawInputData(lParam, 0x10000003, null, ref size, header);
        var b = new byte[size]; return size > 0 && GetRawInputData(lParam, 0x10000003, b, ref size, header) == size ? Parse(b, (int)header) : new();
    }

    /// <summary>RAWINPUT bytes to events. h = header size (24 on x64).</summary>
    public static List<Event> Parse(byte[] b, int h)
    {
        var r = new List<Event>(); int U16(int o) => BitConverter.ToUInt16(b, h + o); int type = BitConverter.ToInt32(b, 0);
        if (type == 1 && U16(6) != 255) r.Add(new(U16(6), (U16(2) & 1) == 0, 0, 0, 0, false));
        if (type != 0) return r;
        int btn = U16(4), dx = BitConverter.ToInt32(b, h + 12), dy = BitConverter.ToInt32(b, h + 16); bool abs = (U16(0) & 1) != 0;
        if (abs) r.Add(new(0, false, 0, 0, 0, true)); else if (dx != 0 || dy != 0) r.Add(new(0, false, dx, dy, 0, false));
        if ((btn & 4) != 0) r.Add(new(Win32.VK_RBUTTON, true, 0, 0, 0, false));
        if ((btn & 8) != 0) r.Add(new(Win32.VK_RBUTTON, false, 0, 0, 0, false));
        if ((btn & 0x400) != 0) r.Add(new(0, false, 0, 0, BitConverter.ToInt16(b, h + 6), false));
        return r;
    }
}
