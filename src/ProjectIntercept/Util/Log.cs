using ProjectIntercept.Config;

namespace ProjectIntercept;

/// <summary>Two timestamped logs (fill = what the filler is doing, events = supervisor/Discord), kept in memory for the UI and Discord embed and appended to files.</summary>
public static class Log
{
    static readonly object Gate = new();
    static readonly List<string> FillRing = new(), EventRing = new();

    public static void Fill(string msg) => Write(FillRing, "fill.log", msg);
    public static void Event(string msg) => Write(EventRing, "events.log", msg);

    public static string[] FillTail(int n) { lock (Gate) return FillRing.TakeLast(n).ToArray(); }
    public static string[] EventTail(int n) { lock (Gate) return EventRing.TakeLast(n).ToArray(); }

    static void Write(List<string> ring, string file, string msg)
    {
        var line = $"{DateTime.Now:HH:mm:ss} {msg}";
        lock (Gate)
        {
            ring.Add(line); if (ring.Count > 500) ring.RemoveRange(0, 100);
            try { File.AppendAllText(Path.Combine(AppPaths.Logs, file), line + Environment.NewLine); } catch { /* a locked log must never stop the run */ }
        }
    }
}
