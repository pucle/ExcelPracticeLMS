-- 007_mos_platform_core.up.sql
-- Phase 1: Multi-subject MOS (MO-210 Excel, MO-110 Word, MO-310 PowerPoint)
-- Core structured tables + pre-aggregated analytics rollups + community foundation.
-- Compatible with both SQLite (dev/test) and PostgreSQL/Neon (prod).

CREATE TABLE IF NOT EXISTS mos_objectives (
    id TEXT PRIMARY KEY,
    app TEXT NOT NULL,                     -- excel | word | powerpoint
    exam_code TEXT NOT NULL,               -- MO-210 | MO-110 | MO-310
    domain_code TEXT NOT NULL,             -- e.g. D1, D2
    domain_title TEXT NOT NULL,
    objective_code TEXT NOT NULL,          -- e.g. 1.1.1
    title_vi TEXT NOT NULL,
    title_en TEXT NOT NULL DEFAULT '',
    weight REAL NOT NULL DEFAULT 1.0
);

CREATE TABLE IF NOT EXISTS attempts (
    id TEXT PRIMARY KEY,
    user_id TEXT NOT NULL,
    app TEXT NOT NULL DEFAULT 'excel',     -- excel | word | powerpoint
    exam_id TEXT NOT NULL,
    exam_title TEXT NOT NULL DEFAULT '',
    assignment_id TEXT NOT NULL DEFAULT '',
    class_id TEXT NOT NULL DEFAULT '',
    mode TEXT NOT NULL DEFAULT 'training', -- training | testing | assignment | live
    status TEXT NOT NULL DEFAULT 'in_progress', -- in_progress | paused | submitted
    current_project_idx INTEGER NOT NULL DEFAULT 0,
    current_task_idx INTEGER NOT NULL DEFAULT 0,
    score_1000 INTEGER NOT NULL DEFAULT 0,
    pass_threshold INTEGER NOT NULL DEFAULT 700,
    passed INTEGER NOT NULL DEFAULT 0,
    earned_points REAL NOT NULL DEFAULT 0,
    max_points REAL NOT NULL DEFAULT 0,
    elapsed_seconds REAL NOT NULL DEFAULT 0,
    state_json TEXT NOT NULL DEFAULT '{}',
    snapshot_key TEXT NOT NULL DEFAULT '',       -- B2 private key: {app}/submissions/{YYYY-MM}/{id}.{ext}
    checks_archive_key TEXT NOT NULL DEFAULT '', -- B2 private key: {app}/archives/{YYYY-MM}/{id}.checks.jsonl.gz
    started_at TEXT NOT NULL,
    updated_at TEXT NOT NULL,
    submitted_at TEXT NOT NULL DEFAULT ''
);

CREATE TABLE IF NOT EXISTS task_results (
    id TEXT PRIMARY KEY,
    attempt_id TEXT NOT NULL,
    user_id TEXT NOT NULL,
    app TEXT NOT NULL DEFAULT 'excel',
    exam_id TEXT NOT NULL DEFAULT '',
    project_id TEXT NOT NULL DEFAULT '',
    task_id TEXT NOT NULL,
    objective_id TEXT NOT NULL DEFAULT '',
    passed INTEGER NOT NULL DEFAULT 0,
    earned_points REAL NOT NULL DEFAULT 0,
    max_points REAL NOT NULL DEFAULT 0,
    checks_passed INTEGER NOT NULL DEFAULT 0,
    checks_total INTEGER NOT NULL DEFAULT 1,
    active_seconds REAL NOT NULL DEFAULT 0,
    submit_count INTEGER NOT NULL DEFAULT 1,
    used_hint INTEGER NOT NULL DEFAULT 0,
    flagged INTEGER NOT NULL DEFAULT 0,
    created_at TEXT NOT NULL
);

-- Pre-aggregated rollups so dashboards load < 2s for 1,000+ students without scanning raw check logs
CREATE TABLE IF NOT EXISTS user_objective_mastery (
    user_id TEXT NOT NULL,
    app TEXT NOT NULL,
    objective_id TEXT NOT NULL,
    task_count INTEGER NOT NULL DEFAULT 0,
    passed_count INTEGER NOT NULL DEFAULT 0,
    total_earned REAL NOT NULL DEFAULT 0,
    total_max REAL NOT NULL DEFAULT 0,
    weighted_mastery REAL NOT NULL DEFAULT 0, -- recency-weighted 0..100
    avg_seconds REAL NOT NULL DEFAULT 0,
    last_practiced_at TEXT NOT NULL DEFAULT '',
    PRIMARY KEY (user_id, app, objective_id)
);

CREATE TABLE IF NOT EXISTS class_objective_stats (
    class_id TEXT NOT NULL,
    app TEXT NOT NULL,
    objective_id TEXT NOT NULL,
    student_count INTEGER NOT NULL DEFAULT 0,
    pass_count INTEGER NOT NULL DEFAULT 0,
    avg_mastery REAL NOT NULL DEFAULT 0,
    updated_at TEXT NOT NULL,
    PRIMARY KEY (class_id, app, objective_id)
);

CREATE TABLE IF NOT EXISTS exam_stats (
    exam_id TEXT PRIMARY KEY,
    app TEXT NOT NULL DEFAULT 'excel',
    attempt_count INTEGER NOT NULL DEFAULT 0,
    pass_count INTEGER NOT NULL DEFAULT 0,
    avg_score_1000 REAL NOT NULL DEFAULT 0,
    avg_seconds REAL NOT NULL DEFAULT 0,
    updated_at TEXT NOT NULL
);

-- Community foundation (Phase 8)
CREATE TABLE IF NOT EXISTS community_reviews (
    id TEXT PRIMARY KEY,
    exam_id TEXT NOT NULL,
    user_id TEXT NOT NULL,
    rating INTEGER NOT NULL,
    comment TEXT NOT NULL DEFAULT '',
    created_at TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS community_reports (
    id TEXT PRIMARY KEY,
    target_type TEXT NOT NULL, -- exam | comment | user
    target_id TEXT NOT NULL,
    reporter_id TEXT NOT NULL,
    reason TEXT NOT NULL,
    status TEXT NOT NULL DEFAULT 'open', -- open | resolved | dismissed
    created_at TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS idx_mos_objectives_app ON mos_objectives(app, domain_code);
CREATE INDEX IF NOT EXISTS idx_attempts_user_app ON attempts(user_id, app, submitted_at);
CREATE INDEX IF NOT EXISTS idx_attempts_class_app ON attempts(class_id, app, submitted_at);
CREATE INDEX IF NOT EXISTS idx_attempts_exam ON attempts(exam_id, status);
CREATE INDEX IF NOT EXISTS idx_task_results_attempt ON task_results(attempt_id);
CREATE INDEX IF NOT EXISTS idx_task_results_user_obj ON task_results(user_id, app, objective_id, created_at);
CREATE INDEX IF NOT EXISTS idx_task_results_created ON task_results(created_at);
CREATE INDEX IF NOT EXISTS idx_mastery_user_app ON user_objective_mastery(user_id, app);
CREATE INDEX IF NOT EXISTS idx_class_obj_stats ON class_objective_stats(class_id, app);
CREATE INDEX IF NOT EXISTS idx_community_reviews_exam ON community_reviews(exam_id, created_at);
CREATE INDEX IF NOT EXISTS idx_community_reports_status ON community_reports(status, created_at);
