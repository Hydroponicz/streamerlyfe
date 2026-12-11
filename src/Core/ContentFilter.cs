using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Godot;

namespace StreamerLyfe;

/// <summary>
/// Word filter applied to real chat submissions and every LLM output shown on stream.
/// The host picks the level in the lobby. Entries ending in '*' match as prefixes.
///
/// Minimal  : the always-on blocklist (data/filter/blocklist.txt + user://filter_blocklist.txt).
/// Standard : Minimal + profanity and sexual terms.
/// Strict   : Standard + mild words, for family-friendly streams.
/// </summary>
public static class ContentFilter
{
    public static FilterLevel Level { get; set; } = FilterLevel.Standard;

    private static readonly string[] AlwaysBlocked =
    {
        "kys", "rape*", "rapist*", "nazi*", "hitler", "suicide", "molest*", "pedo*", "pedophile*",
    };

    private static readonly string[] StandardBlocked =
    {
        "fuck*", "fck*", "fuk*", "shit*", "bitch*", "cunt*", "dick", "dicks", "cock", "cocks", "pussy*", "asshole*",
        "bastard*", "whore*", "slut*", "porn*", "nude", "nudes", "naked", "sex", "sexy", "sexual*", "penis*",
        "vagina*", "boob*", "tits", "titty*", "cum", "cumming", "horny", "jerkoff", "blowjob*", "handjob*",
        "milf*", "onlyfans", "orgasm*", "stripper*", "motherfuck*", "wank*", "twat*", "prick*", "dildo*",
    };

    private static readonly string[] StrictBlocked =
    {
        "damn*", "hell", "crap*", "ass", "asses", "piss*", "wtf", "stfu", "idiot*", "moron*", "stupid*", "dumbass*",
        "sucks", "butt", "butthole*", "drunk*", "wasted", "kill*", "die", "dead", "blood*", "weed", "drugs",
    };

    private static HashSet<string> _exact = new();
    private static List<string> _prefixes = new();
    private static FilterLevel _builtFor = (FilterLevel)(-1);
    private static string[] _fileEntries;

    private static readonly Regex Token = new(@"[\p{L}\p{N}@$]+", RegexOptions.Compiled);

    public static string LevelRulesForPrompt() => Level switch
    {
        FilterLevel.Strict =>
            "Content rules: everything must be family friendly. No swearing at all (not even mild words), no violence, " +
            "no alcohol or drug talk, no sexual content, no insults about real people, no slurs.",
        FilterLevel.Minimal =>
            "Content rules: swearing is allowed, but never use slurs, never encourage self-harm, never produce sexual content, " +
            "and never harass real people.",
        _ =>
            "Content rules: keep it suitable for a Twitch/Kick/YouTube stream. No strong swearing, no slurs, no sexual content, " +
            "no encouraging self-harm, no harassment of real people. Silly, absurd and mildly rude humor is fine.",
    };

    /// <summary>Masks blocked words with asterisks.</summary>
    public static string Clean(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        EnsureBuilt();
        return Token.Replace(text, m => IsBlockedToken(m.Value) ? new string('*', m.Value.Length) : m.Value);
    }

    /// <summary>True when the text contains nothing blocked at the current level.</summary>
    public static bool IsAllowed(string text)
    {
        if (string.IsNullOrEmpty(text)) return true;
        EnsureBuilt();
        foreach (Match m in Token.Matches(text))
            if (IsBlockedToken(m.Value)) return false;
        return true;
    }

    private static bool IsBlockedToken(string raw)
    {
        var t = Normalize(raw);
        if (t.Length == 0) return false;
        if (_exact.Contains(t)) return true;
        foreach (var p in _prefixes)
            if (t.StartsWith(p, StringComparison.Ordinal)) return true;
        // Collapse repeated letters ("fuuuuck" -> "fuck") and test again.
        var collapsed = CollapseRepeats(t);
        if (collapsed != t)
        {
            if (_exact.Contains(collapsed)) return true;
            foreach (var p in _prefixes)
                if (collapsed.StartsWith(p, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    private static string Normalize(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s.ToLowerInvariant())
        {
            sb.Append(c switch
            {
                '0' => 'o', '1' => 'i', '3' => 'e', '4' => 'a', '5' => 's', '7' => 't', '@' => 'a', '$' => 's',
                _ => c,
            });
        }
        return sb.ToString();
    }

    private static string CollapseRepeats(string s)
    {
        var sb = new StringBuilder(s.Length);
        char prev = '\0';
        foreach (var c in s)
        {
            if (c != prev) sb.Append(c);
            prev = c;
        }
        return sb.ToString();
    }

    private static void EnsureBuilt()
    {
        if (_builtFor == Level) return;
        _fileEntries ??= LoadFileEntries();
        IEnumerable<string> entries = AlwaysBlocked.Concat(_fileEntries);
        if (Level >= FilterLevel.Standard) entries = entries.Concat(StandardBlocked);
        if (Level >= FilterLevel.Strict) entries = entries.Concat(StrictBlocked);

        _exact = new HashSet<string>();
        _prefixes = new List<string>();
        foreach (var e in entries)
        {
            var w = e.Trim().ToLowerInvariant();
            if (w.Length == 0 || w.StartsWith('#')) continue;
            if (w.EndsWith('*')) _prefixes.Add(w.TrimEnd('*'));
            else _exact.Add(w);
        }
        _builtFor = Level;
    }

    private static string[] LoadFileEntries()
    {
        var list = new List<string>();
        foreach (var path in new[] { "res://data/filter/blocklist.txt", "user://filter_blocklist.txt" })
        {
            using var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
            if (f == null) continue;
            while (!f.EofReached())
                list.Add(f.GetLine());
        }
        return list.ToArray();
    }
}
