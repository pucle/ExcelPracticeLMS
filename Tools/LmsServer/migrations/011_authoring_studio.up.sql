-- Phase 9: Authoring Studio, Exam Versioning/Forking, Revision History & Flexible Assignment Windows

CREATE TABLE IF NOT EXISTS authoring_exams (
    id TEXT PRIMARY KEY,
    owner_id TEXT NOT NULL,
    app TEXT NOT NULL DEFAULT 'excel',          -- excel | word | powerpoint
    office_version TEXT NOT NULL DEFAULT 'M365', -- M365 | Office2019 | Office2021
    title TEXT NOT NULL,
    version INTEGER NOT NULL DEFAULT 1,
    parent_exam_id TEXT NOT NULL DEFAULT '',
    passing_score INTEGER NOT NULL DEFAULT 700,
    duration_minutes INTEGER NOT NULL DEFAULT 50,
    is_public INTEGER NOT NULL DEFAULT 0,
    exam_json TEXT NOT NULL,
    created_at TEXT NOT NULL,
    updated_at TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS authoring_exam_revisions (
    id TEXT PRIMARY KEY,
    exam_id TEXT NOT NULL,
    version INTEGER NOT NULL,
    editor_id TEXT NOT NULL,
    summary TEXT NOT NULL DEFAULT '',
    exam_json TEXT NOT NULL,
    created_at TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS assignment_windows (
    assignment_id TEXT PRIMARY KEY,
    owner_id TEXT NOT NULL,
    class_id TEXT NOT NULL DEFAULT '',
    allowed_modes TEXT NOT NULL DEFAULT 'both',     -- training | testing | both
    time_limit_minutes INTEGER NOT NULL DEFAULT 50,
    max_attempts INTEGER NOT NULL DEFAULT 0,        -- 0 = unlimited
    open_at TEXT NOT NULL DEFAULT '',
    close_at TEXT NOT NULL DEFAULT '',
    score_visibility TEXT NOT NULL DEFAULT 'immediate', -- immediate | after_close | manual
    allow_review INTEGER NOT NULL DEFAULT 1,
    updated_at TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS idx_auth_exams_owner ON authoring_exams(owner_id, app, updated_at);
CREATE INDEX IF NOT EXISTS idx_auth_revisions_exam ON authoring_exam_revisions(exam_id, version);
