using System.Diagnostics;
using System.Drawing;
using ProjectIntercept.App;
using ProjectIntercept.Config;
using ProjectIntercept.Game;

namespace ProjectIntercept.UI;

/// <summary>The app window (taskbar entry). Start = checklist + START/STOP, Targets, Settings, Log. Closing it ends everything.</summary>
public class MainForm : Form
{
    readonly Settings _s; readonly Engine _engine = new(); StatusForm _strip; bool _wasRunning, _checking;
    readonly TabControl _tabs = new() { Dock = DockStyle.Fill, Padding = new Point(14, 6) };
    readonly ListView _list = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable, ShowItemToolTips = true, BorderStyle = BorderStyle.None };
    readonly Label _state = new() { Dock = DockStyle.Top, Height = 44, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 12, FontStyle.Bold) };
    readonly Button _start = Btn("START", Color.FromArgb(46, 125, 50)), _pause = Btn("Pause (F7)"), _recheck = Btn("Check again"), _update = Btn("Get update", Color.FromArgb(21, 101, 192));
    readonly DataGridView _grid = new() { Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.None };
    readonly TextBox _log = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 9), BackColor = SystemColors.Window };
    readonly TextBox _server = new(), _link = new(), _token = new() { UseSystemPasswordChar = true }, _guild = new(), _channel = new();
    readonly CheckBox _claude = new() { Text = "Use Claude Code as the watcher (it steps in when the app gets stuck)", AutoSize = true }, _discord = new() { Text = "Enable the Discord bot", AutoSize = true };
    readonly Label _walks = new() { AutoSize = true, ForeColor = Color.DimGray };
    readonly FlowLayoutPanel _settings = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(14) };

    static Button Btn(string t, Color? c = null)
    {
        var b = new Button { Text = t, AutoSize = true, MinimumSize = new Size(120, 40), Margin = new Padding(0, 0, 10, 0) };
        if (c is { } x) { b.BackColor = x; b.ForeColor = Color.White; b.FlatStyle = FlatStyle.Flat; }
        return b;
    }

    public MainForm(Settings s)
    {
        _s = s; Text = $"Project Intercept v{Updater.Current}"; Font = new Font("Segoe UI", 9.5f); ClientSize = new Size(680, 560); MinimumSize = new Size(560, 460); StartPosition = FormStartPosition.CenterScreen;
        if (Environment.ProcessPath is { } exe) Icon = Icon.ExtractAssociatedIcon(exe);
        BuildStart(); BuildTargets(); BuildSettings(); AddTab("Log").Controls.Add(_log); Controls.Add(_tabs);
        _tabs.SelectedIndexChanged += async (_, _) => { SaveSettings(); if (_tabs.SelectedIndex == 0 && !_engine.Running) await CheckAsync(); if (_tabs.SelectedIndex == 1) LoadTargets(); };
        var t = new System.Windows.Forms.Timer { Interval = 500 }; t.Tick += (_, _) => Tick(); t.Start();
        Shown += async (_, _) => await CheckAsync();
        FormClosing += (_, _) => { _grid.EndEdit(); SaveSettings(); _engine.Kill(); };
    }

    TabPage AddTab(string name) { var p = new TabPage(name) { Padding = new Padding(10), BackColor = SystemColors.Window }; _tabs.TabPages.Add(p); return p; }

    // ------------------------------------------------------------------ Start
    void BuildStart()
    {
        var p = AddTab("Start"); _list.Columns.Add("", 34); _list.Columns.Add("Check", 170); _list.Columns.Add("Result", 420);
        _list.Resize += (_, _) => _list.Columns[2].Width = Math.Max(200, _list.ClientSize.Width - 206);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 52, Padding = new Padding(0, 8, 0, 0) }; _update.Visible = false;
        bar.Controls.AddRange(new Control[] { _start, _pause, _recheck, _update });
        var safe = new Label { Dock = DockStyle.Bottom, Height = 24, ForeColor = Color.DimGray, Text = "Mouse/keys + screenshot OCR only. No injection, no game memory, no game files. Hold End to stop." };
        p.Controls.AddRange(new Control[] { _list, safe, bar, _state });
        _start.Click += async (_, _) => { if (_engine.Running) _engine.Stop(); else await StartAsync(); };
        _pause.Click += (_, _) => RunControl.Paused = !RunControl.Paused;
        _recheck.Click += async (_, _) => await CheckAsync();
        _update.Click += (_, _) => Process.Start(new ProcessStartInfo(Updater.ReleasePage) { UseShellExecute = true });
    }

    /// <summary>Runs the checklist and shows it. True when nothing blocks the start.</summary>
    async Task<bool> CheckAsync()
    {
        if (_checking) return false;
        _checking = true; _state.Text = "Checking..."; _state.ForeColor = Color.DimGray;
        try
        {
            SaveSettings(); var res = await Preflight.RunAsync(_s);
            _list.BeginUpdate(); _list.Items.Clear();
            foreach (var c in res)
                _list.Items.Add(new ListViewItem(new[] { c.Level == Level.Ok ? "✔" : c.Level == Level.Warn ? "!" : "✖", c.Name, c.Detail })
                { ToolTipText = c.Detail, ForeColor = c.Level == Level.Ok ? Color.DarkGreen : c.Level == Level.Warn ? Color.FromArgb(160, 95, 0) : Color.Firebrick });
            _list.EndUpdate(); _update.Visible = res.Any(c => c.Name == "Updates" && c.Detail.Contains("available"));
            int bad = res.Count(c => c.Level == Level.Fail);
            _state.Text = bad == 0 ? "Ready to start" : $"{bad} thing{(bad == 1 ? "" : "s")} to fix before starting"; _state.ForeColor = bad == 0 ? Color.DarkGreen : Color.Firebrick;
            return bad == 0;
        }
        catch (Exception e) { _state.Text = "Check failed: " + e.Message; _state.ForeColor = Color.Firebrick; return false; }
        finally { _checking = false; }
    }

    async Task StartAsync()
    {
        if (!await CheckAsync() || _engine.Running) return;
        WindowState = FormWindowState.Minimized;   // stays in the taskbar, out of the way of the screenshots
        _strip = new StatusForm(_engine.Stop, Close); _strip.Show(); _engine.Start(_s); _wasRunning = true;
    }

    void Tick()
    {
        bool run = _engine.Running, stopping = _engine.Stopping;
        if (_wasRunning && !run) { _wasRunning = false; _strip?.Close(); _strip = null; WindowState = FormWindowState.Normal; _state.Text = "Stopped"; _state.ForeColor = Color.DimGray; }
        _start.Text = stopping ? "Stopping..." : run ? "STOP" : "START"; _start.BackColor = run ? Color.Firebrick : Color.FromArgb(46, 125, 50); _start.Enabled = !stopping && !_checking;
        _pause.Enabled = run && !stopping; _pause.Text = RunControl.Paused ? "Resume (F7)" : "Pause (F7)"; _recheck.Enabled = !run && !_checking; _settings.Enabled = !run;
        if (run) { _state.ForeColor = AppState.NeedsHuman != null ? Color.Firebrick : Color.DarkGreen; _state.Text = AppState.NeedsHuman != null ? "Needs you: " + AppState.NeedsHuman : RunControl.Paused ? "Paused" : "Running: " + FillStatus.Current.Phase; }
        if (_tabs.SelectedIndex == 3) { var x = string.Join("\r\n", Log.EventTail(40).Concat(new[] { "", "--- fill ---" }).Concat(Log.FillTail(200))); if (x != _log.Text) { _log.Text = x; _log.SelectionStart = x.Length; _log.ScrollToCaret(); } }
    }

    // ------------------------------------------------------------------ Targets
    void BuildTargets()
    {
        var p = AddTab("Targets");
        p.Controls.Add(_grid); p.Controls.Add(new Label { Dock = DockStyle.Top, Height = 30, Text = "Total you want to HAVE (not how many more). 0 = don't build. Saved as you type, also while running." });
        foreach (var (n, h, w) in new[] { ("cat", "Category", 90), ("item", "Item", 170), ("price", "Price", 80), ("total", "Total wanted", 90) }) _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = n, HeaderText = h, FillWeight = w, ReadOnly = n != "total", SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.CellValidating += (_, e) => { if (e.ColumnIndex == 3 && !Total(e.FormattedValue, out int _)) { e.Cancel = true; _grid.Rows[e.RowIndex].ErrorText = "whole number, 0 to 1000000"; System.Media.SystemSounds.Beep.Play(); } };
        _grid.CellEndEdit += (_, e) => { var r = _grid.Rows[e.RowIndex]; r.ErrorText = ""; if (Total(r.Cells[3].Value, out var n)) GoalList.Set((string)r.Tag, n); };
        LoadTargets();
    }

    static bool Total(object v, out int n) { var t = v?.ToString().Trim() ?? ""; n = 0; return t.Length == 0 || (int.TryParse(t, out n) && n is >= 0 and <= 1_000_000); }

    void LoadTargets()
    {
        var g = GoalList.Read(Catalog.Current.Has) ?? new(); _grid.Rows.Clear();
        foreach (var i in Catalog.Current.Items) { g.TryGetValue(i.Key, out var n); _grid.Rows[_grid.Rows.Add(i.Pill == null ? i.Group : $"{i.Group} ({i.Pill})", i.Name, $"${i.Price:N0}", n)].Tag = i.Key; }
    }

    // ------------------------------------------------------------------ Settings
    void BuildSettings()
    {
        AddTab("Settings").Controls.Add(_settings); var c = _settings.Controls;
        void H(string t) => c.Add(new Label { Text = t, Font = new Font(Font, FontStyle.Bold), AutoSize = true, Margin = new Padding(3, 14, 3, 4) });
        void Row(string label, TextBox t) { t.Width = 540; c.Add(new Label { Text = label, AutoSize = true }); c.Add(t); }
        H("Private server"); Row("Your own server: its name in the Servers tab", _server); Row("Or a private server link (for a server you don't own)", _link);
        H("Walk to the Rocket Works"); var rec = Btn("Record walk"); rec.Click += (_, _) => { using var f = new RecorderForm(); f.ShowDialog(this); ShowWalks(); }; c.Add(rec); c.Add(_walks);
        H("Watcher"); c.Add(_claude);
        H("Discord"); c.Add(_discord); Row("Bot token (stored encrypted for your Windows account)", _token); Row("Server ID", _guild); Row("Channel name", _channel);
        _server.Text = _s.PrivateServerName; _link.Text = _s.PrivateServerLink; _claude.Checked = _s.UseClaudeWatcher; _discord.Checked = _s.Discord.Enabled; _guild.Text = _s.Discord.GuildId; _channel.Text = _s.Discord.ChannelName;
        ShowWalks(); TokenHint();
    }

    void ShowWalks() => _walks.Text = $"{Directory.GetFiles(AppPaths.Walks, "walk*.json").Length} recorded. Used to get back after a respawn or rejoin.";
    void TokenHint() => _token.PlaceholderText = _s.Discord.Token.Length > 0 ? "(saved - leave empty to keep)" : "paste bot token";

    /// <summary>Settings save themselves (tab change, check, start, close); the checklist on Start says what is wrong with them.</summary>
    void SaveSettings()
    {
        if (_engine.Running) return;
        _s.PrivateServerName = _server.Text.Trim(); _s.PrivateServerLink = _link.Text.Trim(); _s.UseClaudeWatcher = _claude.Checked;
        var d = _s.Discord; d.Enabled = _discord.Checked; d.GuildId = _guild.Text.Trim(); d.ChannelName = _channel.Text.Trim().TrimStart('#');
        if (_token.Text.Trim() is { Length: > 0 } t) { d.Token = t; d.OwnerId = ""; _token.Clear(); TokenHint(); }   // another bot: look its owner up again
        _s.Save();
    }
}
