using System;
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace StreamerLyfe;

public record LiveChatMessage(string Platform, string UserId, string User, string Text);

/// <summary>
/// Base class for a background reader of a real livestream chat. Messages are queued from the
/// network thread and drained on the main thread by LiveChatHub.
/// </summary>
public abstract class LiveChatSource
{
    public abstract string Platform { get; }
    public string Status { get; protected set; } = "Not connected";
    public readonly ConcurrentQueue<LiveChatMessage> Inbox = new();

    private CancellationTokenSource _cts;

    public void Start()
    {
        Stop();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        Task.Run(() => RunWithRetry(token), token);
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts = null;
        Status = "Stopped";
    }

    private async Task RunWithRetry(CancellationToken ct)
    {
        int delay = 2;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await RunAsync(ct);
                delay = 2;
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e)
            {
                Status = $"Error: {e.Message} (retrying in {delay}s)";
            }
            try { await Task.Delay(TimeSpan.FromSeconds(delay), ct); }
            catch (OperationCanceledException) { return; }
            delay = Math.Min(delay * 2, 60);
        }
    }

    /// <summary>Connect and read until the connection drops or ct is cancelled.</summary>
    protected abstract Task RunAsync(CancellationToken ct);

    protected void Emit(string userId, string user, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        Inbox.Enqueue(new LiveChatMessage(Platform, userId ?? user, user ?? "someone", text.Trim()));
    }

    // Shared websocket helpers
    protected static async Task<string> ReceiveTextAsync(ClientWebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[8192];
        var sb = new StringBuilder();
        while (true)
        {
            var result = await ws.ReceiveAsync(buffer, ct);
            if (result.MessageType == WebSocketMessageType.Close)
                return null;
            sb.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
            if (result.EndOfMessage)
                return sb.ToString();
        }
    }

    protected static Task SendTextAsync(ClientWebSocket ws, string text, CancellationToken ct)
        => ws.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, ct);
}
