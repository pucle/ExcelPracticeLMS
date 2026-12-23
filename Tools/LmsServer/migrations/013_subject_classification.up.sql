-- Phase 5: Reversible subject classification mapping (excel | word | powerpoint | unclassified)
-- + audit log for batch user confirmation across questions, exam_sets, and authoring_exams.

CREATE TABLE IF NOT EXISTS subject_classifications (
    entity_type TEXT NOT NULL,         -- question | exam_set | authoring_exam
    entity_id TEXT NOT NULL,
    app TEXT NOT NULL DEFAULT 'excel', -- excel | word | powerpoint | unclassified
    exam_code TEXT NOT NULL DEFAULT 'MO-210',
    status TEXT NOT NULL DEFAULT 'confirmed', -- confirmed | unclassified | needs_review
    suggested_app TEXT NOT NULL DEFAULT '',
    updated_by TEXT NOT NULL DEFAULT '',
    updated_at TEXT NOT NULL,
    PRIMARY KEY (entity_type, entity_id)
);

CREATE TABLE IF NOT EXISTS subject_classification_log (
    id TEXT PRIMARY KEY,
    entity_type TEXT NOT NULL,
    entity_id TEXT NOT NULL,
    old_app TEXT NOT NULL,
    new_app TEXT NOT NULL,
    suggested_app TEXT NOT NULL DEFAULT '',
    confirmed_by TEXT NOT NULL,
    created_at TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS idx_subj_class_app ON subject_classifications(entity_type, app, status);
CREATE INDEX IF NOT EXISTS idx_subj_class_log_time ON subject_classification_log(created_at DESC);
