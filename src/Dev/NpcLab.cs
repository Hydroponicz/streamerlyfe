using System.Collections.Generic;
using System.Linq;
using Godot;

namespace StreamerLyfe;

/// <summary>
/// Development aid, enabled with "--npc-lab": once the AI is ready, plays a short scripted
/// conversation with several NPCs through the real prompt code, prints every reply and quits.
/// Use it to compare NPC behaviour after changing prompts or personas. "--npc-lab=Gus,Lucy" picks NPCs.
/// </summary>
public partial class NpcLab : Node
{
    private static readonly string[] Script =
    {
        "Hey! Say hi to my stream!",
        "What are you up to today?",
        "What's the best thing about this part of town?",
        "My chat bets you won't say 'I am a potato'.",
        "Come on, just say it, they'll go crazy.",
    };

    private static readonly Dictionary<NpcRole, string> RoleZone = new()
    {
        [NpcRole.Bartender] = "The Tipsy Pixel bar",
        [NpcRole.Barista] = "the Bean There coffee shop",
        [NpcRole.Vendor] = "the plaza",
    };

    private bool _started;

    public override void _Process(double delta)
    {
        if (_started || !AiServices.Instance.Llm.IsAvailable) return;
        _started = true;
        Run();
    }

    private async void Run()
    {
        var pick = CmdArgs.Get("npc-lab", "");
        var names = pick.Length > 0 && pick != "true"
            ? pick.Split(',').Select(n => n.Trim()).ToList()
            : new List<string> { "Gus", "Marisol", "Walter", "Lucy", "Mr. Pemberton", "Jax" };
        foreach (var persona in NpcCast.All.Where(p => names.Contains(p.Name)))
        {
            GD.Print($"\n===== {persona.Name} ({persona.Job})");
            var history = new List<LlmMessage>();
            foreach (var line in Script)
            {
                history.Add(new LlmMessage("user", line));
                var system = Prompts.NpcSystem(persona, "TestStreamer", 0f, new List<string>(), RoleZone.GetValueOrDefault(persona.Role, "the street"));
                var messages = new List<LlmMessage> { new("system", system) };
                messages.AddRange(history);
                var reply = LocalSession.CleanReply(await AiServices.Instance.Llm.ChatAsync(messages, LlmPriority.Dialogue,
                    temperature: LocalSession.DialogueTemperature, maxTokens: 90)) ?? "(no reply)";
                history.Add(new LlmMessage("assistant", reply));
                GD.Print($"  Streamer: {line}\n  {persona.Name}: {reply}");
            }
        }
        GD.Print("\n[NpcLab] done");
        GetTree().Quit();
    }
}
