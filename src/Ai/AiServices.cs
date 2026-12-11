using Godot;

namespace StreamerLyfe;

/// <summary>Autoload "Ai". The local AI stack each PC runs for itself.</summary>
public partial class AiServices : Node
{
    public static AiServices Instance { get; private set; }

    public OllamaClient Llm { get; } = new();
    public WhisperStt Stt { get; } = new();
    public PiperTts Tts { get; } = new();
    public MicRecorder Mic { get; private set; }

    public override void _Ready()
    {
        Instance = this;
        Mic = new MicRecorder { Name = "Mic" };
        AddChild(Mic);
    }
}
