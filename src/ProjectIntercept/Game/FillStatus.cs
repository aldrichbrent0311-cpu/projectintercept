using System.Text.Json;
using ProjectIntercept.Config;

namespace ProjectIntercept.Game;

public sealed record StatusItem(string Key, int? Have, int Goal, int Queued, double Sec, double Price);

/// <summary>Immutable picture of the fill run, read by the status window and the Discord embed.</summary>
public sealed record StatusSnapshot(DateTime Updated, string Phase, int Cycle, double? Cash, IReadOnlyList<StatusItem> Items);

/// <summary>The filler's live numbers; <see cref="Publish"/> turns them into the snapshot everyone else reads.</summary>
public sealed class FillStatus
{
    public static volatile StatusSnapshot Current = new(DateTime.Now, "starting", 0, null, Array.Empty<StatusItem>());

    /// <summary>A planned wait is not a stall: keeps the snapshot fresh while the filler sleeps.</summary>
    public static void Touch() => Current = Current with { Updated = DateTime.Now };

    public string Phase = "starting";
    public double? Cash;
    public int Cycle;
    public Dictionary<string, int> Have = new();
    public Dictionary<string, int> Queued = new();
    public Dictionary<string, double> Speed = new();   // seconds per item measured from the queue right now, for the time left

    public void Publish(IReadOnlyDictionary<string, int> goal, Catalog cat)
    {
        var items = goal.Keys.OrderBy(k => k).Select(k =>
        {
            var d = cat.Find(k); Have.TryGetValue(k, out var h); Queued.TryGetValue(k, out var q);
            return new StatusItem(k, Have.ContainsKey(k) ? h : null, goal[k], q, Speed.TryGetValue(k, out var s) ? s : d?.Sec ?? 0, d?.Price ?? 0);
        }).ToList();
        Current = new StatusSnapshot(DateTime.Now, Phase, Cycle, Cash, items);
        try { File.WriteAllText(Path.Combine(AppPaths.Data, "status.json"), JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true })); } catch { }
    }
}

public sealed record ScanResult(DateTime Started, DateTime Finished, Dictionary<string, int> Items, string Error);

/// <summary>/ammo asks for a fresh inventory scan; the filler answers at its next free moment (it owns the mouse).</summary>
public static class ScanRequests
{
    static readonly List<TaskCompletionSource<ScanResult>> Pending = new();

    public static Task<ScanResult> Request()
    {
        var tcs = new TaskCompletionSource<ScanResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (Pending) Pending.Add(tcs);
        return tcs.Task;
    }

    public static bool Waiting { get { lock (Pending) return Pending.Count > 0; } }

    internal static List<TaskCompletionSource<ScanResult>> Take() { lock (Pending) { var l = Pending.ToList(); Pending.Clear(); return l; } }
}
