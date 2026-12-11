# Setup guide

Everything here is optional; the game runs without it but NPCs and the AI chat will use canned lines.

## 1. Local LLM (every player)

1. Install [Ollama](https://ollama.com/download).
2. Pull a model: `ollama pull llama3.2:3b` (about 2 GB, runs on most 6 GB+ GPUs). Bigger models such as `llama3.1:8b`
   give funnier, more consistent NPCs if your GPU has room.
3. In the game: **Settings > Local LLM**, check the URL (`http://127.0.0.1:11434`) and model name, press **Test Ollama**.

Each PC runs its own model for its own player, so nobody's GPU has to serve four people.

## 2. Push-to-talk speech recognition (every player)

1. Get [whisper.cpp](https://github.com/ggml-org/whisper.cpp) and build or download `whisper-server`.
2. Download a model, e.g. `ggml-base.en.bin`.
3. Run: `whisper-server -m ggml-base.en.bin --port 8080`
4. In the game: **Settings > Voice**, Whisper URL `http://127.0.0.1:8080/inference`.

Hold **V** near an NPC, speak, release.

## 3. NPC voices (every player)

1. Download the [Piper](https://github.com/rhasspy/piper/releases) binary for your OS.
2. Download a few voices from [piper-voices](https://huggingface.co/rhasspy/piper-voices) (each voice is an `.onnx` file plus
   its `.onnx.json`; keep them side by side).
3. In the game: **Settings > Voice**, set the Piper executable path and paste one voice `.onnx` path per line.
   NPCs get different voices from the list.

## 4. Real livestream chat (host only)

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

## 5. Hosting and joining

The host's port (default 7777, UDP) must be reachable by the others: same LAN, a port forward on the host's router,
or a mesh VPN such as Tailscale or ZeroTier (then join with the host's VPN IP).

## 6. Exporting builds

In Godot's export dialog, add `data/*` (or `*.txt`) under **Resources > Filters to export non-resource files** so the
content filter's blocklist ships with the game.
