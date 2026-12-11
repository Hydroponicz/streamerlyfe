using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using HttpClient = System.Net.Http.HttpClient;

namespace StreamerLyfe;

public enum LlmPriority { Dialogue = 0, Judge = 1, Chat = 2 }

public record LlmMessage(string Role, string Content);

/// <summary>
/// Talks to a local Ollama server (POST /api/chat). Requests run one at a time so an NPC reply
/// never waits behind a batch of virtual-chat generations; lower numbers in LlmPriority go first.
/// </summary>
public class OllamaClient
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(90) };
    private readonly object _lock = new();
    private readonly PriorityQueue<TaskCompletionSource<bool>, (int, long)> _waiting = new();
    private bool _busy;
    private long _seq;

    public int PendingCount { get { lock (_lock) return _waiting.Count + (_busy ? 1 : 0); } }

    public bool IsAvailable => Settings.Current.LlmEnabled && !CmdArgs.Has("no-ai");

    public async Task<string> ChatAsync(IList<LlmMessage> messages, LlmPriority priority, bool json = false,
        float temperature = 0.8f, int maxTokens = 160, CancellationToken ct = default)
    {
        if (!IsAvailable)
            return null;

        await Acquire((int)priority);
        try
        {
            var body = new Dictionary<string, object>
            {
                ["model"] = Settings.Current.OllamaModel,
                ["stream"] = false,
                ["keep_alive"] = "30m",
                ["messages"] = BuildMessages(messages),
                ["options"] = new Dictionary<string, object> { ["temperature"] = temperature, ["num_predict"] = maxTokens },
            };
            if (json) body["format"] = "json";

            var url = Settings.Current.OllamaUrl.TrimEnd('/') + "/api/chat";
            using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var resp = await _http.PostAsync(url, content, ct);
            var text = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
            {
                GD.PushWarning($"[LLM] HTTP {(int)resp.StatusCode}: {Truncate(text, 200)}");
                return null;
            }
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.TryGetProperty("message", out var msg) && msg.TryGetProperty("content", out var c))
                return c.GetString()?.Trim();
            return null;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            GD.PushWarning($"[LLM] Request failed: {e.Message}");
            return null;
        }
        finally
        {
            Release();
        }
    }

    /// <summary>Quick connectivity check used by the settings screen.</summary>
    public async Task<string> TestAsync()
    {
        try
        {
            var url = Settings.Current.OllamaUrl.TrimEnd('/') + "/api/tags";
            var text = await _http.GetStringAsync(url);
            using var doc = JsonDocument.Parse(text);
            var names = new List<string>();
            foreach (var m in doc.RootElement.GetProperty("models").EnumerateArray())
                names.Add(m.GetString("name"));
            bool hasModel = names.Exists(n => n == Settings.Current.OllamaModel || n.StartsWith(Settings.Current.OllamaModel + ":"));
            return hasModel
                ? $"OK: Ollama is running and has {Settings.Current.OllamaModel}."
                : $"Ollama is running but {Settings.Current.OllamaModel} is missing. Run: ollama pull {Settings.Current.OllamaModel}";
        }
        catch (Exception e)
        {
            return $"Could not reach Ollama at {Settings.Current.OllamaUrl}: {e.Message}";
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
