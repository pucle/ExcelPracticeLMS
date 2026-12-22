-- Rollback Phase 4 indexes (SQLite does not support DROP COLUMN in all versions; drop indexes safely)
DROP INDEX IF EXISTS idx_attempts_user_status;
DROP INDEX IF EXISTS idx_task_results_objective;
