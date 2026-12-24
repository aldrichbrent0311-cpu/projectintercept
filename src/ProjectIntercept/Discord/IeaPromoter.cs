using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace ProjectIntercept.Discord;

public sealed class IeaPromoter : IDisposable
{
    private static readonly HttpClient Http = new();
    private readonly string _channelId;
    private readonly string _userToken;
    private readonly TimeSpan _interval = TimeSpan.FromSeconds(330); // 5m 30s
    private CancellationTokenSource _cts;
    private Task _loopTask;

    private const string MessageText = """
INTERCONTINENTAL ELITE ALLIANCE (IEA)
> Tired of getting YOUR ASS BEATEN? It’s time to join something bigger something that can actually help you for once.
> 
Introducing the Intercontinental Elite Alliance (IEA), built on BY THE POWER OF FRIENDSHIP!
Our mission: Protect our members, **KILL THE OPPS**, and Give you a fighting chance.
WHY JOIN THE IEA?
🛡️ PROTECTION & SECURITY
> • Strong connections between alliances
> • Ping us in the channel and we got your back
> 
💰 FINANCIAL SUPPORT
> • Funding to help you FIGHT against the opps
> • Resources to help you grow stronger
> 
🎮 EXCLUSIVE BENEFITS
> • Free private server WHERE YOU CAN AFK for once WITHOUT GETTING **OBLITERATED**
> • Free GamePass giveaways every 3 days
> • Experienced players ready to help with whatever you need
> 
🤝 DIPLOMACY & COMMUNITY
> • Strong diplomatic relationships
> • Active community to chat with when you're lonely
> • Support whenever you need it
> 
WHY STAND ALONE?
**Stand up with the people who are ready to protect you and give their bases away for you**

Joining the IEA means gaining protection, resources, connections, and a POWERFUL ASS ALLIANCE to back you up.    


**📩 INTERESTED? DM me to join!** 



YOUR SUCCESS IS OUR STRENGTH. OUR UNITY IS TO FIGHT AGAINST THE OPPS AND BE THE BEST WE CAN.
""";

    public IeaPromoter(string channelId, string userToken)
    {
        _channelId = channelId;
        _userToken = userToken;
    }

    public void Start()
    {
        if (string.IsNullOrWhiteSpace(_channelId) || string.IsNullOrWhiteSpace(_userToken) || _loopTask != null)
            return;

        _cts = new CancellationTokenSource();
        _loopTask = Task.Run(() => RunLoopAsync(_cts.Token));
    }

    private async Task RunLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(_interval);
        await SendAsync(ct);

        try
        {
            while (await timer.WaitForNextTickAsync(ct))
                await SendAsync(ct);
        }
        catch (OperationCanceledException) { }
    }

    private async Task SendAsync(CancellationToken ct)
    {
        try
        {
            var url = $"https://discord.com/api/v9/channels/{_channelId}/messages";
            var payload = JsonSerializer.Serialize(new { content = MessageText });

            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            req.Headers.TryAddWithoutValidation("Authorization", _userToken);
            req.Content = new StringContent(payload, Encoding.UTF8, "application/json");

            using var resp = await Http.SendAsync(req, ct);
            resp.EnsureSuccessStatusCode();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Console.WriteLine($"[IEA Promoter] {ex.Message}");
        }
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
    }
}
