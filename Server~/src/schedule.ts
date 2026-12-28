import type { BossConfig, GameConfig, Season } from "./games";

const HOUR = 3_600_000;
const DAY = 24 * HOUR;
const FIRST_MONDAY = 4 * DAY; // Monday 5 January 1970

export const RESULT_DAYS = 7;

export interface SeasonInfo {
  id: string;
  startsAt: number;
  endsAt: number;
}

/** The season that holds this moment. Weeks start on Monday, in the time zone where resetHourUtc is midnight. */
export function seasonAt(game: GameConfig, season: Season, now: number): SeasonInfo {
  // Move the clock so that the reset hour becomes midnight. A late UTC hour is the next day's midnight further east.
  const shift = game.resetHourUtc >= 12 ? DAY - game.resetHourUtc * HOUR : -game.resetHourUtc * HOUR;
  const local = now + shift;
  let start: number;
  let end: number;

  if (season.every === "week") {
    start = Math.floor((local - FIRST_MONDAY) / (7 * DAY)) * 7 * DAY + FIRST_MONDAY;
    end = start + 7 * DAY;
  } else {
    const date = new Date(local);
    const month = date.getUTCFullYear() * 12 + date.getUTCMonth();
    const first = Math.floor(month / season.count) * season.count;
    start = monthStart(first);
    end = monthStart(first + season.count);
  }
  return { id: new Date(start).toISOString().slice(0, 10), startsAt: start - shift, endsAt: end - shift };
}

function monthStart(monthNumber: number): number {
  return Date.UTC(Math.floor(monthNumber / 12), monthNumber % 12);
}

export interface FightTime {
  id: string;
  startsAt: number;
  endsAt: number;
}

/** The last time that the clock showed this hour. */
export function lastUpdateAt(hourUtc: number, now: number): number {
  return Math.floor((now - hourUtc * HOUR) / DAY) * DAY + hourUtc * HOUR;
}

/** The fight that is on now, or the next one. Undefined when the event has no fight left. */
export function currentOrNextFight(boss: BossConfig, now: number): FightTime | undefined {
  // Before the event starts, look from its first day.
  const from = Math.max(now, boss.from ? readDate(boss.from) : now);
  const today = Math.floor(from / DAY) * DAY;
  let best: FightTime | undefined;
  // Yesterday counts too, because a fight can run past midnight.
  for (const day of [today - DAY, today, today + DAY]) {
    for (const hour of boss.spawnHoursUtc) {
      const fight = fightStartingAt(boss, day + hour * HOUR);
      if (fight.endsAt > now && isInEvent(boss, fight) && (!best || fight.startsAt < best.startsAt)) best = fight;
    }
  }
  return best;
}

function isInEvent(boss: BossConfig, fight: FightTime): boolean {
  return (!boss.from || fight.startsAt >= readDate(boss.from)) && (!boss.until || fight.startsAt < readDate(boss.until));
}

function readDate(text: string): number {
  const time = Date.parse(text);
  if (Number.isNaN(time)) throw new Error(`"${text}" is not a date.`);
  return time;
}

/** Finds a fight that has started and whose result is still kept. */
export function pastFight(boss: BossConfig, id: string, now: number): FightTime | undefined {
  if (!/^\d{4}-\d{2}-\d{2}T\d{2}$/.test(id)) return undefined;
  const startsAt = Date.parse(`${id}:00:00Z`);
  if (Number.isNaN(startsAt) || !boss.spawnHoursUtc.includes(new Date(startsAt).getUTCHours())) return undefined;
  const fight = fightStartingAt(boss, startsAt);
  return fight.id === id && startsAt <= now && fight.endsAt + RESULT_DAYS * DAY > now ? fight : undefined;
}

function fightStartingAt(boss: BossConfig, startsAt: number): FightTime {
  return { id: new Date(startsAt).toISOString().slice(0, 13), startsAt, endsAt: startsAt + boss.minutes * 60_000 };
}
