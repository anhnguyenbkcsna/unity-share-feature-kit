CREATE TABLE scores (
  game TEXT NOT NULL,
  board TEXT NOT NULL,
  season TEXT NOT NULL,
  player_id TEXT NOT NULL,
  name TEXT NOT NULL,
  score INTEGER NOT NULL,
  PRIMARY KEY (game, board, season, player_id)
) WITHOUT ROWID;

CREATE INDEX scores_by_rank ON scores (game, board, season, score DESC);
