"""Tests for GĐ5: student profile unlocks, match badges, post-match reports + CSV export, and anti-cheat checks."""
import os
import shutil
import sys
import tempfile
from pathlib import Path

SERVER_DIR = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SERVER_DIR))

QUESTIONS = [
    {"id": "q1", "title": "Easy Q", "qType": "mcq_single", "points": 1000, "payload": {"options": ["A", "B"], "correctIndices": [0]}},
    {"id": "q2", "title": "Hard Q", "qType": "mcq_single", "points": 1000, "payload": {"options": ["A", "B"], "correctIndices": [1]}},
]


def test_gd5_profiles_badges_reports_and_anticheat():
    w = Path(tempfile.mkdtemp(prefix="ep_gd5_"))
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
        from live_engine import pin_limiter
        pin_limiter.reset("testclient")

        # Verify 003 migration upgrade + rollback
        mig_db = db_mod.create_connection(w / "mig3")
        assert migrate.upgrade(mig_db, target="003_profiles_and_reports") == ["001_lms_core", "002_live_game", "003_profiles_and_reports"]
        assert migrate.downgrade(mig_db, 1) == ["003_profiles_and_reports"]
        assert migrate.upgrade(mig_db, target="003_profiles_and_reports") == ["003_profiles_and_reports"]
        mig_db.conn.close()

        from fastapi.testclient import TestClient
        c = TestClient(server.app)
        tok = c.post("/api/lms/auth/login", json={"username": "admin", "password": "pass1234"}).json()["token"]
        hdr = {"Authorization": f"Bearer {tok}"}

        # 1. Profile starts locked for 'crown'; equipping locked item -> 403
        prof0 = c.get("/api/live/profile?studentKey=SV100").json()
        assert "owl" in prof0["unlocked"] and "crown" not in prof0["unlocked"]
        assert c.put("/api/live/profile", json={
            "studentKey": "SV100", "avatar": {"character": "owl", "color": "#4f46e5", "accessory": "crown", "expression": "happy"}
        }).status_code == 403

        # 2. Play a match where SV100 wins (#1 with >=1000 pts and streak=2)
        rm = c.post("/api/live/rooms", headers=hdr, json={
            "title": "GĐ5 Match", "mode": "classic", "officialMode": True,
            "questions": [
                *QUESTIONS,
                {"id": "q3", "title": "Prac", "qType": "excel_task", "points": 1000, "payload": {"sheet": "Contacts"}, "graderSpec": {"id": "t1", "checks": []}},
            ],
        }).json()
        rid, pin, htok = rm["roomId"], rm["pin"], rm["hostToken"]
        p1 = c.post("/api/live/rooms/join", json={"pin": pin, "nickname": "Winner", "studentName": "An", "studentCode": "SV100"}).json()
        p2 = c.post("/api/live/rooms/join", json={"pin": pin, "nickname": "Runner", "studentName": "Binh", "studentCode": "SV200"}).json()
        p1h = {"Authorization": f"Bearer {p1['playerToken']}"}
        p2h = {"Authorization": f"Bearer {p2['playerToken']}"}

        c.post(f"/api/live/rooms/{rid}/start", headers={"Authorization": f"Bearer {htok}"})
        c.post(f"/api/live/rooms/{rid}/answer", headers=p1h, json={"questionIndex": 0, "answer": {"index": 0}})
        c.post(f"/api/live/rooms/{rid}/answer", headers=p2h, json={"questionIndex": 0, "answer": {"index": 0}})

        c.post(f"/api/live/rooms/{rid}/next", headers={"Authorization": f"Bearer {htok}"})
        c.post(f"/api/live/rooms/{rid}/answer", headers=p1h, json={"questionIndex": 1, "answer": {"index": 1}})
        c.post(f"/api/live/rooms/{rid}/answer", headers=p2h, json={"questionIndex": 1, "answer": {"index": 0}})

        # 3. Anti-cheat: uploading garbage bytes as workbook on Q3 -> 400 + audit log
        c.post(f"/api/live/rooms/{rid}/next", headers={"Authorization": f"Bearer {htok}"})
        bad_wb = c.post(f"/api/live/rooms/{rid}/answer-practical", headers=p1h, data={"questionIndex": 2}, files={"file": ("fake.xlsx", b"not-a-zip-file" * 20, "application/octet-stream")})
        assert bad_wb.status_code == 400

        # Finish match -> badges & profile unlocks updated
        fin = c.post(f"/api/live/rooms/{rid}/finish", headers={"Authorization": f"Bearer {htok}"}).json()
        badge_ids = {b["id"] for b in fin["badges"]}
        assert {"champion", "fastest", "longest_streak", "most_accurate"}.issubset(badge_ids)

        prof1 = c.get("/api/live/profile?studentKey=SV100").json()
        assert prof1["wins"] == 1 and "crown" in prof1["unlocked"] and "hat" in prof1["unlocked"] and "rocket" in prof1["unlocked"]
        assert c.put("/api/live/profile", json={
            "studentKey": "SV100", "avatar": {"character": "rocket", "color": "#0ea5e9", "accessory": "crown", "expression": "happy"}
        }).status_code == 200

        # 4. Post-match report + CSV export + audit trail
        rep = c.get(f"/api/live/rooms/{rid}/report", headers=hdr).json()
        assert len(rep["questionStats"]) == 3
        assert any(a["action"] == "workbook_verification_failed" for a in rep["auditEvents"])
        csv_res = c.get(f"/api/live/rooms/{rid}/report.csv", headers=hdr)
        assert csv_res.status_code == 200 and "SV100" in csv_res.text and "Winner" in csv_res.text
    finally:
        shutil.rmtree(w, ignore_errors=True)
