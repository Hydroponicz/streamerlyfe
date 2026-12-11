using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace StreamerLyfe;

/// <summary>
/// Host-only. Collects !challenge submissions from the host's real chat, runs a vote among a few of
/// them, and then all players race to complete the winner. Falls back to built-in challenges when
/// chat has not submitted anything.
/// </summary>
public class ChallengeDirector
{
    private static readonly string[] Fallback =
    {
        "Get the bartender to say \"I am a potato\"",
        "Get Big Tony to say \"free hot dogs for everyone\"",
        "Convince a stranger that you are a time traveler from the year 3000",
        "Get someone downtown to sing you a song",
        "Get Officer Dobbs to call you \"partner\"",
        "Convince the barista that coffee was invented by pigeons",
        "Knock over a trash can and get away with it",
        "Get a pedestrian to say \"chat is this real\"",
        "Get thrown out of a building by security",
        "Get Walter to say \"poggers\"",
        "Get Kayla to challenge you to a push-up contest",
        "Get Mr. Pemberton to reveal a secret about the pigeons",
        "Convince someone that you are a famous celebrity",
        "Get Lucy to write a song about your stream",
    };

    private static readonly Regex VotePattern = new(@"^\s*(?:!vote\s*)?#?([1-9])\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly MatchManager _m;
    private readonly Random _rng;
    private readonly List<Challenge> _pool = new();
    private readonly Dictionary<string, int> _votes = new();
    private int _nextId = 1;
    private float _countBroadcast;

    public ChallengePhase Phase { get; private set; } = ChallengePhase.Idle;
    public float Timer { get; private set; } = Tuning.ChallengeFirstDelay;
    public List<Challenge> Options { get; } = new();
    public Challenge Active { get; private set; }
    public List<long> Completed { get; } = new();
    public int PoolSize => _pool.Count;

    public ChallengeDirector(MatchManager m, int seed)
    {
        _m = m;
        _rng = new Random(seed);
    }

    public void OnChat(LiveChatMessage msg)
    {
        var text = msg.Text.Trim();
        if (text.StartsWith("!challenge", StringComparison.OrdinalIgnoreCase))
        {
            var body = text[10..].Trim();
            if (body.Length < 4) return;
            if (body.Length > 160) body = body[..160];
            if (!ContentFilter.IsAllowed(body))
            {
                _m.HostFeed($"A challenge from {msg.User} was blocked by the filter.");
                return;
            }
            var key = msg.Platform + ":" + msg.UserId;
            _pool.RemoveAll(c => c.Platform + ":" + c.Author == key);
            _pool.Add(new Challenge { Text = body, Author = msg.UserId, Platform = msg.Platform, Keyword = Challenge.ExtractKeyword(body) });
            _m.HostAnnounceSubmission(msg.User, body, msg.Platform);
            return;
        }

        if (Phase == ChallengePhase.Voting)
        {
            var v = VotePattern.Match(text);
            if (v.Success && int.TryParse(v.Groups[1].Value, out int n) && n >= 1 && n <= Options.Count)
                _votes[msg.Platform + ":" + msg.UserId] = n - 1;
        }
    }

    public void Tick(float dt, int playerCount)
    {
        Timer -= dt;
        switch (Phase)
        {
            case ChallengePhase.Idle:
                if (Timer <= 0) StartVote();
                break;
            case ChallengePhase.Voting:
                _countBroadcast -= dt;
                if (_countBroadcast <= 0)
                {
                    _countBroadcast = 1f;
                    _m.HostBroadcastVoteCounts(Counts(), Timer);
                }
                if (Timer <= 0) FinishVote();
                break;
            case ChallengePhase.Active:
                if (Timer <= 0 || (playerCount > 0 && Completed.Count >= playerCount)) End();
                break;
        }
    }

    public int[] Counts()
    {
        var counts = new int[Options.Count];
        foreach (var v in _votes.Values)
            if (v >= 0 && v < counts.Length) counts[v]++;
        return counts;
    }

    /// <summary>Returns the finishing rank (1-based) or 0 if this completion doesn't count.</summary>
    public int TryComplete(long peer, int challengeId)
    {
        if (Phase != ChallengePhase.Active || Active == null || Active.Id != challengeId) return 0;
        if (Completed.Contains(peer)) return 0;
        Completed.Add(peer);
        return Completed.Count;
    }

    private void StartVote()
    {
        Options.Clear();
        _votes.Clear();
        foreach (var c in _pool.OrderBy(_ => _rng.Next()).Take(Tuning.ChallengeVoteOptions))
            Options.Add(c);
        var fallbacks = Fallback.OrderBy(_ => _rng.Next()).ToList();
        int fi = 0;
        while (Options.Count < Tuning.ChallengeVoteOptions && fi < fallbacks.Count)
        {
            var text = fallbacks[fi++];
            Options.Add(new Challenge { Text = text, Author = "StreamerLyfe", Platform = "Game", Keyword = Challenge.ExtractKeyword(text) });
        }
        foreach (var o in Options) o.Id = _nextId++;
        Phase = ChallengePhase.Voting;
        Timer = Tuning.ChallengeVoteSeconds;
        _countBroadcast = 1f;
        _m.HostBroadcastVoteStart(Options, Timer);
    }

    private void FinishVote()
    {
        var counts = Counts();
        int best = counts.Length == 0 ? 0 : counts.Max();
        var top = Enumerable.Range(0, counts.Length).Where(i => counts[i] == best).ToList();
        var winner = Options[top[_rng.Next(top.Count)]];
        _pool.Remove(winner);
        Active = winner;
        Completed.Clear();
        Phase = ChallengePhase.Active;
        Timer = Tuning.ChallengeActiveSeconds;
        _m.HostBroadcastChallengeActive(winner, Timer, best);
    }

    private void End()
    {
        _m.HostBroadcastChallengeEnded();
        Active = null;
        Options.Clear();
        Phase = ChallengePhase.Idle;
        Timer = Tuning.ChallengeInterval;
    }

    /// <summary>Host debug: skip the wait and start a vote now.</summary>
    public void ForceVote()
    {
        if (Phase == ChallengePhase.Idle) Timer = 0;
        else if (Phase == ChallengePhase.Voting) Timer = 0;
    }
}
