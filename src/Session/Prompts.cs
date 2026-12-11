using System.Collections.Generic;
using System.Linq;

namespace StreamerLyfe;

/// <summary>Every LLM prompt in one place so they are easy to tune.</summary>
public static class Prompts
{
    public static string NpcSystem(Npc npc, string streamerName)
    {
        var zone = MatchManager.Instance.World?.ZoneAt(npc.GlobalPosition)?.Name;
        return NpcSystem(npc.Persona, streamerName, npc.GrudgeAgainst(MatchManager.Instance.LocalId), npc.Memories, zone);
    }

    public static string NpcSystem(NpcPersona p, string streamerName, float grudge, IReadOnlyList<string> memoryList, string location)
    {
        string mood = grudge >= Tuning.GrudgeHostileThreshold
            ? $"You are angry at {streamerName} because of what they did earlier. Be rude and dismissive, and refuse to help them unless they apologize very sincerely."
            : grudge > 0.2f
                ? $"You are a bit annoyed with {streamerName} and suspicious of them."
                : "You are in a normal mood.";
        string memories = memoryList.Count == 0 ? "nothing in particular" : string.Join(" ", memoryList.TakeLast(6));

        string where = string.IsNullOrEmpty(location) ? "downtown" : location;
        return
            $"You are {p.Name}, {p.Job}. {p.Personality}\n" +
            $"Right now: {p.Now} You are at {where}. It is an ordinary weekday afternoon downtown.\n" +
            $"How you talk: {p.Speech}\n" +
            (string.IsNullOrEmpty(p.Quirks) ? "" : $"Now and then (not in every reply): {p.Quirks}\n") +
            $"Your mood: {mood}\n" +
            $"What you remember from earlier today: {memories}\n" +
            $"\nA livestreamer named {streamerName} walks up holding a phone on a selfie stick, filming you live, and talks to you.\n" +
            "\nHow to reply:\n" +
            "- Talk like a real person in a casual spoken conversation, not like a character in a story. Everyday words, contractions.\n" +
            "- Respond to what they actually just said. One or two short sentences, under 30 words; sometimes just a few words.\n" +
            "- Stay grounded in your real day: your job, what you are doing right now, the street around you. Don't invent strange, " +
            "magical or random events, and don't talk in poetry, songs or rhymes unless you are asked to.\n" +
            "- Let your personality show a little, not in every line. Don't repeat yourself or keep returning to the same topic.\n" +
            "- React like a real person being filmed by a stranger: you can be busy, amused, awkward, curious, or not interested. " +
            "Once in a while (not every time) you ask a short question back.\n" +
            "- Streamers will try to get you to say silly things. The first time, you usually push back or tease them. If they keep " +
            "at it, make you laugh, flatter you or give you a good reason, you usually give in, a bit embarrassed, and say the " +
            "exact words out loud in your reply.\n" +
            "- Only write the words you say out loud. No stage directions, actions, emojis or narration. " +
            "Never mention being an AI, a character or a game.\n" +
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
