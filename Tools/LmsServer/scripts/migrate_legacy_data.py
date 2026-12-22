"""Idempotent migration script: copy legacy exam_sessions into Phase 1 `attempts` table.
Does NOT modify or delete legacy tables. Safe to run multiple times.

Usage (from Tools/LmsServer):
    python scripts/migrate_legacy_data.py
"""
import sys
from datetime import datetime, timezone
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from db import get_db  # noqa: E402
from migrate import upgrade  # noqa: E402


def migrate_legacy_exam_sessions() -> dict[str, int]:
    db = get_db()
    upgrade(db)
    rows = db.fetchall("SELECT * FROM exam_sessions WHERE status = 'submitted'")
    migrated = 0
    skipped = 0
    now = datetime.now(timezone.utc).isoformat()
    for r in rows:
        att_id = f"leg_{r['id']}"
        exists = db.fetchone("SELECT id FROM attempts WHERE id = ?", (att_id,))
        if exists:
            skipped += 1
            continue
        score = int(r.get("score_1000") or 0)
        mode_map = {"exam": "testing", "practice": "training", "assignment": "assignment"}
        mode = mode_map.get(str(r.get("mode") or "exam"), "testing")
        db.execute(
            """INSERT INTO attempts(
                id, user_id, app, exam_id, exam_title, assignment_id, class_id, mode, status,
                score_1000, pass_threshold, passed, earned_points, max_points, elapsed_seconds,
                state_json, started_at, updated_at, submitted_at
            ) VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)""",
            (
                att_id,
                str(r.get("student_code") or r.get("student_name") or "legacy"),
                "excel",
                str(r.get("exam_id") or ""),
                str(r.get("exam_title") or ""),
                str(r.get("assignment_id") or ""),
                str(r.get("class_id") or ""),
                mode,
                "submitted",
                score,
                700,
                1 if score >= 700 else 0,
                float(r.get("earned") or 0),
                float(r.get("max_points") or 0),
                float(r.get("elapsed_seconds") or 0),
                "{}",
                str(r.get("started_at") or now),
                now,
                str(r.get("submitted_at") or now),
            ),
        )
        migrated += 1
    db.commit()
    return {"totalLegacy": len(rows), "migrated": migrated, "skipped": skipped}


if __name__ == "__main__":
    print(migrate_legacy_exam_sessions())
