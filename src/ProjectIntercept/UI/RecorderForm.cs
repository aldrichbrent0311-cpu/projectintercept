using System.Drawing;
using System.Text.Json;
using ProjectIntercept.Config;
using ProjectIntercept.Native;
using ProjectIntercept.Supervision;

namespace ProjectIntercept.UI;

/// <summary>
/// Records the walk from your spawn point to the Rocket Works door: press F6, walk (W A S D, arrows, Space, Shift), press F6 again.
/// Saved as walks\walkN.json; the supervisor replays them after a respawn. Record from a few different spawn points (up to 5).
/// </summary>
public sealed class RecorderForm : Form
{
    static readonly int[] Keys = { 0x57, 0x41, 0x53, 0x44, 0x25, 0x26, 0x27, 0x28, 0x20, 0xA0, 0x10 };
    readonly Label _info = new() { Dock = DockStyle.Fill, Padding = new Padding(10), Font = new Font("Segoe UI", 10) };
    readonly System.Windows.Forms.Timer _t = new() { Interval = 15 };
    readonly List<Supervisor.WalkEvent> _ev = new(); readonly HashSet<int> _down = new();
    bool _rec, _f6; System.Diagnostics.Stopwatch _sw;
    public int Saved { get; private set; }

    public RecorderForm()
    {
        Text = "Record walk to the Rocket Works"; Size = new Size(460, 220); StartPosition = FormStartPosition.CenterScreen; TopMost = true;
        Controls.Add(_info); Saved = Directory.GetFiles(AppPaths.Walks, "walk*.json").Length; Show_();
        _t.Tick += (_, _) => Tick(); _t.Start(); FormClosed += (_, _) => _t.Stop();
    }

    void Show_() => _info.Text = _rec ? $"RECORDING...  walk to the door, then press F6 to stop.\n\n{_ev.Count} key events" :
        $"1. Join your private server and respawn at your spawn point.\n2. Press F6, walk to the Rocket Works door (stand where E opens Assembly Control), press F6 again.\n3. Repeat from other spawn points if you have several (max 5).\n\nSaved walks: {Saved}";

    void Tick()
    {
        bool f6 = (Win32.GetAsyncKeyState(0x75) & 0x8000) != 0;
        if (f6 && !_f6) { if (!_rec) { _ev.Clear(); _down.Clear(); _sw = System.Diagnostics.Stopwatch.StartNew(); _rec = true; } else Finish(); }
        _f6 = f6;
        if (_rec) foreach (var k in Keys)
        {
            bool d = (Win32.GetAsyncKeyState(k) & 0x8000) != 0;
            if (d && _down.Add(k)) _ev.Add(new((int)_sw.ElapsedMilliseconds, k, true)); else if (!d && _down.Remove(k)) _ev.Add(new((int)_sw.ElapsedMilliseconds, k, false));
        }
        Show_();
    }

    void Finish()
    {
        _rec = false; foreach (var k in _down) _ev.Add(new((int)_sw.ElapsedMilliseconds, k, false)); _down.Clear();
        if (_ev.Count == 0) return;
        var n = Math.Min(Directory.GetFiles(AppPaths.Walks, "walk*.json").Length + 1, 5);
        File.WriteAllText(Path.Combine(AppPaths.Walks, $"walk{n}.json"), JsonSerializer.Serialize(_ev)); Saved = Directory.GetFiles(AppPaths.Walks, "walk*.json").Length;
    }
}
