using System;
using System.Text;
using System.Threading.Tasks;

namespace StreamerLyfe;

/// <summary>
/// Decides on this player's PC whether they completed the active chat challenge.
/// "Say X" challenges: exact phrase match in an NPC reply. Everything else: the local LLM reads the
/// recent event log. The host only counts the first completion per player.
/// </summary>
public class ChallengeJudge
{
    private readonly LocalSession _s;
    private int _challengeId;
    private bool _done;
    private bool _dirty;
    private bool _pending;
    private float _cooldown;

    public ChallengeJudge(LocalSession s) => _s = s;

    private Challenge Active => MatchManager.Instance.ActiveChallenge;

    public void OnChallengeChanged()
    {
        var c = Active;
        int id = c?.Id ?? 0;
        if (id == _challengeId) return;
        _challengeId = id;
        _done = MatchManager.Instance.ChallengeFinishers.Contains(MatchManager.Instance.LocalId);
        _dirty = false;
        if (c != null) _s.Log.Add("challenge", $"Chat gave you a challenge: {c.Text}");
    }

    public void OnNpcReply(string npcName, string reply)
    {
        var c = Active;
        if (c == null || _done) return;
        if (c.Keyword.Length > 0)
        {
            var required = RequiredNpc(c.Text);
            if ((required == null || required == npcName) && Normalize(reply).Contains(Normalize(c.Keyword)))
                Complete($"{npcName} said \"{c.Keyword}\"");
            return;
        }
        _dirty = true;
    }

    public void OnEvent()
    {
        var c = Active;
        if (c != null && !_done && c.Keyword.Length == 0) _dirty = true;
    }

    public void Tick(float dt)
    {
        _cooldown -= dt;
        if (_dirty && !_pending && !_done && _cooldown <= 0 && Active != null)
            _ = RunLlmJudge();
    }

    private async Task RunLlmJudge()
    {
        var c = Active;
        var llm = AiServices.Instance.Llm;
        _dirty = false;
        _cooldown = Tuning.JudgeMinInterval;
        if (c == null || !llm.IsAvailable) return;
        _pending = true;
        try
        {
            var reply = await llm.ChatAsync(Prompts.Judge(c, _s.Log.Recent(14)), LlmPriority.Judge, json: true, temperature: 0.1f, maxTokens: 120);
            using var doc = JsonUtil.TryParseLooseObject(reply);
            if (doc == null || Active?.Id != c.Id || _done) return;
            var root = doc.RootElement;
            if (root.GetBool("completed") && root.GetFloat("confidence", 0.7f) >= Tuning.JudgeMinConfidence)
                Complete(root.GetString("reason"));
        }
        finally { _pending = false; }
    }

    private void Complete(string evidence)
    {
        if (_done || Active == null) return;
        _done = true;
        MatchManager.Instance.ReportChallengeComplete(Active.Id, evidence);
    }

    /// <summary>If a "say X" challenge names a specific NPC (by name or job), only that NPC counts.</summary>
    public static string RequiredNpc(string challengeText)
    {
        var t = " " + Normalize(challengeText) + " ";
        foreach (var p in NpcCast.All)
        {
            var first = Normalize(p.Name.Replace("Officer ", "").Replace("Big ", "").Replace("Mr. ", ""));
            if (t.Contains(" " + first + " ")) return p.Name;
        }
        (string word, NpcRole role)[] jobs =
        {
            ("bartender", NpcRole.Bartender), ("barista", NpcRole.Barista), ("hot dog", NpcRole.Vendor), ("vendor", NpcRole.Vendor),
            ("security", NpcRole.Security), ("guard", NpcRole.Security), ("cop", NpcRole.Security),
        };
        foreach (var (word, role) in jobs)
            if (t.Contains(" " + word)) return NpcCast.All.Find(p => p.Role == role)?.Name;
        return null;
    }

    private static string Normalize(string s)
    {
        var sb = new StringBuilder(s.Length);
        bool space = false;
        foreach (var ch in s.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch)) { sb.Append(ch); space = false; }
            else if (!space) { sb.Append(' '); space = true; }
        }
        return sb.ToString().Trim();
    }
}
