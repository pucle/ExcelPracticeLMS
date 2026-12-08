-- 001_lms_core.up.sql
-- Reversible schema migration for LMS roles, classes, question bank, exam sets, and exam reporting.

CREATE TABLE IF NOT EXISTS users (
    id TEXT PRIMARY KEY,
    username TEXT NOT NULL UNIQUE,
    password_hash TEXT NOT NULL,
    role TEXT NOT NULL,
    display_name TEXT NOT NULL,
    student_code TEXT NOT NULL DEFAULT '',
    avatar_json TEXT NOT NULL DEFAULT '{}',
    created_at TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS classes (
    id TEXT PRIMARY KEY,
    code TEXT NOT NULL UNIQUE,
    name TEXT NOT NULL,
    teacher_id TEXT NOT NULL,
    created_at TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS class_students (
    id TEXT PRIMARY KEY,
    class_id TEXT NOT NULL,
    student_code TEXT NOT NULL,
    full_name TEXT NOT NULL,
    email TEXT NOT NULL DEFAULT '',
    created_at TEXT NOT NULL,
    UNIQUE (class_id, student_code)
);

CREATE TABLE IF NOT EXISTS questions (
    id TEXT PRIMARY KEY,
    owner_id TEXT NOT NULL,
    title TEXT NOT NULL,
    q_type TEXT NOT NULL,
    topic_tag TEXT NOT NULL DEFAULT '',
    difficulty TEXT NOT NULL DEFAULT 'medium',
    points INTEGER NOT NULL DEFAULT 100,
    payload_json TEXT NOT NULL DEFAULT '{}',
    grader_spec_json TEXT NOT NULL DEFAULT '{}',
    template_key TEXT NOT NULL DEFAULT '',
    created_at TEXT NOT NULL,
    updated_at TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS exam_sets (
    id TEXT PRIMARY KEY,
    owner_id TEXT NOT NULL,
    title TEXT NOT NULL,
    description TEXT NOT NULL DEFAULT '',
    mode TEXT NOT NULL DEFAULT 'assignment',
    duration_minutes INTEGER NOT NULL DEFAULT 30,
    max_attempts INTEGER NOT NULL DEFAULT 1,
    scoring_policy TEXT NOT NULL DEFAULT 'highest',
    source_exam_id TEXT NOT NULL DEFAULT '',
    exam_json_key TEXT NOT NULL DEFAULT '',
    settings_json TEXT NOT NULL DEFAULT '{}',
    created_at TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS exam_set_items (
    id TEXT PRIMARY KEY,
    exam_set_id TEXT NOT NULL,
    question_id TEXT NOT NULL,
    order_index INTEGER NOT NULL DEFAULT 0,
    points_override INTEGER
);

CREATE TABLE IF NOT EXISTS assignment_configs (
    assignment_id TEXT PRIMARY KEY,
    owner_id TEXT NOT NULL,
    class_id TEXT NOT NULL DEFAULT '',
    scoring_policy TEXT NOT NULL DEFAULT 'highest',
    exam_mode TEXT NOT NULL DEFAULT 'assignment',
    duration_minutes INTEGER NOT NULL DEFAULT 30,
    settings_json TEXT NOT NULL DEFAULT '{}'
);

CREATE TABLE IF NOT EXISTS exam_sessions (
    id TEXT PRIMARY KEY,
    assignment_id TEXT NOT NULL DEFAULT '',
    exam_id TEXT NOT NULL,
    exam_title TEXT NOT NULL DEFAULT '',
    class_id TEXT NOT NULL DEFAULT '',
    student_code TEXT NOT NULL,
    student_name TEXT NOT NULL,
    class_name TEXT NOT NULL DEFAULT '',
    mode TEXT NOT NULL DEFAULT 'exam',
    status TEXT NOT NULL DEFAULT 'in_progress',
    started_at TEXT NOT NULL,
    due_at TEXT NOT NULL,
    submitted_at TEXT NOT NULL DEFAULT '',
    elapsed_seconds REAL NOT NULL DEFAULT 0,
    score_1000 INTEGER NOT NULL DEFAULT 0,
    earned REAL NOT NULL DEFAULT 0,
    max_points REAL NOT NULL DEFAULT 0,
    regraded_score INTEGER,
    verified INTEGER NOT NULL DEFAULT 0,
    tasks_json TEXT NOT NULL DEFAULT '[]',
    focus_warnings_json TEXT NOT NULL DEFAULT '[]',
    anomalies_json TEXT NOT NULL DEFAULT '[]',
    submission_key TEXT NOT NULL DEFAULT '',
    created_at TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS audit_logs (
    id TEXT PRIMARY KEY,
    actor_id TEXT NOT NULL,
    action TEXT NOT NULL,
    target_type TEXT NOT NULL,
    target_id TEXT NOT NULL,
    detail_json TEXT NOT NULL DEFAULT '{}',
    created_at TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS idx_class_students_class ON class_students(class_id);
CREATE INDEX IF NOT EXISTS idx_questions_owner ON questions(owner_id);
CREATE INDEX IF NOT EXISTS idx_exam_sets_owner ON exam_sets(owner_id);
CREATE INDEX IF NOT EXISTS idx_exam_sessions_exam ON exam_sessions(exam_id);
CREATE INDEX IF NOT EXISTS idx_exam_sessions_student ON exam_sessions(student_code);
