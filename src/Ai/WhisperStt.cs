using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;

namespace StreamerLyfe;

/// <summary>Speech to text through a local whisper.cpp server ("whisper-server", POST /inference).</summary>
public class WhisperStt
{
    /// <summary>The /inference URL to use right now, or null when speech recognition is unavailable.</summary>
    public static string Url
    {
        get
        {
            var s = Settings.Current;
            if (!s.SttEnabled || CmdArgs.Has("no-ai")) return null;
            if (s.AiSource == AiSource.External) return s.ExternalWhisperUrl;
            var w = AiServices.Instance?.Runtime?.Whisper;
            return w != null && w.State == AiServiceState.Ready ? w.BaseUrl + "/inference" : null;
        }
    }

    public bool IsAvailable => Url != null;

    public async Task<string> TranscribeAsync(byte[] wav)
    {
        var url = Url;
        if (url == null || wav == null) return null;
        try
        {
            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(wav);
            file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("audio/wav");
            form.Add(file, "file", "speech.wav");
            form.Add(new StringContent("0.0"), "temperature");
            form.Add(new StringContent("json"), "response_format");
            using var resp = await AiHttp.For(url).PostAsync(url, form);
            var text = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
            {
                GD.PushWarning($"[STT] HTTP {(int)resp.StatusCode}: {text}");
                return null;
            }
            using var doc = JsonDocument.Parse(text);
            var result = doc.RootElement.GetString("text").Trim();
            // whisper emits these for silence / noise
            if (result.Length == 0 || result.StartsWith("[BLANK_AUDIO]") || result == "(silence)")
                return null;
            return result;
        }
        catch (Exception e)
        {
            GD.PushWarning($"[STT] Transcription failed: {e.Message}");
            return null;
        }
    }
}
