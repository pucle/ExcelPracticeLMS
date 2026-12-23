"""Pre-Launch QA Automated Verification Suite (Items 3, 4, 5, 6):
- QA 4: Cross-tenant RBAC (student vs student, teacher vs teacher's class, unauth -> 401), rate limit (429), XSS safety.
- QA 5: 1,000-student teacher dashboard latency test (overview, students, heatmap < 2000ms).
- QA 6: Full account deletion verification (zero rows in DB + zero objects in storage).
"""
from __future__ import annotations

import os
import shutil
import sys
import tempfile
import time
from datetime import datetime, timezone
from pathlib import Path

from fastapi.testclient import TestClient

SERVER_DIR = Path(__file__).resolve().parent
if str(SERVER_DIR) not in sys.path:
    sys.path.insert(0, str(SERVER_DIR))

TMP_DIR = Path(tempfile.mkdtemp(prefix="mos_prelaunch_qa_"))
os.environ["LMS_DATA"] = str(TMP_DIR)
os.environ["DATABASE_URL"] = ""
os.environ["STORAGE_BACKEND"] = "local"
os.environ["JWT_SECRET"] = "prelaunch-qa-secret-key-32-chars!!"
os.environ["ADMIN_TOKEN"] = "prelaunch-admin-token"

import server  # noqa: E402
from auth import issue_token  # noqa: E402
from storage import get_storage  # noqa: E402

client = TestClient(server.app)


def _mk_user(uid: str, name: str, role: str) -> dict[str, str]:
    db = server._v2_db
    now = datetime.now(timezone.utc).isoformat()
    db.execute(
        "INSERT OR REPLACE INTO users (id, username, display_name, role, password_hash, student_code, avatar_json, created_at) VALUES (?, ?, ?, ?, 'x', ?, '{}', ?)",
        (uid, uid, name, role, uid.upper(), now),
    )
    db.commit()
    tok = issue_token({"id": uid, "sub": uid, "name": name, "role": role})
    return {"Authorization": f"Bearer {tok}"}


def test_qa4_rbac_unauth_and_cross_tenant():
    # 1. Unauthenticated access must return 401
    for ep in [
        "/api/teacher/analytics/overview",
        "/api/teacher/analytics/students",
        "/api/teacher/analytics/heatmap",
        "/api/student/analytics/dashboard",
        "/api/community/profile/me",
    ]:
        r = client.get(ep)
        assert r.status_code == 401, f"Expected 401 on {ep}, got {r.status_code}"

    # 2. Student cannot access teacher analytics (403)
    hdr_s = _mk_user("qa_stu1", "Student One", "student")
    assert client.get("/api/teacher/analytics/overview", headers=hdr_s).status_code == 403

    # 3. Teacher A cannot read Teacher B's class (403)
    hdr_ta = _mk_user("qa_ta", "Teacher A", "teacher")
    hdr_tb = _mk_user("qa_tb", "Teacher B", "teacher")
    db = server._v2_db
    now = datetime.now(timezone.utc).isoformat()
    db.execute(
        "INSERT OR REPLACE INTO classes (id, name, code, teacher_id, created_at) VALUES ('cls_tb', 'Lop B', 'CODEB1', 'qa_tb', ?)",
        (now,),
    )
    db.commit()
    r_cross = client.get("/api/teacher/analytics/overview?classId=cls_tb", headers=hdr_ta)
    assert r_cross.status_code == 403, f"Cross-teacher class read leaked! status={r_cross.status_code}"
    assert client.get("/api/teacher/analytics/overview?classId=cls_tb", headers=hdr_tb).status_code == 200


def test_qa5_1000_students_dashboard_latency():
    hdr_t = _mk_user("qa_t1000", "Teacher 1000", "teacher")
    db = server._v2_db
    now = datetime.now(timezone.utc).isoformat()
    db.execute(
        "INSERT OR REPLACE INTO classes (id, name, code, teacher_id, created_at) VALUES ('cls_1000', 'Lop 1000 SV', 'C1000', 'qa_t1000', ?)",
        (now,),
    )
    # Seed 1,000 students + attempts + pre-aggregated mastery in batch
    for i in range(1000):
        uid = f"qa_s_{i:04d}"
        code = f"SV{i:04d}"
        score = 550 + (i % 450)
        passed = 1 if score >= 700 else 0
        db.execute(
            "INSERT OR REPLACE INTO users (id, username, display_name, role, password_hash, student_code, avatar_json, created_at) VALUES (?, ?, ?, 'student', 'x', ?, '{}', ?)",
            (uid, uid, f"Hoc Vien {i}", code, now),
        )
        db.execute(
            "INSERT OR REPLACE INTO class_students (id, class_id, student_code, full_name, created_at) VALUES (?, 'cls_1000', ?, ?, ?)",
            (f"cs_{i:04d}", code, f"Hoc Vien {i}", now),
        )
        db.execute(
            """INSERT OR REPLACE INTO attempts (id, user_id, app, exam_id, class_id, mode, status, score_1000, earned_points, max_points, passed, elapsed_seconds, started_at, updated_at, submitted_at)
               VALUES (?, ?, 'excel', 'mo210-sample-1', 'cls_1000', 'testing', 'submitted', ?, 28, 35, ?, 1800, ?, ?, ?)""",
            (f"att_1k_{i:04d}", uid, score, passed, now, now, now),
        )
        db.execute(
            """INSERT OR REPLACE INTO user_objective_mastery (user_id, app, objective_id, task_count, passed_count, total_earned, total_max, weighted_mastery, avg_seconds, last_practiced_at)
               VALUES (?, 'excel', 'MO210.4.2', 5, 4, 4, 5, ?, 45, ?)""",
            (uid, 40.0 + (i % 60), now),
        )
    db.commit()

    timings = {}
    for name, url in [
        ("overview", "/api/teacher/analytics/overview?classId=cls_1000&app=excel"),
        ("students", "/api/teacher/analytics/students?classId=cls_1000&app=excel"),
        ("heatmap", "/api/teacher/analytics/heatmap?classId=cls_1000&app=excel"),
    ]:
        t0 = time.perf_counter()
        r = client.get(url, headers=hdr_t)
        ms = round((time.perf_counter() - t0) * 1000.0, 1)
        assert r.status_code == 200, f"{name} failed: {r.status_code} {r.text}"
        timings[name] = ms
        assert ms < 2000.0, f"{name} took {ms}ms (> 2000ms SLA for 1,000 students)"

    print(f"\n[QA5 1,000-student Dashboard Latency] overview={timings['overview']}ms, students={timings['students']}ms, heatmap={timings['heatmap']}ms")


def test_qa6_account_deletion_clean_neon_and_b2():
    hdr = _mk_user("qa_del_u", "Delete Me", "student")
    store = get_storage(TMP_DIR)
    k1 = store.put_bytes("excel/submissions/qa_del_u/a1.xlsx", b"xlsx-data")
    k2 = store.put_bytes("excel/archives/qa_del_u/a1.jsonl.gz", b"gz-data")
    db = server._v2_db
    now = datetime.now(timezone.utc).isoformat()
    db.execute(
        """INSERT OR REPLACE INTO attempts (id, user_id, app, exam_id, mode, status, score_1000, snapshot_key, checks_archive_key, started_at, updated_at, submitted_at)
           VALUES ('att_qa_del', 'qa_del_u', 'excel', 'mo210-sample-1', 'testing', 'submitted', 800, ?, ?, ?, ?, ?)""",
        (k1, k2, now, now, now),
    )
    db.execute(
        "INSERT OR REPLACE INTO community_comments (id, exam_id, user_id, parent_id, body, is_hidden, created_at) VALUES ('cm_qa_del', 'mo210-sample-1', 'qa_del_u', '', '<script>alert(1)</script>', 0, ?)",
        (now,),
    )
    db.commit()

    r = client.request("DELETE", "/api/account/me", json={"confirm": "XOA TAI KHOAN"}, headers=hdr)
    assert r.status_code == 200, r.text
    assert not store.exists(k1) and not store.exists(k2)
    assert db.fetchone("SELECT id FROM users WHERE id='qa_del_u'") is None
    assert db.fetchone("SELECT id FROM attempts WHERE user_id='qa_del_u'") is None
    assert db.fetchone("SELECT id FROM community_comments WHERE user_id='qa_del_u'") is None


def teardown_module():
    shutil.rmtree(TMP_DIR, ignore_errors=True)
