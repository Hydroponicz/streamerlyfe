using System;
using System.Collections.Generic;
using Godot;

namespace StreamerLyfe;

public partial class ResultsScreen : Control
{
    public Action OnLeave;
    private readonly List<PlayerScore> _results;

    public ResultsScreen(List<PlayerScore> results) => _results = results;

    public ResultsScreen() : this(new List<PlayerScore>()) { }

    public override void _Ready()
    {
        UiKit.FullRect(this);
        AddChild(UiKit.FullRect(new ColorRect { Color = new Color(0.08f, 0.05f, 0.12f) }));
        var center = new CenterContainer();
        AddChild(UiKit.FullRect(center));
        var panel = UiKit.Panel(new Color(0.16f, 0.1f, 0.24f, 0.95f), 32);
        center.AddChild(panel);
        var v = UiKit.VBox(14);
        v.CustomMinimumSize = new Vector2(640, 0);
        panel.AddChild(v);

        v.AddChild(Centered(UiKit.Label("STREAM OVER", 56, UiKit.Accent)));
        if (_results.Count > 0)
            v.AddChild(Centered(UiKit.Label($"{_results[0].Name} wins with {(int)_results[0].Followers} followers!", 28, new Color(1f, 0.85f, 0.3f))));
        v.AddChild(new HSeparator());
        for (int i = 0; i < _results.Count; i++)
        {
            var r = _results[i];
            var line = UiKit.Label($"{i + 1}.  {r.Name}    {(int)r.Followers} followers   |   {r.ChallengesWon} challenges", 24,
                i == 0 ? new Color(1f, 0.85f, 0.3f) : Colors.White);
            v.AddChild(line);
        }
        v.AddChild(new HSeparator());
        if (NetworkManager.Instance.IsHost)
            v.AddChild(UiKit.Button("Back to lobby", () => NetworkManager.Instance.HostReturnToLobby(), 22));
        else
            v.AddChild(Centered(UiKit.Label("Waiting for the host to return to the lobby...", 18)));
        v.AddChild(UiKit.Button("Leave", () => OnLeave?.Invoke(), 18));
    }

    private static Control Centered(Label l)
    {
        l.HorizontalAlignment = HorizontalAlignment.Center;
        return l;
    }
}
