using Godot;

namespace StreamerLyfe;

/// <summary>
/// Development aid, enabled with "--shotdir=PATH": saves lobby, selfie-cam and outward-cam screenshots
/// and then quits. Used to check visuals on machines without a monitor.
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
                    Save("selfie_cam.png");
                    Input.ParseInputEvent(new InputEventAction { Action = "flip_camera", Pressed = true });
                    _stage = 2;
                    _matchT = 0;
                }
                break;
            case 2:
                _matchT += (float)delta;
                if (_matchT > 2f)
                {
                    Save("outward_cam.png");
                    GetTree().Quit();
                }
                break;
        }
    }

    private void Save(string name)
    {
        var img = GetViewport().GetTexture().GetImage();
        var path = System.IO.Path.Combine(_dir, name);
        img.SavePng(path);
        GD.Print($"[Shot] {path}");
    }
}
