using System;
using System.Linq;
using Godot;

namespace StreamerLyfe;

/// <summary>Per-PC settings: local AI services, voice, and the host's live chat connection.</summary>
public partial class SettingsPanel : Control
{
    public Action OnClosed;

    private LineEdit _ollamaUrl, _model, _whisperUrl, _piperPath, _twitch, _ytKey, _ytVideo, _kickSlug, _kickRelay, _kickRelayKey, _kickRoom;
    private CheckBox _llm, _stt, _tts;
    private TextEdit _voices;
    private OptionButton _platform, _kickMode;
    private HSlider _sens;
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

        Section(v, "Local LLM (Ollama) - runs on this PC");
        _llm = new CheckBox { Text = "Enabled", ButtonPressed = s.LlmEnabled };
        v.AddChild(UiKit.Row("LLM", _llm));
        _ollamaUrl = UiKit.Edit(s.OllamaUrl);
        v.AddChild(UiKit.Row("Ollama URL", _ollamaUrl));
        _model = UiKit.Edit(s.OllamaModel, "llama3.2:3b");
        v.AddChild(UiKit.Row("Model", _model));
        var testRow = UiKit.HBox();
        testRow.AddChild(UiKit.Button("Test Ollama", TestOllama, 17));
        _testResult = UiKit.Label("", 16, new Color(0.8f, 1f, 0.8f));
        _testResult.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _testResult.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        testRow.AddChild(_testResult);
        v.AddChild(testRow);

        Section(v, "Voice");
        _stt = new CheckBox { Text = "Push-to-talk speech recognition (whisper.cpp server)", ButtonPressed = s.SttEnabled };
        v.AddChild(UiKit.Row("Speech to text", _stt));
        _whisperUrl = UiKit.Edit(s.WhisperUrl);
        v.AddChild(UiKit.Row("Whisper URL", _whisperUrl));
        _tts = new CheckBox { Text = "NPC voices (Piper)", ButtonPressed = s.TtsEnabled };
        v.AddChild(UiKit.Row("Text to speech", _tts));
        _piperPath = UiKit.Edit(s.PiperPath, "path to piper executable");
        v.AddChild(UiKit.Row("Piper executable", _piperPath));
        _voices = new TextEdit { Text = string.Join("\n", s.PiperVoices), CustomMinimumSize = new Vector2(0, 90), PlaceholderText = "One .onnx voice model path per line" };
        v.AddChild(UiKit.Row("Piper voices", _voices));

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
        s.LlmEnabled = _llm.ButtonPressed;
        s.OllamaUrl = _ollamaUrl.Text.Trim();
        s.OllamaModel = _model.Text.Trim();
        s.SttEnabled = _stt.ButtonPressed;
        s.WhisperUrl = _whisperUrl.Text.Trim();
        s.TtsEnabled = _tts.ButtonPressed;
        s.PiperPath = _piperPath.Text.Trim();
        s.PiperVoices = _voices.Text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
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

    private async void TestOllama()
    {
        Apply();
        _testResult.Text = "Testing...";
        var result = await AiServices.Instance.Llm.TestAsync();
        if (IsInstanceValid(this)) _testResult.Text = result;
    }
}
