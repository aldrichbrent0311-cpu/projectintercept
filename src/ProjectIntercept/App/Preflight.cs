using ProjectIntercept.Config;
using ProjectIntercept.Discord;
using ProjectIntercept.Game;
using ProjectIntercept.Native;
using ProjectIntercept.Supervision;
using ProjectIntercept.Vision;
using ProjectIntercept.Watcher;

namespace ProjectIntercept.App;

public enum Level { Ok, Warn, Fail }
public sealed record Check(string Name, Level Level, string Detail);

/// <summary>The checklist shown every time the app opens and run again on START. Any Fail blocks the start. Only looks: no input, no focus change.</summary>
public static class Preflight
{
    public static async Task<List<Check>> RunAsync(Settings s)
    {
        var discord = DiscordAsync(s); var update = Updater.CheckAsync(); var net = Task.Run(Supervisor.Online);
        var res = new List<Check>
        {
            Files(),
            new("Windows OCR", Ocr.Available ? Level.Ok : Level.Fail, Ocr.Available ? "ready" : "missing - add the OCR feature for your language in Windows Settings > Language"),
            await net ? new("Internet", Level.Ok, "online") : new("Internet", Level.Fail, "offline"),
            Server(s), RobloxApp(s), Window(), Walks(), Targets(), await discord, Claude(s)
        };
        var u = await update; res.Add(new("Updates", u.Newer || !u.Ok ? Level.Warn : Level.Ok, u.Text));
        return res;
    }

    static Check Files()
    {
        try
        {
            var n = Catalog.Current.Items.Count; var p = ScreenProfile.All.Count; Glyphs.Templates.Load(AppPaths.Asset("glyphs_count.json"));
            return new("App files", n > 0 && p > 0 ? Level.Ok : Level.Fail, $"{n} items, {p} window sizes");
        }
        catch (Exception e) { return new("App files", Level.Fail, "damaged, download the app again: " + e.Message); }
    }

    static Check Server(Settings s)
    {
        const string n = "Private server";
        if (s.PrivateServerLink.Length > 0) return Supervisor.LinkError(s.PrivateServerLink) is { } bad ? new(n, Level.Fail, bad) : new(n, Level.Ok, "joins by link");
        return s.PrivateServerName.Length > 0 ? new(n, Level.Ok, s.PrivateServerName) : new(n, Level.Fail, "enter a server name or link in Settings");
    }

    static Check RobloxApp(Settings s)
    {
        if (Roblox.Running) return new("Roblox", Level.Ok, "running");
        return s.PrivateServerLink.Length > 0 ? new("Roblox", Level.Warn, "not open - START opens it with your link") : new("Roblox", Level.Fail, "not open - open it and join your server");
    }

    static Check Window()
    {
        var p = Roblox.Proc(); var h = p?.MainWindowHandle ?? IntPtr.Zero; string size = null;
        if (h != IntPtr.Zero && !Win32.IsIconic(h)) { Win32.GetClientRect(h, out var r); size = $"{r.Right}x{r.Bottom}"; }
        return WindowCheck(size, Win32.ScalePercent(h), Win32.GetDpiForSystem() * 100 / 96, p != null);
    }

    /// <summary>Blocks START unless the Roblox window matches a screen profile. <paramref name="size"/> is null when it cannot be measured yet (closed or minimized): then only the scaling is judged.</summary>
    internal static Check WindowCheck(string size, int scale, int scaleAtLaunch, bool running)
    {
        const string n = "Roblox window"; var known = string.Join(", ", ScreenProfile.All.Keys);
        if (scale != scaleAtLaunch) return new(n, Level.Fail, $"Windows scaling changed to {scale}% while this app was open - close and reopen the app");   // sizes and clicks would be off until then
        if (size != null && ScreenProfile.All.ContainsKey(size)) return new(n, Level.Ok, $"{size}, scaling {scale}%");
        if (scale != 100) return new(n, Level.Fail, $"Windows scaling is {scale}% - set it to 100% (Settings > System > Display > Scale), then reopen this app");
        if (size != null) return new(n, Level.Fail, $"{size} has no profile - maximize Roblox (not F11 fullscreen), then Check again. Supported: {known}");
        return new(n, Level.Warn, (running ? "minimized - START restores it" : "checked once Roblox is open") + ". Supported: " + known);
    }

    static Check Walks()
    {
        var n = Walk.Files().Length;
        return n > 0 ? new("Walk", Level.Ok, $"{n} recorded") : new("Walk", Level.Warn, "none recorded - only the built-in route is used");
    }

    static Check Targets()
    {
        var g = GoalList.Read(Catalog.Current.Has);
        if (g == null && File.Exists(AppPaths.ListFile)) return new("Targets", Level.Fail, "list.json is not valid JSON");
        return g is { Count: > 0 } ? new("Targets", Level.Ok, $"{g.Count} items to build") : new("Targets", Level.Warn, "nothing to build yet - set amounts in Targets");
    }

    static async Task<Check> DiscordAsync(Settings s)
    {
        var d = s.Discord; if (!d.Enabled) return new("Discord", Level.Ok, "off");
        if (d.Token.Length == 0 || d.GuildId.Length == 0 || d.ChannelName.Length == 0) return new("Discord", Level.Fail, "fill in token, server ID and channel, or turn it off");
        var r = await DiscordSetup.TestAsync(d.Token, d.GuildId, d.ChannelName);
        if (!r.Ok) return new("Discord", Level.Fail, r.Message);
        d.ChannelId = r.ChannelId; if (d.OwnerId.Length == 0) d.OwnerId = r.OwnerId ?? ""; s.Save();
        return new("Discord", Level.Ok, r.Message);
    }

    static Check Claude(Settings s) => !s.UseClaudeWatcher ? new("Claude Code watcher", Level.Ok, "off")
        : ClaudeWatcher.IsConnected() ? new("Claude Code watcher", Level.Ok, "connected")
        : ClaudeWatcher.FindClaude() != null ? new("Claude Code watcher", Level.Ok, "installed - START opens it")
        : new("Claude Code watcher", Level.Fail, "Claude Code not found - install it or turn it off");
}
