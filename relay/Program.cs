// StreamerLyfe Kick chat relay.
//
// Kick's official API delivers chat messages only as signed webhooks to a public HTTPS URL. A desktop
// game can't receive those, so this small service does: Kick POSTs chat.message.sent events to
// /webhooks/kick, the relay verifies Kick's signature, and forwards each message over a WebSocket to
// the game host that asked for that channel at /ws/kick?slug=<channel>.
//
// Environment variables:
//   KICK_CLIENT_ID, KICK_CLIENT_SECRET  your Kick app credentials (app access token, no user login)
//   RELAY_ACCESS_KEY                    shared secret the game sends; stops strangers using your relay
//   PORT                                set automatically by Railway (defaults to 8080)
//   KICK_STATIC_CHANNELS                local testing only, e.g. "mychannel:123456" (skips Kick API calls)
//   KICK_PUBLIC_KEY_PEM                 local testing only: verify webhooks with this key instead of Kick's

using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

var builder = WebApplication.CreateBuilder(args);
var port = Environment.GetEnvironmentVariable("PORT") ?? "8080";
builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
builder.Services.AddHttpClient();
builder.Services.AddSingleton<KickApi>();
builder.Services.AddSingleton<ChatHub>();
var app = builder.Build();
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });

var accessKey = Environment.GetEnvironmentVariable("RELAY_ACCESS_KEY") ?? "";
if (accessKey.Length == 0)
    app.Logger.LogWarning("RELAY_ACCESS_KEY is not set: anyone who finds this relay can use it.");

app.MapGet("/", () => Results.Text("StreamerLyfe Kick relay is running."));
app.MapGet("/health", (ChatHub hub) => Results.Json(new { ok = true, listeners = hub.ListenerCount }));

// ---------------------------------------------------------------- Kick -> relay
app.MapPost("/webhooks/kick", async (HttpRequest req, KickApi kick, ChatHub hub, ILogger<KickApi> log) =>
{
    using var ms = new MemoryStream();
    await req.Body.CopyToAsync(ms);
    var body = ms.ToArray();

    string id = req.Headers["Kick-Event-Message-Id"].ToString();
    string ts = req.Headers["Kick-Event-Message-Timestamp"].ToString();
    string sig = req.Headers["Kick-Event-Signature"].ToString();
    string type = req.Headers["Kick-Event-Type"].ToString();

    if (!await kick.VerifyAsync(id, ts, body, sig))
    {
        log.LogWarning("Rejected webhook with an invalid signature");
        return Results.Unauthorized();
    }
    // Always answer 2xx for genuine events: Kick unsubscribes apps whose webhook keeps failing.
    if (!hub.FirstTime(id)) return Results.Ok();
    if (DateTimeOffset.TryParse(ts, out var sent) && DateTimeOffset.UtcNow - sent > TimeSpan.FromMinutes(5))
        return Results.Ok(); // stale retry: chat this old is useless to a live game
    if (type != "chat.message.sent") return Results.Ok();

    using var doc = JsonDocument.Parse(body);
    var root = doc.RootElement;
    long broadcaster = root.GetProperty("broadcaster").GetProperty("user_id").GetInt64();
    var sender = root.GetProperty("sender");
    var payload = JsonSerializer.Serialize(new
    {
        type = "chat",
        userId = sender.GetProperty("user_id").GetRawText(),
        user = sender.GetProperty("username").GetString(),
        text = root.GetProperty("content").GetString(),
    });
    await hub.PublishAsync(broadcaster, payload);
    return Results.Ok();
});

// ---------------------------------------------------------------- game -> relay
app.Map("/ws/kick", async (HttpContext ctx, KickApi kick, ChatHub hub, ILogger<KickApi> log) =>
{
    if (!ctx.WebSockets.IsWebSocketRequest) return Results.BadRequest("WebSocket required");
    if (!KeyMatches(ctx, accessKey)) return Results.Unauthorized();
    var slug = (ctx.Request.Query["slug"].ToString() ?? "").Trim().ToLowerInvariant();
    if (!Regex.IsMatch(slug, "^[a-z0-9_-]{1,25}$")) return Results.BadRequest("Bad channel slug");

    using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
    long broadcaster;
    try
    {
        broadcaster = await kick.ResolveBroadcasterIdAsync(slug);
        await kick.EnsureChatSubscriptionAsync(broadcaster);
    }
    catch (Exception e)
    {
        log.LogWarning("Setup for {Slug} failed: {Error}", slug, e.Message);
        await ChatHub.SendAsync(ws, new SemaphoreSlim(1, 1), Status($"Could not subscribe to kick.com/{slug}: {e.Message}"));
        await ws.CloseAsync(WebSocketCloseStatus.InternalServerError, "setup failed", CancellationToken.None);
        return Results.Empty;
    }

    var listener = hub.Add(broadcaster, ws);
    await ChatHub.SendAsync(ws, listener.Lock, Status($"listening to kick.com/{slug}"));
    log.LogInformation("Game connected for {Slug} ({Id})", slug, broadcaster);
    var buffer = new byte[1024];
    try
    {
        while (ws.State == WebSocketState.Open)
        {
            var r = await ws.ReceiveAsync(buffer, ctx.RequestAborted);
            if (r.MessageType == WebSocketMessageType.Close) break;
        }
    }
    catch (Exception) { /* client went away */ }
    finally { hub.Remove(broadcaster, listener); }
    return Results.Empty;
});

app.Run();

static string Status(string message) => JsonSerializer.Serialize(new { type = "status", message });

static bool KeyMatches(HttpContext ctx, string expected)
{
    if (expected.Length == 0) return true;
    var auth = ctx.Request.Headers.Authorization.ToString();
    var given = auth.StartsWith("Bearer ", StringComparison.Ordinal) ? auth[7..] : ctx.Request.Query["key"].ToString();
    return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given ?? ""), Encoding.UTF8.GetBytes(expected));
}

// ==================================================================== Kick API

public class KickApi
{
    private readonly IHttpClientFactory _http;
    private readonly ILogger<KickApi> _log;
    private readonly string _clientId = Environment.GetEnvironmentVariable("KICK_CLIENT_ID") ?? "";
    private readonly string _clientSecret = Environment.GetEnvironmentVariable("KICK_CLIENT_SECRET") ?? "";
    private readonly Dictionary<string, long> _staticChannels = new();
    private readonly ConcurrentDictionary<string, long> _slugCache = new();
    private readonly ConcurrentDictionary<long, bool> _subscribed = new();
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private string? _token;
    private DateTimeOffset _tokenExpires;
    private RSA? _publicKey;
    private DateTimeOffset _keyFetched;

    public KickApi(IHttpClientFactory http, ILogger<KickApi> log)
    {
        _http = http;
        _log = log;
        foreach (var pair in (Environment.GetEnvironmentVariable("KICK_STATIC_CHANNELS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split(':');
            if (parts.Length == 2 && long.TryParse(parts[1], out var id)) _staticChannels[parts[0].Trim().ToLowerInvariant()] = id;
        }
        var pem = Environment.GetEnvironmentVariable("KICK_PUBLIC_KEY_PEM");
        if (!string.IsNullOrWhiteSpace(pem))
        {
            _publicKey = RSA.Create();
            _publicKey.ImportFromPem(pem.Replace("\\n", "\n"));
            _keyFetched = DateTimeOffset.MaxValue;
        }
    }

    private bool DevMode => _clientId.Length == 0;

    public async Task<long> ResolveBroadcasterIdAsync(string slug)
    {
        if (_staticChannels.TryGetValue(slug, out var fixedId)) return fixedId;
        if (DevMode) throw new InvalidOperationException("KICK_CLIENT_ID is not configured on the relay");
        if (_slugCache.TryGetValue(slug, out var cached)) return cached;
        using var doc = await GetJsonAsync($"https://api.kick.com/public/v1/channels?slug={Uri.EscapeDataString(slug)}");
        var data = doc.RootElement.GetProperty("data");
        if (data.GetArrayLength() == 0) throw new InvalidOperationException("channel not found");
        long id = data[0].GetProperty("broadcaster_user_id").GetInt64();
        _slugCache[slug] = id;
        return id;
    }

    public async Task EnsureChatSubscriptionAsync(long broadcasterId)
    {
        if (DevMode || _subscribed.ContainsKey(broadcasterId)) return;
        using (var existing = await GetJsonAsync($"https://api.kick.com/public/v1/events/subscriptions?broadcaster_user_id={broadcasterId}"))
        {
            foreach (var sub in existing.RootElement.GetProperty("data").EnumerateArray())
            {
                if (sub.TryGetProperty("event", out var ev) && ev.GetString() == "chat.message.sent")
                {
                    _subscribed[broadcasterId] = true;
                    return;
                }
            }
        }
        var body = JsonSerializer.Serialize(new
        {
            broadcaster_user_id = broadcasterId,
            events = new[] { new { name = "chat.message.sent", version = 1 } },
            method = "webhook",
        });
        var client = await AuthedClientAsync();
        using var resp = await client.PostAsync("https://api.kick.com/public/v1/events/subscriptions", new StringContent(body, Encoding.UTF8, "application/json"));
        var text = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"subscribe failed: HTTP {(int)resp.StatusCode} {text}");
        using var doc = JsonDocument.Parse(text);
        foreach (var item in doc.RootElement.GetProperty("data").EnumerateArray())
            if (item.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.String && err.GetString()!.Length > 0)
                throw new InvalidOperationException($"subscribe failed: {err.GetString()}");
        _subscribed[broadcasterId] = true;
        _log.LogInformation("Subscribed to chat for broadcaster {Id}", broadcasterId);
    }

    public async Task<bool> VerifyAsync(string messageId, string timestamp, byte[] body, string signatureB64)
    {
        if (messageId.Length == 0 || timestamp.Length == 0 || signatureB64.Length == 0) return false;
        byte[] sig;
        try { sig = Convert.FromBase64String(signatureB64); } catch (FormatException) { return false; }
        var signed = Encoding.UTF8.GetBytes($"{messageId}.{timestamp}.").Concat(body).ToArray();

        var key = await GetPublicKeyAsync(false);
        if (key != null && key.VerifyData(signed, sig, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)) return true;
        // The key may have been rotated: refetch once (at most every minute).
        key = await GetPublicKeyAsync(true);
        return key != null && key.VerifyData(signed, sig, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    }

    private async Task<RSA?> GetPublicKeyAsync(bool refresh)
    {
        if (_publicKey != null && (!refresh || DateTimeOffset.UtcNow - _keyFetched < TimeSpan.FromMinutes(1)) &&
            DateTimeOffset.UtcNow - _keyFetched < TimeSpan.FromHours(6))
            return _publicKey;
        if (_keyFetched == DateTimeOffset.MaxValue) return _publicKey;
        try
        {
            var text = await _http.CreateClient().GetStringAsync("https://api.kick.com/public/v1/public-key");
            string pem = text;
            if (text.TrimStart().StartsWith('{'))
            {
                using var doc = JsonDocument.Parse(text);
                pem = doc.RootElement.GetProperty("data").GetProperty("public_key").GetString() ?? "";
            }
            var rsa = RSA.Create();
            rsa.ImportFromPem(pem);
            _publicKey = rsa;
            _keyFetched = DateTimeOffset.UtcNow;
        }
        catch (Exception e)
        {
            _log.LogError("Could not fetch Kick's public key: {Error}", e.Message);
        }
        return _publicKey;
    }

    private async Task<JsonDocument> GetJsonAsync(string url)
    {
        var client = await AuthedClientAsync();
        using var resp = await client.GetAsync(url);
        var text = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"HTTP {(int)resp.StatusCode}: {text}");
        return JsonDocument.Parse(text);
    }

    private async Task<HttpClient> AuthedClientAsync()
    {
        var client = _http.CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", await GetTokenAsync());
        return client;
    }

    private async Task<string> GetTokenAsync()
    {
        await _tokenLock.WaitAsync();
        try
        {
            if (_token != null && DateTimeOffset.UtcNow < _tokenExpires) return _token;
            var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = _clientId,
                ["client_secret"] = _clientSecret,
            });
            using var resp = await _http.CreateClient().PostAsync("https://id.kick.com/oauth/token", form);
            var text = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"token request failed: HTTP {(int)resp.StatusCode}");
            using var doc = JsonDocument.Parse(text);
            _token = doc.RootElement.GetProperty("access_token").GetString();
            int expires = doc.RootElement.TryGetProperty("expires_in", out var e) ? e.GetInt32() : 3600;
            _tokenExpires = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, expires - 120));
            return _token!;
        }
        finally { _tokenLock.Release(); }
    }
}

// ==================================================================== connected games

public class ChatHub
{
    public record Listener(WebSocket Socket, SemaphoreSlim Lock);

    private readonly ConcurrentDictionary<long, ConcurrentDictionary<Listener, byte>> _byChannel = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _seen = new();

    public int ListenerCount => _byChannel.Values.Sum(d => d.Count);

    public Listener Add(long broadcaster, WebSocket ws)
    {
        var l = new Listener(ws, new SemaphoreSlim(1, 1));
        _byChannel.GetOrAdd(broadcaster, _ => new()).TryAdd(l, 0);
        return l;
    }

    public void Remove(long broadcaster, Listener l)
    {
        if (_byChannel.TryGetValue(broadcaster, out var set)) set.TryRemove(l, out _);
    }

    public async Task PublishAsync(long broadcaster, string json)
    {
        if (!_byChannel.TryGetValue(broadcaster, out var set)) return;
        foreach (var l in set.Keys)
        {
            try { await SendAsync(l.Socket, l.Lock, json); }
            catch { set.TryRemove(l, out _); }
        }
    }

    public static async Task SendAsync(WebSocket ws, SemaphoreSlim gate, string json)
    {
        await gate.WaitAsync();
        try
        {
            if (ws.State == WebSocketState.Open)
                await ws.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, CancellationToken.None);
        }
        finally { gate.Release(); }
    }

    /// <summary>Webhook retries reuse the message ID; only handle each one once.</summary>
    public bool FirstTime(string messageId)
    {
        var now = DateTimeOffset.UtcNow;
        if (_seen.Count > 5000)
            foreach (var (k, t) in _seen)
                if (now - t > TimeSpan.FromMinutes(10)) _seen.TryRemove(k, out _);
        return _seen.TryAdd(messageId, now);
    }
}
