using System.Net;
using System.Reflection;
using System.Text.Json.Nodes;

namespace ProjectIntercept.App;

/// <summary>Asks GitHub for the newest release. It only tells you and opens the page; it never downloads or replaces anything itself.</summary>
public static class Updater
{
    const string Repo = "penally/projectintercept";
    public static string ReleasePage => $"https://github.com/{Repo}/releases/latest";
    public static Version Current { get; } = Three(Assembly.GetExecutingAssembly().GetName().Version);

    public sealed record Result(bool Newer, bool Ok, string Text);

    public static async Task<Result> CheckAsync()
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) }; http.DefaultRequestHeaders.UserAgent.ParseAdd("ProjectIntercept");
            using var r = await http.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest");
            if (r.StatusCode == HttpStatusCode.NotFound) return new(false, false, $"v{Current} - no public release to compare with");   // GitHub answers 404 while the repo is private
            r.EnsureSuccessStatusCode();
            var tag = (string)JsonNode.Parse(await r.Content.ReadAsStringAsync())["tag_name"];
            return IsNewer(tag, Current) ? new(true, true, $"{tag} is available (you have v{Current})") : new(false, true, $"v{Current} is the latest");
        }
        catch (Exception e) { return new(false, false, $"v{Current} - could not check: {e.Message}"); }
    }

    public static bool IsNewer(string tag, Version current) => Version.TryParse((tag ?? "").TrimStart('v', 'V'), out var v) && Three(v) > current;
    static Version Three(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));
}
