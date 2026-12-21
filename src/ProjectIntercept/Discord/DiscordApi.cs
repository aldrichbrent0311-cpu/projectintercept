using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ProjectIntercept.Discord;

/// <summary>Minimal Discord REST v10 client. Discord rejects requests without a User-Agent (error 40333), so one is always sent.</summary>
public sealed class DiscordApi : IDisposable
{
    readonly HttpClient _http = new() { BaseAddress = new Uri("https://discord.com/api/v10/"), Timeout = TimeSpan.FromSeconds(30) };

    public DiscordApi(string token)
    {
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bot", token);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("DiscordBot (projectintercept, 0.1)");
    }

    public async Task<JsonNode> SendAsync(HttpMethod method, string path, object body = null, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(method, path);
        if (body != null) req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var res = await _http.SendAsync(req, ct);
        var text = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode) throw new HttpRequestException($"Discord {(int)res.StatusCode} on {method} {path}: {Trim(text)}");
        return string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text);
    }

    public Task<JsonNode> GetAsync(string path, CancellationToken ct = default) => SendAsync(HttpMethod.Get, path, null, ct);

    static string Trim(string s) => s.Length > 200 ? s[..200] : s;

    /// <summary>The bot token never appears in an error: only the status and Discord's own message are kept.</summary>
    public void Dispose() => _http.Dispose();
}
