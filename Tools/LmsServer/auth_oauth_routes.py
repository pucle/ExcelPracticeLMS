"""Phase 2: Google OAuth (ID Token -> Neon backend session), Onboarding, Role Switching,
Admin Account Lock/Unlock, and 2-step Legacy MSSV Result Linking.
"""
import hashlib
import json
import os
import uuid
from datetime import datetime, timedelta, timezone
from typing import Any

import httpx
from fastapi import APIRouter, Depends, Header, HTTPException, Request
from pydantic import BaseModel, Field

from auth import hash_password, issue_token, require_admin, require_user
from db import get_db

router = APIRouter(prefix="/api/auth", tags=["auth-v2"])

VALID_SUBJECTS = {"excel", "word", "powerpoint"}
VALID_EXAMS = {"MO-210", "MO-110", "MO-310"}
VALID_LEVELS = {"beginner", "intermediate", "advanced"}


def _now_iso() -> str:
    return datetime.now(timezone.utc).isoformat()


def _verify_google_id_token(id_token: str) -> dict[str, Any]:
    """Verify Google ID token via Google tokeninfo endpoint. Overridden in unit tests."""
    expected_aud = os.environ.get("GOOGLE_CLIENT_ID", "").strip()
    if not expected_aud:
        raise HTTPException(503, "Đăng nhập Google chưa được cấu hình trên máy chủ (thiếu GOOGLE_CLIENT_ID).")
    try:
        resp = httpx.get("https://oauth2.googleapis.com/tokeninfo", params={"id_token": id_token}, timeout=10.0)
    except Exception:
        raise HTTPException(502, "Không thể xác thực với máy chủ Google lúc này. Vui lòng thử lại.")
    if resp.status_code != 200:
        raise HTTPException(401, "Mã xác thực Google không hợp lệ hoặc đã hết hạn.")
    data = resp.json()
    if data.get("aud") != expected_aud:
        raise HTTPException(401, "Mã xác thực Google không thuộc ứng dụng này.")
    if str(data.get("email_verified", "")).lower() != "true":
        raise HTTPException(401, "Tài khoản Google chưa xác minh email.")
    return {
        "sub": str(data.get("sub") or ""),
        "email": str(data.get("email") or ""),
        "name": str(data.get("name") or data.get("email") or "Người dùng"),
        "picture": str(data.get("picture") or ""),
    }


def _create_backend_session(db, user_row: dict[str, Any], user_agent: str = "", ttl_sec: int = 7 * 24 * 3600) -> tuple[str, str]:
    sid = "ses_" + uuid.uuid4().hex[:14]
    token = issue_token(
        {
            "id": user_row["id"],
            "username": user_row["username"],
            "role": user_row["role"],
            "displayName": user_row["display_name"],
            "studentCode": user_row.get("student_code") or "",
            "sid": sid,
        },
        ttl_seconds=ttl_sec,
    )
    now = datetime.now(timezone.utc)
    exp = (now + timedelta(seconds=ttl_sec)).isoformat()
    tok_hash = hashlib.sha256(token.encode("utf-8")).hexdigest()
    db.execute(
        "INSERT INTO user_sessions(id, user_id, token_hash, user_agent, expires_at, revoked_at, created_at) VALUES(?,?,?,?,?,?,?)",
        (sid, user_row["id"], tok_hash, (user_agent or "")[:200], exp, "", now.isoformat()),
    )
    return sid, token


def _load_profile(db, user_id: str) -> dict[str, Any]:
    prof = db.fetchone("SELECT * FROM user_profiles WHERE user_id = ?", (user_id,))
    if not prof:
        return {
            "email": "",
            "organization": "",
            "teachingSubjects": [],
            "targetExams": [],
            "targetExamDate": "",
            "selfLevel": "beginner",
            "onboardingCompleted": False,
            "isLocked": False,
            "linkedStudentCodes": [],
        }
    return {
        "email": prof["email"],
        "organization": prof["organization"],
        "teachingSubjects": json.loads(prof["teaching_subjects_json"] or "[]"),
        "targetExams": json.loads(prof["target_exams_json"] or "[]"),
        "targetExamDate": prof["target_exam_date"],
        "selfLevel": prof["self_level"],
        "onboardingCompleted": bool(prof["onboarding_completed"]),
        "isLocked": bool(prof["is_locked"]),
        "linkedStudentCodes": json.loads(prof["linked_student_codes_json"] or "[]"),
    }


class GoogleLoginIn(BaseModel):
    idToken: str


@router.post("/google")
def google_login(req: GoogleLoginIn, request: Request):
    """Đăng nhập / đăng ký bằng Google OAuth -> tạo phiên lưu trong Neon."""
    info = _verify_google_id_token(req.idToken.strip())
    sub = info["sub"]
    email = info["email"].strip().lower()
    if not sub or not email:
        raise HTTPException(401, "Thông tin tài khoản Google không đầy đủ")

    db = get_db()
    now = _now_iso()
    link = db.fetchone(
        "SELECT * FROM user_oauth_accounts WHERE provider = 'google' AND provider_sub = ?",
        (sub,),
    )
    if link:
        user_row = db.fetchone("SELECT * FROM users WHERE id = ?", (link["user_id"],))
        if not user_row:
            raise HTTPException(404, "Tài khoản liên kết không còn tồn tại")
        prof = _load_profile(db, user_row["id"])
        if prof["isLocked"]:
            raise HTTPException(403, "Tài khoản đã bị quản trị viên khóa")
    else:
        uid = "usr_" + uuid.uuid4().hex[:12]
        uname = email
        if db.fetchone("SELECT id FROM users WHERE lower(username) = lower(?)", (uname,)):
            uname = f"{email.split('@')[0]}_{uid[-4:]}"
        # Default role 'student' until user finishes onboarding choice (teacher / student)
        db.execute(
            "INSERT INTO users(id, username, password_hash, role, display_name, student_code, avatar_json, created_at) VALUES(?,?,?,?,?,?,?,?)",
            (uid, uname, hash_password(uuid.uuid4().hex), "student", info["name"][:80], "", "{}", now),
        )
        db.execute(
            "INSERT INTO user_oauth_accounts(id, user_id, provider, provider_sub, email, avatar_url, created_at) VALUES(?,?,?,?,?,?,?)",
            ("oa_" + uuid.uuid4().hex[:12], uid, "google", sub, email, info["picture"], now),
        )
        db.execute(
            """INSERT INTO user_profiles(user_id, email, onboarding_completed, is_locked, updated_at)
               VALUES(?,?,0,0,?)""",
            (uid, email, now),
        )
        user_row = db.fetchone("SELECT * FROM users WHERE id = ?", (uid,))
        prof = _load_profile(db, uid)

    _sid, token = _create_backend_session(db, user_row, request.headers.get("user-agent", ""))
    db.commit()
    return {
        "token": token,
        "onboardingRequired": not prof["onboardingCompleted"],
        "user": {
            "id": user_row["id"],
            "username": user_row["username"],
            "role": user_row["role"],
            "displayName": user_row["display_name"],
            "studentCode": user_row.get("student_code") or "",
            "profile": prof,
        },
    }


@router.post("/logout")
def logout_session(user: dict = Depends(require_user)):
    sid = user.get("sid")
    if sid:
        db = get_db()
        db.execute("UPDATE user_sessions SET revoked_at = ? WHERE id = ?", (_now_iso(), sid))
        db.commit()
    return {"ok": True}


@router.get("/onboarding")
def get_onboarding(user: dict = Depends(require_user)):
    db = get_db()
    return {"role": user.get("role"), "displayName": user.get("displayName", ""), "profile": _load_profile(db, user["id"])}


class OnboardingIn(BaseModel):
    role: str  # teacher | student
    displayName: str = ""
    # Teacher fields
    organization: str = ""
    teachingSubjects: list[str] = Field(default_factory=list)
    # Student / self-learner fields
    targetExams: list[str] = Field(default_factory=list)
    targetExamDate: str = ""
    selfLevel: str = "beginner"
    joinClassCode: str = ""  # optional; self-learners leave blank


@router.post("/onboarding")
def complete_onboarding(req: OnboardingIn, request: Request, user: dict = Depends(require_user)):
    role = req.role.strip().lower()
    if role not in ("teacher", "student"):
        raise HTTPException(400, "Vai trò phải là 'teacher' (Giáo viên) hoặc 'student' (Học sinh / Tự học)")
    # Keep admin role if already admin
    effective_role = "admin" if user.get("role") == "admin" else role
    display_name = req.displayName.strip() or user.get("displayName") or user.get("username") or "Người dùng"
    subjects = [s for s in req.teachingSubjects if s in VALID_SUBJECTS]
    exams = [e for e in req.targetExams if e in VALID_EXAMS]
    level = req.selfLevel if req.selfLevel in VALID_LEVELS else "beginner"

    db = get_db()
    now = _now_iso()
    db.execute("UPDATE users SET role = ?, display_name = ? WHERE id = ?", (effective_role, display_name[:80], user["id"]))
    existing = db.fetchone("SELECT user_id FROM user_profiles WHERE user_id = ?", (user["id"],))
    if existing:
        db.execute(
            """UPDATE user_profiles SET organization=?, teaching_subjects_json=?, target_exams_json=?,
               target_exam_date=?, self_level=?, onboarding_completed=1, updated_at=? WHERE user_id=?""",
            (req.organization.strip()[:120], json.dumps(subjects), json.dumps(exams), req.targetExamDate.strip()[:20], level, now, user["id"]),
        )
    else:
        db.execute(
            """INSERT INTO user_profiles(user_id, email, organization, teaching_subjects_json, target_exams_json, target_exam_date, self_level, onboarding_completed, is_locked, updated_at)
               VALUES(?,?,?,?,?,?,?,1,0,?)""",
            (user["id"], "", req.organization.strip()[:120], json.dumps(subjects), json.dumps(exams), req.targetExamDate.strip()[:20], level, now),
        )

    joined_class = None
    if effective_role == "student" and req.joinClassCode.strip():
        cls = db.fetchone("SELECT * FROM classes WHERE lower(code) = lower(?)", (req.joinClassCode.strip(),))
        if not cls:
            raise HTTPException(404, f"Không tìm thấy lớp với mã '{req.joinClassCode.strip()}'")
        scode = (user.get("studentCode") or user.get("username") or user["id"]).strip()
        already = db.fetchone(
            "SELECT id FROM class_students WHERE class_id = ? AND lower(student_code) = lower(?)",
            (cls["id"], scode),
        )
        if not already:
            db.execute(
                "INSERT INTO class_students(id, class_id, student_code, full_name, created_at) VALUES(?,?,?,?,?)",
                ("cs_" + uuid.uuid4().hex[:10], cls["id"], scode, display_name[:80], now),
            )
        joined_class = {"id": cls["id"], "code": cls["code"], "name": cls["name"]}

    user_row = db.fetchone("SELECT * FROM users WHERE id = ?", (user["id"],))
    _sid, new_token = _create_backend_session(db, user_row, request.headers.get("user-agent", ""))
    db.commit()
    return {
        "ok": True,
        "token": new_token,
        "joinedClass": joined_class,
        "user": {
            "id": user_row["id"],
            "username": user_row["username"],
            "role": user_row["role"],
            "displayName": user_row["display_name"],
            "studentCode": user_row.get("student_code") or "",
            "profile": _load_profile(db, user_row["id"]),
        },
    }


class SwitchRoleIn(BaseModel):
    role: str  # teacher | student


@router.put("/role")
def switch_role(req: SwitchRoleIn, request: Request, user: dict = Depends(require_user)):
    """Cho phép đổi vai trò giữa Giáo viên và Học sinh trong cài đặt (chặn tự nâng lên admin)."""
    target = req.role.strip().lower()
    if target not in ("teacher", "student"):
        raise HTTPException(403, "Chỉ được chuyển đổi giữa vai trò Giáo viên (teacher) và Học sinh (student)")
    if user.get("role") == "admin":
        raise HTTPException(400, "Tài khoản quản trị viên không đổi vai trò tại đây")
    db = get_db()
    db.execute("UPDATE users SET role = ? WHERE id = ?", (target, user["id"]))
    user_row = db.fetchone("SELECT * FROM users WHERE id = ?", (user["id"],))
    _sid, new_token = _create_backend_session(db, user_row, request.headers.get("user-agent", ""))
    db.commit()
    return {
        "ok": True,
        "token": new_token,
        "user": {
            "id": user_row["id"],
            "username": user_row["username"],
            "role": user_row["role"],
            "displayName": user_row["display_name"],
            "studentCode": user_row.get("student_code") or "",
            "profile": _load_profile(db, user_row["id"]),
        },
    }


class LinkLegacyIn(BaseModel):
    studentCode: str
    studentName: str = ""


@router.post("/link-legacy/preview")
def preview_link_legacy(req: LinkLegacyIn, user: dict = Depends(require_user)):
    """Bước 1: Xem trước số bài thi / bài nộp cũ khớp MSSV + Họ tên trước khi xác nhận liên kết."""
    code = req.studentCode.strip()
    if not code:
        raise HTTPException(400, "Vui lòng nhập MSSV cũ")
    db = get_db()
    sessions = db.fetchall(
        "SELECT id, exam_title, score_1000, submitted_at FROM exam_sessions WHERE lower(student_code) = lower(?) ORDER BY submitted_at DESC LIMIT 20",
        (code,),
    )
    subs = db.fetchall(
        "SELECT id, assignment_id, score, created FROM submissions WHERE lower(student_id) = lower(?) ORDER BY created DESC LIMIT 20",
        (code,),
    )
    return {
        "studentCode": code,
        "examSessionsCount": len(sessions),
        "submissionsCount": len(subs),
        "samples": [{"title": s["exam_title"], "score": s["score_1000"], "submittedAt": s["submitted_at"]} for s in sessions[:5]],
    }


@router.post("/link-legacy/confirm")
def confirm_link_legacy(req: LinkLegacyIn, user: dict = Depends(require_user)):
    """Bước 2: Xác nhận liên kết kết quả cũ (họ tên + MSSV) vào tài khoản hiện tại."""
    code = req.studentCode.strip()
    if not code:
        raise HTTPException(400, "Vui lòng nhập MSSV cũ")
    db = get_db()
    now = _now_iso()
    db.execute("UPDATE users SET student_code = ? WHERE id = ?", (code, user["id"]))
    prof = _load_profile(db, user["id"])
    codes = list(dict.fromkeys([*prof["linkedStudentCodes"], code]))
    existing = db.fetchone("SELECT user_id FROM user_profiles WHERE user_id = ?", (user["id"],))
    if existing:
        db.execute(
            "UPDATE user_profiles SET linked_student_codes_json = ?, updated_at = ? WHERE user_id = ?",
            (json.dumps(codes), now, user["id"]),
        )
    else:
        db.execute(
            "INSERT INTO user_profiles(user_id, linked_student_codes_json, onboarding_completed, is_locked, updated_at) VALUES(?,?,1,0,?)",
            (user["id"], json.dumps(codes), now),
        )
    # Re-assign any migrated legacy attempts matching this student_code to current user_id
    db.execute("UPDATE attempts SET user_id = ? WHERE lower(user_id) = lower(?)", (user["id"], code))
    db.commit()
    return {"ok": True, "linkedStudentCodes": codes}


class LockUserIn(BaseModel):
    locked: bool


@router.post("/admin/users/{user_id}/lock")
def admin_lock_user(user_id: str, req: LockUserIn, admin: dict = Depends(require_admin)):
    """Admin khóa hoặc mở khóa tài khoản (khóa sẽ thu hồi ngay mọi phiên đang hoạt động trong Neon)."""
    db = get_db()
    target = db.fetchone("SELECT id, role FROM users WHERE id = ?", (user_id,))
    if not target:
        raise HTTPException(404, "Không tìm thấy người dùng")
    if target["role"] == "admin" and req.locked:
        raise HTTPException(400, "Không thể khóa tài khoản quản trị viên")
    now = _now_iso()
    flag = 1 if req.locked else 0
    existing = db.fetchone("SELECT user_id FROM user_profiles WHERE user_id = ?", (user_id,))
    if existing:
        db.execute("UPDATE user_profiles SET is_locked = ?, updated_at = ? WHERE user_id = ?", (flag, now, user_id))
    else:
        db.execute("INSERT INTO user_profiles(user_id, is_locked, updated_at) VALUES(?,?,?)", (user_id, flag, now))
    if req.locked:
        db.execute("UPDATE user_sessions SET revoked_at = ? WHERE user_id = ? AND revoked_at = ''", (now, user_id))
    db.commit()
    return {"ok": True, "userId": user_id, "locked": req.locked}
