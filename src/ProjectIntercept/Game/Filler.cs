using ProjectIntercept.Config;
using ProjectIntercept.Vision;

namespace ProjectIntercept.Game;

public sealed class FillerOptions
{
    public int QueueCap { get; init; } = 65;          // the game queue holds 65 waiting (+2 building)
    public int ChunkPerItem { get; init; } = 1500;     // most of ONE item ordered between ammo re-reads; the same item continues next cycle until its goal is met
    public bool Dry { get; init; }                     // read the inventory once and stop
    public Dictionary<string, int> FixedGoal { get; init; }   // used instead of list.json (tests / tools)
}

/// <summary>
/// The fill loop: read the real ammo counts -> order ONE item (queue-aware) -> wait for the queue to drain -> repeat, until every target in list.json is met,
/// then idle (anti-idle only) until the list changes. Closed loop: every cycle re-reads the inventory, so a misclick can never cause an overbuild for long.
/// </summary>
public sealed class Filler
{
    // original priority order; everything else follows in catalog order
    static readonly string[] Priority = { "GRAD", "PAC3", "THAAD", "S400", "AMRAAM", "IRIS", "TAMIR" };

    readonly FillerOptions _o; readonly Catalog _cat; readonly ScreenProfile _p; readonly FillStatus _st = new();
    readonly AssemblyUi _asm; readonly AmmoReader _reader;
    Dictionary<string, int> _goal = new(); DateTime _goalStamp; int _prevTot, _prevSent;

    public Filler(FillerOptions options = null)
    {
        _o = options ?? new FillerOptions(); _cat = Catalog.Current;
        Roblox.Focus(); Roblox.LogHealth("script start");
        _p = ScreenProfile.ForCurrentWindow() ?? throw new InvalidOperationException(
            $"No profile for a {Roblox.ClientKey} Roblox window. Known: {string.Join(", ", ScreenProfile.All.Keys)}. Maximize Roblox (or add a profile to Assets/profiles.json).");
        Glyphs.Templates Tpl(string f) { var path = AppPaths.Asset(f); return File.Exists(path) ? Glyphs.Templates.Load(path) : null; }
        _asm = new AssemblyUi(_p, _cat, _st, _o.QueueCap, _p.GlyphFile == null ? null : Tpl(_p.GlyphFile));
        _reader = new AmmoReader(_p, _cat, _asm, Tpl("glyphs_count.json"));
        LoadGoal();
    }

    void LoadGoal()
    {
        if (_o.FixedGoal != null) { _goal = new(_o.FixedGoal); return; }
        _goalStamp = GoalList.Stamp;
        var g = GoalList.Read(_cat.Has, k => Log.Fill($"list.json: '{k}' is not a known item - skipped"));
        if (g == null) { Log.Fill("list.json missing or unreadable - keeping current targets"); return; }
        _goal = g;
    }

    bool GoalChanged => _o.FixedGoal == null && GoalList.Stamp != _goalStamp;

    /// <summary>Reads every catalog item (not just the targets) - what /ammo and the "ammo" tool use.</summary>
    public ScanResult ScanAll(IReadOnlyCollection<string> keys = null)
    {
        var t0 = DateTime.Now;
        try { return new ScanResult(t0, DateTime.Now, _reader.Read(keys ?? _cat.Items.Select(i => i.Key).ToList(), scan: true), null); }
        catch (Exception e) when (e is not OperationCanceledException and not AbortedException) { return new ScanResult(t0, DateTime.Now, null, e.Message); }
    }

    void DoScan()
    {
        var waiters = ScanRequests.Take(); if (waiters.Count == 0) return;
        Log.Fill("scan requested (/ammo)");
        var r = ScanAll(); foreach (var w in waiters) w.TrySetResult(r);
        Log.Fill("scan done: " + (r.Error != null ? "ERROR " + r.Error : "all items read"));
    }

    void Publish() => _st.Publish(_goal, _cat);

    /// <summary>Runs until cancelled or a fatal error. Fatal errors are logged with a screenshot and rethrown so the supervisor can recover.</summary>
    public void Run()
    {
        try { Loop(); }
        catch (Exception e) when (e is not OperationCanceledException and not AbortedException)
        {
            Log.Fill("FATAL: " + e.Message); Log.Fill("  at " + string.Join(" | ", (e.StackTrace ?? "").Split('\n').Take(4).Select(s => s.Trim())));
            try { Roblox.LogHealth("at crash"); var f = Path.Combine(AppPaths.Logs, $"crash_{DateTime.Now:MMdd_HHmmss}.png"); Display.SaveDesktop(f); Log.Fill("  screenshot: " + f); } catch { }
            throw;
        }
    }

    void Loop()
    {
        Log.Fill($"profile {Roblox.ClientKey} ({_p.Note})");
        Log.Fill("START goal: " + string.Join(' ', _goal.OrderBy(k => k.Key).Select(k => $"{k.Key}={k.Value}")));
        for (int cycle = 1; ; cycle++)
        {
            if (GoalChanged) { Log.Fill("list.json changed - reloading targets"); LoadGoal(); }
            DoScan();
            if (_goal.Count == 0) { _prevSent = 0; _asm.EnsureClosed(); if (_o.Dry) return; IdleUntilGoalChanges("no targets yet - add some with /add in Discord or edit list.json"); continue; }
            _st.Cycle = cycle; _st.Phase = "reading ammo"; Publish();
            var keys = _goal.Keys.ToList();
            var cnt = _reader.Read(keys);
            var missing = keys.Where(k => !cnt.ContainsKey(k)).ToList();
            if (missing.Count > 0)
            {
                Log.Fill($"could not read: {string.Join(',', missing)} - retrying"); cnt = _reader.Read(keys);
                missing = keys.Where(k => !cnt.ContainsKey(k)).ToList();
                if (missing.Count > 0) throw new InvalidOperationException($"OCR cannot read {string.Join(',', missing)}");
            }
            var need = new Dictionary<string, int>(); foreach (var k in keys) if (_goal[k] > cnt[k]) need[k] = _goal[k] - cnt[k];
            _st.Have = new(cnt); _st.Queued = new(); Publish();
            foreach (var k in keys) _reader.LastKnown[k] = cnt[k];
            int tot = keys.Sum(k => cnt[k]);
            if (cycle > 1 && _prevSent > 0 && tot - _prevTot < 0.5 * _prevSent)
            {
                Log.Fill($"ammo rose only {tot - _prevTot} after ordering ~{_prevSent} - out of cash? waiting 60s"); _st.Phase = "waiting for cash"; Publish(); _asm.EnsureClosed(); RunControl.Nap(60_000);
            }
            _prevTot = tot;
            Log.Fill($"cycle {cycle} have: " + string.Join(' ', keys.OrderBy(k => k).Select(k => $"{k}={cnt[k]}/{_goal[k]}")));
            if (need.Count == 0)
            {
                Log.Fill("ALL TARGETS REACHED - anti idle running, use discord bot to queue more"); _asm.EnsureClosed();
                if (_o.Dry) return;
                IdleUntilGoalChanges("anti idle running, use discord bot to queue more"); continue;
            }
            if (_o.Dry) { Log.Fill("DRY need: " + string.Join(' ', need.Select(n => $"{n.Key}={n.Value}"))); return; }

            _st.Phase = "ordering"; Publish();
            var cash = _asm.ReadCash(); if (cash != null) _st.Cash = cash;      // menus are closed here (needed for hud mode); display only
            _asm.Open();
            // ONE item per cycle, in priority order: finish its whole goal before moving to the next (each cycle re-reads the real ammo)
            var k0 = Priority.Where(need.ContainsKey).Concat(_cat.Items.Select(i => i.Key).Where(k => need.ContainsKey(k) && !Priority.Contains(k))).First();
            int take = Math.Min(need[k0], _o.ChunkPerItem);
            Log.Fill($"  {k0} : ordering {take} (still need {need[k0]})");
            _prevSent = _asm.Order(_cat.Find(k0), take, Publish, () => { if (GoalChanged) { Log.Fill("list.json changed - reloading targets"); LoadGoal(); } return _goal.ContainsKey(k0); }, DoScan, _reader.CountNow, _goal[k0]);
            if (_prevSent == 0 && !ScanRequests.Waiting) { Log.Fill("nothing could be ordered this cycle, waiting 60s"); _asm.EnsureClosed(); RunControl.Nap(60_000); continue; }
            _st.Phase = "building (waiting for queue to empty)"; Publish();
            _asm.FinishQueue(Math.Max(60, 34 * _cat.Find(k0).Sec), Publish, DoScan);   // a full queue: 67 items on 2 lines
        }
    }

    /// <summary>Goals met (or none yet): stay alive doing only the anti-idle until list.json changes, a restart, or a scan request.</summary>
    void IdleUntilGoalChanges(string phase)
    {
        while (true)
        {
            _st.Phase = phase; Publish(); RunControl.Act(phase);
            for (int i = 0; i < 15; i++) { RunControl.StopCheck(); DoScan(); Thread.Sleep(2000); }   // 30 s; StopCheck also fires the anti-idle
            if (GoalChanged) { Log.Fill("list.json changed - reloading targets"); LoadGoal(); return; }
        }
    }
}
