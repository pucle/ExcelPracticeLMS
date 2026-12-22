-- Phase 4: Additional GMetrix fields (review-missed lineage, skipped flag, per-check detail JSON)
ALTER TABLE attempts ADD COLUMN source_attempt_id TEXT NOT NULL DEFAULT '';
ALTER TABLE task_results ADD COLUMN skipped INTEGER NOT NULL DEFAULT 0;
ALTER TABLE task_results ADD COLUMN checks_json TEXT NOT NULL DEFAULT '[]';

CREATE INDEX IF NOT EXISTS idx_attempts_user_status ON attempts(user_id, status, started_at);
CREATE INDEX IF NOT EXISTS idx_task_results_objective ON task_results(objective_id, created_at);
