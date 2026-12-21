using ProjectIntercept.Config;

namespace ProjectIntercept.Discord;

/// <summary>What the Start checklist checks: token, server and channel name -> channel id, and who owns the bot.</summary>
public static class DiscordSetup
{
    public sealed record Result(bool Ok, string Message, string BotName = null, string ChannelId = null, string OwnerId = null);

    public static async Task<Result> TestAsync(string token, string guildId, string channelName)
    {
        try
        {
            using var api = new DiscordApi(token);
            var me = await api.GetAsync("users/@me"); var bot = me?["username"]?.ToString();
            var app = await api.GetAsync("oauth2/applications/@me"); var owner = app?["owner"]?["id"]?.ToString();
            try { await api.GetAsync($"guilds/{guildId}"); } catch (Exception e) { return new Result(false, $"Bot '{bot}' is valid but cannot see server {guildId}. Invite it to the server first. ({e.Message})", bot); }
            var channels = await api.GetAsync($"guilds/{guildId}/channels");
            var name = (channelName ?? "").Trim().TrimStart('#');
            var ch = channels?.AsArray().FirstOrDefault(c => (int?)c?["type"] == 0 && string.Equals(c?["name"]?.ToString(), name, StringComparison.OrdinalIgnoreCase));
            if (ch == null) return new Result(false, $"Bot '{bot}' is in the server but there is no text channel named '{name}'.", bot, null, owner);
            return new Result(true, $"OK: bot '{bot}', channel #{name} found.", bot, ch["id"]?.ToString(), owner);
        }
        catch (HttpRequestException e) when (e.Message.StartsWith("Discord 401")) { return new Result(false, "Discord rejected the bot token - paste it again in Settings"); }
        catch (Exception e) { return new Result(false, "Discord check failed: " + e.Message); }
    }

    public static async Task<string> SendTestMessageAsync(Settings.DiscordSettings d)
    {
        try { using var api = new DiscordApi(d.Token); await api.SendAsync(HttpMethod.Post, $"channels/{d.ChannelId}/messages", new { content = "Project Intercept is connected." }); return "Test message sent."; }
        catch (Exception e) { return "Could not send: " + e.Message; }
    }

}
