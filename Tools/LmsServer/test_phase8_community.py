"""Phase 8 pytest suite: Community Hub, opt-in public profiles, anonymous weekly leaderboard,
exam ratings, Q&A discussions + moderation, and full account deletion across Neon + B2 storage.
"""
from __future__ import annotations

import os
import sys
from datetime import datetime, timezone
from pathlib import Path

from fastapi.testclient import TestClient

SERVER_DIR = Path(__file__).resolve().parent
if str(SERVER_DIR) not in sys.path:
    sys.path.insert(0, str(SERVER_DIR))

os.environ.setdefault("LMS_DATA", str(SERVER_DIR / "_test_phase8_data"))
os.environ.setdefault("DATABASE_URL", "")
os.environ.setdefault("STORAGE_BACKEND", "local")

import server  # noqa: E402
from auth import issue_token  # noqa: E402
from storage import get_storage  # noqa: E402

client = TestClient(server.app)


def _seed_user(uid: str, name: str, role: str = "student") -> dict[str, str]:
    db = server._v2_db
    db.execute(
        "INSERT OR REPLACE INTO users (id, username, display_name, role, password_hash, student_code, avatar_json, created_at) VALUES (?, ?, ?, ?, 'x', '', '{}', ?)",
        (uid, uid, name, role, datetime.now(timezone.utc).isoformat()),
    )
    db.commit()
    tok = issue_token({"id": uid, "sub": uid, "name": name, "role": role})
    return {"Authorization": f"Bearer {tok}"}


def test_community_profile_and_anonymous_leaderboard():
    hdr_pub = _seed_user("p8_pub_u1", "Nguyen Public", "student")
    hdr_anon = _seed_user("p8_anon_u2", "Tran Anon", "student")

    # Public profile opt-in
    r = client.put("/api/community/profile/me", json={
        "is_public": True, "anonymous_leaderboard": False,
        "bio": "Luyện thi MO-210 & MO-110", "target_exams": ["MO-210", "MO-110"],
    }, headers=hdr_pub)
    assert r.status_code == 200 and r.json()["is_public"] is True

    # Opt-in anonymous leaderboard, private profile
    r2 = client.put("/api/community/profile/me", json={
        "is_public": False, "anonymous_leaderboard": True,
    }, headers=hdr_anon)
    assert r2.status_code == 200 and r2.json()["anonymous_leaderboard"] is True

    # Public profile lookup respects privacy
    assert client.get("/api/community/profiles/p8_pub_u1").status_code == 200
    assert client.get("/api/community/profiles/p8_anon_u2").status_code == 404

    # Seed submitted attempts for weekly leaderboard
    db = server._v2_db
    now = datetime.now(timezone.utc).isoformat()
    db.execute(
        """INSERT OR REPLACE INTO attempts (id, user_id, app, exam_id, mode, status, score_1000, earned_points, max_points, passed, started_at, updated_at, submitted_at)
           VALUES ('att_p8_1', 'p8_pub_u1', 'excel', 'mo210-s1', 'testing', 'submitted', 880, 30, 35, 1, ?, ?, ?)""",
        (now, now, now),
    )
    db.execute(
        """INSERT OR REPLACE INTO attempts (id, user_id, app, exam_id, mode, status, score_1000, earned_points, max_points, passed, started_at, updated_at, submitted_at)
           VALUES ('att_p8_2', 'p8_anon_u2', 'excel', 'mo210-s1', 'testing', 'submitted', 940, 33, 35, 1, ?, ?, ?)""",
        (now, now, now),
    )
    db.commit()

    lb = client.get("/api/community/leaderboard?app=excel&period=week").json()
    items = lb["items"]
    assert len(items) >= 2
    anon_row = next(x for x in items if x["best_score"] == 940)
    assert anon_row["is_anonymous"] is True
    assert anon_row["user_id"] is None
    assert "ẩn danh" in anon_row["display_name"].lower()


def test_exam_library_rating_qa_and_moderation():
    hdr_t = _seed_user("p8_teacher", "Cô Lan", "teacher")
    hdr_s = _seed_user("p8_student", "Minh Anh", "student")

    # Publish exam to community
    pub = client.post("/api/community/exams/mo110-sample-1/publish", json={
        "app": "word",
        "title": "Đề Word MO-110 chuẩn cộng đồng",
        "description": "35 câu thực hành Word Associate",
        "objective_tags": ["MO110.2.2", "MO110.4.2"],
        "is_public": True,
    }, headers=hdr_t)
    assert pub.status_code == 200

    # Rate exam
    rate = client.post("/api/community/exams/mo110-sample-1/rate", json={"rating": 5, "comment": "Rất sát đề thi thật!"}, headers=hdr_s)
    assert rate.status_code == 200 and rate.json()["avg_rating"] == 5.0

    # List filtered by app=word
    listing = client.get("/api/community/exams?app=word&objective=MO110.2.2").json()
    assert any(x["exam_id"] == "mo110-sample-1" and x["avg_rating"] == 5.0 for x in listing["items"])

    # Post Q&A comment, report it, and hide via moderation
    cm = client.post("/api/community/exams/mo110-sample-1/comments", json={"body": "Câu 3 làm thế nào ạ?"}, headers=hdr_s)
    assert cm.status_code == 200
    cid = cm.json()["id"]

    rep = client.post("/api/community/reports", json={"target_type": "comment", "target_id": cid, "reason": "Spam thử nghiệm"}, headers=hdr_t)
    assert rep.status_code == 200
    rid = rep.json()["id"]

    res = client.post(f"/api/community/moderation/reports/{rid}/resolve", json={"action": "hide_target"}, headers=hdr_t)
    assert res.status_code == 200

    comments_after = client.get("/api/community/exams/mo110-sample-1/comments").json()["items"]
    assert all(c["id"] != cid for c in comments_after)


def test_account_deletion_purges_neon_and_b2():
    hdr_del = _seed_user("p8_delete_me", "User To Delete", "student")
    store = get_storage()
    key = store.put_bytes("excel/submissions/p8_delete_me/snap1.xlsx", b"fake-xlsx-bytes")
    assert store.exists(key)

    db = server._v2_db
    now = datetime.now(timezone.utc).isoformat()
    db.execute(
        """INSERT OR REPLACE INTO attempts (id, user_id, app, exam_id, mode, status, score_1000, snapshot_key, started_at, updated_at, submitted_at)
           VALUES ('att_del_1', 'p8_delete_me', 'excel', 'mo210-s1', 'testing', 'submitted', 750, ?, ?, ?, ?)""",
        (key, now, now, now),
    )
    db.commit()

    # Wrong confirmation must fail
    bad = client.request("DELETE", "/api/account/me", json={"confirm": "nope"}, headers=hdr_del)
    assert bad.status_code == 400

    # Correct confirmation deletes both B2 object and DB rows
    ok = client.request("DELETE", "/api/account/me", json={"confirm": "XOA TAI KHOAN"}, headers=hdr_del)
    assert ok.status_code == 200
    data = ok.json()
    assert data["deleted_b2_objects"] >= 1
    assert not store.exists(key)
    assert db.fetchone("SELECT id FROM users WHERE id='p8_delete_me'") is None
    assert db.fetchone("SELECT id FROM attempts WHERE user_id='p8_delete_me'") is None
