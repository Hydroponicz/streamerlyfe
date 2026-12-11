using System.Linq;
using Godot;

namespace StreamerLyfe;

/// <summary>
/// Development aid, enabled with "--testbot". Drives the local player around (walk to NPCs, talk,
/// shove props) and, on the host, sends fake chat challenges and votes. Lets two headless instances
/// exercise the whole loop without anyone at the keyboard.
/// </summary>
public partial class TestBot : Node
{
    private float _think;
    private float _t;
    private Node3D _target;
    private int _step;
    private bool _chatSent;

    private static readonly string[] Lines =
    {
        "Hey, can you say I am a potato for my stream?",
        "Chat says you are the coolest person downtown. Is that true?",
        "Quick, say hi to my viewers!",
    };

    private bool _voiceTested;

    /// <summary>Speaks a line with an NPC voice (Piper), then hears it back (whisper) through the game's own code.</summary>
    private async void VoiceRoundTrip()
    {
        var ai = AiServices.Instance;
        if (!ai.Tts.IsAvailable || !ai.Stt.IsAvailable) return;
        _voiceTested = true;
        const string line = "Welcome to the Tipsy Pixel, try the blue screen.";
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var wav = await ai.Tts.SynthesizeAsync(line, 0);
        if (wav == null) { GD.Print("[TestBot] Voice round trip: Piper produced nothing"); return; }
        double tts = sw.Elapsed.TotalSeconds;
        var heard = await ai.Stt.TranscribeAsync(WavUtil.ToWhisperWav(wav.Data, wav.MixRate, false));
        GD.Print($"[TestBot] Voice round trip: said \"{line}\", heard \"{heard}\" (Piper {tts:0.0}s, {wav.Data.Length / 2 / (double)wav.MixRate:0.0}s of audio; whisper {sw.Elapsed.TotalSeconds - tts:0.0}s)");
    }

    public override void _Process(double delta)
    {
        if (!_voiceTested) VoiceRoundTrip();
        var m = MatchManager.Instance;
        var session = LocalSession.Instance;
        if (!m.Running || session?.Me == null) return;
        float dt = (float)delta;
        _t += dt;
        _think -= dt;

        if (NetworkManager.Instance.IsHost) HostChat();

        var me = session.Me;
        if (_target == null || !IsInstanceValid(_target) || _think <= 0)
        {
            _think = 6f;
            _step++;
            _target = _step % 2 == 0
                ? m.World.Npcs.Where(n => !n.IsSecurity).OrderBy(n => n.GlobalPosition.DistanceTo(me.GlobalPosition)).Skip(_step % 3).FirstOrDefault()
                : m.World.Props.OrderBy(p => p.GlobalPosition.DistanceTo(me.GlobalPosition)).FirstOrDefault();
        }
        if (_target == null) return;

        var d = (_target.GlobalPosition - me.GlobalPosition) with { Y = 0 };
        me.Rotation = new Vector3(0, Mathf.Atan2(-d.X, -d.Z), 0);
        if (d.Length() > 2.2f)
        {
            Input.ActionPress("move_forward");
        }
        else
        {
            Input.ActionRelease("move_forward");
            if (_target is Npc npc && !session.AwaitingReply)
            {
                _ = session.SayToNpc(npc, Lines[_step % Lines.Length]);
                _think = 0.5f;
                _target = null;
            }
            else if (_target is Prop)
            {
                me.DebugShove();
                _think = 0.5f;
                _target = null;
            }
        }
    }

    private void HostChat()
    {
        var hub = MatchManager.Instance.LiveChat;
        if (!_chatSent && _t > 3f)
        {
            _chatSent = true;
            hub.InjectDebug("viewer_amy", "!challenge Get Gus to say \"I am a potato\"");
            hub.InjectDebug("viewer_bob", "!challenge Make someone say \"say hi to my viewers\"");
            hub.InjectDebug("viewer_cat", "!challenge Convince a stranger you are a pigeon");
            hub.InjectDebug("bad_viewer", "!challenge say fuck");
            hub.InjectDebug("", "/vote");
        }
        if (MatchManager.Instance.ChallengePhase == ChallengePhase.Voting && (int)_t % 5 == 0 && (int)(_t - (float)GetProcessDeltaTime()) % 5 != 0)
        {
            hub.InjectDebug("voter1", "1");
            hub.InjectDebug("voter2", "!vote 2");
            hub.InjectDebug("voter3", "2");
        }
    }
}
