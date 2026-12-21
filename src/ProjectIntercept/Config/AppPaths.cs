namespace ProjectIntercept.Config;

/// <summary>Where the app keeps its files. Everything the user may edit or that holds secrets lives in the data folder, never next to the exe.</summary>
public static class AppPaths
{
    /// <summary>%APPDATA%\ProjectIntercept (override with the PROJECTINTERCEPT_HOME environment variable).</summary>
    public static string Data { get; } = Ensure(Environment.GetEnvironmentVariable("PROJECTINTERCEPT_HOME")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ProjectIntercept"));

    /// <summary>Read-only files shipped with the exe: screen profiles, item catalog, digit templates.</summary>
    public static string Assets { get; } = Path.Combine(AppContext.BaseDirectory, "Assets");

    public static string Walks => Ensure(Path.Combine(Data, "walks"));
    public static string Logs => Ensure(Path.Combine(Data, "logs"));
    public static string Settings => Path.Combine(Data, "settings.json");
    public static string ListFile => Path.Combine(Data, "list.json");
    public static string NeedsHuman => Path.Combine(Data, "needs_human.txt");
    public static string Heartbeat => Path.Combine(Data, "watch.hb");
    public static string WatcherHeartbeat => Path.Combine(Data, "watcher.hb");
    public static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "ProjectIntercept.exe");

    /// <summary>A shipped asset, or the user's own copy in the data folder if they dropped one there.</summary>
    public static string Asset(string name)
    {
        var user = Path.Combine(Data, name);
        return File.Exists(user) ? user : Path.Combine(Assets, name);
    }

    static string Ensure(string dir) { Directory.CreateDirectory(dir); return dir; }
}
