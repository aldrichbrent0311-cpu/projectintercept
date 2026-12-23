using System.Text.Json;
using System.Text.Json.Nodes;

namespace ProjectIntercept.Config;

/// <summary>list.json: the TOTAL amount of each item you want to HAVE (not how many more), e.g. {"GRAD": 10400, "IRIS": 2000}. Keys starting with "_" are comments.</summary>
public static class GoalList
{
    static readonly object Gate = new();
    public const string Help = "TOTAL ammo you want to HAVE (not 'how many more'). Items not listed or 0 are skipped. Keys are the item keys from catalog.json (GRAD, PAC3, IRIS ...). Built one at a time. Saved changes are picked up at the next cycle.";

    public static DateTime Stamp => File.Exists(AppPaths.ListFile) ? File.GetLastWriteTimeUtc(AppPaths.ListFile) : DateTime.MinValue;

    /// <summary>Reads the file. Returns null if it is unreadable (callers keep their current targets). Unknown keys are reported through <paramref name="skipped"/>.</summary>
    public static Dictionary<string, int> Read(Func<string, bool> known, Action<string> skipped = null)
    {
        lock (Gate)
        {
            if (!File.Exists(AppPaths.ListFile)) return null;
            JsonObject o;
            try { o = JsonNode.Parse(File.ReadAllText(AppPaths.ListFile)) as JsonObject; } catch { return null; }
            if (o == null) return null;
            var goals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var (k, v) in o)
            {
                if (k.StartsWith('_')) continue;
                if (!known(k)) { skipped?.Invoke(k); continue; }
                int n; try { n = v?.GetValue<int>() ?? 0; } catch { continue; }
                if (n > 0) goals[k.ToUpperInvariant()] = n;
            }
            return goals;
        }
    }

    /// <summary>Sets one target (what /add does) and keeps everything else in the file.</summary>
    public static void Set(string key, int total)
    {
        lock (Gate)
        {
            JsonObject o = null;
            try { if (File.Exists(AppPaths.ListFile)) o = JsonNode.Parse(File.ReadAllText(AppPaths.ListFile)) as JsonObject; } catch { }
            o ??= new JsonObject { ["_help"] = Help };
            o[key.ToUpperInvariant()] = total;
            File.WriteAllText(AppPaths.ListFile, o.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    /// <summary>Removes every target (what /clear does), keeping "_" comments. Returns what was removed.</summary>
    public static List<string> Clear()
    {
        lock (Gate)
        {
            JsonObject o = null; var old = new List<string>();
            try { if (File.Exists(AppPaths.ListFile)) o = JsonNode.Parse(File.ReadAllText(AppPaths.ListFile)) as JsonObject; } catch { }
            o ??= new JsonObject { ["_help"] = Help };
            foreach (var (k, v) in o.ToList()) if (!k.StartsWith('_')) { old.Add($"{k} {v}"); o.Remove(k); }
            File.WriteAllText(AppPaths.ListFile, o.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            return old;
        }
    }

    public static void EnsureFile()
    {
        lock (Gate) { if (!File.Exists(AppPaths.ListFile)) File.WriteAllText(AppPaths.ListFile, new JsonObject { ["_help"] = Help }.ToJsonString(new JsonSerializerOptions { WriteIndented = true })); }
    }
}
