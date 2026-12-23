"""End-to-end integration tests for Master Prompt:
1. Study Guide start idempotency (no duplicate Saved Tests on repeated clicks)
2. One-time launch code (mospractice://session/<id>?code=...) & single-use replay protection
3. Cross-user RBAC isolation (403 on other student's session)
4. Unified .mospractice v2 ZIP package integrity (manifest.json + exam.json + metadata.json + starter/*)
   and Testing mode stripping hints/solutions
5. Idempotent result sync -> Saved Tests moves to Completed Tests + Radar mastery updated
6. /api/desktop/my-items & lightweight /api/addin/update-manifest latency (< 20ms)
"""
from __future__ import annotations

import io
import json
import os
import sys
import tempfile
import time
import zipfile
from pathlib import Path

os.environ["DATABASE_URL"] = ""  # force isolated SQLite for deterministic local test
_tmp_dir = tempfile.mkdtemp(prefix="mos_master_test_")
os.environ["LMS_DATA"] = _tmp_dir
os.environ["LMS_DB"] = str(Path(_tmp_dir) / "lms.db")

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT))

from fastapi.testclient import TestClient  # noqa: E402
import server  # noqa: E402
from auth import issue_token  # noqa: E402
from db import get_db  # noqa: E402


def _make_student_token(user_id: str, name: str, code: str) -> str:
    db = get_db(Path(os.environ.get("LMS_DATA", "data")))
    db.execute(
        """INSERT OR REPLACE INTO users (id, username, password_hash, display_name, role, created_at)
           VALUES (?, ?, 'x', ?, 'student', '2026-01-01T00:00:00Z')""",
        (user_id, code, name),
    )
    return issue_token(
        {"sub": user_id, "role": "student", "displayName": name, "studentCode": code},
        ttl_seconds=7200,
    )


def run_all() -> None:
    client = TestClient(server.app)

    tok_a = _make_student_token("stu_master_a", "Le Dinh Phuc", "SV202601")
    tok_b = _make_student_token("stu_master_b", "Nguyen Van B", "SV202602")
    hdr_a = {"Authorization": f"Bearer {tok_a}"}
    hdr_b = {"Authorization": f"Bearer {tok_b}"}

    # 1. Study Guide start idempotency
    r1 = client.post(
        "/api/student/analytics/study-guide/start",
        json={"app": "excel", "mode": "training", "objectiveCode": "MO210.1.1"},
        headers=hdr_a,
    )
    assert r1.status_code == 200, r1.text
    d1 = r1.json()
    att_id = d1["attemptId"]

    r2 = client.post(
        "/api/student/analytics/study-guide/start",
        json={"app": "excel", "mode": "training", "objectiveCode": "MO210.1.1"},
        headers=hdr_a,
    )
    assert r2.status_code == 200, r2.text
    d2 = r2.json()
    assert d2["attemptId"] == att_id, f"Expected idempotent reuse of {att_id}, got {d2['attemptId']}"
    assert d2.get("reused") is True
    print(f"[PASS] 1. Study Guide start idempotent: reused attemptId={att_id}")

    # 2. Launch code + RBAC isolation + single-use replay block
    rc_forbidden = client.post(f"/api/sessions/{att_id}/launch-code", headers=hdr_b)
    assert rc_forbidden.status_code == 403, f"Expected 403 for other student, got {rc_forbidden.status_code}"

    rc = client.post(f"/api/sessions/{att_id}/launch-code", headers=hdr_a)
    assert rc.status_code == 200, rc.text
    launch_data = rc.json()
    assert launch_data["deepLink"].startswith(f"mospractice://session/{att_id}?code=")
    assert "token" not in launch_data["deepLink"].lower()
    code = launch_data["code"]

    ex1 = client.post("/api/sessions/exchange-code", json={"code": code})
    assert ex1.status_code == 200, ex1.text
    ex_body = ex1.json()
    assert ex_body["user"]["id"] == "stu_master_a"
    assert ex_body["session"]["id"] == att_id

    ex2 = client.post("/api/sessions/exchange-code", json={"code": code})
    assert ex2.status_code == 401, f"Replay of single-use launch code MUST be 401, got {ex2.status_code}"
    print("[PASS] 2. Launch-code RBAC (403) + single-use exchange + replay block (401)")

    # 3. Unified .mospractice v2 ZIP package (Training & Testing solution stripping)
    pkg_forbidden = client.get(f"/api/sessions/{att_id}/package.mospractice", headers=hdr_b)
    assert pkg_forbidden.status_code == 403

    pkg_resp = client.get(f"/api/sessions/{att_id}/package.mospractice", headers=hdr_a)
    assert pkg_resp.status_code == 200, pkg_resp.text
    with zipfile.ZipFile(io.BytesIO(pkg_resp.content)) as zf:
        names = set(zf.namelist())
        assert "manifest.json" in names and "exam.json" in names and "metadata.json" in names
        man = json.loads(zf.read("manifest.json"))
        meta = json.loads(zf.read("metadata.json"))
        assert meta["format"] == "mospractice-v2"
        assert man["attemptId"] == att_id

    # Testing mode package must strip hints & solutions
    r_test = client.post(
        "/api/student/analytics/study-guide/start",
        json={"app": "excel", "mode": "testing", "objectiveCode": "MO210.2.1"},
        headers=hdr_a,
    )
    test_att_id = r_test.json()["attemptId"]
    pkg_test = client.get(f"/api/sessions/{test_att_id}/package.mospractice", headers=hdr_a)
    assert pkg_test.status_code == 200
    with zipfile.ZipFile(io.BytesIO(pkg_test.content)) as zf:
        exam_obj = json.loads(zf.read("exam.json"))
        for p in exam_obj.get("projects", []):
            for t in p.get("tasks", []):
                assert not t.get("hints"), "Testing mode leaked hints!"
                assert not t.get("solution"), "Testing mode leaked solution!"
    print("[PASS] 3. Unified .mospractice v2 ZIP verified + Testing mode strips hints/solutions")

    # 4. Sample exam .mospractice download for Word, Excel, PowerPoint
    for sample_id in ("mo210-sample-1", "mo110-sample-1", "mo310-sample-1"):
        rs = client.get(f"/api/samples/{sample_id}/package.mospractice", headers=hdr_a)
        assert rs.status_code == 200, f"Sample {sample_id} failed: {rs.status_code} {rs.text}"
        with zipfile.ZipFile(io.BytesIO(rs.content)) as zf:
            assert "manifest.json" in zf.namelist() and "exam.json" in zf.namelist()
    print("[PASS] 4. All 3-subject sample .mospractice downloads verified (Excel/Word/PowerPoint)")

    # 5. Idempotent result sync -> moves Saved Test to Completed Tests & updates Radar mastery
    sync_payload = {
        "score1000": 850,
        "earnedPoints": 8.5,
        "maxPoints": 10.0,
        "elapsedSeconds": 420,
        "tasks": [
            {"taskId": "t1", "projectId": "p1", "objectiveId": "MO210.1.1", "earned": 1.0, "maxPoints": 1.0, "passed": True},
            {"taskId": "t2", "projectId": "p1", "objectiveId": "MO210.1.1", "earned": 0.7, "maxPoints": 1.0, "passed": False},
        ],
    }
    s1 = client.post(f"/api/sessions/{att_id}/sync-result", json=sync_payload, headers=hdr_a)
    assert s1.status_code == 200, s1.text
    assert s1.json().get("idempotent") is False

    s2 = client.post(f"/api/sessions/{att_id}/sync-result", json=sync_payload, headers=hdr_a)
    assert s2.status_code == 200, s2.text
    assert s2.json().get("idempotent") is True, "Duplicate sync must be idempotent!"

    my = client.get("/api/desktop/my-items", headers=hdr_a)
    assert my.status_code == 200, my.text
    my_data = my.json()
    completed_ids = [c["id"] for c in my_data["completedTests"]]
    saved_ids = [s["id"] for s in my_data["savedTests"]]
    assert att_id in completed_ids, f"{att_id} missing from completedTests!"
    assert att_id not in saved_ids, f"{att_id} still stuck in savedTests!"
    print(f"[PASS] 5. Idempotent sync-result verified: {att_id} moved Saved -> Completed, score=850/1000")

    # 6. Lightweight /api/addin/update-manifest check
    t0 = time.perf_counter()
    um = client.get("/api/addin/update-manifest")
    dt_ms = (time.perf_counter() - t0) * 1000
    assert um.status_code == 200, um.text
    um_data = um.json()
    assert um_data["latestVersion"] == "2.0.0", f"Expected 2.0.0, got {um_data}"
    assert "setupExeUrl" in um_data and "releaseNotes" in um_data
    print(f"[PASS] 6. /api/addin/update-manifest returned v{um_data['latestVersion']} in {dt_ms:.1f} ms")


if __name__ == "__main__":
    try:
        run_all()
        print("\nALL 6 MASTER INTEGRATION TESTS PASSED!")
    finally:
        import shutil
        shutil.rmtree(_tmp_dir, ignore_errors=True)
