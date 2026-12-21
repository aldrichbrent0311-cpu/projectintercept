using System.Text.Json;
using ProjectIntercept.Config;

namespace ProjectIntercept.Game;

/// <summary>
/// Screen map for one Roblox window size. All coordinates are relative to the game view (0,0 = its top-left corner),
/// so the window can be moved but must not be resized. Add an entry to Assets/profiles.json to support another size.
/// </summary>
public sealed class ScreenProfile
{
    public string Note { get; set; }
    public double Scale { get; set; } = 1.0;
    public int ScrollStep { get; set; }
    public int[] AsmX { get; set; }
    public int[] TabAttack { get; set; }
    public int[] TabDefense { get; set; }
    public int[] SubRockets { get; set; }
    public int[] InvX { get; set; }
    public int[] InvAmmo { get; set; }
    public int[] InvStrike { get; set; }
    public int[] InvAirDef { get; set; }
    public int[] List { get; set; }
    public int[] CardRect { get; set; }
    public int BtnYMin { get; set; }
    public int BtnYMax { get; set; }
    public int[] QueueRect { get; set; }
    public int[] AsmTitle { get; set; }
    public int[] InvTitle { get; set; }
    public int[] AmmoRect { get; set; }
    public int[] AmmoScroll { get; set; }
    public string CashMode { get; set; } = "none";   // board = leaderboard "46.8M", hud = big HUD number read by shape, none
    public int[] CashRect { get; set; }
    public int CashThresh { get; set; }
    public string GlyphFile { get; set; }
    public Dictionary<string, int> SubX { get; set; }
    public Dictionary<string, int> PillX { get; set; }
    public int PillDY { get; set; }
    public int[] FactoryRect { get; set; }
    public int[] FactoryX { get; set; }

    static Dictionary<string, ScreenProfile> _all;

    public static IReadOnlyDictionary<string, ScreenProfile> All
    {
        get
        {
            if (_all != null) return _all;
            var doc = JsonDocument.Parse(File.ReadAllText(AppPaths.Asset("profiles.json")));
            var o = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            _all = doc.RootElement.EnumerateObject().Where(p => !p.Name.StartsWith('_'))
                .ToDictionary(p => p.Name, p => p.Value.Deserialize<ScreenProfile>(o));
            return _all;
        }
    }

    /// <summary>The profile for the current Roblox client size, or null if that size is unknown.</summary>
    public static ScreenProfile ForCurrentWindow() => All.TryGetValue(Roblox.ClientKey, out var p) ? p : null;
}
