using System.Text.RegularExpressions;
using ProjectIntercept.Vision;

namespace ProjectIntercept.Game;

/// <summary>
/// Reads how much of each item you own from Field Inventory (B). Names come from Windows OCR; counts are matched by SHAPE because
/// Windows OCR cannot read a lone digit ("x8"). A count that cannot be read is never guessed as 0 - it throws and the cycle is retried.
/// </summary>
public sealed class AmmoReader
{
    static readonly string[] OriginalKeys = { "GRAD", "PAC3", "THAAD", "S400", "AMRAAM", "IRIS", "TAMIR" };
    static readonly Regex CountWord = new(@"^[^\d\s]?(\d{1,6})$", RegexOptions.Compiled);
    static readonly Regex TileCountRx = new(@"^\?{0,3}x(\d{1,7})$", RegexOptions.Compiled);   // stray '?' glyphs at the tile edge are ignored

    readonly ScreenProfile _p; readonly Catalog _cat; readonly AssemblyUi _asm; readonly Glyphs.Templates _tileTpl;
    readonly HashSet<string> _seen = new(); Dictionary<string, int> _lastScan = new();
    public readonly Dictionary<string, int> LastKnown = new();

    public AmmoReader(ScreenProfile p, Catalog cat, AssemblyUi asm, Glyphs.Templates tileTemplates) { _p = p; _cat = cat; _asm = asm; _tileTpl = tileTemplates; }

    bool ShapeMode => _p.Scale == 1.0 && _tileTpl != null;

    /// <summary>Two identical consecutive reads are required.</summary>
    public Dictionary<string, int> Read(IReadOnlyCollection<string> keys, bool scan = false)
    {
        Dictionary<string, int> prev = null;
        for (int i = 0; i < 5; i++)
        {
            var cur = ReadOnce(keys, scan); if (scan) return _lastScan = cur;   // /ammo: one look, so the queue does not run dry meanwhile
            if (prev != null && keys.All(k => cur.TryGetValue(k, out var a) == prev.TryGetValue(k, out var b) && a == b)) return cur;
            // items still finishing while we read: every count readable and only a little higher than last time is good enough
            if (i >= 2 && prev != null && StillRising(keys, prev, cur)) { Log.Fill("  counts still rising (queue is building) - using the latest"); return cur; }
            prev = cur;
        }
        throw new InvalidOperationException("ammo OCR never stable");
    }

    /// <summary>Real count of ONE item while the queue keeps building: one quick look. Null if it could not be read.</summary>
    public int? CountNow(string key)
    {
        LastKnown.Remove(key, out var known);   // no last-known fallback: only a real reading counts
        try { return ReadOnce(new[] { key }).TryGetValue(key, out var n) && n > 0 ? n : null; } finally { if (known > 0) LastKnown[key] = known; }
    }

    internal static bool StillRising(IEnumerable<string> keys, Dictionary<string, int> prev, Dictionary<string, int> cur) =>
        keys.All(k => prev.TryGetValue(k, out var a) && cur.TryGetValue(k, out var b) && b >= a && b - a <= 80);

    Dictionary<string, int> ReadOnce(IReadOnlyCollection<string> keys, bool scan = false)
    {
        _seen.Clear(); _asm.EnsureClosed(); Input.Press("B");
        if (!_asm.Has(_p.InvTitle, "INVENTORY")) throw new InvalidOperationException("Field Inventory did not open");
        var got = new Dictionary<string, int>(); var ar = _p.AmmoRect; var sc = _p.AmmoScroll;
        foreach (var tab in new[] { "AMMO", "STRIKE", "AIRDEF" })   // drones live on STRIKE, Ground Interceptor on AIR DEFENSE, the rest on AMMO
        {
            var tkeys = keys.Where(k => _cat.Find(k).InvTab == tab).ToList(); if (tkeys.Count == 0) continue;
            var tx = tab == "AMMO" ? _p.InvAmmo : tab == "STRIKE" ? _p.InvStrike : _p.InvAirDef;
            if (tx == null) throw new InvalidOperationException($"profile {Roblox.ClientKey} cannot read the inventory {tab} tab");
            Input.Click(tx[0], tx[1]); Thread.Sleep(700); int si = 0;
            foreach (var ocrScale in new[] { 3, 4, 2 })   // extra OCR scales only while something is still missing
            {
                Input.Scroll(sc[0], sc[1], 6000); string prevSig = null;
                for (int row = 0; row < 16; row++)         // one inventory row per scroll notch; stop when the view stops changing (end of list)
                {
                    var w = Display.Read(ar[0], ar[1], ar[2], ar[3], ocrScale); Parse(w, got, tkeys);
                    if (tkeys.All(got.ContainsKey)) break;   // everything found: no need to scroll on
                    var sig = Display.Text(w); if (sig == prevSig) break; prevSig = sig;
                    Input.Scroll(sc[0], sc[1], _p.ScrollStep);
                }
                var unres = tkeys.Where(k => !got.ContainsKey(k) && !_seen.Contains(k)).ToList();
                if (unres.Count == 0 || (scan && unres.All(k => _lastScan.TryGetValue(k, out var z) && z == 0)) || (   // last scan: still none of it = no second look
                    !unres.Any(k => OriginalKeys.Contains(k)) && si >= 1)) break;   // not-owned items: two scales must both miss the tile before we call it 0
                si++;
            }
        }
        foreach (var k in keys.Where(k => !got.ContainsKey(k) && !_seen.Contains(k) && !OriginalKeys.Contains(k)))
        {
            if (LastKnown.TryGetValue(k, out var lk) && lk > 0) { got[k] = lk; Log.Fill($"  {k} tile not found - using last known {lk}"); }
            else { got[k] = 0; Log.Fill($"  {k}: no tile in the inventory - counted as 0"); }
        }
        foreach (var k in keys.Where(k => !got.ContainsKey(k) && _seen.Contains(k)))   // tile name visible but the count unreadable
        {
            if (LastKnown.TryGetValue(k, out var lk) && lk >= 10) { got[k] = lk; Log.Fill($"  {k} count unreadable - using last known {lk}"); }
            else if (ShapeMode) Log.Fill($"  {k} count unreadable - leaving it unread (retry, never guess 0)");
            else { got[k] = 0; Log.Fill($"  {k} count unreadable (single digit, <10) - counted as 0"); }
        }
        _asm.EnsureClosed();
        return got;
    }

    /// <summary>S-400 and S-500 tiles are both "&lt;x&gt; INTERCEPTOR" and OCR garbles the number differently each time, so classify by the text before INTERCEPTOR.</summary>
    internal static bool IsS4S5(string key, string line)
    {
        if (Regex.IsMatch(line, @"THAA|ARROW|GROUND|^\s*INTERCEPTOR", RegexOptions.IgnoreCase)) return false;
        var pre = Regex.Replace(line, @"\s*INTERCEPTOR.*$", "", RegexOptions.IgnoreCase).ToLowerInvariant();
        return key == "S500" ? Regex.IsMatch(pre, @"[s5g]\W?[s5][o0]{2}$") : Regex.IsMatch(pre, @"(4|z\W?)\W*[o0]{2}$");
    }

    void Parse(List<OcrWord> words, Dictionary<string, int> into, IEnumerable<string> keys)
    {
        double sc = _p.Scale;
        foreach (var key in keys)
        {
            var it = _cat.Find(key);
            var nameWords = key is "S400" or "S500"
                ? words.Where(w => w.Text.Equals("INTERCEPTOR", StringComparison.OrdinalIgnoreCase) && IsS4S5(key, w.Line)).ToList()
                : words.Where(w => it.Ammo.IsMatch(w.Text)).ToList();
            foreach (var nw in nameWords)
            {
                if (!ShapeMode) _seen.Add(key);   // shape mode: only "seen" once the tile is low enough to read, so a clipped tile cannot stop the extra scale passes
                // the count sits top-right of the name: the "x123" word up-and-right of the name-line centre
                var ctr = words.Where(w => w.Line == nw.Line && Math.Abs(w.Y - nw.Y) < 8).Average(w => w.X);
                var c = words.Where(w => CountWord.IsMatch(w.Text) && w.X - ctr > -15 * sc && w.X - ctr < 80 * sc && nw.Y - w.Y > 15 * sc && nw.Y - w.Y < 80 * sc)
                             .OrderBy(w => nw.Y - w.Y).FirstOrDefault();
                if (ShapeMode)
                {
                    if (nw.Y < 420) continue;     // clipped at the top of the list; it will be fully visible in another scroll position
                    _seen.Add(key);
                    var gc = ReadTileCount(ctr, nw.Y);
                    if (gc != null) { if (!into.ContainsKey(key)) into[key] = gc.Value; continue; }
                }
                if (c == null && !into.ContainsKey(key))   // name seen but the count dropped by OCR: zoom into the spot above the name
                {
                    var t = Display.Read((int)(ctr - 25 * sc), (int)(nw.Y - 62 * sc), (int)(110 * sc), (int)(50 * sc), 6).LastOrDefault(w => CountWord.IsMatch(w.Text));
                    if (t != null) into[key] = int.Parse(Regex.Match(t.Text, @"(\d+)$").Groups[1].Value);
                }
                if (c != null && !into.ContainsKey(key)) into[key] = int.Parse(Regex.Match(c.Text, @"(\d+)$").Groups[1].Value);
            }
        }
    }

    /// <summary>Count on an inventory tile ("x8") by shape. Null if it cannot be matched.</summary>
    int? ReadTileCount(double ctr, double y)
    {
        for (int i = 0; i < 2; i++)
        {
            using var bmp = Display.Shot((int)Math.Round(ctr + 2), (int)Math.Round(y - 46), 66, 30, 4, 190);
            var m = TileCountRx.Match(_tileTpl.Match(Glyphs.Read(bmp)));
            if (m.Success) return int.Parse(m.Groups[1].Value);
        }
        return null;
    }
}
