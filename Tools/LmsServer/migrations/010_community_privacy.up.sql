-- Phase 8: Community Hub, Q&A discussions, opt-in public profiles & privacy controls

CREATE TABLE IF NOT EXISTS community_profiles (
    user_id TEXT PRIMARY KEY,
    is_public INTEGER NOT NULL DEFAULT 0,
    anonymous_leaderboard INTEGER NOT NULL DEFAULT 0,
    bio TEXT NOT NULL DEFAULT '',
    target_exams_json TEXT NOT NULL DEFAULT '["MO-210"]',
    updated_at TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS community_exam_meta (
    exam_id TEXT PRIMARY KEY,
    owner_id TEXT NOT NULL,
    app TEXT NOT NULL DEFAULT 'excel',
    title TEXT NOT NULL,
    description TEXT NOT NULL DEFAULT '',
    objective_tags_json TEXT NOT NULL DEFAULT '[]',
    is_public INTEGER NOT NULL DEFAULT 0,
    updated_at TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS community_comments (
    id TEXT PRIMARY KEY,
    exam_id TEXT NOT NULL,
    user_id TEXT NOT NULL,
    parent_id TEXT NOT NULL DEFAULT '',
    body TEXT NOT NULL,
    is_hidden INTEGER NOT NULL DEFAULT 0,
    created_at TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS idx_comm_exam_public ON community_exam_meta(is_public, app, updated_at);
CREATE INDEX IF NOT EXISTS idx_comm_comments_exam ON community_comments(exam_id, is_hidden, created_at);
