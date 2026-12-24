using ProjectIntercept.Config;
using ProjectIntercept.App;
using ProjectIntercept.Game;
using ProjectIntercept.Vision;
using ProjectIntercept.Native;
using ProjectIntercept.Supervision;
using ProjectIntercept.Tools;
using ProjectIntercept.UI;
using ProjectIntercept.Watcher;
using ProjectIntercept.Discord;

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
       var settings = Settings.Load();
using var ieaPromoter = new IeaPromoter();
Application.Run(new MainForm(settings));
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
        Check("profile digit files", ScreenProfile.All.Values.All(p => p.GlyphFile == null || Glyphs.Templates.Load(AppPaths.Asset(p.GlyphFile)) != null));
        Level Win(string size, int scale, int launch = 0) => Preflight.WindowCheck(size, scale, launch == 0 ? scale : launch, true).Level;
        Check("window check", Win("1920x1009", 100) == Level.Ok && Win("1920x991", 125) == Level.Fail && Win("1920x1080", 100) == Level.Fail && Win(null, 125) == Level.Fail && Win(null, 100) == Level.Warn && Win("1920x1009", 100, 125) == Level.Fail);
        Check("glyph templates", Glyphs.Templates.Load(AppPaths.Asset("glyphs_count.json")) != null);
        var d = new Settings.DiscordSettings { Token = "abc.def" }; Check("token encrypt round-trip", d.Token == "abc.def" && d.TokenProtected != "abc.def");
        Check("update compare", Updater.IsNewer("v9.0.0", new Version(0, 3, 0)) && !Updater.IsNewer("v0.3.0", new Version(0, 3, 0)) && !Updater.IsNewer("junk", new Version(0, 3, 0)));
        Check("link check", Supervisor.LinkError("https://www.roblox.com/games/1/x?privateServerLinkCode=2") == null && Supervisor.LinkError("https://evilroblox.com/games/1") != null);
        var raw = new byte[48]; raw[28] = 4; BitConverter.GetBytes(-7).CopyTo(raw, 36); BitConverter.GetBytes(3).CopyTo(raw, 40);   // RAWINPUT: right button down while moving
        var ev = RawInput.Parse(raw, 24); Check("raw mouse parse", ev.Count == 2 && ev[0].Dx == -7 && ev[0].Dy == 3 && ev[1].Vk == Win32.VK_RBUTTON && ev[1].Down);
        var walk = new List<WalkEvent> { new(0, 'W', true), new(5, dx: -7, dy: 3), new(9, 2, true, x: 700, y: 400), new(12, wheel: -120) }; Check("walk save/load", Walk.Parse(Walk.Serialize(walk)).SequenceEqual(walk));
        Check("old walk format", Walk.Parse("[{\"t\":5,\"vk\":87,\"down\":true}]")[0] == new WalkEvent(5, 87, true));
        Dictionary<string, int> C(int n) => new() { ["MQ9"] = n }; var one = new[] { "MQ9" };
        Check("rising counts", AmmoReader.StillRising(one, C(1067), C(1071)) && !AmmoReader.StillRising(one, C(1067), C(106)) && !AmmoReader.StillRising(one, C(1067), new()));
        bool live = false; double Learn(double real, params int[] misread)   // 60 queued, 10 s waits, saved time 4 s
        {
            var it = new ItemDef { Key = "T", Sec = 4 }; var bc = new BuildClock(it);
            for (int i = 0; i < 40; i++) { bc.Mark(60, i * 20); bc.Read(misread.Contains(i) ? 0 : Math.Max(0, 60 - (int)(20 / real)), i * 20 + 10); }
            return live ? bc.Live ?? 0 : it.Sec;
        }
        Check("build speed", Learn(4) == 4 && Learn(4, 3) == 4 && Math.Abs(Learn(1.2) - 1.2) < 0.15 && Learn(0.2) < 0.5 && Learn(8) > 6);
        live = true; Check("live speed", Math.Abs(Learn(1.2) - 1.2) < 0.15 && Math.Abs(Learn(3.6) - 3.6) < 0.5);
        if (Environment.GetEnvironmentVariable("PROJECTINTERCEPT_HOME") != null)   // writes list.json: only in a throwaway data folder
        { GoalList.Set("GRAD", 5); GoalList.Set("MQ9", 7); Check("clear list", GoalList.Clear().Count == 2 && GoalList.Read(cat.Has).Count == 0 && GoalList.Clear().Count == 0); }
        return bad;
    }
}
