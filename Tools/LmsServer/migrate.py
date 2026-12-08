"""Reversible SQL migration runner for ExcelPractice LMS.

Usage:
  python migrate.py status
  python migrate.py upgrade
  python migrate.py downgrade --steps 1
"""
import argparse
from datetime import datetime, timezone
from pathlib import Path
from db import DbConn, get_db

MIGRATIONS_DIR = Path(__file__).resolve().parent / "migrations"


def _ensure_migrations_table(db: DbConn):
    db.executescript(
        """
        CREATE TABLE IF NOT EXISTS schema_migrations (
            version TEXT PRIMARY KEY,
            applied_at TEXT NOT NULL
        );
        """
    )


def applied_versions(db: DbConn) -> list[str]:
    _ensure_migrations_table(db)
    rows = db.fetchall("SELECT version FROM schema_migrations ORDER BY version ASC")
    return [r["version"] for r in rows]


def available_up_migrations() -> list[tuple[str, Path]]:
    files = sorted(MIGRATIONS_DIR.glob("*.up.sql"))
    return [(f.name[:-len(".up.sql")], f) for f in files]


def upgrade(db: DbConn, target: str | None = None) -> list[str]:
    done = set(applied_versions(db))
    newly_applied: list[str] = []
    for version, path in available_up_migrations():
        if version in done:
            continue
        db.executescript(path.read_text(encoding="utf-8"))
        db.execute(
            "INSERT INTO schema_migrations(version, applied_at) VALUES(?, ?)",
            (version, datetime.now(timezone.utc).isoformat()),
        )
        db.commit()
        newly_applied.append(version)
        if target and version == target:
            break
    return newly_applied


def downgrade(db: DbConn, steps: int = 1) -> list[str]:
    done = applied_versions(db)
    rolled_back: list[str] = []
    for version in reversed(done):
        if len(rolled_back) >= steps:
            break
        down_path = MIGRATIONS_DIR / f"{version}.down.sql"
        if not down_path.exists():
            raise FileNotFoundError(f"Missing rollback script: {down_path}")
        db.executescript(down_path.read_text(encoding="utf-8"))
        db.execute("DELETE FROM schema_migrations WHERE version = ?", (version,))
        db.commit()
        rolled_back.append(version)
    return rolled_back


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("action", choices=["status", "upgrade", "downgrade"])
    p.add_argument("--steps", type=int, default=1)
    args = p.parse_args()
    conn = get_db()
    if args.action == "status":
        print("Applied:", applied_versions(conn))
        print("Available:", [v for v, _ in available_up_migrations()])
    elif args.action == "upgrade":
        print("Upgraded:", upgrade(conn))
    elif args.action == "downgrade":
        print("Rolled back:", downgrade(conn, args.steps))
