using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using ProjectIntercept.Config;
using ProjectIntercept.Native;

namespace ProjectIntercept.Game;

/// <summary>
/// One recorded input at t ms: a key (vk, down), the right mouse button (vk 2, at client position x,y), a mouse move (dx,dy) or the wheel.
/// Moves are the mouse's raw counts, because Roblox locks the cursor while you turn the camera.
/// </summary>
public sealed record WalkEvent(int t = 0, int vk = 0, bool down = false, int dx = 0, int dy = 0, int wheel = 0, int x = 0, int y = 0);

/// <summary>Recorded walks (walks\walkN.json): files, the common starting camera, and replay.</summary>
public static class Walk
{
    public const int Max = 5;
    static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault };

    public static string[] Files() => Directory.GetFiles(AppPaths.Walks, "walk*.json").OrderBy(f => f).ToArray();
    public static void DeleteAll() { foreach (var f in Files()) File.Delete(f); }
    public static string Serialize(List<WalkEvent> ev) => JsonSerializer.Serialize(ev, Json);
    public static List<WalkEvent> Parse(string json) => JsonSerializer.Deserialize<List<WalkEvent>>(json);
    public static void Save(List<WalkEvent> ev) => File.WriteAllText(Path.Combine(AppPaths.Walks, $"walk{Math.Min(Files().Length + 1, Max)}.json"), Serialize(ev));

    /// <summary>Zoom fully out and tap the camera keys (wakes Roblox's rendering). Done before recording AND before replay, so both start from the same view.</summary>
    public static void Prepare()
    {
        RunControl.Touch(); Roblox.Focus();
        for (int n = 0; n < 3; n++) Input.Scroll(720, 480, -3000);
        Thread.Sleep(1500); Input.Hold(39, 60); Input.Hold(37, 60); Thread.Sleep(600);
    }

    /// <summary>Plays a walk back with its original timing. Stoppable (End / STOP); never leaves a key or button held.</summary>
    public static void Replay(string path)
    {
        var ev = Parse(File.ReadAllText(path)); RunControl.Touch(); RunControl.Act("replaying " + Path.GetFileName(path)); Roblox.Focus();
        Win32.timeBeginPeriod(1);   // 1 ms sleeps instead of ~15 ms
        try
        {
            var sw = Stopwatch.StartNew();
            foreach (var e in ev)
            {
                for (long wait; (wait = e.t - sw.ElapsedMilliseconds) > 0;) { RunControl.ThrowIfStopped(); Thread.Sleep((int)Math.Min(wait, 50)); }
                if (e.dx != 0 || e.dy != 0) Win32.mouse_event(1, e.dx, e.dy, 0, 0);
                if (e.wheel != 0) Win32.mouse_event(0x800, 0, 0, e.wheel, 0);
                if (e.vk == Win32.VK_RBUTTON) { if (e.down) Win32.SetCursorPos(e.x + Roblox.OX, e.y + Roblox.OY); Win32.mouse_event(e.down ? 8 : 16, 0, 0, 0, 0); }
                else if (e.vk != 0) Input.Raw(e.vk, e.down);
            }
        }
        finally { Win32.timeEndPeriod(1); Input.ReleaseAll(); }
        Thread.Sleep(300);
    }
}
