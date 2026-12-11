using System.Collections.Generic;
using System.Linq;
using Godot;

namespace StreamerLyfe;

/// <summary>Root of the game: switches between menu, lobby, match and results.</summary>
public partial class Main : Node
{
    private CanvasLayer _ui;
    private Control _screen;
    private Node3D _world;
    private LocalSession _session;
    private int _autostart;

    public Control CurrentScreen => _screen;

    private static NetworkManager Net => NetworkManager.Instance;
    private static MatchManager Match => MatchManager.Instance;

    public override void _Ready()
    {
        Settings.Load();
        InputSetup.Register();
        if (CmdArgs.Has("name")) Settings.Current.PlayerName = CmdArgs.Get("name");
        _autostart = CmdArgs.GetInt("autostart", 0);

        _ui = new CanvasLayer { Name = "UI", Layer = 10 };
        AddChild(_ui);

        Net.Connected += ShowLobby;
        Net.Disconnected += reason => { TearDownMatch(); ShowMenu(reason); };
        Net.LobbyReturned += () => { TearDownMatch(); ShowLobby(); };
        Match.LoadRequested += OnLoadMatch;
        Match.Ended += OnMatchEnded;

        ShowMenu("");
        if (CmdArgs.Has("shotdir")) AddChild(new ShotTaker { Name = "ShotTaker" });
        if (CmdArgs.Has("npc-lab")) AddChild(new NpcLab { Name = "NpcLab" });
        if (CmdArgs.Has("npc-traffic")) AddChild(new NpcTraffic { Name = "NpcTraffic" });

        if (CmdArgs.Has("host")) HostGame(Settings.Current.Port);
        else if (CmdArgs.Has("join"))
        {
            var target = CmdArgs.Get("join", "127.0.0.1");
            int port = Settings.Current.Port;
            if (target.Contains(':') && int.TryParse(target[(target.LastIndexOf(':') + 1)..], out var p)) { port = p; target = target[..target.LastIndexOf(':')]; }
            JoinGame(target, port);
        }
    }

    public override void _Process(double delta)
    {
        if (_autostart > 0 && _screen is LobbyScreen lobby)
            lobby.TryAutoStart(_autostart);
    }

    // ------------------------------------------------------------------ screens

    private void SetScreen(Control screen)
    {
        if (_screen != null && IsInstanceValid(_screen)) _screen.QueueFree();
        _screen = screen;
        if (screen != null) _ui.AddChild(screen);
    }

    private void ShowMenu(string status)
    {
        Input.MouseMode = Input.MouseModeEnum.Visible;
        var menu = new MainMenu(status)
        {
            OnHost = HostGame,
            OnJoin = JoinGame,
            OnSettings = () => ShowSettings(() => ShowMenu("")),
        };
        SetScreen(menu);
    }

    private void ShowSettings(System.Action onClose)
    {
        var panel = new SettingsPanel { OnClosed = onClose };
        SetScreen(panel);
    }

    private void ShowLobby()
    {
        Input.MouseMode = Input.MouseModeEnum.Visible;
        var lobby = new LobbyScreen
        {
            OnLeave = LeaveToMenu,
            OnOpenSettings = () => ShowSettings(ShowLobby),
        };
        SetScreen(lobby);
    }

    private void HostGame(int port)
    {
        var err = Net.Host(port);
        if (err != Error.Ok) ShowMenu($"Could not host on port {port}: {err}");
        else if (CmdArgs.Has("connect-chat")) Match.LiveChat.Connect(Settings.Current);
    }

    private void JoinGame(string address, int port)
    {
        if (string.IsNullOrWhiteSpace(address)) { ShowMenu("Enter the host's IP address."); return; }
        var err = Net.Join(address, port);
        if (err != Error.Ok) ShowMenu($"Could not connect: {err}");
        else if (_screen is MainMenu menu) menu.SetStatus($"Connecting to {address}:{port}...");
    }

    private void LeaveToMenu()
    {
        TearDownMatch();
        Match.LiveChat.Disconnect();
        Net.Leave();
        ShowMenu("");
    }

    // ------------------------------------------------------------------ match

    private void OnLoadMatch(MatchConfig cfg)
    {
        TearDownMatch();
        SetScreen(null);

        _world = new Node3D { Name = "World" };
        AddChild(_world);
        var data = DowntownBuilder.Build(_world, Net.IsHost);

        var roster = Net.OrderedRoster.ToList();
        PlayerController local = null;
        for (int i = 0; i < roster.Count; i++)
        {
            var info = roster[i];
            var pc = new PlayerController();
            pc.Setup(info.Id, info.Name, info.Look);
            pc.Position = data.PlayerSpawns[i % data.PlayerSpawns.Count];
            data.PlayersRoot.AddChild(pc);
            Match.Players[info.Id] = pc;
            if (info.Id == Net.LocalId) local = pc;
        }

        _session = new LocalSession { Name = "LocalSession" };
        _session.Init(local);
        _world.AddChild(_session);

        if (CmdArgs.Has("testbot")) _world.AddChild(new TestBot { Name = "TestBot" });

        var hud = new StreamHud { OnLeaveMatch = LeaveToMenu };
        SetScreen(hud);

        Match.AttachWorld(data);
    }

    private void OnMatchEnded(List<PlayerScore> results)
    {
        TearDownMatch();
        Input.MouseMode = Input.MouseModeEnum.Visible;
        SetScreen(new ResultsScreen(results) { OnLeave = LeaveToMenu });
    }

    private void TearDownMatch()
    {
        Match.DetachWorld();
        if (_world != null && IsInstanceValid(_world))
        {
            RemoveChild(_world);
            _world.QueueFree();
        }
        _world = null;
        _session = null;
        UiState.Typing = false;
        UiState.Paused = false;
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }
}
