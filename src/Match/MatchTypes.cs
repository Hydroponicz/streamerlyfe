using System.Text.RegularExpressions;

namespace StreamerLyfe;

public class MatchConfig
{
    public float Seconds { get; set; } = 15 * 60;
    public FilterLevel Filter { get; set; } = FilterLevel.Standard;
    public int Seed { get; set; }
}

/// <summary>Per-player stream stats. The host owns these and syncs them once a second.</summary>
public class PlayerScore
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public float Followers { get; set; }
    public float Viewers { get; set; } = Tuning.BaseViewers;
    public float Hype { get; set; }
    public float Heat { get; set; }
    public int Strikes { get; set; }
    public float BanLeft { get; set; }
    public bool Chased { get; set; }
    public bool Collab { get; set; }
    public int ChallengesWon { get; set; }

    // host-only bookkeeping (not needed by clients, harmless to sync)
    public float StunLeft { get; set; }
}

public enum ChallengePhase { Idle, Voting, Active }

public class Challenge
{
    public int Id { get; set; }
    public string Text { get; set; } = "";
    public string Author { get; set; } = "";
    public string Platform { get; set; } = "";
    /// <summary>For "say X" challenges, the exact phrase an NPC must say. Empty means the LLM judge decides.</summary>
    public string Keyword { get; set; } = "";

    private static readonly Regex DoubleQuoted = new(@"\bsays?\W{0,3}[""“]([^""“”]{2,80})[""”]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SingleQuoted = new(@"\bsays?\W{0,3}['‘]([^'‘’]{2,80})['’]", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string ExtractKeyword(string text)
    {
        var m = DoubleQuoted.Match(text);
        if (!m.Success) m = SingleQuoted.Match(text);
        return m.Success ? m.Groups[1].Value.Trim() : "";
    }
}
