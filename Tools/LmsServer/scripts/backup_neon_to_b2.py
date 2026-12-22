"""Periodic Neon PostgreSQL backup (`pg_dump | gzip`) uploaded to Backblaze B2 private bucket.

Usage (Render Cron Job or GitHub Actions scheduled workflow):
    DATABASE_URL=postgresql://... STORAGE_BACKEND=s3 S3_BUCKET=... python scripts/backup_neon_to_b2.py
"""
import gzip
import os
import subprocess
import sys
from datetime import datetime, timezone
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from storage import get_storage  # noqa: E402


def run_backup() -> dict[str, str | int]:
    url = os.environ.get("DATABASE_URL", "").strip()
    if not url.startswith(("postgres://", "postgresql://")):
        raise RuntimeError("DATABASE_URL phải là chuỗi kết nối PostgreSQL (Neon direct endpoint) để chạy pg_dump.")
    proc = subprocess.run(["pg_dump", "--no-owner", "--no-acl", url], capture_output=True, check=True)
    gz = gzip.compress(proc.stdout)
    today = datetime.now(timezone.utc).strftime("%Y-%m-%d")
    key = f"backups/neon/{today}.sql.gz"
    storage = get_storage(Path(os.environ.get("LMS_DATA", "data")))
    storage.put_bytes(key, gz, content_type="application/gzip")
    return {"ok": "true", "key": key, "bytes": len(gz)}


if __name__ == "__main__":
    print(run_backup())
