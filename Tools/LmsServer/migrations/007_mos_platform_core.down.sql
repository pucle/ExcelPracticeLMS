-- 007_mos_platform_core.down.sql
-- Reversible rollback for Phase 1 core tables.

DROP TABLE IF EXISTS community_reports;
DROP TABLE IF EXISTS community_reviews;
DROP TABLE IF EXISTS exam_stats;
DROP TABLE IF EXISTS class_objective_stats;
DROP TABLE IF EXISTS user_objective_mastery;
DROP TABLE IF EXISTS task_results;
DROP TABLE IF EXISTS attempts;
DROP TABLE IF EXISTS mos_objectives;
