-- Phase 10 / Performance Audit: composite indexes for hot query paths (assignments, submissions, attempts, class_students)

CREATE INDEX IF NOT EXISTS idx_submissions_asg_stu ON submissions(assignment_id, student_id);
CREATE INDEX IF NOT EXISTS idx_class_students_code ON class_students(student_code);
CREATE INDEX IF NOT EXISTS idx_attempts_user_status ON attempts(user_id, status, submitted_at);
