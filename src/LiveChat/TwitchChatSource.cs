using System;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;

namespace StreamerLyfe;

/// <summary>Reads Twitch chat anonymously over IRC-over-WebSocket. Read-only, no login needed.</summary>
public class TwitchChatSource : LiveChatSource
{
    private readonly string _channel;

    public TwitchChatSource(string channel) => _channel = channel.Trim().TrimStart('#').ToLowerInvariant();

    public override string Platform => "Twitch";

    protected override async Task RunAsync(CancellationToken ct)
    {
        if (string.IsNullOrEmpty(_channel)) { Status = "No Twitch channel set"; throw new OperationCanceledException(); }
        using var ws = new ClientWebSocket();
        Status = "Connecting...";
        await ws.ConnectAsync(new Uri("wss://irc-ws.chat.twitch.tv:443"), ct);
        await SendTextAsync(ws, "CAP REQ :twitch.tv/tags", ct);
        await SendTextAsync(ws, "PASS SCHMOOPIIE", ct);
        await SendTextAsync(ws, $"NICK justinfan{Random.Shared.Next(10000, 99999)}", ct);
        await SendTextAsync(ws, $"JOIN #{_channel}", ct);
        Status = $"Connected to twitch.tv/{_channel}";

        while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
        {
            var frame = await ReceiveTextAsync(ws, ct);
            if (frame == null) break;
            foreach (var line in frame.Split("\r\n", StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.StartsWith("PING"))
                {
                    await SendTextAsync(ws, "PONG" + line[4..], ct);
                    continue;
                }
                ParsePrivmsg(line);
            }
        }
        Status = "Disconnected";
    }

    private void ParsePrivmsg(string line)
    {
        // @tags :nick!nick@nick.tmi.twitch.tv PRIVMSG #channel :message
        string tags = "";
        string rest = line;
        if (rest.StartsWith('@'))
        {
            int sp = rest.IndexOf(' ');
            if (sp < 0) return;
            tags = rest[1..sp];
            rest = rest[(sp + 1)..];
        }
        int idx = rest.IndexOf(" PRIVMSG ", StringComparison.Ordinal);
        if (idx < 0) return;
        string prefix = rest[..idx];
        int msgStart = rest.IndexOf(" :", idx + 9, StringComparison.Ordinal);
        if (msgStart < 0) return;
        string text = rest[(msgStart + 2)..];

        string nick = prefix.TrimStart(':');
        int bang = nick.IndexOf('!');
        if (bang > 0) nick = nick[..bang];
        string display = nick, userId = nick;
        foreach (var kv in tags.Split(';'))
        {
            if (kv.StartsWith("display-name=") && kv.Length > 13) display = kv[13..];
            else if (kv.StartsWith("user-id=")) userId = kv[8..];
        }
        Emit(userId, display, text);
    }
}
