using System.Drawing;
using System.Runtime.InteropServices;
using ProjectIntercept.Game;
using ProjectIntercept.Vision;

namespace ProjectIntercept.UI;

/// <summary>Small always-on-top strip on the left of the screen: what the macro is doing, PAUSE / RESTART / STOP / CLOSE, and what it does NOT do.</summary>
public sealed class StatusForm : Form, IOverlay
{
    readonly Label _action = new() { ForeColor = Color.White, AutoSize = false, Dock = DockStyle.Top, Height = 74, Padding = new Padding(6) };
    readonly Label _sub = new() { ForeColor = Color.Silver, AutoSize = false, Dock = DockStyle.Top, Height = 62, Padding = new Padding(6, 0, 6, 0) };
    readonly Button _pause = new() { Text = "PAUSE (F7)", Dock = DockStyle.Top, Height = 34, FlatStyle = FlatStyle.Flat, ForeColor = Color.White, BackColor = Color.FromArgb(60, 60, 60) };
    readonly Button _restart = new() { Text = "RESTART", Dock = DockStyle.Top, Height = 34, FlatStyle = FlatStyle.Flat, ForeColor = Color.White, BackColor = Color.FromArgb(60, 60, 60) };
    readonly Button _stop = new() { Text = "STOP", Dock = DockStyle.Top, Height = 34, FlatStyle = FlatStyle.Flat, ForeColor = Color.White, BackColor = Color.Firebrick };
    readonly Button _quit = new() { Text = "CLOSE APP", Dock = DockStyle.Top, Height = 34, FlatStyle = FlatStyle.Flat, ForeColor = Color.White, BackColor = Color.FromArgb(60, 60, 60) };
    readonly Label _safe = new() { ForeColor = Color.FromArgb(120, 200, 120), AutoSize = false, Dock = DockStyle.Fill, Padding = new Padding(6), Text = "SAFE: mouse/keys + screenshot OCR only. No injection, no game memory, no game files." };

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x08000000 | 0x80; return c; } }   // NOACTIVATE + TOOLWINDOW: clicking it never steals Roblox focus

    public StatusForm(Action stop, Action quit)
    {
        FormBorderStyle = FormBorderStyle.None; TopMost = true; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; BackColor = Color.FromArgb(24, 24, 28);
        var wa = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea; Size = new Size(210, 350); Location = new Point(wa.Left + 4, wa.Top + 80);
        Controls.AddRange(new Control[] { _safe, _quit, _stop, _restart, _pause, _sub, _action });
        _pause.Click += (_, _) => RunControl.Paused = !RunControl.Paused;
        _restart.Click += (_, _) => RunControl.RestartRequested = true;
        var t = new System.Windows.Forms.Timer { Interval = 500 }; t.Tick += (_, _) => Tick(); t.Start();
        _stop.Click += (_, _) => stop(); _quit.Click += (_, _) => quit();
        FormClosed += (_, _) => { t.Dispose(); Display.Overlay = null; };
        Display.Overlay = this;
    }

    void Tick()
    {
        var s = FillStatus.Current; bool p = RunControl.Paused;
        _pause.Text = p ? "RESUME (F7)" : "PAUSE (F7)"; _pause.BackColor = p ? Color.DarkOrange : Color.FromArgb(60, 60, 60);
        _action.Text = (p ? "PAUSED\n" : "") + RunControl.Action;
        _sub.Text = $"{s.Phase}\ncycle {s.Cycle}   {AppState.RecoveryText}" + (AppState.NeedsHuman != null ? "\nNEEDS HUMAN" : "");
    }

    Rectangle? IOverlay.Bounds => Visible ? base.Bounds : null;
    public void SetHidden(bool hidden) { if (InvokeRequired) { Invoke(() => SetHidden(hidden)); return; } Opacity = hidden ? 0 : 1; }
}
