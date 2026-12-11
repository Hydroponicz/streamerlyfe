using Godot;

namespace StreamerLyfe;

/// <summary>
/// Development aid, enabled with "--shotdir=PATH": saves the lobby, then the match overlay with sample
/// chat and the selfie stick in several poses (swung, mid-swing, raised, short, outward), then quits.
/// Used to check visuals on machines without a monitor.
/// </summary>
public partial class ShotTaker : Node
{
    private string _dir;
    private float _t;
    private int _stage;
    private float _matchT;

    public override void _Ready() => _dir = CmdArgs.Get("shotdir");

    public override void _Process(double delta)
    {
        _t += (float)delta;
        var main = GetNode<Main>("/root/Main");
        switch (_stage)
        {
            case 0 when main.CurrentScreen is LobbyScreen && _t > 3f:
                Save("lobby.png");
                ((LobbyScreen)main.CurrentScreen).TryAutoStart(1);
                _stage = 1;
                break;
            case 1 when MatchManager.Instance.Running:
                _matchT += (float)delta;
                if (_matchT > 6f)
                {
                    (main.CurrentScreen as StreamHud)?.DevSample();
                    Next();
                }
                break;
            case >= 2:
                _matchT += (float)delta;
                if (_stage - 2 < Poses.Length && _matchT >= Poses[_stage - 2].wait)
                {
                    var (file, _, yaw, pitch, raised, length, flip) = Poses[_stage - 2];
                    Save(file);
                    if (_stage - 1 < Poses.Length) ApplyPose(Poses[_stage - 1]);
                    Next();
                }
                else if (_stage - 2 >= Poses.Length) GetTree().Quit();
                break;
        }
    }

    // (file to save, seconds to wait before saving, stick yaw, pitch, raised, length, flip camera before it)
    private static readonly (string file, float wait, float yaw, float pitch, bool raised, float length, bool flip)[] Poses =
    {
        ("selfie_cam.png", 1.5f, 0f, 0.15f, false, Tuning.StickLengthDefault, false),
        ("selfie_swing_moving.png", 0.12f, 55f, 0.15f, false, Tuning.StickLengthDefault, false),
        ("selfie_swing.png", 2f, 55f, 0.15f, false, Tuning.StickLengthDefault, false),
        ("selfie_raised.png", 2f, 0f, 0.15f, true, Tuning.StickLengthMax, false),
        ("selfie_short.png", 2f, -20f, 0.05f, false, Tuning.StickLengthMin, false),
        ("outward_cam.png", 2f, 0f, 0.15f, false, Tuning.StickLengthDefault, true),
        ("outward_swing.png", 2f, -45f, 0.3f, false, Tuning.StickLengthDefault, false),
    };

    private void Next()
    {
        _stage++;
        _matchT = 0;
        if (_stage == 2) ApplyPose(Poses[0]);
    }

    private static void ApplyPose((string file, float wait, float yaw, float pitch, bool raised, float length, bool flip) p)
    {
        LocalSession.Instance?.Me?.DebugStick(p.yaw, p.pitch, p.raised, p.length);
        if (p.flip) Input.ParseInputEvent(new InputEventAction { Action = "flip_camera", Pressed = true });
    }

    private void Save(string name)
    {
        var img = GetViewport().GetTexture().GetImage();
        var path = System.IO.Path.Combine(_dir, name);
        img.SavePng(path);
        GD.Print($"[Shot] {path}");
    }
}
