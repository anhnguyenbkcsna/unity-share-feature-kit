import { createScheduledController, evictDurableObject, runDurableObjectAlarm, runInDurableObject } from "cloudflare:test";
import { env, exports } from "cloudflare:workers";
import { describe, expect, it } from "vitest";
import worker from "../src/index";
import type { BossConfig } from "../src/games";

const base = "https://kit.test/v1";
const call = (path: string, init?: RequestInit) => exports.default.fetch(new Request(base + path, init));

async function newPlayer() {
  const response = await call("/players", { method: "POST" });
  expect(response.status).toBe(201);
  const { playerId, token } = await response.json<{ playerId: string; token: string }>();
  return { playerId, headers: { Authorization: `Bearer ${token}` } };
}

describe("players", () => {
  it("refuses a missing, changed or borrowed token", async () => {
    const one = await newPlayer();
    const two = await newPlayer();
    const mixed = `Bearer ${one.playerId}.${two.headers.Authorization.split(".")[1]}`;
    for (const Authorization of ["", "Bearer x", mixed]) {
      const response = await call("/games/demo/leaderboards/weekly/scores", { method: "POST", headers: { Authorization }, body: '{"score":1}' });
      expect(response.status).toBe(401);
    }
  });
});

describe("leaderboard", () => {
  const send = async (player: { headers: HeadersInit }, body: unknown) =>
    call("/games/demo/leaderboards/weekly/scores", { method: "POST", headers: player.headers, body: JSON.stringify(body) });

  const read = async (query = "", headers = {}) => (await call("/games/demo/leaderboards/weekly" + query, { headers })).json<any>();
  const update = async (at: number) => {
    await worker.scheduled(createScheduledController({ scheduledTime: new Date(at), cron: "0 * * * *" }), env);
  };
  const DAY = 86_400_000;

  it("shows new scores only after the daily update, and keeps a season's final standings", async () => {
    const [a, b, c] = [await newPlayer(), await newPlayer(), await newPlayer()];
    await send(a, { score: 100, name: "An" });
    expect((await (await send(a, { score: 50, name: "An" })).json<any>()).best).toBe(100);
    await send(b, { score: 200, name: "  B\u0000\u202Einh  " });
    await send(c, { score: 100, name: "x".repeat(50) });
    const before = await read("", a.headers);
    expect(before).toMatchObject({ updatedAt: null, top: [], you: null });

    // Later today: the update for the current day.
    await update(Date.now());
    const board = await read("", a.headers);
    expect(board.top.map((row: any) => [row.rank, row.score])).toEqual([[1, 200], [2, 100], [2, 100]]);
    expect(board.top[0].name).toBe("Binh");
    expect(board.top.every((row: any) => row.name.length <= 20)).toBe(true);
    expect(board.you).toMatchObject({ score: 100, rank: 2 });
    expect(board.nextUpdateAt - board.updatedAt).toBe(DAY);

    // A new score stays hidden when the hourly job runs again on the same day.
    await send(a, { score: 300, name: "An" });
    await update(Date.now());
    expect((await read("", a.headers)).you.score).toBe(100);

    // The update at the moment the season ends holds its final standings.
    await update(board.season.endsAt);
    expect((await read("", a.headers)).you).toMatchObject({ score: 300, rank: 1 });
    const other = await (await call("/games/demo/leaderboards/season")).json<any>();
    expect(other.top).toEqual([]);
  });

  it("refuses bad scores, unknown boards and unknown games", async () => {
    const player = await newPlayer();
    for (const score of [-1, 1.5, "9", null, 1_000_001]) expect((await send(player, { score })).status).toBe(400);
    expect((await call("/games/demo/leaderboards/constructor")).status).toBe(404);
    expect((await call("/games/constructor/boss")).status).toBe(404);
  });
});

describe("hour boss", () => {
  const boss: BossConfig = { spawnHoursUtc: [0], minutes: 10, health: 1000, maxDamagePerHit: 100, minMsBetweenHits: 0 };

  function arena(change: Partial<BossConfig> = {}, endsIn = 600_000) {
    const now = Date.now();
    const stub = env.BOSS_FIGHT.getByName(crypto.randomUUID());
    const join = async (id: string) => {
      const response = await stub.fetch("https://fight/", {
        headers: {
          Upgrade: "websocket",
          "X-Fight": JSON.stringify({ id: "f", startsAt: now - 1000, endsAt: now + endsIn }),
          "X-Boss": JSON.stringify({ ...boss, ...change }),
          "X-Player": id,
          "X-Name": id,
        },
      });
      return { response, player: response.webSocket ? listen(response.webSocket) : undefined! };
    };
    return { stub, join };
  }

  function listen(socket: WebSocket) {
    const seen: any[] = [];
    let closed = false;
    socket.addEventListener("message", (event) => {
      seen.push(JSON.parse(event.data as string));
    });
    socket.addEventListener("close", () => {
      closed = true;
    });
    socket.accept();
    return {
      seen,
      isClosed: () => closed,
      hit: (damage: unknown) => socket.send(JSON.stringify({ type: "hit", damage })),
      raw: (text: string) => socket.send(text),
      until: (type: string, count = 1) =>
        expect.poll(() => seen.filter((m) => m.type === type).length, { timeout: 5000 }).toBeGreaterThanOrEqual(count),
    };
  }

  it("lets 200 players beat one boss together and never counts more damage than its health", async () => {
    const { stub, join } = arena({ health: 15_000 });
    const players = await Promise.all(Array.from({ length: 200 }, async (_, i) => (await join(`p${i}`)).player));
    for (const player of players) player.hit(100); // 20,000 in total, against 15,000 health
    await Promise.all(players.map((player) => player.until("end")));

    expect(players[0].seen.at(-1)).toMatchObject({ type: "end", health: 0, defeated: true });
    const results = await Promise.all(players.map((_, i) => stub.result(`p${i}`)));
    const total = results.reduce((sum, result) => sum + (result.status === "finished" ? result.damage : 0), 0);
    expect(total).toBe(15_000);
    expect((await join("late")).response.status).toBe(409);
  });

  it("cuts down big hits and ignores fast hits and nonsense", async () => {
    const { join } = arena({ minMsBetweenHits: 60_000 });
    const { player } = await join("a");
    for (const text of ["", "null", "[]", '{"type":"hit"}', "x".repeat(500)]) player.raw(text);
    player.hit(-5);
    player.hit(1e300);
    player.hit(99_999);
    player.hit(100);
    await player.until("update");
    expect(player.seen.filter((m) => m.type === "hit")).toEqual([{ type: "hit", damage: 100, yourDamage: 100 }]);
    expect(player.seen.at(-1)).toMatchObject({ health: 900, players: 1 });
  });

  it("keeps damage when the server sleeps in the middle of a fight", async () => {
    const { stub, join } = arena();
    const { player } = await join("a");
    player.hit(70);
    await player.until("update");
    await evictDurableObject(stub);
    player.hit(30);
    await player.until("hit", 2);
    expect(player.seen.filter((m) => m.type === "hit").at(-1)).toEqual({ type: "hit", damage: 30, yourDamage: 100 });
  });

  it("closes the first connection when the same player joins again, and keeps the damage", async () => {
    const { join } = arena();
    const first = (await join("a")).player;
    first.hit(40);
    await first.until("hit");
    const second = (await join("a")).player;
    await second.until("joined");
    expect(second.seen[0]).toMatchObject({ yourDamage: 40, health: 960 });
    await expect.poll(first.isClosed).toBe(true);
  });

  it("ends on time even if the boss survives, ranks players, and later deletes the fight", async () => {
    const { stub, join } = arena({}, 1500);
    const [a, b] = [(await join("a")).player, (await join("b")).player];
    a.hit(10);
    b.hit(20);
    await Promise.all([a.until("hit"), b.until("hit")]);
    expect(await stub.result("a")).toEqual({ status: "running" });
    await a.until("end");
    expect(a.seen.at(-1)).toMatchObject({ defeated: false, health: 970 });
    expect(await stub.result("a")).toEqual({ status: "finished", defeated: false, players: 2, damage: 10, rank: 2 });
    expect(await stub.result("nobody")).toMatchObject({ damage: 0, rank: null });

    await runDurableObjectAlarm(stub);
    expect(await stub.result("a")).toEqual({ status: "unknown" });
    expect(await runInDurableObject(stub, (_, state) => state.storage.getAlarm())).toBeNull();
  });

  it("works through the public address", async () => {
    const player = await newPlayer();
    const info = await (await call("/games/demo/boss")).json<any>();
    expect(info.isOn).toBe(true);
    expect((await call("/games/demo/boss/join", { headers: player.headers })).status).toBe(426);
    expect((await call("/games/demo/boss/join", { headers: { Upgrade: "websocket" } })).status).toBe(401);
    const joined = await call(`/games/demo/boss/join?name=${encodeURIComponent("Bình")}`, { headers: { ...player.headers, Upgrade: "websocket" } });
    expect(joined.status).toBe(101);
    const socket = listen(joined.webSocket!);
    socket.hit(5);
    await socket.until("hit");
    const result = await call(`/games/demo/boss/fights/${info.fight.id}/result`, { headers: player.headers });
    expect(await result.json()).toEqual({ status: "running" });
  });
});
