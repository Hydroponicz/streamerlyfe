# Streamer Lyfe

A 3D first-person party game for up to 4 friends about IRL livestreaming, built with **Godot 4.7.2 (.NET / C#)**.

Each player customizes a goofy streamer in the lobby, then walks a downtown street, bar and coffee shop holding a
selfie stick. The selfie stick is the camera. You grow your in-game channel by talking to LLM-powered NPCs (by voice or text),
causing havoc, collabing or beefing with the other streamers, and completing challenges that **real chatters from the
host's Twitch, YouTube or Kick stream** submit and vote on. An LLM-powered virtual chat reacts to everything you do, and
its hype drives your viewers and followers. Most followers when the timer ends wins.

> Status: **playable gray-box prototype.** Placeholder art; all gameplay numbers are first-pass values in
> `src/Core/Tuning.cs`. See [docs/DESIGN.md](docs/DESIGN.md) for what is decided and what is still open.

## Quick start

1. Install Godot **4.7.2 .NET**, the **.NET 8 SDK** and Python 3.
2. Download the bundled AI once (about 2.7 GB, not in git): `python tools/fetch_ai.py` (Windows) or
   `python tools/fetch_ai.py --platform linux` (development on Linux; see [docs/SETUP.md](docs/SETUP.md)).
3. Open the project folder in Godot and press Play, or build from a terminal with `dotnet build`.
4. One player clicks **Host game** (port 7777 UDP must be reachable: same LAN, port forwarding or a VPN like Tailscale/ZeroTier).
   Others enter the host's IP and click **Join game**.
5. Players customize and ready up; the host picks the match length and content filter and presses **Start match**.

The AI ships **inside the game**: each player's PC starts its own copy automatically, with nothing to install. The main
menu shows when it is warming up and when it is ready. Until it is ready (or if it can't start), NPCs and chat use canned lines.

| Piece | Used for | Runs on |
|---|---|---|
| [llama.cpp](https://github.com/ggml-org/llama.cpp) `llama-server` + Qwen3-4B-Instruct-2507 (bundled) | NPC dialogue, virtual stream chat, challenge judge | every player's PC (GPU, or CPU fallback) |
| [whisper.cpp](https://github.com/ggml-org/whisper.cpp) `whisper-server` + `base.en` (bundled) | push-to-talk speech to NPCs | every player's PC |
| [Piper](https://github.com/rhasspy/piper) + `libritts_r` voices (bundled) | NPC voices | every player's PC |
| Twitch / YouTube / Kick chat | real chatters submit `!challenge` ideas and vote | host only |
| `relay/` (deploy to Railway) | receives Kick's official chat webhooks for the game | your server |

## Controls

| Key | Action |
|---|---|
| WASD, Shift, Space | move, sprint, jump |
| Mouse | swing the selfie stick around you (your body follows when you swing it far) and up/down |
| Mouse wheel | extend / shorten the selfie stick |
| hold Q | hold the stick up high (crowd shot) |
| C | flip the camera between the selfie view and the outward view |
| F / left click | shove (props, NPCs, other streamers) |
| hold V | talk to the nearest NPC (voice) |
| T | type to the nearest NPC |
| Esc | menu |
| F2 (host) | fake chat box for testing: `!challenge ...`, `1`/`2`/`3` votes, `@name msg`, `/vote`, `/award name`, `/end` |

## Project layout

```
project.godot, StreamerLyfe.csproj   Godot project (C#)
scenes/Main.tscn                     the only scene; everything else is built in code
src/Core        settings, tuning numbers, content filter, input map, command-line switches
src/Net         ENet host/join, lobby roster and appearance sync
src/Match       host-authoritative match: timer, audience model, havoc, security, chat challenges
src/Session     per-PC: NPC conversations, virtual chat, challenge judge, stream event log
src/Ai          bundled AI runtime (starts/stops llama-server, whisper-server), LLM client, Piper TTS, mic capture
ai/             the bundled AI programs and models (downloaded by tools/fetch_ai.py)
tools/          fetch_ai.py (download the bundled AI), package_windows.py (put it next to the exported .exe)
src/LiveChat    Twitch (IRC), YouTube (Data API), Kick (relay or unofficial websocket) readers
src/World       gray-box downtown builder, physics props
src/Npc         NPC cast and behavior
src/Player      the streamer: movement, selfie-stick camera, shove
src/Character   appearance data and the placeholder bean character
src/UI          menu, settings, lobby, stream HUD, results
src/Dev         dev helpers: test bot, screenshots, NPC prompt lab, NPC traffic check (only active with their flags)
relay/          ASP.NET service that relays Kick chat webhooks to the game (Dockerfile + railway.json)
docs/           design notes and setup guide
```

## Testing without friends

Run several copies on one PC (switches go after `--`):

```bash
godot --path . -- --host --name=Alice --autostart=2 --match-seconds=120 --testbot
```

```bash
godot --path . -- --join=127.0.0.1 --name=Bob --autoready --testbot
```

`--testbot` makes a bot walk to NPCs, talk, shove props and (on the host) send fake chat challenges and votes.
`--no-ai` turns off the LLM, speech-to-text and text-to-speech for that run. Each copy of the game starts its own AI,
so when testing several copies on one PC give all but one `--no-ai` (a second 2.5 GB model rarely fits).
`--ai-debug` prints every LLM reply and how long it took.
