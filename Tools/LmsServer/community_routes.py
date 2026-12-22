"""Phase 8: Community Hub, Public Profiles, Weekly Leaderboard (with anonymous mode),
Exam Library & Ratings, Q&A Discussions with Moderation, and Full Account Deletion (Neon + B2).
"""
from __future__ import annotations

import json
import uuid
from datetime import datetime, timedelta, timezone
from typing import Any

from fastapi import APIRouter, Depends, HTTPException, Query, Request
from pydantic import BaseModel

from auth import require_user
from storage import get_public_storage, get_storage

router = APIRouter(prefix="/api", tags=["community"])


def _require_moderator(user=Depends(require_user)):
    if user.get("role") not in ("admin", "teacher"):
        raise HTTPException(403, "Chỉ giáo viên hoặc quản trị viên mới có quyền kiểm duyệt.")
    return user


def _db():
    import server
    return server._v2_db


def _uid(user: dict[str, Any]) -> str:
    return str(user.get("id") or user.get("sub") or "")


def _now_iso() -> str:
    return datetime.now(timezone.utc).isoformat()


def _safe_json_list(raw: Any) -> list[str]:
    if isinstance(raw, list):
        return [str(x) for x in raw]
    try:
        v = json.loads(raw or "[]")
        return [str(x) for x in v] if isinstance(v, list) else []
    except Exception:
        return []


def _compute_badges(db, user_id: str) -> list[dict[str, str]]:
    row = db.fetchone(
        """SELECT COUNT(*) AS cnt, COALESCE(MAX(score_1000), 0) AS best_score,
                  COUNT(DISTINCT app) AS apps
           FROM attempts WHERE user_id=? AND status='submitted'""",
        (user_id,),
    ) or {}
    cnt = int(row.get("cnt") or 0)
    best = int(row.get("best_score") or 0)
    apps = int(row.get("apps") or 0)
    badges: list[dict[str, str]] = []
    if cnt >= 1:
        badges.append({"id": "first_attempt", "label": "Khởi động MOS"})
    if best >= 700:
        badges.append({"id": "mos_pass", "label": "Đạt chuẩn MOS (≥700)"})
    if best >= 900:
        badges.append({"id": "mos_master", "label": "Xuất sắc (≥900)"})
    if apps >= 3:
        badges.append({"id": "tri_subject", "label": "Chinh phục 3 môn"})
    return badges


# ---------------------------------------------------------------------------
# 1. Opt-in Public Profile & Privacy Settings
# ---------------------------------------------------------------------------
class ProfileSettingsReq(BaseModel):
    is_public: bool = False
    anonymous_leaderboard: bool = False
    bio: str = ""
    target_exams: list[str] = ["MO-210"]


@router.get("/community/profile/me")
def get_my_community_profile(user=Depends(require_user)):
    db = _db()
    uid = _uid(user)
    row = db.fetchone("SELECT * FROM community_profiles WHERE user_id=?", (uid,))
    if not row:
        return {
            "user_id": uid,
            "is_public": False,
            "anonymous_leaderboard": False,
            "bio": "",
            "target_exams": ["MO-210"],
            "badges": _compute_badges(db, uid),
        }
    return {
        "user_id": uid,
        "is_public": bool(row.get("is_public")),
        "anonymous_leaderboard": bool(row.get("anonymous_leaderboard")),
        "bio": row.get("bio") or "",
        "target_exams": _safe_json_list(row.get("target_exams_json")),
        "badges": _compute_badges(db, uid),
    }


@router.put("/community/profile/me")
def update_my_community_profile(req: ProfileSettingsReq, user=Depends(require_user)):
    db = _db()
    uid = _uid(user)
    now = _now_iso()
    bio = (req.bio or "").strip()[:280]
    targets = json.dumps(req.target_exams[:6], ensure_ascii=False)
    existing = db.fetchone("SELECT user_id FROM community_profiles WHERE user_id=?", (uid,))
    if existing:
        db.execute(
            """UPDATE community_profiles
               SET is_public=?, anonymous_leaderboard=?, bio=?, target_exams_json=?, updated_at=?
               WHERE user_id=?""",
            (1 if req.is_public else 0, 1 if req.anonymous_leaderboard else 0, bio, targets, now, uid),
        )
    else:
        db.execute(
            """INSERT INTO community_profiles (user_id, is_public, anonymous_leaderboard, bio, target_exams_json, updated_at)
               VALUES (?, ?, ?, ?, ?, ?)""",
            (uid, 1 if req.is_public else 0, 1 if req.anonymous_leaderboard else 0, bio, targets, now),
        )
    db.commit()
    return get_my_community_profile(user)


@router.get("/community/profiles/{target_user_id}")
def get_public_profile(target_user_id: str, request: Request):
    db = _db()
    cp = db.fetchone("SELECT * FROM community_profiles WHERE user_id=?", (target_user_id,))
    if not cp or not cp.get("is_public"):
        raise HTTPException(404, "Hồ sơ này đang ở chế độ riêng tư hoặc không tồn tại.")
    u = db.fetchone("SELECT id, display_name, role, avatar_json FROM users WHERE id=?", (target_user_id,))
    if not u:
        raise HTTPException(404, "Không tìm thấy người dùng.")
    stats = db.fetchone(
        """SELECT COUNT(*) AS attempts, COALESCE(AVG(score_1000), 0) AS avg_score
           FROM attempts WHERE user_id=? AND status='submitted'""",
        (target_user_id,),
    ) or {}
    return {
        "user_id": u["id"],
        "name": u["display_name"],
        "avatar": u.get("avatar_json") or "",
        "bio": cp.get("bio") or "",
        "target_exams": _safe_json_list(cp.get("target_exams_json")),
        "badges": _compute_badges(db, target_user_id),
        "attempts": int(stats.get("attempts") or 0),
        "avg_score": round(float(stats.get("avg_score") or 0), 1),
    }


# ---------------------------------------------------------------------------
# 2. Community Exam Library (Publish, Filter, Rate)
# ---------------------------------------------------------------------------
class PublishExamReq(BaseModel):
    app: str = "excel"
    title: str
    description: str = ""
    objective_tags: list[str] = []
    is_public: bool = True


class RateExamReq(BaseModel):
    rating: int
    comment: str = ""


@router.get("/community/exams")
def list_community_exams(
    app: str = Query("all"),
    q: str = Query(""),
    objective: str = Query(""),
):
    db = _db()
    sql = """
        SELECT m.exam_id, m.owner_id, m.app, m.title, m.description, m.objective_tags_json,
               m.is_public, m.updated_at,
               COALESCE(u.display_name, 'Giáo viên MosPractice') AS author_name,
               COALESCE(es.attempt_count, 0) AS attempt_count,
               COALESCE(es.avg_score_1000, 0) AS avg_score
        FROM community_exam_meta m
        LEFT JOIN users u ON u.id = m.owner_id
        LEFT JOIN exam_stats es ON es.exam_id = m.exam_id
        WHERE m.is_public = 1
    """
    params: list[Any] = []
    if app and app.lower() != "all":
        sql += " AND LOWER(m.app) = ?"
        params.append(app.lower())
    if q.strip():
        sql += " AND (LOWER(m.title) LIKE ? OR LOWER(m.description) LIKE ?)"
        like = f"%{q.strip().lower()}%"
        params.extend([like, like])
    sql += " ORDER BY m.updated_at DESC LIMIT 100"
    rows = db.fetchall(sql, tuple(params))

    # Attach ratings summary
    rating_rows = db.fetchall(
        "SELECT exam_id, AVG(rating) AS avg_rating, COUNT(*) AS rating_count FROM community_reviews GROUP BY exam_id"
    )
    ratings_map = {r["exam_id"]: r for r in rating_rows}

    items = []
    obj_filter = objective.strip().lower()
    for r in rows:
        tags = _safe_json_list(r.get("objective_tags_json"))
        if obj_filter and not any(obj_filter in t.lower() for t in tags):
            continue
        rm = ratings_map.get(r["exam_id"]) or {}
        items.append({
            "exam_id": r["exam_id"],
            "app": r["app"],
            "title": r["title"],
            "description": r["description"],
            "author_name": r["author_name"],
            "objective_tags": tags,
            "attempt_count": int(r.get("attempt_count") or 0),
            "avg_score": round(float(r.get("avg_score") or 0), 1),
            "avg_rating": round(float(rm.get("avg_rating") or 0), 2),
            "rating_count": int(rm.get("rating_count") or 0),
            "updated_at": r["updated_at"],
        })
    return {"items": items}


@router.post("/community/exams/{exam_id}/publish")
def publish_community_exam(exam_id: str, req: PublishExamReq, user=Depends(require_user)):
    db = _db()
    uid = _uid(user)
    app_norm = (req.app or "excel").strip().lower()
    if app_norm not in ("excel", "word", "powerpoint"):
        raise HTTPException(400, "Môn không hợp lệ (excel | word | powerpoint).")
    existing = db.fetchone("SELECT * FROM community_exam_meta WHERE exam_id=?", (exam_id,))
    if existing and existing["owner_id"] != uid and user.get("role") not in ("admin", "teacher"):
        raise HTTPException(403, "Bạn không có quyền chỉnh sửa trạng thái công khai của đề này.")
    now = _now_iso()
    tags_json = json.dumps(req.objective_tags[:12], ensure_ascii=False)
    if existing:
        db.execute(
            """UPDATE community_exam_meta
               SET app=?, title=?, description=?, objective_tags_json=?, is_public=?, updated_at=?
               WHERE exam_id=?""",
            (app_norm, req.title.strip(), req.description.strip(), tags_json, 1 if req.is_public else 0, now, exam_id),
        )
    else:
        db.execute(
            """INSERT INTO community_exam_meta (exam_id, owner_id, app, title, description, objective_tags_json, is_public, updated_at)
               VALUES (?, ?, ?, ?, ?, ?, ?, ?)""",
            (exam_id, uid, app_norm, req.title.strip(), req.description.strip(), tags_json, 1 if req.is_public else 0, now),
        )
    db.commit()
    return {"ok": True, "exam_id": exam_id, "is_public": req.is_public}


@router.post("/community/exams/{exam_id}/rate")
def rate_community_exam(exam_id: str, req: RateExamReq, user=Depends(require_user)):
    if req.rating < 1 or req.rating > 5:
        raise HTTPException(400, "Điểm đánh giá phải từ 1 đến 5 sao.")
    db = _db()
    uid = _uid(user)
    now = _now_iso()
    existing = db.fetchone("SELECT id FROM community_reviews WHERE exam_id=? AND user_id=?", (exam_id, uid))
    if existing:
        db.execute(
            "UPDATE community_reviews SET rating=?, comment=?, created_at=? WHERE id=?",
            (req.rating, (req.comment or "").strip()[:500], now, existing["id"]),
        )
    else:
        db.execute(
            "INSERT INTO community_reviews (id, exam_id, user_id, rating, comment, created_at) VALUES (?, ?, ?, ?, ?, ?)",
            (uuid.uuid4().hex[:12], exam_id, uid, req.rating, (req.comment or "").strip()[:500], now),
        )
    db.commit()
    agg = db.fetchone("SELECT AVG(rating) AS avg_rating, COUNT(*) AS rating_count FROM community_reviews WHERE exam_id=?", (exam_id,)) or {}
    return {
        "ok": True,
        "exam_id": exam_id,
        "avg_rating": round(float(agg.get("avg_rating") or 0), 2),
        "rating_count": int(agg.get("rating_count") or 0),
    }


# ---------------------------------------------------------------------------
# 3. Q&A Discussions & Moderation Reports
# ---------------------------------------------------------------------------
class CreateCommentReq(BaseModel):
    body: str
    parent_id: str = ""


class CreateReportReq(BaseModel):
    target_type: str  # exam | comment | user
    target_id: str
    reason: str


class ResolveReportReq(BaseModel):
    action: str = "resolve"  # resolve | dismiss | hide_target


@router.get("/community/exams/{exam_id}/comments")
def list_exam_comments(exam_id: str):
    db = _db()
    rows = db.fetchall(
        """SELECT c.id, c.exam_id, c.user_id, c.parent_id, c.body, c.created_at,
                  COALESCE(u.display_name, 'Thành viên') AS author_name,
                  COALESCE(u.role, 'student') AS author_role
           FROM community_comments c
           LEFT JOIN users u ON u.id = c.user_id
           WHERE c.exam_id = ? AND c.is_hidden = 0
           ORDER BY c.created_at ASC LIMIT 200""",
        (exam_id,),
    )
    return {"items": rows}


@router.post("/community/exams/{exam_id}/comments")
def create_exam_comment(exam_id: str, req: CreateCommentReq, user=Depends(require_user)):
    body = (req.body or "").strip()
    if len(body) < 2:
        raise HTTPException(400, "Nội dung bình luận quá ngắn.")
    db = _db()
    cid = uuid.uuid4().hex[:12]
    now = _now_iso()
    db.execute(
        "INSERT INTO community_comments (id, exam_id, user_id, parent_id, body, is_hidden, created_at) VALUES (?, ?, ?, ?, ?, 0, ?)",
        (cid, exam_id, _uid(user), (req.parent_id or "").strip(), body[:1200], now),
    )
    db.commit()
    return {"id": cid, "exam_id": exam_id, "body": body[:1200], "created_at": now}


@router.post("/community/reports")
def create_report(req: CreateReportReq, user=Depends(require_user)):
    if req.target_type not in ("exam", "comment", "user"):
        raise HTTPException(400, "Loại đối tượng báo cáo không hợp lệ.")
    reason = (req.reason or "").strip()
    if len(reason) < 3:
        raise HTTPException(400, "Vui lòng nhập lý do báo cáo.")
    db = _db()
    rid = uuid.uuid4().hex[:12]
    db.execute(
        "INSERT INTO community_reports (id, target_type, target_id, reporter_id, reason, status, created_at) VALUES (?, ?, ?, ?, ?, 'open', ?)",
        (rid, req.target_type, req.target_id.strip(), _uid(user), reason[:500], _now_iso()),
    )
    db.commit()
    return {"ok": True, "id": rid, "status": "open"}


@router.get("/community/moderation/reports")
def list_moderation_reports(user=Depends(_require_moderator)):
    db = _db()
    rows = db.fetchall(
        """SELECT r.*, COALESCE(u.display_name, 'Ẩn danh') AS reporter_name
           FROM community_reports r
           LEFT JOIN users u ON u.id = r.reporter_id
           ORDER BY CASE WHEN r.status='open' THEN 0 ELSE 1 END, r.created_at DESC
           LIMIT 100"""
    )
    return {"items": rows}


@router.post("/community/moderation/reports/{report_id}/resolve")
def resolve_moderation_report(report_id: str, req: ResolveReportReq, user=Depends(_require_moderator)):
    db = _db()
    rep = db.fetchone("SELECT * FROM community_reports WHERE id=?", (report_id,))
    if not rep:
        raise HTTPException(404, "Không tìm thấy báo cáo.")
    new_status = "dismissed" if req.action == "dismiss" else "resolved"
    db.execute("UPDATE community_reports SET status=? WHERE id=?", (new_status, report_id))
    if req.action == "hide_target":
        if rep["target_type"] == "comment":
            db.execute("UPDATE community_comments SET is_hidden=1 WHERE id=?", (rep["target_id"],))
        elif rep["target_type"] == "exam":
            db.execute("UPDATE community_exam_meta SET is_public=0 WHERE exam_id=?", (rep["target_id"],))
    db.commit()
    return {"ok": True, "id": report_id, "status": new_status}


# ---------------------------------------------------------------------------
# 4. Subject & Weekly Leaderboard (Respects Anonymous Opt-In)
# ---------------------------------------------------------------------------
@router.get("/community/leaderboard")
def get_community_leaderboard(
    app: str = Query("all"),
    period: str = Query("week"),  # week | all
    limit: int = Query(30, ge=1, le=100),
):
    db = _db()
    where = ["a.status = 'submitted'"]
    params: list[Any] = []
    if app and app.lower() != "all":
        where.append("LOWER(a.app) = ?")
        params.append(app.lower())
    if period == "week":
        cutoff = (datetime.now(timezone.utc) - timedelta(days=7)).isoformat()
        where.append("a.submitted_at >= ?")
        params.append(cutoff)

    sql = f"""
        SELECT a.user_id,
               COUNT(*) AS attempts,
               AVG(a.score_1000) AS avg_score,
               MAX(a.score_1000) AS best_score,
               SUM(CASE WHEN a.passed = 1 THEN 1 ELSE 0 END) AS passed_count,
               COALESCE(u.display_name, 'Học viên') AS user_name,
               COALESCE(cp.anonymous_leaderboard, 0) AS is_anon,
               COALESCE(cp.is_public, 0) AS is_public
        FROM attempts a
        LEFT JOIN users u ON u.id = a.user_id
        LEFT JOIN community_profiles cp ON cp.user_id = a.user_id
        WHERE {' AND '.join(where)}
        GROUP BY a.user_id, u.display_name, cp.anonymous_leaderboard, cp.is_public
        ORDER BY best_score DESC, avg_score DESC, attempts DESC
        LIMIT ?
    """
    params.append(limit)
    rows = db.fetchall(sql, tuple(params))

    items = []
    for idx, r in enumerate(rows, start=1):
        is_anon = bool(r.get("is_anon"))
        uid = str(r["user_id"])
        items.append({
            "rank": idx,
            "user_id": None if is_anon else uid,
            "display_name": f"Học viên ẩn danh #{uid[-4:].upper()}" if is_anon else r["user_name"],
            "is_anonymous": is_anon,
            "is_public_profile": (not is_anon) and bool(r.get("is_public")),
            "attempts": int(r.get("attempts") or 0),
            "avg_score": round(float(r.get("avg_score") or 0), 1),
            "best_score": int(r.get("best_score") or 0),
            "passed_count": int(r.get("passed_count") or 0),
        })
    return {"app": app, "period": period, "items": items}


# ---------------------------------------------------------------------------
# 5. Full Account & Data Deletion (Neon + Backblaze B2)
# ---------------------------------------------------------------------------
class DeleteAccountReq(BaseModel):
    confirm: str


@router.delete("/account/me")
def delete_my_account(req: DeleteAccountReq, user=Depends(require_user)):
    confirm = (req.confirm or "").strip().upper()
    if confirm not in ("XOA TAI KHOAN", "DELETE ACCOUNT"):
        raise HTTPException(400, "Vui lòng nhập chính xác 'XOA TAI KHOAN' để xác nhận xóa vĩnh viễn.")

    db = _db()
    uid = _uid(user)

    # 1. Collect & delete all Backblaze B2 / object storage artifacts for this user
    priv_store = get_storage()
    pub_store = get_public_storage()
    b2_keys: list[str] = []
    try:
        snap_rows = db.fetchall("SELECT snapshot_key, checks_archive_key FROM attempts WHERE user_id=?", (uid,))
        for r in snap_rows:
            if r.get("snapshot_key"):
                b2_keys.append(str(r["snapshot_key"]))
            if r.get("checks_archive_key"):
                b2_keys.append(str(r["checks_archive_key"]))
    except Exception:
        pass

    deleted_b2 = priv_store.delete_keys(b2_keys)
    for app_name in ("excel", "word", "powerpoint"):
        deleted_b2 += priv_store.delete_prefix(f"{app_name}/submissions/{uid}")
        deleted_b2 += priv_store.delete_prefix(f"{app_name}/exports/{uid}")
    deleted_b2 += pub_store.delete_prefix(f"avatars/{uid}")

    # 2. Cascade delete user data in Neon / SQLite
    tables_by_user_id = [
        ("user_sessions", "user_id"),
        ("task_results", "user_id"),
        ("attempts", "user_id"),
        ("user_objective_mastery", "user_id"),
        ("community_comments", "user_id"),
        ("community_reviews", "user_id"),
        ("community_reports", "reporter_id"),
        ("community_profiles", "user_id"),
        ("community_exam_meta", "owner_id"),
        ("class_members", "user_id"),
    ]
    deleted_rows = 0
    for tbl, col in tables_by_user_id:
        try:
            db.execute(f"DELETE FROM {tbl} WHERE {col}=?", (uid,))
            deleted_rows += 1
        except Exception:
            pass
    try:
        db.execute("DELETE FROM users WHERE id=?", (uid,))
    except Exception:
        pass
    db.commit()

    return {
        "ok": True,
        "deleted_user_id": uid,
        "deleted_b2_objects": deleted_b2,
        "purged_tables": deleted_rows + 1,
        "message": "Tài khoản và toàn bộ dữ liệu trên Neon & Backblaze B2 đã được xóa vĩnh viễn.",
    }
