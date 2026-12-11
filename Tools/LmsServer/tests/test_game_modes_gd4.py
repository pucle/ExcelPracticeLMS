"""Tests for all 5 additional GameModes in GĐ4: self_paced, team_pk, pvp_1v1, race, survival."""
from _wait import wait_status
import os
import shutil
import sys
import tempfile
from pathlib import Path

SERVER_DIR = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SERVER_DIR))

QUESTIONS = [
    {"id": "q1", "title": "Q1", "qType": "mcq_single", "points": 1000, "payload": {"options": ["A", "B"], "correctIndices": [0]}},
    {"id": "q2", "title": "Q2", "qType": "mcq_single", "points": 1000, "payload": {"options": ["A", "B"], "correctIndices": [1]}},
]


def _setup(w: Path):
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
    from live_engine import pin_limiter
    pin_limiter.reset("testclient")
    from fastapi.testclient import TestClient
    c = TestClient(server.app)
    tok = c.post("/api/lms/auth/login", json={"username": "admin", "password": "pass1234"}).json()["token"]
    return c, {"Authorization": f"Bearer {tok}"}


def test_self_paced_and_race():
    w = Path(tempfile.mkdtemp(prefix="ep_gd4_sp_"))
    try:
        c, hdr = _setup(w)
        for mode in ("self_paced", "race"):
            rm = c.post("/api/live/rooms", headers=hdr, json={"title": mode, "mode": mode, "questions": QUESTIONS}).json()
            rid, pin, htok = rm["roomId"], rm["pin"], rm["hostToken"]
            p1 = c.post("/api/live/rooms/join", json={"pin": pin, "nickname": "Fast"}).json()
            p2 = c.post("/api/live/rooms/join", json={"pin": pin, "nickname": "Slow"}).json()
            p1h = {"Authorization": f"Bearer {p1['playerToken']}"}
            p2h = {"Authorization": f"Bearer {p2['playerToken']}"}

            st = c.post(f"/api/live/rooms/{rid}/start", headers={"Authorization": f"Bearer {htok}"}).json()
            assert st["isSynchronous"] is False

            # Fast completes Q1 & Q2 before Slow even answers Q1
            r1 = c.post(f"/api/live/rooms/{rid}/answer", headers=p1h, json={"questionIndex": 0, "answer": {"index": 0}}).json()
            assert r1["nextQuestion"]["index"] == 1 and r1["playerFinished"] is False
            r2 = c.post(f"/api/live/rooms/{rid}/answer", headers=p1h, json={"questionIndex": 1, "answer": {"index": 1}}).json()
            assert r2["playerFinished"] is True
            if mode == "race":
                assert r2["modeSummary"]["track"][0]["progressPct"] == 100

            # Slow still answers Q1 (index 0) independently
            s1 = c.post(f"/api/live/rooms/{rid}/answer", headers=p2h, json={"questionIndex": 0, "answer": {"index": 1}}).json()
            assert s1["isCorrect"] is False and s1["nextQuestion"]["index"] == 1
            s2 = c.post(f"/api/live/rooms/{rid}/answer", headers=p2h, json={"questionIndex": 1, "answer": {"index": 1}}).json()
            assert s2["playerFinished"] is True

            # Room auto-finishes once all players finish
            final = c.get(f"/api/live/rooms/{rid}/state", headers=p1h).json()
            assert final["status"] == "finished"
    finally:
        shutil.rmtree(w, ignore_errors=True)


def test_team_pk_and_pvp_1v1_and_survival():
    w = Path(tempfile.mkdtemp(prefix="ep_gd4_modes_"))
    try:
        c, hdr = _setup(w)

        # 1. Team PK
        rm_t = c.post("/api/live/rooms", headers=hdr, json={
            "title": "PK", "mode": "team_pk", "settings": {"teamCount": 2, "teamScoring": "avg"}, "questions": QUESTIONS,
        }).json()
        rid, pin, htok = rm_t["roomId"], rm_t["pin"], rm_t["hostToken"]
        p1 = c.post("/api/live/rooms/join", json={"pin": pin, "nickname": "T1"}).json()
        p2 = c.post("/api/live/rooms/join", json={"pin": pin, "nickname": "T2"}).json()
        p3 = c.post("/api/live/rooms/join", json={"pin": pin, "nickname": "T3"}).json()
        assert p1["player"]["teamId"] != p2["player"]["teamId"]
        c.post(f"/api/live/rooms/{rid}/teams", headers={"Authorization": f"Bearer {htok}"}, json={
            "assignments": {p1["playerId"]: "team_1", p2["playerId"]: "team_2", p3["playerId"]: "team_2"}
        })
        c.post(f"/api/live/rooms/{rid}/start", headers={"Authorization": f"Bearer {htok}"})
        c.post(f"/api/live/rooms/{rid}/answer", headers={"Authorization": f"Bearer {p1['playerToken']}"}, json={"questionIndex": 0, "answer": {"index": 0}})
        c.post(f"/api/live/rooms/{rid}/answer", headers={"Authorization": f"Bearer {p2['playerToken']}"}, json={"questionIndex": 0, "answer": {"index": 1}})
        c.post(f"/api/live/rooms/{rid}/answer", headers={"Authorization": f"Bearer {p3['playerToken']}"}, json={"questionIndex": 0, "answer": {"index": 1}})
        st_t = c.get(f"/api/live/rooms/{rid}/state", headers={"Authorization": f"Bearer {htok}"}).json()
        assert st_t["modeSummary"]["teams"][0]["teamId"] == "team_1"

        # 2. PvP 1v1 Bracket (4 players -> 2 matches -> 2 winners -> Final -> 1 champion)
        rm_p = c.post("/api/live/rooms", headers=hdr, json={"title": "PvP", "mode": "pvp_1v1", "questions": QUESTIONS}).json()
        prid, ppin, phtok = rm_p["roomId"], rm_p["pin"], rm_p["hostToken"]
        players = [c.post("/api/live/rooms/join", json={"pin": ppin, "nickname": f"P{i}"}).json() for i in range(4)]
        c.post(f"/api/live/rooms/{prid}/start", headers={"Authorization": f"Bearer {phtok}"})
        # P0 beats P1; P2 beats P3
        c.post(f"/api/live/rooms/{prid}/answer", headers={"Authorization": f"Bearer {players[0]['playerToken']}"}, json={"questionIndex": 0, "answer": {"index": 0}})
        c.post(f"/api/live/rooms/{prid}/answer", headers={"Authorization": f"Bearer {players[1]['playerToken']}"}, json={"questionIndex": 0, "answer": {"index": 1}})
        c.post(f"/api/live/rooms/{prid}/answer", headers={"Authorization": f"Bearer {players[2]['playerToken']}"}, json={"questionIndex": 0, "answer": {"index": 0}})
        c.post(f"/api/live/rooms/{prid}/answer", headers={"Authorization": f"Bearer {players[3]['playerToken']}"}, json={"questionIndex": 0, "answer": {"index": 1}})
        rnd2 = c.post(f"/api/live/rooms/{prid}/pvp-next-round", headers={"Authorization": f"Bearer {phtok}"}).json()
        assert rnd2["modeSummary"]["round"] == 2 and len(rnd2["modeSummary"]["matches"]) == 1
        # Advance to Q2; eliminated P1 is blocked
        c.post(f"/api/live/rooms/{prid}/next", headers={"Authorization": f"Bearer {phtok}"})
        assert c.post(f"/api/live/rooms/{prid}/answer", headers={"Authorization": f"Bearer {players[1]['playerToken']}"}, json={"questionIndex": 1, "answer": {"index": 1}}).status_code == 403
        c.post(f"/api/live/rooms/{prid}/answer", headers={"Authorization": f"Bearer {players[0]['playerToken']}"}, json={"questionIndex": 1, "answer": {"index": 1}})
        c.post(f"/api/live/rooms/{prid}/answer", headers={"Authorization": f"Bearer {players[2]['playerToken']}"}, json={"questionIndex": 1, "answer": {"index": 0}})
        champ = c.post(f"/api/live/rooms/{prid}/pvp-next-round", headers={"Authorization": f"Bearer {phtok}"}).json()
        assert champ["status"] == "finished" and champ["leaderboard"][0]["nickname"] == "P0"

        # 3. Survival (3 players -> wrong/slowest eliminated after Q1)
        rm_s = c.post("/api/live/rooms", headers=hdr, json={
            "title": "Surv", "mode": "survival", "settings": {"eliminatePerRound": 1}, "questions": QUESTIONS,
        }).json()
        srid, spin, shtok = rm_s["roomId"], rm_s["pin"], rm_s["hostToken"]
        sp = [c.post("/api/live/rooms/join", json={"pin": spin, "nickname": f"S{i}"}).json() for i in range(3)]
        c.post(f"/api/live/rooms/{srid}/start", headers={"Authorization": f"Bearer {shtok}"})
        c.post(f"/api/live/rooms/{srid}/answer", headers={"Authorization": f"Bearer {sp[0]['playerToken']}"}, json={"questionIndex": 0, "answer": {"index": 0}})
        c.post(f"/api/live/rooms/{srid}/answer", headers={"Authorization": f"Bearer {sp[1]['playerToken']}"}, json={"questionIndex": 0, "answer": {"index": 0}})
        c.post(f"/api/live/rooms/{srid}/answer", headers={"Authorization": f"Bearer {sp[2]['playerToken']}"}, json={"questionIndex": 0, "answer": {"index": 1}})
        st_s = wait_status(c, srid, {"Authorization": f"Bearer {shtok}"}, "reveal")
        assert st_s["modeSummary"]["survivorCount"] == 2
        c.post(f"/api/live/rooms/{srid}/next", headers={"Authorization": f"Bearer {shtok}"})
        # Eliminated S2 cannot submit Q2
        assert c.post(f"/api/live/rooms/{srid}/answer", headers={"Authorization": f"Bearer {sp[2]['playerToken']}"}, json={"questionIndex": 1, "answer": {"index": 1}}).status_code == 403
    finally:
        shutil.rmtree(w, ignore_errors=True)
