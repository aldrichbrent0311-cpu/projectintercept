using ProjectIntercept.Config;
using ProjectIntercept.Game;
using ProjectIntercept.Vision;

namespace ProjectIntercept.Tools;

/// <summary>"ProjectIntercept tool ..." - single actions for the watcher (or you) to look at and fix the screen. Same OS input and screenshots as the macro.</summary>
public static class ManualTools
{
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
            default: Console.WriteLine("tool shot | ocr | state | key <KEY> | click <x> <y> | scroll <x> <y> <delta>"); return 1;
        }
    }
}
