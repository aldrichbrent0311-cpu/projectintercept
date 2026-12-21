using ProjectIntercept.Config;
using ProjectIntercept.App;
using ProjectIntercept.Game;
using ProjectIntercept.Vision;
using ProjectIntercept.Native;
using ProjectIntercept.Supervision;
using ProjectIntercept.Tools;
using ProjectIntercept.UI;
using ProjectIntercept.Watcher;

namespace ProjectIntercept;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        Win32.SetProcessDPIAware();
        var mode = args.FirstOrDefault() ?? "";
        if (mode is "watch" or "tool") { Win32.AttachConsole(-1); return mode == "watch" ? ClaudeWatcher.Watch() : ManualTools.Run(args.Skip(1).ToArray()); }

        if (mode == "selftest") return SelfTest();

        using var single = new Mutex(true, "ProjectIntercept.Single", out var first);
        if (!first) { ShowRunning(); return 0; }
        ApplicationConfiguration.Initialize(); GoalList.EnsureFile();
        Application.Run(new MainForm(Settings.Load()));
        return 0;
    }

    /// <summary>Opened twice: bring the window that is already there forward.</summary>
    static void ShowRunning()
    {
        foreach (var p in System.Diagnostics.Process.GetProcessesByName("ProjectIntercept"))
            if (p.Id != Environment.ProcessId && p.MainWindowHandle != IntPtr.Zero) { Win32.ShowWindow(p.MainWindowHandle, Win32.SW_RESTORE); Win32.SetForegroundWindow(p.MainWindowHandle); }
    }

    /// <summary>Loads every asset and round-trips the encrypted token; touches no game, mouse or network.</summary>
    static int SelfTest()
    {
        Win32.AttachConsole(-1); int bad = 0;
        void Check(string n, bool ok) { Console.WriteLine((ok ? "ok   " : "FAIL ") + n); if (!ok) bad++; }
        var cat = Catalog.Load(AppPaths.Asset("catalog.json")); Check($"catalog: {cat.Items.Count} items", cat.Items.Count == 33);
        Check("S400 tile regex", cat.Find("S400").Ammo.IsMatch("S400") && AmmoReader.IsS4S5("S400", "S-400 INTERCEPTOR"));
        Check($"profiles: {string.Join(",", ScreenProfile.All.Keys)}", ScreenProfile.All.ContainsKey("1440x1009"));
        Check("glyph templates", Glyphs.Templates.Load(AppPaths.Asset("glyphs_count.json")) != null);
        var d = new Settings.DiscordSettings { Token = "abc.def" }; Check("token encrypt round-trip", d.Token == "abc.def" && d.TokenProtected != "abc.def");
        Check("update compare", Updater.IsNewer("v9.0.0", new Version(0, 3, 0)) && !Updater.IsNewer("v0.3.0", new Version(0, 3, 0)) && !Updater.IsNewer("junk", new Version(0, 3, 0)));
        Check("link check", Supervisor.LinkError("https://www.roblox.com/games/1/x?privateServerLinkCode=2") == null && Supervisor.LinkError("https://evilroblox.com/games/1") != null);
        return bad;
    }
}
