using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace StreamerLyfe;

/// <summary>
/// The phone-stream overlay: LIVE badge, viewers/followers, security heat and strikes, the AI stream
/// chat, the chat challenge panel, a leaderboard, subtitles and the talk prompt. Also the pause menu
/// and the host's F2 debug chat box for testing challenges without a real stream.
/// </summary>
public partial class StreamHud : Control
{
    public Action OnLeaveMatch;

    private Label _timer, _viewers, _followers, _strikes, _status, _prompt, _overlay, _camHint, _hostChat;
    private ProgressBar _heat;
    private RichTextLabel _chat, _challenge, _board, _feed, _subtitle;
    private LineEdit _typeBox, _debugBox;
    private Control _pausePanel;
    private Npc _typeTarget;

    private readonly Queue<(float at, ChatLine line)> _pendingChat = new();
    private readonly List<(float until, string text)> _feedLines = new();
    private float _clock;
    private float _subtitleTimer;

    private static MatchManager Match => MatchManager.Instance;

    public override void _Ready()
    {
        UiKit.FullRect(this);
        MouseFilter = MouseFilterEnum.Ignore;
        BuildTopLeft();
        BuildTopCenter();
        BuildRight();
        BuildBottom();
        BuildOverlays();

        Match.ScoresUpdated += RefreshScores;
        Match.ChallengeChanged += RefreshChallenge;
        Match.Notified += OnNotification;
        Match.Feed += AddFeed;
        Match.NpcSpoke += OnNpcSpoke;
        if (LocalSession.Instance != null)
        {
            LocalSession.Instance.Hint += ShowHint;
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
        Match.Feed -= AddFeed;
        Match.NpcSpoke -= OnNpcSpoke;
        UiState.Typing = false;
        UiState.Paused = false;
    }

    // ------------------------------------------------------------------ layout

    private void BuildTopLeft()
    {
        var panel = UiKit.Panel();
        panel.Position = new Vector2(18, 18);
        panel.CustomMinimumSize = new Vector2(330, 0);
        AddChild(panel);
        var v = UiKit.VBox(4);
        panel.AddChild(v);

        var liveRow = UiKit.HBox(8);
        var dot = new PanelContainer { CustomMinimumSize = new Vector2(16, 16), SizeFlagsVertical = SizeFlags.ShrinkCenter };
        dot.AddThemeStyleboxOverride("panel", UiKit.Box(UiKit.Live, 8, 0));
        liveRow.AddChild(dot);
        liveRow.AddChild(UiKit.Label("LIVE", 24, UiKit.Live));
        liveRow.AddChild(UiKit.Label(LocalSession.Instance?.Me?.DisplayName ?? "", 22));
        v.AddChild(liveRow);

        _viewers = UiKit.Label("", 20);
        _followers = UiKit.Label("", 26, new Color(1f, 0.85f, 0.35f));
        _strikes = UiKit.Label("", 17);
        v.AddChild(_viewers);
        v.AddChild(_followers);
        v.AddChild(_strikes);
        v.AddChild(UiKit.Label("Security heat", 15, new Color(0.7f, 0.8f, 1f)));
        _heat = new ProgressBar { MaxValue = Tuning.HeatChaseThreshold * 1.5f, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 14) };
        var fill = UiKit.Box(new Color(1f, 0.35f, 0.2f), 4, 0);
        _heat.AddThemeStyleboxOverride("fill", fill);
        v.AddChild(_heat);
        _status = UiKit.Label("", 18, new Color(1f, 0.4f, 0.4f));
        v.AddChild(_status);
        if (NetworkManager.Instance.IsHost)
        {
            _hostChat = UiKit.Label("", 14, new Color(0.7f, 1f, 0.8f));
            _hostChat.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _hostChat.CustomMinimumSize = new Vector2(300, 0);
            v.AddChild(_hostChat);
        }

        _feed = UiKit.Rich(16, fit: true);
        _feed.Position = new Vector2(18, 380);
        _feed.Size = new Vector2(420, 260);
        AddChild(_feed);
    }

    private void BuildTopCenter()
    {
        var holder = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        holder.SetAnchorsPreset(LayoutPreset.CenterTop);
        holder.Position = new Vector2(-300, 14);
        holder.CustomMinimumSize = new Vector2(600, 0);
        AddChild(holder);
        _timer = UiKit.Label("", 34);
        _timer.HorizontalAlignment = HorizontalAlignment.Center;
        holder.AddChild(_timer);
        var panel = UiKit.Panel(new Color(0.12f, 0.04f, 0.18f, 0.78f));
        holder.AddChild(panel);
        _challenge = UiKit.Rich(18, fit: true);
        _challenge.CustomMinimumSize = new Vector2(570, 0);
        panel.AddChild(_challenge);
    }

    private void BuildRight()
    {
        var holder = UiKit.VBox(10);
        holder.MouseFilter = MouseFilterEnum.Ignore;
        holder.SetAnchorsPreset(LayoutPreset.TopRight);
        holder.Position = new Vector2(-398, 18);
        holder.CustomMinimumSize = new Vector2(380, 0);
        AddChild(holder);

        var boardPanel = UiKit.Panel();
        holder.AddChild(boardPanel);
        _board = UiKit.Rich(17, fit: true);
        _board.CustomMinimumSize = new Vector2(350, 0);
        boardPanel.AddChild(_board);

        var chatPanel = UiKit.Panel(new Color(0.04f, 0.04f, 0.06f, 0.62f));
        chatPanel.CustomMinimumSize = new Vector2(380, 470);
        holder.AddChild(chatPanel);
        var cv = UiKit.VBox(4);
        chatPanel.AddChild(cv);
        cv.AddChild(UiKit.Label("STREAM CHAT", 16, new Color(0.75f, 0.75f, 0.85f)));
        _chat = UiKit.Rich(17);
        _chat.ScrollFollowing = true;
        _chat.SizeFlagsVertical = SizeFlags.ExpandFill;
        _chat.CustomMinimumSize = new Vector2(350, 420);
        cv.AddChild(_chat);
    }

    private void BuildBottom()
    {
        var holder = UiKit.VBox(6);
        holder.MouseFilter = MouseFilterEnum.Ignore;
        holder.SetAnchorsPreset(LayoutPreset.CenterBottom);
        holder.Position = new Vector2(-380, -210);
        holder.CustomMinimumSize = new Vector2(760, 0);
        AddChild(holder);

        _subtitle = UiKit.Rich(22, fit: true);
        _subtitle.CustomMinimumSize = new Vector2(760, 0);
        holder.AddChild(_subtitle);
        _prompt = UiKit.Label("", 20, new Color(0.9f, 0.95f, 1f));
        _prompt.HorizontalAlignment = HorizontalAlignment.Center;
        holder.AddChild(_prompt);
        _typeBox = UiKit.Edit("", "Say something... (Enter to send, Esc to cancel)", 760);
        _typeBox.Visible = false;
        _typeBox.MaxLength = 240;
        _typeBox.TextSubmitted += SubmitTyping;
        holder.AddChild(_typeBox);

        _camHint = UiKit.Label("", 15, new Color(0.85f, 0.85f, 0.9f));
        _camHint.SetAnchorsPreset(LayoutPreset.BottomRight);
        _camHint.Position = new Vector2(-620, -34);
        AddChild(_camHint);

        _debugBox = UiKit.Edit("", "Fake chat (host): !challenge ..., 1/2/3 to vote, @name msg, /vote, /award name, /end", 640);
        _debugBox.SetAnchorsPreset(LayoutPreset.BottomLeft);
        _debugBox.Position = new Vector2(18, -60);
        _debugBox.Visible = false;
        _debugBox.TextSubmitted += SubmitDebug;
        AddChild(_debugBox);
    }

    private void BuildOverlays()
    {
        _overlay = UiKit.Label("", 48, new Color(1f, 0.3f, 0.3f));
        _overlay.SetAnchorsPreset(LayoutPreset.Center);
        _overlay.Position = new Vector2(-400, -60);
        _overlay.CustomMinimumSize = new Vector2(800, 0);
        _overlay.HorizontalAlignment = HorizontalAlignment.Center;
        AddChild(_overlay);

        var center = new CenterContainer { Visible = false };
        AddChild(UiKit.FullRect(center));
        _pausePanel = center;
        var panel = UiKit.Panel(new Color(0.1f, 0.06f, 0.16f, 0.95f), 24);
        panel.MouseFilter = MouseFilterEnum.Stop;
        center.AddChild(panel);
        var v = UiKit.VBox(10);
        v.CustomMinimumSize = new Vector2(360, 0);
        panel.AddChild(v);
        v.AddChild(UiKit.Label("Menu", 34, UiKit.Accent));
        v.AddChild(UiKit.Label("(The match keeps running.)", 15));
        v.AddChild(UiKit.Button("Resume", TogglePause));
        v.AddChild(UiKit.Button("Leave match", () => OnLeaveMatch?.Invoke()));
        v.AddChild(UiKit.Button("Quit to desktop", () => GetTree().Quit()));
    }

    // ------------------------------------------------------------------ per frame

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _clock += dt;
        _timer.Text = UiKit.Clock(Match.TimeLeft);

        while (_pendingChat.Count > 0 && _pendingChat.Peek().at <= _clock)
        {
            var line = _pendingChat.Dequeue().line;
            _chat.AppendText($"[color=#{UiKit.ColorFor(line.User)}][b]{UiKit.Escape(line.User)}[/b][/color]: {UiKit.Escape(line.Text)}\n");
        }

        if (_subtitleTimer > 0)
        {
            _subtitleTimer -= dt;
            if (_subtitleTimer <= 0) _subtitle.Text = "";
        }

        _feedLines.RemoveAll(f => f.until < _clock);
        _feed.Text = string.Join("\n", _feedLines.Select(f => UiKit.Escape(f.text)));

        if (Match.ChallengePhase != ChallengePhase.Idle || ((int)(_clock * 2) % 2 == 0)) RefreshChallengeTimerOnly();

        var session = LocalSession.Instance;
        var me = session?.Me;
        if (me != null)
        {
            _prompt.Text = session.Recording ? "RECORDING... release V to send"
                : session.Transcribing ? "Listening..."
                : session.AwaitingReply ? "..."
                : session.TalkTarget != null && !UiState.Typing ? $"Talk to {session.TalkTarget.DisplayName}: hold [V] to speak or press [T] to type"
                : "";
            _camHint.Text = $"{(me.FrontCamera ? "SELFIE CAM" : "OUTWARD CAM")}   [C] flip   [F] shove   [V] talk   [T] type   [Esc] menu";

            var score = Match.LocalScore;
            if (score != null && score.BanLeft > 0) _overlay.Text = $"STREAM OFFLINE\nBanned for {UiKit.Clock(score.BanLeft)}";
            else if (me.IsStunned) _overlay.Text = "THROWN OUT!";
            else _overlay.Text = "";
        }

        if (_hostChat != null && (int)(_clock * 2) != (int)((_clock - dt) * 2))
            _hostChat.Text = $"Real chat: {Match.LiveChat.Status}\nChallenge ideas waiting: {Match.ChallengePoolSize}";
    }

    public override void _Input(InputEvent e)
    {
        if (e.IsActionPressed("pause"))
        {
            if (UiState.Typing) CloseTyping();
            else if (_debugBox.Visible) CloseDebug();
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
            _viewers.Text = $"Viewers: {(int)s.Viewers}{(s.Collab ? "  (COLLAB x" + Tuning.CollabViewerMult + ")" : "")}";
            _followers.Text = $"Followers: {(int)s.Followers}";
            _strikes.Text = $"Strikes: {s.Strikes}/{Tuning.StrikesForBan}";
            _heat.Value = s.Heat;
            _status.Text = s.Chased ? "SECURITY IS CHASING YOU!" : s.Hype > 0.5f ? "Chat is HYPED" : s.Hype < -0.3f ? "Chat is getting bored..." : "";
        }
        var lines = Match.Scores.Values.OrderByDescending(x => x.Followers).Select((x, i) =>
        {
            string col = x.Id == Match.LocalId ? "#ff7ad9" : "#ffffff";
            string ban = x.BanLeft > 0 ? " [color=#ff5555](BANNED)[/color]" : "";
            return $"[color={col}]{i + 1}. {UiKit.Escape(x.Name)}[/color]  {(int)x.Followers} followers  [color=#aaaaaa]{(int)x.Viewers} watching[/color]{ban}";
        });
        _board.Text = "[b]LEADERBOARD[/b]\n" + string.Join("\n", lines);
    }

    private void RefreshChallenge() => RefreshChallengeTimerOnly();

    private void RefreshChallengeTimerOnly()
    {
        var m = Match;
        switch (m.ChallengePhase)
        {
            case ChallengePhase.Voting:
            {
                var lines = m.VoteOptions.Select((o, i) =>
                {
                    int votes = i < m.VoteCounts.Length ? m.VoteCounts[i] : 0;
                    return $"[b]{i + 1}.[/b] {UiKit.Escape(o.Text)}  [color=#ffd23f]({votes})[/color]";
                });
                _challenge.Text = $"[color=#7bdff2][b]CHAT IS VOTING[/b] ({UiKit.Clock(m.ChallengeTimeLeft)})  type 1, 2 or 3[/color]\n" + string.Join("\n", lines);
                break;
            }
            case ChallengePhase.Active when m.ActiveChallenge != null:
            {
                var c = m.ActiveChallenge;
                string done = m.ChallengeFinishers.Count == 0 ? "" :
                    "\n[color=#0ead69]Done: " + string.Join(", ", m.ChallengeFinishers.Select(id => UiKit.Escape(NetworkManager.Instance.NameOf(id)))) + "[/color]";
                string mine = m.ChallengeFinishers.Contains(m.LocalId) ? " [color=#0ead69](you did it!)[/color]" : "";
                string by = c.Platform == "Game" ? "" : $"  [color=#aaaaaa]from {UiKit.Escape(c.Platform)} chat[/color]";
                _challenge.Text = $"[color=#ff7ad9][b]CHALLENGE[/b][/color] ({UiKit.Clock(m.ChallengeTimeLeft)}){mine}\n[b]{UiKit.Escape(c.Text)}[/b]{by}{done}";
                break;
            }
            default:
                _challenge.Text = m.Running && m.NextChallengeIn > 0 && NetworkManager.Instance.IsHost
                    ? $"Next chat challenge vote in {UiKit.Clock(m.NextChallengeIn)}. Chat: type [b]!challenge your idea[/b]"
                    : "Waiting for the next chat challenge. Chat: type [b]!challenge your idea[/b]";
                break;
        }
    }

    // ------------------------------------------------------------------ events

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

    private void OnNotification(string kind, string text, int data) => AddFeed(text);

    private void AddFeed(string text)
    {
        _feedLines.Add((_clock + 8f, text));
        if (_feedLines.Count > 7) _feedLines.RemoveAt(0);
    }

    private void ShowHint(string text) => AddFeed(text);

    private void OnNpcSpoke(int npcIndex, string text, long toPeer)
    {
        var world = Match.World;
        var me = LocalSession.Instance?.Me;
        if (world == null || me == null || npcIndex >= world.Npcs.Count) return;
        var npc = world.Npcs[npcIndex];
        if (toPeer != me.PeerId && npc.GlobalPosition.DistanceTo(me.GlobalPosition) > 12f) return;
        _subtitle.Text = $"[center][color=#ffd23f][b]{UiKit.Escape(npc.DisplayName)}:[/b][/color] {UiKit.Escape(text)}[/center]";
        _subtitleTimer = 5f + text.Length * 0.05f;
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
        AddFeed($"[debug chat] {user}: {text}");
    }

    private void CloseDebug()
    {
        _debugBox.Visible = false;
        _debugBox.ReleaseFocus();
        UiState.Typing = false;
        if (!UiState.Paused) Input.MouseMode = Input.MouseModeEnum.Captured;
    }
}
