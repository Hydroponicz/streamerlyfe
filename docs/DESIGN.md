# Design notes

This records what has been decided so far (from the initial design Q&A) and what is deliberately left open.
Nothing beyond this list should be treated as decided; numbers in `src/Core/Tuning.cs` are placeholders.

## Decided

| Topic | Decision |
|---|---|
| Engine | Godot 4.7.2, C# (.NET 8) |
| Players | 1-4, online, each on their own PC (each streamer can broadcast their own view) |
| Camera | First person from the selfie stick. Front-facing (selfie) by default, C flips it outward. The mouse swings the stick around you, the wheel changes its length, Q holds it up high; the phone lags, bounces with steps and shakes slightly in the hand ("Camera wobble" setting, 0 = steady) |
| Stream overlay | Full screen, styled like a phone IRL-streaming app in landscape. Game info (followers, security heat, strikes, challenge, leaderboard) is fitted into the app look; the connection and phone stats are decoration only |
| Talking to NPCs | Voice (push-to-talk) and typed text |
| LLM | Local model; **each PC runs its own** (NPC talk for its player, its own virtual chat, its own challenge judge) |
| Shipping the AI | **Bundled inside the game download, Windows only**: llama.cpp + Qwen3-4B (~2.5 GB, Apache 2.0), whisper.cpp + base.en for speech, Piper + a CC BY 4.0 multi-speaker voice for NPC voices. Started and stopped by the game; players install nothing |
| Real chat | Host's channel only (Twitch, YouTube or Kick) |
| Real chat challenges | Chatters submit with `!challenge <idea>`, then vote (`1`/`2`/`3` or `!vote N`). **All players race** to complete the winner. 1st/2nd/3rd/4th get decreasing rewards |
| Judging challenges | Both: exact phrase match for "say X" challenges (and only the named NPC counts if one is named), local LLM judge for everything else |
| Ways to earn followers | Chat challenges, AI chat hype, havoc and stunts, player interactions (collabs, shoves) |
| Win condition | Most followers when the timer ends |
| Havoc consequences | Security chases and throws you out, stream strikes leading to a temporary stream ban, NPCs remember what you did |
| Content filter | On by default, host picks Minimal / Standard / Strict in the lobby; applied to real chat submissions and all LLM output; LLM prompts also carry the rules |
| Art direction | Gray-box now; target is a silly, chunky, goofy party-game look, especially the characters |
| Kick integration | Official webhooks through a small relay deployed on Railway behind the owner's domain |

## How the prototype implements it

- **Bundled AI:** `LocalAiRuntime` starts `ai/llm/llama-server` and `ai/whisper/whisper-server` on free loopback ports
  at launch (GPU first, CPU fallback, below-normal priority, Windows job object so they die with the game) and finds
  `ai/piper/piper` plus the voice list. The LLM client speaks the OpenAI-compatible `/v1/chat/completions` API, so
  **Settings > AI > External servers** can point it at Ollama, LM Studio or any llama-server instead. Thinking is off
  (`--reasoning off`) and replies are cleaned of emoji and `*stage directions*` before subtitles and voice.

- **Audience model (host, once a second):** viewers drift toward `(15 + followers*0.08) * (1 + hype) * collab bonus`;
  followers change by `viewers * 0.02 * (hype + 0.25)`, so a bored chat (hype below -0.25) loses followers.
  Hype comes from each player's AI chat; challenges, havoc and shoves also give direct bumps.
- **Virtual chat (each PC, every ~7 s):** the local LLM reads this player's recent event log (what they said, what NPCs
  replied, havoc, chases, camera flips, location, active challenge) and returns 3-6 chat messages plus a hype score.
- **Havoc:** shoving a prop that ends up moved or tipped, or shoving an NPC, adds security *heat* (more inside the bar, or
  near the guard). Above the threshold Officer Dobbs chases the hottest player; getting caught = thrown out (teleport + short stun)
  and a strike. Three strikes = 45 s stream ban (no audience) and -10% followers.
- **NPC memory:** the host keeps a short memory list and a grudge value per player for every NPC and syncs them; both go into
  that NPC's prompt on every PC, so an NPC you shoved stays rude to you even when you talk to it later.
- **Player interactions:** standing within 6 m of another streamer is a collab (viewer bonus for both). Shoving another
  streamer gives the shover a small bump, costs the victim a little, and both AI chats react.
- **Challenge cycle (host):** first vote after 45 s, then a new vote 60 s after each challenge ends; 30 s voting; 180 s to complete.
  Built-in fallback challenges fill the ballot when chat hasn't submitted enough.

## Open questions (not assumed; please decide)

1. **Posting into real chat.** Should the game post to the host's chat (e.g. a bot announcing vote options and winners)?
   Kick needs a user token with `chat:write`, Twitch needs a bot account, YouTube needs OAuth.
2. **Other players' real chats.** Only the host's chat is read. Should other streamers' chats ever feed in (e.g. for collabs)?
3. **Paid interactions.** Should bits, Super Chats or Kick gifts do anything (priority challenges, extra votes)?
4. **Voice between players.** Is in-game proximity voice wanted, or will players use Discord?
5. **Matchmaking.** Direct IP join (needs port forwarding or a VPN) vs Steam lobbies or a relay for connections.
6. **NPC roster and map.** The cast (12 NPCs) and the single street/bar/coffee shop are placeholders: which places and characters do you want?
7. **Balance.** Match length default (15 min), reward sizes, ban length, how harsh security should be.
8. **Content specifics.** Which words or topics streamers want blocked at each filter level; whether to ship a slur list (see `data/filter/blocklist.txt`).
