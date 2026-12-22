"""Phase 2 tests: Google OAuth -> Neon backend session, Onboarding (teacher/student + optional class join),
Role switching (blocks admin self-promotion), Admin lock account (revokes session & 403), and 2-step legacy MSSV linking.

Run from Tools/LmsServer:
    python -m pytest test_phase2_auth.py -v
"""
import os
import shutil
import tempfile
from pathlib import Path

import pytest
from fastapi.testclient import TestClient

_TMP = Path(tempfile.mkdtemp(prefix="ep_p2_test_"))
os.environ["LMS_DATA"] = str(_TMP / "data")
os.environ["JWT_SECRET"] = "phase2-test-secret-key-32-chars!!"
os.environ["ADMIN_TOKEN"] = "adm-p2-token"
os.environ["STORAGE_BACKEND"] = "local"
os.environ.pop("DATABASE_URL", None)
os.environ.pop("DATABASE_POOLED_URL", None)

import auth_oauth_routes  # noqa: E402
import server  # noqa: E402
from db import get_db  # noqa: E402

client = TestClient(server.app)


@pytest.fixture(scope="module", autouse=True)
def setup_and_cleanup():
    os.environ["LMS_DATA"] = str(_TMP / "data")
    os.environ["JWT_SECRET"] = "phase2-test-secret-key-32-chars!!"
    os.environ["ADMIN_TOKEN"] = "adm-p2-token"
    server.init_runtime()
    yield
    shutil.rmtree(_TMP, ignore_errors=True)


def test_google_oauth_onboarding_role_switch_lock_and_legacy_link(monkeypatch):
    # Mock Google token verification (no external network call in unit test)
    monkeypatch.setattr(
        auth_oauth_routes,
        "_verify_google_id_token",
        lambda tok: {
            "sub": f"google-sub-{tok}",
            "email": f"{tok}@example.com",
            "name": f"User {tok}",
            "picture": "",
        },
    )

    # 1. First Google login -> onboardingRequired=True and Neon session created
    r1 = client.post("/api/auth/google", json={"idToken": "alice"})
    assert r1.status_code == 200, r1.text
    d1 = r1.json()
    assert d1["onboardingRequired"] is True
    tok = d1["token"]
    uid = d1["user"]["id"]
    hdr = {"Authorization": f"Bearer {tok}"}

    # 2. Student onboarding (self-learner, no class code required)
    ob = client.post(
        "/api/auth/onboarding",
        headers=hdr,
        json={
            "role": "student",
            "displayName": "Nguyễn Alice",
            "targetExams": ["MO-210", "MO-110"],
            "targetExamDate": "2027-05-01",
            "selfLevel": "intermediate",
        },
    )
    assert ob.status_code == 200, ob.text
    assert ob.json()["user"]["profile"]["onboardingCompleted"] is True
    assert ob.json()["user"]["profile"]["targetExams"] == ["MO-210", "MO-110"]
    hdr = {"Authorization": f"Bearer {ob.json()['token']}"}

    # 3. Role switch: student -> teacher OK; self-promotion to admin -> 403
    assert client.put("/api/auth/role", headers=hdr, json={"role": "admin"}).status_code == 403
    sw = client.put("/api/auth/role", headers=hdr, json={"role": "teacher"})
    assert sw.status_code == 200
    assert sw.json()["user"]["role"] == "teacher"
    hdr = {"Authorization": f"Bearer {sw.json()['token']}"}

    # 4. Seed legacy exam_session + migrated attempt, preview & confirm link
    db = get_db()
    db.execute(
        """INSERT INTO exam_sessions(id, exam_id, exam_title, student_code, student_name, mode, status, started_at, due_at, submitted_at, elapsed_seconds, score_1000, earned, max_points, created_at)
           VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)""",
        ("leg_s1", "ex1", "MOS Excel 1", "SV2026", "Nguyễn Alice", "exam", "submitted", "2026-01-01T00:00:00Z", "2026-01-01T01:00:00Z", "2026-01-01T00:40:00Z", 2400, 880, 88, 100, "2026-01-01T00:00:00Z"),
    )
    db.execute(
        "INSERT INTO attempts(id, user_id, app, exam_id, started_at, updated_at) VALUES(?,?,?,?,?,?)",
        ("att_leg1", "SV2026", "excel", "ex1", "2026-01-01T00:00:00Z", "2026-01-01T00:40:00Z"),
    )
    db.commit()

    prev = client.post("/api/auth/link-legacy/preview", headers=hdr, json={"studentCode": "SV2026", "studentName": "Nguyễn Alice"}).json()
    assert prev["examSessionsCount"] == 1
    conf = client.post("/api/auth/link-legacy/confirm", headers=hdr, json={"studentCode": "SV2026", "studentName": "Nguyễn Alice"}).json()
    assert "SV2026" in conf["linkedStudentCodes"]
    assert db.fetchone("SELECT user_id FROM attempts WHERE id = ?", ("att_leg1",))["user_id"] == uid

    # 5. Admin locks account -> immediate 403 on protected API
    adm_hdr = {"Authorization": "Bearer adm-p2-token"}
    lk = client.post(f"/api/auth/admin/users/{uid}/lock", headers=adm_hdr, json={"locked": True})
    assert lk.status_code == 200
    assert client.get("/api/auth/onboarding", headers=hdr).status_code == 403

    # Unlock restores access (after re-login since session was revoked)
    assert client.post(f"/api/auth/admin/users/{uid}/lock", headers=adm_hdr, json={"locked": False}).status_code == 200
    r2 = client.post("/api/auth/google", json={"idToken": "alice"})
    assert r2.status_code == 200
    assert r2.json()["onboardingRequired"] is False
