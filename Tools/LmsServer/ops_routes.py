"""Phase 1 Operations, Quota Warnings (Neon & Backblaze B2), and Authorized Presigned URL endpoints."""
import os
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

from fastapi import APIRouter, Depends, HTTPException, Query
from fastapi.responses import Response

from auth import require_admin, require_user
from db import get_db
from storage import get_storage

router = APIRouter(tags=["ops"])

# Official free-tier limits (verified Phase 0): Neon 1 GB, Backblaze B2 10 GB
NEON_FREE_LIMIT_BYTES = int(os.environ.get("NEON_QUOTA_BYTES", str(1024 * 1024 * 1024)))
B2_FREE_LIMIT_BYTES = int(os.environ.get("B2_QUOTA_BYTES", str(10 * 1024 * 1024 * 1024)))


def _status_level(pct: float) -> str:
    if pct >= 90.0:
        return "critical"
    if pct >= 75.0:
        return "warn"
    return "ok"


@router.get("/api/admin/ops/quota-status")
def quota_status(user: dict = Depends(require_admin)):
    """Theo dõi dung lượng Neon & Backblaze B2 và cảnh báo sớm khi chạm 75% / 90% giới hạn gói."""
    db = get_db()
    db_bytes = db.get_db_size_bytes()
    db_pct = round((db_bytes / max(1, NEON_FREE_LIMIT_BYTES)) * 100, 2)

    storage = get_storage(Path(os.environ.get("LMS_DATA", "data")))
    b2_stats = storage.list_prefix_stats("")
    b2_bytes = b2_stats["bytes"]
    b2_pct = round((b2_bytes / max(1, B2_FREE_LIMIT_BYTES)) * 100, 2)

    tables = ["users", "classes", "exam_sets", "questions", "attempts", "task_results", "user_objective_mastery", "exam_sessions"]
    counts: dict[str, int] = {}
    for tbl in tables:
        try:
            row = db.fetchone(f"SELECT COUNT(*) AS n FROM {tbl}")
            counts[tbl] = int(row["n"]) if row else 0
        except Exception:
            counts[tbl] = -1

    warnings: list[str] = []
    if db_pct >= 75.0:
        warnings.append(f"Neon PostgreSQL đã dùng {db_pct}% giới hạn ({db_bytes // (1024*1024)} MB). Nên chạy scripts/archive_cold_data.py để đẩy dữ liệu cũ sang B2 hoặc nâng gói Neon Launch.")
    if b2_pct >= 75.0:
        warnings.append(f"Backblaze B2 đã dùng {b2_pct}% hạn mức miễn phí 10 GB ({b2_bytes // (1024*1024)} MB). Kiểm tra Lifecycle Rules hoặc dự trù ~$0.00695/GB/tháng.")

    return {
        "checkedAt": datetime.now(timezone.utc).isoformat(),
        "neon": {
            "backend": db.backend,
            "usedBytes": db_bytes,
            "limitBytes": NEON_FREE_LIMIT_BYTES,
            "usedPercent": db_pct,
            "level": _status_level(db_pct),
            "tableRows": counts,
        },
        "backblazeB2": {
            "objects": b2_stats["objects"],
            "usedBytes": b2_bytes,
            "limitBytes": B2_FREE_LIMIT_BYTES,
            "usedPercent": b2_pct,
            "level": _status_level(b2_pct),
        },
        "warnings": warnings,
    }


@router.get("/api/storage/attempts/{attempt_id}/snapshot-url")
def get_attempt_snapshot_url(
    attempt_id: str,
    expiresSec: int = Query(300, ge=60, le=900),
    user: dict = Depends(require_user),
):
    """Cấp presigned URL ngắn hạn (mặc định 5 phút) tải file chụp bài làm từ B2 sau khi kiểm tra quyền."""
    db = get_db()
    att = db.fetchone("SELECT id, user_id, class_id, snapshot_key FROM attempts WHERE id = ?", (attempt_id,))
    if not att:
        raise HTTPException(404, "Không tìm thấy lượt làm bài")
    if att["user_id"] != user["id"] and user.get("role") != "admin":
        # Giáo viên chỉ được xem nếu lượt làm thuộc lớp mình quản lý
        if user.get("role") == "teacher" and att["class_id"]:
            cls = db.fetchone("SELECT teacher_id FROM classes WHERE id = ?", (att["class_id"],))
            if not cls or cls["teacher_id"] != user["id"]:
                raise HTTPException(403, "Bạn chỉ có quyền xem bài làm của học sinh trong lớp mình")
        else:
            raise HTTPException(403, "Không có quyền truy cập file bài làm này")
    key = (att.get("snapshot_key") or "").strip()
    if not key:
        raise HTTPException(404, "Lượt làm bài này chưa có bản chụp file")
    storage = get_storage(Path(os.environ.get("LMS_DATA", "data")))
    url = storage.presign_get(key, expires_sec=expiresSec)
    if url:
        return {"url": url, "expiresIn": expiresSec, "direct": True}
    # Local dev storage fallback (returns authorized backend download path)
    return {"url": f"/api/storage/attempts/{attempt_id}/snapshot-file", "expiresIn": expiresSec, "direct": False}


@router.get("/api/storage/attempts/{attempt_id}/snapshot-file")
def download_attempt_snapshot_local(attempt_id: str, user: dict = Depends(require_user)):
    """Fallback tải file trực tiếp khi chạy STORAGE_BACKEND=local (dev)."""
    db = get_db()
    att = db.fetchone("SELECT id, user_id, class_id, snapshot_key FROM attempts WHERE id = ?", (attempt_id,))
    if not att:
        raise HTTPException(404, "Không tìm thấy lượt làm bài")
    if att["user_id"] != user["id"] and user.get("role") != "admin":
        if user.get("role") == "teacher" and att["class_id"]:
            cls = db.fetchone("SELECT teacher_id FROM classes WHERE id = ?", (att["class_id"],))
            if not cls or cls["teacher_id"] != user["id"]:
                raise HTTPException(403, "Không có quyền truy cập")
        else:
            raise HTTPException(403, "Không có quyền truy cập")
    key = (att.get("snapshot_key") or "").strip()
    storage = get_storage(Path(os.environ.get("LMS_DATA", "data")))
    if not key or not storage.exists(key):
        raise HTTPException(404, "Không tìm thấy file chụp")
    fname = Path(key).name
    return Response(
        storage.get_bytes(key),
        media_type="application/octet-stream",
        headers={"Content-Disposition": f'attachment; filename="{fname}"'},
    )
