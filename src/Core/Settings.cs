using System;
using System.IO;
using System.Text.Json;
using Godot;

namespace StreamerLyfe;

public enum FilterLevel { Minimal = 0, Standard = 1, Strict = 2 }

public enum ChatPlatform { None = 0, Twitch = 1, YouTube = 2, Kick = 3 }

public enum KickMode { Relay = 0, UnofficialPusher = 1 }

/// <summary>Per-PC settings, saved to user://settings.json.</summary>
public class GameSettings
{
    // Player / network
    public string PlayerName { get; set; } = "Streamer";
    public string LastJoinAddress { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 7777;
    public float MouseSensitivity { get; set; } = 0.0025f;

    // Local LLM (Ollama). Every PC runs its own model.
    public bool LlmEnabled { get; set; } = true;
    public string OllamaUrl { get; set; } = "http://127.0.0.1:11434";
    public string OllamaModel { get; set; } = "llama3.2:3b";
    public float VirtualChatIntervalSec { get; set; } = 7f;

    // Speech to text (whisper.cpp server)
    public bool SttEnabled { get; set; } = true;
    public string WhisperUrl { get; set; } = "http://127.0.0.1:8080/inference";

    // Text to speech (Piper)
    public bool TtsEnabled { get; set; } = true;
    public string PiperPath { get; set; } = "piper";
    /// <summary>Paths to Piper .onnx voice models. NPCs pick one by index.</summary>
    public string[] PiperVoices { get; set; } = Array.Empty<string>();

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
