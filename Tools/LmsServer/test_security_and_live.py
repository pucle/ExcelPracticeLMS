"""Security & Live Game integration tests (Phase 1 & 2 verification).
Run from Tools/LmsServer:
    python -m pytest test_security_and_live.py -v
"""
import os
import shutil
import tempfile
from pathlib import Path

import pytest
from fastapi.testclient import TestClient

_TMP = Path(tempfile.mkdtemp(prefix="ep_sec_test_"))
os.environ["LMS_DATA"] = str(_TMP / "data")
os.environ["JWT_SECRET"] = "test-secret-key-32-chars-minimum!!"
os.environ["ADMIN_TOKEN"] = "adm-secret-token"
os.environ["BOOTSTRAP_ADMIN_USER"] = "admin"
os.environ["BOOTSTRAP_ADMIN_PASS"] = "Admin@12345"
os.environ["ENABLE_LMS_V2"] = "true"
os.environ["ENABLE_LIVE_GAME"] = "true"
os.environ.pop("STUDENT_TOKENS", None)
os.environ.pop("ALLOW_ANON_LEGACY", None)

import server  # noqa: E402
from auth import hash_password, issue_token  # noqa: E402
from db import get_db  # noqa: E402
from live_engine import pin_limiter  # noqa: E402

client = TestClient(server.app)


@pytest.fixture(scope="module", autouse=True)
def cleanup():
    os.environ["LMS_DATA"] = str(_TMP / "data")
    os.environ["JWT_SECRET"] = "test-secret-key-32-chars-minimum!!"
    os.environ["ADMIN_TOKEN"] = "adm-secret-token"
    server.init_runtime()
    yield
    shutil.rmtree(_TMP, ignore_errors=True)


def _create_user(uid: str, username: str, role: str, student_code: str = "") -> str:
    db = get_db()
    db.execute(
        "INSERT OR REPLACE INTO users(id, username, password_hash, role, display_name, student_code, avatar_json, created_at) VALUES(?,?,?,?,?,?,?,?)",
        (uid, username, hash_password("Pass123!"), role, username.title(), student_code, "{}", "2026-01-01T00:00:00Z"),
    )
    db.commit()
    return issue_token({"id": uid, "username": username, "role": role, "displayName": username.title(), "studentCode": student_code})


def test_legacy_assignments_requires_auth():
    r = client.get("/api/assignments")
    assert r.status_code == 401


def test_student_overview_requires_auth_and_isolates_student():
    assert client.get("/api/lms/student/overview?studentCode=SV001").status_code == 401
    stu_tok = _create_user("u_stu1", "sv001", "student", "SV001")
    r = client.get("/api/lms/student/overview?studentCode=SV999", headers={"Authorization": f"Bearer {stu_tok}"})
    assert r.status_code == 200
    # Even though query asked for SV999, server must scope to SV001's own overview without error


def test_live_profile_requires_auth():
    assert client.get("/api/live/profile?studentKey=abc").status_code == 401
    assert client.put("/api/live/profile", json={"studentKey": "abc", "displayName": "Hacker"}).status_code == 401


def test_cross_host_isolation_and_sync_reveal_gating_and_duplicate_block():
    t1 = _create_user("u_t1", "teacher1", "teacher")
    t2 = _create_user("u_t2", "teacher2", "teacher")
    h1 = {"Authorization": f"Bearer {t1}"}
    h2 = {"Authorization": f"Bearer {t2}"}

    # Teacher 1 creates a synchronous live quiz room
    r = client.post(
        "/api/live/rooms",
        headers=h1,
        json={
            "title": "Test Sync Room",
            "mode": "classic",
            "roomType": "live_quiz",
            "settings": {"questionTimeSec": 30, "countdownSec": 0, "introSec": 0},
            "questions": [
                {
                    "id": "q1",
                    "title": "Hàm tính tổng",
                    "qType": "mcq_single",
                    "points": 1000,
                    "payload": {
                        "prompt": "Hàm tính tổng là gì?",
                        "options": ["SUM", "COUNT", "AVG", "MAX"],
                        "correctIndices": [0],
                        "explanation": "SUM tính tổng.",
                    },
                }
            ],
        },
    )
    assert r.status_code == 200, r.text
    room = r.json()
    room_id = room["roomId"]
    pin = room["pin"]

    # Teacher 2 cannot start, lock, or view report of Teacher 1's room
    assert client.post(f"/api/live/rooms/{room_id}/start", headers=h2).status_code == 403
    assert client.post(f"/api/live/rooms/{room_id}/lock", headers=h2).status_code == 403
    assert client.get(f"/api/live/rooms/{room_id}/report", headers=h2).status_code == 403

    # 2 players join
    p1 = client.post("/api/live/rooms/join", json={"pin": pin, "nickname": "An"}).json()
    p2 = client.post("/api/live/rooms/join", json={"pin": pin, "nickname": "Binh"}).json()
    p1_hdr = {"Authorization": f"Bearer {p1['playerToken']}"}
    p2_hdr = {"Authorization": f"Bearer {p2['playerToken']}"}

    # Teacher 1 starts question 0
    st = client.post(f"/api/live/rooms/{room_id}/start", headers=h1).json()
    assert st["status"] == "question"
    assert "correctIndices" not in (st["question"]["payload"] or {})

    # Player 1 submits right answer -> must NOT leak isCorrect or pointsAwarded before reveal!
    sub1 = client.post(f"/api/live/rooms/{room_id}/answer", headers=p1_hdr, json={"questionIndex": 0, "answer": {"index": 0}})
    assert sub1.status_code == 200, sub1.text
    body1 = sub1.json()
    assert body1.get("ok") is True
    assert body1.get("locked") is True
    assert "isCorrect" not in body1
    assert "pointsAwarded" not in body1

    # Duplicate submit by Player 1 -> 409 Conflict
    dup1 = client.post(f"/api/live/rooms/{room_id}/answer", headers=p1_hdr, json={"questionIndex": 0, "answer": {"index": 1}})
    assert dup1.status_code == 409

    # Fetching room state while question is still open must NOT leak isCorrect
    mid_state = client.get(f"/api/live/rooms/{room_id}/state", headers=p1_hdr).json()
    assert mid_state["status"] == "question"
    assert mid_state["reveal"] is None
    assert mid_state["myAnswer"]["locked"] is True
    assert "isCorrect" not in mid_state["myAnswer"]

    # Host locks question -> now reveal & graded myAnswer are available
    locked = client.post(f"/api/live/rooms/{room_id}/lock", headers=h1).json()
    assert locked["status"] == "reveal"
    assert locked["reveal"]["correctIndices"] == [0]

    after_state = client.get(f"/api/live/rooms/{room_id}/state", headers=p1_hdr).json()
    assert after_state["status"] == "reveal"
    assert after_state["myAnswer"]["isCorrect"] is True
    assert after_state["myAnswer"]["pointsAwarded"] > 0

    # Clean up p2 unused warning
    assert p2_hdr


def test_pin_rate_limiting():
    pin_limiter.reset("testclient")
    for _ in range(8):
        r = client.post("/api/live/rooms/join", json={"pin": "000000", "nickname": "Guest"})
        assert r.status_code == 404
    r9 = client.post("/api/live/rooms/join", json={"pin": "000000", "nickname": "Guest"})
    assert r9.status_code == 429
    pin_limiter.reset("testclient")


def test_acceptance_multiplayer_ws_disconnect_reload_double_submit():
    """Nghiệm thu: 1 host + 3 người chơi qua WebSocket, đo RTT, ngắt mạng giữa trận, tải lại trang, nộp 2 lần."""
    import time

    host_tok = _create_user("u_acc_host", "acchost", "teacher")
    hh = {"Authorization": f"Bearer {host_tok}"}
    room = client.post(
        "/api/live/rooms",
        headers=hh,
        json={
            "title": "Nghiệm thu Live",
            "mode": "classic",
            "roomType": "live_quiz",
            "settings": {"questionTimeSec": 25, "countdownSec": 0, "introSec": 0},
            "questions": [
                {
                    "id": "qa1",
                    "title": "Hàm trung bình",
                    "qType": "mcq_single",
                    "points": 1000,
                    "payload": {
                        "prompt": "Hàm tính trung bình cộng?",
                        "options": ["AVERAGE", "SUM", "MIN", "MAX"],
                        "correctIndices": [0],
                        "explanation": "AVERAGE tính trung bình cộng.",
                    },
                }
            ],
        },
    ).json()
    rid, pin = room["roomId"], room["pin"]

    p1 = client.post("/api/live/rooms/join", json={"pin": pin, "nickname": "P1"}).json()
    p2 = client.post("/api/live/rooms/join", json={"pin": pin, "nickname": "P2"}).json()
    p3 = client.post("/api/live/rooms/join", json={"pin": pin, "nickname": "P3"}).json()

    with client.websocket_connect(f"/ws/live/{rid}?token={host_tok}") as ws_host, \
         client.websocket_connect(f"/ws/live/{rid}?token={p1['playerToken']}") as ws_p1, \
         client.websocket_connect(f"/ws/live/{rid}?token={p2['playerToken']}") as ws_p2, \
         client.websocket_connect(f"/ws/live/{rid}?token={p3['playerToken']}") as ws_p3:

        assert ws_host.receive_json()["event"] == "room_state"
        assert ws_p1.receive_json()["event"] == "room_state"
        assert ws_p2.receive_json()["event"] == "room_state"
        assert ws_p3.receive_json()["event"] == "room_state"

        # Measure WebSocket ping/pong RTT
        t0 = time.perf_counter()
        ws_p1.send_json({"type": "ping", "ts": int(time.time() * 1000)})
        while True:
            ev = ws_p1.receive_json()
            if ev.get("event") == "pong":
                break
        rtt_ms = (time.perf_counter() - t0) * 1000
        assert rtt_ms < 2000

        # Host starts question
        assert client.post(f"/api/live/rooms/{rid}/start", headers=hh).status_code == 200

        # P1 answers right, then attempts duplicate submit -> 409
        r1 = client.post(f"/api/live/rooms/{rid}/answer", headers={"Authorization": f"Bearer {p1['playerToken']}"}, json={"questionIndex": 0, "answer": {"index": 0}})
        assert r1.status_code == 200 and "isCorrect" not in r1.json()
        r1_dup = client.post(f"/api/live/rooms/{rid}/answer", headers={"Authorization": f"Bearer {p1['playerToken']}"}, json={"questionIndex": 0, "answer": {"index": 1}})
        assert r1_dup.status_code == 409

        # P2 disconnects mid-match!
        ws_p2.close()

        # P2 reloads page (REST state recovery) & reconnects WS
        reloaded = client.get(f"/api/live/rooms/{rid}/state", headers={"Authorization": f"Bearer {p2['playerToken']}"}).json()
        assert reloaded["status"] == "question"
        assert reloaded["currentIndex"] == 0
        assert reloaded["myAnswer"] is None

        with client.websocket_connect(f"/ws/live/{rid}?token={p2['playerToken']}") as ws_p2_re:
            re_ev = ws_p2_re.receive_json()
            assert re_ev["event"] == "room_state"
            assert re_ev["data"]["status"] == "question"

            # P2 answers wrong, P3 answers right
            assert client.post(f"/api/live/rooms/{rid}/answer", headers={"Authorization": f"Bearer {p2['playerToken']}"}, json={"questionIndex": 0, "answer": {"index": 2}}).status_code == 200
            assert client.post(f"/api/live/rooms/{rid}/answer", headers={"Authorization": f"Bearer {p3['playerToken']}"}, json={"questionIndex": 0, "answer": {"index": 0}}).status_code == 200

            # Host locks (or auto-lock already locked)
            locked = client.post(f"/api/live/rooms/{rid}/lock", headers=hh).json()
            assert locked["status"] == "reveal"

            # Verify P1 got points, P2 got 0, P3 got points
            lb = {r["id"]: r for r in locked["leaderboard"]}
            assert lb[p1["playerId"]]["score"] > 0
            assert lb[p2["playerId"]]["score"] == 0
            assert lb[p3["playerId"]]["score"] > 0

        # Finish contest
        fin = client.post(f"/api/live/rooms/{rid}/finish", headers=hh).json()
        assert fin["status"] == "finished"


def test_phase4_self_authoring_templates_xlsx_import_and_retry_wrong():
    """Phase 4: Học viên tự ra đề (mặc định riêng tư, chặn public 403), nhập .xlsx báo lỗi từng dòng, dùng mẫu Add-in, tự làm & làm lại câu sai."""
    stu_tok = _create_user("u_p4_stu", "sv_p4", "student", "SVP4")
    sh = {"Authorization": f"Bearer {stu_tok}"}

    # 1. Student cannot create public exam set -> 403
    r_pub = client.post(
        "/api/lms/self/exam-sets",
        headers=sh,
        json={"title": "Public hack", "visibility": "public", "questions": []},
    )
    assert r_pub.status_code == 403

    # 2. Student creates private exam set with 2 questions
    r_set = client.post(
        "/api/lms/self/exam-sets",
        headers=sh,
        json={
            "title": "Đề tự ôn tập",
            "mode": "practice",
            "durationMinutes": 10,
            "questions": [
                {
                    "title": "Hàm SUM",
                    "qType": "mcq_single",
                    "topicTag": "Cơ bản",
                    "difficulty": "easy",
                    "points": 100,
                    "payload": {"prompt": "Tính tổng?", "options": ["SUM", "MIN"], "correctIndices": [0], "explanation": "SUM"},
                },
                {
                    "title": "Hàm COUNTA",
                    "qType": "short_text",
                    "topicTag": "Thống kê",
                    "difficulty": "medium",
                    "points": 100,
                    "payload": {"prompt": "Đếm ô không rỗng?", "acceptedAnswers": ["COUNTA"], "explanation": "COUNTA"},
                },
            ],
        },
    )
    assert r_set.status_code == 200, r_set.text
    es = r_set.json()
    assert es["visibility"] == "private"
    assert es["questionCount"] == 2

    # 3. Start attempt -> answer Q1 right, Q2 wrong -> submit
    att = client.post("/api/lms/self/attempts/start", headers=sh, json={"examSetId": es["id"]}).json()
    q1_id, q2_id = att["questions"][0]["id"], att["questions"][1]["id"]
    sub = client.post(
        f"/api/lms/self/attempts/{att['attemptId']}/submit",
        headers=sh,
        json={"answers": {q1_id: {"index": 0}, q2_id: {"text": "COUNT"}}},
    ).json()
    assert sub["correctCount"] == 1
    assert sub["wrongCount"] == 1

    # 4. Retry wrong questions only -> must return only Q2!
    retry = client.post(
        "/api/lms/self/attempts/start",
        headers=sh,
        json={"examSetId": es["id"], "wrongOnlyFromAttemptId": att["attemptId"]},
    ).json()
    assert len(retry["questions"]) == 1
    assert retry["questions"][0]["id"] == q2_id

    # 5. Bundled Add-in sample templates (3 sample exams from excel-practice-live-mau (2))
    tpls = client.get("/api/lms/self/addin-templates", headers=sh).json()
    assert len(tpls["sampleExams"]) == 3
    cloned = client.post(f"/api/lms/self/addin-templates/{tpls['sampleExams'][0]['id']}/clone", headers=sh).json()
    assert cloned["ok"] is True and cloned["questionCount"] == 8

    # 6. Bulk import .xlsx template download + upload with valid & invalid rows
    tpl_xlsx = client.get("/api/lms/self/import-template.xlsx", headers=sh)
    assert tpl_xlsx.status_code == 200 and tpl_xlsx.content.startswith(b"PK")
    imp = client.post(
        "/api/lms/self/import-xlsx",
        headers=sh,
        files={"file": ("mau.xlsx", tpl_xlsx.content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")},
    ).json()
    assert len(imp["imported"]) == 4 and len(imp["rowErrors"]) == 0

    # Invalid CSV row reports exact row number
    bad_csv = "LoaiCau,CauHoi,DapAnA,DapAnB,DapAnC,DapAnD,DapAnDung,ChuDe,DoKho,Diem,GiaiThich\nwrong_type,Test,A,B,,,A,T,easy,100,\n"
    imp_bad = client.post(
        "/api/lms/self/import-xlsx",
        headers=sh,
        files={"file": ("bad.csv", bad_csv.encode("utf-8"), "text/csv")},
    ).json()
    assert len(imp_bad["rowErrors"]) == 1 and imp_bad["rowErrors"][0]["row"] == 2
