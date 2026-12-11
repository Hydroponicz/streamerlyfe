# ai/ - the AI that ships with the game

Players install nothing: the game starts these programs itself (on free `127.0.0.1` ports, at launch) and stops them
when it quits. Godot ignores this folder (`.gdignore`); it is copied **next to the game's .exe** when packaging.

Everything except `voices/voices.txt` is downloaded by `python tools/fetch_ai.py` and is not in git (about 2.7 GB).

| Folder | What | License |
|---|---|---|
| `llm/` | llama.cpp `llama-server` (Windows: Vulkan build; runs on NVIDIA, AMD and Intel GPUs, falls back to CPU) | MIT |
| `whisper/` | whisper.cpp `whisper-server` (push-to-talk speech recognition, CPU) | MIT |
| `piper/` | Piper text to speech, with ONNX Runtime and espeak-ng | MIT; espeak-ng is GPL-3.0 |
| `models/` | `Qwen3-4B-Instruct-2507-Q4_K_M.gguf` (2.5 GB) and `ggml-base.en.bin` (148 MB) | Apache 2.0; MIT |
| `voices/` | `en_US-libritts_r-medium` (one model, 904 speakers) and `voices.txt`, the speaker per NPC | CC BY 4.0 |
| `licenses/` | license texts and `THIRD_PARTY_NOTICES.txt` | |

See `docs/SETUP.md` ("Bundled AI") for how the game uses them and how to package a Windows build.
