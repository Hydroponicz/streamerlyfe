# Setup guide

## 1. Bundled AI (every player, automatic)

The game ships its own AI in an `ai/` folder next to the game's .exe, and starts it by itself:

| Program | Model | Job |
|---|---|---|
| `ai/llm/llama-server` (llama.cpp) | `ai/models/Qwen3-4B-Instruct-2507-Q4_K_M.gguf` | NPC dialogue, virtual chat, challenge judge |
| `ai/whisper/whisper-server` (whisper.cpp) | `ai/models/ggml-base.en.bin` | push-to-talk speech recognition |
| `ai/piper/piper` | `ai/voices/en_US-libritts_r-medium.onnx` | NPC voices (speaker per NPC in `ai/voices/voices.txt`) |

How it behaves:

- At launch the two servers start on free `127.0.0.1` ports (never reachable from other PCs). The main menu, the lobby and
  **Settings** show "warming up", then "ready (GPU ...)" or "ready (CPU)". Loading takes a few seconds from an SSD.
- The LLM tries the graphics card first. llama.cpp puts as many layers in free VRAM as fit (the 4B model wants about
  3 GB with its context) and keeps the rest on the CPU. If the GPU attempt fails it restarts on the CPU only.
  **Settings > AI > GPU** forces CPU mode (for PCs where the game and the model fight over VRAM).
- On CPU only, a reply takes several seconds (about 9 words a second on a 4-core laptop CPU). On a GPU it takes well under a second.
- When the game quits the servers are stopped. On Windows they are also in a job object, so even a crash or Task Manager
  kill takes them down with the game. A run that was killed on Linux is cleaned up at the next start.
- Logs: `llm.log` and `whisper.log` in the game's user data folder (`%APPDATA%\Godot\app_userdata\StreamerLyfe\logs` on
  Windows).
- While the AI is warming up, or if it is missing or fails, NPCs and chat use canned lines and the game still works.
- Each PC runs its own model for its own player, so nobody's GPU has to serve four people.

### Getting the files (developers)

The `ai/` folder is not in git (about 2.7 GB). Download it once:

```bash
python tools/fetch_ai.py
```

That fetches the **Windows** build: llama.cpp `b13086` (Vulkan), whisper.cpp `v1.9.2`, Piper `2023.11.14-2`, the model,
the speech model and the voice, each checked against a pinned SHA-256. Downloads are cached in `.ai-cache/`.
Run it **on Windows**, so it can also copy the Microsoft Visual C++ runtime DLLs next to each program, because
llama.cpp, whisper.cpp and Piper need them and not every PC has them. On another OS pass `--vc-runtime DIR` with a folder
holding `msvcp140.dll`, `vcruntime140.dll` and `vcruntime140_1.dll`.

Options: `--model qwen3-4b` ships the original Qwen3-4B from Qwen's own repository instead of the July 2025
Instruct-2507 update (the game turns thinking off either way). To develop on Linux:

```bash
python tools/fetch_ai.py --platform linux --whisper-bin path/to/whisper-server
```

whisper.cpp has no Linux release build: build it with `cmake -B build && cmake --build build --target whisper-server`
in a whisper.cpp `v1.9.2` checkout, or leave out `--whisper-bin` to go without speech recognition.

### Re-casting NPC voices

`ai/voices/voices.txt` gives each NPC (by the `Voice` index in `src/Npc/NpcPersona.cs`) a speaker number from 0 to 903
of the `libritts_r` voice. The current picks were chosen by measured pitch and pace and checked for clarity by
running them through the speech recognizer; listen in game and change numbers freely.

### Using your own servers instead

**Settings > AI > AI source > External servers** points the game at servers you run: any OpenAI-compatible LLM
server (Ollama `http://127.0.0.1:11434`, LM Studio `http://127.0.0.1:1234`, your own `llama-server`) with its model name,
a `whisper-server` `/inference` URL, and a Piper executable with voices (`model.onnx` or `model.onnx#speaker`, one per line).

## 2. Real livestream chat (host only)

Set it up under **Settings > Real livestream chat**, then press **Connect chat** in the lobby. The status line shows the
connection and the last few messages. Ideas chat sends with `!challenge` while you're in the lobby are kept for the first vote.

### Twitch
Enter your channel name. Chat is read anonymously; no login needed.

### YouTube
1. In Google Cloud Console, create a project, enable **YouTube Data API v3**, create an **API key**.
2. Paste the key and your live stream's video ID or URL (the stream must be live with chat on).
Default quota (10,000 units/day) covers roughly 2-4 hours of polling per day.

### Kick (recommended: the relay)
Kick's official API only sends chat as webhooks to a public HTTPS address, so deploy the relay in `relay/` once:

1. **Create a Kick app:** kick.com > Settings > Developer (needs 2FA) > create app. Note the Client ID and Client Secret.
   Redirect URL can be `https://relay.yourdomain.com/` (the relay doesn't use user login).
2. **Deploy to Railway:** new project > deploy from this GitHub repo, set the service's **Root Directory** to `relay`
   (it builds from `relay/Dockerfile`, config in `relay/railway.json`). Add variables:
   - `KICK_CLIENT_ID`, `KICK_CLIENT_SECRET` from step 1
   - `RELAY_ACCESS_KEY` = a long random string (the game must send this; stops strangers using your relay)
3. **Custom domain (Namecheap):** in Railway > service > Settings > Networking > Custom Domain, add `relay.yourdomain.com`.
   Railway shows a CNAME target (and possibly a TXT verification record). In Namecheap > Domain List > Manage > Advanced DNS,
   add a **CNAME Record** with host `relay` and that target (plus the TXT record if shown). Railway issues HTTPS automatically.
4. **Turn on webhooks:** back in the Kick app settings, enable webhooks and set the URL to
   `https://relay.yourdomain.com/webhooks/kick`.
5. **In the game:** Kick connection = Relay, Kick channel = your channel name, relay URL = `wss://relay.yourdomain.com`,
   relay key = your `RELAY_ACCESS_KEY`.

When the game connects, the relay looks up the channel and subscribes your app to `chat.message.sent` for it. Every
webhook's signature is checked against Kick's published public key; forged requests get 401. `GET /health` shows how many
games are connected.

**Unofficial fallback:** "Unofficial websocket" mode reads Kick's website chat socket directly with a numeric chatroom ID.
It's undocumented and may break at any time; use it only for local testing.

## 3. Hosting and joining

The host's port (default 7777, UDP) must be reachable by the others: same LAN, a port forward on the host's router,
or a mesh VPN such as Tailscale or ZeroTier (then join with the host's VPN IP).

## 4. Exporting a Windows build

1. In Godot: **Project > Export**, add a **Windows Desktop** preset. Under **Resources > Filters to export non-resource
   files** add `data/*` so the content filter's blocklist ships. (The `ai/` folder is skipped by Godot on purpose; it
   is copied next to the .exe instead, because programs cannot run from inside the game's .pck.)
2. Export to a folder, e.g. `build/windows/StreamerLyfe.exe`.
3. Copy the AI next to it and check it is complete:

   ```bash
   python tools/package_windows.py build/windows/StreamerLyfe.exe --zip
   ```

   That gives `build/windows/ai/...` and, with `--zip`, a `StreamerLyfe-windows.zip` of the whole folder (about 2.8 GB).
   Ship that folder or zip: the .exe, its `data_*` folder and `ai/` must stay side by side.

Notes for publishing:

- The game is about 2.8 GB, mostly the model. Steam handles this fine. itch.io's default upload limit is lower;
  upload with their `butler` tool, and ask itch.io for a higher limit if needed.
- `ai/licenses/THIRD_PARTY_NOTICES.txt` lists everything bundled and its license. Keep the `licenses` folder in the build
  and credit the components in your store page or credits. Piper uses espeak-ng, which is GPL-3.0: it runs as part of a
  separate program, and its source link is in the notices. Check this with whoever handles your licensing before a
  commercial release.
- The bundled programs are unsigned open-source builds. Some antivirus tools are suspicious of unsigned .exe files that
  start other .exe files; signing your game's executable helps.
