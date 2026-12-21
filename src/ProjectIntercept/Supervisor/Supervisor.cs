using System.Net.NetworkInformation;
using System.Text.Json;
using System.Text.RegularExpressions;
using ProjectIntercept.Config;
using ProjectIntercept.Game;
using ProjectIntercept.Vision;

namespace ProjectIntercept.Supervision;

/// <summary>
/// Keeps the fill alive with no human: on a disconnect, a dead fill or a stall it rejoins your private server, walks to the Rocket Works,
/// opens Assembly Control and restarts the filler. Respects Pause (F7) and Abort (End). If it cannot recover it asks a human (needs_human.txt + Discord ping).
/// </summary>
public sealed class Supervisor
{
    readonly FillHost _fill; readonly Settings _s; DateTime _t0 = DateTime.UtcNow;

    public Supervisor(FillHost fill, Settings settings) { _fill = fill; _s = settings; }

    void Rec(string m) { AppState.RecoveryText = m; Log.Event(m); }
    static void Beat() { AppState.Heartbeat = DateTime.Now; try { File.WriteAllText(AppPaths.Heartbeat, DateTime.Now.ToString("o")); } catch { } }

    // ------------------------------------------------------------------ helpers
    public static bool Online()
    {
        foreach (var host in new[] { "1.1.1.1", "8.8.8.8" })   // two targets x2: one dropped ping is not an outage
            for (int i = 0; i < 2; i++) { try { using var p = new Ping(); if (p.Send(host, 1500).Status == IPStatus.Success) return true; } catch { } }
        return false;
    }

    static List<OcrWord> Scr() { RunControl.Touch(); Roblox.Focus(); return Display.Read(0, 0, Roblox.CW, Roblox.CH, 2); }
    static void Click(OcrWord w) { RunControl.Touch(); Input.Click((int)w.X, (int)w.Y); }
    static bool Rx(string t, string rx) => Regex.IsMatch(t, rx, RegexOptions.IgnoreCase);

    public static string State(IEnumerable<OcrWord> words)
    {
        var t = Display.Text(words);
        if (Rx(t, @"ASSEMBLY\s*CONTROL")) return "menu";
        if (Rx(t, @"Disconnected|Reconnect|Error Code|lost connection|Connection Error")) return "dialog";
        if (Rx(t, @"Your private servers|Other Servers")) return "servers";
        if (Rx(t, @"COMMAND CONSOLE|OVERVIEW")) return "console";
        if ((Rx(t, "FEEDBACK") && Rx(t, "SETTINGS")) || (Rx(t, "MISSIONS") && Rx(t, @"BATTERIES|WAR\s*ROOM"))) return "game";
        if (Rx(t, @"Voice Chat|Server Size|Subgenre|Developer|Social Media|People Also Join|Top Songs|Servers") && Rx(t, "Home") && Rx(t, "Charts")) return "gamepage";   // the page can be scrolled anywhere
        return "unknown";
    }

    // ------------------------------------------------------------------ walking to the Rocket Works
    /// <summary>Replays the key presses recorded in Settings with their original timing.</summary>
    static void ReplayWalk(string path)
    {
        var ev = JsonSerializer.Deserialize<List<WalkEvent>>(File.ReadAllText(path)); RunControl.Touch(); Roblox.Focus();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        foreach (var e in ev) { var wait = e.t - sw.ElapsedMilliseconds; if (wait > 0) Thread.Sleep((int)wait); Input.Raw(e.vk, e.down); }
        Thread.Sleep(300);
    }
    public sealed record WalkEvent(int t, int vk, bool down);

    /// <summary>
    /// From the spawn point: zoom out, turn ~150 degrees, left, forward, right. Verified by hand 4/4 (a short key tap first wakes the render/input;
    /// without it the turn sometimes does not happen). Later tries use your recorded walks. ponytail: fixed timings, re-record in Settings if the map moves.
    /// </summary>
    static void WalkToBuilding(int i)
    {
        RunControl.Touch(); Roblox.Focus();
        for (int n = 0; n < 3; n++) Input.Scroll(720, 480, -3000);
        Thread.Sleep(1500); Input.Hold(39, 60); Input.Hold(37, 60); Thread.Sleep(600);
        var walks = Directory.GetFiles(AppPaths.Walks, "walk*.json").OrderBy(f => f).ToArray();
        if (i == 0 || walks.Length == 0) { Input.Hold(39, 1650); Input.Hold('A', 700); Input.Hold('W', 1000); Input.Hold('D', 450); return; }
        ReplayWalk(walks[(i - 1) % walks.Length]);
    }

    static bool TryOpen() { Input.Press("E"); Thread.Sleep(1200); return Rx(Display.Text(Scr()), @"ASSEMBLY\s*CONTROL"); }

    static bool ReachBuilding()
    {
        int nw = Directory.GetFiles(AppPaths.Walks, "walk*.json").Length, max = nw > 0 ? 2 * nw : 3;
        for (int t = 1; t <= max; t++)
        {
            AppState.RecoveryText = $"Recovering: walking to Rocket Works (try {t}/{max})"; Log.Event(AppState.RecoveryText);
            WalkToBuilding(t % 2 == 1 ? 0 : t / 2);   // odd tries: the verified route (after a respawn); even tries: your recorded walks in turn
            if (TryOpen()) return true;
            foreach (var (k, ms) in new[] { ('D', 400), ('A', 800), ('W', 300), ('S', 600) }) { Input.Hold(k, ms); if (TryOpen()) return true; }   // small nudges around the door
            Log.Event($"Recovering: could not open Assembly Control, resetting character (try {t}/{max})");
            Input.Press("ESC"); Thread.Sleep(1000); Input.Press("R"); Thread.Sleep(1000); Input.Press("ENTER"); Thread.Sleep(8000);
        }
        return false;
    }

    // ------------------------------------------------------------------ asking for a human
    static void NeedHuman(string msg, IEnumerable<OcrWord> words)
    {
        AppState.NeedsHuman = msg; File.WriteAllText(AppPaths.NeedsHuman, msg); Log.Event("NEEDS HUMAN: " + msg);
        try { Display.SaveDesktop(Path.Combine(AppPaths.Data, "needs_human.png")); if (words != null) File.WriteAllText(Path.Combine(AppPaths.Data, "needs_human_ocr.txt"), Display.Text(words)); } catch { }
    }
    static void ClearHuman() { AppState.NeedsHuman = null; try { File.Delete(AppPaths.NeedsHuman); } catch { } }

    // ------------------------------------------------------------------ joining by link
    /// <summary>
    /// Opens a private server link (https://www.roblox.com/games/ID/Name?privateServerLinkCode=CODE). When it has both parts it uses the roblox:// protocol
    /// (no browser prompt); any other link (e.g. a share link) is opened as-is, and the browser may ask once to open Roblox.
    /// </summary>
    public static string LaunchLink(string link)
    {
        var place = System.Text.RegularExpressions.Regex.Match(link, @"games/(\d+)"); var code = System.Text.RegularExpressions.Regex.Match(link, @"privateServerLinkCode=([\w-]+)");
        var url = place.Success && code.Success ? $"roblox://placeId={place.Groups[1].Value}&linkCode={code.Groups[1].Value}" : link;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || !(u.Scheme is "https" or "roblox")) return "not a valid Roblox link";
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); return null;
    }

    public static string LinkError(string link) => Uri.TryCreate(link, UriKind.Absolute, out var u) && u.Scheme == "https" && (u.Host == "roblox.com" || u.Host.EndsWith(".roblox.com")) ? null : "The link must be an https://www.roblox.com/... private server link.";

    bool JoinByLink()
    {
        var err = LaunchLink(_s.PrivateServerLink); if (err != null) { NeedHuman("private server link: " + err, null); return false; }
        Rec("Recovering: joining via private server link");
        for (int i = 0; i < 30 && !Roblox.Running; i++) BeatSleep(2000);   // Roblox starting up
        BeatSleep(20_000); return Roblox.Running;
    }

    // ------------------------------------------------------------------ recovery
    bool Recover(string why)
    {
        Log.Event("RECOVER start: " + why); Rec("Recovering: " + why);
        _fill.Stop();
        for (int i = 0; i < 360 && !Online(); i++) { Rec("Recovering: waiting for internet"); BeatSleep(5000); }   // up to 30 min
        if (!Online()) { NeedHuman("internet has been down 30+ min", null); return false; }
        bool link = !string.IsNullOrWhiteSpace(_s.PrivateServerLink);
        if (!Roblox.Running && link) JoinByLink();
        if (!Roblox.Running) { NeedHuman("Roblox is not running - open it and join your private server (or set a private server link and it is opened for you)", null); return false; }
        int unknown = 0; List<OcrWord> w = null; var serverWord = Regex.Escape((_s.PrivateServerName ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "");
        for (int step = 0; step < 25; step++)
        {
            RunControl.StopCheck(); w = Scr(); var s = State(w); Rec($"Recovering: screen = {s} (step {step})");
            switch (s)
            {
                case "menu": Rec("Recovering: Assembly Control is open - restarting fill"); ClearHuman(); return true;
                case "dialog": { var b = w.FirstOrDefault(x => Rx(x.Text, "^(Leave|OK)$")); if (b != null) Click(b); else Input.Press("ESC"); Thread.Sleep(5000); break; }
                case "gamepage" or "servers" when link: if (!JoinByLink()) { NeedHuman("could not start Roblox from the private server link", w); return false; } break;
                case "gamepage":
                {
                    Input.Scroll(720, 480, -6000); Thread.Sleep(1000); var w2 = Scr();
                    var sv = w2.LastOrDefault(x => x.Text == "Servers");
                    var v = sv == null ? null : w2.FirstOrDefault(x => x.Text == "View" && Math.Abs(x.Y - sv.Y) < 25);   // OCR puts the label and its View on separate lines: match by row
                    if (v != null) { Click(v); Thread.Sleep(4000); } else unknown++;
                    break;
                }
                case "servers":   // OCR cannot read the blue Join button: click it by position, on the row of your private server
                {
                    var u = serverWord.Length == 0 ? null : w.FirstOrDefault(x => Rx(x.Text, "^" + serverWord) && x.Y < 450);
                    if (u != null) { RunControl.Touch(); Input.Click(Roblox.CW - 359, (int)u.Y + 10); Rec("Recovering: joining private server"); Thread.Sleep(30_000); } else { unknown++; Thread.Sleep(3000); }
                    break;
                }
                case "console": { var p = w.FirstOrDefault(x => Rx(x.Text, "^PLAY$")); if (p != null) Click(p); else { RunControl.Touch(); Input.Click(154, Roblox.CH - 97); } Rec("Recovering: pressing PLAY"); Thread.Sleep(10_000); break; }
                case "game":
                    if (ReachBuilding()) { ClearHuman(); return true; }
                    NeedHuman("could not find/open the Rocket Works after all tries", w); return false;
                default:
                    unknown++; if (unknown >= 8) { NeedHuman("recovery: screen not recognised (see needs_human.png / needs_human_ocr.txt)", w); return false; }
                    Thread.Sleep(4000); break;
            }
        }
        NeedHuman("recovery did not reach the game in 25 steps", w); return false;
    }

    /// <summary>The filler only knows the window sizes in profiles.json: leave fullscreen (F11), then maximize; otherwise ask a human.</summary>
    bool FixWindow()
    {
        Roblox.Focus(); bool Known() => ScreenProfile.All.ContainsKey(Roblox.ClientKey);
        if (Known()) return true;
        if (Roblox.CH >= 1080) { Log.Event($"window {Roblox.ClientKey} looks fullscreen - F11"); Input.Press("F11"); Thread.Sleep(3000); }
        Log.Event("maximizing Roblox window"); Roblox.Maximize(); Thread.Sleep(2000); Roblox.Focus();
        if (Known()) { Log.Event($"window now {Roblox.ClientKey}"); return true; }
        NeedHuman($"Roblox window is {Roblox.ClientKey} - no profile (maximize it, or add a profile to profiles.json)", null); return false;
    }

    void StartFill() { ClearHuman(); _fill.Start(); _t0 = _fill.StartedAt.ToUniversalTime().AddSeconds(5); Rec("idle (fill started)"); Log.Event("fill started"); }

    CancellationToken _ct;
    void BeatSleep(int ms) { Beat(); if (_ct.WaitHandle.WaitOne(ms)) throw new OperationCanceledException(); }

    // ------------------------------------------------------------------ main loop
    public void Run(CancellationToken ct)
    {
        _ct = ct; RunControl.Bind(ct);
        Log.Event("supervisor started"); Rec("idle (supervisor started)");
        bool fresh = !_fill.Alive;   // nothing running at start: go through the same recovery path
        while (!ct.IsCancellationRequested && !AppState.AbortRequested)
        {
            Beat();
            try
            {
                if (RunControl.RestartRequested) { RunControl.RestartRequested = false; RunControl.Paused = false; ClearHuman(); Log.Event("RESTART pressed - re-reading and redoing"); _fill.Stop(); fresh = true; }
                if (Win32Pressed()) RunControl.Paused = !RunControl.Paused;
                if (RunControl.Paused)   // paused by you: stay idle but keep the heartbeat alive
                {
                    Rec("paused by you (F7 / Resume) - supervisor idle");
                    while (RunControl.Paused && !ct.IsCancellationRequested && !AppState.AbortRequested) { Beat(); if (RunControl.RestartRequested) { RunControl.Paused = false; break; } if (Win32Pressed()) RunControl.Paused = false; Thread.Sleep(2000); }
                    Log.Event("resumed"); fresh = fresh || !_fill.Alive; continue;
                }
                string why = null;
                if (fresh) { why = "fresh start"; fresh = false; }
                else if (!Online()) { AppState.InternetUp = false; Thread.Sleep(5000); continue; }   // offline: Roblox will drop; handled when the net returns
                else if (CheckDisconnect() is { } dc) why = "E-DISCONNECT " + dc;
                else if (!_fill.Alive) why = "E-FILL-DEAD fill script not running" + (_fill.LastError != null ? ": " + _fill.LastError : "");
                else { var age = (DateTime.Now - FillStatus.Current.Updated).TotalSeconds; if (age > 240) why = $"E-STALL no progress for {(int)age}s"; }
                AppState.InternetUp = true;
                if (why != null)
                {
                    Display.Overlay?.SetHidden(true);   // status window out of the way while rejoining
                    try
                    {
                        if (Recover(why) && FixWindow()) StartFill();
                        else { Log.Event("recovery FAILED - waiting for a human (needs_human.txt); retrying in 5 min"); for (int i = 0; i < 150 && !RunControl.RestartRequested && !ct.IsCancellationRequested; i++) BeatSleep(2000); }
                    }
                    finally { Display.Overlay?.SetHidden(false); }
                }
            }
            catch (AbortedException) { AppState.AbortRequested = true; Log.Event("aborted (End key)"); return; }
            catch (OperationCanceledException) { return; }
            catch (Exception e) { Log.Event("supervisor error: " + e.Message); Thread.Sleep(15_000); }
            ct.WaitHandle.WaitOne(20_000);
        }
    }

    static bool Win32Pressed() => Native.Win32.Pressed(Native.Win32.VK_F7);

    string CheckDisconnect()
    {
        var (line, utc) = Roblox.LastDisconnect();
        return line != null && utc != null && utc > _t0 ? line : null;
    }
}
