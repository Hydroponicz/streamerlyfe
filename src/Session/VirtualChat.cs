using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace StreamerLyfe;

public record ChatLine(string User, string Text);

/// <summary>
/// The in-game stream chat: a local LLM watches this player's event log every few seconds, writes
/// viewer messages and rates the hype, which the host turns into viewers and followers.
/// Falls back to canned reactions when the LLM is off, busy or unreachable.
/// </summary>
public class VirtualChat
{
    private readonly LocalSession _s;
    private readonly Random _rng = new();
    private float _timer = 4f;
    private bool _pending;

    public event Action<List<ChatLine>> MessagesReady;

    public VirtualChat(LocalSession s) => _s = s;

    public void Tick(float dt)
    {
        _timer -= dt;
        if (_timer > 0 || _pending) return;
        _timer = Settings.Current.VirtualChatIntervalSec;
        _ = Generate();
    }

    private async Task Generate()
    {
        var score = MatchManager.Instance.LocalScore;
        var events = _s.Log.TakeForChat();
        if (score != null && score.BanLeft > 0)
            return; // offline: no chat

        var llm = AiServices.Instance.Llm;
        List<ChatLine> lines = null;
        float hype = Heuristic(events);

        if (llm.IsAvailable && llm.PendingCount <= 1)
        {
            _pending = true;
            try
            {
                var me = _s.Me;
                var msgs = Prompts.VirtualChat(me?.DisplayName ?? "streamer", score, _s.CurrentZone, me?.FrontCamera ?? true,
                    MatchManager.Instance.ActiveChallenge, events);
                var reply = await llm.ChatAsync(msgs, LlmPriority.Chat, json: true, temperature: 1.0f, maxTokens: 260);
                using var doc = JsonUtil.TryParseLooseObject(reply);
                if (doc != null)
                {
                    var root = doc.RootElement;
                    hype = Math.Clamp(root.GetFloat("hype", hype), -1f, 1f);
                    if (root.TryGetProperty("messages", out var arr) && arr.ValueKind == System.Text.Json.JsonValueKind.Array)
                    {
                        lines = new List<ChatLine>();
                        foreach (var m in arr.EnumerateArray().Take(8))
                        {
                            var user = Sanitize(m.GetString("user"), 20);
                            var text = Sanitize(m.GetString("text"), 120);
                            if (text.Length > 0) lines.Add(new ChatLine(user.Length > 0 ? user : RandomName(), ContentFilter.Clean(text)));
                        }
                    }
                }
            }
            finally { _pending = false; }
        }

        lines ??= Canned(events);
        if (lines.Count > 0) MessagesReady?.Invoke(lines);
        MatchManager.Instance.ReportHype(hype);
    }

    private static float Heuristic(List<StreamEvent> events)
    {
        if (events.Count == 0) return -0.3f;
        float h = -0.1f;
        foreach (var e in events)
        {
            h += e.Kind switch
            {
                "dialogue" => 0.2f,
                "havoc" or "npc_shoved" => 0.35f,
                "shoved_player" or "got_shoved" => 0.3f,
                "security_chase" => 0.4f,
                "ejected" => 0.6f,
                "challenge_done" => 0.9f,
                "collab" => 0.3f,
                _ => 0.05f,
            };
        }
        return Math.Clamp(h, -1f, 1f);
    }

    private List<ChatLine> Canned(List<StreamEvent> events)
    {
        var pool = new List<string>();
        foreach (var e in events)
        {
            pool.AddRange(e.Kind switch
            {
                "dialogue" => new[] { "LMAO", "ask them again", "this NPC is unhinged", "W rizz", "bro is cooking", "chat is this real" },
                "havoc" or "npc_shoved" => new[] { "NOOOO", "KEKW", "clip it", "security incoming", "bro is getting banned", "CHAOS" },
                "security_chase" => new[] { "RUN", "RUN RUN RUN", "he's right behind you", "GO GO GO" },
                "ejected" => new[] { "LMAOOO", "KICKED OUT", "L streamer", "rip stream", "that's a strike" },
                "challenge_done" => new[] { "W", "LETS GOOO", "GG", "actual legend", "W CHAT W STREAMER" },
                "got_shoved" or "shoved_player" => new[] { "BEEF", "1v1 him", "drama arc", "collab gone wrong" },
                "collab" => new[] { "COLLAB", "duo stream W", "the crossover" },
                _ => new[] { "hi chat", "W" },
            });
        }
        if (pool.Count == 0)
            pool.AddRange(new[] { "boring...", "do something", "zzz", "go talk to someone", "go to the bar", "where's the content", "L stream" });
        int n = Math.Min(pool.Count, _rng.Next(2, 5));
        return pool.OrderBy(_ => _rng.Next()).Take(n).Select(t => new ChatLine(RandomName(), t)).ToList();
    }

    private string RandomName()
    {
        string[] a = { "xX", "big", "lil", "sir", "not", "the", "real", "goofy", "salty", "cozy" };
        string[] b = { "Gamer", "Potato", "Clipper", "Lurker", "Chatter", "Goblin", "Noodle", "Bean", "Pigeon", "Viewer" };
        return a[_rng.Next(a.Length)] + b[_rng.Next(b.Length)] + _rng.Next(10, 999);
    }

    private static string Sanitize(string s, int max)
    {
        s = (s ?? "").Replace('\n', ' ').Replace("[", "(").Replace("]", ")").Trim();
        return s.Length > max ? s[..max] : s;
    }
}
