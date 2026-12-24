"""Master Integration: Unified .mospractice Session Packaging, One-Time Deep-Link Code Exchange,
Desktop 'Bài của tôi' Feed, and Idempotent Result Sync (Web <-> MosPractice.Desktop / Add-in).
"""
from __future__ import annotations

import hashlib
import io
import json
import os
import secrets
import threading
import time
import uuid
import zipfile
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

from fastapi import APIRouter, Depends, HTTPException, Query, Request
from fastapi.responses import FileResponse, Response
from pydantic import BaseModel, Field

from addin_routes import public_server_url
from auth import issue_token, require_user
from db import DbConn, get_db

router = APIRouter(tags=["desktop-integration"])

SAMPLES_DIR = Path(__file__).resolve().parent.parent.parent / "AddIn" / "Exams" / "Samples"
VERSION_FILE = Path(__file__).resolve().parent.parent.parent / "VERSION"

# Bounded in-memory one-time launch codes (5-min TTL, single-use, never exposes long-lived tokens in URL)
_LAUNCH_CODES: dict[str, dict[str, Any]] = {}
_LAUNCH_LOCK = threading.Lock()
_LAUNCH_TTL_SEC = 300
_MAX_LAUNCH_CODES = 500

# PKCE Desktop Auth Codes (2-min TTL, single-use, S256 code_challenge bound) & 8-char Device Codes & Active Devices
_PKCE_CODES: dict[str, dict[str, Any]] = {}
_DEVICE_CODES: dict[str, dict[str, Any]] = {}
_USER_DEVICES: dict[str, list[dict[str, Any]]] = {}
_AUTH_LOCK = threading.Lock()


def _db() -> DbConn:
    return get_db(Path(os.environ.get("LMS_DATA", "data")))


def _now_iso() -> str:
    return datetime.now(timezone.utc).isoformat()


def _uid(user: dict[str, Any]) -> str:
    return str(user.get("id") or user.get("sub") or "")


def _current_version() -> str:
    try:
        if VERSION_FILE.exists():
            return VERSION_FILE.read_text(encoding="utf-8").strip() or "2.0.0"
    except Exception:
        pass
    return "2.0.0"


def _prune_codes() -> None:
    now = time.time()
    expired = [k for k, v in _LAUNCH_CODES.items() if v["exp"] <= now]
    for k in expired:
        _LAUNCH_CODES.pop(k, None)
    if len(_LAUNCH_CODES) > _MAX_LAUNCH_CODES:
        oldest = sorted(_LAUNCH_CODES.items(), key=lambda kv: kv[1]["exp"])[: len(_LAUNCH_CODES) - _MAX_LAUNCH_CODES]
        for k, _ in oldest:
            _LAUNCH_CODES.pop(k, None)


def _load_sample_exam_for_app(app_norm: str, target_objectives: list[str] | None = None, question_count: int = 5, mode: str = "training") -> tuple[dict[str, Any], list[tuple[str, Path]]]:
    """Assemble a real executable MOS exam JSON + starter files for a Study Guide / Quick Review / Sample session.
    In Testing mode, strips hints and solutions so answers are never leaked to the client.
    """
    prefix = "mo110" if app_norm == "word" else "mo310" if app_norm == "powerpoint" else "mo210"
    candidates = sorted(SAMPLES_DIR.glob(f"{prefix}-sample-*.json")) if SAMPLES_DIR.exists() else []
    if not candidates:
        raise HTTPException(404, f"Chưa có đề mẫu cho môn {app_norm.upper()}")

    raw = json.loads(candidates[0].read_text(encoding="utf-8"))
    projects_out: list[dict[str, Any]] = []
    starter_files: list[tuple[str, Path]] = []
    wanted = {o.upper() for o in (target_objectives or []) if o}
    collected = 0

    for proj in raw.get("projects") or []:
        tasks = list(proj.get("tasks") or [])
        if wanted:
            matched = [
                t for t in tasks
                if (
                    isinstance(t.get("objective"), dict)
                    and str(t["objective"].get("objectiveId") or "").upper() in wanted
                ) or (
                    isinstance(t.get("objective"), str)
                    and any(w in t["objective"].upper() for w in wanted)
                )
            ]
            if not matched:
                continue
            tasks = matched

        cleaned_tasks: list[dict[str, Any]] = []
        for t in tasks:
            tc = dict(t)
            if mode == "testing":
                tc.pop("hints", None)
                tc.pop("solution", None)
            cleaned_tasks.append(tc)
            collected += 1
            if wanted and collected >= max(3, question_count):
                break

        if not cleaned_tasks:
            continue

        p_copy = dict(proj)
        p_copy["tasks"] = cleaned_tasks
        tpl_rel = str(p_copy.get("template") or "").strip()
        if tpl_rel:
            src = (SAMPLES_DIR / tpl_rel).resolve()
            if src.exists() and str(src).startswith(str(SAMPLES_DIR.resolve())):
                arc_name = f"starter/{src.name}"
                p_copy["template"] = arc_name
                starter_files.append((arc_name, src))
        projects_out.append(p_copy)
        if wanted and collected >= max(3, question_count):
            break

    # Fallback: if no exact objective match in sample 1, pick first project so student always gets real tasks
    if not projects_out and (raw.get("projects") or []):
        first_p = dict(raw["projects"][0])
        first_tasks = list(first_p.get("tasks") or [])[: max(3, question_count)]
        if mode == "testing":
            first_tasks = [{k: v for k, v in t.items() if k not in ("hints", "solution")} for t in first_tasks]
        first_p["tasks"] = first_tasks
        tpl_rel = str(first_p.get("template") or "").strip()
        if tpl_rel:
            src = (SAMPLES_DIR / tpl_rel).resolve()
            if src.exists():
                arc_name = f"starter/{src.name}"
                first_p["template"] = arc_name
                starter_files.append((arc_name, src))
        projects_out.append(first_p)

    exam_out = {
        "id": raw.get("id") or f"{prefix}-session",
        "title": raw.get("title") or f"MOS {app_norm.upper()}",
        "app": app_norm,
        "durationMinutes": int(raw.get("durationMinutes") or 50),
        "passingScore": int(raw.get("passingScore") or 700),
        "projects": projects_out,
    }
    return exam_out, starter_files


def _build_mospractice_zip_bytes(
    exam_obj: dict[str, Any],
    starter_files: list[tuple[str, Path]],
    attempt_id: str,
    mode: str,
    server_url: str,
) -> bytes:
    app_norm = str(exam_obj.get("app") or "excel").lower()
    exam_code = "MO-110" if app_norm == "word" else "MO-310" if app_norm == "powerpoint" else "MO-210"
    manifest = {
        "packageVersion": "2.0",
        "examId": exam_obj.get("id", ""),
        "attemptId": attempt_id,
        "subject": app_norm,
        "app": app_norm,
        "examCode": exam_code,
        "title": exam_obj.get("title", ""),
        "mode": mode,
        "minClientVersion": "2.0.0",
        "starterFiles": [arc for arc, _ in starter_files],
        "serverUrl": server_url,
    }
    metadata = {
        "createdAt": _now_iso(),
        "generator": f"MosPractice LMS v{_current_version()}",
        "format": "mospractice-v2",
    }
    buf = io.BytesIO()
    with zipfile.ZipFile(buf, "w", compression=zipfile.ZIP_DEFLATED) as z:
        z.writestr("manifest.json", json.dumps(manifest, ensure_ascii=False, indent=2))
        z.writestr("exam.json", json.dumps(exam_obj, ensure_ascii=False, indent=2))
        z.writestr("metadata.json", json.dumps(metadata, ensure_ascii=False, indent=2))
        seen: set[str] = set()
        for arc_name, path in starter_files:
            if arc_name not in seen and path.exists():
                seen.add(arc_name)
                z.write(path, arc_name)
    return buf.getvalue()


@router.post("/api/sessions/{attempt_id}/launch-code")
def create_session_launch_code(attempt_id: str, request: Request, user: dict = Depends(require_user)):
    """Generate a single-use 5-minute code so Web can open MosPractice Desktop via mospractice://session/<id>?code=...
    without ever putting long-lived JWTs in URLs.
    """
    db = _db()
    uid = _uid(user)
    row = db.fetchone("SELECT * FROM attempts WHERE id = ?", (attempt_id,))
    if not row:
        raise HTTPException(404, "Không tìm thấy phiên làm bài.")
    if str(row["user_id"]) != uid and user.get("role") != "admin":
        raise HTTPException(403, "Bạn không có quyền mở phiên làm bài của người khác.")

    code = secrets.token_urlsafe(24)
    server_url = public_server_url(request)
    with _LAUNCH_LOCK:
        _prune_codes()
        _LAUNCH_CODES[code] = {
            "attemptId": attempt_id,
            "userId": uid,
            "username": user.get("username", ""),
            "displayName": user.get("displayName") or user.get("display_name") or user.get("username", ""),
            "role": user.get("role", "student"),
            "studentCode": user.get("studentCode") or user.get("student_code") or "",
            "exp": time.time() + _LAUNCH_TTL_SEC,
        }

    deep_link = f"mospractice://session/{attempt_id}?code={code}&server={server_url}"
    return {
        "attemptId": attempt_id,
        "app": row["app"],
        "mode": row["mode"],
        "title": row["exam_title"],
        "code": code,
        "expiresInSeconds": _LAUNCH_TTL_SEC,
        "deepLink": deep_link,
        "packageUrl": f"/api/sessions/{attempt_id}/package.mospractice",
    }


class ExchangeCodeBody(BaseModel):
    code: str
    attemptId: str = ""


@router.post("/api/sessions/exchange-code")
def exchange_launch_code(body: ExchangeCodeBody, request: Request):
    """Single-use exchange called by MosPractice Desktop to authenticate and load the exact Study Guide / Saved Test."""
    with _LAUNCH_LOCK:
        _prune_codes()
        entry = _LAUNCH_CODES.pop(body.code.strip(), None)
    if not entry:
        raise HTTPException(401, "Mã mở bài đã hết hạn hoặc đã được sử dụng. Hãy bấm 'Mở ngay trong MosPractice' lại trên Web.")
    if body.attemptId and entry["attemptId"] != body.attemptId:
        raise HTTPException(403, "Mã mở bài không khớp với phiên yêu cầu.")

    db = _db()
    row = db.fetchone("SELECT * FROM attempts WHERE id = ?", (entry["attemptId"],))
    if not row:
        raise HTTPException(404, "Không tìm thấy phiên làm bài.")

    state = json.loads(row["state_json"] or "{}")
    exam_obj, _ = _load_sample_exam_for_app(
        str(row["app"] or "excel"),
        state.get("studyGuideObjectives") or [],
        int(state.get("questionCount") or 5),
        str(row["mode"] or "training"),
    )
    exam_obj["title"] = str(row["exam_title"] or exam_obj["title"])

    # Issue standard short-lived session token for syncing results back to LMS
    token = issue_token({
        "id": entry["userId"],
        "username": entry["username"],
        "display_name": entry["displayName"],
        "role": entry["role"],
        "student_code": entry["studentCode"],
    })
    return {
        "token": token,
        "user": {
            "id": entry["userId"],
            "username": entry["username"],
            "displayName": entry["displayName"],
            "role": entry["role"],
            "studentCode": entry["studentCode"],
        },
        "session": {
            "id": row["id"],
            "attemptId": row["id"],
            "app": row["app"],
            "mode": row["mode"],
            "title": row["exam_title"],
            "status": row["status"],
            "elapsedSeconds": int(row["elapsed_seconds"] or 0),
            "currentProjectIdx": int(row["current_project_idx"] or 0),
            "currentTaskIdx": int(row["current_task_idx"] or 0),
            "state": state,
            "exam": exam_obj,
        },
    }


@router.get("/api/sessions/{attempt_id}/package.mospractice")
def download_session_package(
    attempt_id: str,
    request: Request,
    code: str = Query(default=""),
    user: dict | None = Depends(require_user),
):
    """Download a self-contained .mospractice ZIP package (manifest.json + exam.json + starter Office files)."""
    db = _db()
    uid = _uid(user or {})
    row = db.fetchone("SELECT * FROM attempts WHERE id = ?", (attempt_id,))
    if not row:
        raise HTTPException(404, "Không tìm thấy phiên làm bài.")
    if str(row["user_id"]) != uid and (user or {}).get("role") != "admin":
        raise HTTPException(403, "Bạn không có quyền tải gói bài của người khác.")

    state = json.loads(row["state_json"] or "{}")
    exam_obj, starters = _load_sample_exam_for_app(
        str(row["app"] or "excel"),
        state.get("studyGuideObjectives") or [],
        int(state.get("questionCount") or 5),
        str(row["mode"] or "training"),
    )
    exam_obj["title"] = str(row["exam_title"] or exam_obj["title"])
    raw_bytes = _build_mospractice_zip_bytes(exam_obj, starters, attempt_id, str(row["mode"] or "training"), public_server_url(request))
    safe_name = f"MosPractice-{row['app']}-{attempt_id}.mospractice"
    return Response(
        content=raw_bytes,
        media_type="application/zip",
        headers={
            "Content-Disposition": f'attachment; filename="{safe_name}"',
            "Cache-Control": "no-store",
        },
    )


@router.get("/api/samples/{exam_id}/package.mospractice")
def download_sample_mospractice(exam_id: str, request: Request, user: dict = Depends(require_user)):
    """Download any bundled 3-subject sample exam (mo210/mo110/mo310) directly as a unified .mospractice package."""
    safe_id = "".join(c for c in exam_id if c.isalnum() or c in ("-", "_"))
    p = SAMPLES_DIR / f"{safe_id}.json"
    if not p.exists():
        raise HTTPException(404, "Không tìm thấy đề mẫu.")
    raw = json.loads(p.read_text(encoding="utf-8"))
    app_norm = str(raw.get("app") or "excel").lower()
    starters: list[tuple[str, Path]] = []
    for proj in raw.get("projects") or []:
        tpl_rel = str(proj.get("template") or "").strip()
        if tpl_rel:
            src = (SAMPLES_DIR / tpl_rel).resolve()
            if src.exists() and str(src).startswith(str(SAMPLES_DIR.resolve())):
                arc = f"starter/{src.name}"
                proj["template"] = arc
                starters.append((arc, src))
    raw_bytes = _build_mospractice_zip_bytes(raw, starters, "", "training", public_server_url(request))
    return Response(
        content=raw_bytes,
        media_type="application/zip",
        headers={
            "Content-Disposition": f'attachment; filename="{safe_id}.mospractice"',
            "Cache-Control": "private, max-age=300",
        },
    )


class SyncTaskItem(BaseModel):
    projectId: str = "p1"
    taskId: str
    objectiveId: str = ""
    earned: float = 0.0
    maxPoints: float = 1.0
    passed: bool = False
    activeSeconds: int = 0


class SyncSessionResultBody(BaseModel):
    score1000: int = Field(ge=0, le=1000)
    earnedPoints: float = 0.0
    maxPoints: float = 1.0
    elapsedSeconds: int = 0
    tasks: list[SyncTaskItem] = []


@router.post("/api/sessions/{attempt_id}/sync-result")
def sync_session_result(attempt_id: str, body: SyncSessionResultBody, user: dict = Depends(require_user)):
    """Idempotent submission sync from MosPractice.Desktop / Add-in -> updates Saved Tests -> Completed Tests, Radar & Streak."""
    db = _db()
    uid = _uid(user)
    row = db.fetchone("SELECT * FROM attempts WHERE id = ?", (attempt_id,))
    if not row:
        raise HTTPException(404, "Không tìm thấy phiên làm bài.")
    if str(row["user_id"]) != uid and user.get("role") != "admin":
        raise HTTPException(403, "Không có quyền nộp bài cho phiên của người khác.")

    # Idempotency guard: never double-count duplicate submissions
    if str(row["status"]) == "submitted":
        return {
            "ok": True,
            "idempotent": True,
            "attemptId": attempt_id,
            "score1000": int(row["score_1000"] or 0),
            "passed": bool(row["passed"]),
        }

    now = _now_iso()
    pass_mark = int(row["pass_threshold"] or 700)
    passed = 1 if body.score1000 >= pass_mark else 0
    app_norm = str(row["app"] or "excel")

    db.execute(
        """UPDATE attempts
           SET status = 'submitted', score_1000 = ?, passed = ?,
               earned_points = ?, max_points = ?, elapsed_seconds = ?,
               updated_at = ?, submitted_at = ?
           WHERE id = ?""",
        (body.score1000, passed, body.earnedPoints, max(1.0, body.maxPoints), max(0, body.elapsedSeconds), now, now, attempt_id),
    )

    for t in body.tasks:
        tr_id = "tr_" + uuid.uuid4().hex[:12]
        obj_id = (t.objectiveId or "").strip().upper()
        db.execute(
            """INSERT INTO task_results(
                   id, attempt_id, user_id, app, exam_id, project_id, task_id,
                   objective_id, earned_points, max_points, passed, active_seconds,
                   submit_count, used_hint, checks_json, created_at
               ) VALUES(?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 1, 0, '[]', ?)""",
            (tr_id, attempt_id, uid, app_norm, str(row["exam_id"] or ""), t.projectId, t.taskId, obj_id, t.earned, max(0.01, t.maxPoints), 1 if t.passed else 0, max(0, t.activeSeconds), now),
        )
        if obj_id:
            existing_m = db.fetchone(
                "SELECT task_count, passed_count, total_earned, total_max, weighted_mastery FROM user_objective_mastery WHERE user_id = ? AND app = ? AND objective_id = ?",
                (uid, app_norm, obj_id),
            )
            if existing_m:
                tc = int(existing_m["task_count"] or 0) + 1
                pc = int(existing_m["passed_count"] or 0) + (1 if t.passed else 0)
                te = float(existing_m["total_earned"] or 0) + float(t.earned)
                tm = float(existing_m["total_max"] or 0) + max(0.01, float(t.maxPoints))
                wm = round(pc * 100.0 / max(1, tc), 1)
                db.execute(
                    """UPDATE user_objective_mastery
                       SET task_count = ?, passed_count = ?, total_earned = ?, total_max = ?, weighted_mastery = ?, last_practiced_at = ?
                       WHERE user_id = ? AND app = ? AND objective_id = ?""",
                    (tc, pc, te, tm, wm, now, uid, app_norm, obj_id),
                )
            else:
                db.execute(
                    """INSERT INTO user_objective_mastery(user_id, app, objective_id, task_count, passed_count, total_earned, total_max, weighted_mastery, avg_seconds, last_practiced_at)
                       VALUES(?, ?, ?, 1, ?, ?, ?, ?, ?, ?)""",
                    (uid, app_norm, obj_id, 1 if t.passed else 0, float(t.earned), max(0.01, float(t.maxPoints)), 100.0 if t.passed else 0.0, float(max(0, t.activeSeconds)), now),
                )

    db.commit()
    return {
        "ok": True,
        "idempotent": False,
        "attemptId": attempt_id,
        "score1000": body.score1000,
        "passed": bool(passed),
    }


@router.get("/api/desktop/my-items")
def desktop_my_items(user: dict = Depends(require_user)):
    """Unified 'Bài của tôi' feed for MosPractice.Desktop & Add-in after login."""
    db = _db()
    uid = _uid(user)
    saved = db.fetchall(
        """SELECT id, app, exam_id, exam_title, mode, status, elapsed_seconds, updated_at
           FROM attempts WHERE user_id = ? AND status IN ('in_progress', 'paused')
           ORDER BY updated_at DESC LIMIT 20""",
        (uid,),
    )
    completed = db.fetchall(
        """SELECT id, app, exam_id, exam_title, mode, score_1000, passed, elapsed_seconds, submitted_at
           FROM attempts WHERE user_id = ? AND status = 'submitted'
           ORDER BY submitted_at DESC LIMIT 20""",
        (uid,),
    )
    personal = db.fetchall(
        """SELECT id, title, mode, duration_minutes, settings_json, created_at
           FROM exam_sets WHERE owner_id = ? ORDER BY created_at DESC LIMIT 20""",
        (uid,),
    )
    samples: list[dict[str, Any]] = []
    if SAMPLES_DIR.exists():
        for jf in sorted(SAMPLES_DIR.glob("*.json")):
            try:
                raw = json.loads(jf.read_text(encoding="utf-8"))
                samples.append({
                    "id": raw.get("id") or jf.stem,
                    "app": raw.get("app") or "excel",
                    "title": raw.get("title") or jf.stem,
                    "durationMinutes": int(raw.get("durationMinutes") or 50),
                    "projectCount": len(raw.get("projects") or []),
                    "packageUrl": f"/api/samples/{raw.get('id') or jf.stem}/package.mospractice",
                })
            except Exception:
                continue

    return {
        "user": {
            "id": uid,
            "displayName": user.get("displayName") or user.get("display_name") or user.get("username", ""),
            "role": user.get("role", "student"),
            "studentCode": user.get("studentCode") or user.get("student_code") or "",
        },
        "savedTests": [dict(r) for r in saved],
        "completedTests": [dict(r) for r in completed],
        "personalSets": [
            {
                "id": r["id"],
                "title": r["title"],
                "mode": r["mode"],
                "durationMinutes": r["duration_minutes"],
                "app": json.loads(r["settings_json"] or "{}").get("app", "excel"),
            }
            for r in personal
        ],
        "sampleExams": samples,
    }


# ---------------------------------------------------------------------------
# Vấn đề 3: PKCE Desktop Google Login + Loopback + 8-char Device Code + Active Devices
# ---------------------------------------------------------------------------
def _base64url_sha256(verifier: str) -> str:
    import base64
    digest = hashlib.sha256(verifier.encode("ascii")).digest()
    return base64.urlsafe_b64encode(digest).decode("ascii").rstrip("=")


class AppCodeBody(BaseModel):
    codeChallenge: str
    state: str = ""
    loopbackPort: int = 0


@router.post("/api/auth/app-code")
def create_app_pkce_code(body: AppCodeBody, user: dict = Depends(require_user)):
    """Web calls this after Google/LMS sign-in on /app-login to mint a 2-min single-use PKCE auth code."""
    if not body.codeChallenge or len(body.codeChallenge) < 20:
        raise HTTPException(400, "Thiếu code_challenge PKCE hợp lệ.")
    code = secrets.token_urlsafe(24)
    uid = _uid(user)
    with _AUTH_LOCK:
        now = time.time()
        for k in [k for k, v in _PKCE_CODES.items() if v["exp"] <= now]:
            _PKCE_CODES.pop(k, None)
        _PKCE_CODES[code] = {
            "userId": uid,
            "username": user.get("username", ""),
            "displayName": user.get("displayName") or user.get("display_name") or user.get("username", ""),
            "role": user.get("role", "student"),
            "studentCode": user.get("studentCode") or user.get("student_code") or "",
            "codeChallenge": body.codeChallenge.strip(),
            "state": body.state.strip(),
            "exp": now + 120,
        }
    q = f"code={code}&state={body.state}"
    loopback_url = f"http://127.0.0.1:{body.loopbackPort}/callback/?{q}" if 1024 <= body.loopbackPort <= 65535 else ""
    return {
        "code": code,
        "expiresInSeconds": 120,
        "deepLink": f"mospractice://auth?{q}",
        "loopbackUrl": loopback_url,
    }


class AppExchangeBody(BaseModel):
    code: str
    codeVerifier: str
    deviceName: str = "Windows PC"


@router.post("/api/auth/app-exchange")
def exchange_app_pkce_code(body: AppExchangeBody):
    """Desktop exchanges single-use PKCE auth code + code_verifier for a session token."""
    with _AUTH_LOCK:
        entry = _PKCE_CODES.pop(body.code.strip(), None)
    if not entry or entry["exp"] <= time.time():
        raise HTTPException(401, "Mã xác thực đã hết hạn hoặc đã được sử dụng.")
    if _base64url_sha256(body.codeVerifier.strip()) != entry["codeChallenge"]:
        raise HTTPException(401, "Xác thực PKCE không hợp lệ.")

    dev_id = "dev_" + uuid.uuid4().hex[:10]
    with _AUTH_LOCK:
        devs = _USER_DEVICES.setdefault(entry["userId"], [])
        devs.append({
            "id": dev_id,
            "deviceName": (body.deviceName or "Windows PC")[:60],
            "connectedAt": _now_iso(),
            "method": "google_pkce",
        })
        if len(devs) > 20:
            del devs[:-20]

    token = issue_token({
        "sub": entry["userId"],
        "id": entry["userId"],
        "username": entry["username"],
        "display_name": entry["displayName"],
        "role": entry["role"],
        "student_code": entry["studentCode"],
        "deviceId": dev_id,
    })
    return {
        "token": token,
        "deviceId": dev_id,
        "user": {
            "id": entry["userId"],
            "username": entry["username"],
            "displayName": entry["displayName"],
            "role": entry["role"],
            "studentCode": entry["studentCode"],
        },
    }


class DeviceStartBody(BaseModel):
    deviceName: str = "Windows PC"


@router.post("/api/auth/device/start")
def device_auth_start(body: DeviceStartBody):
    """Fallback #2: Mint an 8-character human-readable device code (e.g. MOS-4829) for /thiet-bi."""
    alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"
    raw8 = "".join(secrets.choice(alphabet) for _ in range(8))
    user_code = f"{raw8[:4]}-{raw8[4:]}"
    device_code = secrets.token_urlsafe(24)
    with _AUTH_LOCK:
        now = time.time()
        for k in [k for k, v in _DEVICE_CODES.items() if v["exp"] <= now]:
            _DEVICE_CODES.pop(k, None)
        _DEVICE_CODES[device_code] = {
            "userCode": user_code,
            "deviceName": (body.deviceName or "Windows PC")[:60],
            "status": "pending",
            "user": None,
            "token": "",
            "exp": now + 300,
        }
    return {"userCode": user_code, "deviceCode": device_code, "expiresInSeconds": 300, "verifyPath": "/thiet-bi"}


class DeviceApproveBody(BaseModel):
    userCode: str


@router.post("/api/auth/device/approve")
def device_auth_approve(body: DeviceApproveBody, user: dict = Depends(require_user)):
    norm = body.userCode.strip().upper().replace(" ", "")
    if len(norm) == 8 and "-" not in norm:
        norm = f"{norm[:4]}-{norm[4:]}"
    uid = _uid(user)
    with _AUTH_LOCK:
        target = next((v for v in _DEVICE_CODES.values() if v["userCode"] == norm and v["exp"] > time.time()), None)
        if not target:
            raise HTTPException(404, "Mã thiết bị không đúng hoặc đã hết hạn.")
        dev_id = "dev_" + uuid.uuid4().hex[:10]
        u_obj = {
            "id": uid,
            "username": user.get("username", ""),
            "displayName": user.get("displayName") or user.get("display_name") or user.get("username", ""),
            "role": user.get("role", "student"),
            "studentCode": user.get("studentCode") or user.get("student_code") or "",
        }
        target["status"] = "approved"
        target["user"] = u_obj
        target["token"] = issue_token({
            "sub": uid,
            "id": uid,
            "username": u_obj["username"],
            "display_name": u_obj["displayName"],
            "role": u_obj["role"],
            "student_code": u_obj["studentCode"],
            "deviceId": dev_id,
        })
        _USER_DEVICES.setdefault(uid, []).append({
            "id": dev_id,
            "deviceName": target["deviceName"],
            "connectedAt": _now_iso(),
            "method": "device_code",
        })
    return {"ok": True, "deviceName": target["deviceName"]}


@router.get("/api/auth/device/poll")
def device_auth_poll(deviceCode: str = Query(...)):
    with _AUTH_LOCK:
        entry = _DEVICE_CODES.get(deviceCode.strip())
        if not entry or entry["exp"] <= time.time():
            raise HTTPException(404, "Mã thiết bị đã hết hạn.")
        if entry["status"] != "approved":
            return {"status": "pending"}
        _DEVICE_CODES.pop(deviceCode.strip(), None)
        return {"status": "approved", "token": entry["token"], "user": entry["user"]}


@router.get("/api/auth/devices")
def list_connected_devices(user: dict = Depends(require_user)):
    uid = _uid(user)
    with _AUTH_LOCK:
        return {"devices": list(_USER_DEVICES.get(uid, []))}


@router.delete("/api/auth/devices/{device_id}")
def revoke_connected_device(device_id: str, user: dict = Depends(require_user)):
    uid = _uid(user)
    with _AUTH_LOCK:
        devs = _USER_DEVICES.get(uid, [])
        _USER_DEVICES[uid] = [d for d in devs if d["id"] != device_id]
    return {"ok": True}
