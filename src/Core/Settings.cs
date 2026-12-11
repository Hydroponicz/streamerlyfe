using System;
using System.IO;
using System.Text.Json;
using Godot;

namespace StreamerLyfe;

public enum FilterLevel { Minimal = 0, Standard = 1, Strict = 2 }

public enum ChatPlatform { None = 0, Twitch = 1, YouTube = 2, Kick = 3 }

public enum KickMode { Relay = 0, UnofficialPusher = 1 }

public enum AiSource { Bundled = 0, External = 1 }

/// <summary>Per-PC settings, saved to user://settings.json.</summary>
public class GameSettings
{
    // Player / network
    public string PlayerName { get; set; } = "Streamer";
    public string LastJoinAddress { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 7777;
    public float MouseSensitivity { get; set; } = 0.0025f;
    /// <summary>Selfie stick lag, bounce and hand shake: 0 = steady camera, 1 = normal, 1.5 = extra.</summary>
    public float CameraWobble { get; set; } = 1f;

    // Local AI. Bundled = the llama.cpp / whisper.cpp / Piper programs and models in the game's
    // ai/ folder, started automatically. External = servers you run yourself (Ollama, LM Studio,
    // llama-server, whisper-server, your own Piper).
    public AiSource AiSource { get; set; } = AiSource.Bundled;
    public bool LlmEnabled { get; set; } = true;
    public bool LlmUseGpu { get; set; } = true;
    public float VirtualChatIntervalSec { get; set; } = 7f;
    public bool SttEnabled { get; set; } = true;
    public bool TtsEnabled { get; set; } = true;

    // External servers (only used when AiSource is External)
    /// <summary>Base URL of any OpenAI-compatible server: Ollama http://127.0.0.1:11434, LM Studio http://127.0.0.1:1234, llama-server.</summary>
    public string ExternalLlmUrl { get; set; } = "http://127.0.0.1:11434";
    public string ExternalLlmModel { get; set; } = "qwen3:4b";
    public string ExternalWhisperUrl { get; set; } = "http://127.0.0.1:8080/inference";
    public string ExternalPiperPath { get; set; } = "piper";
    /// <summary>Piper voices as "model.onnx" or "model.onnx#speaker". NPCs pick one by index.</summary>
    public string[] ExternalPiperVoices { get; set; } = Array.Empty<string>();

    // Real livestream chat (only used by the host)
    public ChatPlatform LiveChatPlatform { get; set; } = ChatPlatform.None;
    public string TwitchChannel { get; set; } = "";
    public string YouTubeApiKey { get; set; } = "";
    public string YouTubeVideoId { get; set; } = "";
    public KickMode KickMode { get; set; } = KickMode.Relay;
    public string KickChannelSlug { get; set; } = "";
    public string KickRelayUrl { get; set; } = "wss://relay.example.com";
    public string KickRelayKey { get; set; } = "";
    public string KickChatroomId { get; set; } = "";
    public string KickPusherKey { get; set; } = "32cbd69e4b950bf97679";
    public string KickPusherCluster { get; set; } = "us2";

    // Match defaults the host starts from in the lobby
    public FilterLevel DefaultFilterLevel { get; set; } = FilterLevel.Standard;
    public int DefaultMatchMinutes { get; set; } = 15;
}

public static class Settings
{
    private const string FilePath = "user://settings.json";

    public static GameSettings Current { get; private set; } = new();

    public static void Load()
    {
        var path = ProjectSettings.GlobalizePath(FilePath);
        if (!File.Exists(path))
            return;
        try
        {
            Current = JsonSerializer.Deserialize<GameSettings>(File.ReadAllText(path), JsonUtil.Options) ?? new GameSettings();
        }
        catch (Exception e)
        {
            GD.PushWarning($"Could not read settings, using defaults: {e.Message}");
            Current = new GameSettings();
        }
    }

    public static void Save()
    {
        try
        {
            var path = ProjectSettings.GlobalizePath(FilePath);
            File.WriteAllText(path, JsonSerializer.Serialize(Current, JsonUtil.PrettyOptions));
        }
        catch (Exception e)
        {
            GD.PushError($"Could not save settings: {e.Message}");
        }
    }
}
