using System.Diagnostics;
using System.Drawing;
using ProjectIntercept.Game;
using ProjectIntercept.Native;

namespace ProjectIntercept.UI;

/// <summary>
/// Records the walk from your spawn point to the Rocket Works door: F6, wait for the beep, walk, F6 again.
/// Keys (W A S D, arrows, Space, Shift), mouse movement, right button and wheel are recorded; left clicks are not.
/// </summary>
public class RecorderForm : Form
{
    static readonly HashSet<int> Keys = new() { 'W', 'A', 'S', 'D', 0x25, 0x26, 0x27, 0x28, 0x20, 0x10 };
    readonly Label _info = new() { Dock = DockStyle.Fill, Padding = new Padding(10) };
    readonly Button _delete = new() { Text = "Delete all recordings", Dock = DockStyle.Bottom, Height = 36 };
    readonly System.Windows.Forms.Timer _t = new() { Interval = 200 };
    readonly List<WalkEvent> _ev = new(); readonly HashSet<int> _down = new(); readonly Stopwatch _sw = new();
    enum Phase { Idle, Preparing, Recording } Phase _phase; bool _f6; string _note = "";

    public RecorderForm()
    {
        Text = "Record walk"; Font = new Font("Segoe UI", 10); Size = new Size(400, 330); TopMost = true; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.Manual; Location = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea.Location;   // corner: the middle of the screen is where you drag the camera
        Controls.AddRange(new Control[] { _info, _delete });
        _delete.Click += (_, _) =>
        {
            if (MessageBox.Show(this, $"Delete all {Walk.Files().Length} recorded walks?", "Delete recordings", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            Walk.DeleteAll(); _note = "Deleted. Press F6 to record again."; Render();
        };
        _t.Tick += (_, _) => Render(); _t.Start(); Render();
        FormClosed += (_, _) => { _t.Stop(); RawInput.Unlisten(); };
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); if (!RawInput.Listen(Handle)) _note = "Windows refused raw input - recording will not work."; }

    void Render()
    {
        int n = Walk.Files().Length; _delete.Enabled = _phase == Phase.Idle && n > 0;
        _info.ForeColor = _phase == Phase.Recording ? Color.Firebrick : SystemColors.ControlText;
        _info.Text = _phase switch
        {
            Phase.Preparing => "Getting the camera ready - don't touch anything.\n\nStart walking when you hear the beep.",
            Phase.Recording => $"RECORDING  {_sw.Elapsed.TotalSeconds:N0}s\n\nWalk to the door, then press F6.\n\n{_ev.Count(e => e.vk != 0)} key/button events, {_ev.Count(e => e.dx != 0 || e.dy != 0)} mouse moves",
            _ => $"1. In your private server, reset your character so you stand at the spawn.\n2. Press F6. The camera zooms out; wait for the high beep.\n3. Walk to the Rocket Works door, turning the camera with the arrow keys or by holding the right mouse button.\n4. Press F6 where E opens Assembly Control. Two low beeps = saved.\n\nSaved: {n} of {Walk.Max}{(n >= Walk.Max ? " (the next one replaces the last)" : "")}\n{_note}"
        };
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == RawInput.WM_INPUT) foreach (var e in RawInput.Read(m.LParam)) OnRaw(e);
        base.WndProc(ref m);
    }

    void OnRaw(RawInput.Event e)
    {
        if (e.Vk == Win32.VK_F6) { if (e.Down && !_f6) { if (_phase == Phase.Idle) _ = StartAsync(); else if (_phase == Phase.Recording) Finish(); } _f6 = e.Down; return; }
        if (_phase != Phase.Recording) return;
        int t = (int)_sw.ElapsedMilliseconds;
        if (e.Absolute) _note = "This mouse reports positions, not movement (remote desktop?): turn the camera with the arrow keys instead.";
        else if (e.Dx != 0 || e.Dy != 0) _ev.Add(new(t, dx: e.Dx, dy: e.Dy));
        else if (e.Wheel != 0) _ev.Add(new(t, wheel: e.Wheel));
        else if (e.Vk == Win32.VK_RBUTTON || Keys.Contains(e.Vk))
        {
            if (!(e.Down ? _down.Add(e.Vk) : _down.Remove(e.Vk))) return;   // keyboard auto-repeat, or a release of something pressed before we started
            var c = Cursor.Position; bool r = e.Vk == Win32.VK_RBUTTON && e.Down;
            _ev.Add(new(t, e.Vk, e.Down, x: r ? c.X - Roblox.OX : 0, y: r ? c.Y - Roblox.OY : 0));
        }
    }

    async Task StartAsync()
    {
        _phase = Phase.Preparing; _note = ""; Render();
        try { await Task.Run(() => { RunControl.Init(); RunControl.Paused = false; Walk.Prepare(); }); }
        catch (Exception e) { _phase = Phase.Idle; _note = e.Message; Render(); return; }
        if (!IsDisposed) Begin();
    }

    void Begin() { _ev.Clear(); _down.Clear(); _sw.Restart(); _phase = Phase.Recording; Beep(1200, 1); Render(); }

    void Finish()
    {
        _phase = Phase.Idle; int t = (int)_sw.ElapsedMilliseconds;
        foreach (var k in _down) _ev.Add(new(t, k, false));
        bool ok = _ev.Any(e => e.vk != 0 && e.vk != Win32.VK_RBUTTON);
        if (ok) Walk.Save(_ev);
        Beep(500, 2); _note = ok ? $"Saved.\n{_note}" : "Nothing saved: no walking keys were pressed."; Render();
    }

    static void Beep(int hz, int times) => Task.Run(() => { for (int i = 0; i < times; i++) { Console.Beep(hz, 180); Thread.Sleep(60); } });
}
