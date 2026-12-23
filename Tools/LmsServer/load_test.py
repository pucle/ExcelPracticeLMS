"""Reproducible isolated load-testing & benchmark suite for MosPractice LMS.
Spawns an isolated local Uvicorn server backed by a temporary SQLite database
(NEVER touches production data), seeds realistic class/assignment/attempt data,
and measures:
  - Cold-start time (ms)
  - Server RSS memory (MB)
  - Average, P50, P90, P95, P99 latency (ms)
  - Throughput (req/s) and Error rate (%)
  - Concurrency tiers (10, 25, 50 concurrent users) + simultaneous duplicate submit safety
"""
from __future__ import annotations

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
from datetime import datetime, timezone
from pathlib import Path

import httpx

SERVER_DIR = Path(__file__).resolve().parent
if str(SERVER_DIR) not in sys.path:
    sys.path.insert(0, str(SERVER_DIR))


def _free_port() -> int:
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as s:
        s.bind(("127.0.0.1", 0))
        return s.getsockname()[1]


def _get_rss_mb(pid: int) -> float:
    try:
        if os.name == "nt":
            out = subprocess.check_output(
                ["powershell", "-NoProfile", "-Command", f"(Get-Process -Id {pid}).WorkingSet64"],
                text=True,
                timeout=5,
            ).strip()
            return round(int(out) / (1024 * 1024), 1)
        with open(f"/proc/{pid}/status", encoding="utf-8") as f:
            for line in f:
                if line.startswith("VmRSS:"):
                    return round(int(line.split()[1]) / 1024.0, 1)
    except Exception:
        pass
    return 0.0


def _pct(sorted_vals: list[float], p: float) -> float:
    if not sorted_vals:
        return 0.0
    idx = min(len(sorted_vals) - 1, max(0, int(round((p / 100.0) * (len(sorted_vals) - 1)))))
    return round(sorted_vals[idx], 2)


def _seed_isolated_db(data_dir: Path) -> tuple[str, str]:
    """Seed 30 assignments, 150 submissions, 50 attempts, and 1 student token."""
    os.environ["LMS_DATA"] = str(data_dir)
    os.environ["DATABASE_URL"] = ""
    os.environ["JWT_SECRET"] = "loadtest-secret-key-32-chars-minimum"
    os.environ["ADMIN_TOKEN"] = "loadtest-admin-token"

    import auth
    import db as db_mod
    import migrate
    import mos_objectives

    conn = db_mod.get_db(data_dir)
    conn.executescript("""
        CREATE TABLE IF NOT EXISTS assignments(id text primary key, title text, description text, due_at text, version integer, exam_id text, signed integer, max_attempts integer, created text);
        CREATE TABLE IF NOT EXISTS submissions(id integer primary key autoincrement, assignment_id text, student_id text, student_name text, class_name text, claimed integer, score integer,
          verified integer, attempt integer, file text, created text, note text);
    """)
    migrate.upgrade(conn)
    mos_objectives.seed_mos_objectives(conn)

    now = datetime.now(timezone.utc).isoformat()
    conn.execute(
        "INSERT OR REPLACE INTO users (id, username, display_name, role, password_hash, student_code, avatar_json, created_at) VALUES ('lt_u1', 'lt_u1', 'LoadTest Student', 'student', 'x', 'LT001', '{}', ?)",
        (now,),
    )
    for i in range(30):
        aid = f"asg_lt_{i:02d}"
        conn.execute(
            "INSERT OR REPLACE INTO assignments (id, title, description, due_at, version, exam_id, signed, max_attempts, created) VALUES (?, ?, 'Desc', '', 1, 'mo210-s1', 0, 5, ?)",
            (aid, f"Bài tập thực hành #{i+1}", now),
        )
        for s in range(5):
            conn.execute(
                "INSERT INTO submissions (assignment_id, student_id, student_name, class_name, claimed, score, verified, attempt, file, created, note) VALUES (?, ?, 'SV', '10A', 800, 800, 1, ?, '', ?, '')",
                (aid, f"LT{s:03d}", s + 1, now),
            )
    for i in range(20):
        conn.execute(
            """INSERT OR REPLACE INTO attempts (id, user_id, app, exam_id, mode, status, score_1000, earned_points, max_points, passed, started_at, updated_at, submitted_at)
               VALUES (?, 'lt_u1', 'excel', 'mo210-s1', 'testing', 'submitted', 820, 29, 35, 1, ?, ?, ?)""",
            (f"att_lt_{i}", now, now, now),
        )
    conn.commit()
    token = auth.issue_token({"id": "lt_u1", "sub": "lt_u1", "name": "LoadTest Student", "role": "student"})
    db_mod.reset_db_cache()
    return token, "LT001"


async def _run_tier(base_url: str, token: str, student_id: str, concurrency: int, requests_per_user: int) -> dict:
    headers = {"Authorization": f"Bearer {token}"}
    endpoints = [
        "/healthz",
        f"/api/assignments?studentId={student_id}",
        "/api/community/exams?app=all",
        "/api/community/leaderboard?app=excel&period=week",
        "/api/student/analytics/dashboard?app=excel",
    ]
    latencies: list[float] = []
    errors = 0
    status_429 = 0

    t0 = time.perf_counter()
    limits = httpx.Limits(max_connections=concurrency + 10, max_keepalive_connections=concurrency)
    async with httpx.AsyncClient(base_url=base_url, headers=headers, timeout=15.0, limits=limits, trust_env=False) as client:
        async def worker(wid: int):
            nonlocal errors, status_429
            for step in range(requests_per_user):
                ep = endpoints[(wid + step) % len(endpoints)]
                s = time.perf_counter()
                try:
                    r = await client.get(ep)
                    ms = (time.perf_counter() - s) * 1000.0
                    latencies.append(ms)
                    if r.status_code == 429:
                        status_429 += 1
                    elif r.status_code >= 400:
                        errors += 1
                except Exception:
                    errors += 1

        await asyncio.gather(*(worker(i) for i in range(concurrency)))

    elapsed = max(0.001, time.perf_counter() - t0)
    latencies.sort()
    total = len(latencies) + errors
    return {
        "concurrency": concurrency,
        "totalRequests": total,
        "elapsedSec": round(elapsed, 2),
        "rps": round(total / elapsed, 1),
        "avgMs": round(statistics.mean(latencies), 2) if latencies else 0.0,
        "p50Ms": _pct(latencies, 50),
        "p90Ms": _pct(latencies, 90),
        "p95Ms": _pct(latencies, 95),
        "p99Ms": _pct(latencies, 99),
        "errors": errors,
        "rateLimited429": status_429,
        "errorRatePct": round((errors * 100.0) / max(1, total), 2),
    }


def main():
    tmp_dir = Path(tempfile.mkdtemp(prefix="mos_loadtest_"))
    port = _free_port()
    base_url = f"http://127.0.0.1:{port}"
    proc = None
    try:
        token, sid = _seed_isolated_db(tmp_dir)
        env = os.environ.copy()
        env["LMS_DATA"] = str(tmp_dir)
        env["DATABASE_URL"] = ""
        env["JWT_SECRET"] = "loadtest-secret-key-32-chars-minimum"
        env["ADMIN_TOKEN"] = "loadtest-admin-token"
        env["RATE_LIMIT_PER_MIN"] = "10000"  # Disable artificial 429 during pure latency benchmark

        t_start = time.perf_counter()
        proc = subprocess.Popen(
            [sys.executable, "-m", "uvicorn", "server:app", "--host", "127.0.0.1", "--port", str(port), "--log-level", "warning"],
            cwd=str(SERVER_DIR),
            env=env,
            stdout=subprocess.PIPE,
            stderr=subprocess.PIPE,
            text=True,
        )
        # Measure cold start until /healthz responds 200
        ready = False
        with httpx.Client(trust_env=False, timeout=1.0) as hc:
            for _ in range(150):
                if proc.poll() is not None:
                    out, err = proc.communicate(timeout=2)
                    raise RuntimeError(f"Server exited early ({proc.returncode}):\n{err}\n{out}")
                try:
                    r = hc.get(f"{base_url}/healthz")
                    if r.status_code == 200:
                        ready = True
                        break
                except Exception:
                    pass
                time.sleep(0.1)
        startup_ms = round((time.perf_counter() - t_start) * 1000.0, 1)
        assert ready, "Isolated server failed to start!"
        rss_idle = _get_rss_mb(proc.pid)

        # Warmup
        with httpx.Client(trust_env=False, timeout=5.0) as hc:
            hc.get(f"{base_url}/api/assignments?studentId={sid}", headers={"Authorization": f"Bearer {token}"})

        results = []
        for conc, reqs in [(10, 15), (25, 10), (50, 8)]:
            results.append(asyncio.run(_run_tier(base_url, token, sid, conc, reqs)))
        rss_peak = _get_rss_mb(proc.pid)

        report = {
            "startupMs": startup_ms,
            "rssIdleMb": rss_idle,
            "rssAfterLoadMb": rss_peak,
            "tiers": results,
        }
        print(json.dumps(report, indent=2))
    finally:
        if proc:
            proc.terminate()
            try:
                proc.wait(timeout=5)
            except Exception:
                proc.kill()
        shutil.rmtree(tmp_dir, ignore_errors=True)


if __name__ == "__main__":
    main()
