using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace StreamerLyfe;

/// <summary>
/// The in-match overlay, styled like a phone IRL-streaming app in landscape: viewer count and stream
/// title top left, connection stats top right, round buttons down the right edge, chat and an audio
/// meter bottom left, bitrate / fps / rec timer / lens temperatures along the bottom. The game's own
/// information is fitted into that look: followers next to the viewers, security heat, ban strikes and
/// chat mood as status pills, the chat challenge as a pinned chat message, the leaderboard under the
/// connection stats and game alerts as highlighted chat lines. The connection and phone numbers are
/// decoration only. Also holds the pause menu and the host's F2 debug chat box.
/// </summary>
public partial class StreamHud : Control
{
    public Action OnLeaveMatch;

    // Top left
    private Label _viewers, _followers, _titleTop, _titleBottom, _strikes, _heatLabel, _mood, _hostChat;
    private PanelContainer _strikesPill, _moodPill, _chasePill, _collabPill;
    private ProgressBar _heat;
    // Top right
    private Label _wifiRate, _wifiTotal, _cellRate, _cellTotal, _power;
    private VBoxContainer _board;
    // Right edge
    private HudRoundButton _menuBtn, _bellBtn, _raiseBtn, _flipBtn, _micBtn;
    // Bottom left
    private AudioMeter _meter;
    private RichTextLabel _chat, _pin;
    private PanelContainer _pinPanel;
    // Bottom bar
    private Label _bitrate, _fps, _rec, _hints;
    private Label _frontLabel, _backLabel;
    private readonly Label[] _temps = new Label[4];
    // Centre
    private RichTextLabel _caption;
    private PanelContainer _captionPanel, _promptPanel, _toastPanel, _offlinePanel;
    private Label _prompt, _toast, _offline;
    private LineEdit _typeBox, _debugBox;
    private Control _pausePanel;
    private Npc _typeTarget;

    private readonly Queue<(float at, ChatLine line)> _pendingChat = new();
    private readonly List<string> _chatLines = new();
    private const int MaxChatLines = 13;
    private float _clock;
    private float _captionTimer, _toastTimer, _alertTimer;
    private readonly PhoneStats _stats = new();
    private Texture2D[] _badges;

    private static MatchManager Match => MatchManager.Instance;

    public override void _Ready()
    {
        UiKit.FullRect(this);
        MouseFilter = MouseFilterEnum.Ignore;
        _badges = new[] { Badge(new Color(0.3f, 0.85f, 0.4f)), Badge(new Color(0.6f, 0.4f, 1f)), Badge(new Color(0.25f, 0.6f, 1f)), Badge(new Color(1f, 0.75f, 0.2f)) };

        BuildTopLeft();
        BuildTopRight();
        BuildRightButtons();
        BuildChat();
        BuildBottomBar();
        BuildCentre();
        BuildPauseMenu();

        Match.ScoresUpdated += RefreshScores;
        Match.ChallengeChanged += RefreshChallenge;
        Match.Notified += OnNotification;
        Match.Feed += AddAlert;
        Match.NpcSpoke += OnNpcSpoke;
        if (LocalSession.Instance != null)
        {
            LocalSession.Instance.Hint += ShowToast;
            LocalSession.Instance.TypingRequested += OpenTyping;
            LocalSession.Instance.Chat.MessagesReady += QueueChat;
        }
        RefreshScores();
        RefreshChallenge();
    }

    public override void _ExitTree()
    {
        Match.ScoresUpdated -= RefreshScores;
        Match.ChallengeChanged -= RefreshChallenge;
        Match.Notified -= OnNotification;
        Match.Feed -= AddAlert;
        Match.NpcSpoke -= OnNpcSpoke;
        UiState.Typing = false;
        UiState.Paused = false;
    }

    // ------------------------------------------------------------------ layout

    private void BuildTopLeft()
    {
        _viewers = HudStyle.Text("0", 15);
        var viewersPill = HudStyle.Pill(HudStyle.Row(5, new HudIcon(HudIconKind.Person, 16), _viewers));
        _followers = HudStyle.Text("0", 15, new Color(1f, 0.82f, 0.4f));
        var followersPill = HudStyle.Pill(HudStyle.Row(5, new HudIcon(HudIconKind.Heart, 15, new Color(1f, 0.45f, 0.6f)), _followers));

        string name = (LocalSession.Instance?.Me?.DisplayName ?? "Streamer").ToUpperInvariant();
        _titleTop = HudStyle.Text($"{name} IRL | DOWNTOWN WALKAROUND", 11);
        _titleBottom = HudStyle.Text("", 11, HudStyle.Dim);
        var titlePill = HudStyle.Pill(HudStyle.Column(0, _titleTop, _titleBottom), radius: 8, padY: 3);

        var row1 = HudStyle.Row(6, viewersPill, followersPill, titlePill);

        // Game status pills: security heat, ban strikes, chat mood, alerts.
        _heatLabel = HudStyle.Text("SECURITY", 11, new Color(0.75f, 0.85f, 1f));
        _heat = new ProgressBar { MaxValue = Tuning.HeatChaseThreshold * 1.5f, ShowPercentage = false, CustomMinimumSize = new Vector2(70, 8), SizeFlagsVertical = SizeFlags.ShrinkCenter };
        var heatBg = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.15f) };
        heatBg.SetCornerRadiusAll(4);
        var heatFill = new StyleBoxFlat { BgColor = new Color(1f, 0.4f, 0.25f) };
        heatFill.SetCornerRadiusAll(4);
        _heat.AddThemeStyleboxOverride("background", heatBg);
        _heat.AddThemeStyleboxOverride("fill", heatFill);
        var heatPill = HudStyle.Pill(HudStyle.Row(5, new HudIcon(HudIconKind.Shield, 14, new Color(0.7f, 0.8f, 1f)), _heatLabel, _heat));

        _strikes = HudStyle.Text("", 11);
        _strikesPill = HudStyle.Pill(HudStyle.Row(5, new HudIcon(HudIconKind.Warning, 14, HudStyle.Warn), _strikes));
        _mood = HudStyle.Text("", 11);
        _moodPill = HudStyle.Pill(_mood);
        _chasePill = HudStyle.Pill(HudStyle.Text("SECURITY IS CHASING YOU", 12), new Color(0.85f, 0.1f, 0.15f, 0.85f), new Color(1, 0.6f, 0.6f, 0.6f));
        _collabPill = HudStyle.Pill(HudStyle.Text($"COLLAB x{Tuning.CollabViewerMult} VIEWERS", 11, new Color(0.6f, 1f, 0.95f)));
        var row2 = HudStyle.Row(6, heatPill, _strikesPill, _moodPill, _collabPill, _chasePill);

        var column = HudStyle.Column(6, row1, row2);
        if (NetworkManager.Instance.IsHost)
        {
            _hostChat = HudStyle.Text("", 11, new Color(0.7f, 1f, 0.8f, 0.85f));
            column.AddChild(_hostChat);
        }
        AddChild(HudStyle.Place(column, LayoutPreset.TopLeft, new Vector2(14, 12), GrowDirection.End, GrowDirection.End));
    }

    private void BuildTopRight()
    {
        _wifiRate = HudStyle.Text("", 11);
        _wifiTotal = HudStyle.Text("", 11, HudStyle.Dim);
        var wifi = HudStyle.Pill(HudStyle.Column(0, HudStyle.Text("WiFi", 11, HudStyle.Dim), _wifiRate, _wifiTotal), radius: 6, padX: 8, padY: 3);
        wifi.CustomMinimumSize = new Vector2(86, 0);
        _cellRate = HudStyle.Text("", 11);
        _cellTotal = HudStyle.Text("", 11, HudStyle.Dim);
        var cell = HudStyle.Pill(HudStyle.Column(0, HudStyle.Text("Cell - 5G", 11, HudStyle.Dim), _cellRate, _cellTotal), radius: 6, padX: 8, padY: 3);
        cell.CustomMinimumSize = new Vector2(86, 0);
        _power = HudStyle.Text("", 10, HudStyle.Dim);
        var row = HudStyle.Row(8, wifi, cell, _power);

        _board = HudStyle.Column(4);
        _board.Alignment = BoxContainer.AlignmentMode.End;
        var column = HudStyle.Column(8, row, _board);
        column.Alignment = BoxContainer.AlignmentMode.End;
        AddChild(HudStyle.Place(column, LayoutPreset.TopRight, new Vector2(-78, 12), GrowDirection.Begin, GrowDirection.End));
    }

    private void BuildRightButtons()
    {
        _menuBtn = Button(HudIconKind.Menu, 44, "Esc", 0.15f);
        _bellBtn = Button(HudIconKind.Bell, 44, "", 0.27f);
        _raiseBtn = Button(HudIconKind.Raise, 44, "Q", 0.55f);
        _flipBtn = Button(HudIconKind.Flip, 44, "C", 0.68f);
        _micBtn = new HudRoundButton(HudIconKind.MicOff, 62, "V");
        AddChild(HudStyle.Place(_micBtn, LayoutPreset.BottomRight, new Vector2(-14 - 62, -22 - _micBtn.CustomMinimumSize.Y), GrowDirection.End, GrowDirection.End));
    }

    private HudRoundButton Button(HudIconKind kind, float d, string key, float yFraction)
    {
        var b = new HudRoundButton(kind, d, key);
        b.SetAnchorsPreset(LayoutPreset.TopRight);
        b.AnchorLeft = b.AnchorRight = 1f;
        b.AnchorTop = b.AnchorBottom = yFraction;
        b.OffsetLeft = b.OffsetRight = -23 - d;
        b.OffsetTop = b.OffsetBottom = -d / 2f;
        b.GrowHorizontal = GrowDirection.End;
        b.GrowVertical = GrowDirection.End;
        AddChild(b);
        return b;
    }

    private void BuildChat()
    {
        _meter = new AudioMeter();
        AddChild(HudStyle.Place(_meter, LayoutPreset.BottomLeft, new Vector2(18, -60 - _meter.CustomMinimumSize.Y), GrowDirection.End, GrowDirection.End));

        _pin = HudStyle.Rich(14);
        _pin.CustomMinimumSize = new Vector2(440, 0);
        _pinPanel = HudStyle.Pill(HudStyle.Row(6, new HudIcon(HudIconKind.Pin, 14, new Color(1f, 0.5f, 0.8f)) { SizeFlagsVertical = SizeFlags.ShrinkBegin }, _pin),
            new Color(0.1f, 0.02f, 0.12f, 0.62f), new Color(1f, 0.5f, 0.85f, 0.45f), radius: 8, padX: 8, padY: 6);

        _chat = HudStyle.Rich(16, fit: false);
        _chat.CustomMinimumSize = new Vector2(470, 330);
        _chat.ScrollFollowing = true;
        _chat.ScrollActive = true;
        _chat.GetVScrollBar().Modulate = Colors.Transparent;   // follows the newest line, no visible bar

        var column = HudStyle.Column(8, _pinPanel, _chat);
        column.Alignment = BoxContainer.AlignmentMode.End;
        AddChild(HudStyle.Place(column, LayoutPreset.BottomLeft, new Vector2(56, -58), GrowDirection.End, GrowDirection.Begin));
    }

    private void BuildBottomBar()
    {
        _bitrate = HudStyle.Text("", 13);
        _fps = HudStyle.Text("30 fps", 13);
        var left = HudStyle.Row(8,
            HudStyle.Pill(HudStyle.Text("bond · srt", 13), radius: 8, padX: 10),
            HudStyle.Pill(_bitrate, radius: 8, padX: 10),
            HudStyle.Pill(_fps, radius: 8, padX: 10));
        AddChild(HudStyle.Place(left, LayoutPreset.BottomLeft, new Vector2(18, -14), GrowDirection.End, GrowDirection.Begin));

        // Rec timer: counts down to the end of the match.
        _rec = HudStyle.Text("00:00", 15);
        var recPill = HudStyle.Pill(_rec, radius: 8, padX: 12);
        var recButton = new Control { CustomMinimumSize = new Vector2(34, 34), MouseFilter = MouseFilterEnum.Ignore };
        recButton.Draw += () =>
        {
            var box = new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.35f), BorderColor = new Color(1, 1, 1, 0.55f) };
            box.SetBorderWidthAll(2);
            box.SetCornerRadiusAll(9);
            recButton.DrawStyleBox(box, new Rect2(Vector2.Zero, recButton.Size));
            var dot = new StyleBoxFlat { BgColor = HudStyle.Rec };
            dot.SetCornerRadiusAll(4);
            recButton.DrawStyleBox(dot, new Rect2(9, 9, 16, 16));
        };
        var recColumn = HudStyle.Column(6, recPill, recButton);
        recColumn.Alignment = BoxContainer.AlignmentMode.End;
        recPill.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        recButton.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        AddChild(HudStyle.Place(recColumn, LayoutPreset.CenterBottom, new Vector2(0, -10), GrowDirection.Both, GrowDirection.Begin));

        // Lens temperatures, the active camera's row highlighted.
        var grid = new GridContainer { Columns = 3, MouseFilter = MouseFilterEnum.Ignore };
        grid.AddThemeConstantOverride("h_separation", 6);
        grid.AddThemeConstantOverride("v_separation", 5);
        _frontLabel = HudStyle.Text("FRONT", 12);
        _backLabel = HudStyle.Text("BACK", 12);
        grid.AddChild(_frontLabel);
        for (int i = 0; i < 4; i++)
        {
            if (i == 2) grid.AddChild(_backLabel);
            _temps[i] = HudStyle.Text("", 12);
            _temps[i].HorizontalAlignment = HorizontalAlignment.Center;
            _temps[i].CustomMinimumSize = new Vector2(36, 0);
            grid.AddChild(HudStyle.Pill(_temps[i], radius: 5, padX: 4, padY: 1));
        }
        AddChild(HudStyle.Place(grid, LayoutPreset.BottomRight, new Vector2(-100, -16), GrowDirection.Begin, GrowDirection.Begin));

        _hints = HudStyle.Text("F shove · T type · wheel stick length", 11, new Color(1, 1, 1, 0.45f));
        AddChild(HudStyle.Place(_hints, LayoutPreset.BottomRight, new Vector2(-100, -78), GrowDirection.Begin, GrowDirection.Begin));
    }

    private void BuildCentre()
    {
        _toast = HudStyle.Text("", 15);
        _toastPanel = HudStyle.Pill(_toast, radius: 12, padX: 14, padY: 6);
        _toastPanel.Visible = false;
        AddChild(HudStyle.Place(_toastPanel, LayoutPreset.CenterTop, new Vector2(0, 96), GrowDirection.Both, GrowDirection.End));

        // NPC captions, typing box and the talk prompt sit above the rec timer.
        _caption = HudStyle.Rich(19);
        _caption.CustomMinimumSize = new Vector2(560, 0);
        _captionPanel = HudStyle.Pill(_caption, new Color(0, 0, 0, 0.62f), radius: 10, padX: 14, padY: 8);
        _captionPanel.Visible = false;
        _prompt = HudStyle.Text("", 14);
        _promptPanel = HudStyle.Pill(_prompt, radius: 12, padX: 12, padY: 4);
        _promptPanel.Visible = false;
        _promptPanel.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        _typeBox = UiKit.Edit("", "Say something... (Enter to send, Esc to cancel)", 560);
        _typeBox.Visible = false;
        _typeBox.MaxLength = 240;
        _typeBox.AddThemeStyleboxOverride("normal", HudStyle.Box(new Color(0, 0, 0, 0.7f), new Color(1, 1, 1, 0.4f), 10, 12, 6));
        _typeBox.AddThemeStyleboxOverride("focus", HudStyle.Box(new Color(0, 0, 0, 0.7f), new Color(1, 0.5f, 0.85f, 0.8f), 10, 12, 6));
        _typeBox.TextSubmitted += SubmitTyping;
        var column = HudStyle.Column(8, _captionPanel, _promptPanel, _typeBox);
        column.Alignment = BoxContainer.AlignmentMode.End;
        AddChild(HudStyle.Place(column, LayoutPreset.CenterBottom, new Vector2(40, -108), GrowDirection.Both, GrowDirection.Begin));

        _offline = HudStyle.Text("", 30);
        _offline.HorizontalAlignment = HorizontalAlignment.Center;
        _offlinePanel = HudStyle.Pill(_offline, new Color(0, 0, 0, 0.78f), new Color(1, 0.3f, 0.3f, 0.6f), 14, 28, 16);
        _offlinePanel.Visible = false;
        AddChild(HudStyle.Place(_offlinePanel, LayoutPreset.Center, new Vector2(0, -40), GrowDirection.Both, GrowDirection.Both));

        _debugBox = UiKit.Edit("", "Fake chat (host): !challenge ..., 1/2/3 to vote, @name msg, /vote, /award name, /end", 640);
        _debugBox.Visible = false;
        _debugBox.TextSubmitted += SubmitDebug;
        AddChild(HudStyle.Place(_debugBox, LayoutPreset.CenterTop, new Vector2(0, 140), GrowDirection.Both, GrowDirection.End));
    }

    private void BuildPauseMenu()
    {
        var center = new CenterContainer { Visible = false };
        AddChild(UiKit.FullRect(center));
        _pausePanel = center;
        var panel = HudStyle.Pill(null, new Color(0.07f, 0.07f, 0.08f, 0.96f), new Color(1, 1, 1, 0.2f), 18, 24, 20);
        panel.MouseFilter = MouseFilterEnum.Stop;
        center.AddChild(panel);
        var v = UiKit.VBox(10);
        v.CustomMinimumSize = new Vector2(340, 0);
        panel.AddChild(v);
        v.AddChild(HudStyle.Text("Menu", 30));
        v.AddChild(HudStyle.Text("You're still live: the match keeps running.", 14, HudStyle.Dim));
        v.AddChild(UiKit.Button("Resume", TogglePause));
        v.AddChild(UiKit.Button("Leave match", () => OnLeaveMatch?.Invoke()));
        v.AddChild(UiKit.Button("Quit to desktop", () => GetTree().Quit()));
    }

    private static Texture2D Badge(Color c)
    {
        var img = Image.CreateEmpty(14, 14, false, Image.Format.Rgba8);
        img.Fill(c);
        var dark = c.Darkened(0.35f);
        for (int i = 0; i < 14; i++)
        {
            img.SetPixel(i, 0, dark); img.SetPixel(i, 13, dark);
            img.SetPixel(0, i, dark); img.SetPixel(13, i, dark);
        }
        foreach (var (x, y) in new[] { (0, 0), (13, 0), (0, 13), (13, 13) }) img.SetPixel(x, y, Colors.Transparent);
        return ImageTexture.CreateFromImage(img);
    }

    // ------------------------------------------------------------------ per frame

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _clock += dt;
        _rec.Text = UiKit.Clock(Match.TimeLeft).PadLeft(5, '0');

        bool chatChanged = false;
        while (_pendingChat.Count > 0 && _pendingChat.Peek().at <= _clock)
        {
            var line = _pendingChat.Dequeue().line;
            AddChatLine(line.User, line.Text);
            chatChanged = true;
        }
        if (chatChanged) RenderChat();

        if (_captionTimer > 0 && (_captionTimer -= dt) <= 0) _captionPanel.Visible = false;
        if (_toastTimer > 0 && (_toastTimer -= dt) <= 0) _toastPanel.Visible = false;
        if (_alertTimer > 0) _alertTimer -= dt;
        _bellBtn.Badge = _alertTimer > 0;

        if (Match.ChallengePhase != ChallengePhase.Idle || ((int)(_clock * 2) % 2 == 0)) RefreshChallenge();

        var session = LocalSession.Instance;
        var me = session?.Me;
        if (me != null)
        {
            string prompt = session.Recording ? "Recording... release V to send"
                : session.Transcribing ? "Listening..."
                : session.AwaitingReply ? "..."
                : session.TalkTarget != null && !UiState.Typing ? $"Talk to {session.TalkTarget.DisplayName}: hold V to speak or press T to type"
                : "";
            _prompt.Text = prompt;
            _promptPanel.Visible = prompt.Length > 0;

            _micBtn.SetState(session.Recording || session.Transcribing,
                session.Recording || session.Transcribing ? HudIconKind.Mic : HudIconKind.MicOff,
                session.Recording ? HudStyle.Rec : new Color(0.9f, 0.6f, 0.1f));
            _flipBtn.SetState(!me.FrontCamera, litColor: new Color(0.25f, 0.45f, 0.9f, 0.85f));
            _raiseBtn.SetState(me.StickRaised, litColor: new Color(0.25f, 0.45f, 0.9f, 0.85f));
            _menuBtn.SetState(UiState.Paused, litColor: new Color(1, 1, 1, 0.3f));
            _frontLabel.Modulate = me.FrontCamera ? Colors.White : new Color(1, 1, 1, 0.45f);
            _backLabel.Modulate = me.FrontCamera ? new Color(1, 1, 1, 0.45f) : Colors.White;
            _temps[0].Modulate = _temps[1].Modulate = _frontLabel.Modulate;
            _temps[2].Modulate = _temps[3].Modulate = _backLabel.Modulate;

            var score = Match.LocalScore;
            string offline = score != null && score.BanLeft > 0 ? $"STREAM OFFLINE\nBanned for {UiKit.Clock(score.BanLeft)}"
                : me.IsStunned ? "THROWN OUT!" : "";
            _offline.Text = offline;
            _offlinePanel.Visible = offline.Length > 0;
            _chasePill.Visible = score?.Chased == true && (int)(_clock * 3) % 2 == 0;

            // Audio meter: you talking is loud, someone talking to you is medium, street noise is low.
            float level = session.Recording ? 0.55f + 0.35f * Mathf.Abs(Mathf.Sin(_clock * 9f) * Mathf.Sin(_clock * 3.7f))
                : _captionPanel.Visible ? 0.3f + 0.25f * Mathf.Abs(Mathf.Sin(_clock * 7f))
                : 0.1f + 0.06f * Mathf.Abs(Mathf.Sin(_clock * 2.3f));
            _meter.Feed(level, dt);

            _titleBottom.Text = $"NOW: {session.CurrentZone.ToUpperInvariant()} · TYPE !challenge TO DARE ME";
        }

        if (_stats.Tick(dt))
        {
            _wifiRate.Text = $"{_stats.WifiKbps} kbps";
            _wifiTotal.Text = $"{_stats.WifiMb:0.0}MB";
            _cellRate.Text = $"{_stats.CellKbps} kbps";
            _cellTotal.Text = $"{_stats.CellMb:0.0}MB";
            _power.Text = $"{_stats.MilliAmps} mA\n{_stats.MilliWatts} mW\n{_stats.BatteryC:0.0} °C";
            _bitrate.Text = $"{(_stats.WifiKbps + _stats.CellKbps) / 1000f:0.0}Mbps, {_stats.WifiMb + _stats.CellMb:0.0}MB";
            _fps.Text = $"{_stats.Fps} fps";
            for (int i = 0; i < 4; i++) _temps[i].Text = $"{_stats.LensC[i]}°";
            _temps[3].AddThemeColorOverride("font_color", _stats.LensC[3] >= 100 ? new Color(1f, 0.6f, 0.4f) : Colors.White);
        }

        if (_hostChat != null && (int)(_clock * 2) != (int)((_clock - dt) * 2))
            _hostChat.Text = $"Real chat: {Match.LiveChat.Status}   ·   challenge ideas waiting: {Match.ChallengePoolSize}";
    }

    public override void _Input(InputEvent e)
    {
        if (e.IsActionPressed("pause"))
        {
            if (UiState.Typing) { if (_debugBox.Visible) CloseDebug(); else CloseTyping(); }
            else TogglePause();
            GetViewport().SetInputAsHandled();
        }
        else if (e.IsActionPressed("debug_chat") && NetworkManager.Instance.IsHost && !UiState.Typing)
        {
            if (_debugBox.Visible) CloseDebug();
            else
            {
                _debugBox.Visible = true;
                UiState.Typing = true;
                Input.MouseMode = Input.MouseModeEnum.Visible;
                _debugBox.CallDeferred(Control.MethodName.GrabFocus);
            }
            GetViewport().SetInputAsHandled();
        }
    }

    // ------------------------------------------------------------------ data refresh

    private void RefreshScores()
    {
        var s = Match.LocalScore;
        if (s != null)
        {
            _viewers.Text = HudStyle.Thousands(s.Viewers);
            _followers.Text = HudStyle.Thousands(s.Followers);
            _collabPill.Visible = s.Collab;
            _strikes.Text = $"STRIKES {s.Strikes}/{Tuning.StrikesForBan}";
            HudStyle.Restyle(_strikesPill, border: s.Strikes > 0 ? new Color(1f, 0.8f, 0.25f, 0.7f) : null);
            _heat.Value = s.Heat;
            _heatLabel.Text = s.Heat > 0.01f ? "SECURITY" : "SECURITY CALM";
            _heat.Visible = s.Heat > 0.01f;
            _mood.Text = s.Hype > 0.5f ? "CHAT IS HYPED" : s.Hype < -0.3f ? "chat is getting bored..." : "";
            _mood.AddThemeColorOverride("font_color", s.Hype > 0.5f ? HudStyle.Good : HudStyle.Dim);
            _moodPill.Visible = _mood.Text.Length > 0;
        }

        foreach (var child in _board.GetChildren()) child.QueueFree();
        int rank = 0;
        foreach (var x in Match.Scores.Values.OrderByDescending(x => x.Followers))
        {
            rank++;
            bool mine = x.Id == Match.LocalId;
            var name = HudStyle.Text($"#{rank}  {x.Name}", 12, mine ? new Color(1f, 0.55f, 0.88f) : Colors.White);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var row = HudStyle.Row(5, name);
            if (x.BanLeft > 0) row.AddChild(HudStyle.Text("BANNED", 11, new Color(1f, 0.4f, 0.4f)));
            row.AddChild(HudStyle.Text(HudStyle.Thousands(x.Followers), 12, new Color(1f, 0.82f, 0.4f)));
            row.AddChild(new HudIcon(HudIconKind.Heart, 12, new Color(1f, 0.45f, 0.6f)));
            var pill = HudStyle.Pill(row, border: mine ? new Color(1f, 0.55f, 0.88f, 0.55f) : null, radius: 8, padX: 8, padY: 2);
            pill.CustomMinimumSize = new Vector2(190, 0);
            _board.AddChild(pill);
        }
    }

    private void RefreshChallenge()
    {
        var m = Match;
        switch (m.ChallengePhase)
        {
            case ChallengePhase.Voting:
            {
                var lines = m.VoteOptions.Select((o, i) =>
                {
                    int votes = i < m.VoteCounts.Length ? m.VoteCounts[i] : 0;
                    return $"[b]{i + 1}.[/b] {UiKit.Escape(o.Text)}  [color=#ffd23f]{votes}[/color]";
                });
                _pin.Text = $"[color=#ff8ad8][b]CHAT IS VOTING[/b][/color] [color=#aaaaaa]{UiKit.Clock(m.ChallengeTimeLeft)} · type 1, 2 or 3[/color]\n" + string.Join("\n", lines);
                break;
            }
            case ChallengePhase.Active when m.ActiveChallenge != null:
            {
                var c = m.ActiveChallenge;
                string done = m.ChallengeFinishers.Count == 0 ? "" :
                    "\n[color=#4ee08a]Done: " + string.Join(", ", m.ChallengeFinishers.Select(id => UiKit.Escape(NetworkManager.Instance.NameOf(id)))) + "[/color]";
                string mine = m.ChallengeFinishers.Contains(m.LocalId) ? " [color=#4ee08a]you did it![/color]" : "";
                string by = c.Platform == "Game" ? "" : $" [color=#aaaaaa]from {UiKit.Escape(c.Platform)} chat[/color]";
                _pin.Text = $"[color=#ff8ad8][b]CHALLENGE[/b][/color] [color=#aaaaaa]{UiKit.Clock(m.ChallengeTimeLeft)}[/color]{mine}{by}\n[b]{UiKit.Escape(c.Text)}[/b]{done}";
                break;
            }
            default:
                _pin.Text = m.Running && m.NextChallengeIn > 0 && NetworkManager.Instance.IsHost
                    ? $"[color=#aaaaaa]Next chat challenge vote in {UiKit.Clock(m.NextChallengeIn)}. Chat: type[/color] [b]!challenge your idea[/b]"
                    : "[color=#aaaaaa]Waiting for the next chat challenge. Chat: type[/color] [b]!challenge your idea[/b]";
                break;
        }
    }

    // ------------------------------------------------------------------ chat

    private void QueueChat(List<ChatLine> lines)
    {
        float spacing = Mathf.Max(0.4f, Settings.Current.VirtualChatIntervalSec / Mathf.Max(1, lines.Count));
        float t = Mathf.Max(_clock, _pendingChat.Count > 0 ? _pendingChat.Last().at : _clock);
        foreach (var l in lines)
        {
            t += spacing * (float)GD.RandRange(0.5, 1.2);
            _pendingChat.Enqueue((t, l));
        }
    }

    private void AddChatLine(string user, string text)
    {
        // A viewer's badges stay the same every time they talk.
        int h = 0;
        foreach (var ch in user ?? "") h = h * 31 + ch;
        h = Math.Abs(h);
        int badges = h % 5 == 0 ? 2 : h % 3 == 0 ? 1 : 0;
        string badgeCodes = string.Concat(Enumerable.Range(0, badges).Select(i => (char)('0' + (h / (i + 7)) % _badges.Length)));
        _chatLines.Add($"{badgeCodes}|[color=#{UiKit.ColorFor(user)}]{UiKit.Escape(user)}[/color]: {UiKit.Escape(text)}");
        while (_chatLines.Count > MaxChatLines) _chatLines.RemoveAt(0);
    }

    private void AddAlertLine(string text)
    {
        _chatLines.Add($"|[color=#ffd23f]★ {UiKit.Escape(text)}[/color]");
        while (_chatLines.Count > MaxChatLines) _chatLines.RemoveAt(0);
        RenderChat();
    }

    private void RenderChat()
    {
        _chat.Clear();
        for (int i = 0; i < _chatLines.Count; i++)
        {
            int bar = _chatLines[i].IndexOf('|');
            foreach (char b in _chatLines[i][..bar])
            {
                _chat.AddImage(_badges[b - '0'], 14, 14);
                _chat.AddText(" ");
            }
            _chat.AppendText(_chatLines[i][(bar + 1)..] + (i < _chatLines.Count - 1 ? "\n" : ""));
        }
    }

    /// <summary>Dev (screenshots): put typical chat, an alert and a caption on screen.</summary>
    public void DevSample()
    {
        foreach (var (u, t) in new[]
        {
            ("kebab_enjoyer", "LETS GOOOO"), ("silentchu", "bro is NOT ready for this"), ("gritz_n_pitz", "ask the bartender for the blue screen"),
            ("KehnZoki", "W stream"), ("Robo_Bot_7", "chat is this real"), ("DJ661", "@katchup14 lmaooo"), ("kyuhakxx", "clip it"),
            ("SWIZZPLS", "KEKW"), ("tinyteapot", "say hi to the pigeon man"),
        })
            AddChatLine(u, t);
        AddAlertLine("+12 followers: chat loved that");
        var world = Match.World;
        if (world != null && world.Npcs.Count > 0)
        {
            _caption.Text = $"[center][color=#ffd23f][b]{world.Npcs[0].DisplayName}:[/b][/color] Oh, hey. You filming right now? What can I get you?[/center]";
            _captionPanel.Visible = true;
            _captionTimer = 30f;
        }
        ShowToast("Walk up to someone to talk to them.");
        _toastTimer = 30f;
    }

    // ------------------------------------------------------------------ events

    private void OnNotification(string kind, string text, int data) => AddAlert(text);

    private void AddAlert(string text)
    {
        AddAlertLine(text);
        _alertTimer = 6f;
    }

    private void ShowToast(string text)
    {
        _toast.Text = text;
        _toastPanel.Visible = true;
        _toastTimer = 3.5f;
    }

    private void OnNpcSpoke(int npcIndex, string text, long toPeer)
    {
        var world = Match.World;
        var me = LocalSession.Instance?.Me;
        if (world == null || me == null || npcIndex >= world.Npcs.Count) return;
        var npc = world.Npcs[npcIndex];
        if (toPeer != me.PeerId && npc.GlobalPosition.DistanceTo(me.GlobalPosition) > 12f) return;
        _caption.Text = $"[center][color=#ffd23f][b]{UiKit.Escape(npc.DisplayName)}:[/b][/color] {UiKit.Escape(text)}[/center]";
        _captionPanel.Visible = true;
        _captionTimer = 5f + text.Length * 0.05f;
    }

    // ------------------------------------------------------------------ typing / pause / debug

    private void OpenTyping(Npc target)
    {
        _typeTarget = target;
        _typeBox.Text = "";
        _typeBox.PlaceholderText = $"Say something to {target.DisplayName}... (Enter to send, Esc to cancel)";
        _typeBox.Visible = true;
        UiState.Typing = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        _typeBox.CallDeferred(Control.MethodName.GrabFocus);
    }

    private void SubmitTyping(string text)
    {
        var target = _typeTarget;
        CloseTyping();
        if (target != null && IsInstanceValid(target) && !string.IsNullOrWhiteSpace(text))
            _ = LocalSession.Instance?.SayToNpc(target, text);
    }

    private void CloseTyping()
    {
        _typeBox.Visible = false;
        _typeBox.ReleaseFocus();
        _typeTarget = null;
        UiState.Typing = false;
        if (!UiState.Paused) Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    private void TogglePause()
    {
        UiState.Paused = !UiState.Paused;
        _pausePanel.Visible = UiState.Paused;
        Input.MouseMode = UiState.Paused ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
    }

    private void SubmitDebug(string text)
    {
        _debugBox.Text = "";
        text = text.Trim();
        if (text.Length == 0) return;
        string user = "host_test";
        if (text.StartsWith('@'))
        {
            int sp = text.IndexOf(' ');
            if (sp > 1) { user = text[1..sp]; text = text[(sp + 1)..]; }
        }
        Match.LiveChat.InjectDebug(user, text);
        AddAlertLine($"[debug chat] {user}: {text}");
    }

    private void CloseDebug()
    {
        _debugBox.Visible = false;
        _debugBox.ReleaseFocus();
        UiState.Typing = false;
        if (!UiState.Paused) Input.MouseMode = Input.MouseModeEnum.Captured;
    }
}

/// <summary>Believable but made-up phone and connection numbers for the overlay. Decoration only.</summary>
public class PhoneStats
{
    public int WifiKbps = 4900, CellKbps = 1000, MilliAmps = -1180, MilliWatts = -4740, Fps = 30;
    public float WifiMb, CellMb, BatteryC = 36.4f;
    public readonly int[] LensC = { 58, 63, 69, 96 };
    private float _accum;
    private readonly RandomNumberGenerator _rng = new();

    /// <summary>Advances the numbers; returns true about twice a second when the display should update.</summary>
    public bool Tick(float dt)
    {
        WifiMb += WifiKbps * dt / 8000f;
        CellMb += CellKbps * dt / 8000f;
        _accum += dt;
        if (_accum < 0.5f) return false;
        _accum = 0;
        WifiKbps = Mathf.Clamp(WifiKbps + _rng.RandiRange(-350, 350), 2400, 6200);
        CellKbps = Mathf.Clamp(CellKbps + _rng.RandiRange(-160, 160), 450, 2200);
        MilliAmps = Mathf.Clamp(MilliAmps + _rng.RandiRange(-60, 60), -1500, -850);
        MilliWatts = (int)(MilliAmps * 4.02f);
        BatteryC = Mathf.Min(41.5f, BatteryC + _rng.RandfRange(-0.05f, 0.09f));
        Fps = _rng.Randf() < 0.06f ? 29 : 30;
        for (int i = 0; i < LensC.Length; i++)
            LensC[i] = Mathf.Clamp(LensC[i] + _rng.RandiRange(-1, i == 3 ? 2 : 1), 45, 110);
        return true;
    }
}
