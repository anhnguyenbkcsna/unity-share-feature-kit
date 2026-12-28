import { describe, expect, it } from "vitest";
import { games, type BossConfig } from "../src/games";
import { currentOrNextFight, lastUpdateAt, pastFight, seasonAt } from "../src/schedule";

const at = (text: string) => Date.parse(text);
const boss: BossConfig = { spawnHoursUtc: [5, 12, 23], minutes: 90, health: 1, maxDamagePerHit: 1, minMsBetweenHits: 1 };

describe("seasons", () => {
  const vietnam = games.demo;
  it("starts the week on Monday at midnight in Vietnam", () => {
    const before = seasonAt(vietnam, { every: "week" }, at("2026-12-27T16:59:59.999Z"));
    const after = seasonAt(vietnam, { every: "week" }, at("2026-12-27T17:00:00Z"));
    expect(before.id).toBe("2026-12-21");
    expect(after).toEqual({ id: "2026-12-28", startsAt: at("2026-12-27T17:00:00Z"), endsAt: at("2027-01-03T17:00:00Z") });
    expect(before.endsAt).toBe(after.startsAt);
  });
  it("starts a three month season on the first of the month", () => {
    const season = seasonAt(vietnam, { every: "months", count: 3 }, at("2026-12-31T17:00:00Z"));
    expect(season).toEqual({ id: "2027-01-01", startsAt: at("2026-12-31T17:00:00Z"), endsAt: at("2027-03-31T17:00:00Z") });
  });
  it("works for a reset hour in the morning", () => {
    const game = { ...vietnam, resetHourUtc: 5 };
    expect(seasonAt(game, { every: "week" }, at("2026-12-28T04:59:00Z")).id).toBe("2026-12-21");
    expect(seasonAt(game, { every: "week" }, at("2026-12-28T05:00:00Z")).id).toBe("2026-12-28");
  });
});

describe("boss times", () => {
  it("finds the fight that is on, the next one, and one that runs past midnight", () => {
    expect(currentOrNextFight(boss, at("2026-12-28T05:00:00Z"))?.id).toBe("2026-12-28T05");
    expect(currentOrNextFight(boss, at("2026-12-28T06:30:00Z"))?.id).toBe("2026-12-28T12");
    expect(currentOrNextFight(boss, at("2026-12-29T00:10:00Z"))?.id).toBe("2026-12-28T23");
    expect(currentOrNextFight(boss, at("2026-12-29T00:30:00Z"))?.id).toBe("2026-12-29T05");
  });
  it("runs only between the event's first and last moment", () => {
    const event = { ...boss, from: "2027-01-15T06:00:00Z", until: "2027-01-17T12:00:00Z" };
    expect(currentOrNextFight(event, at("2026-12-28T05:00:00Z"))?.id).toBe("2027-01-15T12");
    expect(currentOrNextFight(event, at("2027-01-17T05:10:00Z"))?.id).toBe("2027-01-17T05");
    expect(currentOrNextFight(event, at("2027-01-17T07:00:00Z"))).toBeUndefined();
  });
  it("finds the last daily update", () => {
    expect(lastUpdateAt(17, at("2026-12-28T16:59:59Z"))).toBe(at("2026-12-27T17:00:00Z"));
    expect(lastUpdateAt(17, at("2026-12-28T17:00:00Z"))).toBe(at("2026-12-28T17:00:00Z"));
  });
  it("accepts only real fights from the last week", () => {
    const now = at("2026-12-28T13:00:00Z");
    expect(pastFight(boss, "2026-12-28T12", now)).toBeDefined();
    for (const id of ["2026-12-28T13", "2026-12-28T23", "2026-12-01T12", "2026-02-31T12", "x"]) expect(pastFight(boss, id, now)).toBeUndefined();
  });
});
