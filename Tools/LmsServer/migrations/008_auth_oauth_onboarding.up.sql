-- 008_auth_oauth_onboarding.up.sql
-- Phase 2: Google OAuth accounts, Neon backend sessions, role onboarding profiles, and account locking.

CREATE TABLE IF NOT EXISTS user_oauth_accounts (
    id TEXT PRIMARY KEY,
    user_id TEXT NOT NULL,
    provider TEXT NOT NULL,           -- 'google'
    provider_sub TEXT NOT NULL,       -- Google stable subject ID
    email TEXT NOT NULL DEFAULT '',
    avatar_url TEXT NOT NULL DEFAULT '',
    created_at TEXT NOT NULL,
    UNIQUE (provider, provider_sub)
);

CREATE TABLE IF NOT EXISTS user_sessions (
    id TEXT PRIMARY KEY,
    user_id TEXT NOT NULL,
    token_hash TEXT NOT NULL,
    user_agent TEXT NOT NULL DEFAULT '',
    expires_at TEXT NOT NULL,
    revoked_at TEXT NOT NULL DEFAULT '',
    created_at TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS user_profiles (
    user_id TEXT PRIMARY KEY,
    email TEXT NOT NULL DEFAULT '',
    organization TEXT NOT NULL DEFAULT '',
    teaching_subjects_json TEXT NOT NULL DEFAULT '[]', -- ['excel','word','powerpoint']
    target_exams_json TEXT NOT NULL DEFAULT '[]',      -- ['MO-210','MO-110','MO-310']
    target_exam_date TEXT NOT NULL DEFAULT '',
    self_level TEXT NOT NULL DEFAULT 'beginner',       -- beginner | intermediate | advanced
    onboarding_completed INTEGER NOT NULL DEFAULT 0,
    is_locked INTEGER NOT NULL DEFAULT 0,
    linked_student_codes_json TEXT NOT NULL DEFAULT '[]',
    updated_at TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS idx_oauth_user ON user_oauth_accounts(user_id);
CREATE INDEX IF NOT EXISTS idx_sessions_user ON user_sessions(user_id, revoked_at);
CREATE INDEX IF NOT EXISTS idx_profiles_locked ON user_profiles(is_locked);
