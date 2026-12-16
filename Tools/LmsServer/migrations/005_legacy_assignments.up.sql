-- The legacy assignments and submissions tables were previously initialized
-- only in the SQLite connection created by server.py. Production uses the
-- separate DATABASE_URL connection, so create them there as well.
CREATE TABLE IF NOT EXISTS assignments (
    id TEXT PRIMARY KEY,
    title TEXT,
    description TEXT,
    due_at TEXT,
    version INTEGER,
    exam_id TEXT,
    signed INTEGER,
    max_attempts INTEGER,
    created TEXT
);

CREATE TABLE IF NOT EXISTS submissions (
    id SERIAL PRIMARY KEY,
    assignment_id TEXT,
    student_id TEXT,
    student_name TEXT,
    class_name TEXT,
    claimed INTEGER,
    score INTEGER,
    verified INTEGER,
    attempt INTEGER,
    file TEXT,
    created TEXT,
    note TEXT
);
