-- What players see. Rebuilt once a day, one row for each board and season.
CREATE TABLE published_boards (
  game TEXT NOT NULL,
  board TEXT NOT NULL,
  season TEXT NOT NULL,
  published_at INTEGER NOT NULL,
  standings TEXT NOT NULL,
  PRIMARY KEY (game, board, season)
) WITHOUT ROWID;
