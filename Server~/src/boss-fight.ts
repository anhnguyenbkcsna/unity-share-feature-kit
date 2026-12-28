import { DurableObject } from "cloudflare:workers";
import type { BossConfig } from "./games";
import { RESULT_DAYS, type FightTime } from "./schedule";

const SAVE_EVERY_MS = 15_000;
const UPDATE_EVERY_MS = 1_000;

interface Fight extends FightTime {
  health: number;
  maxDamagePerHit: number;
  minMsBetweenHits: number;
  finished: boolean;
}

interface Fighter {
  id: string;
  name: string;
  damage: number;
  lastHitAt: number;
}

export type FightResult =
  | { status: "unknown" }
  | { status: "running" }
  | { status: "finished"; defeated: boolean; players: number; damage: number; rank: number | null };

/** One boss fight. Every player in it is connected to this one object, so all of them see the same health. */
export class BossFight extends DurableObject<Env> {
  private fight: Fight | undefined;
  private readonly fighters = new Map<string, Fighter>();
  private readonly unsaved = new Set<string>();
  private damageDone = 0;
  private lastUpdateAt = 0;
  private updateTimer: ReturnType<typeof setTimeout> | undefined;

  constructor(ctx: DurableObjectState, env: Env) {
    super(ctx, env);
    ctx.blockConcurrencyWhile(async () => this.restore());
  }

  /** Called by the Worker, which has already checked the player and the time. */
  async fetch(request: Request): Promise<Response> {
    const time: FightTime = JSON.parse(request.headers.get("X-Fight")!);
    const boss: BossConfig = JSON.parse(request.headers.get("X-Boss")!);
    const id = request.headers.get("X-Player")!;
    const name = decodeURIComponent(request.headers.get("X-Name")!);

    this.fight ??= await this.start(time, boss);
    if (this.fight.finished) return Response.json({ error: "fight_over" }, { status: 409 });

    // One connection for each player, so a second one can't double the damage.
    for (const old of this.ctx.getWebSockets(id)) old.close(4000, "Connected from somewhere else");

    let fighter = this.fighters.get(id);
    if (!fighter) {
      fighter = { id, name, damage: 0, lastHitAt: 0 };
      this.fighters.set(id, fighter);
    }
    fighter.name = name;

    const { 0: client, 1: server } = new WebSocketPair();
    this.ctx.acceptWebSocket(server, [id]);
    server.serializeAttachment(fighter);
    if (this.ctx.getWebSockets().length === 1) await this.setNextAlarm();
    server.send(JSON.stringify({ type: "joined", ...this.status(), maxHealth: this.fight.health, endsAt: this.fight.endsAt, yourDamage: fighter.damage }));
    return new Response(null, { status: 101, webSocket: client });
  }

  async webSocketMessage(socket: WebSocket, message: string | ArrayBuffer): Promise<void> {
    const now = Date.now();
    const fight = this.fight;
    if (!fight || fight.finished) return;
    if (now >= fight.endsAt) return this.finish();

    const asked = readHit(message);
    const attached = socket.deserializeAttachment() as Fighter | null;
    const fighter = attached && this.fighters.get(attached.id);
    if (asked === undefined || !fighter || now - fighter.lastHitAt < fight.minMsBetweenHits) return;

    const damage = Math.min(asked, fight.maxDamagePerHit, fight.health - this.damageDone);
    fighter.lastHitAt = now;
    fighter.damage += damage;
    this.damageDone += damage;
    this.unsaved.add(fighter.id);
    // Kept with the connection too, so nothing is lost if this object sleeps before the next save.
    socket.serializeAttachment(fighter);
    socket.send(JSON.stringify({ type: "hit", damage, yourDamage: fighter.damage }));

    if (this.damageDone >= fight.health) return this.finish();
    this.sendUpdateSoon(now);
  }

  async webSocketClose(socket: WebSocket): Promise<void> {
    const attached = socket.deserializeAttachment() as Fighter | null;
    if (attached && this.unsaved.has(attached.id)) this.save([attached.id]);
  }

  async alarm(): Promise<void> {
    if (!this.fight) return;
    if (this.fight.finished) {
      await this.ctx.storage.deleteAll();
      this.fight = undefined;
      this.fighters.clear();
      return;
    }
    if (Date.now() >= this.fight.endsAt) return this.finish();
    this.save([...this.unsaved]);
    await this.setNextAlarm();
  }

  async result(playerId: string): Promise<FightResult> {
    if (!this.fight) return { status: "unknown" };
    if (!this.fight.finished && Date.now() >= this.fight.endsAt) await this.finish();
    if (!this.fight.finished) return { status: "running" };

    const damage = this.fighters.get(playerId)?.damage ?? 0;
    let rank = 1;
    let players = 0;
    for (const fighter of this.fighters.values()) {
      if (fighter.damage > 0) players++;
      if (fighter.damage > damage) rank++;
    }
    return { status: "finished", defeated: this.damageDone >= this.fight.health, players, damage, rank: damage > 0 ? rank : null };
  }

  private async start(time: FightTime, boss: BossConfig): Promise<Fight> {
    // The settings are kept with the fight, so a deploy in the middle doesn't change its rules.
    const fight: Fight = {
      ...time,
      health: boss.health,
      maxDamagePerHit: boss.maxDamagePerHit,
      minMsBetweenHits: boss.minMsBetweenHits,
      finished: false,
    };
    this.fight = fight;
    this.ctx.storage.sql.exec("CREATE TABLE IF NOT EXISTS fighters (id TEXT PRIMARY KEY, name TEXT NOT NULL, damage INTEGER NOT NULL) WITHOUT ROWID");
    this.ctx.storage.kv.put("fight", fight);
    await this.setNextAlarm();
    return fight;
  }

  private restore(): void {
    this.fight = this.ctx.storage.kv.get<Fight>("fight");
    if (!this.fight) return;
    for (const row of this.ctx.storage.sql.exec<{ id: string; name: string; damage: number }>("SELECT id, name, damage FROM fighters"))
      this.fighters.set(row.id, { ...row, lastHitAt: 0 });
    for (const socket of this.ctx.getWebSockets()) {
      const attached = socket.deserializeAttachment() as Fighter | null;
      if (!attached) continue;
      const saved = this.fighters.get(attached.id);
      if (saved && saved.damage >= attached.damage) saved.lastHitAt = Math.max(saved.lastHitAt, attached.lastHitAt);
      else {
        this.fighters.set(attached.id, attached);
        if (attached.damage > 0) this.unsaved.add(attached.id);
      }
    }
    for (const fighter of this.fighters.values()) this.damageDone += fighter.damage;
  }

  private setNextAlarm(): Promise<void> {
    // With nobody connected there is nothing to save, so sleep until the end.
    const next = this.ctx.getWebSockets().length > 0 ? Date.now() + SAVE_EVERY_MS : Infinity;
    return this.ctx.storage.setAlarm(Math.min(next, this.fight!.endsAt));
  }

  private save(ids: string[]): void {
    for (const id of ids) {
      const fighter = this.fighters.get(id);
      if (fighter)
        this.ctx.storage.sql.exec(
          "INSERT INTO fighters (id, name, damage) VALUES (?, ?, ?) ON CONFLICT DO UPDATE SET name = excluded.name, damage = excluded.damage",
          fighter.id,
          fighter.name,
          fighter.damage,
        );
      this.unsaved.delete(id);
    }
  }

  private async finish(): Promise<void> {
    if (!this.fight || this.fight.finished) return;
    if (this.updateTimer !== undefined) clearTimeout(this.updateTimer);
    this.save([...this.unsaved]);
    this.fight.finished = true;
    this.ctx.storage.kv.put("fight", this.fight);
    const message = JSON.stringify({ type: "end", ...this.status(), defeated: this.damageDone >= this.fight.health });
    for (const socket of this.ctx.getWebSockets()) {
      trySend(socket, message);
      socket.close(1000, "Fight over");
    }
    await this.ctx.storage.setAlarm(this.fight.endsAt + RESULT_DAYS * 86_400_000);
  }

  private status() {
    return { health: this.fight!.health - this.damageDone, players: this.ctx.getWebSockets().length };
  }

  /** Tells everyone the boss's health at most once a second, however many hits arrive. */
  private sendUpdateSoon(now: number): void {
    if (this.updateTimer !== undefined) return;
    const wait = Math.max(0, this.lastUpdateAt + UPDATE_EVERY_MS - now);
    this.updateTimer = setTimeout(() => {
      this.updateTimer = undefined;
      this.lastUpdateAt = Date.now();
      if (!this.fight || this.fight.finished) return;
      const message = JSON.stringify({ type: "update", ...this.status() });
      for (const socket of this.ctx.getWebSockets()) trySend(socket, message);
    }, wait);
  }
}

/** Reads {"type":"hit","damage":12}. Returns undefined for anything else. */
function readHit(message: string | ArrayBuffer): number | undefined {
  if (typeof message !== "string" || message.length > 200) return undefined;
  try {
    const data = JSON.parse(message) as { type?: unknown; damage?: unknown } | null;
    return data?.type === "hit" && Number.isSafeInteger(data.damage) && (data.damage as number) > 0 ? (data.damage as number) : undefined;
  } catch {
    return undefined;
  }
}

function trySend(socket: WebSocket, message: string): void {
  try {
    socket.send(message);
  } catch {
    // The player has just left.
  }
}
