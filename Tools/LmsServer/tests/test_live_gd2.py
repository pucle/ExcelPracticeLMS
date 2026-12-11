"""Integration & WebSocket multiplayer tests for GĐ2 (3 players, late join, reconnect, duplicate block, rate limit, timeout)."""
from _wait import wait_status
import json
import os
import shutil
import sys
import tempfile
from datetime import datetime, timedelta, timezone
from pathlib import Path

SERVER_DIR = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SERVER_DIR))


def test_live_game_multiplayer_and_edge_cases():
    w = Path(tempfile.mkdtemp(prefix="ep_gd2_"))
    try:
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
        import migrate
        import server
        server._v2_db = server.init_runtime()
        from fastapi.testclient import TestClient

        # Verify 002 migration rollback & re-apply
        mig_db = db_mod.create_connection(w / "mig2")
        assert migrate.upgrade(mig_db, target="002_live_game") == ["001_lms_core", "002_live_game"]
        assert migrate.downgrade(mig_db, 1) == ["002_live_game"]
        assert migrate.applied_versions(mig_db) == ["001_lms_core"]
        assert migrate.upgrade(mig_db, target="002_live_game") == ["002_live_game"]
        mig_db.conn.close()

        c = TestClient(server.app)
        tok = c.post("/api/lms/auth/login", json={"username": "admin", "password": "pass1234"}).json()["token"]
        adm_hdr = {"Authorization": f"Bearer {tok}"}

        questions = [
            {
                "id": "lq1",
                "title": "Hàm tính tổng?",
                "qType": "mcq_single",
                "points": 1000,
                "payload": {"prompt": "Hàm nào tính tổng?", "options": ["SUM", "AVERAGE", "COUNT", "IF"], "correctIndices": [0]},
            },
            {
                "id": "lq2",
                "title": "Hàm đếm ô không rỗng?",
                "qType": "short_text",
                "points": 1000,
                "payload": {"prompt": "Nhập tên hàm đếm ô không rỗng", "acceptedAnswers": ["COUNTA"]},
            },
            {
                "id": "lq3",
                "title": "Sắp xếp bước tạo Pivot",
                "qType": "order",
                "points": 1000,
                "payload": {"prompt": "Sắp xếp đúng thứ tự", "items": ["Kéo trường", "Chọn vùng", "Insert > PivotTable"], "correctOrder": ["Chọn vùng", "Insert > PivotTable", "Kéo trường"]},
            },
        ]

        # 1. Create room (official mode = False first)
        rm = c.post("/api/live/rooms", headers=adm_hdr, json={
            "title": "Trận test 3 người",
            "mode": "classic",
            "officialMode": False,
            "allowLateJoin": True,
            "settings": {"preset": "classic", "questionTimeSec": 20},
            "questions": questions,
        })
        assert rm.status_code == 200, rm.text
        room_id = rm.json()["roomId"]
        pin = rm.json()["pin"]
        host_token = rm.json()["hostToken"]
        assert len(pin) == 6 and pin.isdigit()

        # 2. Wrong PIN rate-limit check (8 failures -> 429 on 9th)
        for _ in range(8):
            r_bad = c.post("/api/live/rooms/join", json={"pin": "000000", "nickname": "Hacker"})
            assert r_bad.status_code in (400, 404)
        assert c.post("/api/live/rooms/join", json={"pin": "000000", "nickname": "Hacker"}).status_code == 429

        # Reset limiter for clean join from testclient host
        from live_engine import pin_limiter
        pin_limiter.reset("testclient")

        # 3. Player 1 (An) & Player 2 (Bình) join via PIN
        p1 = c.post("/api/live/rooms/join", json={"pin": pin, "nickname": "An", "avatar": {"character": "owl", "color": "#4f46e5"}}).json()
        p2 = c.post("/api/live/rooms/join", json={"pin": pin, "nickname": "Bình", "avatar": {"character": "fox", "color": "#0ea5e9"}}).json()
        p1_hdr = {"Authorization": f"Bearer {p1['playerToken']}"}
        p2_hdr = {"Authorization": f"Bearer {p2['playerToken']}"}

        # Verify answers NOT leaked in room_state & lobby player customization works
        st_p1 = c.get(f"/api/live/rooms/{room_id}/state", headers=p1_hdr).json()
        assert st_p1["status"] == "lobby" and st_p1["playerCount"] == 2
        upd = c.put(f"/api/live/rooms/{room_id}/player", headers=p1_hdr, json={
            "nickname": "An",
            "avatar": {"character": "fox", "accessory": "glasses", "expression": "focus", "color": "#46178f"},
        })
        assert upd.status_code == 200 and upd.json()["me"]["avatar"]["accessory"] == "glasses"

        # 4. WebSocket connection for host & players
        with c.websocket_connect(f"/ws/live/{room_id}?token={host_token}") as ws_host, \
             c.websocket_connect(f"/ws/live/{room_id}?token={p1['playerToken']}") as ws_p1:
            assert ws_host.receive_json()["event"] == "room_state"
            assert ws_p1.receive_json()["event"] == "room_state"

            # Host starts contest -> Q1 opens
            c.post(f"/api/live/rooms/{room_id}/start", headers={"Authorization": f"Bearer {host_token}"})
            ev_start = ws_p1.receive_json()
            assert ev_start["event"] == "contest_started"
            ev_q1 = ws_p1.receive_json()
            assert ev_q1["event"] == "question_started"
            assert "correctIndices" not in ev_q1["data"]["question"]["payload"]

            # P1 answers Q1 right, P2 answers Q1 wrong -> auto-locks because 2/2 answered
            a1 = c.post(f"/api/live/rooms/{room_id}/answer", headers=p1_hdr, json={"questionIndex": 0, "answer": {"index": 0}})
            assert a1.status_code == 200 and a1.json()["isCorrect"] is True and a1.json()["pointsAwarded"] > 0

            # Duplicate submission blocked (409)
            dup = c.post(f"/api/live/rooms/{room_id}/answer", headers=p1_hdr, json={"questionIndex": 0, "answer": {"index": 1}})
            assert dup.status_code in (403, 409)

            a2 = c.post(f"/api/live/rooms/{room_id}/answer", headers=p2_hdr, json={"questionIndex": 0, "answer": {"index": 2}})
            assert a2.status_code == 200 and a2.json()["isCorrect"] is False and a2.json()["pointsAwarded"] == 0

        # Verify answerCounts distribution is present in reveal
        rev_state = wait_status(c, room_id, p1_hdr, "reveal")
        assert rev_state["status"] == "reveal" and rev_state["reveal"]["answerCounts"] == [1, 0, 1, 0]

        # 5. Simulate P1 disconnect & reconnect + Player 3 (Chi) late join on Q2!
        c.post(f"/api/live/rooms/{room_id}/next", headers={"Authorization": f"Bearer {host_token}"})
        p3 = c.post("/api/live/rooms/join", json={"pin": pin, "nickname": "Chi"}).json()
        p3_hdr = {"Authorization": f"Bearer {p3['playerToken']}"}
        assert p3["state"]["status"] == "question" and p3["state"]["currentIndex"] == 1

        # P1 reconnects via WebSocket & receives full synced state for Q2
        with c.websocket_connect(f"/ws/live/{room_id}?token={p1['playerToken']}") as ws_p1_rec:
            rec_state = ws_p1_rec.receive_json()
            assert rec_state["event"] == "room_state"
            assert rec_state["data"]["currentIndex"] == 1
            assert rec_state["data"]["me"]["score"] > 0

        # P1 answers Q2 correctly (streak=2 -> bonus!), P3 answers Q2 correctly, P2 leaves unanswered & host locks (timeout simulation)
        assert c.post(f"/api/live/rooms/{room_id}/answer", headers=p1_hdr, json={"questionIndex": 1, "answer": {"text": "counta"}}).json()["streakBonus"] > 0
        assert c.post(f"/api/live/rooms/{room_id}/answer", headers=p3_hdr, json={"questionIndex": 1, "answer": {"text": "COUNTA"}}).json()["isCorrect"] is True
        c.post(f"/api/live/rooms/{room_id}/lock", headers={"Authorization": f"Bearer {host_token}"})

        # 6. Test late submission after question_ends_at deadline -> 403
        c.post(f"/api/live/rooms/{room_id}/next", headers={"Authorization": f"Bearer {host_token}"})
        db_conn = db_mod.get_db(w / "data")
        past = (datetime.now(timezone.utc) - timedelta(seconds=10)).isoformat()
        db_conn.execute("UPDATE rooms SET question_ends_at = ? WHERE id = ?", (past, room_id))
        db_conn.commit()
        late = c.post(f"/api/live/rooms/{room_id}/answer", headers=p1_hdr, json={"questionIndex": 2, "answer": {"order": ["Chọn vùng", "Insert > PivotTable", "Kéo trường"]}})
        assert late.status_code == 403

        # 7. Host finishes match -> leaderboard ranked correctly (An #1, Chi #2, Bình #3)
        fin = c.post(f"/api/live/rooms/{room_id}/finish", headers={"Authorization": f"Bearer {host_token}"}).json()
        assert fin["status"] == "finished"
        lb_names = [x["nickname"] for x in fin["leaderboard"]]
        assert lb_names == ["An", "Chi", "Bình"]

        # 8. Official mode requires studentName + studentCode
        rm_off = c.post("/api/live/rooms", headers=adm_hdr, json={
            "title": "Thi chính thức", "officialMode": True, "questions": questions,
        }).json()
        assert c.post("/api/live/rooms/join", json={"pin": rm_off["pin"], "nickname": "Test"}).status_code == 400
        assert c.post("/api/live/rooms/join", json={"pin": rm_off["pin"], "nickname": "Test", "studentName": "Lê Test", "studentCode": "SV99"}).status_code == 200
    finally:
        shutil.rmtree(w, ignore_errors=True)
