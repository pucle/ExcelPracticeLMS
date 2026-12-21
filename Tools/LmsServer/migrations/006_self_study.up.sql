CREATE TABLE IF NOT EXISTS self_attempts (
    id TEXT PRIMARY KEY,
    user_id TEXT NOT NULL,
    exam_set_id TEXT NOT NULL,
    exam_title TEXT NOT NULL DEFAULT '',
    mode TEXT NOT NULL DEFAULT 'practice',
    status TEXT NOT NULL DEFAULT 'in_progress',
    question_ids_json TEXT NOT NULL DEFAULT '[]',
    answers_json TEXT NOT NULL DEFAULT '{}',
    results_json TEXT NOT NULL DEFAULT '[]',
    score INTEGER NOT NULL DEFAULT 0,
    max_score INTEGER NOT NULL DEFAULT 0,
    correct_count INTEGER NOT NULL DEFAULT 0,
    total_count INTEGER NOT NULL DEFAULT 0,
    time_limit_sec INTEGER NOT NULL DEFAULT 1800,
    started_at TEXT NOT NULL,
    submitted_at TEXT NOT NULL DEFAULT ''
);

CREATE INDEX IF NOT EXISTS idx_self_attempts_user ON self_attempts(user_id);
CREATE INDEX IF NOT EXISTS idx_self_attempts_set ON self_attempts(exam_set_id);
