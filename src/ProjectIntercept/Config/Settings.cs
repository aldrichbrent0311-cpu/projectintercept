using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ProjectIntercept.Config;

/// <summary>User settings written by the setup wizard (settings.json). The Discord token is stored encrypted for this Windows user (DPAPI), never in plain text.</summary>
public sealed class Settings
{
    public string PrivateServerName { get; set; } = "";
    public string PrivateServerLink { get; set; } = "";   // optional: a private server link (works for servers you do not own)
    public bool UseClaudeWatcher { get; set; } = true;
    public bool WalkRecorded { get; set; }
    public bool SetupDone { get; set; }
    public DiscordSettings Discord { get; set; } = new();

    public sealed class DiscordSettings
    {
        public bool Enabled { get; set; } = true;
        public string TokenProtected { get; set; } = "";   // base64 DPAPI blob
        public string GuildId { get; set; } = "";
        public string ChannelName { get; set; } = "";
        public string ChannelId { get; set; } = "";
        public string OwnerId { get; set; } = "";          // pinged when a human is needed; the only user allowed to run /add and /ammo

        [JsonIgnore]
        public string Token
        {
            get
            {
                if (string.IsNullOrEmpty(TokenProtected)) return "";
                try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(TokenProtected), null, DataProtectionScope.CurrentUser)); }
                catch { return ""; }
            }
            set => TokenProtected = string.IsNullOrEmpty(value) ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser));
        }

        [JsonIgnore] public bool Ready => Enabled && Token.Length > 0 && GuildId.Length > 0 && ChannelId.Length > 0;
    }

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(AppPaths.Settings)) ?? new Settings(); }
        catch { return new Settings(); }
    }

    public void Save() => File.WriteAllText(AppPaths.Settings, JsonSerializer.Serialize(this, Json));
}
