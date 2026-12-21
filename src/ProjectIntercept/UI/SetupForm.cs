using System.Drawing;
using ProjectIntercept.Config;
using ProjectIntercept.Discord;
using ProjectIntercept.Watcher;
using ProjectIntercept.Supervision;

namespace ProjectIntercept.UI;

/// <summary>One-page setup: record a walk, choose whether Claude Code watches, enter the Discord bot, then launch Rocket Filler.</summary>
public sealed class SetupForm : Form
{
    readonly Settings _s;
    readonly TextBox _server = new(), _link = new(), _token = new() { UseSystemPasswordChar = true }, _guild = new(), _channel = new();
    readonly CheckBox _claude = new() { Text = "Use Claude Code as the watcher (fixes problems without you)", AutoSize = true }, _discord = new() { Text = "Enable the Discord bot", AutoSize = true };
    readonly Label _walkInfo = new() { AutoSize = true }, _claudeInfo = new() { AutoSize = true, ForeColor = Color.DimGray }, _dcInfo = new() { AutoSize = true, MaximumSize = new Size(480, 0) };
    public bool Launch { get; private set; }

    public SetupForm(Settings s)
    {
        _s = s; Text = "Project Intercept - Setup"; Size = new Size(560, 640); StartPosition = FormStartPosition.CenterScreen; Font = new Font("Segoe UI", 9.5f); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false;
        var p = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(16), AutoScroll = true };
        Controls.Add(p);
        Label H(string t) => new() { Text = t, Font = new Font(Font, FontStyle.Bold), AutoSize = true, Margin = new Padding(0, 14, 0, 4) };
        TextBox Wide(TextBox t) { t.Width = 480; return t; }
        void Row(string label, TextBox t) { p.Controls.Add(new Label { Text = label, AutoSize = true }); p.Controls.Add(Wide(t)); }

        p.Controls.Add(H("1. Your private server"));
        Row("Private server name (as shown in the game's Servers tab) - for your own server", _server);
        Row("OR a private server link (for a server you do not own)", _link);

        p.Controls.Add(H("2. Walk to the Rocket Works"));
        p.Controls.Add(new Label { Text = "Recorded once; used to get back to the building after a respawn or rejoin.", AutoSize = true });
        var rec = new Button { Text = "Record walk (F6 start / F6 stop)", Width = 260, Height = 32 }; rec.Click += (_, _) => { using var f = new RecorderForm(); f.ShowDialog(this); UpdateWalk(); };
        p.Controls.Add(rec); p.Controls.Add(_walkInfo);

        p.Controls.Add(H("3. Watcher"));
        p.Controls.Add(_claude); p.Controls.Add(_claudeInfo);

        p.Controls.Add(H("4. Discord bot"));
        p.Controls.Add(_discord);
        Row("Bot token (stored encrypted for your Windows account)", _token); Row("Server (guild) ID", _guild); Row("Channel name (e.g. rocket-status)", _channel);
        var test = new Button { Text = "Test Discord", Width = 140, Height = 30 }; test.Click += async (_, _) => await TestAsync();
        p.Controls.Add(test); p.Controls.Add(_dcInfo);

        var go = new Button { Text = "Save and launch Rocket Filler", Width = 480, Height = 40, Margin = new Padding(0, 20, 0, 0), BackColor = Color.FromArgb(46, 125, 50), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        go.Click += (_, _) => { if (Save()) { Launch = true; Close(); } };
        p.Controls.Add(go);

        _server.Text = s.PrivateServerName; _link.Text = s.PrivateServerLink; _claude.Checked = s.UseClaudeWatcher; _discord.Checked = s.Discord.Enabled; _guild.Text = s.Discord.GuildId; _channel.Text = s.Discord.ChannelName;
        _token.PlaceholderText = s.Discord.Token.Length > 0 ? "(saved - leave empty to keep)" : "paste bot token";
        var found = ClaudeWatcher.FindClaude(); _claudeInfo.Text = found != null ? "Claude Code found. It will be started in its own window when you launch." : "Claude Code not found on PATH - untick this, or install it first. Without it you get a Discord ping instead.";
        UpdateWalk();
    }

    void UpdateWalk() => _walkInfo.Text = $"Saved walks: {Directory.GetFiles(AppPaths.Walks, "walk*.json").Length}  (none = the built-in route is used)";

    async Task TestAsync()
    {
        var tok = _token.Text.Trim().Length > 0 ? _token.Text.Trim() : _s.Discord.Token; _dcInfo.Text = "checking...";
        var r = await DiscordSetup.TestAsync(tok, _guild.Text.Trim(), _channel.Text);
        _dcInfo.ForeColor = r.Ok ? Color.DarkGreen : Color.Firebrick; _dcInfo.Text = r.Message;
    }

    bool Save()
    {
        _s.PrivateServerName = _server.Text.Trim(); _s.PrivateServerLink = _link.Text.Trim();
        if (_s.PrivateServerLink.Length > 0 && Supervisor.LaunchLinkCheck(_s.PrivateServerLink) is { } bad) { MessageBox.Show(this, bad); return false; }
        if (_s.PrivateServerName.Length == 0 && _s.PrivateServerLink.Length == 0) { MessageBox.Show(this, "Enter your private server name or a private server link."); return false; } _s.UseClaudeWatcher = _claude.Checked; _s.Discord.Enabled = _discord.Checked;
        if (_s.Discord.Enabled)
        {
            if (_token.Text.Trim().Length > 0) _s.Discord.Token = _token.Text.Trim();
            _s.Discord.GuildId = _guild.Text.Trim(); _s.Discord.ChannelName = _channel.Text.Trim().TrimStart('#');
            var r = DiscordSetup.TestAsync(_s.Discord.Token, _s.Discord.GuildId, _s.Discord.ChannelName).GetAwaiter().GetResult();
            if (!r.Ok) { _dcInfo.ForeColor = Color.Firebrick; _dcInfo.Text = r.Message; return MessageBox.Show(this, r.Message + "\n\nContinue without Discord?", "Discord", MessageBoxButtons.YesNo) == DialogResult.Yes && Disable(); }
            _s.Discord.ChannelId = r.ChannelId; if (_s.Discord.OwnerId.Length == 0) _s.Discord.OwnerId = r.OwnerId ?? "";
        }
        _s.SetupDone = true; _s.Save(); return true;
    }

    bool Disable() { _s.Discord.Enabled = false; _s.SetupDone = true; _s.Save(); return true; }
}
