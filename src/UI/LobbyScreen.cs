using System;
using System.Linq;
using Godot;

namespace StreamerLyfe;

/// <summary>
/// Lobby: customize your streamer (colors, hat, face, sunglasses), see who's in, and (host) pick the
/// match length, the content filter level and connect the real livestream chat.
/// </summary>
public partial class LobbyScreen : Control
{
    public Action OnLeave;
    public Action OnOpenSettings;

    private Appearance _look;
    private bool _ready;
    private VBoxContainer _roster;
    private CharacterVisual _preview;
    private Node3D _previewPivot;
    private ColorPickerButton _body, _shirt, _pants, _hatColor;
    private OptionButton _hat, _face, _filter;
    private CheckBox _glasses;
    private SpinBox _minutes;
    private Button _start, _readyBtn;
    private Label _chatStatus;
    private RichTextLabel _chatPreview;
    private float _chatRefresh;

    private static NetworkManager Net => NetworkManager.Instance;

    public override void _Ready()
    {
        UiKit.FullRect(this);
        AddChild(UiKit.FullRect(new ColorRect { Color = new Color(0.12f, 0.08f, 0.18f) }));
        _look = Appearance.FromJson(Net.LocalLook.ToJson());

        var margin = new MarginContainer();
        foreach (var side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 28);
        AddChild(UiKit.FullRect(margin));
        var columns = UiKit.HBox(24);
        margin.AddChild(columns);

        columns.AddChild(BuildLeftColumn());
        columns.AddChild(BuildPreview());
        columns.AddChild(BuildCustomizer());

        Net.RosterChanged += RefreshRoster;
        RefreshRoster();
        RefreshPreview();
        if (CmdArgs.Has("autoready") && !Net.IsHost) SetReady(true);
    }

    public override void _ExitTree() => Net.RosterChanged -= RefreshRoster;

    public override void _Process(double delta)
    {
        if (_previewPivot != null) _previewPivot.RotateY((float)delta * 0.6f);
        if (Net.IsHost)
        {
            _chatRefresh -= (float)delta;
            if (_chatRefresh <= 0)
            {
                _chatRefresh = 0.5f;
                var hub = MatchManager.Instance.LiveChat;
                _chatStatus.Text = hub.Status;
                _chatPreview.Text = string.Join("\n", hub.Recent.TakeLast(6).Select(m =>
                    $"[color=#{UiKit.ColorFor(m.User)}]{UiKit.Escape(m.User)}[/color]: {UiKit.Escape(m.Text)}"));
            }
            _start.Disabled = !Net.AllReady;
            _start.Text = Net.AllReady ? "START MATCH" : "Waiting for players to ready up...";
        }
    }

    // ------------------------------------------------------------------ layout

    private Control BuildLeftColumn()
    {
        var panel = UiKit.Panel(null, 18);
        panel.MouseFilter = MouseFilterEnum.Stop;
        panel.CustomMinimumSize = new Vector2(470, 0);
        var v = UiKit.VBox(10);
        panel.AddChild(v);

        v.AddChild(UiKit.Label("LOBBY", 40, UiKit.Accent));
        v.AddChild(UiKit.Label(Net.IsHost ? "You are hosting. Friends join with your IP address." : "Connected to host.", 16, new Color(0.8f, 0.8f, 0.9f)));
        v.AddChild(new AiStatusLabel(14) { HorizontalAlignment = HorizontalAlignment.Left });
        v.AddChild(UiKit.Label("Streamers (max 4)", 22));
        _roster = UiKit.VBox(4);
        v.AddChild(_roster);
        v.AddChild(new HSeparator());

        if (Net.IsHost)
        {
            v.AddChild(UiKit.Label("Match settings", 22));
            _minutes = new SpinBox { MinValue = 3, MaxValue = 60, Value = Settings.Current.DefaultMatchMinutes, Suffix = "min" };
            v.AddChild(UiKit.Row("Match length", _minutes, 150));
            _filter = new OptionButton();
            _filter.AddItem("Minimal (blocklist only)");
            _filter.AddItem("Standard (stream safe)");
            _filter.AddItem("Strict (family friendly)");
            _filter.Selected = (int)Settings.Current.DefaultFilterLevel;
            v.AddChild(UiKit.Row("Content filter", _filter, 150));

            v.AddChild(UiKit.Label("Real chat (your channel)", 22));
            _chatStatus = UiKit.Label("", 15, new Color(0.7f, 1f, 0.8f));
            _chatStatus.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            v.AddChild(_chatStatus);
            var chatButtons = UiKit.HBox();
            chatButtons.AddChild(UiKit.Button("Connect chat", () => MatchManager.Instance.LiveChat.Connect(Settings.Current), 16));
            chatButtons.AddChild(UiKit.Button("Disconnect", () => MatchManager.Instance.LiveChat.Disconnect(), 16));
            chatButtons.AddChild(UiKit.Button("Chat settings", () => OnOpenSettings?.Invoke(), 16));
            v.AddChild(chatButtons);
            _chatPreview = UiKit.Rich(15);
            _chatPreview.CustomMinimumSize = new Vector2(0, 120);
            v.AddChild(_chatPreview);

            _start = UiKit.Button("START MATCH", StartMatch, 24);
            v.AddChild(_start);
        }
        else
        {
            _readyBtn = UiKit.Button("READY UP", () => SetReady(!_ready), 24);
            v.AddChild(_readyBtn);
        }
        v.AddChild(UiKit.Button("Leave lobby", () => OnLeave?.Invoke(), 18));
        return panel;
    }

    private Control BuildPreview()
    {
        var container = new SubViewportContainer { Stretch = true, CustomMinimumSize = new Vector2(420, 600), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var vp = new SubViewport { OwnWorld3D = true, TransparentBg = true, Size = new Vector2I(420, 600), Msaa3D = Viewport.Msaa.Msaa4X };
        container.AddChild(vp);
        vp.AddChild(new Camera3D { Position = new Vector3(0, 1.15f, 3.3f), RotationDegrees = new Vector3(-6, 0, 0), Fov = 45, Current = true });
        vp.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-35, 25, 0), LightEnergy = 1.2f });
        vp.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.ClearColor,
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.6f, 0.6f, 0.7f),
                AmbientLightEnergy = 0.8f,
            },
        });
        _previewPivot = new Node3D { RotationDegrees = new Vector3(0, 180, 0) };
        vp.AddChild(_previewPivot);
        _preview = new CharacterVisual();
        _previewPivot.AddChild(_preview);
        var floor = MeshKit.Cylinder(1.0f, 1.0f, 0.1f, new Color(0.3f, 0.2f, 0.45f), new Vector3(0, -0.05f, 0));
        vp.AddChild(floor);
        return container;
    }

    private Control BuildCustomizer()
    {
        var panel = UiKit.Panel(null, 18);
        panel.MouseFilter = MouseFilterEnum.Stop;
        panel.CustomMinimumSize = new Vector2(430, 0);
        var v = UiKit.VBox(10);
        panel.AddChild(v);
        v.AddChild(UiKit.Label("Your look", 32, UiKit.Accent));

        _body = Picker(_look.BodyColor, c => _look.BodyColor = c);
        v.AddChild(UiKit.Row("Skin", _body, 130));
        _shirt = Picker(_look.ShirtColor, c => _look.ShirtColor = c);
        v.AddChild(UiKit.Row("Shirt", _shirt, 130));
        _pants = Picker(_look.PantsColor, c => _look.PantsColor = c);
        v.AddChild(UiKit.Row("Pants", _pants, 130));

        _hat = new OptionButton();
        foreach (var n in Enum.GetNames<HatType>()) _hat.AddItem(n);
        _hat.Selected = (int)_look.Hat;
        _hat.ItemSelected += i => { _look.Hat = (HatType)(int)i; Changed(); };
        v.AddChild(UiKit.Row("Hat", _hat, 130));
        _hatColor = Picker(_look.HatColor, c => _look.HatColor = c);
        v.AddChild(UiKit.Row("Hat color", _hatColor, 130));

        _face = new OptionButton();
        foreach (var n in Enum.GetNames<FaceType>()) _face.AddItem(n);
        _face.Selected = (int)_look.Face;
        _face.ItemSelected += i => { _look.Face = (FaceType)(int)i; Changed(); };
        v.AddChild(UiKit.Row("Face", _face, 130));

        _glasses = new CheckBox { Text = "Sunglasses", ButtonPressed = _look.Sunglasses };
        _glasses.Toggled += on => { _look.Sunglasses = on; Changed(); };
        v.AddChild(_glasses);

        v.AddChild(UiKit.Button("Randomize", Randomize, 18));
        v.AddChild(new HSeparator());
        var help = UiKit.Label(
            "Controls: WASD move, Shift sprint, Space jump, mouse aims the selfie stick, C flips the camera, " +
            "F or left click shoves, hold V to talk to NPCs, T to type to them, Esc for the menu.", 15, new Color(0.8f, 0.8f, 0.9f));
        help.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        v.AddChild(help);
        return panel;
    }

    private ColorPickerButton Picker(string hex, Action<string> set)
    {
        var p = new ColorPickerButton { Color = Color.FromHtml(hex), EditAlpha = false, CustomMinimumSize = new Vector2(120, 36) };
        p.ColorChanged += c => { set("#" + c.ToHtml(false)); Changed(); };
        return p;
    }

    // ------------------------------------------------------------------ actions

    private void Changed()
    {
        RefreshPreview();
        Net.PushLocalPlayer(_look, _ready);
    }

    private void Randomize()
    {
        _look = Appearance.Random(new Random());
        _body.Color = Color.FromHtml(_look.BodyColor);
        _shirt.Color = Color.FromHtml(_look.ShirtColor);
        _pants.Color = Color.FromHtml(_look.PantsColor);
        _hatColor.Color = Color.FromHtml(_look.HatColor);
        _hat.Selected = (int)_look.Hat;
        _face.Selected = (int)_look.Face;
        _glasses.ButtonPressed = _look.Sunglasses;
        Changed();
    }

    private void SetReady(bool ready)
    {
        _ready = ready;
        if (_readyBtn != null) _readyBtn.Text = ready ? "READY! (click to cancel)" : "READY UP";
        Net.PushLocalPlayer(_look, _ready);
    }

    private void StartMatch()
    {
        if (!Net.AllReady) return;
        var s = Settings.Current;
        s.DefaultMatchMinutes = (int)_minutes.Value;
        s.DefaultFilterLevel = (FilterLevel)_filter.Selected;
        Settings.Save();
        var cfg = new MatchConfig { Seconds = (float)_minutes.Value * 60f, Filter = s.DefaultFilterLevel };
        if (CmdArgs.Has("match-seconds")) cfg.Seconds = CmdArgs.GetInt("match-seconds", 120);
        Net.PushLocalPlayer(_look, true);
        MatchManager.Instance.HostStartMatch(cfg);
    }

    /// <summary>Used by the --autostart test switch.</summary>
    public void TryAutoStart(int needed)
    {
        if (Net.IsHost && Net.Roster.Count >= needed && Net.AllReady) StartMatch();
    }

    private void RefreshPreview() => _preview?.Build(_look, holdsStick: true);

    private void RefreshRoster()
    {
        if (_roster == null) return;
        foreach (var c in _roster.GetChildren()) c.QueueFree();
        foreach (var p in Net.OrderedRoster)
        {
            string tag = p.Id == 1 ? "HOST" : p.Ready ? "READY" : "not ready";
            var color = p.Id == 1 || p.Ready ? new Color(0.5f, 1f, 0.6f) : new Color(1f, 0.7f, 0.5f);
            string you = p.Id == Net.LocalId ? " (you)" : "";
            _roster.AddChild(UiKit.Label($"{p.Name}{you}  -  {tag}", 19, color));
        }
        for (int i = Net.Roster.Count; i < NetworkManager.MaxPlayers; i++)
            _roster.AddChild(UiKit.Label("(open slot)", 17, new Color(0.5f, 0.5f, 0.6f)));
    }
}
