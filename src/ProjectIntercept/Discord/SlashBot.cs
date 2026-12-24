using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ProjectIntercept.Config;
using ProjectIntercept.Game;

namespace ProjectIntercept.Discord;

/// <summary>
/// Slash commands over the Discord gateway (it only RECEIVES interactions; replies go out over REST).
/// /add &lt;division&gt; item total  - set a target in list.json (item is a dropdown with price and build time).
/// /ammo - scan the inventory now and show everything grouped by category.
/// /clear - remove every target from list.json.
/// All are owner-only.
/// </summary>
public sealed class SlashBot
{
    readonly Settings _s; DiscordApi _api; string _app; DateTime _catStamp;

    public SlashBot(Settings s) { _s = s; }

    // ------------------------------------------------------------------ command registration
    static object Leaf(string name, string desc, IEnumerable<JsonElement> items)
    {
        var choices = items.Take(25).Select(i => new { name = $"{i.GetProperty("name").GetString()}  -  ${i.GetProperty("price").GetDouble():N0}, {i.GetProperty("sec").GetDouble()}s each", value = i.GetProperty("key").GetString() }).ToArray();   // >25 choices would need autocomplete
        return new
        {
            type = 1, name, description = desc,
            options = new object[]
            {
                choices.Length > 0 ? new { type = 3, name = "item", description = "Which ammo", required = true, choices } : (object)new { type = 3, name = "item", description = "Which ammo", required = true },
                new { type = 4, name = "total", description = "TOTAL you want to have (not how many more)", required = true, min_value = 1 }
            }
        };
    }

    async Task RegisterAsync()
    {
        var c = Catalog.Current.Raw; var bal = c.GetProperty("ballistic");
        object Group(string n) => Leaf(n, "Attack: " + n, c.GetProperty(n).EnumerateArray());
        var add = new
        {
            name = "add", description = "Add an ammo target to the fill list",
            options = new object[]
            {
                Leaf("defense", "Defense missiles", c.GetProperty("defense").EnumerateArray()), Group("rockets"),
                new { type = 2, name = "ballistic", description = "Attack: ballistic", options = new[] { Leaf("standard", "Ballistic: standard", bal.GetProperty("standard").EnumerateArray()), Leaf("hypersonic", "Ballistic: hypersonic", bal.GetProperty("hypersonic").EnumerateArray()), Leaf("nuclear", "Ballistic: nuclear", bal.GetProperty("nuclear").EnumerateArray()) } },
                Group("cruise"), Group("drones")
            }
        };
        var ammo = new { name = "ammo", description = "Scan the inventory now and list all ammo by category" };
        _app ??= (await _api.GetAsync("oauth2/applications/@me"))["id"]?.ToString();
        await _api.SendAsync(HttpMethod.Put, $"applications/{_app}/guilds/{_s.Discord.GuildId}/commands", new object[] { add, ammo, new { name = "clear", description = "Remove EVERY target from the fill list" } });
        _catStamp = File.GetLastWriteTimeUtc(AppPaths.Asset("catalog.json")); Log.Event("DISCORD /add + /ammo + /clear registered");
    }

    // ------------------------------------------------------------------ gateway loop
    public async Task RunAsync(CancellationToken ct)
    {
        _api = new DiscordApi(_s.Discord.Token);
        try { await RegisterAsync(); } catch (Exception e) { Log.Event("DISCORD register failed: " + e.Message); }
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (File.GetLastWriteTimeUtc(AppPaths.Asset("catalog.json")) != _catStamp) await RegisterAsync();
                var url = (await _api.GetAsync("gateway/bot", ct))["url"]?.ToString();
                using var ws = new ClientWebSocket(); await ws.ConnectAsync(new Uri($"{url}/?v=10&encoding=json"), ct);
                await SessionAsync(ws, ct);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e) { Log.Event("DISCORD gateway error: " + e.Message); }
            try { await Task.Delay(5000, ct); } catch (OperationCanceledException) { return; }
        }
    }

    static Task SendWs(ClientWebSocket ws, object o, CancellationToken ct) => ws.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(o)), WebSocketMessageType.Text, true, ct);

    async Task SessionAsync(ClientWebSocket ws, CancellationToken ct)
    {
        var buf = new byte[65536]; var msg = new StringBuilder(); int hb = 0; int? seq = null; var sw = System.Diagnostics.Stopwatch.StartNew(); Task<WebSocketReceiveResult> recv = null;
        while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            if (hb > 0 && sw.ElapsedMilliseconds >= hb) { await SendWs(ws, new { op = 1, d = seq }, ct); sw.Restart(); }
            recv ??= ws.ReceiveAsync(buf, ct);
            if (await Task.WhenAny(recv, Task.Delay(1000, ct)) != recv) continue;
            var res = await recv; recv = null;
            if (res.MessageType == WebSocketMessageType.Close) break;
            msg.Append(Encoding.UTF8.GetString(buf, 0, res.Count)); if (!res.EndOfMessage) continue;
            var p = JsonNode.Parse(msg.ToString()); msg.Clear(); if (p["s"] != null) seq = (int?)p["s"];
            switch ((int)p["op"])
            {
                case 10: hb = (int)p["d"]["heartbeat_interval"]; sw.Restart(); await SendWs(ws, new { op = 2, d = new { token = _s.Discord.Token, intents = 0, properties = new { os = "windows", browser = "projectintercept", device = "projectintercept" } } }, ct); break;
                case 1: await SendWs(ws, new { op = 1, d = seq }, ct); break;
                case 7: case 9: ws.Abort(); break;
                case 0:
                    if ((string)p["t"] == "READY") Log.Event("DISCORD gateway ready (/add + /ammo + /clear listening)");
                    else if ((string)p["t"] == "INTERACTION_CREATE") { var d = p["d"]; _ = Task.Run(() => HandleAsync(d, ct), ct); }
                    break;
            }
        }
    }

    // ------------------------------------------------------------------ interactions
    Task ReplyAsync(JsonNode e, string text, object embed = null)
    {
        var data = new Dictionary<string, object> { ["flags"] = 64 };   // ephemeral: only the owner sees it
        if (text != null) data["content"] = text; if (embed != null) data["embeds"] = new[] { embed };
        return _api.SendAsync(HttpMethod.Post, $"interactions/{e["id"]}/{e["token"]}/callback", new { type = 4, data });
    }

    static void Flat(JsonNode opts, Dictionary<string, JsonNode> r)
    {
        if (opts is not JsonArray a) return;
        foreach (var x in a) { if ((int)x["type"] <= 2) Flat(x["options"], r); else r[(string)x["name"]] = x["value"]; }
    }

    async Task HandleAsync(JsonNode e, CancellationToken ct)
    {
        try
        {
            if ((int)e["type"] != 2) return;
            var name = (string)e["data"]["name"]; if (name is not ("add" or "ammo" or "clear")) return;
            var uid = (string)(e["member"]?["user"]?["id"] ?? e["user"]?["id"]);
            if (uid != _s.Discord.OwnerId) { await ReplyAsync(e, "Only the owner can run this."); return; }
            if (name == "ammo") await AmmoAsync(e, ct); else if (name == "clear") await ClearAsync(e); else await AddAsync(e);
        }
        catch (Exception ex) { Log.Event("DISCORD interaction failed: " + ex.Message); }
    }

    static string Hours(double h) => h < 1 ? $"{h * 60:N0} min" : $"{h:N1} h";

    async Task ClearAsync(JsonNode e)
    {
        var old = GoalList.Clear(); Log.Event("DISCORD /clear removed: " + string.Join(", ", old));
        await ReplyAsync(e, old.Count == 0 ? "The list is already empty." : $":wastebasket: **List cleared** ({old.Count} targets removed)\nWas: {string.Join(", ", old)}\nNo more orders after the current step. Missiles already in the game's queue still finish.");
    }

    async Task AddAsync(JsonNode e)
    {
        var r = new Dictionary<string, JsonNode>(); Flat(e["data"]["options"], r);
        var key = (string)r["item"]; int total = (int)r["total"]; var it = Catalog.Current.Find(key);
        if (it == null || total < 1 || total > 1_000_000) { await ReplyAsync(e, $"Unknown item '{key}' or bad total ({total})."); return; }
        var have = FillStatus.Current.Items.FirstOrDefault(i => i.Key == it.Key)?.Have;
        int need = Math.Max(0, total - (have ?? 0)); double cost = need * it.Price, hrs = need * it.Sec / 2 / 3600;   // 2 build lines
        GoalList.Set(it.Key, total); Log.Event($"DISCORD /add {it.Key} = {total} (list.json updated)");
        await ReplyAsync(e, $":white_check_mark: **Queueing**\n**{it.Name}**: need ~{need:N0}{(have == null ? " (owned count unknown, assuming 0)" : $" (have {have})")} | price ~${cost:N0} | build time ~{Hours(hrs)}\nApplied: the fill picks it up at its next cycle (or at once if idle).");
    }

    async Task AmmoAsync(JsonNode e, CancellationToken ct)
    {
        var scan = ScanRequests.Request(); Log.Event("DISCORD /ammo requested");
        await ReplyAsync(e, null, new { title = ":hourglass_flowing_sand: Scanning ammo...", description = "Opening the inventory and reading every missile. The queue is topped up, then orders stop while it looks. Usually takes 2 to 3 min.", color = 16705372 });
        object embed;
        if (await Task.WhenAny(scan, Task.Delay(TimeSpan.FromMinutes(8), ct)) == scan)
        {
            var r = await scan;
            embed = r.Error != null ? new { title = ":x: Ammo scan failed", description = r.Error, color = 15158332 } : AmmoEmbed(r);
        }
        else embed = new { title = ":x: No scan", description = "The fill did not respond in 8 min (paused, building, or not running).", color = 15158332 };
        await _api.SendAsync(HttpMethod.Patch, $"webhooks/{_app}/{e["token"]}/messages/@original", new { embeds = new[] { embed } }, ct);
    }

    /// <summary>Everything the scan found, grouped like the game's own catalog.</summary>
    public static object AmmoEmbed(ScanResult r)
    {
        var cat = Catalog.Current; var fields = new List<object>();
        foreach (var (title, group, pill) in new (string, string, string)[] { ("Defense", "defense", null), ("Rockets", "rockets", null), ("Ballistic - Standard", "ballistic", "standard"), ("Ballistic - Hypersonic", "ballistic", "hypersonic"), ("Ballistic - Nuclear", "ballistic", "nuclear"), ("Cruise", "cruise", null), ("Drones", "drones", null) })
        {
            var lines = cat.Items.Where(i => i.Group == group && i.Pill == pill).Select(i => $"{i.Name}: **{(r.Items.TryGetValue(i.Key, out var n) ? n.ToString("N0") : "?")}**").ToList();
            if (lines.Count > 0) fields.Add(new { name = title, value = string.Join("\n", lines), inline = true });
        }
        return new { title = ":package: Ammo", color = 3066993, fields, footer = new { text = $"scanned {r.Finished:HH:mm:ss} (took {(int)(r.Finished - r.Started).TotalSeconds}s)" } };
    }
}
