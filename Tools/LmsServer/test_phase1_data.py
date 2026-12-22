"""Phase 1 verification tests: Neon/SQLite migration 007 (up/down), B2 structured keys & JSONL.gz,
authorized presigned URLs, quota monitoring, legacy migration, and cold archive script.

Run from Tools/LmsServer:
    python -m pytest test_phase1_data.py -v
"""
import os
import shutil
import tempfile
from datetime import datetime, timedelta, timezone
from pathlib import Path

import pytest
from fastapi.testclient import TestClient

_TMP = Path(tempfile.mkdtemp(prefix="ep_p1_test_"))
os.environ["LMS_DATA"] = str(_TMP / "data")
os.environ["JWT_SECRET"] = "phase1-test-secret-key-32-chars!!"
os.environ["ADMIN_TOKEN"] = "adm-p1-token"
os.environ["STORAGE_BACKEND"] = "local"
os.environ.pop("DATABASE_URL", None)
os.environ.pop("DATABASE_POOLED_URL", None)

import server  # noqa: E402
from auth import hash_password, issue_token  # noqa: E402
from db import get_db  # noqa: E402
from migrate import downgrade, upgrade  # noqa: E402
from scripts.archive_cold_data import archive_cold_task_results  # noqa: E402
from scripts.migrate_legacy_data import migrate_legacy_exam_sessions  # noqa: E402
from storage import build_object_key, get_storage  # noqa: E402

client = TestClient(server.app)


@pytest.fixture(scope="module", autouse=True)
def setup_and_cleanup():
    os.environ["LMS_DATA"] = str(_TMP / "data")
    os.environ["JWT_SECRET"] = "phase1-test-secret-key-32-chars!!"
    os.environ["ADMIN_TOKEN"] = "adm-p1-token"
    os.environ["STORAGE_BACKEND"] = "local"
    server.init_runtime()
    yield
    shutil.rmtree(_TMP, ignore_errors=True)


def _mk_user(uid: str, username: str, role: str) -> str:
    db = get_db()
    db.execute(
        "INSERT OR REPLACE INTO users(id, username, password_hash, role, display_name, student_code, avatar_json, created_at) VALUES(?,?,?,?,?,?,?,?)",
        (uid, username, hash_password("Pass123!"), role, username, uid, "{}", "2026-01-01T00:00:00Z"),
    )
    db.commit()
    return issue_token({"id": uid, "username": username, "role": role, "displayName": username, "studentCode": uid})


def test_migration_007_reversible():
    db = get_db()
    # Rollback latest migrations down through 007 then re-apply cleanly
    rolled = downgrade(db, steps=3)
    assert "007_mos_platform_core" in rolled
    applied = upgrade(db)
    assert "007_mos_platform_core" in applied
    # Verify all new tables exist
    for tbl in ("mos_objectives", "attempts", "task_results", "user_objective_mastery", "class_objective_stats", "exam_stats", "community_reviews", "community_reports"):
        row = db.fetchone(f"SELECT COUNT(*) AS n FROM {tbl}")
        assert row is not None and row["n"] >= 0


def test_storage_structured_key_and_jsonl_gz():
    dt = datetime(2026, 12, 22, tzinfo=timezone.utc)
    key = build_object_key("Word", "submissions", "att_01", "bai lam.docx", when=dt)
    assert key == "word/submissions/2026-12/att_01/bai_lam.docx"

    st = get_storage(_TMP / "data")
    records = [{"taskId": "p1t1", "passed": True, "score": 100}, {"taskId": "p1t2", "passed": False, "score": 0}]
    st.put_jsonl_gz("excel/archives/2026-12/att_01/checks.jsonl.gz", records)
    loaded = st.get_jsonl_gz("excel/archives/2026-12/att_01/checks.jsonl.gz")
    assert loaded == records


def test_quota_status_admin_only_and_snapshot_access_control():
    adm_hdr = {"Authorization": "Bearer adm-p1-token"}
    stu1_tok = _mk_user("u_p1_s1", "s1_p1", "student")
    stu2_tok = _mk_user("u_p1_s2", "s2_p1", "student")
    t1_tok = _mk_user("u_p1_t1", "t1_p1", "teacher")
    t2_tok = _mk_user("u_p1_t2", "t2_p1", "teacher")

    # Quota status requires admin
    assert client.get("/api/admin/ops/quota-status", headers={"Authorization": f"Bearer {stu1_tok}"}).status_code == 403
    q = client.get("/api/admin/ops/quota-status", headers=adm_hdr)
    assert q.status_code == 200
    body = q.json()
    assert body["neon"]["level"] == "ok"
    assert body["backblazeB2"]["level"] == "ok"

    # Create class owned by t1 and attempt owned by stu1 with snapshot
    db = get_db()
    now = datetime.now(timezone.utc).isoformat()
    db.execute("INSERT INTO classes(id, teacher_id, name, code, created_at) VALUES(?,?,?,?,?)", ("cls_p1", "u_p1_t1", "12A", "C12A", now))
    st = get_storage(_TMP / "data")
    snap_key = build_object_key("excel", "submissions", "att_p1", "work.xlsx")
    st.put_bytes(snap_key, b"PK\x03\x04dummy-xlsx")
    db.execute(
        "INSERT INTO attempts(id, user_id, app, exam_id, class_id, snapshot_key, started_at, updated_at) VALUES(?,?,?,?,?,?,?,?)",
        ("att_p1", "u_p1_s1", "excel", "ex1", "cls_p1", snap_key, now, now),
    )
    db.commit()

    # Owner stu1 -> 200, class teacher t1 -> 200, other student stu2 -> 403, other teacher t2 -> 403
    assert client.get("/api/storage/attempts/att_p1/snapshot-url", headers={"Authorization": f"Bearer {stu1_tok}"}).status_code == 200
    assert client.get("/api/storage/attempts/att_p1/snapshot-url", headers={"Authorization": f"Bearer {t1_tok}"}).status_code == 200
    assert client.get("/api/storage/attempts/att_p1/snapshot-url", headers={"Authorization": f"Bearer {stu2_tok}"}).status_code == 403
    assert client.get("/api/storage/attempts/att_p1/snapshot-url", headers={"Authorization": f"Bearer {t2_tok}"}).status_code == 403


def test_legacy_migration_and_cold_archive():
    db = get_db()
    old_iso = (datetime.now(timezone.utc) - timedelta(days=120)).isoformat()
    db.execute(
        """INSERT INTO exam_sessions(id, exam_id, exam_title, student_code, student_name, mode, status, started_at, due_at, submitted_at, elapsed_seconds, score_1000, earned, max_points, created_at)
           VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)""",
        ("es_old_1", "ex_old", "De cu", "SV01", "An", "exam", "submitted", old_iso, old_iso, old_iso, 1200, 820, 82, 100, old_iso),
    )
    db.execute(
        """INSERT INTO task_results(id, attempt_id, user_id, app, exam_id, task_id, objective_id, passed, earned_points, max_points, created_at)
           VALUES(?,?,?,?,?,?,?,?,?,?,?)""",
        ("tr_old_1", "att_p1", "u_p1_s1", "excel", "ex1", "p1t1", "MO210.1.1", 1, 10, 10, old_iso),
    )
    db.commit()

    mig1 = migrate_legacy_exam_sessions()
    assert mig1["migrated"] == 1
    mig2 = migrate_legacy_exam_sessions()
    assert mig2["migrated"] == 0 and mig2["skipped"] == 1

    arch = archive_cold_task_results(retention_days=90)
    assert arch["archived"] == 1
    assert str(arch["key"]).endswith(".jsonl.gz")
    assert db.fetchone("SELECT id FROM task_results WHERE id = ?", ("tr_old_1",)) is None
