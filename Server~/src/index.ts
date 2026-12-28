import { games, type GameConfig } from "./games";
import { standing, submitScore, top } from "./leaderboard";
import { cleanName, createPlayer, readPlayer } from "./players";
import { currentOrNextFight, pastFight, seasonAt } from "./schedule";

export { BossFight } from "./boss-fight";

export default {
  async fetch(request, env): Promise<Response> {
    try {
      return await route(request, env);
    } catch (error) {
      console.error(JSON.stringify({ message: "request failed", path: new URL(request.url).pathname, error: String(error) }));
      return fail(500, "server_error");
    }
  },
} satisfies ExportedHandler<Env>;

async function route(request: Request, env: Env): Promise<Response> {
  const url = new URL(request.url);
  const [version, area, gameId, feature, ...rest] = url.pathname.split("/").slice(1);
  const now = Date.now();
  if (version !== "v1") return fail(404, "not_found");

  if (area === "time" && !gameId && request.method === "GET") return Response.json({ now });
  if (area === "players" && !gameId && request.method === "POST") return Response.json(await createPlayer(env.PLAYER_KEY), { status: 201 });

  const game = area === "games" && Object.hasOwn(games, gameId ?? "") ? games[gameId] : undefined;
  if (!game) return fail(404, "not_found");
  if (feature === "leaderboards") return leaderboard(request, env, gameId, game, rest, now);
  if (feature === "boss") return boss(request, env, gameId, game, rest, now);
  return fail(404, "not_found");
}

async function leaderboard(request: Request, env: Env, gameId: string, game: GameConfig, rest: string[], now: number): Promise<Response> {
  const [board, action, extra] = rest;
  if (!Object.hasOwn(game.boards, board ?? "") || extra !== undefined) return fail(404, "not_found");
  const config = game.boards[board];
  const current = seasonAt(game, config.season, now);

  if (action === "scores" && request.method === "POST") {
    const playerId = await readPlayer(request, env.PLAYER_KEY);
    if (!playerId) return fail(401, "bad_token");
    const body = await readBody(request);
    const score = body?.score;
    if (typeof score !== "number" || !Number.isSafeInteger(score) || score < 0) return fail(400, "bad_score");
    if (score > config.maxScore) return fail(400, "score_too_high");
    const key = { game: gameId, board, season: current.id };
    return Response.json({ season: current, you: await submitScore(env.DB, key, playerId, cleanName(body?.name), score) });
  }

  if (action === undefined && request.method === "GET") {
    // The last season stays readable, so that a game can pay its rewards after it ends.
    const previous = new URL(request.url).searchParams.get("season") === "previous";
    const season = previous ? seasonAt(game, config.season, current.startsAt - 1) : current;
    const key = { game: gameId, board, season: season.id };
    const playerId = await readPlayer(request, env.PLAYER_KEY);
    const [list, you] = await Promise.all([top(env.DB, key), playerId ? standing(env.DB, key, playerId) : null]);
    return Response.json({ season, top: list, you });
  }
  return fail(404, "not_found");
}

async function boss(request: Request, env: Env, gameId: string, game: GameConfig, rest: string[], now: number): Promise<Response> {
  if (request.method !== "GET") return fail(404, "not_found");
  const [action, fightId, last, extra] = rest;
  const fight = currentOrNextFight(game.boss, now);
  const isOn = now >= fight.startsAt;

  if (action === undefined) return Response.json({ now, isOn, fight, maxHealth: game.boss.health });

  if (action === "join" && fightId === undefined) {
    if (request.headers.get("Upgrade")?.toLowerCase() !== "websocket") return fail(426, "needs_websocket");
    const playerId = await readPlayer(request, env.PLAYER_KEY);
    if (!playerId) return fail(401, "bad_token");
    if (!isOn) return Response.json({ error: "no_fight_now", next: fight }, { status: 409 });
    const headers = new Headers({
      Upgrade: "websocket",
      "X-Fight": JSON.stringify(fight),
      "X-Boss": JSON.stringify(game.boss),
      "X-Player": playerId,
      "X-Name": encodeURIComponent(cleanName(new URL(request.url).searchParams.get("name"))),
    });
    return env.BOSS_FIGHT.getByName(`${gameId}:${fight.id}`).fetch(new Request(request.url, { headers }));
  }

  if (action === "fights" && last === "result" && extra === undefined) {
    const playerId = await readPlayer(request, env.PLAYER_KEY);
    if (!playerId) return fail(401, "bad_token");
    const past = pastFight(game.boss, fightId, now);
    if (!past) return fail(404, "not_found");
    return Response.json(await env.BOSS_FIGHT.getByName(`${gameId}:${past.id}`).result(playerId));
  }
  return fail(404, "not_found");
}

async function readBody(request: Request): Promise<Record<string, unknown> | undefined> {
  if (Number(request.headers.get("Content-Length") ?? Infinity) > 1000) return undefined;
  try {
    const body: unknown = await request.json();
    return typeof body === "object" && body !== null ? (body as Record<string, unknown>) : undefined;
  } catch {
    return undefined;
  }
}

function fail(status: number, error: string): Response {
  return Response.json({ error }, { status });
}
