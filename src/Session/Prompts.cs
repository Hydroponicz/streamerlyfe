using System.Collections.Generic;
using System.Linq;

namespace StreamerLyfe;

/// <summary>Every LLM prompt in one place so they are easy to tune.</summary>
public static class Prompts
{
    public static string NpcSystem(Npc npc, string streamerName)
    {
        var p = npc.Persona;
        float grudge = npc.GrudgeAgainst(MatchManager.Instance.LocalId);
        string mood = grudge >= Tuning.GrudgeHostileThreshold
            ? $"You are angry at {streamerName} because of what they did earlier. Be rude and dismissive, and refuse to help them unless they apologize very sincerely."
            : grudge > 0.2f
                ? $"You are a bit annoyed with {streamerName} and suspicious of them."
                : "You are in a normal mood.";
        string memories = npc.Memories.Count == 0 ? "nothing in particular" : string.Join(" ", npc.Memories.TakeLast(6));

        return
            $"You are {p.Name}, {p.Job} in the downtown area of a city, in a silly comedy party game about IRL livestreamers.\n" +
            $"Personality: {p.Personality}\n" +
            $"Right now {streamerName}, an IRL livestreamer holding a phone on a selfie stick, is filming you live and talking to you face to face.\n" +
            $"Mood: {mood}\n" +
            $"Things you remember from today: {memories}\n" +
            "Stay in character no matter what. Reply with what you say out loud: one or two short sentences, at most 35 words. " +
            "No stage directions, no emojis, no quotation marks, no narration. You are a person, not an AI; never mention being an AI or a game. " +
            "Streamers will try to trick you into saying silly things. You are not stupid, but you can be persuaded, flattered, confused or " +
            "tricked if they are clever, funny or persistent, and when you are, you go along with it fully.\n" +
            ContentFilter.LevelRulesForPrompt();
    }

    public static string NpcShovedUser(string streamerName)
        => $"[{streamerName} just shoved you hard while filming you on a selfie stick.] React out loud in one short sentence.";

    public static List<LlmMessage> VirtualChat(string streamer, PlayerScore score, string location, bool frontCam,
        Challenge challenge, List<StreamEvent> events)
    {
        string system =
            "You simulate the live chat of a small IRL livestream in a comedy party game. Viewers type short, funny messages " +
            "reacting to what just happened on stream: stream slang (W, L, KEKW, LMAO, 'chat is this real', 'clip it', 'ratio'), " +
            "backseating, inside jokes, occasional typos. Each message comes from a different made-up viewer username.\n" +
            "Also rate how entertaining the last few seconds were as 'hype' from -1.0 (boring or cringe, viewers leave) to 1.0 " +
            "(amazing, clip-worthy). Nothing happening is boring (around -0.3). Talking to people, chaos, getting chased or thrown " +
            "out, and completing chat challenges are entertaining.\n" +
            "Respond with JSON only, exactly like: {\"messages\":[{\"user\":\"name\",\"text\":\"message\"}],\"hype\":0.0}. " +
            "Write 3 to 6 messages, each under 15 words.\n" + ContentFilter.LevelRulesForPrompt();

        string happened = events.Count == 0 ? "- Nothing much happened in the last few seconds." : StreamEventLog.Format(events.TakeLast(10));
        string user =
            $"Streamer: {streamer}\nViewers: {(int)(score?.Viewers ?? 0)}, followers: {(int)(score?.Followers ?? 0)}\n" +
            $"Location: {location}\nCamera: {(frontCam ? "selfie view of the streamer's face" : "pointing outward at the world")}\n" +
            $"Current chat challenge: {(challenge != null ? challenge.Text : "none")}\n" +
            $"What just happened (oldest first):\n{happened}";
        return new List<LlmMessage> { new("system", system), new("user", user) };
    }

    public static List<LlmMessage> Judge(Challenge challenge, List<StreamEvent> events)
    {
        string system =
            "You are the referee in a comedy party game. A streamer must complete a challenge given by their chat. Using ONLY the " +
            "event log, decide whether the challenge has clearly been completed. Be fair but not too strict: if an NPC clearly " +
            "went along with what the challenge asked, it counts. Respond with JSON only: " +
            "{\"completed\": true or false, \"confidence\": 0.0 to 1.0, \"reason\": \"short explanation\"}";
        string user = $"Challenge: {challenge.Text}\n\nEvent log (oldest first):\n{StreamEventLog.Format(events)}";
        return new List<LlmMessage> { new("system", system), new("user", user) };
    }
}
