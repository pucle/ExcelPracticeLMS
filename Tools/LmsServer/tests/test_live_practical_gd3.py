"""Integration tests for GĐ3: mixed quiz + Excel practical Live Game, auto-generated room workbook,
server-side excelpractice-cli grade-task partial scoring, and WebSocket clock sync."""
import json
import os
import shlex
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
SERVER_DIR = Path(__file__).resolve().parents[1]
EXAMS_DIR = ROOT / "AddIn" / "Exams"
CLI_DLL = ROOT / "Tools" / "GradeCli" / "bin" / "Release" / "net8.0" / "excelpractice-cli.dll"

sys.path.insert(0, str(SERVER_DIR))


def test_live_practical_excel_task_end_to_end():
    w = Path(tempfile.mkdtemp(prefix="ep_gd3_"))
    try:
        os.environ.update(
            LMS_DATA=str(w / "data"),
            DATABASE_URL="",
            STORAGE_BACKEND="local",
            ADMIN_TOKEN="adm-secret",
            JWT_SECRET="test-jwt-secret-key-32-chars-minimum",
            BOOTSTRAP_ADMIN_USER="admin",
            BOOTSTRAP_ADMIN_PASS="pass1234",
            EXPRACTICE_CLI=f"dotnet {CLI_DLL}",
            ENABLE_LIVE_GAME="true",
        )
        import db as db_mod
        db_mod.reset_db_cache()
        import server
        server._v2_db = server.init_runtime()
        from fastapi.testclient import TestClient

        c = TestClient(server.app)
        tok = c.post("/api/lms/auth/login", json={"username": "admin", "password": "pass1234"}).json()["token"]
        adm_hdr = {"Authorization": f"Bearer {tok}"}

        # 1. Import real exam JSON (buoi1-nhap-lieu-mini) into Question Bank
        exam_json = json.loads((EXAMS_DIR / "buoi1-nhap-lieu-mini.json").read_text(encoding="utf-8"))
        imp = c.post("/api/lms/questions/import-exam-json", headers=adm_hdr, json={"examJson": exam_json, "pointsPerTask": 1000}).json()
        assert imp["imported"] >= 1
        excel_qid = imp["questions"][0]["id"]  # p1t1: enter A9=Phuc, B9=Saigon, C9=20 (3 checks)

        # Create 1 quiz question + 1 practical excel_task exam set
        q_quiz = c.post("/api/lms/questions", headers=adm_hdr, json={
            "title": "Hàm tính tổng?",
            "qType": "mcq_single",
            "points": 1000,
            "payload": {"options": ["SUM", "COUNT"], "correctIndices": [0]},
        }).json()

        es = c.post("/api/lms/exam-sets", headers=adm_hdr, json={
            "title": "Đề hỗn hợp GĐ3",
            "mode": "live",
            "questionIds": [q_quiz["id"], excel_qid],
        }).json()

        # 2. Create room -> verify server automatically generated a downloadable .xlsx contest workbook
        rm = c.post("/api/live/rooms", headers=adm_hdr, json={
            "examSetId": es["id"],
            "title": "Trận thực hành Excel",
            "mode": "classic",
            "settings": {"preset": "classic", "questionTimeSec": 20, "practicalTimeSec": 90},
        })
        assert rm.status_code == 200, rm.text
        rm_data = rm.json()
        assert rm_data["hasWorkbook"] is True
        room_id, pin, host_tok = rm_data["roomId"], rm_data["pin"], rm_data["hostToken"]

        # 3. 3 players join by PIN
        from live_engine import pin_limiter
        pin_limiter.reset("testclient")
        p1 = c.post("/api/live/rooms/join", json={"pin": pin, "nickname": "FullOk"}).json()
        p2 = c.post("/api/live/rooms/join", json={"pin": pin, "nickname": "Partial"}).json()
        p3 = c.post("/api/live/rooms/join", json={"pin": pin, "nickname": "Blank"}).json()
        p1_hdr = {"Authorization": f"Bearer {p1['playerToken']}"}
        p2_hdr = {"Authorization": f"Bearer {p2['playerToken']}"}
        p3_hdr = {"Authorization": f"Bearer {p3['playerToken']}"}

        # Download room workbook as Player 1
        wb_dl = c.get(f"/api/live/rooms/{room_id}/workbook", headers=p1_hdr)
        assert wb_dl.status_code == 200 and len(wb_dl.content) > 1000
        starter_xlsx = w / "starter.xlsx"
        starter_xlsx.write_bytes(wb_dl.content)

        # WebSocket clock sync ping/pong test
        with c.websocket_connect(f"/ws/live/{room_id}?token={p1['playerToken']}") as ws:
            st_msg = ws.receive_json()
            assert st_msg["event"] == "room_state" and st_msg["data"]["hasWorkbook"] is True
            ws.send_text(json.dumps({"type": "ping", "ts": 123456}))
            pong = ws.receive_json()
            assert pong["event"] == "pong" and "serverNow" in pong

        # 4. Question 1 (Quiz)
        c.post(f"/api/live/rooms/{room_id}/start", headers={"Authorization": f"Bearer {host_tok}"})
        assert c.post(f"/api/live/rooms/{room_id}/answer", headers=p1_hdr, json={"questionIndex": 0, "answer": {"index": 0}}).json()["isCorrect"] is True
        assert c.post(f"/api/live/rooms/{room_id}/answer", headers=p2_hdr, json={"questionIndex": 0, "answer": {"index": 0}}).json()["isCorrect"] is True
        assert c.post(f"/api/live/rooms/{room_id}/answer", headers=p3_hdr, json={"questionIndex": 0, "answer": {"index": 1}}).json()["isCorrect"] is False

        # 5. Question 2 (Practical excel_task)
        q2_state = c.post(f"/api/live/rooms/{room_id}/next", headers={"Authorization": f"Bearer {host_tok}"}).json()
        assert q2_state["question"]["qType"] == "excel_task"
        assert q2_state["question"]["payload"]["sheet"] == "Contacts"

        # Prepare 3 workbooks: full answer, partial (1/3 checks), blank starter
        cli = shlex.split(os.environ["EXPRACTICE_CLI"], posix=os.name != "nt")
        key = json.loads((EXAMS_DIR / "answers" / "buoi1-nhap-lieu-mini.answer.json").read_text(encoding="utf-8"))
        (w / "ans.json").write_text(json.dumps(key["projects"]["p1"]), encoding="utf-8")
        full_xlsx = w / "full.xlsx"
        subprocess.run([*cli, "build-spec", "--spec", str(w / "ans.json"), "--out", str(full_xlsx)], check=True)

        # Partial workbook: only A9 = Phuc (1 of 3 criteria)
        import openpyxl
        partial_xlsx = w / "partial.xlsx"
        shutil.copy2(starter_xlsx, partial_xlsx)
        wb = openpyxl.load_workbook(partial_xlsx)
        wb["Contacts"]["A9"] = "Phuc"
        wb.save(partial_xlsx)

        with open(full_xlsx, "rb") as f1:
            r1 = c.post(f"/api/live/rooms/{room_id}/answer-practical", headers=p1_hdr, data={"questionIndex": 1}, files={"file": ("full.xlsx", f1, "application/octet-stream")})
        assert r1.status_code == 200, r1.text
        j1 = r1.json()
        assert j1["isCorrect"] is True and j1["criteriaPassed"] == 3 and j1["criteriaTotal"] == 3 and j1["pointsAwarded"] > 800

        # Duplicate practical submit blocked (409)
        with open(full_xlsx, "rb") as fdup:
            r_dup = c.post(f"/api/live/rooms/{room_id}/answer-practical", headers=p1_hdr, data={"questionIndex": 1}, files={"file": ("full.xlsx", fdup, "application/octet-stream")})
        assert r_dup.status_code == 409

        with open(partial_xlsx, "rb") as f2:
            r2 = c.post(f"/api/live/rooms/{room_id}/answer-practical", headers=p2_hdr, data={"questionIndex": 1}, files={"file": ("partial.xlsx", f2, "application/octet-stream")})
        assert r2.status_code == 200, r2.text
        j2 = r2.json()
        assert j2["isCorrect"] is False and j2["criteriaPassed"] == 1 and j2["criteriaTotal"] == 3 and 250 <= j2["pointsAwarded"] <= 400

        with open(starter_xlsx, "rb") as f3:
            r3 = c.post(f"/api/live/rooms/{room_id}/answer-practical", headers=p3_hdr, data={"questionIndex": 1}, files={"file": ("starter.xlsx", f3, "application/octet-stream")})
        assert r3.status_code == 200 and r3.json()["pointsAwarded"] == 0

        lb = c.get(f"/api/live/rooms/{room_id}/leaderboard", headers=p1_hdr).json()
        assert [p["nickname"] for p in lb] == ["FullOk", "Partial", "Blank"]
    finally:
        shutil.rmtree(w, ignore_errors=True)
