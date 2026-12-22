"""Archive cold `task_results` older than N days from Neon to compressed JSONL.gz on Backblaze B2.
Keeps `attempts` summary rows and `user_objective_mastery` rollups intact in Neon.

Usage:
    python scripts/archive_cold_data.py --days 90
"""
import argparse
import os
import sys
from datetime import datetime, timedelta, timezone
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from db import get_db  # noqa: E402
from storage import build_object_key, get_storage  # noqa: E402


def archive_cold_task_results(retention_days: int = 90) -> dict[str, int | str]:
    db = get_db()
    cutoff = (datetime.now(timezone.utc) - timedelta(days=retention_days)).isoformat()
    old_rows = db.fetchall("SELECT * FROM task_results WHERE created_at < ? ORDER BY created_at ASC", (cutoff,))
    if not old_rows:
        return {"archived": 0, "key": ""}

    storage = get_storage(Path(os.environ.get("LMS_DATA", "data")))
    stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%SZ")
    key = build_object_key("all", "archives", stamp, f"task_results_before_{retention_days}d.jsonl.gz")
    storage.put_jsonl_gz(key, old_rows)

    ids = [r["id"] for r in old_rows]
    for i in range(0, len(ids), 200):
        chunk = ids[i : i + 200]
        ph = ",".join("?" for _ in chunk)
        db.execute(f"DELETE FROM task_results WHERE id IN ({ph})", tuple(chunk))
    db.commit()
    return {"archived": len(ids), "key": key}


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("--days", type=int, default=int(os.environ.get("TASK_RESULTS_RETENTION_DAYS", "90")))
    args = p.parse_args()
    print(archive_cold_task_results(args.days))
