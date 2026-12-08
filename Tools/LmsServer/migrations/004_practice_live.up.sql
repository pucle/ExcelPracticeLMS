-- 004_practice_live.up.sql
-- Separate Live Quiz (quiz) vs Excel Practice Live (practice_live) and support workbook hash & criteria details.

ALTER TABLE questions ADD COLUMN question_kind TEXT NOT NULL DEFAULT 'quiz';
ALTER TABLE exam_sets ADD COLUMN content_kind TEXT NOT NULL DEFAULT 'quiz';
ALTER TABLE rooms ADD COLUMN room_type TEXT NOT NULL DEFAULT 'live_quiz';
ALTER TABLE rooms ADD COLUMN workbook_hash TEXT NOT NULL DEFAULT '';
ALTER TABLE room_answers ADD COLUMN criteria_details_json TEXT NOT NULL DEFAULT '[]';
ALTER TABLE room_answers ADD COLUMN attempt_number INTEGER NOT NULL DEFAULT 1;

UPDATE questions SET question_kind = 'practice' WHERE q_type = 'excel_task';

UPDATE exam_sets
SET content_kind = 'practice'
WHERE EXISTS (
    SELECT 1 FROM exam_set_items esi
    JOIN questions q ON q.id = esi.question_id
    WHERE esi.exam_set_id = exam_sets.id AND q.q_type = 'excel_task'
)
AND NOT EXISTS (
    SELECT 1 FROM exam_set_items esi
    JOIN questions q ON q.id = esi.question_id
    WHERE esi.exam_set_id = exam_sets.id AND q.q_type != 'excel_task'
);
