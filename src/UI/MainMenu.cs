using System;
using Godot;

namespace StreamerLyfe;

public partial class MainMenu : Control
{
    public Action<int> OnHost;
    public Action<string, int> OnJoin;
    public Action OnSettings;

    private LineEdit _name, _address;
    private SpinBox _port;
    private Label _status;
    private readonly string _initialStatus;

    public MainMenu(string status = "") => _initialStatus = status;

    public override void _Ready()
    {
        UiKit.FullRect(this);
        var bg = new ColorRect { Color = new Color(0.1f, 0.06f, 0.16f) };
        AddChild(UiKit.FullRect(bg));

        var center = new CenterContainer();
        AddChild(UiKit.FullRect(center));
        var panel = UiKit.Panel(new Color(0.16f, 0.1f, 0.24f, 0.95f), 28);
        center.AddChild(panel);
        var v = UiKit.VBox(12);
        v.CustomMinimumSize = new Vector2(560, 0);
        panel.AddChild(v);

        var title = UiKit.Label("STREAMER LYFE", 64, UiKit.Accent);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        v.AddChild(title);
        var sub = UiKit.Label("IRL streaming party game - gray-box prototype", 18, new Color(0.85f, 0.85f, 0.95f));
        sub.HorizontalAlignment = HorizontalAlignment.Center;
        v.AddChild(sub);
        v.AddChild(new AiStatusLabel());
        v.AddChild(new HSeparator());

        var s = Settings.Current;
        _name = UiKit.Edit(s.PlayerName, "Your streamer name");
        _name.MaxLength = 16;
        v.AddChild(UiKit.Row("Streamer name", _name, 160));
        _address = UiKit.Edit(s.LastJoinAddress, "Host IP address");
        v.AddChild(UiKit.Row("Host address", _address, 160));
        _port = new SpinBox { MinValue = 1024, MaxValue = 65535, Value = s.Port, CustomMinimumSize = new Vector2(0, 36) };
        v.AddChild(UiKit.Row("Port", _port, 160));

        var buttons = UiKit.HBox(12);
        buttons.AddChild(Grow(UiKit.Button("Host game", () => { Save(); OnHost?.Invoke((int)_port.Value); }, 22)));
        buttons.AddChild(Grow(UiKit.Button("Join game", () => { Save(); OnJoin?.Invoke(_address.Text.Trim(), (int)_port.Value); }, 22)));
        v.AddChild(buttons);
        var buttons2 = UiKit.HBox(12);
        buttons2.AddChild(Grow(UiKit.Button("Settings (AI, voice, live chat)", () => { Save(); OnSettings?.Invoke(); })));
        buttons2.AddChild(Grow(UiKit.Button("Quit", () => GetTree().Quit())));
        v.AddChild(buttons2);

        _status = UiKit.Label(_initialStatus, 17, new Color(1f, 0.8f, 0.4f));
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        v.AddChild(_status);
    }

    public void SetStatus(string text) => _status.Text = text;

    private void Save()
    {
        var s = Settings.Current;
        s.PlayerName = string.IsNullOrWhiteSpace(_name.Text) ? "Streamer" : _name.Text.Trim();
        s.LastJoinAddress = _address.Text.Trim();
        s.Port = (int)_port.Value;
        Settings.Save();
    }

    private static Control Grow(Control c)
    {
        c.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return c;
    }
}
