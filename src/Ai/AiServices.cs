using Godot;

namespace StreamerLyfe;

/// <summary>Autoload "Ai". The local AI stack each PC runs for itself.</summary>
public partial class AiServices : Node
{
    public static AiServices Instance { get; private set; }

    public LlmClient Llm { get; } = new();
    public WhisperStt Stt { get; } = new();
    public PiperTts Tts { get; } = new();
    public MicRecorder Mic { get; private set; }
    public LocalAiRuntime Runtime { get; private set; }

    public override void _Ready()
    {
        Instance = this;
        Mic = new MicRecorder { Name = "Mic" };
        AddChild(Mic);
        Runtime = new LocalAiRuntime { Name = "Runtime" };
        AddChild(Runtime);
        // Settings are loaded by Main, which starts after the autoloads.
        Callable.From(() => Runtime.Start()).CallDeferred();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest || what == NotificationCrash)
            Runtime?.StopAll();
    }
}
