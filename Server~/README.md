# Online server

A small Cloudflare server for the parts of the kit that need one: leaderboards and the hour boss. Unity ignores this folder.

It is built for the **Workers Free plan**. On that plan Cloudflare returns errors when a daily limit is reached and doesn't charge, so a game must keep working when this server can't be reached. Don't turn on Workers Paid for it.

| Request | What it does |
|---|---|
| `POST /v1/players` | Makes a player. Keep the `token` on the device and send it as `Authorization: Bearer <token>` |
| `GET /v1/time` | The server's time |
| `POST /v1/games/{game}/leaderboards/{board}/scores` | Sends `{"score": 120, "name": "An"}`. The best score of the season counts |
| `GET /v1/games/{game}/leaderboards/{board}` | Top 100 and your rank. Add `?season=previous` to pay out the last season |
| `GET /v1/games/{game}/boss` | The fight that is on, or the next one |
| `GET /v1/games/{game}/boss/join?name=An` | WebSocket. Send `{"type":"hit","damage":50}`; receive `joined`, `hit`, `update` and `end` |
| `GET /v1/games/{game}/boss/fights/{id}/result` | Your damage and rank, kept for 7 days |

Each game's boards, boss times and limits are in `src/games.ts`.

Scores and damage come from the player's device. The server caps them and slows down hits, but it can't prove that they are honest.

## Commands

```
npm install
npm run check   # types
npm test        # runs in Cloudflare's local runtime, needs no account
cp .dev.vars.example .dev.vars && npm run dev
```
