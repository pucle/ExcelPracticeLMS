"""Phase 6 unit & integration tests:
- Personalized Student Dashboard (readiness %, streak days, accuracy, avg time/task vs target, radar, weak & gap objectives, badges, exam-date study plan)
- Study Guide objective tree per subject (Excel / Word / PowerPoint)
- Launch targeted objective drill & Quick Review weak-pool session
- Saved Tests & Completed Tests + Review Missed Questions
"""
from __future__ import annotations

import os
import sys
import tempfile
from datetime import datetime, timedelta, timezone
from pathlib import Path

import pytest
from fastapi.testclient import TestClient

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT))


@pytest.fixture(scope="module", autouse=True)
def _isolated_env():
    tmp = tempfile.mkdtemp(prefix="mp_phase6_")
    os.environ["LMS_DATA"] = tmp
    os.environ["DATABASE_URL"] = ""
    os.environ["STORAGE_BACKEND"] = "local"
    os.environ["JWT_SECRET"] = "phase6-test-secret-key-32-characters-min"
    os.environ["BOOTSTRAP_ADMIN_USER"] = "admin"
    os.environ["BOOTSTRAP_ADMIN_PASS"] = "admin1234"
    import db as db_mod
    db_mod.reset_db_cache()
    import server
    server._v2_db = server.init_runtime()
    server.db = server._v2_db
    yield tmp


def test_phase6_student_dashboard_study_guide_and_quick_review():
    import server
    from auth import hash_password, issue_token

    db = server._v2_db
    now = datetime.now(timezone.utc)
    db.execute(
        "INSERT OR IGNORE INTO users(id, username, password_hash, role, display_name, student_code, avatar_json, created_at) VALUES('stu_p6', 'stu_p6', ?, 'student', 'Trần Minh', 'SV601', '{}', ?)",
        (hash_password("pass1234"), now.isoformat()),
    )
    exam_date = (now + timedelta(days=20)).date().isoformat()
    db.execute(
        "INSERT OR REPLACE INTO user_profiles(user_id, target_exams_json, target_exam_date, self_level, onboarding_completed, updated_at) VALUES('stu_p6', '[\"MO-210\",\"MO-110\"]', ?, 'intermediate', 1, ?)",
        (exam_date, now.isoformat()),
    )
    db.commit()

    hdr = {"Authorization": "Bearer " + issue_token({"id": "stu_p6", "sub": "stu_p6", "username": "stu_p6", "role": "student"})}
    client = TestClient(server.app)

    # Create 3 completed attempts on consecutive days -> streak >= 3 & MOS pass badge
    for d_ago, sc in [(2, 680), (1, 760), (0, 840)]:
        a = client.post("/api/attempts/start", headers=hdr, json={"app": "excel", "examId": "mo210-1", "mode": "testing"}).json()["attemptId"]
        # 2 tasks on MO210.4.4 (weak) + 2 on MO210.1.3 (strong)
        client.post(f"/api/attempts/{a}/tasks/t1/submit", headers=hdr, json={"projectId": "p1", "objective": "MO210.4.4", "activeSeconds": 70, "checks": [{"type": "formulaUses", "passed": False, "earned": 0, "maxPoints": 1}]})
        client.post(f"/api/attempts/{a}/tasks/t2/submit", headers=hdr, json={"projectId": "p1", "objective": "MO210.1.3", "activeSeconds": 50, "checks": [{"type": "pageSetup", "passed": True, "earned": 1, "maxPoints": 1}]})
        client.post(f"/api/attempts/{a}/finish", headers=hdr, json={})
        ts = (now - timedelta(days=d_ago)).isoformat()
        db.execute("UPDATE attempts SET score_1000=?, passed=?, submitted_at=? WHERE id=?", (sc, 1 if sc >= 700 else 0, ts, a))
    db.commit()

    # 1. Dashboard returns streak >= 3, badges, radar, weak MO210.4.4, study plan with daysLeft
    r = client.get("/api/student/analytics/dashboard?app=excel", headers=hdr)
    assert r.status_code == 200
    d = r.json()
    assert d["summary"]["streakDays"] >= 3
    assert d["summary"]["bestScore"] == 840
    assert d["studyPlan"]["daysLeft"] is not None and d["studyPlan"]["daysLeft"] >= 19
    assert any(b["id"] == "streak_3" for b in d["badges"])
    assert any(b["id"] == "mos_pass" for b in d["badges"])
    assert any(w["objectiveId"] == "MO210.4.4" for w in d["weakObjectives"])
    assert len(d["radar"]) >= 5

    # 2. Study Guide objective tree
    sg = client.get("/api/student/analytics/study-guide?app=excel", headers=hdr)
    assert sg.status_code == 200
    assert len(sg.json()["domains"]) >= 5

    # 3. Quick Review picks weakest objective MO210.4.4 first and adds to Saved Tests
    qr = client.post("/api/student/analytics/study-guide/start", headers=hdr, json={"app": "excel", "mode": "training", "questionCount": 5})
    assert qr.status_code == 200
    assert "MO210.4.4" in qr.json()["targetObjectives"]

    d2 = client.get("/api/student/analytics/dashboard?app=excel", headers=hdr).json()
    assert d2["summary"]["savedCount"] >= 1
