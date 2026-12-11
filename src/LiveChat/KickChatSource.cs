using System;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace StreamerLyfe;

/// <summary>
/// Kick chat. Kick's official API only delivers chat through webhooks, which a desktop game cannot
/// receive, so the recommended mode connects to the StreamerLyfe relay (relay/ folder) that you
/// deploy on a public URL. The relay verifies Kick's signed webhooks and streams them here.
///
/// The fallback mode reads Kick's own website chat socket (Pusher). It is undocumented and can
/// break or change without notice; use it only for local testing.
/// </summary>
public class KickChatSource : LiveChatSource
{
    private readonly GameSettings _s;

    public KickChatSource(GameSettings settings) => _s = settings;

    public override string Platform => "Kick";

    protected override Task RunAsync(CancellationToken ct)
        => _s.KickMode == KickMode.Relay ? RunRelay(ct) : RunPusher(ct);

    private async Task RunRelay(CancellationToken ct)
    {
        var slug = _s.KickChannelSlug.Trim().ToLowerInvariant();
        if (slug.Length == 0 || _s.KickRelayUrl.Contains("example.com"))
        {
            Status = "Set the Kick channel and relay URL in Settings";
            throw new OperationCanceledException();
        }
        var baseUrl = _s.KickRelayUrl.TrimEnd('/');
        var uri = new Uri($"{baseUrl}/ws/kick?slug={Uri.EscapeDataString(slug)}");
        using var ws = new ClientWebSocket();
        if (!string.IsNullOrEmpty(_s.KickRelayKey))
            ws.Options.SetRequestHeader("Authorization", "Bearer " + _s.KickRelayKey);
        Status = "Connecting to relay...";
        await ws.ConnectAsync(uri, ct);
        Status = $"Connected to kick.com/{slug} via relay";

        while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
        {
            var text = await ReceiveTextAsync(ws, ct);
            if (text == null) break;
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            var type = root.GetString("type");
            if (type == "chat")
                Emit(root.GetString("userId"), root.GetString("user"), root.GetString("text"));
            else if (type == "status")
                Status = "Relay: " + root.GetString("message");
        }
        Status = "Relay disconnected";
    }

    private async Task RunPusher(CancellationToken ct)
    {
        var chatroom = _s.KickChatroomId.Trim();
        if (chatroom.Length == 0)
        {
            Status = "Unofficial mode needs the numeric chatroom ID";
            throw new OperationCanceledException();
        }
        using var ws = new ClientWebSocket();
        var uri = new Uri($"wss://ws-{_s.KickPusherCluster}.pusher.com/app/{_s.KickPusherKey}?protocol=7&client=js&version=8.4.0&flash=false");
        Status = "Connecting (unofficial)...";
        await ws.ConnectAsync(uri, ct);

        while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
        {
            var text = await ReceiveTextAsync(ws, ct);
            if (text == null) break;
            using var doc = JsonDocument.Parse(text);
            var ev = doc.RootElement.GetString("event");
            switch (ev)
            {
                case "pusher:connection_established":
                    var sub = JsonSerializer.Serialize(new { @event = "pusher:subscribe", data = new { auth = "", channel = $"chatrooms.{chatroom}.v2" } });
                    await SendTextAsync(ws, sub, ct);
                    Status = $"Connected to Kick chatroom {chatroom} (unofficial)";
                    break;
                case "pusher:ping":
                    await SendTextAsync(ws, "{\"event\":\"pusher:pong\",\"data\":{}}", ct);
                    break;
                case "App\\Events\\ChatMessageEvent":
                    // data is a JSON string inside the JSON frame
                    using (var data = JsonDocument.Parse(doc.RootElement.GetString("data")))
                    {
                        var sender = data.RootElement.GetProperty("sender");
                        Emit(sender.GetString("id"), sender.GetString("username"), data.RootElement.GetString("content"));
                    }
                    break;
            }
        }
        Status = "Disconnected";
    }
}
