using ProjectIntercept.Config;
using ProjectIntercept.Discord;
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
        if (!first) { MessageBox.Show("Project Intercept is already running."); return 1; }
        ApplicationConfiguration.Initialize();
        var s = Settings.Load();
        if (mode != "run" || !s.SetupDone)
        {
            using var setup = new SetupForm(s); setup.ShowDialog();
            if (!setup.Launch) return 0;
        }
        return RunAll(s);
    }

    /// <summary>Status window + supervisor (which starts the fill) + Discord bots + optional Claude watcher.</summary>
    static int RunAll(Settings s)
    {
        EnsureListExists(); RunControl.Init();
        using var cts = new CancellationTokenSource(); var fill = new FillHost();
        AppState.ClaudeWatcherEnabled = s.UseClaudeWatcher;
        var form = new StatusForm();
        new Thread(() => new Supervisor(fill, s).Run(cts.Token)) { IsBackground = true, Name = "supervisor" }.Start();
        if (s.Discord.Ready) { _ = Task.Run(() => new StatusBot(s, fill).RunAsync(cts.Token)); _ = Task.Run(() => new SlashBot(s).RunAsync(cts.Token)); }
        if (s.UseClaudeWatcher && !ClaudeWatcher.IsConnected()) { var err = ClaudeWatcher.Launch(); if (err != null) { Log.Event(err); MessageBox.Show(err, "Claude Code watcher"); } }
        var t = new System.Windows.Forms.Timer { Interval = 1000 }; t.Tick += (_, _) => { if (AppState.AbortRequested) form.Close(); }; t.Start();
        Application.Run(form); cts.Cancel(); fill.Stop(); return 0;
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
        return bad;
    }

    static void EnsureListExists() { if (!File.Exists(AppPaths.ListFile)) File.WriteAllText(AppPaths.ListFile, "{}"); }
}
