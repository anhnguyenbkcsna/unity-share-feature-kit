const TOP = 100;
/** Ranks are counted this far down, which keeps each request cheap on the free plan. */
const MAX_RANK = 1000;

export interface BoardKey {
  game: string;
  board: string;
  season: string;
}

export interface Standing {
  score: number;
  /** Null when the player is below the first 1000. */
  rank: number | null;
}

/** Keeps the player's best score of the season. */
export async function submitScore(db: D1Database, key: BoardKey, playerId: string, name: string, score: number): Promise<Standing> {
  await db
    .prepare(
      `INSERT INTO scores (game, board, season, player_id, name, score) VALUES (?1, ?2, ?3, ?4, ?5, ?6)
       ON CONFLICT DO UPDATE SET score = excluded.score, name = excluded.name WHERE excluded.score > scores.score`,
    )
    .bind(key.game, key.board, key.season, playerId, name, score)
    .run();
  return (await standing(db, key, playerId))!;
}

export async function standing(db: D1Database, key: BoardKey, playerId: string): Promise<Standing | null> {
  const score = await db
    .prepare("SELECT score FROM scores WHERE game = ?1 AND board = ?2 AND season = ?3 AND player_id = ?4")
    .bind(key.game, key.board, key.season, playerId)
    .first<number>("score");
  if (score === null) return null;

  const above = await db
    .prepare(
      `SELECT count(*) AS above FROM
       (SELECT 1 FROM scores WHERE game = ?1 AND board = ?2 AND season = ?3 AND score > ?4 LIMIT ${MAX_RANK})`,
    )
    .bind(key.game, key.board, key.season, score)
    .first<number>("above");
  return { score, rank: above! < MAX_RANK ? above! + 1 : null };
}

/** The best players. Equal scores share a rank. */
export async function top(db: D1Database, key: BoardKey) {
  const { results } = await db
    .prepare(`SELECT player_id AS playerId, name, score FROM scores WHERE game = ?1 AND board = ?2 AND season = ?3 ORDER BY score DESC LIMIT ${TOP}`)
    .bind(key.game, key.board, key.season)
    .all<{ playerId: string; name: string; score: number }>();
  let rank = 0;
  return results.map((row, index) => {
    if (index === 0 || row.score !== results[index - 1].score) rank = index + 1;
    return { rank, ...row };
  });
}
