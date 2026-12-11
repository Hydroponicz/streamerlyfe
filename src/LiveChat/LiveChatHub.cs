using System;
using System.Collections.Generic;
using Godot;

namespace StreamerLyfe;

/// <summary>
/// Host-only node that owns the active real-chat connection and hands messages to the match on the
/// main thread. Also accepts fake messages from the host's debug console (F2) for testing.
/// </summary>
public partial class LiveChatHub : Node
{
    public LiveChatSource Source { get; private set; }
    public event Action<LiveChatMessage> MessageReceived;
    public readonly List<LiveChatMessage> Recent = new();

    public string Status => Source?.Status ?? "Real chat not connected (use F2 to send test messages)";

    public void Connect(GameSettings s)
    {
        Disconnect();
        Source = s.LiveChatPlatform switch
        {
            ChatPlatform.Twitch => new TwitchChatSource(s.TwitchChannel),
            ChatPlatform.YouTube => new YouTubeChatSource(s.YouTubeApiKey, s.YouTubeVideoId),
            ChatPlatform.Kick => new KickChatSource(s),
            _ => null,
        };
        Source?.Start();
    }

    public void Disconnect()
    {
        Source?.Stop();
        Source = null;
    }

    public void InjectDebug(string user, string text) => Deliver(new LiveChatMessage("Debug", user, user, text));

    public override void _Process(double delta)
    {
        if (Source == null) return;
        int budget = 50;
        while (budget-- > 0 && Source.Inbox.TryDequeue(out var msg))
            Deliver(msg);
    }

    public override void _ExitTree() => Disconnect();

    private void Deliver(LiveChatMessage msg)
    {
        Recent.Add(msg);
        if (Recent.Count > 30) Recent.RemoveAt(0);
        MessageReceived?.Invoke(msg);
    }
}
