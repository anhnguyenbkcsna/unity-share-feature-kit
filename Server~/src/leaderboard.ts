import type { BoardConfig, GameConfig } from "./games";
import { lastUpdateAt, seasonAt } from "./schedule";

/** How many players get a rank. The rest see that they are below it. */
const RANKED = 1000;
const TOP = 100;

export interface BoardKey {
  game: string;
  board: string;
  season: string;
}

interface Row {
  playerId: string;
  name: string;
  score: number;
}

export interface Standing extends Row {
  rank: number;
}

/** Keeps the player's best score of the season and returns it. Other players see it after the next daily update. */
export async function submitScore(db: D1Database, key: BoardKey, playerId: string, name: string, score: number): Promise<number> {
  const [, best] = await db.batch<{ score: number }>([
    db
      .prepare(
        `INSERT INTO scores (game, board, season, player_id, name, score) VALUES (?1, ?2, ?3, ?4, ?5, ?6)
         ON CONFLICT DO UPDATE SET score = excluded.score, name = excluded.name WHERE excluded.score > scores.score`,
      )
      .bind(key.game, key.board, key.season, playerId, name, score),
    db
      .prepare("SELECT score FROM scores WHERE game = ?1 AND board = ?2 AND season = ?3 AND player_id = ?4")
      .bind(key.game, key.board, key.season, playerId),
  ]);
  return best.results[0].score;
}

/** The standings from the last daily update. Reads one row, however many players there are. */
export async function published(db: D1Database, key: BoardKey, playerId: string | undefined) {
  const row = await db
    .prepare("SELECT published_at AS publishedAt, standings FROM published_boards WHERE game = ?1 AND board = ?2 AND season = ?3")
    .bind(key.game, key.board, key.season)
    .first<{ publishedAt: number; standings: string }>();
  if (!row) return { updatedAt: null, top: [], you: null };
  const standings = JSON.parse(row.standings) as Standing[];
  return { updatedAt: row.publishedAt, top: standings.slice(0, TOP), you: standings.find((s) => s.playerId === playerId) ?? null };
}

/** Rebuilds the board if its daily update is due. Safe to call again: it does nothing until the next day. */
export async function publishIfDue(db: D1Database, gameId: string, game: GameConfig, board: string, config: BoardConfig, now: number): Promise<boolean> {
  const due = lastUpdateAt(config.updateHourUtc, now);
  const current = seasonAt(game, config.season, now);
  const seasons = [current.id];
  // A season that has ended since the update before this one still needs its final standings.
  if (current.startsAt > due - 86_400_000) seasons.push(seasonAt(game, config.season, current.startsAt - 1).id);

  let changed = false;
  for (const season of seasons) {
    const last = await db
      .prepare("SELECT published_at FROM published_boards WHERE game = ?1 AND board = ?2 AND season = ?3")
      .bind(gameId, board, season)
      .first<number>("published_at");
    if (last !== null && last >= due) continue;

    const { results } = await db
      .prepare(
        `SELECT player_id AS playerId, name, score FROM scores WHERE game = ?1 AND board = ?2 AND season = ?3 ORDER BY score DESC LIMIT ${RANKED}`,
      )
      .bind(gameId, board, season)
      .all<Row>();
    await db
      .prepare("INSERT OR REPLACE INTO published_boards (game, board, season, published_at, standings) VALUES (?1, ?2, ?3, ?4, ?5)")
      .bind(gameId, board, season, due, JSON.stringify(rank(results)))
      .run();
    changed = true;
  }
  return changed;
}

/** Equal scores share a rank. */
function rank(rows: Row[]): Standing[] {
  let place = 0;
  return rows.map((row, index) => {
    if (index === 0 || row.score !== rows[index - 1].score) place = index + 1;
    return { rank: place, ...row };
  });
}
