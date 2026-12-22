using ProjectIntercept.Config;
using ProjectIntercept.Game;
using ProjectIntercept.Vision;

namespace ProjectIntercept.Tools;

/// <summary>"ProjectIntercept tool ..." - single actions for the watcher (or you) to look at and fix the screen. Same OS input and screenshots as the macro.</summary>
public static class ManualTools
{
    static AssemblyUi Ui()
    {
        var p = ScreenProfile.ForCurrentWindow() ?? throw new InvalidOperationException($"no profile for {Roblox.ClientKey}");
        return new AssemblyUi(p, Catalog.Current, new FillStatus(), 65, p.GlyphFile == null ? null : Glyphs.Templates.Load(AppPaths.Asset(p.GlyphFile)));
    }

    public static int Run(string[] a)
    {
        Roblox.Focus();
        switch (a.FirstOrDefault())
        {
            case "shot": { var f = Path.Combine(AppPaths.Data, "shot.png"); using var b = Display.Capture(0, 0, Roblox.CW, Roblox.CH); b.Save(f); Console.WriteLine(f); return 0; }
            case "ocr": Console.WriteLine(Display.Text(Display.Read(0, 0, Roblox.CW, Roblox.CH))); return 0;
            case "state": Console.WriteLine(Supervision.Supervisor.State(Display.Read(0, 0, Roblox.CW, Roblox.CH))); return 0;
            case "key" when a.Length > 1: Input.Press(a[1]); return 0;
            case "click" when a.Length > 2: Input.Click(int.Parse(a[1]), int.Parse(a[2])); return 0;
            case "scroll" when a.Length > 3: Input.Scroll(int.Parse(a[1]), int.Parse(a[2]), int.Parse(a[3])); return 0;
            case "read" when a.Length > 4: foreach (var w in Display.Read(int.Parse(a[1]), int.Parse(a[2]), int.Parse(a[3]), int.Parse(a[4]), a.Length > 5 ? int.Parse(a[5]) : 3)) Console.WriteLine($"{w.X:0},{w.Y:0} [{w.L:0}-{w.R:0}] {w.Text}   | {w.Line}"); return 0;
            case "hold" when a.Length > 2: Input.Hold(a[1].ToUpperInvariant() switch { "LEFT" => 37, "RIGHT" => 39, var k => k[0] }, int.Parse(a[2])); return 0;
            case "walk" when a.Length > 1: Walk.Prepare(); Walk.Replay(Walk.Files()[int.Parse(a[1]) - 1]); return 0;
            case "scan": { var r = new Filler().ScanAll(a.Length > 1 ? a.Skip(1).Select(k => k.ToUpperInvariant()).ToList() : null); Console.WriteLine(r.Error ?? string.Join(' ', r.Items.Select(c => $"{c.Key}={c.Value}"))); return r.Error == null ? 0 : 1; }
            case "close": Ui().EnsureClosed(); return 0;
            case "cash": Console.WriteLine(Ui().ReadCash()?.ToString() ?? "unreadable"); return 0;
            case "find" when a.Length > 1: { var ui = Ui(); ui.Open(); foreach (var k in a.Skip(1)) { var (x, y) = ui.FindButton(Catalog.Current.Find(k)); Console.WriteLine($"{k}: {x},{y}"); } ui.EnsureClosed(); return 0; }   // looks only, never orders
            default: Console.WriteLine("tool shot | ocr | state | key <KEY> | click <x> <y> | scroll <x> <y> <delta> | read <x> <y> <w> <h> [scale] | hold <KEY|LEFT|RIGHT> <ms> | walk <n> | scan [KEY...] | close | cash | find <KEY...>"); return 1;
        }
    }
}
