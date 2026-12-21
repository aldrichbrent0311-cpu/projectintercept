using System.Drawing;
using System.Drawing.Imaging;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace ProjectIntercept.Vision;

/// <summary>One recognised word. X/Y/L/R are in Roblox client coordinates (centre, left edge, right edge).</summary>
public sealed record OcrWord(string Text, string Line, double X, double Y, double L, double R);

/// <summary>Windows' built-in OCR (Windows.Media.Ocr). Runs locally on a screenshot; nothing is sent anywhere.</summary>
public static class Ocr
{
    static readonly OcrEngine Engine = OcrEngine.TryCreateFromUserProfileLanguages();

    public static bool Available => Engine != null;

    public static List<OcrWord> Recognize(Bitmap bmp, int x, int y, double scale)
    {
        using var ms = new MemoryStream(); bmp.Save(ms, ImageFormat.Png); ms.Position = 0;
        using var ras = System.IO.WindowsRuntimeStreamExtensions.AsRandomAccessStream(ms);
        var dec = BitmapDecoder.CreateAsync(ras).AsTask().GetAwaiter().GetResult();
        using var sb = dec.GetSoftwareBitmapAsync().AsTask().GetAwaiter().GetResult();
        var res = Engine.RecognizeAsync(sb).AsTask().GetAwaiter().GetResult();
        var words = new List<OcrWord>();
        foreach (var line in res.Lines)
            foreach (var w in line.Words)
            {
                var b = w.BoundingRect;
                words.Add(new OcrWord(w.Text, line.Text, x + (b.X + b.Width / 2) / scale, y + (b.Y + b.Height / 2) / scale, x + b.X / scale, x + (b.X + b.Width) / scale));
            }
        return words;
    }
}
