-- 004_practice_live.down.sql
-- Rollback 004_practice_live columns cleanly.

ALTER TABLE room_answers DROP COLUMN attempt_number;
ALTER TABLE room_answers DROP COLUMN criteria_details_json;
ALTER TABLE rooms DROP COLUMN workbook_hash;
ALTER TABLE rooms DROP COLUMN room_type;
ALTER TABLE exam_sets DROP COLUMN content_kind;
ALTER TABLE questions DROP COLUMN question_kind;
