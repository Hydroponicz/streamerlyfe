# StreamerLyfe Kick relay

Receives Kick's signed `chat.message.sent` webhooks and streams them to the game host over a WebSocket.
Setup and Railway/Namecheap deployment steps: [../docs/SETUP.md](../docs/SETUP.md#kick-recommended-the-relay).

| Endpoint | Purpose |
|---|---|
| `POST /webhooks/kick` | Kick webhook target (signature verified with Kick's public key) |
| `GET /ws/kick?slug=<channel>` | WebSocket for the game; send `Authorization: Bearer <RELAY_ACCESS_KEY>` |
| `GET /health` | liveness and number of connected games |

Run locally: `dotnet run` (set `KICK_CLIENT_ID`, `KICK_CLIENT_SECRET`, `RELAY_ACCESS_KEY`; `PORT` defaults to 8080).
