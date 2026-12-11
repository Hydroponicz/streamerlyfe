using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace StreamerLyfe;

/// <summary>
/// Everything that runs only for the local player during a match: talking to NPCs (voice or text)
/// with this PC's own LLM, the virtual stream chat, the challenge judge and the stream event log.
/// </summary>
public partial class LocalSession : Node
{
    public static LocalSession Instance { get; private set; }

    public PlayerController Me { get; private set; }
    public StreamEventLog Log { get; } = new();
    public VirtualChat Chat { get; private set; }
    public ChallengeJudge Judge { get; private set; }
    public Npc TalkTarget { get; private set; }
    public string CurrentZone { get; private set; } = "the street";
    public bool AwaitingReply { get; private set; }
    public bool Recording { get; private set; }
    public bool Transcribing { get; private set; }

    public event Action<string> Hint;
    public event Action<Npc> TypingRequested;

    private readonly Dictionary<int, List<LlmMessage>> _history = new();
    private float _zoneTimer;
    private Npc _recordTarget;
    private readonly Random _rng = new();

    private static readonly string[] FallbackReplies =
    {
        "Huh? Sorry, I totally zoned out.", "Why are you filming me?", "I can't talk right now, I'm busy.",
        "Is that thing recording? Hi mom!", "Uh... sure, whatever you say.", "That's the weirdest thing I've heard all day.",
    };

    public void Init(PlayerController me) => Me = me;

    public override void _Ready()
    {
        Instance = this;
        Chat = new VirtualChat(this);
        Judge = new ChallengeJudge(this);
        var m = MatchManager.Instance;
        m.Notified += OnNotification;
        m.NpcSpoke += OnNpcSpoke;
        m.PlayerSpoke += OnPlayerSpoke;
        m.ChallengeChanged += Judge.OnChallengeChanged;
        Log.Add("start", "You went live and started streaming downtown.");
    }

    public override void _ExitTree()
    {
        var m = MatchManager.Instance;
        m.Notified -= OnNotification;
        m.NpcSpoke -= OnNpcSpoke;
        m.PlayerSpoke -= OnPlayerSpoke;
        m.ChallengeChanged -= Judge.OnChallengeChanged;
        if (Recording) AiServices.Instance.Mic.StopAsWhisperWav();
        if (Instance == this) Instance = null;
    }

    public override void _Process(double delta)
    {
        if (Me == null || !IsInstanceValid(Me) || !MatchManager.Instance.Running) return;
        float dt = (float)delta;

        _zoneTimer -= dt;
        if (_zoneTimer <= 0)
        {
            _zoneTimer = 0.5f;
            var zone = MatchManager.Instance.World.ZoneAt(Me.GlobalPosition).Name;
            if (zone != CurrentZone)
            {
                CurrentZone = zone;
                Log.Add("location", $"You walked into {zone}.");
                Judge.OnEvent();
            }
        }

        TalkTarget = FindTalkTarget();
        Chat.Tick(dt);
        Judge.Tick(dt);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (Me == null || !MatchManager.Instance.Running) return;
        if (e.IsActionReleased("push_to_talk") && Recording)
        {
            _ = StopVoice();
            return;
        }
        if (UiState.Blocking) return;
        if (e.IsActionPressed("push_to_talk") && !e.IsEcho())
            StartVoice();
        else if (e.IsActionPressed("type_to_npc") && !e.IsEcho())
        {
            if (TalkTarget == null) Hint?.Invoke("Walk up to someone to talk to them.");
            else
            {
                TypingRequested?.Invoke(TalkTarget);
                GetViewport().SetInputAsHandled();
            }
        }
    }

    private Npc FindTalkTarget()
    {
        Npc best = null;
        float bestScore = float.MaxValue;
        var fwd = -Me.GlobalTransform.Basis.Z;
        foreach (var npc in MatchManager.Instance.World.Npcs)
        {
            var d = npc.GlobalPosition - Me.GlobalPosition;
            float dist = d.Length();
            if (dist > Tuning.TalkRange) continue;
            // Prefer whoever is in front of you.
            float score = dist - fwd.Dot(d.Normalized()) * 1.5f;
            if (score < bestScore) { bestScore = score; best = npc; }
        }
        return best;
    }

    // ------------------------------------------------------------------ voice

    private void StartVoice()
    {
        if (TalkTarget == null) { Hint?.Invoke("Walk up to someone to talk to them."); return; }
        if (!AiServices.Instance.Stt.IsAvailable) { Hint?.Invoke("Voice is turned off in Settings. Press T to type instead."); return; }
        if (AwaitingReply || Transcribing) return;
        _recordTarget = TalkTarget;
        AiServices.Instance.Mic.Start();
        Recording = true;
    }

    private async Task StopVoice()
    {
        Recording = false;
        var wav = AiServices.Instance.Mic.StopAsWhisperWav();
        if (wav == null) { Hint?.Invoke("Didn't catch that. Hold V while you speak."); return; }
        Transcribing = true;
        string text;
        try { text = await AiServices.Instance.Stt.TranscribeAsync(wav); }
        finally { Transcribing = false; }
        if (string.IsNullOrWhiteSpace(text)) { Hint?.Invoke("Couldn't understand that. Is whisper-server running?"); return; }
        var target = _recordTarget;
        if (target == null || !IsInstanceValid(target) || target.GlobalPosition.DistanceTo(Me.GlobalPosition) > Tuning.TalkRange * 1.6f)
        {
            Hint?.Invoke("They walked away before you finished.");
            return;
        }
        await SayToNpc(target, text);
    }

    // ------------------------------------------------------------------ conversation

    public async Task SayToNpc(Npc npc, string text)
    {
        text = ContentFilter.Clean((text ?? "").Trim());
        if (text.Length == 0 || npc == null || AwaitingReply) return;
        if (text.Length > 240) text = text[..240];
        AwaitingReply = true;
        try
        {
            var m = MatchManager.Instance;
            m.BroadcastPlayerSaid(Me.PeerId, text);
            m.RequestNpcTalk(npc.Index);
            Log.Add("dialogue", $"You said to {npc.DisplayName}: \"{text}\"");

            if (!_history.TryGetValue(npc.Index, out var hist))
                _history[npc.Index] = hist = new List<LlmMessage>();
            hist.Add(new LlmMessage("user", text));

            var messages = new List<LlmMessage> { new("system", Prompts.NpcSystem(npc, Me.DisplayName)) };
            messages.AddRange(hist.TakeLast(12));
            var reply = await AiServices.Instance.Llm.ChatAsync(messages, LlmPriority.Dialogue, temperature: DialogueTemperature, maxTokens: 90);
            reply = CleanReply(reply) ?? FallbackReplies[_rng.Next(FallbackReplies.Length)];
            hist.Add(new LlmMessage("assistant", reply));
            if (hist.Count > 24) hist.RemoveRange(0, hist.Count - 24);

            if (!IsInstanceValid(npc)) return;
            m.BroadcastNpcSaid(npc.Index, reply, Me.PeerId);
            Log.Add("dialogue", $"{npc.DisplayName} replied: \"{reply}\"");
            m.RequestAddNpcMemory(npc.Index, $"{Me.DisplayName} (a streamer) said to you: \"{Shorten(text, 80)}\" and you answered: \"{Shorten(reply, 60)}\"");
            Judge.OnNpcReply(npc.DisplayName, reply);
        }
        finally
        {
            AwaitingReply = false;
        }
    }

    private async Task NpcReactToShove(int npcIndex)
    {
        var world = MatchManager.Instance.World;
        if (world == null || npcIndex < 0 || npcIndex >= world.Npcs.Count) return;
        var npc = world.Npcs[npcIndex];
        var messages = new List<LlmMessage>
        {
            new("system", Prompts.NpcSystem(npc, Me.DisplayName)),
            new("user", Prompts.NpcShovedUser(Me.DisplayName)),
        };
        var reply = CleanReply(await AiServices.Instance.Llm.ChatAsync(messages, LlmPriority.Dialogue, temperature: 0.8f, maxTokens: 50))
                    ?? new[] { "HEY! Watch it!", "Did you just shove me?!", "Unbelievable!", "SECURITY!" }[_rng.Next(4)];
        if (!IsInstanceValid(npc)) return;
        MatchManager.Instance.BroadcastNpcSaid(npc.Index, reply, Me.PeerId);
        Log.Add("dialogue", $"{npc.DisplayName} yelled: \"{reply}\"");
        Judge.OnNpcReply(npc.DisplayName, reply);
    }

    /// <summary>NPC lines are spoken by Piper and shown in subtitles, so emoji and pictographs go.</summary>
    public static string StripEmoji(string text)
    {
        var sb = new System.Text.StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsSurrogate(c)) continue;                                   // almost all emoji
            if (c == '\u200d' || (c >= '\ufe00' && c <= '\ufe0f')) continue;     // joiners, variation selectors
            if (char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.OtherSymbol) continue; // ☺ ★ ♥ ...
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>Lower is more consistent and grounded, higher is more surprising (and more random).</summary>
    public const float DialogueTemperature = 0.7f;

    // "laughs", "sips water", "leans in", "wiping the counter": lowercase third-person verb or -ing first
    private static readonly System.Text.RegularExpressions.Regex ActionStart = new(
        @"^[a-z]+(?:s|ing)\b", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>True for an action like *laughs*, false for spoken words like *I am a potato* or *really*.</summary>
    private static bool IsStageDirection(string inner)
    {
        inner = inner.Trim();
        return ActionStart.IsMatch(inner) && inner != "yes" && inner != "this" && inner != "is";
    }

    public static string CleanReply(string reply)
    {
        if (string.IsNullOrWhiteSpace(reply)) return null;
        reply = reply.Replace("\n", " ");
        // *laughs* / *sips water* (actions) go; *I am a potato* or *really* (spoken words) keep their text
        reply = System.Text.RegularExpressions.Regex.Replace(reply, @"\*([^*]{0,80})\*",
            m => IsStageDirection(m.Groups[1].Value) ? " " : m.Groups[1].Value);
        reply = StripEmoji(reply);
        reply = System.Text.RegularExpressions.Regex.Replace(reply, @"\s{2,}", " ").Trim().Trim('"', '“', '”').Trim();
        if (reply.Length > 260) reply = reply[..260];
        return reply.Length == 0 ? null : ContentFilter.Clean(reply);
    }

    private static string Shorten(string s, int n) => s.Length <= n ? s : s[..n] + "...";

    // ------------------------------------------------------------------ events from the match

    public void OnCameraFlipped(bool front)
    {
        Log.Add("camera", front ? "You flipped the camera back to selfie view." : "You flipped the camera to show the world around you.");
    }

    private void OnNotification(string kind, string text, int data)
    {
        Log.Add(kind, text);
        if (kind == "npc_shoved") _ = NpcReactToShove(data);
        Judge.OnEvent();
    }

    private void OnNpcSpoke(int npcIndex, string text, long toPeer)
    {
        if (Me == null || toPeer == Me.PeerId) return;
        var world = MatchManager.Instance.World;
        if (world == null || npcIndex >= world.Npcs.Count) return;
        var npc = world.Npcs[npcIndex];
        if (npc.GlobalPosition.DistanceTo(Me.GlobalPosition) < 10f)
        {
            // Logged for the AI chat only; overheard lines never complete your own challenge.
            Log.Add("overheard", $"{npc.DisplayName} said to {NetworkManager.Instance.NameOf(toPeer)}: \"{text}\"");
        }
    }

    private void OnPlayerSpoke(long peer, string text)
    {
        if (Me == null || peer == Me.PeerId) return;
        var p = MatchManager.Instance.PlayerPosition(peer);
        if (p.HasValue && p.Value.DistanceTo(Me.GlobalPosition) < 10f)
            Log.Add("overheard", $"Streamer {NetworkManager.Instance.NameOf(peer)} said: \"{text}\"");
    }
}
