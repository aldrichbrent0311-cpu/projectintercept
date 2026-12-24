namespace ProjectIntercept.Game;

/// <summary>
/// The real build speed, measured from how fast the queue number drops between two reads with no clicks in between.
/// Changes <see cref="ItemDef.Sec"/> (in memory only) when two measurements in a row agree, so one bad OCR read changes nothing.
/// </summary>
public sealed class BuildClock
{
    readonly ItemDef _a; int? _last; double _t, _dt, _cand; int _built; readonly List<(int n, double s)> _hist = new();
    public BuildClock(ItemDef a) { _a = a; }

    /// <summary>Seconds per item over the last ~16 builds; null until something was measured. Drives the time left.</summary>
    public double? Live { get; private set; }

    /// <summary>The queue right after ordering.</summary>
    public void Mark(int? q, double t) { _last = q; _t = t; }

    /// <summary>The queue after a wait. True if the build time was changed.</summary>
    public bool Read(int q, double t)
    {
        int from = _last ?? 0; double el = t - _t, obs; Mark(q, t);
        if (from <= 0) return false;
        if (q > from) { _built = 0; _dt = 0; _hist.Clear(); return false; }    // misread
        if (q == 0)                                                            // ran dry (or misread): only says "at least this fast", so at most halve per step
        {
            _built = 0; _dt = 0; obs = el * 2 / from;
            if (from < 8 || obs >= 0.8 * _a.Sec) return false;
            obs = Math.Max(obs, _a.Sec / 2);
        }
        else
        {
            if (el * 2 >= (from - q) * _a.Sec / 5)                             // a drop 5x too fast is a misread
            {
                _hist.Add((from - q, el)); while (_hist.Sum(h => h.n) - _hist[0].n >= 16) _hist.RemoveAt(0);
                int n = _hist.Sum(h => h.n); if (n >= 4) Live = Math.Round(_hist.Sum(h => h.s) * 2 / n, 2);
            }
            _built += from - q; _dt += el; if (_built < 16) return false;      // fewer is too coarse: 2 lines finish in pairs
            obs = _dt * 2 / _built; _built = 0; _dt = 0;
        }
        if (Math.Abs(obs / _a.Sec - 1) <= 0.2) { _cand = 0; return false; }
        if (_cand <= 0 || Math.Max(obs, _cand) / Math.Min(obs, _cand) > 1.3) { _cand = obs; return false; }
        _a.Sec = Math.Max(0.1, Math.Round((obs + _cand) / 2, 1)); _cand = 0; return true;
    }
}
