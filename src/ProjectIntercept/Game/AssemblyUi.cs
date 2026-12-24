using System.Text.RegularExpressions;
using ProjectIntercept.Vision;

namespace ProjectIntercept.Game;

/// <summary>The Rocket Works "Assembly Control" menu: open/close, find an Assemble button, read the build queue, order items, read cash.</summary>
public sealed class AssemblyUi
{
    readonly ScreenProfile _p; readonly Catalog _cat; readonly FillStatus _st;
    readonly Glyphs.Templates _cashTpl;
    double _checkSec = 80;   // how long the last ammo check took
    Action<int> _queueSeen;   // every queue read with no clicks since the last one: new speed, new counts, new time left
    public int QueueCap { get; }

    public AssemblyUi(ScreenProfile p, Catalog cat, FillStatus status, int queueCap, Glyphs.Templates cashTemplates)
    { _p = p; _cat = cat; _st = status; QueueCap = queueCap; _cashTpl = cashTemplates; }

    public bool Has(int[] rect, string rx) => Regex.IsMatch(Display.Text(Display.Read(rect[0], rect[1], rect[2], rect[3], 3)), rx, RegexOptions.IgnoreCase);

    /// <summary>Closes whatever panel is covering the screen (assembly menu, inventory, building card, War Room, placement mode).</summary>
    public void EnsureClosed()
    {
        for (int i = 0; i < 6; i++)
        {
            if (_p.FactoryRect != null && Has(_p.FactoryRect, @"FACTORY|YOUR\s*BUILDING|PICK\s*UP|HEALTH")) { Input.Click(_p.FactoryX[0], _p.FactoryX[1]); continue; }   // building card opens when a click lands on the factory
            if (Has(new[] { (Roblox.CW - 520) / 2, 17, 520, 36 }, @"ROTATE|X\s*CANCEL")) { Input.Press("X"); continue; }                                                        // a hotbar item is in placement mode
            if (Has(new[] { 20, 77, 200, 45 }, @"\bROOM\b|TO\s*LAUNCH\s*YOUR")) { Input.Press("G"); continue; }                                                     // War Room panel left open
            if (Has(_p.AsmTitle, @"ASSEMBLY\s*CONTROL")) { Input.Click(_p.AsmX[0], _p.AsmX[1]); continue; }
            if (Has(_p.InvTitle, "INVENTORY")) { Input.Click(_p.InvX[0], _p.InvX[1]); continue; }
            return;
        }
    }

    public void Open()
    {
        EnsureClosed(); Input.Press("E");
        if (!Has(_p.AsmTitle, @"ASSEMBLY\s*CONTROL")) throw new InvalidOperationException("Assembly Control did not open (stand at the Rocket Works)");
    }

    /// <summary>Cash from the leaderboard ("46.8M") or the big HUD number (shape-matched). Null if unreadable; display only.</summary>
    public double? ReadCash()
    {
        if (_p.CashMode == "none" || _p.CashRect == null) return null;
        var r = _p.CashRect;
        if (_p.CashMode == "board")
        {
            var m = Regex.Match(Display.Text(Display.Read(r[0], r[1], r[2], r[3], 3)), @"(\d+(?:\.\d+)?)\s*([MBK])", RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            return double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) * m.Groups[2].Value.ToUpperInvariant() switch { "M" => 1e6, "B" => 1e9, _ => 1e3 };
        }
        if (_cashTpl == null) return null;
        for (int i = 0; i < 3; i++)   // a glyph that matches no template: read again
        {
            using var bmp = Display.Shot(r[0], r[1], r[2], r[3], 4, _p.CashThresh);
            var txt = _cashTpl.Match(Glyphs.Read(bmp)); var digits = Regex.Replace(txt, "[^0-9]", "");
            if (!txt.Contains('?') && digits.Length >= 4) return double.Parse(digits);
            Thread.Sleep(700);
        }
        return null;
    }

    /// <summary>Navigates to the item's tab / sub-tab / ballistic filter, scrolls until its Assemble button shows, returns the button centre.</summary>
    public (int x, int y) FindButton(ItemDef a)
    {
        var tab = a.Tab == Division.Attack ? _p.TabAttack : _p.TabDefense; Input.Click(tab[0], tab[1]);
        if (a.Tab == Division.Attack)
        {
            if (a.Group != "rockets" && _p.SubX == null) throw new InvalidOperationException($"profile {Roblox.ClientKey} has no sub-tab positions: only rockets can be built at this window size");
            var sx = _p.SubX != null ? _p.SubX[a.Group] : _p.SubRockets[0];
            Input.Click(sx, _p.SubRockets[1]); Thread.Sleep(600);
            if (a.Pill != null) { Input.Scroll(_p.List[0], _p.List[1], 6000); Thread.Sleep(400); Input.Click(_p.PillX[a.Pill], _p.SubRockets[1] + _p.PillDY); Thread.Sleep(600); }   // the pill row scrolls with the list
        }
        Input.Scroll(_p.List[0], _p.List[1], 6000);
        var rx = new Regex("ASSEMBLE.*" + a.PatSource, RegexOptions.IgnoreCase); var cr = _p.CardRect;
        for (int i = 0; i < 30; i++)
        {
            var btn = Display.Read(cr[0], cr[1], cr[2], cr[3], 3).Where(w => rx.IsMatch(w.Line)).ToList();
            if (btn.Count > 0)
            {
                var x = (btn.Min(w => w.L) + btn.Max(w => w.R)) / 2; var y = btn.Average(w => w.Y);
                if (y > _p.BtnYMin && y < _p.BtnYMax) return ((int)Math.Round(x), (int)Math.Round(y));
            }
            Input.Scroll(_p.List[0], _p.List[1], _p.ScrollStep / 2);   // half step: a full step can jump over a whole card
        }
        throw new InvalidOperationException($"Assemble button for {a.Key} not found");
    }

    /// <summary>Waiting items in the queue: "IDLE" -> 0, "BUILDING . 22 MORE QUEUED" -> 22, null if unreadable.</summary>
    public int? ReadQueue()
    {
        bool sawBuild = false; var q = _p.QueueRect;
        foreach (var sc in new[] { 3, 2, 4, 3, 2 })   // the "N MORE QUEUED" number is sometimes dropped at one OCR scale
        {
            var t = Display.Text(Display.Read(q[0], q[1], q[2], q[3], sc));
            if (Regex.IsMatch(t, "IDLE", RegexOptions.IgnoreCase)) return 0;
            var m = Regex.Match(t, @"(\d+)\s*MORE", RegexOptions.IgnoreCase); if (m.Success) return int.Parse(m.Groups[1].Value);
            if (Regex.IsMatch(t, "BUILD", RegexOptions.IgnoreCase)) sawBuild = true;
        }
        return sawBuild ? 0 : null;   // BUILDING at every scale and never a number = nothing waiting beyond the 2 lines
    }

    /// <summary>Is the queue really building this item? Throws only if it clearly shows a DIFFERENT item.</summary>
    void VerifyCrafting(ItemDef a)
    {
        var q = _p.QueueRect; var t = Display.Text(Display.Read(q[0], q[1], q[2], q[3], 3));
        if (a.Pat.IsMatch(t)) { Log.Fill($"  verified: queue is building {a.Key}"); _st.Phase = $"crafting {a.Key} (verified)"; return; }
        var other = _cat.Items.Where(i => i.Key != a.Key && i.Pat.IsMatch(t)).Select(i => i.Key).ToList();
        if (other.Count > 0) throw new InvalidOperationException($"queue is building {string.Join(',', other)} but we ordered {a.Key} - stopping so nothing wrong is built (queue text: {t})");
        Log.Fill($"  (could not read the item name in the queue to verify {a.Key})");
    }

    static void NapOrScan(int ms)   // /ammo cuts the wait short
    {
        var end = Environment.TickCount64 + ms; long left;
        while (!ScanRequests.Waiting && (left = end - Environment.TickCount64) > 0) RunControl.Nap((int)Math.Min(2000, left));
    }

    /// <summary>Waits for the queue to empty; /ammo is answered straight away in between.</summary>
    public void FinishQueue(double sec, Action publish, Action scan)
    {
        while (true) { WaitIdle(sec, publish); if (!ScanRequests.Waiting) return; scan(); Open(); }
    }

    void WaitIdle(double sec, Action publish)
    {
        var deadline = Environment.TickCount64 + (long)((sec * 1.6 + 40) * 1000);
        NapOrScan((int)(Math.Clamp(sec * 0.6, 2, 20) * 1000));   // short first wait: we poll for IDLE, so a long limit costs nothing
        while (Environment.TickCount64 < deadline)
        {
            if (ScanRequests.Waiting) return;
            if (_p.CashMode == "board") { var c = ReadCash(); if (c != null) _st.Cash = c; }
            publish();
            var r = _p.QueueRect; var t = Display.Text(Display.Read(r[0], r[1], r[2], r[3], 3));
            if (Regex.IsMatch(t, "IDLE", RegexOptions.IgnoreCase)) return;
            var m = Regex.Match(t, @"(\d+)\s*MORE", RegexOptions.IgnoreCase); if (m.Success) _queueSeen?.Invoke(int.Parse(m.Groups[1].Value));
            NapOrScan(4000);
        }
        Log.Fill("queue did not report IDLE before timeout, continuing");
    }

    /// <summary>
    /// Orders <paramref name="total"/> of the item, keeping the queue topped up to <see cref="QueueCap"/> and never clicking more than the free slots.
    /// Returns how many it believes were accepted. It over-counts rather than under-counts so it cannot overbuild; the next ammo read catches any shortfall.
    /// </summary>
    public int Order(ItemDef a, int total, Action publish, Func<bool> wanted, Action scan, Func<string, int?> countNow, int goal)
    {
        _st.Queued = new(); _queueSeen = null;
        int sent = 0; var q0 = ReadQueue();
        if (q0 > 0)   // already building this item (restart): carry on, those count as ordered
        {
            var r = _p.QueueRect; var t = Display.Text(Display.Read(r[0], r[1], r[2], r[3], 3));
            if (a.Pat.IsMatch(t) && !_cat.Items.Any(i => i.Key != a.Key && i.Pat.IsMatch(t))) { sent = q0.Value; Log.Fill($"  queue is already building {a.Key} ({sent} waiting) - carrying on"); }
        }
        if (sent == 0 && q0 != 0) { Log.Fill($"  queue not empty before starting {a.Key} - waiting for it to finish first"); _st.Phase = "waiting for the old queue to finish"; publish(); FinishQueue(1700, publish, scan); }   // 65 of the slowest item (GBI 49.5 s, 2 lines) = ~27 min
        var (bx, by) = FindButton(a); int stalls = 0, check = sent; bool verified = false, topped = false; _st.Have.TryGetValue(a.Key, out var baseHave);
        var speed = new BuildClock(a); var clock = System.Diagnostics.Stopwatch.StartNew();
        _queueSeen = seen =>
        {
            var oldSec = a.Sec;
            if (speed.Read(seen, clock.Elapsed.TotalSeconds)) Log.Fill($"  {a.Key}: builds in ~{a.Sec}s each now, not {oldSec}s (measured from the queue)");
            if (speed.Live is double live) _st.Speed[a.Key] = live;
            _st.Queued[a.Key] = seen; _st.Have[a.Key] = baseHave + Math.Max(0, sent - seen); publish();
        };
        while (sent < total && stalls < 60)
        {
            if (!wanted()) { Log.Fill($"  {a.Key} is no longer on the list - no more orders"); break; }
            var qn = ReadQueue();
            if (qn == null) { RunControl.Nap(3000); stalls++; continue; }
            int q = qn.Value; _queueSeen(q);
            if (ScanRequests.Waiting && (topped || q >= QueueCap - 10))   // /ammo: the queue is topped up first, then no orders until the scan is done
            { Log.Fill("  /ammo asked - stopping orders to scan"); scan(); Open(); (bx, by) = FindButton(a); topped = false; continue; }
            int free = QueueCap - q;
            if (free <= 0) { NapOrScan((int)(a.Sec * 2000)); continue; }                       // full: wait for ~4 builds
            int n = Math.Min(free, total - sent); var sw = System.Diagnostics.Stopwatch.StartNew();
            Input.BurstClick(bx, by, n);
            Thread.Sleep(800); var q2 = ReadQueue(); speed.Mark(q2, clock.Elapsed.TotalSeconds);
            if (q2 == 0 && Has(new[] { (Roblox.CW - 560) / 2, 55, 560, 55 }, @"MOVE\s*TO\s*YOUR|CONTROL\s*DOOR"))   // "MOVE TO YOUR FACTORY CONTROL DOOR TO ASSEMBLE ROCKETS"
            { AppState.NotAtDoor = true; throw new InvalidOperationException("E-NOT-AT-DOOR too far from the factory door to build - the supervisor will walk there again"); }
            if (!verified) { VerifyCrafting(a); verified = true; }
            int drain = (int)Math.Ceiling(sw.Elapsed.TotalSeconds * 2 / a.Sec) + 2;                    // 2 lines: items that started/finished while we clicked and looked
            int acc = n;
            if (q2 is > 0 && q2 < q + n - drain) acc = Math.Max(0, q2.Value - q + drain);       // q2 = 0/IDLE only means it drained during the look: NOT a rejection by itself
            if (q2 == 0 && n > drain && Has(_p.QueueRect, "IDLE")) acc = 0;   // more than could have been built in that time, yet IDLE: nothing was accepted
            sent += acc;
            int pending = q2 ?? q + n;
            _st.Queued[a.Key] = pending; _st.Have[a.Key] = baseHave + Math.Max(0, sent - pending); _st.Phase = $"ordering {a.Key}  {sent}/{total}"; publish();
            if (ScanRequests.Waiting) topped = true;
            double lasts = pending * Math.Min(a.Sec, speed.Live ?? a.Sec) / 2;   // seconds until the queue is empty
            // after every queue's worth of orders: read the real ammo, if the queue outlasts the look (very fast items: only every 1000)
            if (sent - check >= QueueCap && (lasts >= 1.25 * _checkSec || sent - check >= 1000) && !ScanRequests.Waiting)
            {
                Log.Fill($"  {a.Key}: +{acc} (queue was {q}, now ~{pending})  {sent}/{total}");
                check = sent; var was = _st.Have[a.Key]; sw.Restart(); var real = countNow(a.Key); Open(); (bx, by) = FindButton(a); _checkSec = sw.Elapsed.TotalSeconds; qn = ReadQueue();
                if (qn == null) continue;
                q = qn.Value;
                if (real is int have)
                {
                    Log.Fill($"  {a.Key}: ammo check {have} (expected ~{was}), took {_checkSec:N0}s"); int left = sent + Math.Max(0, goal - have - q);
                    total = Math.Abs(have - was) <= 100 ? left : Math.Min(total, left);   // as expected: keep going to the goal without emptying the queue. A surprise can only order less until the next check agrees
                    baseHave = have + q - sent;
                }
                else Log.Fill($"  {a.Key}: ammo check could not read the count - carrying on");
                _queueSeen(q); continue;
            }
            if (acc < n) { stalls++; Log.Fill($"  {a.Key}: only ~{acc} of {n} accepted (queue {q} -> {q2}) - out of cash? waiting 10s"); NapOrScan(10_000); }
            else { stalls = 0; Log.Fill($"  {a.Key}: +{n} (queue was {q}, now ~{pending})  {sent}/{total}"); NapOrScan((int)(1000 * Math.Min(60, 0.25 * lasts))); }   // top up at 3/4 full: even at 3x the speed the lines never run dry
        }
        return sent;
    }
}
