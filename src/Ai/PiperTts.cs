using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace StreamerLyfe;

/// <summary>
/// Text to speech by running the Piper CLI (github.com/rhasspy/piper) with --output-raw.
/// Each NPC gets one voice by index: a model file, plus a speaker number for multi-speaker models.
/// </summary>
public class PiperTts
{
    private IReadOnlyList<PiperVoice> _externalVoices;
    private string _externalKey;

    private static string Exe => Settings.Current.AiSource == AiSource.External
        ? Settings.Current.ExternalPiperPath
        : AiServices.Instance?.Runtime?.PiperExe;

    private IReadOnlyList<PiperVoice> Voices
    {
        get
        {
            if (Settings.Current.AiSource == AiSource.Bundled)
                return AiServices.Instance?.Runtime?.Voices ?? Array.Empty<PiperVoice>();
            var key = string.Join("\n", Settings.Current.ExternalPiperVoices);
            if (key != _externalKey)
            {
                _externalKey = key;
                _externalVoices = Settings.Current.ExternalPiperVoices.Select(v => LocalAiRuntime.ParseVoice(v)).Where(v => v != null).ToList();
            }
            return _externalVoices;
        }
    }

    public bool IsAvailable => Settings.Current.TtsEnabled && !CmdArgs.Has("no-ai") && !string.IsNullOrEmpty(Exe) && Voices.Count > 0;

    public async Task<AudioStreamWav> SynthesizeAsync(string text, int voiceIndex)
    {
        if (!IsAvailable || string.IsNullOrWhiteSpace(text)) return null;
        var voices = Voices;
        var voice = voices[Math.Abs(voiceIndex) % voices.Count];
        var exe = Exe;

        byte[] pcm = await Task.Run(() => RunPiper(exe, voice, text));
        if (pcm == null || pcm.Length == 0) return null;

        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = voice.SampleRate,
            Stereo = false,
            Data = pcm,
        };
    }

    public static byte[] RunPiper(string exe, PiperVoice voice, string text)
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
            var dir = Path.GetDirectoryName(exe);
            if (!string.IsNullOrEmpty(dir))
            {
                psi.WorkingDirectory = dir;
                if (!OperatingSystem.IsWindows()) psi.Environment["LD_LIBRARY_PATH"] = dir;
            }
            psi.ArgumentList.Add("--model");
            psi.ArgumentList.Add(voice.Model);
            if (voice.Speaker is int sp)
            {
                psi.ArgumentList.Add("--speaker");
                psi.ArgumentList.Add(sp.ToString());
            }
            psi.ArgumentList.Add("--output-raw");
            using var p = Process.Start(psi);
            if (p == null) return null;
            p.ErrorDataReceived += (_, _) => { };
            p.BeginErrorReadLine();
            using var ms = new MemoryStream();
            var copy = p.StandardOutput.BaseStream.CopyToAsync(ms);
            p.StandardInput.WriteLine(text.Replace('\n', ' '));
            p.StandardInput.Close();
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
}
