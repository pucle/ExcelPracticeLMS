"""Database abstraction supporting SQLite (local/dev) and PostgreSQL (Render/Neon via DATABASE_URL)."""
import os
import sqlite3
import threading
from pathlib import Path
from typing import Any, Iterable


class DbConn:
    """Thread-safe lightweight wrapper normalizing SQLite and psycopg3 connections."""

    def __init__(self, backend: str, conn: Any, reconnect=None):
        self.backend = backend
        self.conn = conn
        self._reconnect = reconnect
        self._lock = threading.RLock()

    def _sql(self, query: str) -> str:
        if self.backend == "postgres":
            return query.replace("?", "%s")
        return query

    def execute(self, query: str, params: Iterable[Any] = ()):
        with self._lock:
            sql = self._sql(query)
            args = tuple(params)
            for attempt in range(2):
                try:
                    cur = self.conn.cursor()
                    cur.execute(sql, args)
                    return cur
                except Exception as exc:
                    state = getattr(exc, "sqlstate", None)
                    if self.backend != "postgres" or attempt:
                        raise
                    safe_read = sql.lstrip().upper().startswith(("SELECT", "SHOW"))
                    if state == "25P02" and safe_read:
                        self.conn.rollback()
                        continue
                    if self._reconnect and (state == "25P03" or bool(getattr(self.conn, "closed", False))):
                        try:
                            self.conn.close()
                        except Exception:
                            pass
                        self.conn = self._reconnect()
                        if safe_read:
                            continue
                    raise

    def fetchone(self, query: str, params: Iterable[Any] = ()) -> dict[str, Any] | None:
        with self._lock:
            cur = self.execute(query, params)
            row = cur.fetchone()
            return dict(row) if row is not None else None

    def fetchall(self, query: str, params: Iterable[Any] = ()) -> list[dict[str, Any]]:
        with self._lock:
            cur = self.execute(query, params)
            return [dict(r) for r in cur.fetchall()]

    def executescript(self, script: str):
        with self._lock:
            if self.backend == "sqlite":
                self.conn.executescript(script)
            else:
                cur = self.conn.cursor()
                for stmt in [s.strip() for s in script.split(";") if s.strip()]:
                    cur.execute(stmt)
                self.conn.commit()

    def commit(self):
        with self._lock:
            self.conn.commit()


_cached_db: DbConn | None = None
_cached_key: str | None = None


def create_connection(data_dir: Path | None = None, database_url: str | None = None) -> DbConn:
    url = (database_url if database_url is not None else os.environ.get("DATABASE_URL", "")).strip()
    if url.startswith("postgres://") or url.startswith("postgresql://"):
        import psycopg
        from psycopg.rows import dict_row

        def connect():
            return psycopg.connect(url, row_factory=dict_row)

        return DbConn("postgres", connect(), connect)

    root = data_dir or Path(os.environ.get("LMS_DATA", "data"))
    root.mkdir(parents=True, exist_ok=True)
    db_path = root / "lms.db"
    conn = sqlite3.connect(db_path, check_same_thread=False)
    conn.row_factory = sqlite3.Row
    conn.execute("PRAGMA journal_mode=WAL")
    conn.execute("PRAGMA foreign_keys=ON")
    return DbConn("sqlite", conn)


def get_db(data_dir: Path | None = None) -> DbConn:
    global _cached_db, _cached_key
    root = str(data_dir or Path(os.environ.get("LMS_DATA", "data")))
    url = os.environ.get("DATABASE_URL", "").strip()
    key = f"{url}|{root}"
    if _cached_db is None or _cached_key != key:
        _cached_db = create_connection(Path(root), url)
        _cached_key = key
    return _cached_db


def reset_db_cache():
    global _cached_db, _cached_key
    if _cached_db is not None:
        try:
            _cached_db.conn.close()
        except Exception:
            pass
    _cached_db = None
    _cached_key = None
