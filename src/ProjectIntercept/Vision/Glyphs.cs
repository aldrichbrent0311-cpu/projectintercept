using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
using System.Text.Json;

namespace ProjectIntercept.Vision;

/// <summary>
/// Shape matching for text Windows OCR cannot read (lone digits such as "x8", the HUD cash font).
/// A thresholded bitmap is split into glyph boxes, each box is reduced to a 10x14 occupancy grid and compared with learned templates.
/// </summary>
public static class Glyphs
{
    public const int GW = 10, GH = 14, MaxDiff = 30;   // max 30 of 140 cells may differ

    public sealed record Glyph(Rectangle Box, string Bits);

    /// <summary>char -> bit strings learned from known text.</summary>
    public sealed class Templates
    {
        readonly Dictionary<string, string[]> _t;
        Templates(Dictionary<string, string[]> t) { _t = t; }
        public static Templates Load(string path) => new(JsonSerializer.Deserialize<Dictionary<string, string[]>>(File.ReadAllText(path)));
        public static Templates FromDictionary(Dictionary<string, string[]> t) => new(t);

        /// <summary>Text of the glyph row; '?' for a glyph that matches nothing.</summary>
        public string Match(IEnumerable<Glyph> glyphs)
        {
            var sb = new StringBuilder();
            foreach (var g in glyphs)
            {
                var best = '?'; var bd = MaxDiff + 1;
                foreach (var (ch, list) in _t) foreach (var t in list) { var d = Dist(g.Bits, t); if (d < bd) { bd = d; best = ch[0]; } }
                sb.Append(best);
            }
            return sb.ToString();
        }
    }

    public static int Dist(string a, string b) { int d = 0; for (int i = 0; i < Math.Min(a.Length, b.Length); i++) if (a[i] != b[i]) d++; return d; }

    /// <summary>Bright pixels -> black, everything else -> white (light text on a dark UI becomes black on white).</summary>
    public static void Threshold(Bitmap b, int t)
    {
        var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        var buf = new byte[d.Stride * b.Height]; System.Runtime.InteropServices.Marshal.Copy(d.Scan0, buf, 0, buf.Length);
        for (int i = 0; i + 3 < buf.Length; i += 4)
        {
            int l = (buf[i] * 114 + buf[i + 1] * 587 + buf[i + 2] * 299) / 1000; byte v = (byte)(l >= t ? 0 : 255);
            buf[i] = buf[i + 1] = buf[i + 2] = v; buf[i + 3] = 255;
        }
        System.Runtime.InteropServices.Marshal.Copy(buf, 0, d.Scan0, buf.Length); b.UnlockBits(d);
    }

    /// <summary>Glyph bit-grids, left to right, of a thresholded (black on white) bitmap.</summary>
    public static List<Glyph> Read(Bitmap b)
    {
        var res = new List<Glyph>();
        foreach (var r in Runs(b)) res.Add(new Glyph(r, Bits(b, r)));
        return res;
    }

    /// <summary>Splits a black-on-white bitmap into glyph boxes at empty columns (boxes narrower than 3 px are noise).</summary>
    public static List<Rectangle> Runs(Bitmap b)
    {
        var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var buf = new byte[d.Stride * b.Height]; System.Runtime.InteropServices.Marshal.Copy(d.Scan0, buf, 0, buf.Length); int stride = d.Stride; b.UnlockBits(d);
        var on = new bool[b.Width]; var ymin = new int[b.Width]; var ymax = new int[b.Width];
        for (int x = 0; x < b.Width; x++)
        {
            ymin[x] = int.MaxValue; ymax[x] = -1;
            for (int y = 0; y < b.Height; y++) if (buf[y * stride + x * 4] < 128) { on[x] = true; ymin[x] = Math.Min(ymin[x], y); ymax[x] = Math.Max(ymax[x], y); }
        }
        var res = new List<Rectangle>(); int x0 = -1;
        for (int x = 0; x <= b.Width; x++)
        {
            bool cur = x < b.Width && on[x];
            if (cur && x0 < 0) x0 = x;
            if (!cur && x0 >= 0)
            {
                int a = int.MaxValue, z = -1; for (int i = x0; i < x; i++) { a = Math.Min(a, ymin[i]); z = Math.Max(z, ymax[i]); }
                if (x - x0 >= 3) res.Add(new Rectangle(x0, a, x - x0, z - a + 1));
                x0 = -1;
            }
        }
        return res;
    }

    /// <summary>The glyph box normalised to a GW x GH grid, as a 0/1 string.</summary>
    public static string Bits(Bitmap b, Rectangle r)
    {
        var sb = new StringBuilder();
        for (int gy = 0; gy < GH; gy++)
            for (int gx = 0; gx < GW; gx++)
            {
                int x0 = r.X + gx * r.Width / GW, x1 = r.X + (gx + 1) * r.Width / GW, y0 = r.Y + gy * r.Height / GH, y1 = r.Y + (gy + 1) * r.Height / GH;
                if (x1 <= x0) x1 = x0 + 1; if (y1 <= y0) y1 = y0 + 1;
                int black = 0, tot = 0;
                for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) { tot++; if (b.GetPixel(x, y).R < 128) black++; }
                sb.Append(black * 2 > tot ? '1' : '0');
            }
        return sb.ToString();
    }
}
