"""Database abstraction supporting SQLite (local/dev) and Neon PostgreSQL (pooled + cold-start retry)."""
import logging
import os
import sqlite3
import threading
import time
from pathlib import Path
from typing import Any, Iterable

logger = logging.getLogger("mospractice.db")

_TRANSIENT_SQLSTATES = {"57P01", "57P02", "57P03", "08000", "08003", "08006", "25P03"}


def _is_transient_pg_error(exc: Exception) -> bool:
    state = getattr(exc, "sqlstate", None)
    if state in _TRANSIENT_SQLSTATES:
        return True
    name = type(exc).__name__
    if name in ("OperationalError", "InterfaceError", "PoolTimeout"):
        return True
    msg = str(exc).lower()
    return any(tok in msg for tok in ("terminating connection", "server closed the connection", "connection is closed", "endpoint is disabled", "compute is waking"))


class DbConn:
    """Thread-safe wrapper normalizing SQLite and psycopg3 (pooled or direct) connections."""

    def __init__(self, backend: str, conn: Any = None, reconnect=None, pool: Any = None, sqlite_path: Path | None = None):
        self.backend = backend
        self.conn = conn
        self._reconnect = reconnect
        self._pool = pool
        self._sqlite_path = sqlite_path
        self._lock = threading.RLock()

    def _sql(self, query: str) -> str:
        if self.backend == "postgres":
            return query.replace("?", "%s")
        return query

    def _execute_pooled(self, sql: str, args: tuple[Any, ...], fetch: str = "none"):
        """Execute against psycopg_pool with Neon cold-start retry (0.3s, 0.8s, 1.5s)."""
        waits = (0.3, 0.8, 1.5)
        last_exc: Exception | None = None
        for attempt in range(len(waits) + 1):
            try:
                with self._pool.connection() as conn:
                    with conn.cursor() as cur:
                        cur.execute(sql, args)
                        if fetch == "one":
                            row = cur.fetchone()
                            res = dict(row) if row is not None else None
                        elif fetch == "all":
                            res = [dict(r) for r in cur.fetchall()]
                        else:
                            res = None
                    conn.commit()
                    return res
            except Exception as exc:
                last_exc = exc
                if attempt < len(waits) and _is_transient_pg_error(exc):
                    logger.warning("Neon transient/cold-start error (attempt %d): %s", attempt + 1, exc)
                    time.sleep(waits[attempt])
                    continue
                raise
        raise last_exc  # pragma: no cover

    def execute(self, query: str, params: Iterable[Any] = ()):
        sql = self._sql(query)
        args = tuple(params)
        if self._pool is not None:
            # Return a lightweight cursor-like object backed by pooled execution
            rows = self._execute_pooled(sql, args, fetch="all" if sql.lstrip().upper().startswith(("SELECT", "SHOW", "WITH")) else "none")
            return _PooledResult(rows or [])

        with self._lock:
            waits = (0.3, 0.8, 1.5)
            for attempt in range(len(waits) + 1):
                try:
                    cur = self.conn.cursor()
                    cur.execute(sql, args)
                    return cur
                except Exception as exc:
                    state = getattr(exc, "sqlstate", None)
                    if self.backend != "postgres" or attempt >= len(waits):
                        raise
                    safe_read = sql.lstrip().upper().startswith(("SELECT", "SHOW", "WITH"))
                    if state == "25P02" and safe_read:
                        self.conn.rollback()
                        continue
                    if self._reconnect and (_is_transient_pg_error(exc) or bool(getattr(self.conn, "closed", False))):
                        try:
                            self.conn.close()
                        except Exception:
                            pass
                        time.sleep(waits[attempt])
                        self.conn = self._reconnect()
                        if safe_read:
                            continue
                    raise

    def fetchone(self, query: str, params: Iterable[Any] = ()) -> dict[str, Any] | None:
        if self._pool is not None:
            return self._execute_pooled(self._sql(query), tuple(params), fetch="one")
        with self._lock:
            cur = self.execute(query, params)
            row = cur.fetchone()
            return dict(row) if row is not None else None

    def fetchall(self, query: str, params: Iterable[Any] = ()) -> list[dict[str, Any]]:
        if self._pool is not None:
            return self._execute_pooled(self._sql(query), tuple(params), fetch="all")
        with self._lock:
            cur = self.execute(query, params)
            return [dict(r) for r in cur.fetchall()]

    def executescript(self, script: str):
        if self._pool is not None:
            with self._pool.connection() as conn:
                with conn.cursor() as cur:
                    for stmt in [s.strip() for s in script.split(";") if s.strip()]:
                        cur.execute(stmt)
                conn.commit()
            return
        with self._lock:
            if self.backend == "sqlite":
                self.conn.executescript(script)
            else:
                cur = self.conn.cursor()
                for stmt in [s.strip() for s in script.split(";") if s.strip()]:
                    cur.execute(stmt)
                self.conn.commit()

    def commit(self):
        if self._pool is not None:
            return  # Pooled calls auto-commit per statement/unit
        with self._lock:
            self.conn.commit()

    def get_db_size_bytes(self) -> int:
        if self.backend == "postgres":
            row = self.fetchone("SELECT pg_database_size(current_database()) AS sz")
            return int(row["sz"]) if row and row.get("sz") is not None else 0
        if self._sqlite_path and self._sqlite_path.exists():
            return int(self._sqlite_path.stat().st_size)
        return 0

    def close(self):
        if self._pool is not None:
            try:
                self._pool.close()
            except Exception:
                pass
        if self.conn is not None:
            try:
                self.conn.close()
            except Exception:
                pass


class _PooledResult:
    """Minimal cursor shim for legacy callers doing db.execute(...).fetchone() / iteration."""

    def __init__(self, rows: list[dict[str, Any]]):
        self._rows = rows

    def fetchone(self):
        return self._rows[0] if self._rows else None

    def fetchall(self):
        return list(self._rows)

    def __iter__(self):
        return iter(self._rows)


_cached_db: DbConn | None = None
_cached_key: str | None = None


def create_connection(data_dir: Path | None = None, database_url: str | None = None) -> DbConn:
    # Prefer Neon pooled endpoint (DATABASE_POOLED_URL) when configured
    url = (
        database_url
        if database_url is not None
        else (os.environ.get("DATABASE_POOLED_URL") or os.environ.get("DATABASE_URL") or "")
    ).strip()
    if url.startswith("postgres://") or url.startswith("postgresql://"):
        import psycopg
        from psycopg.rows import dict_row

        use_pool = os.environ.get("DB_USE_POOL", "true").strip().lower() != "false"
        if use_pool:
            try:
                from psycopg_pool import ConnectionPool

                min_sz = max(1, int(os.environ.get("DB_POOL_MIN", "1")))
                max_sz = max(min_sz, int(os.environ.get("DB_POOL_MAX", "5")))
                stmt_timeout_ms = max(2000, int(os.environ.get("DB_STATEMENT_TIMEOUT_MS", "15000")))
                pool = ConnectionPool(
                    conninfo=url,
                    min_size=min_sz,
                    max_size=max_sz,
                    max_idle=180,
                    max_lifetime=1800,
                    timeout=15,
                    kwargs={
                        "row_factory": dict_row,
                        "prepare_threshold": None,
                        "connect_timeout": 10,
                        "options": f"-c statement_timeout={stmt_timeout_ms}",
                    },
                )
                return DbConn("postgres", pool=pool)
            except ImportError:
                logger.warning("psycopg_pool not installed; falling back to single psycopg connection.")

        def connect():
            return psycopg.connect(url, row_factory=dict_row, prepare_threshold=None)

        return DbConn("postgres", conn=connect(), reconnect=connect)

    root = data_dir or Path(os.environ.get("LMS_DATA", "data"))
    root.mkdir(parents=True, exist_ok=True)
    db_path = root / "lms.db"
    conn = sqlite3.connect(db_path, check_same_thread=False)
    conn.row_factory = sqlite3.Row
    conn.execute("PRAGMA journal_mode=WAL")
    conn.execute("PRAGMA foreign_keys=ON")
    return DbConn("sqlite", conn=conn, sqlite_path=db_path)


def get_db(data_dir: Path | None = None) -> DbConn:
    global _cached_db, _cached_key
    root = str(data_dir or Path(os.environ.get("LMS_DATA", "data")))
    url = (os.environ.get("DATABASE_POOLED_URL") or os.environ.get("DATABASE_URL") or "").strip()
    key = f"{url}|{root}"
    if _cached_db is None or _cached_key != key:
        _cached_db = create_connection(Path(root), url)
        _cached_key = key
    return _cached_db


def reset_db_cache():
    global _cached_db, _cached_key
    if _cached_db is not None:
        _cached_db.close()
    _cached_db = None
    _cached_key = None
