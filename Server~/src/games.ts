// Each game's online settings. Add a game here, then deploy.

export type Season = { every: "week" } | { every: "months"; count: number };

export interface BoardConfig {
  season: Season;
  /** Scores above this are refused. Set it just above what an honest player can reach. */
  maxScore: number;
}

export interface BossConfig {
  /** Hours of the day, in UTC, when the boss appears. */
  spawnHoursUtc: number[];
  minutes: number;
  health: number;
  /** Damage above this is cut down to it. */
  maxDamagePerHit: number;
  /** Hits that come faster than this are ignored. */
  minMsBetweenHits: number;
}

export interface GameConfig {
  /** Hour when days, weeks and months start, in UTC. 17 is midnight in Vietnam. */
  resetHourUtc: number;
  boards: Record<string, BoardConfig>;
  boss: BossConfig;
}

export const games: Record<string, GameConfig> = {
  // For trying things out: its boss is always there.
  demo: {
    resetHourUtc: 17,
    boards: {
      weekly: { season: { every: "week" }, maxScore: 1_000_000 },
      season: { season: { every: "months", count: 3 }, maxScore: 1_000_000_000 },
    },
    boss: {
      spawnHoursUtc: Array.from({ length: 24 }, (_, hour) => hour),
      minutes: 60,
      health: 100_000,
      maxDamagePerHit: 500,
      minMsBetweenHits: 1000,
    },
  },
};
