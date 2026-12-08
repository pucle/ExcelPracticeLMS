-- 003_profiles_and_reports.up.sql
-- Persistent student avatar customization, cumulative points, and unlocked cosmetics.

CREATE TABLE IF NOT EXISTS student_profiles (
    student_key TEXT PRIMARY KEY,
    display_name TEXT NOT NULL DEFAULT '',
    total_points INTEGER NOT NULL DEFAULT 0,
    matches_played INTEGER NOT NULL DEFAULT 0,
    wins INTEGER NOT NULL DEFAULT 0,
    best_streak INTEGER NOT NULL DEFAULT 0,
    avatar_json TEXT NOT NULL DEFAULT '{}',
    unlocked_json TEXT NOT NULL DEFAULT '[]',
    updated_at TEXT NOT NULL
);
