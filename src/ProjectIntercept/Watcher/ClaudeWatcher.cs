using System.Diagnostics;
using ProjectIntercept.Config;
using ProjectIntercept.Game;

namespace ProjectIntercept.Watcher;

/// <summary>
/// Optional: a Claude Code session that watches Project Intercept and steps in when it needs a human (screens it cannot recognise, new dialogs).
/// Claude Code runs "ProjectIntercept watch" as a background task; that command exits when needs_human appears or the app stops beating, which wakes Claude.
/// Turn it off in Settings and the app just pings you on Discord instead.
/// </summary>
public static class ClaudeWatcher
{
    public static string FindClaude()
    {
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            foreach (var n in new[] { "claude.cmd", "claude.exe" }) { try { var f = Path.Combine(dir.Trim('"'), n); if (File.Exists(f)) return f; } catch { } }
        return null;
    }

    public static bool IsConnected() { try { return (DateTime.Now - File.GetLastWriteTime(AppPaths.WatcherHeartbeat)).TotalSeconds < 120; } catch { return false; } }

    static string PromptFile => Path.Combine(AppPaths.Data, "watcher_prompt.txt");

    /// <summary>The standing instructions Claude Code gets. It may only use the app's own tools (screenshots, key/mouse), never touch the game.</summary>
    static string Prompt() => $@"You are the watcher for Project Intercept, a macro that builds ammo in a Roblox game on the user's own account and private server.
It uses only mouse/keyboard input and screenshots (OCR). Never inject into or modify the game, its memory or its files.

Run this as a BACKGROUND task and wait for it to finish:
  ""{AppPaths.ExePath}"" watch
It exits when the app needs a human (needs_human.txt in {AppPaths.Data}) or stops running. When it exits:
1. Read needs_human.txt, needs_human.png and needs_human_ocr.txt in {AppPaths.Data}.
2. Look at the situation with:  ""{AppPaths.ExePath}"" tool shot   (saves a screenshot) and  ""{AppPaths.ExePath}"" tool ocr   (prints screen text).
3. Fix it with:  tool key <KEY>,  tool click <x> <y>,  tool scroll <x> <y> <delta>  (client coordinates). Then delete needs_human.txt.
4. If you cannot fix it, leave needs_human.txt in place (the user is pinged on Discord) and explain what you saw.
5. Start the watch task again.
Pause (F7) belongs to the user: do nothing while the app is paused. Stop everything if the user holds End.";

    static Process _proc;

    /// <summary>Closes the Claude Code window this app opened (only that one).</summary>
    public static void Stop() { try { _proc?.Kill(true); } catch { } _proc = null; }

    /// <summary>Starts Claude Code in its own console with the standing prompt. Returns an error message, or null when started.</summary>
    public static string Launch()
    {
        var claude = FindClaude(); if (claude == null) return "Claude Code was not found on PATH (install it from claude.com/claude-code), or turn the watcher off.";
        File.WriteAllText(PromptFile, Prompt());
        try
        {
            _proc = Process.Start(new ProcessStartInfo("cmd.exe", $"/k \"\"{claude}\" \"Read {PromptFile} and follow it.\"\"") { WorkingDirectory = AppPaths.Data, UseShellExecute = true });
            return null;
        }
        catch (Exception e) { return "Could not start Claude Code: " + e.Message; }
    }

    /// <summary>The "watch" command run by Claude Code: beat watcher.hb, exit 0 on needs_human, exit 2 if the app stopped beating for 180 s.</summary>
    public static int Watch()
    {
        var t0 = DateTime.Now; Console.WriteLine("watching... (exits when a human is needed)");
        while (true)
        {
            File.WriteAllText(AppPaths.WatcherHeartbeat, DateTime.Now.ToString("o"));
            if (File.Exists(AppPaths.NeedsHuman)) { Console.WriteLine("NEEDS HUMAN: " + File.ReadAllText(AppPaths.NeedsHuman)); return 0; }
            var hb = File.Exists(AppPaths.Heartbeat) ? File.GetLastWriteTime(AppPaths.Heartbeat) : t0;
            if ((DateTime.Now - (hb > t0 ? hb : t0)).TotalSeconds > 180) { Console.WriteLine("Project Intercept is not running (no heartbeat for 180 s)"); return 2; }
            Thread.Sleep(5000);
        }
    }
}
