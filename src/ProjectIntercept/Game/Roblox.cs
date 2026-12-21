using System.Diagnostics;
using System.Text.RegularExpressions;
using ProjectIntercept.Native;

namespace ProjectIntercept.Game;

/// <summary>The Roblox window: focus, client-area origin/size (all bot coordinates are relative to the game view) and read-only health/log checks.</summary>
public static class Roblox
{
    public static int OX, OY, CW, CH;
    public static string ClientKey => $"{CW}x{CH}";
    static readonly Regex DisconnectRx = new(@"Client:Disconnect|DisconnectReason|Connection lost|lost connection|ConnectionError|You were disconnected", RegexOptions.IgnoreCase);

    public static Process Proc() => Process.GetProcessesByName("RobloxPlayerBeta").FirstOrDefault();
    public static bool Running => Proc() != null;

    /// <summary>Brings Roblox forward (never resizes it) and refreshes the client origin/size. Retries ~1 min if something else grabbed focus.</summary>
    public static void Focus()
    {
        var p = Proc() ?? throw new InvalidOperationException("Roblox is not running");
        var h = p.MainWindowHandle;
        for (int i = 0; i < 5 && Win32.GetForegroundWindow() != h; i++) { Grab(h); Thread.Sleep(250); }
        for (int w = 0; w < 12 && Win32.GetForegroundWindow() != h; w++)
        {
            if (w == 0) Log.Fill("focus: Roblox lost the foreground, retrying for up to 60s");
            Thread.Sleep(5000); Grab(h); Thread.Sleep(250);
        }
        if (Win32.GetForegroundWindow() != h) throw new InvalidOperationException("cannot bring Roblox to the foreground");
        UpdateOrigin(h);
    }

    static void Grab(IntPtr h)
    {
        Win32.keybd_event(0x12, 0, 0, 0); Win32.keybd_event(0x12, 0, 2, 0);   // an Alt tap lifts the foreground lock
        if (Win32.IsIconic(h)) Win32.ShowWindow(h, Win32.SW_RESTORE);
        Win32.SetForegroundWindow(h);
    }

    public static void UpdateOrigin(IntPtr h)
    {
        var pt = new Win32.POINT(); Win32.ClientToScreen(h, ref pt); Win32.GetClientRect(h, out var r);
        OX = pt.X; OY = pt.Y; CW = r.Right; CH = r.Bottom;
    }

    public static void Maximize() { var p = Proc(); if (p != null) Win32.ShowWindow(p.MainWindowHandle, Win32.SW_MAXIMIZE); }

    static string LatestLog()
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "logs");
            return Directory.EnumerateFiles(dir, "*_Player_*.log").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        }
        catch { return null; }
    }

    /// <summary>The last disconnect line in Roblox's own log (read-only), with its UTC timestamp.</summary>
    public static (string line, DateTime? utc) LastDisconnect()
    {
        var f = LatestLog(); if (f == null) return (null, null);
        try
        {
            string last = null;
            using var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs);
            for (string l; (l = sr.ReadLine()) != null;) if (DisconnectRx.IsMatch(l)) last = l;
            if (last == null) return (null, null);
            var m = Regex.Match(last, @"^(\d{4}-\d\d-\d\dT[\d:.]+Z)");
            DateTime? t = m.Success && DateTime.TryParse(m.Groups[1].Value, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var d) ? d : null;
            return (last.Length > 80 ? last[..80] : last, t);
        }
        catch { return (null, null); }
    }

    public static void LogHealth(string why)
    {
        try
        {
            var p = Proc();
            if (p == null) { Log.Fill($"HEALTH [{why}] Roblox process NOT RUNNING"); return; }
            var (line, _) = LastDisconnect();
            Log.Fill($"HEALTH [{why}] pid={p.Id} responding={p.Responding} foreground={Win32.GetForegroundWindow() == p.MainWindowHandle} client={CW}x{CH} mem={p.WorkingSet64 / 1048576}MB{(line == null ? "" : " | last roblox-log disconnect: " + (line.Length > 60 ? line[..60] : line))}");
        }
        catch (Exception e) { Log.Fill($"HEALTH [{why}] check failed: {e.Message}"); }
    }
}
