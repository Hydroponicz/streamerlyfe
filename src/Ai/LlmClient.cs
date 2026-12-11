using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using HttpClient = System.Net.Http.HttpClient;

namespace StreamerLyfe;

public enum LlmPriority { Dialogue = 0, Judge = 1, Chat = 2 }

public record LlmMessage(string Role, string Content);

/// <summary>
/// Chat completions from the bundled llama-server or any external OpenAI-compatible server
/// (POST /v1/chat/completions: llama-server, Ollama, LM Studio). Requests run one at a time so an
/// NPC reply never waits behind a batch of virtual-chat generations; lower LlmPriority goes first.
/// Returns null whenever the AI is unavailable, and every caller has a canned fallback.
/// </summary>
public class LlmClient
{
    private readonly object _lock = new();
    private readonly PriorityQueue<TaskCompletionSource<bool>, (int, long)> _waiting = new();
    private bool _busy;
    private long _seq;

    public int PendingCount { get { lock (_lock) return _waiting.Count + (_busy ? 1 : 0); } }

    /// <summary>Base URL of the server to use right now, or null when there is none (yet).</summary>
    public static string BaseUrl
    {
        get
        {
            var s = Settings.Current;
            if (!s.LlmEnabled || CmdArgs.Has("no-ai")) return null;
            if (s.AiSource == AiSource.External) return s.ExternalLlmUrl.TrimEnd('/');
            var rt = AiServices.Instance?.Runtime;
            return rt != null && rt.Llm.State == AiServiceState.Ready ? rt.Llm.BaseUrl : null;
        }
    }

    private static string Model => Settings.Current.AiSource == AiSource.External ? Settings.Current.ExternalLlmModel : "bundled";

    public bool IsAvailable => BaseUrl != null;

    public async Task<string> ChatAsync(IList<LlmMessage> messages, LlmPriority priority, bool json = false,
        float temperature = 0.8f, int maxTokens = 160, CancellationToken ct = default)
    {
        if (!IsAvailable)
            return null;

        await Acquire((int)priority);
        try
        {
            var baseUrl = BaseUrl; // re-read: the server may have stopped while we waited
            if (baseUrl == null) return null;

            var body = new Dictionary<string, object>
            {
                ["model"] = Model,
                ["stream"] = false,
                ["messages"] = BuildMessages(messages),
                ["temperature"] = temperature,
                ["max_tokens"] = maxTokens,
                // llama.cpp servers: never "think" before answering (Qwen3 would by default).
                ["chat_template_kwargs"] = new Dictionary<string, object> { ["enable_thinking"] = false },
            };
            if (json) body["response_format"] = new Dictionary<string, string> { ["type"] = "json_object" };

            var sw = Stopwatch.StartNew();
            using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var resp = await AiHttp.For(baseUrl).PostAsync(baseUrl + "/v1/chat/completions", content, ct);
            var text = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
            {
                GD.PushWarning($"[LLM] HTTP {(int)resp.StatusCode}: {Truncate(text, 200)}");
                return null;
            }
            var result = ExtractContent(text);
            if (CmdArgs.Has("ai-debug"))
                GD.Print($"[LLM] {priority} {sw.Elapsed.TotalSeconds:0.0}s ({PendingCount - 1} waiting): {Truncate(result?.Replace('\n', ' '), 300)}");
            return result;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            GD.PushWarning($"[LLM] Request failed: {e.Message}");
            return null;
        }
        finally
        {
            Release();
        }
    }

    private static readonly Regex ThinkBlock = new(@"<think>.*?</think>", RegexOptions.Singleline | RegexOptions.Compiled);

    public static string ExtractContent(string responseJson)
    {
        using var doc = JsonDocument.Parse(responseJson);
        if (!doc.RootElement.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0) return null;
        if (!choices[0].TryGetProperty("message", out var msg) || !msg.TryGetProperty("content", out var c)) return null;
        var s = c.ValueKind == JsonValueKind.String ? c.GetString() : null;
        if (s == null) return null;
        s = ThinkBlock.Replace(s, "");
        if (s.Contains("<think>")) return null; // ran out of tokens while thinking
        s = s.Trim();
        return s.Length == 0 ? null : s;
    }

    /// <summary>Settings screen check: is the server up, and how long does a tiny reply take?</summary>
    public async Task<string> TestAsync()
    {
        var s = Settings.Current;
        if (!s.LlmEnabled) return "The LLM is turned off.";
        var baseUrl = BaseUrl;
        if (baseUrl == null)
        {
            var rt = AiServices.Instance.Runtime;
            return $"Bundled AI is not ready: {rt.Llm.State} {rt.Llm.Detail}".Trim();
        }
        try
        {
            var sw = Stopwatch.StartNew();
            var reply = await ChatAsync(new List<LlmMessage>
            {
                new("system", "You are a test. Answer with one short sentence."),
                new("user", "Say hello to the streamer."),
            }, LlmPriority.Dialogue, temperature: 0.2f, maxTokens: 30);
            if (reply == null)
                return s.AiSource == AiSource.External
                    ? $"No answer from {baseUrl}. Is the server running and is the model name ({s.ExternalLlmModel}) right?"
                    : "The bundled AI did not answer. See the log in the user data folder: logs/llm.log";
            return $"OK in {sw.Elapsed.TotalSeconds:0.0}s: \"{Truncate(reply, 80)}\"";
        }
        catch (Exception e)
        {
            return $"Could not reach {baseUrl}: {e.Message}";
        }
    }

    private static List<Dictionary<string, string>> BuildMessages(IList<LlmMessage> messages)
    {
        var list = new List<Dictionary<string, string>>(messages.Count);
        foreach (var m in messages)
            list.Add(new Dictionary<string, string> { ["role"] = m.Role, ["content"] = m.Content });
        return list;
    }

    private async Task Acquire(int priority)
    {
        TaskCompletionSource<bool> tcs;
        lock (_lock)
        {
            if (!_busy)
            {
                _busy = true;
                return;
            }
            tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiting.Enqueue(tcs, (priority, _seq++));
        }
        await tcs.Task;
    }

    private void Release()
    {
        lock (_lock)
        {
            if (_waiting.TryDequeue(out var next, out _))
                next.SetResult(true);
            else
                _busy = false;
        }
    }

    private static string Truncate(string s, int n) => s == null ? "" : s.Length <= n ? s : s[..n] + "...";
}

/// <summary>
/// Shared HTTP clients. Requests to this PC (the bundled servers) never go through a proxy, so a
/// system or corporate proxy setting cannot break the local AI.
/// </summary>
public static class AiHttp
{
    private static readonly HttpClient Local = new(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(120) };
    private static readonly HttpClient Remote = new() { Timeout = TimeSpan.FromSeconds(120) };

    public static HttpClient For(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.IsLoopback || u.Host == "localhost"))
            return Local;
        return Remote;
    }
}
