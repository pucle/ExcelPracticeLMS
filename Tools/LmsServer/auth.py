"""Authentication, role guards, password hashing, and JWT utilities (no hardcoded secrets)."""
import hashlib
import hmac
import logging
import os
import secrets
import time
import uuid
from datetime import datetime, timezone
from typing import Any

import jwt
from fastapi import Header, HTTPException

from db import DbConn

logger = logging.getLogger("mospractice.auth")

_EPHEMERAL_JWT_SECRET: str | None = None


def get_jwt_secret() -> str:
    global _EPHEMERAL_JWT_SECRET
    val = os.environ.get("JWT_SECRET", "").strip()
    if val:
        return val
    if _EPHEMERAL_JWT_SECRET is None:
        _EPHEMERAL_JWT_SECRET = secrets.token_urlsafe(32)
        logger.warning("JWT_SECRET is not set; using ephemeral per-process secret (dev only).")
    return _EPHEMERAL_JWT_SECRET


def hash_password(password: str) -> str:
    salt = secrets.token_bytes(16)
    dk = hashlib.pbkdf2_hmac("sha256", password.encode("utf-8"), salt, 200_000)
    return f"pbkdf2_sha256$200000${salt.hex()}${dk.hex()}"


def verify_password(password: str, stored: str) -> bool:
    try:
        alg, iters_s, salt_hex, hash_hex = stored.split("$", 3)
        if alg != "pbkdf2_sha256":
            return False
        dk = hashlib.pbkdf2_hmac("sha256", password.encode("utf-8"), bytes.fromhex(salt_hex), int(iters_s))
        return hmac.compare_digest(dk.hex(), hash_hex)
    except Exception:
        return False


def issue_token(payload: dict[str, Any], ttl_seconds: int = 8 * 3600) -> str:
    now = int(time.time())
    claims = {"iss": "mospractice", **payload, "iat": now, "exp": now + ttl_seconds}
    return jwt.encode(claims, get_jwt_secret(), algorithm="HS256")


def decode_token(token: str) -> dict[str, Any]:
    try:
        claims = jwt.decode(token, get_jwt_secret(), algorithms=["HS256"])
        iss = claims.get("iss")
        if iss not in (None, "", "mospractice", "excelpractice"):
            raise HTTPException(401, "Token không hợp lệ")
        return claims
    except jwt.ExpiredSignatureError:
        raise HTTPException(401, "Phiên đăng nhập đã hết hạn")
    except jwt.InvalidTokenError:
        raise HTTPException(401, "Token không hợp lệ")


def ensure_bootstrap_admin(db: DbConn):
    user = os.environ.get("BOOTSTRAP_ADMIN_USER", "").strip()
    pw = os.environ.get("BOOTSTRAP_ADMIN_PASS", "").strip()
    if not user or not pw:
        return
    existing = db.fetchone("SELECT id FROM users WHERE username = ?", (user,))
    if existing:
        return
    db.execute(
        "INSERT INTO users(id, username, password_hash, role, display_name, student_code, avatar_json, created_at) VALUES(?,?,?,?,?,?,?,?)",
        (
            "usr_" + uuid.uuid4().hex[:12],
            user,
            hash_password(pw),
            "admin",
            "Administrator",
            "",
            "{}",
            datetime.now(timezone.utc).isoformat(),
        ),
    )
    db.commit()


def _bearer_token(authorization: str | None) -> str:
    if not authorization:
        return ""
    if authorization.lower().startswith("bearer "):
        return authorization[7:].strip()
    return authorization.strip()


def resolve_user(authorization: str | None) -> dict[str, Any] | None:
    tok = _bearer_token(authorization)
    if not tok:
        return None
    admin_tok = os.environ.get("ADMIN_TOKEN", "").strip()
    if admin_tok and hmac.compare_digest(tok, admin_tok):
        return {
            "id": "env_admin",
            "username": "admin",
            "role": "admin",
            "displayName": "Admin",
            "studentCode": "",
        }
    return decode_token(tok)


def require_user(authorization: str | None = Header(None)) -> dict[str, Any]:
    u = resolve_user(authorization)
    if not u:
        raise HTTPException(401, "Chưa đăng nhập")
    # Enforce backend account lock & session revocation in Neon/SQLite
    uid = u.get("id")
    if uid and uid != "env_admin":
        try:
            from db import get_db

            db = get_db()
            prof = db.fetchone("SELECT is_locked FROM user_profiles WHERE user_id = ?", (uid,))
            if prof and int(prof.get("is_locked") or 0) == 1:
                raise HTTPException(403, "Tài khoản đã bị quản trị viên khóa")
            sid = u.get("sid")
            if sid:
                sess = db.fetchone("SELECT revoked_at FROM user_sessions WHERE id = ?", (sid,))
                if sess and (sess.get("revoked_at") or "").strip():
                    raise HTTPException(401, "Phiên đăng nhập đã bị thu hồi. Vui lòng đăng nhập lại.")
        except HTTPException:
            raise
        except Exception:
            pass
    return u


def require_teacher(authorization: str | None = Header(None)) -> dict[str, Any]:
    u = require_user(authorization)
    if u.get("role") not in ("admin", "teacher"):
        raise HTTPException(403, "Yêu cầu quyền giáo viên hoặc admin")
    return u


def require_admin(authorization: str | None = Header(None)) -> dict[str, Any]:
    u = require_user(authorization)
    if u.get("role") != "admin":
        raise HTTPException(403, "Yêu cầu quyền admin")
    return u
