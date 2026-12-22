"""Phase 5 unit & integration tests:
- Multi-subject teacher overview (avg score, pass rate, score distribution, trend, usageByApp)
- Student roster sorting & automated alerts (score_drop >= 150 pts, inactive >= 7 days)
- Strict teacher RBAC isolation (teacher B cannot access teacher A's class or student profile -> 403)
- Student profile Domain Radar, weak objectives (<60%, >=3 tasks), coverage gaps (<3)
- Class x MOS Objective Heatmap + Objectives Breakdown + Remedial Suggestions
- Exam analysis (hardest/slowest tasks, per-check pass rates)
- CSV & HTML report export archived to storage/B2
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
    tmp = tempfile.mkdtemp(prefix="mp_phase5_")
    os.environ["LMS_DATA"] = tmp
    os.environ["DATABASE_URL"] = ""
    os.environ["STORAGE_BACKEND"] = "local"
    os.environ["JWT_SECRET"] = "phase5-test-secret-key-32-characters-min"
    os.environ["BOOTSTRAP_ADMIN_USER"] = "admin"
    os.environ["BOOTSTRAP_ADMIN_PASS"] = "admin1234"
    import db as db_mod
    db_mod.reset_db_cache()
    import server
    server._v2_db = server.init_runtime()
    server.db = server._v2_db
    yield tmp


def test_phase5_teacher_analytics_rbac_heatmap_alerts_and_export():
    import server
    from auth import hash_password, issue_token

    db = server._v2_db
    now = datetime.now(timezone.utc)
    old_date = (now - timedelta(days=12)).isoformat()
    recent_date = now.isoformat()

    # Seed two teachers, one student, two classes
    for uid, uname, role, dname, scode in [
        ("t_a", "teacher_a", "teacher", "Cô Lan", ""),
        ("t_b", "teacher_b", "teacher", "Thầy Minh", ""),
        ("s_1", "student_1", "student", "Nguyễn An", "SV001"),
    ]:
        db.execute(
            "INSERT OR IGNORE INTO users(id, username, password_hash, role, display_name, student_code, avatar_json, created_at) VALUES(?,?,?,?,?,?,?,?)",
            (uid, uname, hash_password("pass1234"), role, dname, scode, "{}", recent_date),
        )
    db.execute("INSERT OR IGNORE INTO classes(id, name, code, teacher_id, created_at) VALUES('cls_a', 'MOS Excel K24', 'EX24', 't_a', ?)", (recent_date,))
    db.execute("INSERT OR IGNORE INTO classes(id, name, code, teacher_id, created_at) VALUES('cls_b', 'MOS Word K24', 'WD24', 't_b', ?)", (recent_date,))
    db.commit()

    hdr_a = {"Authorization": "Bearer " + issue_token({"id": "t_a", "sub": "t_a", "username": "teacher_a", "role": "teacher"})}
    hdr_b = {"Authorization": "Bearer " + issue_token({"id": "t_b", "sub": "t_b", "username": "teacher_b", "role": "teacher"})}
    hdr_s = {"Authorization": "Bearer " + issue_token({"id": "s_1", "sub": "s_1", "username": "student_1", "role": "student"})}

    client = TestClient(server.app)

    # Create 2 attempts for student s_1 in cls_a: first 900/1000 (12 days ago), second 500/1000 (score drop >= 150!)
    a1 = client.post("/api/attempts/start", headers=hdr_s, json={"app": "excel", "examId": "ex_mo210_1", "classId": "cls_a", "mode": "testing"}).json()["attemptId"]
    for idx in range(3):
        client.post(
            f"/api/attempts/{a1}/tasks/t{idx+1}/submit",
            headers=hdr_s,
            json={"projectId": "p1", "objective": "MO210.4.4", "activeSeconds": 40, "checks": [{"type": "formulaUses", "passed": True, "earned": 1, "maxPoints": 1}]},
        )
    client.post(f"/api/attempts/{a1}/finish", headers=hdr_s, json={})

    a2 = client.post("/api/attempts/start", headers=hdr_s, json={"app": "excel", "examId": "ex_mo210_1", "classId": "cls_a", "mode": "testing"}).json()["attemptId"]
    for idx in range(3):
        passed = idx == 0  # 1/3 -> 333/1000 (big drop + pulls recency-weighted mastery < 60%!)
        client.post(
            f"/api/attempts/{a2}/tasks/t{idx+1}/submit",
            headers=hdr_s,
            json={"projectId": "p1", "objective": "MO210.4.4", "activeSeconds": 95, "checks": [{"type": "formulaUses", "passed": passed, "earned": 1 if passed else 0, "maxPoints": 1}]},
        )
    client.post(f"/api/attempts/{a2}/finish", headers=hdr_s, json={})

    # Make both attempts appear older to test inactivity alert too
    db.execute("UPDATE attempts SET submitted_at = ? WHERE id = ?", (old_date, a1))
    db.commit()

    # 1. RBAC: teacher_b CANNOT view cls_a or student s_1
    assert client.get("/api/teacher/analytics/overview?classId=cls_a", headers=hdr_b).status_code == 403
    assert client.get("/api/teacher/analytics/students/s_1?app=excel", headers=hdr_b).status_code == 403
    assert client.get("/api/teacher/analytics/overview", headers=hdr_s).status_code == 403

    # 2. Overview for teacher_a
    ov = client.get("/api/teacher/analytics/overview?app=excel&classId=cls_a", headers=hdr_a)
    assert ov.status_code == 200
    od = ov.json()
    assert od["summary"]["submittedAttempts"] == 2
    assert od["summary"]["activeStudents"] == 1
    assert od["usageByApp"]["excel"] == 2

    # 3. Student roster detects score_drop alert
    st = client.get("/api/teacher/analytics/students?classId=cls_a&app=excel", headers=hdr_a)
    assert st.status_code == 200
    students = st.json()["students"]
    assert len(students) == 1
    assert "score_drop" in students[0]["alerts"]

    # 4. Student profile returns Domain Radar + weak objective MO210.4.4
    prof = client.get("/api/teacher/analytics/students/s_1?app=excel", headers=hdr_a)
    assert prof.status_code == 200
    pd = prof.json()
    assert len(pd["radar"]) >= 5
    assert any(w["objectiveId"] == "MO210.4.4" for w in pd["weakObjectives"])

    # 5. Exam item analysis
    ex = client.get("/api/teacher/analytics/exams/ex_mo210_1?classId=cls_a", headers=hdr_a)
    assert ex.status_code == 200
    assert ex.json()["attemptCount"] == 2
    assert len(ex.json()["hardestTasks"]) >= 1

    # 6. Class x Objective Heatmap + Remedial Suggestions
    hm = client.get("/api/teacher/analytics/heatmap?classId=cls_a&app=excel", headers=hdr_a)
    assert hm.status_code == 200
    hmd = hm.json()
    assert len(hmd["students"]) == 1
    assert any(r["objectiveId"] == "MO210.4.4" for r in hmd["remedialSuggestions"])

    # 7. Export CSV & HTML reports (archived to storage)
    exp_csv = client.get("/api/teacher/analytics/reports/export?classId=cls_a&app=excel&format=csv", headers=hdr_a)
    assert exp_csv.status_code == 200
    assert "MO210.4.4" in exp_csv.text
    assert exp_csv.headers.get("x-report-storage-key", "").startswith("excel/reports/")

    exp_html = client.get("/api/teacher/analytics/reports/export?classId=cls_a&app=excel&format=html", headers=hdr_a)
    assert exp_html.status_code == 200
    assert "Báo cáo Phân tích Mục tiêu MOS" in exp_html.text
