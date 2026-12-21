using System.Drawing;
using System.Drawing.Drawing2D;
using ProjectIntercept.Game;

namespace ProjectIntercept.Vision;

/// <summary>Anything that floats over the game (the status window) and must get out of the way of a screenshot.</summary>
public interface IOverlay
{
    Rectangle? Bounds { get; }
    void SetHidden(bool hidden);
}

/// <summary>Screenshots of the Roblox client area (screen capture only) and OCR on them.</summary>
public static class Display
{
    public static IOverlay Overlay;

    public static Bitmap Capture(int x, int y, int w, int h)
    {
        var bmp = new Bitmap(w, h);
        using var g = Graphics.FromImage(bmp); g.CopyFromScreen(x + Roblox.OX, y + Roblox.OY, 0, 0, bmp.Size);
        return bmp;
    }

    static Bitmap Scaled(Bitmap src, double scale)
    {
        var bmp = new Bitmap((int)(src.Width * scale), (int)(src.Height * scale));
        using var g = Graphics.FromImage(bmp); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(src, 0, 0, bmp.Width, bmp.Height);
        return bmp;
    }

    /// <summary>Region -> upscaled, thresholded (black text on white) bitmap, for glyph matching.</summary>
    public static Bitmap Shot(int x, int y, int w, int h, int scale = 4, int thresh = 140)
    {
        RunControl.Act("READ: screenshot + digit match");
        Roblox.Focus(); Thread.Sleep(300);
        using var src = Capture(x, y, w, h); var bmp = Scaled(src, scale);
        if (thresh > 0) Glyphs.Threshold(bmp, thresh);
        return bmp;
    }

    /// <summary>OCR of a region given in client coordinates, upscaled by <paramref name="scale"/>. Hides the status window first if it is in the way.</summary>
    public static List<OcrWord> Read(int x, int y, int w, int h, int scale = 2)
    {
        RunControl.Act($"READ: screenshot + OCR of region ({x},{y} {w}x{h})");
        Roblox.Focus(); Thread.Sleep(400);
        var o = Overlay?.Bounds; bool hid = false;
        if (o is Rectangle r && r.IntersectsWith(new Rectangle(x + Roblox.OX, y + Roblox.OY, w, h)))
        { Overlay.SetHidden(true); hid = true; Thread.Sleep(400); Log.Fill("status window was over the OCR region - hid it"); }
        Bitmap src;
        try { src = Capture(x, y, w, h); } finally { if (hid) Overlay.SetHidden(false); }
        using (src) using (var big = Scaled(src, scale)) return Ocr.Recognize(big, x, y, scale);
    }

    public static string Text(IEnumerable<OcrWord> words) => string.Join(' ', words.Select(w => w.Text));

    /// <summary>Whole virtual desktop, for crash and needs-human screenshots.</summary>
    public static void SaveDesktop(string path)
    {
        var b = System.Windows.Forms.SystemInformation.VirtualScreen;
        using var bmp = new Bitmap(b.Width, b.Height); using var g = Graphics.FromImage(bmp); g.CopyFromScreen(b.X, b.Y, 0, 0, bmp.Size); bmp.Save(path);
    }
}
