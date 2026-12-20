using System.Collections.Generic;

namespace PddTest.Core.Storage
{
    /// <summary>
    /// Versioned schema migrations. Migration N moves the database from user_version N-1 to N.
    /// Never edit a released migration: add a new one.
    /// </summary>
    public static class Migrations
    {
        public static readonly IReadOnlyList<string> All = new[]
        {
            // 1: initial schema
            @"
CREATE TABLE settings (
  key   TEXT PRIMARY KEY,
  value TEXT NOT NULL
);
CREATE TABLE attempts (
  id            INTEGER PRIMARY KEY AUTOINCREMENT,
  mode          TEXT NOT NULL,
  status        TEXT NOT NULL DEFAULT 'active',  -- active | finished | abandoned
  started_at    TEXT NOT NULL,
  finished_at   TEXT,
  total         INTEGER NOT NULL DEFAULT 0,
  correct       INTEGER NOT NULL DEFAULT 0,
  percent       REAL,
  passed        INTEGER,
  duration_sec  REAL,
  state_json    TEXT
);
CREATE INDEX ix_attempts_mode_status ON attempts(mode, status);
CREATE TABLE answers (
  id           INTEGER PRIMARY KEY AUTOINCREMENT,
  attempt_id   INTEGER,
  mode         TEXT NOT NULL,
  question_id  TEXT NOT NULL,
  chosen       INTEGER NOT NULL,   -- index in the original data
  correct      INTEGER NOT NULL,
  answered_at  TEXT NOT NULL
);
CREATE INDEX ix_answers_question ON answers(question_id);
CREATE INDEX ix_answers_date ON answers(answered_at);
CREATE TABLE question_state (
  question_id  TEXT PRIMARY KEY,
  box          INTEGER NOT NULL DEFAULT 0,
  due          TEXT,
  errors       INTEGER NOT NULL DEFAULT 0,
  corrects     INTEGER NOT NULL DEFAULT 0,
  last_at      TEXT,
  last_correct INTEGER
);
CREATE TABLE favorites (
  question_id TEXT PRIMARY KEY,
  added_at    TEXT NOT NULL
);
CREATE TABLE notes (
  question_id TEXT PRIMARY KEY,
  text        TEXT NOT NULL,
  updated_at  TEXT NOT NULL
);
CREATE TABLE media (
  id            INTEGER PRIMARY KEY AUTOINCREMENT,
  sha256        TEXT NOT NULL UNIQUE,
  kind          TEXT NOT NULL,      -- image | video
  ext           TEXT NOT NULL,
  original_name TEXT NOT NULL,
  size          INTEGER NOT NULL,
  duration_ms   INTEGER,
  width         INTEGER,
  height        INTEGER,
  added_at      TEXT NOT NULL
);
CREATE TABLE question_media (
  question_id TEXT NOT NULL,
  media_id    INTEGER NOT NULL REFERENCES media(id) ON DELETE CASCADE,
  position    INTEGER NOT NULL,
  caption     TEXT NOT NULL DEFAULT '',
  PRIMARY KEY (question_id, media_id)
);
CREATE INDEX ix_question_media_media ON question_media(media_id);
",
            // 2: question editor (the source questions.json is never changed)
            @"
CREATE TABLE question_edits (
  question_id      TEXT PRIMARY KEY,
  kind             TEXT NOT NULL,            -- modified | own
  json             TEXT NOT NULL,            -- the question in the questions.json schema
  base_fingerprint TEXT NOT NULL DEFAULT '', -- source question when saved / when a conflict was resolved
  base_json        TEXT,                     -- that source question, for comparison
  created_at       TEXT NOT NULL,
  updated_at       TEXT NOT NULL
);
CREATE TABLE question_hidden (
  question_id TEXT PRIMARY KEY,
  hidden_at   TEXT NOT NULL
);
CREATE TABLE question_history (
  id          INTEGER PRIMARY KEY AUTOINCREMENT,
  question_id TEXT NOT NULL,
  saved_at    TEXT NOT NULL,                 -- date and time only, no user names
  action      TEXT NOT NULL,                 -- save | revert | delete | hide | show | import | conflict_keep | conflict_take
  json        TEXT                           -- the question after the action (null when deleted or reverted)
);
CREATE INDEX ix_question_history_q ON question_history(question_id, id);
",
            // 3: "Белгіні тап": answers and Leitner state of signs, kept apart from questions
            @"
CREATE TABLE sign_answers (
  id           INTEGER PRIMARY KEY AUTOINCREMENT,
  item_key     TEXT NOT NULL,          -- sign:3.24 | marking:1.1
  task         TEXT NOT NULL,          -- picture_to_name | name_to_picture
  chosen_key   TEXT NOT NULL,
  correct      INTEGER NOT NULL,
  answered_at  TEXT NOT NULL
);
CREATE INDEX ix_sign_answers_item ON sign_answers(item_key);
CREATE INDEX ix_sign_answers_date ON sign_answers(answered_at);
CREATE TABLE sign_state (
  item_key     TEXT PRIMARY KEY,
  box          INTEGER NOT NULL DEFAULT 0,
  due          TEXT,
  errors       INTEGER NOT NULL DEFAULT 0,
  corrects     INTEGER NOT NULL DEFAULT 0,
  last_at      TEXT,
  last_correct INTEGER
);
",
        };

        public static int LatestVersion => All.Count;
    }
}
