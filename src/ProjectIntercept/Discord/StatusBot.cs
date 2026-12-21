using System.Text;
using ProjectIntercept.Config;
using ProjectIntercept.Game;
using ProjectIntercept.Watcher;
using ProjectIntercept.Supervision;

namespace ProjectIntercept.Discord;

/// <summary>Live status embed: edits ONE message every 30 s, and posts a new message (with a ping) only when a human is needed, once per episode.</summary>
public sealed class StatusBot
{
    readonly Settings _s; readonly FillHost _fill; readonly DateTime _botStart = DateTime.Now;
    string _msgId; DateTime? _redSince; bool _pinged; DateTime? _netDown; string _outage;
    string MsgFile => Path.Combine(AppPaths.Data, "discord.msg");

    public StatusBot(Settings s, FillHost fill) { _s = s; _fill = fill; }

    public static string Dur(double s)
    {
        if (s <= 0) return "ok"; var t = TimeSpan.FromSeconds(s);
        return t.TotalHours >= 1 ? $"{(int)Math.Floor(t.TotalHours)}h{t.Minutes:00}m" : $"{t.Minutes}m{t.Seconds:00}s";
    }
    static string Ago(DateTime? dt)
    {
        if (dt == null) return "never"; var s = (DateTime.Now - dt.Value).TotalSeconds;
        return s < 90 ? $"{(int)s}s ago" : s < 5400 ? $"{(int)(s / 60)}m ago" : $"{Math.Round(s / 3600, 1)}h ago";
    }

    public async Task RunAsync(CancellationToken ct)
    {
        var d = _s.Discord; using var api = new DiscordApi(d.Token); var chan = $"channels/{d.ChannelId}/messages";
        _msgId = File.Exists(MsgFile) ? File.ReadAllText(MsgFile).Trim() : null;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                bool online = await Task.Run(Supervisor.Online, ct);
                if (!online)
                {
                    if (_netDown == null) { _netDown = DateTime.Now; Log.Event("E-NET-DOWN internet lost"); }
                    await Task.Delay(10_000, ct); continue;   // cannot reach Discord: wait, then report the outage
                }
                if (_netDown != null) { _outage = $"internet was down {_netDown:HH:mm:ss} -> {DateTime.Now:HH:mm:ss} ({Dur((DateTime.Now - _netDown.Value).TotalSeconds)})"; AppState.LastOutage = _outage; Log.Event("back online: " + _outage); _netDown = null; }
                var (embed, human, note, why) = BuildEmbed();
                var body = new { embeds = new[] { embed } };
                if (_msgId != null) { try { await api.SendAsync(HttpMethod.Patch, $"{chan}/{_msgId}", body, ct); } catch { _msgId = null; } }
                if (_msgId == null) { var m = await api.SendAsync(HttpMethod.Post, chan, body, ct); _msgId = m?["id"]?.ToString(); File.WriteAllText(MsgFile, _msgId ?? ""); }
                if (human && !_pinged && d.OwnerId.Length > 0)
                {
                    await api.SendAsync(HttpMethod.Post, chan, new { content = $"<@{d.OwnerId}> Project Intercept needs human interaction: {(note ?? why)}", allowed_mentions = new { users = new[] { d.OwnerId } } }, ct);
                    _pinged = true;
                }
                if (!human) _pinged = false;
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e) { Log.Event("discord status: " + e.Message); }
            try { await Task.Delay(30_000, ct); } catch (OperationCanceledException) { return; }
        }
    }

    (object embed, bool human, string note, string why) BuildEmbed()
    {
        var st = FillStatus.Current; var age = (DateTime.Now - st.Updated).TotalSeconds; bool paused = RunControl.Paused;
        var rb = Roblox.Proc(); var hb = AppState.Heartbeat; bool supOk = hb != default && (DateTime.Now - hb).TotalSeconds < 90;
        var (dcLine, dcUtc) = Roblox.LastDisconnect(); DateTime? disc = dcUtc != null && _fill.Alive && dcUtc.Value.ToLocalTime() > _fill.StartedAt ? dcUtc.Value.ToLocalTime() : null;
        string code = null, why = null;
        if (rb == null) { code = "E-ROBLOX-GONE"; why = "Roblox is not running"; }
        else if (disc != null) { code = "E-DISCONNECT"; why = $"Roblox disconnected at {disc:HH:mm:ss}"; }
        else if (!_fill.Alive && !paused) { code = "E-FILL-DEAD"; why = "fill is not running"; }
        else if (age > 240 && !paused) { code = "E-STALL"; why = $"no progress for {(int)(age / 60)} min"; }
        string claudeLine; string warn = null;
        if (!_s.UseClaudeWatcher) claudeLine = "off - Discord ping only";
        else if (ClaudeWatcher.IsConnected()) claudeLine = ":green_circle: connected";
        else { claudeLine = ":yellow_circle: **not running** (start it from Setup)"; warn = "W-NO-CLAUDE: Claude Code watcher is not running"; }
        if (!supOk) warn = "W-NO-SUPERVISOR: nothing is watching for disconnects";
        if (code != null) _redSince ??= DateTime.Now; else _redSince = null;
        var note = AppState.NeedsHuman; var recov = AppState.RecoveryText;
        bool human = note != null || (_redSince != null && (DateTime.Now - _redSince.Value).TotalMinutes >= 10) || (code != null && !supOk);
        int color = code != null ? 15158332 : paused ? 16098851 : warn != null ? 16776960 : 3066993;
        var status = code != null ? $":red_circle: **{code}** - {why}" : paused ? ":orange_circle: **PAUSED** (by you - fill is idle)" : warn != null ? $":yellow_circle: **{warn}**" : ":green_circle: **OK** - running";

        double totEta = 0; var lines = new List<string>();
        foreach (var i in st.Items.OrderBy(x => Catalog.Current.Items.FindIndex(c => c.Key == x.Key)))
        {
            if (i.Have == null) { lines.Add($"{i.Key,-10}{"--",5}/{i.Goal,-6}"); continue; }
            double eta = Math.Max(0, i.Goal - i.Have.Value) * i.Sec / 2; totEta += eta; int pct = (int)(100.0 * Math.Min(i.Have.Value, i.Goal) / Math.Max(1, i.Goal));
            lines.Add($"{i.Key,-10}{i.Have,6}/{i.Goal,-6}{pct,4}% {(i.Queued > 0 ? "+" + i.Queued : ""),-4} {Dur(eta)}");
        }
        var fillLog = Log.FillTail(400); int si = Array.FindLastIndex(fillLog, l => l.Contains("START goal")); if (si >= 0) fillLog = fillLog[si..];
        var idleDone = fillLog.LastOrDefault(l => l.Contains("HEALTH [anti-idle done")); DateTime? idleT = null;
        if (idleDone != null && DateTime.TryParse(idleDone[..8], out var it)) idleT = it;
        var fatal = fillLog.LastOrDefault(l => l.Contains("FATAL")); var errs = new List<string>(); if (fatal != null) errs.Add(fatal.Length > 140 ? fatal[..140] : fatal);
        var recent = string.Join("\n", Log.FillTail(5).Select(l => l.Length > 110 ? l[..110] : l));
        var rbTxt = rb == null ? "**not running**" : $"running, responding={rb.Responding}" + (disc != null ? $", **DISCONNECTED {disc:HH:mm}**" : ", in game (no disconnect logged)");
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds(); var updU = new DateTimeOffset(st.Updated).ToUnixTimeSeconds();
        object F(string n, string v, bool inline) => new { name = n, value = string.IsNullOrWhiteSpace(v) ? "-" : v, inline };
        var fields = new List<object>
        {
            F("Status", status, false), F("Needs human", note != null || human ? $":rotating_light: **YES** {note}" : "no", true), F("Recovery", recov, true),
            F("Fill", (_fill.Alive ? $"running since {_fill.StartedAt:HH:mm}" : "**stopped**") + $"\n{st.Phase}\ncycle {st.Cycle}", true),
            F("Supervisor", supOk ? $":green_circle: alive (heartbeat {Ago(hb)})" : $":red_circle: **NOT RUNNING** (last heartbeat {Ago(hb == default ? null : hb)})", true),
            F("Claude watcher", claudeLine, true), F("Roblox", rbTxt, true),
            F("Internet", _outage != null ? $":green_circle: online\nlast outage: {_outage}" : ":green_circle: online", true),
            F("Doing now", RunControl.Action, false),
            F("Anti-idle (10 min)", idleT != null ? $"last {idleT:HH:mm:ss}, next ~{idleT.Value.AddMinutes(10):HH:mm}" : "none yet this run", true),
            F("ETA all", "~" + Dur(totEta), true), F("Last progress", $"<t:{updU}:R>", true),
            F("Last errors", errs.Count > 0 ? string.Join("\n", errs) : "none", false), F("Recent log", "```\n" + recent + "\n```", false),
            F("Bot", $"up {Ago(_botStart).Replace(" ago", "")}, refreshed <t:{now}:R>", false),
        };
        var embed = new { title = "Project Intercept - Rocket Works fill", color, description = "```\nITEM        HAVE/GOAL    %  Q   ETA\n" + string.Join("\n", lines) + "\n```", fields, timestamp = DateTime.UtcNow.ToString("o") };
        return (embed, human, note, why ?? warn);
    }
}
