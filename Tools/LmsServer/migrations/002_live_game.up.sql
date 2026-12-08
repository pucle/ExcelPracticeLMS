-- 002_live_game.up.sql
-- Live Game (Thi đấu) tables: rooms, room_players, room_answers.

CREATE TABLE IF NOT EXISTS rooms (
    id TEXT PRIMARY KEY,
    pin TEXT NOT NULL,
    host_id TEXT NOT NULL,
    exam_set_id TEXT NOT NULL,
    title TEXT NOT NULL,
    mode TEXT NOT NULL DEFAULT 'classic',
    status TEXT NOT NULL DEFAULT 'lobby',
    official_mode INTEGER NOT NULL DEFAULT 0,
    allow_late_join INTEGER NOT NULL DEFAULT 1,
    settings_json TEXT NOT NULL DEFAULT '{}',
    questions_json TEXT NOT NULL DEFAULT '[]',
    current_index INTEGER NOT NULL DEFAULT -1,
    question_started_at TEXT NOT NULL DEFAULT '',
    question_ends_at TEXT NOT NULL DEFAULT '',
    workbook_key TEXT NOT NULL DEFAULT '',
    created_at TEXT NOT NULL,
    started_at TEXT NOT NULL DEFAULT '',
    ended_at TEXT NOT NULL DEFAULT ''
);

CREATE TABLE IF NOT EXISTS room_players (
    id TEXT PRIMARY KEY,
    room_id TEXT NOT NULL,
    nickname TEXT NOT NULL,
    avatar_json TEXT NOT NULL DEFAULT '{}',
    student_name TEXT NOT NULL DEFAULT '',
    student_code TEXT NOT NULL DEFAULT '',
    team_id TEXT NOT NULL DEFAULT '',
    score INTEGER NOT NULL DEFAULT 0,
    streak INTEGER NOT NULL DEFAULT 0,
    max_streak INTEGER NOT NULL DEFAULT 0,
    correct_count INTEGER NOT NULL DEFAULT 0,
    total_time_ms INTEGER NOT NULL DEFAULT 0,
    eliminated INTEGER NOT NULL DEFAULT 0,
    position INTEGER NOT NULL DEFAULT 0,
    joined_at TEXT NOT NULL,
    last_seen_at TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS room_answers (
    id TEXT PRIMARY KEY,
    room_id TEXT NOT NULL,
    player_id TEXT NOT NULL,
    question_index INTEGER NOT NULL,
    question_id TEXT NOT NULL,
    answer_json TEXT NOT NULL DEFAULT '{}',
    is_correct INTEGER NOT NULL DEFAULT 0,
    criteria_passed INTEGER NOT NULL DEFAULT 0,
    criteria_total INTEGER NOT NULL DEFAULT 1,
    points_awarded INTEGER NOT NULL DEFAULT 0,
    streak_bonus INTEGER NOT NULL DEFAULT 0,
    response_ms INTEGER NOT NULL DEFAULT 0,
    submitted_at TEXT NOT NULL,
    UNIQUE (room_id, player_id, question_index)
);

CREATE INDEX IF NOT EXISTS idx_rooms_pin ON rooms(pin);
CREATE INDEX IF NOT EXISTS idx_rooms_host ON rooms(host_id);
CREATE INDEX IF NOT EXISTS idx_room_players_room ON room_players(room_id);
CREATE INDEX IF NOT EXISTS idx_room_answers_room_q ON room_answers(room_id, question_index);
