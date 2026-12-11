using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace StreamerLyfe;

/// <summary>
/// Polls YouTube live chat through the Data API v3 with an API key. The default API quota
/// (10,000 units/day) covers a few hours of polling; see docs/SETUP.md.
/// </summary>
public class YouTubeChatSource : LiveChatSource
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private readonly string _apiKey;
    private readonly string _videoId;

    public YouTubeChatSource(string apiKey, string videoIdOrUrl)
    {
        _apiKey = apiKey.Trim();
        _videoId = ExtractVideoId(videoIdOrUrl.Trim());
    }

    public override string Platform => "YouTube";

    protected override async Task RunAsync(CancellationToken ct)
    {
        if (_apiKey.Length == 0 || _videoId.Length == 0) { Status = "YouTube API key or video ID missing"; throw new OperationCanceledException(); }

        Status = "Looking up live chat...";
        var videoUrl = $"https://www.googleapis.com/youtube/v3/videos?part=liveStreamingDetails&id={Uri.EscapeDataString(_videoId)}&key={Uri.EscapeDataString(_apiKey)}";
        using (var doc = JsonDocument.Parse(await Http.GetStringAsync(videoUrl, ct)))
        {
            var items = doc.RootElement.GetProperty("items");
            if (items.GetArrayLength() == 0) { Status = "Video not found"; throw new Exception("video not found"); }
            if (!items[0].TryGetProperty("liveStreamingDetails", out var lsd) || !lsd.TryGetProperty("activeLiveChatId", out var chatIdEl))
            {
                Status = "That video has no active live chat";
                throw new Exception("no active live chat");
            }
            _liveChatId = chatIdEl.GetString();
        }

        Status = $"Connected to YouTube live chat ({_videoId})";
        string pageToken = null;
        bool first = true;
        while (!ct.IsCancellationRequested)
        {
            var url = $"https://www.googleapis.com/youtube/v3/liveChat/messages?liveChatId={Uri.EscapeDataString(_liveChatId)}" +
                      $"&part=snippet,authorDetails&maxResults=200&key={Uri.EscapeDataString(_apiKey)}" +
                      (pageToken != null ? $"&pageToken={Uri.EscapeDataString(pageToken)}" : "");
            int waitMs;
            using (var doc = JsonDocument.Parse(await Http.GetStringAsync(url, ct)))
            {
                var root = doc.RootElement;
                pageToken = root.GetString("nextPageToken", null);
                waitMs = root.TryGetProperty("pollingIntervalMillis", out var p) ? p.GetInt32() : 5000;
                // Skip the backlog on the first poll so old messages don't count as new challenges or votes.
                if (!first && root.TryGetProperty("items", out var items))
                {
                    foreach (var item in items.EnumerateArray())
                    {
                        var text = item.GetProperty("snippet").GetString("displayMessage");
                        var author = item.GetProperty("authorDetails");
                        Emit(author.GetString("channelId"), author.GetString("displayName"), text);
                    }
                }
            }
            first = false;
            await Task.Delay(Math.Clamp(waitMs, 2000, 15000), ct);
        }
    }

    private string _liveChatId;

    private static string ExtractVideoId(string s)
    {
        if (s.Contains("v="))
        {
            var part = s[(s.IndexOf("v=", StringComparison.Ordinal) + 2)..];
            int amp = part.IndexOf('&');
            return amp >= 0 ? part[..amp] : part;
        }
        if (s.Contains("youtu.be/") || s.Contains("/live/"))
        {
            var part = s[(s.LastIndexOf('/') + 1)..];
            int q = part.IndexOf('?');
            return q >= 0 ? part[..q] : part;
        }
        return s;
    }
}
