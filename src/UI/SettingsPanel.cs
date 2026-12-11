using System;
using System.Linq;
using Godot;

namespace StreamerLyfe;

/// <summary>Per-PC settings: local AI services, voice, and the host's live chat connection.</summary>
public partial class SettingsPanel : Control
{
    public Action OnClosed;

    private LineEdit _llmUrl, _model, _whisperUrl, _piperPath, _twitch, _ytKey, _ytVideo, _kickSlug, _kickRelay, _kickRelayKey, _kickRoom;
    private CheckBox _llm, _stt, _tts, _gpu;
    private TextEdit _voices;
    private OptionButton _platform, _kickMode, _aiSource;
    private Label _aiStatus;
    private Control[] _externalRows;
    private HSlider _sens, _wobble;
    private Label _testResult;

    public override void _Ready()
    {
        UiKit.FullRect(this);
        AddChild(UiKit.FullRect(new ColorRect { Color = new Color(0.05f, 0.03f, 0.08f, 0.96f) }));

        var margin = new MarginContainer();
        foreach (var side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 40);
        AddChild(UiKit.FullRect(margin));
        var outer = UiKit.VBox(10);
        margin.AddChild(outer);
        outer.AddChild(UiKit.Label("Settings", 40, UiKit.Accent));

        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        outer.AddChild(scroll);
        var v = UiKit.VBox(8);
        v.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(v);

        var s = Settings.Current;

        Section(v, "Controls");
        _sens = new HSlider { MinValue = 0.0005, MaxValue = 0.008, Step = 0.0001, Value = s.MouseSensitivity, CustomMinimumSize = new Vector2(300, 30) };
        v.AddChild(UiKit.Row("Mouse sensitivity", _sens));
        _wobble = new HSlider { MinValue = 0, MaxValue = 1.5, Step = 0.05, Value = s.CameraWobble, CustomMinimumSize = new Vector2(300, 30) };
        v.AddChild(UiKit.Row("Camera wobble", _wobble));
        v.AddChild(UiKit.Label("Selfie stick lag, bounce and hand shake. Turn it down if it makes you feel sick.", 14, new Color(0.75f, 0.75f, 0.8f)));

        Section(v, "AI (runs on this PC)");
        _aiSource = new OptionButton();
        _aiSource.AddItem("Bundled with the game (recommended)");
        _aiSource.AddItem("External servers I run myself");
        _aiSource.Selected = (int)s.AiSource;
        _aiSource.ItemSelected += _ => UpdateExternalRows();
        v.AddChild(UiKit.Row("AI source", _aiSource));
        _aiStatus = UiKit.Label("", 16, new Color(0.8f, 0.9f, 1f));
        _aiStatus.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        v.AddChild(UiKit.Row("Status", _aiStatus));
        _llm = new CheckBox { Text = "NPC brains and virtual chat (LLM)", ButtonPressed = s.LlmEnabled };
        v.AddChild(UiKit.Row("LLM", _llm));
        _gpu = new CheckBox { Text = "Use the graphics card (turn off if the game stutters or the AI fails to start)", ButtonPressed = s.LlmUseGpu };
        v.AddChild(UiKit.Row("GPU", _gpu));
        _stt = new CheckBox { Text = "Push-to-talk speech recognition", ButtonPressed = s.SttEnabled };
        v.AddChild(UiKit.Row("Speech to text", _stt));
        _tts = new CheckBox { Text = "NPC voices", ButtonPressed = s.TtsEnabled };
        v.AddChild(UiKit.Row("Text to speech", _tts));
        var testRow = UiKit.HBox();
        testRow.AddChild(UiKit.Button("Test AI", TestLlm, 17));
        _testResult = UiKit.Label("", 16, new Color(0.8f, 1f, 0.8f));
        _testResult.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _testResult.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        testRow.AddChild(_testResult);
        v.AddChild(testRow);

        _llmUrl = UiKit.Edit(s.ExternalLlmUrl, "http://127.0.0.1:11434");
        _model = UiKit.Edit(s.ExternalLlmModel, "model name, e.g. qwen3:4b");
        _whisperUrl = UiKit.Edit(s.ExternalWhisperUrl);
        _piperPath = UiKit.Edit(s.ExternalPiperPath, "path to piper executable");
        _voices = new TextEdit { Text = string.Join("\n", s.ExternalPiperVoices), CustomMinimumSize = new Vector2(0, 90), PlaceholderText = "One voice per line: model.onnx or model.onnx#speaker" };
        _externalRows = new Control[]
        {
            UiKit.Row("LLM server URL", _llmUrl),
            UiKit.Row("LLM model", _model),
            UiKit.Row("Whisper URL", _whisperUrl),
            UiKit.Row("Piper executable", _piperPath),
            UiKit.Row("Piper voices", _voices),
        };
        foreach (var row in _externalRows) v.AddChild(row);
        UpdateExternalRows();

        Section(v, "Real livestream chat (host only)");
        _platform = new OptionButton();
        foreach (var name in Enum.GetNames<ChatPlatform>()) _platform.AddItem(name);
        _platform.Selected = (int)s.LiveChatPlatform;
        v.AddChild(UiKit.Row("Platform", _platform));
        _twitch = UiKit.Edit(s.TwitchChannel, "channel name");
        v.AddChild(UiKit.Row("Twitch channel", _twitch));
        _ytKey = UiKit.Edit(s.YouTubeApiKey, "YouTube Data API v3 key");
        _ytKey.Secret = true;
        v.AddChild(UiKit.Row("YouTube API key", _ytKey));
        _ytVideo = UiKit.Edit(s.YouTubeVideoId, "live video ID or URL");
        v.AddChild(UiKit.Row("YouTube live video", _ytVideo));
        _kickMode = new OptionButton();
        _kickMode.AddItem("Relay (official API, recommended)");
        _kickMode.AddItem("Unofficial websocket (testing only)");
        _kickMode.Selected = (int)s.KickMode;
        v.AddChild(UiKit.Row("Kick connection", _kickMode));
        _kickSlug = UiKit.Edit(s.KickChannelSlug, "channel name");
        v.AddChild(UiKit.Row("Kick channel", _kickSlug));
        _kickRelay = UiKit.Edit(s.KickRelayUrl, "wss://relay.yourdomain.com");
        v.AddChild(UiKit.Row("Kick relay URL", _kickRelay));
        _kickRelayKey = UiKit.Edit(s.KickRelayKey, "relay access key");
        _kickRelayKey.Secret = true;
        v.AddChild(UiKit.Row("Kick relay key", _kickRelayKey));
        _kickRoom = UiKit.Edit(s.KickChatroomId, "numeric chatroom ID (unofficial mode only)");
        v.AddChild(UiKit.Row("Kick chatroom ID", _kickRoom));

        var buttons = UiKit.HBox(12);
        buttons.AddChild(UiKit.Button("Save and close", () => { Apply(); Settings.Save(); OnClosed?.Invoke(); }));
        buttons.AddChild(UiKit.Button("Cancel", () => OnClosed?.Invoke()));
        outer.AddChild(buttons);
    }

    private static void Section(VBoxContainer v, string title)
    {
        v.AddChild(new HSeparator());
        v.AddChild(UiKit.Label(title, 22, new Color(0.6f, 0.85f, 1f)));
    }

    private void Apply()
    {
        var s = Settings.Current;
        s.MouseSensitivity = (float)_sens.Value;
        s.CameraWobble = (float)_wobble.Value;
        bool restartAi = s.AiSource != (AiSource)_aiSource.Selected || s.LlmEnabled != _llm.ButtonPressed
                         || s.LlmUseGpu != _gpu.ButtonPressed || s.SttEnabled != _stt.ButtonPressed || s.TtsEnabled != _tts.ButtonPressed;
        s.AiSource = (AiSource)_aiSource.Selected;
        s.LlmEnabled = _llm.ButtonPressed;
        s.LlmUseGpu = _gpu.ButtonPressed;
        s.SttEnabled = _stt.ButtonPressed;
        s.TtsEnabled = _tts.ButtonPressed;
        s.ExternalLlmUrl = _llmUrl.Text.Trim();
        s.ExternalLlmModel = _model.Text.Trim();
        s.ExternalWhisperUrl = _whisperUrl.Text.Trim();
        s.ExternalPiperPath = _piperPath.Text.Trim();
        s.ExternalPiperVoices = _voices.Text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
        if (restartAi) AiServices.Instance.Runtime.Restart();
        s.LiveChatPlatform = (ChatPlatform)_platform.Selected;
        s.TwitchChannel = _twitch.Text.Trim();
        s.YouTubeApiKey = _ytKey.Text.Trim();
        s.YouTubeVideoId = _ytVideo.Text.Trim();
        s.KickMode = (KickMode)_kickMode.Selected;
        s.KickChannelSlug = _kickSlug.Text.Trim();
        s.KickRelayUrl = _kickRelay.Text.Trim();
        s.KickRelayKey = _kickRelayKey.Text.Trim();
        s.KickChatroomId = _kickRoom.Text.Trim();
    }

    public override void _EnterTree() => AiServices.Instance.Runtime.Changed += RefreshStatus;
    public override void _ExitTree() => AiServices.Instance.Runtime.Changed -= RefreshStatus;

    private void RefreshStatus()
    {
        if (_aiStatus == null) return;
        var rt = AiServices.Instance.Runtime;
        _aiStatus.Text = rt.Summary() + (rt.Llm.State is AiServiceState.Missing or AiServiceState.Failed ? $"\n{rt.Llm.Detail}" : "");
    }

    private void UpdateExternalRows()
    {
        bool external = _aiSource.Selected == (int)AiSource.External;
        foreach (var row in _externalRows) row.Visible = external;
        RefreshStatus();
    }

    private async void TestLlm()
    {
        Apply();
        _testResult.Text = "Testing...";
        if (AiServices.Instance.Runtime.Llm.State == AiServiceState.Starting)
        {
            _testResult.Text = "The AI is still warming up. Try again in a few seconds.";
            return;
        }
        var result = await AiServices.Instance.Llm.TestAsync();
        if (IsInstanceValid(this)) _testResult.Text = result;
    }
}
