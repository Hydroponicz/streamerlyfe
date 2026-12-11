using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;

namespace StreamerLyfe;

/// <summary>
/// Text to speech by running the Piper CLI (github.com/rhasspy/piper) with --output-raw.
/// Each NPC gets one of the configured voice models.
/// </summary>
public class PiperTts
{
    public bool IsAvailable => Settings.Current.TtsEnabled && Settings.Current.PiperVoices.Length > 0 && !CmdArgs.Has("no-ai");

    public async Task<AudioStreamWav> SynthesizeAsync(string text, int voiceIndex)
    {
        if (!IsAvailable || string.IsNullOrWhiteSpace(text)) return null;
        var voices = Settings.Current.PiperVoices;
        var model = voices[Math.Abs(voiceIndex) % voices.Length];
        int rate = ReadSampleRate(model);
        var exe = Settings.Current.PiperPath;

        byte[] pcm = await Task.Run(() => RunPiper(exe, model, text));
        if (pcm == null || pcm.Length == 0) return null;

        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = rate,
            Stereo = false,
            Data = pcm,
        };
    }

    private static byte[] RunPiper(string exe, string model, string text)
    {
        try
        {
            var psi = new ProcessStartInfo(exe)
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add("--model");
            psi.ArgumentList.Add(model);
            psi.ArgumentList.Add("--output-raw");
            using var p = Process.Start(psi);
            if (p == null) return null;
            p.ErrorDataReceived += (_, _) => { };
            p.BeginErrorReadLine();
            p.StandardInput.WriteLine(text.Replace('\n', ' '));
            p.StandardInput.Close();
            using var ms = new MemoryStream();
            var copy = p.StandardOutput.BaseStream.CopyToAsync(ms);
            if (!p.WaitForExit(20000))
            {
                try { p.Kill(); } catch { /* already gone */ }
                return null;
            }
            copy.Wait(2000);
            return ms.ToArray();
        }
        catch (Exception e)
        {
            GD.PushWarning($"[TTS] Piper failed ({exe}): {e.Message}");
            return null;
        }
    }

    private static int ReadSampleRate(string model)
    {
        try
        {
            var cfg = model + ".json";
            if (File.Exists(cfg))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(cfg));
                if (doc.RootElement.TryGetProperty("audio", out var audio) && audio.TryGetProperty("sample_rate", out var sr))
                    return sr.GetInt32();
            }
        }
        catch { /* fall through */ }
        return 22050;
    }
}
