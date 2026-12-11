using System.Collections.Generic;
using Godot;

namespace StreamerLyfe;

/// <summary>
/// Optional command-line switches (pass after "--"), mostly for testing several instances on one PC:
///   --host                 host immediately
///   --join=IP[:PORT]       join immediately
///   --name=NAME            player name
///   --autostart=N          host starts the match once N players are in the lobby and ready
///   --autoready            mark this player ready on joining
///   --no-ai                disable LLM, speech-to-text and text-to-speech for this run
///   --ai-debug             print every LLM reply and its latency
///   --ai-dir=PATH          use the bundled AI programs and models in PATH instead of ./ai
///   --match-seconds=N      override match length (host)
///   --connect-chat         host connects to the configured live chat right away
///   --testbot              dev: a bot plays for you (see src/Dev/TestBot.cs)
///   --npc-lab[=Gus,Lucy]   dev: scripted chat with NPCs through the real prompts, print replies, quit
///   --npc-traffic[=SECS]   dev (host): report NPCs that get stuck while walking, print a summary, quit
///   --shotdir=PATH         dev: save screenshots and quit (see src/Dev/ShotTaker.cs)
/// </summary>
public static class CmdArgs
{
    private static Dictionary<string, string> _args;

    private static Dictionary<string, string> Args
    {
        get
        {
            if (_args != null) return _args;
            _args = new Dictionary<string, string>();
            foreach (var raw in OS.GetCmdlineUserArgs())
            {
                var a = raw.TrimStart('-');
                int eq = a.IndexOf('=');
                if (eq >= 0) _args[a[..eq]] = a[(eq + 1)..];
                else _args[a] = "";
            }
            return _args;
        }
    }

    public static bool Has(string name) => Args.ContainsKey(name);

    public static string Get(string name, string fallback = "") => Args.TryGetValue(name, out var v) ? v : fallback;

    public static int GetInt(string name, int fallback) => int.TryParse(Get(name), out var v) ? v : fallback;
}
