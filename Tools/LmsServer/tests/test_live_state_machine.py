"""Tests for the upgraded Live Quiz state machine: countdown -> intro -> answering -> pause/resume -> reveal -> leaderboard."""
from _wait import wait_status
import os
import sys
import tempfile
import time
from pathlib import Path

SERVER_DIR = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SERVER_DIR))


def test_state_machine_countdown_intro_pause_skip_and_no_leak():
    w = Path(tempfile.mkdtemp(prefix="ep_sm_"))
    os.environ.update(
        LMS_DATA=str(w / "data"),
        DATABASE_URL="",
        STORAGE_BACKEND="local",
        ADMIN_TOKEN="adm-secret",
        JWT_SECRET="test-jwt-secret-key-32-chars-minimum",
        BOOTSTRAP_ADMIN_USER="admin",
        BOOTSTRAP_ADMIN_PASS="pass1234",
        ENABLE_LIVE_GAME="true",
    )
    import db as db_mod
    db_mod.reset_db_cache()
    import server
    server._v2_db = server.init_runtime()
    from fastapi.testclient import TestClient
    from live_engine import pin_limiter

    c = TestClient(server.app)
    tok = c.post("/api/lms/auth/login", json={"username": "admin", "password": "pass1234"}).json()["token"]
    adm_hdr = {"Authorization": f"Bearer {tok}"}

    questions = [
        {
            "id": "sm_q1",
            "title": "Câu 1",
            "qType": "mcq_single",
            "points": 1000,
            "payload": {
                "prompt": "Chọn A",
                "options": ["A", "B", "C", "D"],
                "correctIndices": [0],
                "explanation": "A đúng",
            },
        },
        {
            "id": "sm_q2",
            "title": "Câu 2",
            "qType": "short_text",
            "points": 1000,
            "payload": {
                "prompt": "Nhập OK",
                "acceptedAnswers": ["OK"],
            },
        },
    ]

    rm = c.post(
        "/api/live/rooms",
        headers=adm_hdr,
        json={
            "title": "SM Test",
            "mode": "classic",
            "questions": questions,
            "settings": {"preset": "classic", "questionTimeSec": 20, "countdownSec": 1, "introSec": 1},
        },
    )
    assert rm.status_code == 200
    room_id = rm.json()["roomId"]
    pin = rm.json()["pin"]

    pin_limiter.reset("testclient")
    p1 = c.post("/api/live/rooms/join", json={"pin": pin, "nickname": "P1"}).json()
    p1_hdr = {"Authorization": f"Bearer {p1['playerToken']}"}

    # Start -> countdown
    st = c.post(f"/api/live/rooms/{room_id}/start", headers=adm_hdr).json()
    assert st["status"] == "countdown"
    assert st["reveal"] is None

    # Wait for countdown -> intro (1s)
    time.sleep(1.25)
    st_intro = c.get(f"/api/live/rooms/{room_id}/state", headers=p1_hdr).json()
    assert st_intro["status"] == "intro"
    assert st_intro["question"] is not None
    assert "correctIndices" not in (st_intro["question"].get("payload") or {})
    assert st_intro["reveal"] is None

    # Submitting during intro is rejected
    bad_sub = c.post(
        f"/api/live/rooms/{room_id}/answer",
        headers=p1_hdr,
        json={"questionIndex": 0, "answer": {"index": 0}},
    )
    assert bad_sub.status_code == 403

    # Wait for intro -> question (1s)
    time.sleep(1.25)
    st_q = c.get(f"/api/live/rooms/{room_id}/state", headers=p1_hdr).json()
    assert st_q["status"] == "question"
    assert "correctIndices" not in (st_q["question"].get("payload") or {})

    # Pause & Resume
    paused = c.post(f"/api/live/rooms/{room_id}/pause", headers=adm_hdr).json()
    assert paused["paused"] is True
    assert paused["pausedRemainingMs"] > 0

    paused_sub = c.post(
        f"/api/live/rooms/{room_id}/answer",
        headers=p1_hdr,
        json={"questionIndex": 0, "answer": {"index": 0}},
    )
    assert paused_sub.status_code == 403

    resumed = c.post(f"/api/live/rooms/{room_id}/resume", headers=adm_hdr).json()
    assert resumed["paused"] is False

    # Submit answer -> auto-lock (since only 1 active player) -> reveal
    ok_sub = c.post(
        f"/api/live/rooms/{room_id}/answer",
        headers=p1_hdr,
        json={"questionIndex": 0, "answer": {"index": 0}},
    )
    assert ok_sub.status_code == 200
    assert ok_sub.json()["isCorrect"] is True

    st_rev = wait_status(c, room_id, p1_hdr, "reveal")
    assert st_rev["status"] == "reveal"
    assert st_rev["reveal"]["correctIndices"] == [0]
    assert st_rev["reveal"]["fastestPlayer"]["nickname"] == "P1"
    assert st_rev["reveal"]["correctRate"] == 100

    # Toggle leaderboard
    st_lb = c.post(f"/api/live/rooms/{room_id}/leaderboard", headers=adm_hdr).json()
    assert st_lb["status"] == "leaderboard"

    # Skip to next question -> intro -> finish
    st_skip = c.post(f"/api/live/rooms/{room_id}/skip", headers=adm_hdr).json()
    assert st_skip["currentIndex"] == 1
    assert st_skip["status"] == "intro"

    fin = c.post(f"/api/live/rooms/{room_id}/finish", headers=adm_hdr).json()
    assert fin["status"] == "finished"


def test_mode_separation_and_004_migration():
    w = Path(tempfile.mkdtemp(prefix="ep_msep_"))
    os.environ.update(
        LMS_DATA=str(w / "data"),
        DATABASE_URL="",
        STORAGE_BACKEND="local",
        ADMIN_TOKEN="adm-secret",
        JWT_SECRET="test-jwt-secret-key-32-chars-minimum",
        BOOTSTRAP_ADMIN_USER="admin",
        BOOTSTRAP_ADMIN_PASS="pass1234",
        ENABLE_LIVE_GAME="true",
        ENABLE_PRACTICE_LIVE="true",
    )
    import db as db_mod
    db_mod.reset_db_cache()
    import migrate
    import server
    server._v2_db = server.init_runtime()
    from fastapi.testclient import TestClient
    from live_engine import pin_limiter

    mig_db = db_mod.create_connection(w / "mig4")
    assert migrate.upgrade(mig_db, target="004_practice_live") == [
        "001_lms_core",
        "002_live_game",
        "003_profiles_and_reports",
        "004_practice_live",
    ]
    assert migrate.downgrade(mig_db, 1) == ["004_practice_live"]
    assert migrate.upgrade(mig_db, target="004_practice_live") == ["004_practice_live"]
    mig_db.conn.close()

    c = TestClient(server.app)
    tok = c.post("/api/lms/auth/login", json={"username": "admin", "password": "pass1234"}).json()["token"]
    adm_hdr = {"Authorization": f"Bearer {tok}"}

    q_quiz = {"id": "qz1", "title": "Quiz", "qType": "mcq_single", "points": 1000, "payload": {"options": ["A", "B"], "correctIndices": [0]}}
    q_prac = {"id": "pr1", "title": "Prac", "qType": "excel_task", "points": 1000, "payload": {"sheet": "S1", "prompt": "Do S1"}, "graderSpec": {"checks": []}}

    # live_quiz rejects excel_task
    r_bad_lq = c.post("/api/live/rooms", headers=adm_hdr, json={"title": "LQ", "roomType": "live_quiz", "questions": [q_prac]})
    assert r_bad_lq.status_code == 400

    # practice_live rejects quiz question
    r_bad_pl = c.post("/api/live/rooms", headers=adm_hdr, json={"title": "PL", "roomType": "practice_live", "questions": [q_quiz]})
    assert r_bad_pl.status_code == 400

    # Create valid practice_live room
    r_ok_pl = c.post("/api/live/rooms", headers=adm_hdr, json={"title": "PL", "roomType": "practice_live", "questions": [q_prac]})
    assert r_ok_pl.status_code == 200
    pin_pl = r_ok_pl.json()["pin"]
    assert r_ok_pl.json()["roomType"] == "practice_live"

    pin_limiter.reset("testclient")
    # Joining practice_live room with expectedRoomType=live_quiz -> 400
    r_wrong_client = c.post("/api/live/rooms/join", json={"pin": pin_pl, "nickname": "WebUser", "expectedRoomType": "live_quiz"})
    assert r_wrong_client.status_code == 400

    # Joining practice_live room with expectedRoomType=practice_live -> 200
    r_ok_client = c.post("/api/live/rooms/join", json={"pin": pin_pl, "nickname": "AddInUser", "expectedRoomType": "practice_live"})
    assert r_ok_client.status_code == 200
