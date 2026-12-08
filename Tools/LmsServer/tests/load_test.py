"""Concurrent load test simulating 30-50 players (REST + real WebSockets) against a live Uvicorn server.

Usage:
  python Tools/LmsServer/tests/load_test.py --players 40 --questions 4
"""
import argparse
import asyncio
import json
import os
import shutil
import socket
import statistics
import subprocess
import sys
import tempfile
import time
from pathlib import Path

import httpx
import websockets

SERVER_DIR = Path(__file__).resolve().parents[1]


def _free_port() -> int:
    with socket.socket() as s:
        s.bind(("127.0.0.1", 0))
        return s.getsockname()[1]


async def run_load_test(num_players: int = 40, num_questions: int = 4) -> dict:
    w = Path(tempfile.mkdtemp(prefix="ep_load_"))
    port = _free_port()
    base_http = f"http://127.0.0.1:{port}"
    base_ws = f"ws://127.0.0.1:{port}"

    env = {
        **os.environ,
        "LMS_DATA": str(w / "data"),
        "DATABASE_URL": "",
        "STORAGE_BACKEND": "local",
        "ADMIN_TOKEN": "load-adm-token",
        "JWT_SECRET": "load-test-jwt-secret-32-characters-long",
        "BOOTSTRAP_ADMIN_USER": "admin",
        "BOOTSTRAP_ADMIN_PASS": "pass1234",
        "ENABLE_LMS_V2": "true",
        "ENABLE_LIVE_GAME": "true",
    }
    proc = subprocess.Popen(
        [sys.executable, "-m", "uvicorn", "server:app", "--host", "127.0.0.1", "--port", str(port), "--log-level", "warning"],
        cwd=str(SERVER_DIR),
        env=env,
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
    )

    try:
        async with httpx.AsyncClient(base_url=base_http, timeout=20.0, trust_env=False) as client:
            # Wait for /healthz
            for _ in range(40):
                try:
                    r = await client.get("/healthz")
                    if r.status_code == 200:
                        break
                except Exception:
                    pass
                await asyncio.sleep(0.25)
            else:
                out_b, err_b = proc.communicate(timeout=2)
                raise RuntimeError(f"Uvicorn server did not start in time: {(err_b or out_b).decode('utf-8', 'replace')}")

            tok = (await client.post("/api/lms/auth/login", json={"username": "admin", "password": "pass1234"})).json()["token"]
            hdr = {"Authorization": f"Bearer {tok}"}

            questions = [
                {
                    "id": f"lq_{i}",
                    "title": f"Load Q{i+1}",
                    "qType": "mcq_single",
                    "points": 1000,
                    "payload": {"options": ["A", "B", "C", "D"], "correctIndices": [i % 4]},
                }
                for i in range(num_questions)
            ]
            rm = (
                await client.post(
                    "/api/live/rooms",
                    headers=hdr,
                    json={
                        "title": f"Load Test {num_players} players",
                        "mode": "classic",
                        "settings": {"preset": "classic", "questionTimeSec": 30},
                        "questions": questions,
                    },
                )
            ).json()
            room_id, pin, host_tok = rm["roomId"], rm["pin"], rm["hostToken"]

            # 1. Concurrent join for all N players
            t0 = time.perf_counter()

            async def join_one(i: int):
                r = await client.post(
                    "/api/live/rooms/join",
                    json={"pin": pin, "nickname": f"Player_{i:02d}", "avatar": {"character": "owl", "color": "#4f46e5"}},
                )
                assert r.status_code == 200, (i, r.text)
                return r.json()

            joined = await asyncio.gather(*(join_one(i) for i in range(num_players)))
            join_ms = round((time.perf_counter() - t0) * 1000)

            # 2. Open N concurrent WebSocket connections
            ws_conns = []
            for j in joined:
                ws = await websockets.connect(f"{base_ws}/ws/live/{room_id}?token={j['playerToken']}")
                init_msg = json.loads(await asyncio.wait_for(ws.recv(), timeout=10.0))
                assert init_msg["event"] == "room_state"
                ws_conns.append(ws)

            # Simulate 4 players dropping and reconnecting cleanly
            for k in range(min(4, num_players)):
                await ws_conns[k].close()
                ws_conns[k] = await websockets.connect(f"{base_ws}/ws/live/{room_id}?token={joined[k]['playerToken']}")
                rec_msg = json.loads(await asyncio.wait_for(ws_conns[k].recv(), timeout=10.0))
                assert rec_msg["event"] == "room_state"

            # 3. Play all questions concurrently
            submit_latencies_ms: list[float] = []
            for q_idx in range(num_questions):
                action = "start" if q_idx == 0 else "next"
                st_r = await client.post(f"/api/live/rooms/{room_id}/{action}", headers={"Authorization": f"Bearer {host_tok}"})
                assert st_r.status_code == 200, st_r.text

                async def answer_one(idx: int, player_data: dict):
                    ans_idx = (q_idx % 4) if idx % 3 != 0 else ((q_idx + 1) % 4)
                    ts = time.perf_counter()
                    resp = await client.post(
                        f"/api/live/rooms/{room_id}/answer",
                        headers={"Authorization": f"Bearer {player_data['playerToken']}"},
                        json={"questionIndex": q_idx, "answer": {"index": ans_idx}},
                    )
                    dt_ms = (time.perf_counter() - ts) * 1000
                    assert resp.status_code == 200, (idx, q_idx, resp.status_code, resp.text)
                    submit_latencies_ms.append(dt_ms)

                await asyncio.gather(*(answer_one(i, j) for i, j in enumerate(joined)))

            # 4. Finish & verify report
            fin = (await client.post(f"/api/live/rooms/{room_id}/finish", headers={"Authorization": f"Bearer {host_tok}"})).json()
            assert fin["status"] == "finished" and len(fin["leaderboard"]) == num_players
            rep = (await client.get(f"/api/live/rooms/{room_id}/report", headers=hdr)).json()
            assert rep["playerCount"] == num_players and len(rep["questionStats"]) == num_questions
            assert all(qs["attempts"] == num_players for qs in rep["questionStats"])

            for ws in ws_conns:
                await ws.close()

            sorted_lat = sorted(submit_latencies_ms)
            p50 = round(statistics.median(sorted_lat), 1)
            p95 = round(sorted_lat[int(0.95 * (len(sorted_lat) - 1))], 1)
            pmax = round(max(sorted_lat), 1)
            summary = {
                "players": num_players,
                "questions": num_questions,
                "totalSubmissions": len(submit_latencies_ms),
                "joinAllMs": join_ms,
                "submitP50Ms": p50,
                "submitP95Ms": p95,
                "submitMaxMs": pmax,
                "topPlayer": fin["leaderboard"][0]["nickname"],
                "topScore": fin["leaderboard"][0]["score"],
            }
            print("LOAD_TEST_OK:", json.dumps(summary, ensure_ascii=False))
            return summary
    finally:
        proc.terminate()
        try:
            proc.wait(timeout=5)
        except Exception:
            proc.kill()
        shutil.rmtree(w, ignore_errors=True)


if __name__ == "__main__":
    for k in ("HTTP_PROXY", "HTTPS_PROXY", "http_proxy", "https_proxy"):
        os.environ.pop(k, None)
    parser = argparse.ArgumentParser()
    parser.add_argument("--players", type=int, default=40)
    parser.add_argument("--questions", type=int, default=4)
    args = parser.parse_args()
    asyncio.run(run_load_test(args.players, args.questions))
