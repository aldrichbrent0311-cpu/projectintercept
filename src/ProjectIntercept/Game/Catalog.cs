using System.Text.Json;
using System.Text.RegularExpressions;
using ProjectIntercept.Config;

namespace ProjectIntercept.Game;

public enum Division { Defense, Attack }

/// <summary>One buildable item, scanned from the game's Assembly Control (Assets/catalog.json).</summary>
public sealed class ItemDef
{
    public string Key { get; init; }
    public string Name { get; init; }
    public double Price { get; init; }
    public double Sec { get; set; }                  // build seconds per item; BuildClock corrects it while ordering
    public Division Tab { get; init; }
    public string Group { get; init; }               // defense | rockets | ballistic | cruise | drones
    public string Pill { get; init; }                // ballistic filter: standard | hypersonic | nuclear
    public string InvTab { get; init; } = "AMMO";    // inventory tab the tile lives on: AMMO | STRIKE | AIRDEF
    public Regex Pat { get; init; }                  // matches the Assemble button / queue text
    public Regex Ammo { get; init; }                 // matches the inventory tile name
    public string PatSource { get; init; }
}

public sealed class Catalog
{
    public static readonly string[] Groups = { "defense", "rockets", "cruise", "drones" };
    public static readonly string[] Pills = { "standard", "hypersonic", "nuclear" };

    /// <summary>All items in catalog order (the order they are listed in the Discord table).</summary>
    public List<ItemDef> Items { get; } = new();
    public ItemDef Find(string key) => Items.FirstOrDefault(i => i.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
    public bool Has(string key) => Find(key) != null;

    /// <summary>Raw catalog JSON, used to build the Discord dropdowns.</summary>
    public JsonElement Raw { get; private set; }

    static Catalog _cur; static DateTime _stamp;
    public static Catalog Current
    {
        get
        {
            var f = AppPaths.Asset("catalog.json"); var t = File.GetLastWriteTimeUtc(f);
            if (_cur == null || t != _stamp) { _cur = Load(f); _stamp = t; }
            return _cur;
        }
    }

    public static Catalog Load(string path)
    {
        var c = new Catalog(); var doc = JsonDocument.Parse(File.ReadAllText(path)); c.Raw = doc.RootElement.Clone();
        void Add(JsonElement e, string group, string pill)
        {
            var key = e.GetProperty("key").GetString(); var pat = e.GetProperty("pat").GetString();
            c.Items.Add(new ItemDef
            {
                Key = key, Name = e.GetProperty("name").GetString(), Price = e.GetProperty("price").GetDouble(), Sec = e.GetProperty("sec").GetDouble(),
                Tab = group == "defense" ? Division.Defense : Division.Attack, Group = group, Pill = pill,
                InvTab = e.TryGetProperty("inv", out var inv) ? inv.GetString() : "AMMO",
                Pat = new Regex(pat, RegexOptions.IgnoreCase), PatSource = pat, Ammo = new Regex(e.GetProperty("ammo").GetString(), RegexOptions.IgnoreCase)
            });
        }
        var root = doc.RootElement;
        foreach (var g in Groups) foreach (var e in root.GetProperty(g).EnumerateArray()) Add(e, g, null);
        foreach (var p in Pills) foreach (var e in root.GetProperty("ballistic").GetProperty(p).EnumerateArray()) Add(e, "ballistic", p);
        return c;
    }
}
