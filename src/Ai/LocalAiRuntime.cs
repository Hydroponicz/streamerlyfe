using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Godot;

namespace StreamerLyfe;

public enum AiServiceState { Off, Missing, Starting, Ready, Failed }

/// <summary>One Piper voice: a model file plus, for multi-speaker models, the speaker number.</summary>
public record PiperVoice(string Model, int? Speaker, int SampleRate);

/// <summary>
/// Runs the AI programs that ship inside the game's ai/ folder, so players install nothing:
///   ai/llm/llama-server(.exe)        + ai/models/*.gguf          -> chat LLM (OpenAI-compatible HTTP)
///   ai/whisper/whisper-server(.exe)  + ai/models/ggml-*.bin      -> push-to-talk speech recognition
///   ai/piper/piper(.exe)             + ai/voices/*.onnx          -> NPC voices (run once per line)
/// The two servers listen on free 127.0.0.1 ports, start in the background at launch and are
/// stopped when the game quits. On Windows they are also put in a job object, so even a crashed
/// game cannot leave them running. tools/fetch_ai.py fills the ai/ folder.
/// </summary>
public partial class LocalAiRuntime : Node
{
    public class Service
    {
        public string Name { get; init; }
        public AiServiceState State { get; set; } = AiServiceState.Off;
        public string Detail { get; set; } = "";
        public string BaseUrl { get; set; }
        internal Process Process;
        internal StreamWriter Log;
        internal int Generation;
        internal int CrashRestarts;
        internal EventHandler OnExited;
    }

    public Service Llm { get; } = new() { Name = "AI brain" };
    public Service Whisper { get; } = new() { Name = "Speech recognition" };

    public string AiDir { get; private set; }
    public string PiperExe { get; private set; }
    public IReadOnlyList<PiperVoice> Voices { get; private set; } = Array.Empty<PiperVoice>();

    /// <summary>Raised on the main thread whenever a service changes state.</summary>
    public event Action Changed;

    private const string PidFile = "user://ai_processes.txt";
    private const int LlmContext = 4096;
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(240);
    private static readonly System.Net.Http.HttpClient Probe = new(new System.Net.Http.HttpClientHandler { UseProxy = false })
    {
        Timeout = TimeSpan.FromSeconds(3),
    };

    private volatile bool _stopping;
    // Resolved once on the main thread: StopAll also runs from AppDomain.ProcessExit, when Godot
    // APIs must not be touched any more.
    private static string _pidFilePath;

    public static string Exe(string name) => OperatingSystem.IsWindows() ? name + ".exe" : name;

    public override void _Ready()
    {
        _pidFilePath = ProjectSettings.GlobalizePath(PidFile);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => StopAll();
    }

    public override void _ExitTree() => StopAll();

    // ------------------------------------------------------------------ public control

    /// <summary>Starts whatever the current settings ask for. Safe to call again after settings change.</summary>
    public void Start()
    {
        _stopping = false;
        AiDir = ResolveAiDir();
        KillStaleFromLastRun();

        var s = Settings.Current;
        bool bundled = s.AiSource == AiSource.Bundled && !CmdArgs.Has("no-ai");

        if (bundled) FindPiper();
        else { PiperExe = null; Voices = Array.Empty<PiperVoice>(); }

        if (bundled && s.LlmEnabled) _ = RunLlmAsync(++Llm.Generation);
        else SetState(Llm, AiServiceState.Off, bundled ? "Turned off in Settings" : "Using an external server");

        if (bundled && s.SttEnabled) _ = RunWhisperAsync(++Whisper.Generation);
        else SetState(Whisper, AiServiceState.Off, bundled ? "Turned off in Settings" : "Using an external server");
    }

    public void Restart()
    {
        StopAll();
        Start();
    }

    public void StopAll()
    {
        _stopping = true;
        Stop(Llm);
        Stop(Whisper);
        try { if (_pidFilePath != null) File.Delete(_pidFilePath); } catch { /* best effort */ }
    }

    /// <summary>One line for menus, e.g. "AI brain: ready (GPU) | Speech: ready | Voices: 12".</summary>
    public string Summary()
    {
        if (Settings.Current.AiSource == AiSource.External) return "AI: using external servers (see Settings)";
        string voices = Settings.Current.TtsEnabled
            ? (PiperExe != null && Voices.Count > 0 ? $"NPC voices: {Voices.Count}" : "NPC voices: not bundled")
            : "NPC voices: off";
        return $"{Llm.Name}: {Describe(Llm)}   |   Speech: {Describe(Whisper)}   |   {voices}";
    }

    private static string Describe(Service s) => s.State switch
    {
        AiServiceState.Ready => "ready" + (string.IsNullOrEmpty(s.Detail) ? "" : $" ({s.Detail})"),
        AiServiceState.Starting => "warming up...",
        AiServiceState.Missing => "not bundled",
        AiServiceState.Failed => "failed",
        _ => "off",
    };

    // ------------------------------------------------------------------ llama-server

    private async Task RunLlmAsync(int gen)
    {
        var exe = Path.Combine(AiDir, "llm", Exe("llama-server"));
        var model = FindFile(Path.Combine(AiDir, "models"), "*.gguf");
        if (!File.Exists(exe) || model == null)
        {
            SetState(Llm, AiServiceState.Missing, (!File.Exists(exe) ? $"{Exe("llama-server")} not found in {Path.Combine(AiDir, "llm")}" : $"no .gguf model in {Path.Combine(AiDir, "models")}")
                + (OS.HasFeature("editor") ? ". Download the AI files once with: python tools/fetch_ai.py" : ". The game's ai folder is incomplete; reinstall the game."));
            return;
        }

        // Ask llama.cpp which GPUs it can use, then try the best one first (llama.cpp fits as many
        // layers as free VRAM allows), then plain CPU.
        GpuDevice gpuDev = Settings.Current.LlmUseGpu ? await Task.Run(() => PickGpu(exe)) : null;
        if (gen != Llm.Generation || _stopping) return;
        var attempts = gpuDev != null ? new[] { true, false } : new[] { false };
        foreach (bool gpu in attempts)
        {
            if (gen != Llm.Generation || _stopping) return;
            int port = FreePort();
            var args = new List<string>
            {
                "-m", model, "--host", "127.0.0.1", "--port", port.ToString(),
                "-c", LlmContext.ToString(), "-np", "1",
                "--reasoning", "off",   // Qwen3 would otherwise "think" before every line
                "--no-webui", "--cache-ram", "512",
            };
            if (gpu)
                args.AddRange(new[]
                {
                    "--device", gpuDev.Id,          // only the chosen GPU, never split onto an integrated one
                    "--fit-target", "1536",        // leave ~1.5 GB of VRAM for the game itself
                });
            else
                args.AddRange(new[] { "--device", "none", "-ngl", "0", "-t", Math.Max(2, System.Environment.ProcessorCount / 2 - 1).ToString() });

            string offload = null;
            SetState(Llm, AiServiceState.Starting, gpu ? $"loading model on {gpuDev.Name}" : "loading model (CPU)");
            if (!Launch(Llm, exe, args, "llm.log", line =>
                {
                    var m = Regex.Match(line, @"offloaded (\d+)/(\d+) layers to GPU");
                    if (m.Success) offload = m.Groups[1].Value + "/" + m.Groups[2].Value;
                }))
                continue;

            Llm.BaseUrl = $"http://127.0.0.1:{port}";
            if (await WaitReady(Llm, gen, Llm.BaseUrl + "/health", requireOk: true))
            {
                string where = !gpu ? (Settings.Current.LlmUseGpu ? "CPU, no usable GPU found" : "CPU")
                    : offload != null && offload.StartsWith("0/") ? "CPU, GPU too full"
                    : $"GPU: {gpuDev.Name}" + (offload != null && offload.Split('/')[0] != offload.Split('/')[1] ? $", {offload} layers" : "");
                SetState(Llm, AiServiceState.Ready, where);
                GD.Print($"[AI] LLM ready on {Llm.BaseUrl} ({where}) using {Path.GetFileName(model)}");
                WatchForCrash(Llm, gen, () => RunLlmAsync(++Llm.Generation));
                return;
            }
            if (gen != Llm.Generation || _stopping) return;
            GD.PushWarning($"[AI] llama-server did not start ({(gpu ? "GPU" : "CPU")}). See {LogPath("llm.log")}");
            Stop(Llm);
        }
        SetState(Llm, AiServiceState.Failed, $"could not start, see {LogPath("llm.log")}");
    }

    // ------------------------------------------------------------------ GPU choice

    private record GpuDevice(string Id, string Name, long TotalMiB, long FreeMiB);

    private static readonly string[] DedicatedHints = { "NVIDIA", "GeForce", "RTX", "GTX", "Quadro", "Radeon RX", "Radeon Pro", "Arc A", "Arc B" };

    /// <summary>
    /// Runs "llama-server --list-devices" (lines like "  Vulkan0: NVIDIA GeForce RTX 3060 (12288 MiB, 11200 MiB free)")
    /// and picks the dedicated GPU with the most free memory, so laptops never put the model on the integrated GPU.
    /// </summary>
    private static GpuDevice PickGpu(string exe)
    {
        var devices = new List<GpuDevice>();
        try
        {
            var psi = new ProcessStartInfo(exe)
            {
                WorkingDirectory = Path.GetDirectoryName(exe)!,
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
            };
            psi.ArgumentList.Add("--list-devices");
            if (!OperatingSystem.IsWindows()) psi.Environment["LD_LIBRARY_PATH"] = psi.WorkingDirectory;
            using var p = Process.Start(psi);
            if (p == null) return null;
            var errTask = p.StandardError.ReadToEndAsync();
            var outTask = p.StandardOutput.ReadToEndAsync();
            if (!p.WaitForExit(30000)) { try { p.Kill(true); } catch { /* gone */ } return null; }
            foreach (var line in (outTask.Result + "\n" + errTask.Result).Split('\n'))
            {
                var m = Regex.Match(line, @"^\s+(\S+): (.+) \((\d+) MiB, (\d+) MiB free\)");
                if (m.Success && !m.Groups[1].Value.StartsWith("CPU", StringComparison.OrdinalIgnoreCase))
                    devices.Add(new GpuDevice(m.Groups[1].Value, m.Groups[2].Value.Trim(), long.Parse(m.Groups[3].Value), long.Parse(m.Groups[4].Value)));
            }
        }
        catch (Exception e)
        {
            GD.PushWarning($"[AI] Could not list GPUs: {e.Message}");
            return null;
        }
        GD.Print("[AI] GPUs: " + (devices.Count == 0 ? "none" : string.Join("; ", devices.Select(d => $"{d.Id} {d.Name} {d.FreeMiB}/{d.TotalMiB} MiB free"))));
        return devices
            .OrderByDescending(d => DedicatedHints.Any(h => d.Name.Contains(h, StringComparison.OrdinalIgnoreCase)))
            .ThenByDescending(d => d.FreeMiB)
            .FirstOrDefault();
    }

    // ------------------------------------------------------------------ whisper-server

    private async Task RunWhisperAsync(int gen)
    {
        var exe = Path.Combine(AiDir, "whisper", Exe("whisper-server"));
        var model = FindFile(Path.Combine(AiDir, "models"), "ggml-*.bin");
        if (!File.Exists(exe) || model == null)
        {
            SetState(Whisper, AiServiceState.Missing, !File.Exists(exe) ? $"{Exe("whisper-server")} not found" : "no ggml-*.bin speech model");
            return;
        }
        int port = FreePort();
        var args = new List<string>
        {
            "-m", model, "--host", "127.0.0.1", "--port", port.ToString(),
            "-t", Math.Clamp(System.Environment.ProcessorCount / 2, 2, 8).ToString(), "-l", "en",
        };
        SetState(Whisper, AiServiceState.Starting, "loading");
        if (!Launch(Whisper, exe, args, "whisper.log", null))
        {
            SetState(Whisper, AiServiceState.Failed, $"could not start, see {LogPath("whisper.log")}");
            return;
        }
        Whisper.BaseUrl = $"http://127.0.0.1:{port}";
        if (await WaitReady(Whisper, gen, Whisper.BaseUrl + "/health", requireOk: true))
        {
            SetState(Whisper, AiServiceState.Ready, "");
            GD.Print($"[AI] Speech recognition ready on {Whisper.BaseUrl} using {Path.GetFileName(model)}");
            WatchForCrash(Whisper, gen, () => RunWhisperAsync(++Whisper.Generation));
            return;
        }
        if (gen != Whisper.Generation || _stopping) return;
        Stop(Whisper);
        SetState(Whisper, AiServiceState.Failed, $"could not start, see {LogPath("whisper.log")}");
    }

    // ------------------------------------------------------------------ piper

    private void FindPiper()
    {
        var exe = Path.Combine(AiDir, "piper", Exe("piper"));
        PiperExe = File.Exists(exe) ? exe : null;
        Voices = PiperExe == null ? Array.Empty<PiperVoice>() : LoadVoiceList(Path.Combine(AiDir, "voices"));
        if (PiperExe != null) GD.Print($"[AI] Piper found with {Voices.Count} NPC voices");
    }

    /// <summary>
    /// ai/voices/voices.txt lists one voice per line as "model.onnx" or "model.onnx#speaker".
    /// Line N is the voice of every NPC whose Voice index is N (wrapping around). Without the
    /// file every .onnx in the folder is used.
    /// </summary>
    public static IReadOnlyList<PiperVoice> LoadVoiceList(string dir)
    {
        var list = new List<PiperVoice>();
        if (!Directory.Exists(dir)) return list;
        var txt = Path.Combine(dir, "voices.txt");
        IEnumerable<string> entries = File.Exists(txt)
            ? File.ReadAllLines(txt).Select(l => l.Split("//")[0].Trim()).Where(l => l.Length > 0 && !l.StartsWith('#'))
            : Directory.GetFiles(dir, "*.onnx").OrderBy(f => f).Select(Path.GetFileName);
        foreach (var e in entries)
        {
            var v = ParseVoice(e, dir);
            if (v != null) list.Add(v);
        }
        return list;
    }

    public static PiperVoice ParseVoice(string entry, string baseDir = null)
    {
        int? speaker = null;
        var path = entry.Trim();
        int hash = path.LastIndexOf('#');
        if (hash > 0 && int.TryParse(path[(hash + 1)..], out var sp)) { speaker = sp; path = path[..hash]; }
        if (baseDir != null && !Path.IsPathRooted(path)) path = Path.Combine(baseDir, path);
        if (!File.Exists(path)) { GD.PushWarning($"[AI] Voice model not found: {path}"); return null; }
        return new PiperVoice(path, speaker, ReadSampleRate(path));
    }

    private static int ReadSampleRate(string model)
    {
        try
        {
            var cfg = model + ".json";
            if (File.Exists(cfg))
            {
                using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(cfg));
                if (doc.RootElement.TryGetProperty("audio", out var audio) && audio.TryGetProperty("sample_rate", out var sr))
                    return sr.GetInt32();
            }
        }
        catch { /* fall through */ }
        return 22050;
    }

    // ------------------------------------------------------------------ process plumbing

    private bool Launch(Service svc, string exe, List<string> args, string logName, Action<string> onLine)
    {
        Stop(svc);
        var dir = Path.GetDirectoryName(exe)!;
        var psi = new ProcessStartInfo(exe)
        {
            WorkingDirectory = dir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = false,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        if (!OperatingSystem.IsWindows())
            psi.Environment["LD_LIBRARY_PATH"] = dir + (System.Environment.GetEnvironmentVariable("LD_LIBRARY_PATH") is { Length: > 0 } ld ? ":" + ld : "");

        try
        {
            var logPath = LogPath(logName);
            Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
            var log = new StreamWriter(logPath, append: false) { AutoFlush = true };
            log.WriteLine($"# {DateTime.Now:u} {exe} {string.Join(' ', args)}");
            svc.Log = log;

            var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            DataReceivedEventHandler handler = (_, e) =>
            {
                if (e.Data == null) return;
                lock (log) { try { log.WriteLine(e.Data); } catch { /* closed */ } }
                onLine?.Invoke(e.Data);
            };
            p.OutputDataReceived += handler;
            p.ErrorDataReceived += handler;
            if (!p.Start()) return false;
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { /* not allowed here */ }
            ChildProcessJob.Add(p);
            svc.Process = p;
            RememberPid(p);
            return true;
        }
        catch (Exception e)
        {
            GD.PushWarning($"[AI] Could not start {exe}: {e.Message}");
            return false;
        }
    }

    private async Task<bool> WaitReady(Service svc, int gen, string url, bool requireOk = true)
    {
        var deadline = DateTime.UtcNow + StartTimeout;
        while (DateTime.UtcNow < deadline)
        {
            if (_stopping || gen != svc.Generation) return false;
            var p = svc.Process;
            if (p == null || p.HasExited) return false;
            try
            {
                using var resp = await Probe.GetAsync(url);
                if (!requireOk || resp.IsSuccessStatusCode) return true;
            }
            catch (Exception) { /* not listening yet */ }
            await Task.Delay(500);
        }
        return false;
    }

    private void WatchForCrash(Service svc, int gen, Func<Task> restart)
    {
        var p = svc.Process;
        if (p == null) return;
        // Raised on a .NET worker thread. During shutdown the engine may already be gone, so check
        // the flag before touching anything Godot.
        svc.OnExited = (_, _) =>
        {
            if (_stopping) return;
            Callable.From(() =>
            {
                if (_stopping || gen != svc.Generation || svc.Process != p) return;
                GD.PushWarning($"[AI] {svc.Name} stopped unexpectedly (exit code {SafeExitCode(p)}).");
                svc.Process = null;
                if (svc.CrashRestarts++ < 2) _ = restart();
                else SetState(svc, AiServiceState.Failed, "stopped unexpectedly");
            }).CallDeferred();
        };
        p.Exited += svc.OnExited;
    }

    private static int SafeExitCode(Process p) { try { return p.ExitCode; } catch { return -1; } }

    private static void Stop(Service svc)
    {
        var p = svc.Process;
        svc.Process = null;
        svc.BaseUrl = null;
        if (p != null && svc.OnExited != null)
        {
            p.Exited -= svc.OnExited;
            svc.OnExited = null;
        }
        if (p != null)
        {
            try { if (!p.HasExited) { p.Kill(entireProcessTree: true); p.WaitForExit(3000); } }
            catch { /* already gone */ }
            p.Dispose();
        }
        if (svc.Log != null)
        {
            lock (svc.Log) { try { svc.Log.Dispose(); } catch { /* ignore */ } }
            svc.Log = null;
        }
    }

    private void SetState(Service svc, AiServiceState state, string detail)
    {
        svc.State = state;
        svc.Detail = detail ?? "";
        if (IsInsideTree()) Callable.From(() => Changed?.Invoke()).CallDeferred();
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    private static string FindFile(string dir, string pattern)
    {
        if (!Directory.Exists(dir)) return null;
        return Directory.GetFiles(dir, pattern).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
    }

    public static string LogPath(string name) => ProjectSettings.GlobalizePath("user://logs/" + name);

    /// <summary>
    /// Where the ai/ folder is: --ai-dir=, then next to the game executable (exported builds),
    /// then the project folder (running from the editor or with --path).
    /// </summary>
    private static string ResolveAiDir()
    {
        var candidates = new List<string>();
        if (CmdArgs.Has("ai-dir")) candidates.Add(CmdArgs.Get("ai-dir"));
        if (System.Environment.GetEnvironmentVariable("STREAMERLYFE_AI_DIR") is { Length: > 0 } env) candidates.Add(env);
        candidates.Add(Path.Combine(Path.GetDirectoryName(OS.GetExecutablePath()) ?? ".", "ai"));
        candidates.Add(ProjectSettings.GlobalizePath("res://ai"));
        foreach (var c in candidates)
            if (Directory.Exists(c)) return Path.GetFullPath(c);
        return candidates[^1];
    }

    // ------------------------------------------------------------------ leftovers from a crash

    // Each line: "<game pid> <child pid> <child name>". A child is only killed when the game
    // instance that started it is gone, so two copies of the game on one PC leave each other alone.
    private static void RememberPid(Process p)
    {
        try
        {
            File.AppendAllText(_pidFilePath, $"{System.Environment.ProcessId} {p.Id} {p.ProcessName}\n");
        }
        catch { /* best effort */ }
    }

    private static void KillStaleFromLastRun()
    {
        var path = _pidFilePath;
        if (path == null || !File.Exists(path)) return;
        var keep = new List<string>();
        try
        {
            foreach (var line in File.ReadAllLines(path))
            {
                var parts = line.Split(' ', 3);
                if (parts.Length < 3 || !int.TryParse(parts[0], out var owner) || !int.TryParse(parts[1], out var child)) continue;
                if (owner != System.Environment.ProcessId && IsRunning(owner)) { keep.Add(line); continue; }
                if (owner == System.Environment.ProcessId) continue; // our own earlier children were stopped by Stop()
                try
                {
                    using var p = Process.GetProcessById(child);
                    if (p.ProcessName == parts[2] && (p.ProcessName.Contains("llama-server") || p.ProcessName.Contains("whisper-server")))
                    {
                        GD.Print($"[AI] Stopping {p.ProcessName} left over from an earlier run (pid {child})");
                        p.Kill(true);
                    }
                }
                catch { /* gone */ }
            }
            File.WriteAllLines(path, keep);
        }
        catch { /* best effort */ }
    }

    private static bool IsRunning(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return !p.HasExited; }
        catch { return false; }
    }
}
