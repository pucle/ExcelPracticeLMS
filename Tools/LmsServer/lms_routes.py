"""LMS v2 routes: Auth, Users, Classes + CSV Roster, Question Bank, Exam Sets, Exam Mode (Thi), Reports."""
import csv
import hashlib
import io
import json
import os
import re
import tempfile
import unicodedata
import uuid
import zipfile
from datetime import datetime, timedelta, timezone
from pathlib import Path
from typing import Any

from fastapi import APIRouter, Depends, File, Form, HTTPException, Query, Request, UploadFile
from fastapi.responses import PlainTextResponse
from pydantic import BaseModel, Field

from auth import hash_password, issue_token, require_admin, require_teacher, require_user, verify_password
from db import get_db
from grader_bridge import regrade_submission_detailed
from storage import get_storage

router = APIRouter(prefix="/api/lms", tags=["lms"])

VALID_ROLES = {"admin", "teacher", "student"}
VALID_QTYPES = {"mcq_single", "mcq_multi", "true_false", "short_text", "order", "excel_task"}
VALID_DIFFICULTIES = {"easy", "medium", "hard"}
VALID_EXAM_MODES = {"practice", "assignment", "exam", "live"}
VALID_SCORING_POLICIES = {"highest", "latest", "average"}


def _now() -> datetime:
    return datetime.now(timezone.utc)


def _now_iso() -> str:
    return _now().isoformat()


def _parse_iso(val: str) -> datetime | None:
    if not val:
        return None
    s = val.strip()
    if s.endswith("Z"):
        s = s[:-1] + "+00:00"
    dt = datetime.fromisoformat(s)
    if dt.tzinfo is None:
        dt = dt.replace(tzinfo=timezone.utc)
    return dt


def _data_dir() -> Path:
    return Path(os.environ.get("LMS_DATA", "data"))


def _audit(actor_id: str, action: str, target_type: str, target_id: str, detail: Any = None):
    db = get_db()
    db.execute(
        "INSERT INTO audit_logs(id, actor_id, action, target_type, target_id, detail_json, created_at) VALUES(?,?,?,?,?,?,?)",
        ("log_" + uuid.uuid4().hex[:12], actor_id, action, target_type, target_id, json.dumps(detail or {}, ensure_ascii=False), _now_iso()),
    )
    db.commit()


# --------------------------------------------------------------------------- Auth & Users
class LoginRequest(BaseModel):
    username: str = ""
    password: str = ""
    # Student lightweight identification (Class + StudentCode + FullName)
    studentCode: str = ""
    classCode: str = ""
    fullName: str = ""


class CreateUserRequest(BaseModel):
    username: str
    password: str
    role: str = "teacher"
    displayName: str = ""
    studentCode: str = ""


class ClassAssignmentIn(BaseModel):
    examSetId: str
    dueAt: str = ""


@router.post("/auth/login")
def login(req: LoginRequest):
    db = get_db()
    if req.username and req.password:
        u = db.fetchone("SELECT * FROM users WHERE username = ?", (req.username.strip(),))
        if not u or not verify_password(req.password, u["password_hash"]):
            raise HTTPException(401, "Sai tên đăng nhập hoặc mật khẩu")
        token = issue_token(
            {
                "id": u["id"],
                "username": u["username"],
                "role": u["role"],
                "displayName": u["display_name"],
                "studentCode": u["student_code"],
            }
        )
        return {
            "token": token,
            "user": {
                "id": u["id"],
                "username": u["username"],
                "role": u["role"],
                "displayName": u["display_name"],
                "studentCode": u["student_code"],
            },
        }

    # Học viên đăng nhập chỉ bằng MSSV (khớp danh sách lớp). Mã lớp là tuỳ chọn: có thì dùng để chọn đúng lớp
    # khi MSSV có mặt ở nhiều lớp; không có thì tự tìm lớp theo MSSV.
    code = req.studentCode.strip()
    ccode = req.classCode.strip()
    if not code:
        raise HTTPException(400, "Cần username/password hoặc MSSV")
    if ccode:
        cls = db.fetchone("SELECT * FROM classes WHERE lower(code) = lower(?)", (ccode,))
        if not cls:
            raise HTTPException(404, f"Không tìm thấy lớp '{ccode}'")
        roster = db.fetchone(
            "SELECT * FROM class_students WHERE class_id = ? AND lower(student_code) = lower(?)",
            (cls["id"], code),
        )
        if not roster:
            raise HTTPException(403, f"MSSV '{code}' không có trong danh sách lớp '{cls['name']}'")
    else:
        rows = db.fetchall(
            "SELECT cs.*, c.code AS c_code, c.name AS c_name FROM class_students cs JOIN classes c ON c.id = cs.class_id "
            "WHERE lower(cs.student_code) = lower(?) ORDER BY c.created_at DESC",
            (code,),
        )
        if not rows:
            raise HTTPException(403, f"MSSV '{code}' chưa có trong lớp nào. Hãy kiểm tra lại MSSV hoặc nhờ giáo viên thêm bạn vào lớp.")
        roster = rows[0]
        cls = {"id": roster["class_id"], "code": roster["c_code"], "name": roster["c_name"]}
    display = req.fullName.strip() or roster["full_name"]
    token = issue_token(
        {
            "id": f"stu_{cls['id']}_{roster['student_code']}",
            "username": roster["student_code"],
            "role": "student",
            "displayName": display,
            "studentCode": roster["student_code"],
            "classId": cls["id"],
            "classCode": cls["code"],
            "className": cls["name"],
        }
    )
    return {
        "token": token,
        "user": {
            "id": f"stu_{cls['id']}_{roster['student_code']}",
            "username": roster["student_code"],
            "role": "student",
            "displayName": display,
            "studentCode": roster["student_code"],
            "classId": cls["id"],
            "classCode": cls["code"],
            "className": cls["name"],
        },
    }


class UpdateProfileRequest(BaseModel):
    displayName: str = ""
    currentPassword: str = ""
    newPassword: str = ""


@router.get("/auth/me")
def me(user: dict = Depends(require_user)):
    return user


@router.put("/auth/me")
def update_me(req: UpdateProfileRequest, user: dict = Depends(require_user)):
    db = get_db()
    new_name = req.displayName.strip()
    if user.get("role") == "student":
        cid = user.get("classId") or ""
        scode = user.get("studentCode") or ""
        if new_name and cid and scode:
            db.execute(
                "UPDATE class_students SET full_name = ? WHERE class_id = ? AND student_code = ?",
                (new_name, cid, scode),
            )
            db.commit()
        updated_user = {**user, "displayName": new_name or user.get("displayName", "")}
        token = issue_token(updated_user)
        return {"token": token, "user": updated_user}

    row = db.fetchone("SELECT * FROM users WHERE id = ?", (user["id"],))
    if not row:
        raise HTTPException(404, "Không tìm thấy tài khoản")
    final_name = new_name or row["display_name"]
    if req.newPassword:
        if len(req.newPassword) < 4:
            raise HTTPException(400, "Mật khẩu mới tối thiểu 4 ký tự")
        if not req.currentPassword or not verify_password(req.currentPassword, row["password_hash"]):
            raise HTTPException(400, "Mật khẩu hiện tại không đúng")
        db.execute(
            "UPDATE users SET display_name = ?, password_hash = ? WHERE id = ?",
            (final_name, hash_password(req.newPassword), user["id"]),
        )
    else:
        db.execute("UPDATE users SET display_name = ? WHERE id = ?", (final_name, user["id"]))
    db.commit()
    updated_user = {
        "id": row["id"],
        "username": row["username"],
        "role": row["role"],
        "displayName": final_name,
        "studentCode": row["student_code"],
    }
    token = issue_token(updated_user)
    return {"token": token, "user": updated_user}


@router.get("/users")
def list_users(user: dict = Depends(require_admin)):
    db = get_db()
    rows = db.fetchall("SELECT id, username, role, display_name, student_code, created_at FROM users ORDER BY created_at DESC")
    return rows


@router.post("/users")
def create_user(req: CreateUserRequest, actor: dict = Depends(require_admin)):
    if req.role not in VALID_ROLES:
        raise HTTPException(400, "Vai trò không hợp lệ")
    if len(req.password) < 4:
        raise HTTPException(400, "Mật khẩu tối thiểu 4 ký tự")
    db = get_db()
    if db.fetchone("SELECT id FROM users WHERE username = ?", (req.username.strip(),)):
        raise HTTPException(409, "Tên đăng nhập đã tồn tại")
    uid = "usr_" + uuid.uuid4().hex[:12]
    db.execute(
        "INSERT INTO users(id, username, password_hash, role, display_name, student_code, avatar_json, created_at) VALUES(?,?,?,?,?,?,?,?)",
        (
            uid,
            req.username.strip(),
            hash_password(req.password),
            req.role,
            req.displayName.strip() or req.username.strip(),
            req.studentCode.strip(),
            "{}",
            _now_iso(),
        ),
    )
    db.commit()
    _audit(actor["id"], "create_user", "user", uid, {"role": req.role, "username": req.username.strip()})
    return {"id": uid, "username": req.username.strip(), "role": req.role, "displayName": req.displayName.strip() or req.username.strip()}


# --------------------------------------------------------------------------- Classes & CSV Roster
class CreateClassRequest(BaseModel):
    code: str
    name: str


class AddStudentRequest(BaseModel):
    studentCode: str
    fullName: str
    email: str = ""


def _require_class_access(db, class_id: str, user: dict) -> dict:
    cls = db.fetchone("SELECT * FROM classes WHERE id = ?", (class_id,))
    if not cls:
        raise HTTPException(404, "Không tìm thấy lớp")
    if user["role"] != "admin" and cls["teacher_id"] != user["id"]:
        raise HTTPException(403, "Bạn không quản lý lớp này")
    return cls


@router.get("/classes")
def list_classes(user: dict = Depends(require_teacher)):
    db = get_db()
    if user["role"] == "admin":
        rows = db.fetchall(
            "SELECT c.*, (SELECT COUNT(*) FROM class_students s WHERE s.class_id = c.id) AS student_count FROM classes c ORDER BY c.created_at DESC"
        )
    else:
        rows = db.fetchall(
            "SELECT c.*, (SELECT COUNT(*) FROM class_students s WHERE s.class_id = c.id) AS student_count FROM classes c WHERE c.teacher_id = ? ORDER BY c.created_at DESC",
            (user["id"],),
        )
    return rows


@router.post("/classes")
def create_class(req: CreateClassRequest, user: dict = Depends(require_teacher)):
    code = req.code.strip()
    name = req.name.strip()
    if not code or not name:
        raise HTTPException(400, "Thiếu mã lớp hoặc tên lớp")
    db = get_db()
    if db.fetchone("SELECT id FROM classes WHERE lower(code) = lower(?)", (code,)):
        raise HTTPException(409, f"Mã lớp '{code}' đã tồn tại")
    cid = "cls_" + uuid.uuid4().hex[:10]
    db.execute(
        "INSERT INTO classes(id, code, name, teacher_id, created_at) VALUES(?,?,?,?,?)",
        (cid, code, name, user["id"], _now_iso()),
    )
    db.commit()
    return {"id": cid, "code": code, "name": name, "teacher_id": user["id"], "student_count": 0}


@router.delete("/classes/{class_id}")
def delete_class(class_id: str, user: dict = Depends(require_teacher)):
    db = get_db()
    _require_class_access(db, class_id, user)
    db.execute("DELETE FROM class_students WHERE class_id = ?", (class_id,))
    db.execute("DELETE FROM classes WHERE id = ?", (class_id,))
    db.commit()
    return {"ok": True}


@router.get("/classes/{class_id}/students")
def list_class_students(class_id: str, user: dict = Depends(require_teacher)):
    db = get_db()
    _require_class_access(db, class_id, user)
    return db.fetchall("SELECT * FROM class_students WHERE class_id = ? ORDER BY student_code ASC", (class_id,))


@router.post("/classes/{class_id}/students")
def add_class_student(class_id: str, req: AddStudentRequest, user: dict = Depends(require_teacher)):
    db = get_db()
    _require_class_access(db, class_id, user)
    code = req.studentCode.strip()
    name = req.fullName.strip()
    if not code or not name:
        raise HTTPException(400, "Thiếu MSSV hoặc Họ tên")
    sid = "cs_" + uuid.uuid4().hex[:10]
    existing = db.fetchone("SELECT id FROM class_students WHERE class_id = ? AND lower(student_code) = lower(?)", (class_id, code))
    if existing:
        db.execute("UPDATE class_students SET full_name = ?, email = ? WHERE id = ?", (name, req.email.strip(), existing["id"]))
        db.commit()
        return {"id": existing["id"], "student_code": code, "full_name": name, "email": req.email.strip(), "updated": True}
    db.execute(
        "INSERT INTO class_students(id, class_id, student_code, full_name, email, created_at) VALUES(?,?,?,?,?,?)",
        (sid, class_id, code, name, req.email.strip(), _now_iso()),
    )
    db.commit()
    return {"id": sid, "student_code": code, "full_name": name, "email": req.email.strip()}


@router.delete("/classes/{class_id}/students/{student_row_id}")
def delete_class_student(class_id: str, student_row_id: str, user: dict = Depends(require_teacher)):
    db = get_db()
    _require_class_access(db, class_id, user)
    db.execute("DELETE FROM class_students WHERE id = ? AND class_id = ?", (student_row_id, class_id))
    db.commit()
    return {"ok": True}


def _norm_header(h: str) -> str:
    s = h.strip().lower().lstrip("\ufeff").replace("đ", "d")
    s = "".join(ch for ch in unicodedata.normalize("NFD", s) if unicodedata.category(ch) != "Mn")
    return re.sub(r"[\s_\-]+", "", s)


@router.post("/classes/{class_id}/import-csv")
async def import_class_csv(
    class_id: str,
    file: UploadFile | None = File(None),
    csvText: str = Form(""),
    user: dict = Depends(require_teacher),
):
    db = get_db()
    _require_class_access(db, class_id, user)
    raw = ""
    if file is not None:
        raw = (await file.read()).decode("utf-8-sig", errors="replace")
    elif csvText:
        raw = csvText.lstrip("\ufeff")
    else:
        raise HTTPException(400, "Thiếu file CSV hoặc csvText")

    reader = csv.DictReader(io.StringIO(raw))
    if not reader.fieldnames:
        raise HTTPException(400, "File CSV trống hoặc thiếu tiêu đề cột")
    hmap = {_norm_header(f): f for f in reader.fieldnames if f}

    def pick(row: dict, aliases: list[str]) -> str:
        for a in aliases:
            orig = hmap.get(a)
            if orig and row.get(orig) is not None:
                return str(row[orig]).strip()
        return ""

    inserted = 0
    updated = 0
    skipped = 0
    now = _now_iso()
    for row in reader:
        name = pick(row, ["fullname", "hoten", "hovaten", "name", "ten", "studentname"])
        code = pick(row, ["studentcode", "studentid", "mssv", "masinhvien", "mahocvien", "id", "ma"])
        email = pick(row, ["email", "mail"])
        if not name or not code:
            skipped += 1
            continue
        existing = db.fetchone("SELECT id FROM class_students WHERE class_id = ? AND lower(student_code) = lower(?)", (class_id, code))
        if existing:
            db.execute("UPDATE class_students SET full_name = ?, email = ? WHERE id = ?", (name, email, existing["id"]))
            updated += 1
        else:
            db.execute(
                "INSERT INTO class_students(id, class_id, student_code, full_name, email, created_at) VALUES(?,?,?,?,?,?)",
                ("cs_" + uuid.uuid4().hex[:10], class_id, code, name, email, now),
            )
            inserted += 1
    db.commit()
    return {"ok": True, "inserted": inserted, "updated": updated, "skipped": skipped}


# --------------------------------------------------------------------------- Question Bank
class QuestionIn(BaseModel):
    title: str
    qType: str = "mcq_single"
    topicTag: str = ""
    difficulty: str = "medium"
    points: int = 100
    payload: dict[str, Any] = Field(default_factory=dict)
    graderSpec: dict[str, Any] = Field(default_factory=dict)
    templateKey: str = ""


def _infer_question_kind(q_type: str) -> str:
    return "practice" if q_type == "excel_task" else "quiz"


def _infer_exam_set_kind(db, question_ids: list[str], requested_kind: str = "") -> str:
    if requested_kind and requested_kind not in ("quiz", "practice", "mixed"):
        raise HTTPException(400, "contentKind phải là quiz | practice")
    if not question_ids:
        return requested_kind if requested_kind in ("quiz", "practice") else "quiz"
    placeholders = ",".join("?" for _ in question_ids)
    rows = db.fetchall(f"SELECT id, q_type FROM questions WHERE id IN ({placeholders})", tuple(question_ids))
    kinds = {_infer_question_kind(r["q_type"]) for r in rows}
    if requested_kind in ("quiz", "practice"):
        if kinds and kinds != {requested_kind}:
            label = "Quiz" if requested_kind == "quiz" else "Thực hành Excel"
            raise HTTPException(400, f"Bộ đề {label} không được chứa câu hỏi thuộc loại khác.")
        return requested_kind
    if len(kinds) == 1:
        return next(iter(kinds))
    return "mixed" if len(kinds) > 1 else "quiz"


def _format_question(r: dict) -> dict:
    q_kind = r.get("question_kind") or _infer_question_kind(r["q_type"])
    return {
        "id": r["id"],
        "ownerId": r["owner_id"],
        "title": r["title"],
        "qType": r["q_type"],
        "questionKind": q_kind,
        "topicTag": r["topic_tag"],
        "difficulty": r["difficulty"],
        "points": r["points"],
        "payload": json.loads(r["payload_json"] or "{}"),
        "graderSpec": json.loads(r["grader_spec_json"] or "{}"),
        "templateKey": r["template_key"],
        "createdAt": r["created_at"],
        "updatedAt": r["updated_at"],
    }


@router.get("/questions")
def list_questions(
    qType: str = "",
    kind: str = "",
    topic: str = "",
    difficulty: str = "",
    q: str = "",
    user: dict = Depends(require_teacher),
):
    db = get_db()
    sql = "SELECT * FROM questions WHERE 1=1"
    params: list[Any] = []
    if user["role"] != "admin":
        sql += " AND owner_id = ?"
        params.append(user["id"])
    if qType:
        sql += " AND q_type = ?"
        params.append(qType)
    if kind in ("quiz", "practice"):
        if kind == "practice":
            sql += " AND q_type = 'excel_task'"
        else:
            sql += " AND q_type != 'excel_task'"
    if topic:
        sql += " AND lower(topic_tag) LIKE ?"
        params.append(f"%{topic.lower()}%")
    if difficulty:
        sql += " AND difficulty = ?"
        params.append(difficulty)
    if q:
        sql += " AND (lower(title) LIKE ? OR lower(topic_tag) LIKE ?)"
        params.extend([f"%{q.lower()}%", f"%{q.lower()}%"])
    sql += " ORDER BY updated_at DESC"
    return [_format_question(r) for r in db.fetchall(sql, params)]


@router.post("/questions")
def create_question(req: QuestionIn, user: dict = Depends(require_teacher)):
    if req.qType not in VALID_QTYPES:
        raise HTTPException(400, f"Loại câu hỏi không hợp lệ: {req.qType}")
    if req.difficulty not in VALID_DIFFICULTIES:
        raise HTTPException(400, "Độ khó phải là easy | medium | hard")
    db = get_db()
    qid = "q_" + uuid.uuid4().hex[:10]
    now = _now_iso()
    q_kind = _infer_question_kind(req.qType)
    db.execute(
        "INSERT INTO questions(id, owner_id, title, q_type, question_kind, topic_tag, difficulty, points, payload_json, grader_spec_json, template_key, created_at, updated_at) VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?)",
        (
            qid,
            user["id"],
            req.title.strip(),
            req.qType,
            q_kind,
            req.topicTag.strip(),
            req.difficulty,
            req.points,
            json.dumps(req.payload, ensure_ascii=False),
            json.dumps(req.graderSpec, ensure_ascii=False),
            req.templateKey,
            now,
            now,
        ),
    )
    db.commit()
    return _format_question(db.fetchone("SELECT * FROM questions WHERE id = ?", (qid,)))


@router.put("/questions/{question_id}")
def update_question(question_id: str, req: QuestionIn, user: dict = Depends(require_teacher)):
    db = get_db()
    row = db.fetchone("SELECT * FROM questions WHERE id = ?", (question_id,))
    if not row:
        raise HTTPException(404, "Không tìm thấy câu hỏi")
    if user["role"] != "admin" and row["owner_id"] != user["id"]:
        raise HTTPException(403, "Không có quyền sửa câu hỏi này")
    if req.qType not in VALID_QTYPES:
        raise HTTPException(400, "Loại câu hỏi không hợp lệ")
    q_kind = _infer_question_kind(req.qType)
    db.execute(
        "UPDATE questions SET title=?, q_type=?, question_kind=?, topic_tag=?, difficulty=?, points=?, payload_json=?, grader_spec_json=?, template_key=?, updated_at=? WHERE id=?",
        (
            req.title.strip(),
            req.qType,
            q_kind,
            req.topicTag.strip(),
            req.difficulty,
            req.points,
            json.dumps(req.payload, ensure_ascii=False),
            json.dumps(req.graderSpec, ensure_ascii=False),
            req.templateKey,
            _now_iso(),
            question_id,
        ),
    )
    db.commit()
    return _format_question(db.fetchone("SELECT * FROM questions WHERE id = ?", (question_id,)))


@router.delete("/questions/{question_id}")
def delete_question(question_id: str, user: dict = Depends(require_teacher)):
    db = get_db()
    row = db.fetchone("SELECT * FROM questions WHERE id = ?", (question_id,))
    if not row:
        raise HTTPException(404, "Không tìm thấy câu hỏi")
    if user["role"] != "admin" and row["owner_id"] != user["id"]:
        raise HTTPException(403, "Không có quyền xóa câu hỏi này")
    db.execute("DELETE FROM exam_set_items WHERE question_id = ?", (question_id,))
    db.execute("DELETE FROM questions WHERE id = ?", (question_id,))
    db.commit()
    return {"ok": True}


class ImportExamQuestionsRequest(BaseModel):
    examJson: dict[str, Any]
    difficulty: str = "medium"
    pointsPerTask: int = 100


@router.post("/questions/import-exam-json")
def import_exam_questions(req: ImportExamQuestionsRequest, user: dict = Depends(require_teacher)):
    """Import TaskDefs from an existing ExcelPractice Exam JSON directly into Question Bank."""
    exam = req.examJson
    exam_id = str(exam.get("id") or "custom")
    projects = exam.get("projects") or []
    db = get_db()
    created: list[dict] = []
    now = _now_iso()
    for proj in projects:
        pid = str(proj.get("id") or "p1")
        for idx, task in enumerate(proj.get("tasks") or []):
            tid = str(task.get("id") or f"{pid}t{idx+1}")
            vi_text = ((task.get("i18n") or {}).get("vi") or {}).get("text") or ""
            title = (vi_text or str(task.get("text") or tid)).strip()
            topic = str(task.get("objective") or exam.get("title") or exam_id)
            checks = task.get("checks") or []
            target_sheet = ""
            for ch in checks:
                if isinstance(ch, dict) and ch.get("sheet"):
                    target_sheet = str(ch["sheet"])
                    break
            qid = "q_" + uuid.uuid4().hex[:10]
            payload = {
                "prompt": title,
                "promptEn": task.get("text", ""),
                "solution": task.get("solution", ""),
                "hints": task.get("hints") or [],
                "examId": exam_id,
                "projectId": pid,
                "projectTitle": str(proj.get("title") or ""),
                "projectOverview": str(proj.get("overview") or ""),
                "taskId": tid,
                "sheet": target_sheet,
            }
            if proj.get("workbook"):
                payload["workbookSpec"] = proj["workbook"]
            if isinstance(proj.get("files"), list) and proj["files"]:
                payload["projectFiles"] = proj["files"]
            if isinstance(proj.get("i18n"), dict) and proj["i18n"]:
                payload["projectI18n"] = proj["i18n"]
            db.execute(
                "INSERT INTO questions(id, owner_id, title, q_type, question_kind, topic_tag, difficulty, points, payload_json, grader_spec_json, template_key, created_at, updated_at) VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?)",
                (
                    qid,
                    user["id"],
                    title[:180],
                    "excel_task",
                    "practice",
                    topic,
                    req.difficulty if req.difficulty in VALID_DIFFICULTIES else "medium",
                    req.pointsPerTask,
                    json.dumps(payload, ensure_ascii=False),
                    json.dumps(task, ensure_ascii=False),
                    "",
                    now,
                    now,
                ),
            )
            created.append({"id": qid, "taskId": tid, "title": title[:120]})
    db.commit()
    return {"ok": True, "imported": len(created), "questions": created}


# --------------------------------------------------------------------------- Exam Sets & Publishing
class ExamSetIn(BaseModel):
    title: str
    description: str = ""
    mode: str = "assignment"
    contentKind: str = ""
    durationMinutes: int = 30
    maxAttempts: int = 1
    scoringPolicy: str = "highest"
    sourceExamId: str = ""
    questionIds: list[str] = Field(default_factory=list)
    settings: dict[str, Any] = Field(default_factory=dict)


def _format_exam_set(db, row: dict) -> dict:
    items = db.fetchall(
        "SELECT i.*, q.title, q.q_type, q.topic_tag, q.difficulty, q.points FROM exam_set_items i JOIN questions q ON q.id = i.question_id WHERE i.exam_set_id = ? ORDER BY i.order_index ASC",
        (row["id"],),
    )
    inferred_kind = row.get("content_kind") or ""
    if not inferred_kind or inferred_kind == "quiz":
        kinds = {_infer_question_kind(it["q_type"]) for it in items}
        if kinds == {"practice"}:
            inferred_kind = "practice"
        elif len(kinds) > 1:
            inferred_kind = "mixed"
        else:
            inferred_kind = "quiz"
    return {
        "id": row["id"],
        "ownerId": row["owner_id"],
        "title": row["title"],
        "description": row["description"],
        "mode": row["mode"],
        "contentKind": inferred_kind,
        "durationMinutes": row["duration_minutes"],
        "maxAttempts": row["max_attempts"],
        "scoringPolicy": row["scoring_policy"],
        "sourceExamId": row["source_exam_id"],
        "examJsonKey": row["exam_json_key"],
        "settings": json.loads(row["settings_json"] or "{}"),
        "items": items,
        "createdAt": row["created_at"],
    }


@router.get("/exam-sets")
def list_exam_sets(kind: str = "", user: dict = Depends(require_teacher)):
    db = get_db()
    rows = (
        db.fetchall("SELECT * FROM exam_sets ORDER BY created_at DESC")
        if user["role"] == "admin"
        else db.fetchall("SELECT * FROM exam_sets WHERE owner_id = ? ORDER BY created_at DESC", (user["id"],))
    )
    formatted = [_format_exam_set(db, r) for r in rows]
    if kind in ("quiz", "practice"):
        return [es for es in formatted if es["contentKind"] == kind]
    return formatted


@router.post("/exam-sets")
def create_exam_set(req: ExamSetIn, user: dict = Depends(require_teacher)):
    if req.mode not in VALID_EXAM_MODES:
        raise HTTPException(400, "Chế độ đề không hợp lệ")
    if req.scoringPolicy not in VALID_SCORING_POLICIES:
        raise HTTPException(400, "Chính sách tính điểm phải là highest | latest | average")
    db = get_db()
    content_kind = _infer_exam_set_kind(db, req.questionIds, req.contentKind)
    esid = "es_" + uuid.uuid4().hex[:10]
    db.execute(
        "INSERT INTO exam_sets(id, owner_id, title, description, mode, content_kind, duration_minutes, max_attempts, scoring_policy, source_exam_id, exam_json_key, settings_json, created_at) VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?)",
        (
            esid,
            user["id"],
            req.title.strip(),
            req.description.strip(),
            req.mode,
            content_kind,
            max(1, req.durationMinutes),
            max(0, req.maxAttempts),
            req.scoringPolicy,
            req.sourceExamId.strip(),
            "",
            json.dumps(req.settings, ensure_ascii=False),
            _now_iso(),
        ),
    )
    for i, qid in enumerate(req.questionIds):
        db.execute(
            "INSERT INTO exam_set_items(id, exam_set_id, question_id, order_index, points_override) VALUES(?,?,?,?,?)",
            ("esi_" + uuid.uuid4().hex[:10], esid, qid, i, None),
        )
    db.commit()
    return _format_exam_set(db, db.fetchone("SELECT * FROM exam_sets WHERE id = ?", (esid,)))


@router.put("/exam-sets/{exam_set_id}")
def update_exam_set(exam_set_id: str, req: ExamSetIn, user: dict = Depends(require_teacher)):
    if req.mode not in VALID_EXAM_MODES:
        raise HTTPException(400, "Chế độ đề không hợp lệ")
    if req.scoringPolicy not in VALID_SCORING_POLICIES:
        raise HTTPException(400, "Chính sách tính điểm phải là highest | latest | average")
    db = get_db()
    row = db.fetchone("SELECT * FROM exam_sets WHERE id = ?", (exam_set_id,))
    if not row:
        raise HTTPException(404, "Không tìm thấy bộ đề")
    if user["role"] != "admin" and row["owner_id"] != user["id"]:
        raise HTTPException(403, "Không có quyền sửa bộ đề này")
    db.execute(
        """UPDATE exam_sets SET title=?, description=?, mode=?, duration_minutes=?, max_attempts=?,
           scoring_policy=?, source_exam_id=?, settings_json=? WHERE id=?""",
        (
            req.title.strip(),
            req.description.strip(),
            req.mode,
            max(1, req.durationMinutes),
            max(0, req.maxAttempts),
            req.scoringPolicy,
            req.sourceExamId.strip(),
            json.dumps(req.settings, ensure_ascii=False),
            exam_set_id,
        ),
    )
    db.execute("DELETE FROM exam_set_items WHERE exam_set_id = ?", (exam_set_id,))
    for i, qid in enumerate(req.questionIds):
        db.execute(
            "INSERT INTO exam_set_items(id, exam_set_id, question_id, order_index, points_override) VALUES(?,?,?,?,?)",
            ("esi_" + uuid.uuid4().hex[:10], exam_set_id, qid, i, None),
        )
    db.commit()
    return _format_exam_set(db, db.fetchone("SELECT * FROM exam_sets WHERE id = ?", (exam_set_id,)))


def _norm_quiz_header(h: str) -> str:
    return re.sub(r"[^a-z0-9\u00c0-\u1ef9]+", " ", (h or "").strip().lower()).strip()


def _parse_correct_tokens(raw_correct: str, options: list[str]) -> list[int]:
    if not raw_correct:
        return [0] if options else []
    tokens = [t.strip() for t in re.split(r"[,;|]+", str(raw_correct)) if t.strip()]
    out: list[int] = []
    has_zero = any(t == "0" for t in tokens)
    for t in tokens:
        up = t.upper()
        if up in ("A", "B", "C", "D", "E", "F"):
            idx = ord(up) - ord("A")
            if 0 <= idx < len(options) and idx not in out:
                out.append(idx)
            continue
        if t.isdigit():
            n = int(t)
            idx = n if has_zero else (n - 1 if n >= 1 else 0)
            if 0 <= idx < len(options) and idx not in out:
                out.append(idx)
            continue
        for i, opt in enumerate(options):
            if opt.strip().lower() == t.lower() and i not in out:
                out.append(i)
                break
    return out or ([0] if options else [])


def _parse_csv_questions(csv_text: str, default_points: int = 1000) -> list[dict[str, Any]]:
    clean = csv_text.lstrip("\ufeff").strip()
    if not clean:
        raise HTTPException(400, "Nội dung CSV trống")
    sample = clean[:2048]
    try:
        dialect = csv.Sniffer().sniff(sample, delimiters=",;\t")
    except Exception:
        dialect = csv.excel
    reader = csv.DictReader(io.StringIO(clean), dialect=dialect)
    if not reader.fieldnames:
        raise HTTPException(400, "Không đọc được tiêu đề cột CSV")

    parsed: list[dict[str, Any]] = []
    for row in reader:
        norm = {_norm_quiz_header(k): (v or "").strip() for k, v in row.items() if k is not None}
        prompt = (
            norm.get("question")
            or norm.get("question text")
            or norm.get("prompt")
            or norm.get("title")
            or norm.get("câu hỏi")
            or norm.get("nội dung")
            or ""
        )
        if not prompt:
            continue

        opts: list[str] = []
        for keys in (
            ("answer 1", "option 1", "a", "đáp án 1", "lựa chọn 1"),
            ("answer 2", "option 2", "b", "đáp án 2", "lựa chọn 2"),
            ("answer 3", "option 3", "c", "đáp án 3", "lựa chọn 3"),
            ("answer 4", "option 4", "d", "đáp án 4", "lựa chọn 4"),
            ("answer 5", "option 5", "e"),
            ("answer 6", "option 6", "f"),
        ):
            val = next((norm[k] for k in keys if norm.get(k)), "")
            if val:
                opts.append(val)
        if not opts and norm.get("options"):
            opts = [x.strip() for x in re.split(r"[|;]", norm["options"]) if x.strip()]

        raw_type = (norm.get("type") or norm.get("qtype") or norm.get("loại") or "").lower()
        raw_correct = (
            norm.get("correct answer s")
            or norm.get("correct answer")
            or norm.get("correct answers")
            or norm.get("correct")
            or norm.get("answer")
            or norm.get("đáp án đúng")
            or norm.get("đáp án")
            or ""
        )
        topic = norm.get("topic") or norm.get("topictag") or norm.get("chủ đề") or "MO-210"
        diff = (norm.get("difficulty") or norm.get("độ khó") or "medium").lower()
        if diff not in VALID_DIFFICULTIES:
            diff = "medium"

        pts_raw = norm.get("points") or norm.get("điểm") or ""
        points = int(pts_raw) if pts_raw.isdigit() else default_points
        time_raw = norm.get("time limit sec") or norm.get("time limit") or norm.get("time") or norm.get("thời gian") or ""
        time_sec = int(time_raw) if time_raw.isdigit() else 0

        if raw_type in ("short_text", "text", "điền từ") or (not opts and raw_correct):
            q_type = "short_text"
            accepted = [x.strip() for x in re.split(r"[|;]+", raw_correct) if x.strip()]
            payload: dict[str, Any] = {"prompt": prompt, "acceptedAnswers": accepted}
        elif raw_type in ("order", "sắp xếp"):
            q_type = "order"
            payload = {"prompt": prompt, "items": opts, "correctOrder": opts}
        else:
            correct_indices = _parse_correct_tokens(raw_correct, opts)
            if raw_type in ("true_false", "tf", "đúng sai") or (
                len(opts) == 2 and {o.lower() for o in opts} <= {"true", "false", "đúng", "sai"}
            ):
                q_type = "true_false"
            elif raw_type in ("mcq_multi", "multi", "nhiều đáp án") or len(correct_indices) > 1:
                q_type = "mcq_multi"
            else:
                q_type = "mcq_single"
            payload = {"prompt": prompt, "options": opts, "correctIndices": correct_indices}

        if time_sec > 0:
            payload["timeLimitSec"] = max(5, min(180, time_sec))

        parsed.append(
            {
                "title": prompt[:180],
                "qType": q_type,
                "topicTag": topic,
                "difficulty": diff,
                "points": max(1, points),
                "payload": payload,
                "graderSpec": {},
            }
        )
    if not parsed:
        raise HTTPException(400, "Không tìm thấy dòng câu hỏi hợp lệ nào trong file CSV")
    return parsed


def _parse_json_questions(data: Any, default_points: int = 1000) -> tuple[str, list[dict[str, Any]]]:
    suggested_title = ""
    if isinstance(data, dict) and isinstance(data.get("projects"), list):
        # ExcelPractice Exam JSON format
        suggested_title = str(data.get("title") or data.get("id") or "")
        exam_id = str(data.get("id") or "custom")
        out: list[dict[str, Any]] = []
        for proj in data.get("projects") or []:
            pid = str(proj.get("id") or "p1")
            for idx, task in enumerate(proj.get("tasks") or []):
                tid = str(task.get("id") or f"{pid}t{idx+1}")
                vi_text = ((task.get("i18n") or {}).get("vi") or {}).get("text") or ""
                title = (vi_text or str(task.get("text") or tid)).strip()
                topic = str(task.get("objective") or data.get("title") or exam_id)
                checks = task.get("checks") or []
                target_sheet = next((str(ch["sheet"]) for ch in checks if isinstance(ch, dict) and ch.get("sheet")), "")
                payload: dict[str, Any] = {
                    "prompt": title,
                    "promptEn": task.get("text", ""),
                    "solution": task.get("solution", ""),
                    "hints": task.get("hints") or [],
                    "examId": exam_id,
                    "projectId": pid,
                    "projectTitle": str(proj.get("title") or ""),
                    "projectOverview": str(proj.get("overview") or ""),
                    "taskId": tid,
                    "sheet": target_sheet,
                }
                if proj.get("workbook"):
                    payload["workbookSpec"] = proj["workbook"]
                if isinstance(proj.get("files"), list) and proj["files"]:
                    payload["projectFiles"] = proj["files"]
                if isinstance(proj.get("i18n"), dict) and proj["i18n"]:
                    payload["projectI18n"] = proj["i18n"]
                out.append(
                    {
                        "title": title[:180],
                        "qType": "excel_task",
                        "topicTag": topic,
                        "difficulty": "medium",
                        "points": 100,
                        "payload": payload,
                        "graderSpec": task,
                    }
                )
        return suggested_title, out

    if isinstance(data, dict):
        suggested_title = str(data.get("title") or "")
        raw_list = data.get("questions") or data.get("items") or []
    elif isinstance(data, list):
        raw_list = data
    else:
        raise HTTPException(400, "Định dạng JSON không hợp lệ (cần mảng câu hỏi hoặc object có 'questions' / 'projects')")

    out_q: list[dict[str, Any]] = []
    for item in raw_list:
        if not isinstance(item, dict):
            continue
        p_obj = item.get("payload") if isinstance(item.get("payload"), dict) else {}
        prompt = str(item.get("prompt") or item.get("question") or item.get("title") or p_obj.get("prompt") or "").strip()
        if not prompt:
            continue
        q_type = str(item.get("qType") or item.get("type") or "mcq_single").strip()
        if q_type not in VALID_QTYPES:
            q_type = "mcq_single"
        opts = list(p_obj.get("options") or item.get("options") or item.get("answers") or [])
        if p_obj:
            payload = dict(p_obj)
            payload.setdefault("prompt", prompt)
        elif q_type == "short_text":
            acc = item.get("acceptedAnswers") or item.get("correct") or []
            if isinstance(acc, str):
                acc = [x.strip() for x in acc.split("|") if x.strip()]
            payload = {"prompt": prompt, "acceptedAnswers": acc}
        elif q_type == "order":
            items = list(item.get("items") or opts)
            payload = {"prompt": prompt, "items": items, "correctOrder": list(item.get("correctOrder") or items)}
        else:
            raw_corr = item.get("correctIndices") if "correctIndices" in item else item.get("correct", [0])
            if isinstance(raw_corr, list):
                corr = [int(x) for x in raw_corr]
            elif isinstance(raw_corr, int):
                corr = [raw_corr]
            else:
                corr = _parse_correct_tokens(str(raw_corr), opts)
            if q_type == "true_false" and not opts:
                opts = ["Đúng", "Sai"]
            payload = {"prompt": prompt, "options": opts, "correctIndices": corr}
        if item.get("timeLimitSec"):
            payload["timeLimitSec"] = int(item["timeLimitSec"])

        diff = str(item.get("difficulty") or "medium").lower()
        if diff not in VALID_DIFFICULTIES:
            diff = "medium"
        out_q.append(
            {
                "title": str(item.get("title") or prompt)[:180],
                "qType": q_type,
                "topicTag": str(item.get("topicTag") or item.get("topic") or "MO-210"),
                "difficulty": diff,
                "points": int(item.get("points") or default_points),
                "payload": payload,
                "graderSpec": item.get("graderSpec") or {},
            }
        )
    if not out_q:
        raise HTTPException(400, "Không tìm thấy câu hỏi hợp lệ nào trong JSON")
    return suggested_title, out_q


class BulkImportRequest(BaseModel):
    content: str
    format: str = "auto"  # auto | csv | json
    createExamSet: bool = False
    examSetTitle: str = ""
    mode: str = "live"
    durationMinutes: int = 20
    maxAttempts: int = 1
    scoringPolicy: str = "highest"
    defaultPoints: int = 1000


@router.post("/questions/import-bulk")
def import_bulk_questions(req: BulkImportRequest, user: dict = Depends(require_teacher)):
    raw = (req.content or "").lstrip("\ufeff").strip()
    if not raw:
        raise HTTPException(400, "Nội dung import trống")
    fmt = req.format.lower().strip()
    if fmt == "auto":
        fmt = "json" if raw.startswith("{") or raw.startswith("[") else "csv"

    suggested_title = ""
    if fmt == "json":
        try:
            data = json.loads(raw)
        except Exception as ex:
            raise HTTPException(400, f"JSON không hợp lệ: {ex}")
        suggested_title, parsed = _parse_json_questions(data, default_points=req.defaultPoints)
    else:
        parsed = _parse_csv_questions(raw, default_points=req.defaultPoints)

    db = get_db()
    now = _now_iso()
    created_ids: list[str] = []
    created_rows: list[dict[str, Any]] = []
    for q in parsed:
        qid = "q_" + uuid.uuid4().hex[:10]
        db.execute(
            "INSERT INTO questions(id, owner_id, title, q_type, topic_tag, difficulty, points, payload_json, grader_spec_json, template_key, created_at, updated_at) VALUES(?,?,?,?,?,?,?,?,?,?,?,?)",
            (
                qid,
                user["id"],
                q["title"],
                q["qType"],
                q["topicTag"],
                q["difficulty"],
                q["points"],
                json.dumps(q["payload"], ensure_ascii=False),
                json.dumps(q.get("graderSpec") or {}, ensure_ascii=False),
                "",
                now,
                now,
            ),
        )
        created_ids.append(qid)
        created_rows.append({"id": qid, "title": q["title"], "qType": q["qType"]})

    exam_set = None
    if req.createExamSet:
        mode = req.mode if req.mode in VALID_EXAM_MODES else "live"
        policy = req.scoringPolicy if req.scoringPolicy in VALID_SCORING_POLICIES else "highest"
        esid = "es_" + uuid.uuid4().hex[:10]
        es_title = req.examSetTitle.strip() or suggested_title or f"Bộ đề nhập ({len(created_ids)} câu)"
        db.execute(
            "INSERT INTO exam_sets(id, owner_id, title, description, mode, duration_minutes, max_attempts, scoring_policy, source_exam_id, exam_json_key, settings_json, created_at) VALUES(?,?,?,?,?,?,?,?,?,?,?,?)",
            (esid, user["id"], es_title, "", mode, max(1, req.durationMinutes), max(0, req.maxAttempts), policy, "", "", "{}", now),
        )
        for i, qid in enumerate(created_ids):
            db.execute(
                "INSERT INTO exam_set_items(id, exam_set_id, question_id, order_index, points_override) VALUES(?,?,?,?,?)",
                ("esi_" + uuid.uuid4().hex[:10], esid, qid, i, None),
            )
        db.commit()
        exam_set = _format_exam_set(db, db.fetchone("SELECT * FROM exam_sets WHERE id = ?", (esid,)))
    else:
        db.commit()

    return {"ok": True, "imported": len(created_ids), "questions": created_rows, "examSet": exam_set}


class BulkDeleteIn(BaseModel):
    ids: list[str] = Field(default_factory=list)


@router.post("/questions/bulk-delete")
def bulk_delete_questions(req: BulkDeleteIn, user: dict = Depends(require_teacher)):
    if not req.ids:
        return {"ok": True, "deleted": 0}
    db = get_db()
    deleted = 0
    for qid in req.ids:
        row = db.fetchone("SELECT id, owner_id FROM questions WHERE id = ?", (qid,))
        if not row:
            continue
        if user["role"] != "admin" and row["owner_id"] != user["id"]:
            continue
        db.execute("DELETE FROM exam_set_items WHERE question_id = ?", (qid,))
        db.execute("DELETE FROM questions WHERE id = ?", (qid,))
        deleted += 1
    db.commit()
    return {"ok": True, "deleted": deleted}


@router.post("/exam-sets/bulk-delete")
def bulk_delete_exam_sets(req: BulkDeleteIn, user: dict = Depends(require_teacher)):
    if not req.ids:
        return {"ok": True, "deleted": 0}
    db = get_db()
    deleted = 0
    for esid in req.ids:
        row = db.fetchone("SELECT id, owner_id FROM exam_sets WHERE id = ?", (esid,))
        if not row:
            continue
        if user["role"] != "admin" and row["owner_id"] != user["id"]:
            continue
        db.execute("DELETE FROM exam_set_items WHERE exam_set_id = ?", (esid,))
        db.execute("DELETE FROM exam_sets WHERE id = ?", (esid,))
        deleted += 1
    db.commit()
    return {"ok": True, "deleted": deleted}


@router.post("/exam-sets/import-package")
async def import_exam_package(
    file: UploadFile = File(...),
    examSetTitle: str = Form(""),
    mode: str = Form("assignment"),
    durationMinutes: int = Form(30),
    user: dict = Depends(require_teacher),
):
    """Nhập trực tiếp file đề ExcelPractice (.json) hoặc gói đề (.zip) giống Add-in để tạo thành Bộ đề."""
    raw_bytes = await file.read()
    fname = (file.filename or "").lower()
    json_text = ""
    if fname.endswith(".zip"):
        try:
            with zipfile.ZipFile(io.BytesIO(raw_bytes)) as zf:
                json_names = [n for n in zf.namelist() if n.lower().endswith(".json") and not n.lower().endswith(".answer.json")]
                if not json_names:
                    raise HTTPException(400, "Không tìm thấy file đề .json hợp lệ bên trong gói .zip")
                json_text = zf.read(json_names[0]).decode("utf-8-sig", errors="replace")
        except HTTPException:
            raise
        except Exception as ex:
            raise HTTPException(400, f"Không đọc được file .zip: {ex}")
    else:
        json_text = raw_bytes.decode("utf-8-sig", errors="replace")

    try:
        data = json.loads(json_text)
    except Exception as ex:
        raise HTTPException(400, f"File đề JSON không hợp lệ: {ex}")

    suggested_title, parsed = _parse_json_questions(data, default_points=100)
    db = get_db()
    now = _now_iso()
    created_ids: list[str] = []
    for q in parsed:
        qid = "q_" + uuid.uuid4().hex[:10]
        db.execute(
            "INSERT INTO questions(id, owner_id, title, q_type, topic_tag, difficulty, points, payload_json, grader_spec_json, template_key, created_at, updated_at) VALUES(?,?,?,?,?,?,?,?,?,?,?,?)",
            (
                qid,
                user["id"],
                q["title"],
                q["qType"],
                q["topicTag"],
                q["difficulty"],
                q["points"],
                json.dumps(q["payload"], ensure_ascii=False),
                json.dumps(q.get("graderSpec") or {}, ensure_ascii=False),
                "",
                now,
                now,
            ),
        )
        created_ids.append(qid)

    es_mode = mode if mode in VALID_EXAM_MODES else "assignment"
    es_dur = max(1, int(data.get("durationMinutes") or durationMinutes or 30))
    es_title = examSetTitle.strip() or suggested_title or Path(file.filename or "exam").stem
    esid = "es_" + uuid.uuid4().hex[:10]
    db.execute(
        "INSERT INTO exam_sets(id, owner_id, title, description, mode, duration_minutes, max_attempts, scoring_policy, source_exam_id, exam_json_key, settings_json, created_at) VALUES(?,?,?,?,?,?,?,?,?,?,?,?)",
        (esid, user["id"], es_title, "", es_mode, es_dur, 1, "highest", str(data.get("id") or ""), "", "{}", now),
    )
    for i, qid in enumerate(created_ids):
        db.execute(
            "INSERT INTO exam_set_items(id, exam_set_id, question_id, order_index, points_override) VALUES(?,?,?,?,?)",
            ("esi_" + uuid.uuid4().hex[:10], esid, qid, i, None),
        )
    db.commit()
    return {
        "ok": True,
        "imported": len(created_ids),
        "examSet": _format_exam_set(db, db.fetchone("SELECT * FROM exam_sets WHERE id = ?", (esid,))),
    }


@router.delete("/exam-sets/{exam_set_id}")
def delete_exam_set(exam_set_id: str, user: dict = Depends(require_teacher)):
    db = get_db()
    row = db.fetchone("SELECT * FROM exam_sets WHERE id = ?", (exam_set_id,))
    if not row:
        raise HTTPException(404, "Không tìm thấy bộ đề")
    if user["role"] != "admin" and row["owner_id"] != user["id"]:
        raise HTTPException(403, "Không có quyền xóa bộ đề này")
    db.execute("DELETE FROM exam_set_items WHERE exam_set_id = ?", (exam_set_id,))
    db.execute("DELETE FROM exam_sets WHERE id = ?", (exam_set_id,))
    db.commit()
    return {"ok": True}


class ConfigureAssignmentRequest(BaseModel):
    assignmentId: str
    classId: str = ""
    scoringPolicy: str = "highest"
    examMode: str = "assignment"
    durationMinutes: int = 30


@router.post("/assignments/configure")
def configure_assignment(req: ConfigureAssignmentRequest, user: dict = Depends(require_teacher)):
    if req.scoringPolicy not in VALID_SCORING_POLICIES:
        raise HTTPException(400, "scoringPolicy không hợp lệ")
    if req.examMode not in ("assignment", "exam"):
        raise HTTPException(400, "examMode phải là assignment | exam")
    db = get_db()
    if req.classId:
        _require_class_access(db, req.classId, user)
    existing = db.fetchone("SELECT * FROM assignment_configs WHERE assignment_id = ?", (req.assignmentId,))
    if existing:
        if user["role"] != "admin" and existing["owner_id"] != user["id"]:
            raise HTTPException(403, "Không có quyền sửa cấu hình bài này")
        db.execute(
            "UPDATE assignment_configs SET class_id=?, scoring_policy=?, exam_mode=?, duration_minutes=? WHERE assignment_id=?",
            (req.classId, req.scoringPolicy, req.examMode, max(1, req.durationMinutes), req.assignmentId),
        )
    else:
        db.execute(
            "INSERT INTO assignment_configs(assignment_id, owner_id, class_id, scoring_policy, exam_mode, duration_minutes, settings_json) VALUES(?,?,?,?,?,?,?)",
            (req.assignmentId, user["id"], req.classId, req.scoringPolicy, req.examMode, max(1, req.durationMinutes), "{}"),
        )
    db.commit()
    return {"ok": True}


@router.get("/classes/{class_id}/assignments")
def list_class_assignments(class_id: str, user: dict = Depends(require_teacher)):
    db = get_db()
    _require_class_access(db, class_id, user)
    rows = db.fetchall(
        """SELECT a.id, a.title, a.description, a.due_at, a.max_attempts, a.created, c.duration_minutes, c.scoring_policy, c.settings_json
           FROM assignments a JOIN assignment_configs c ON c.assignment_id = a.id
           WHERE c.class_id = ? ORDER BY a.created DESC""",
        (class_id,),
    )
    for row in rows:
        try:
            row["examSetId"] = json.loads(row.get("settings_json") or "{}").get("examSetId", "")
        except (TypeError, json.JSONDecodeError):
            row["examSetId"] = ""
        row.pop("settings_json", None)
    return rows


@router.delete("/classes/{class_id}/assignments/{assignment_id}")
def revoke_class_assignment(class_id: str, assignment_id: str, user: dict = Depends(require_teacher)):
    """Thu hồi một bài đã giao khỏi lớp (học viên không còn thấy bài này; dữ liệu điểm đã nộp vẫn được giữ)."""
    db = get_db()
    _require_class_access(db, class_id, user)
    cfg = db.fetchone(
        "SELECT * FROM assignment_configs WHERE assignment_id = ? AND class_id = ?",
        (assignment_id, class_id),
    )
    if not cfg:
        raise HTTPException(404, "Không tìm thấy bài giao này trong lớp")
    if user["role"] != "admin" and cfg["owner_id"] != user["id"]:
        raise HTTPException(403, "Chỉ giáo viên giao bài hoặc quản trị viên mới được thu hồi")
    db.execute("DELETE FROM assignment_configs WHERE assignment_id = ? AND class_id = ?", (assignment_id, class_id))
    db.execute("DELETE FROM assignments WHERE id = ?", (assignment_id,))
    db.commit()
    try:
        storage = get_storage(_data_dir())
        if hasattr(storage, "delete"):
            storage.delete(f"packages/{assignment_id}.mospractice")
            storage.delete(f"packages/{assignment_id}.expractice")
    except Exception:
        pass
    return {"ok": True, "revoked": assignment_id}


@router.post("/classes/{class_id}/assignments")
def create_class_assignment(class_id: str, req: ClassAssignmentIn, request: Request, user: dict = Depends(require_teacher)):
    """Package an existing Excel-practice exam set for Add-in and assign it to one class."""
    db = get_db()
    _require_class_access(db, class_id, user)
    exam_set = db.fetchone("SELECT * FROM exam_sets WHERE id = ?", (req.examSetId,))
    if not exam_set:
        raise HTTPException(404, "Không tìm thấy bộ đề")
    if user["role"] != "admin" and exam_set["owner_id"] != user["id"]:
        raise HTTPException(403, "Không có quyền giao bộ đề này")
    title = exam_set["title"]
    duration_minutes = max(1, min(600, int(exam_set["duration_minutes"] or 30)))
    max_attempts = max(0, min(100, int(exam_set["max_attempts"] or 0)))
    question_ids = [r["question_id"] for r in db.fetchall(
        "SELECT question_id FROM exam_set_items WHERE exam_set_id = ? ORDER BY order_index ASC", (req.examSetId,)
    )]
    if not question_ids:
        raise HTTPException(400, "Bộ đề chưa có câu hỏi")
    if _infer_exam_set_kind(db, question_ids) != "practice":
        raise HTTPException(400, "Chỉ có thể giao bộ đề thực hành Excel qua Add-in")
    if len(question_ids) > 100:
        raise HTTPException(400, "Một bài giao tối đa 100 câu thực hành")
    placeholders = ",".join("?" for _ in question_ids)
    rows = db.fetchall(f"SELECT * FROM questions WHERE id IN ({placeholders})", tuple(question_ids))
    by_id = {r["id"]: r for r in rows}
    if len(by_id) != len(question_ids):
        raise HTTPException(400, "Một số câu hỏi đã bị xóa hoặc không còn truy cập được")

    projects: dict[str, dict[str, Any]] = {}
    for question_id in question_ids:
        row = by_id[question_id]
        if row["q_type"] != "excel_task":
            raise HTTPException(400, "Add-in chỉ nhận câu hỏi thực hành Excel, không nhận câu trắc nghiệm LMS")
        payload = json.loads(row["payload_json"] or "{}")
        workbook = payload.get("workbookSpec")
        if not isinstance(workbook, dict) or not workbook.get("sheets"):
            raise HTTPException(400, f'Câu “{row["title"]}” chưa có workbook mẫu. Mở câu hỏi và thêm workbookSpec trước khi giao.')
        source_project_id = str(payload.get("projectId") or row["id"])
        project_key = f"{payload.get('examId', '')}:{source_project_id}"
        if project_key not in projects:
            proj_obj: dict[str, Any] = {
                "id": f"p{len(projects) + 1}",
                "title": str(payload.get("projectTitle") or row["topic_tag"] or title),
                "overview": str(payload.get("projectOverview") or ""),
                "workbook": workbook,
                "tasks": [],
            }
            if isinstance(payload.get("projectFiles"), list) and payload["projectFiles"]:
                proj_obj["files"] = payload["projectFiles"]
            if isinstance(payload.get("projectI18n"), dict) and payload["projectI18n"]:
                proj_obj["i18n"] = payload["projectI18n"]
            projects[project_key] = proj_obj
        project = projects[project_key]
        if project["workbook"] != workbook:
            raise HTTPException(400, "Các câu thuộc cùng project có workbook mẫu không đồng nhất")
        task = json.loads(row["grader_spec_json"] or "{}")
        if not isinstance(task, dict):
            task = {}
        task = {k: task[k] for k in ("id", "text", "solution", "objective", "hints", "i18n", "checks") if k in task}
        task["id"] = str(task.get("id") or payload.get("taskId") or row["id"])
        task["text"] = str(task.get("text") or payload.get("prompt") or row["title"])
        task.setdefault("checks", [])
        if not task["checks"]:
            raise HTTPException(400, f'Câu “{row["title"]}” chưa có tiêu chí chấm (checks).')
        project["tasks"].append(task)

    assignment_id = "asg_" + uuid.uuid4().hex[:12]
    exam = {
        "id": assignment_id,
        "title": title,
        "durationMinutes": duration_minutes,
        "projects": list(projects.values()),
    }
    exam_bytes = json.dumps(exam, ensure_ascii=False, indent=2).encode("utf-8")
    due_at = req.dueAt.strip()
    server_url = (os.environ.get("PUBLIC_API_URL") or str(request.base_url)).rstrip("/")
    manifest = {
        "schema": 1,
        "examId": assignment_id,
        "title": title,
        "version": 1,
        "createdAt": _now_iso(),
        "files": [{"name": "exam.json", "sha256": hashlib.sha256(exam_bytes).hexdigest()}],
        "lms": {
            "serverUrl": server_url,
            "assignmentId": assignment_id,
            "submitUrl": "/api/submissions",
            "token": "",
            "title": title,
            "dueAt": due_at,
            "version": 1,
            "maxAttempts": max_attempts,
        },
        "keyId": "",
        "signature": "",
    }
    package_bytes = io.BytesIO()
    with zipfile.ZipFile(package_bytes, "w", compression=zipfile.ZIP_DEFLATED) as archive:
        archive.writestr("exam.json", exam_bytes)
        archive.writestr("manifest.json", json.dumps(manifest, ensure_ascii=False, indent=2).encode("utf-8"))
    get_storage(_data_dir()).put_bytes(f"packages/{assignment_id}.mospractice", package_bytes.getvalue(), "application/octet-stream")

    now = _now_iso()
    db.execute(
        """INSERT INTO assignments(id,title,description,due_at,version,exam_id,signed,max_attempts,created)
           VALUES(?,?,?,?,?,?,?,?,?)""",
        (assignment_id, title, "", due_at, 1, assignment_id, 0, max_attempts, now),
    )
    db.execute(
        """INSERT INTO assignment_configs(assignment_id,owner_id,class_id,scoring_policy,exam_mode,duration_minutes,settings_json)
           VALUES(?,?,?,?,?,?,?)""",
        (assignment_id, user["id"], class_id, exam_set["scoring_policy"] or "highest", "assignment", duration_minutes, json.dumps({"examSetId": req.examSetId})),
    )
    db.commit()

    exams_dir = _data_dir() / "exams"
    exams_dir.mkdir(parents=True, exist_ok=True)
    (exams_dir / f"{assignment_id}.json").write_bytes(exam_bytes)
    return {"id": assignment_id, "examSetId": req.examSetId, "title": title, "dueAt": due_at, "maxAttempts": max_attempts}


# --------------------------------------------------------------------------- Exam Mode (Thi nghiêm túc)
class ExamStartIn(BaseModel):
    examId: str
    examTitle: str = ""
    studentId: str
    studentName: str
    className: str = ""
    durationMinutes: int = 30
    assignmentId: str | None = None


@router.post("/exams/start")
def start_exam_session(req: ExamStartIn):
    sid_code = req.studentId.strip()
    sname = req.studentName.strip()
    if not sid_code or not sname:
        raise HTTPException(400, "Bắt buộc điền Họ tên và MSSV trước khi vào thi")
    db = get_db()
    aid = (req.assignmentId or "").strip()

    # Enforce 1-attempt exam rule if student already submitted for this exam/assignment
    already = db.fetchone(
        "SELECT id, submitted_at, score_1000 FROM exam_sessions WHERE exam_id = ? AND lower(student_code) = lower(?) AND assignment_id = ? AND status = 'submitted'",
        (req.examId, sid_code, aid),
    )
    if already:
        raise HTTPException(403, f"MSSV {sid_code} đã nộp bài thi này (điểm {already['score_1000']}/1000). Chế độ Thi chỉ cho nộp 1 lần.")

    # Reuse active in-progress session if student reconnects / re-opens
    active = db.fetchone(
        "SELECT * FROM exam_sessions WHERE exam_id = ? AND lower(student_code) = lower(?) AND assignment_id = ? AND status = 'in_progress' ORDER BY created_at DESC LIMIT 1",
        (req.examId, sid_code, aid),
    )
    now = _now()
    if active:
        due = _parse_iso(active["due_at"]) or now
        if now <= due:
            return {
                "ok": True,
                "sessionId": active["id"],
                "serverNow": now.isoformat(),
                "dueAt": due.isoformat(),
                "durationSeconds": max(1, int((due - now).total_seconds())),
                "message": "Khôi phục phiên thi đang diễn ra",
            }

    dur_mins = max(1, req.durationMinutes)
    class_id = ""
    if aid:
        cfg = db.fetchone("SELECT * FROM assignment_configs WHERE assignment_id = ?", (aid,))
        if cfg:
            dur_mins = max(1, int(cfg["duration_minutes"] or dur_mins))
            class_id = cfg["class_id"] or ""
    if not class_id and req.className.strip():
        cls = db.fetchone("SELECT id FROM classes WHERE lower(code) = lower(?) OR lower(name) = lower(?)", (req.className.strip(), req.className.strip()))
        if cls:
            class_id = cls["id"]

    due = now + timedelta(minutes=dur_mins)
    session_id = "exs_" + uuid.uuid4().hex[:12]
    db.execute(
        """INSERT INTO exam_sessions(
            id, assignment_id, exam_id, exam_title, class_id, student_code, student_name, class_name,
            mode, status, started_at, due_at, created_at
        ) VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?)""",
        (
            session_id,
            aid,
            req.examId,
            req.examTitle or req.examId,
            class_id,
            sid_code,
            sname,
            req.className.strip(),
            "exam",
            "in_progress",
            now.isoformat(),
            due.isoformat(),
            now.isoformat(),
        ),
    )
    db.commit()
    return {
        "ok": True,
        "sessionId": session_id,
        "serverNow": now.isoformat(),
        "dueAt": due.isoformat(),
        "durationSeconds": dur_mins * 60,
        "message": "Đã bắt đầu phiên thi theo đồng hồ server",
    }


@router.post("/exams/submit")
async def submit_exam_session(
    sessionId: str = Form(""),
    assignmentId: str = Form(""),
    examId: str = Form(...),
    examTitle: str = Form(""),
    studentId: str = Form(...),
    studentName: str = Form(...),
    className: str = Form(""),
    score1000: int = Form(0),
    earned: float = Form(0),
    maxPoints: float = Form(0),
    elapsedSeconds: float = Form(0),
    startedAt: str = Form(""),
    submittedAt: str = Form(""),
    tasksJson: str = Form("[]"),
    focusWarningsJson: str = Form("[]"),
    file: UploadFile | None = File(None),
):
    sid_code = studentId.strip()
    sname = studentName.strip()
    if not sid_code or not sname:
        raise HTTPException(400, "Thiếu Họ tên hoặc MSSV")

    db = get_db()
    now = _now()
    anomalies: list[str] = []

    try:
        tasks = json.loads(tasksJson or "[]")
    except Exception:
        tasks = []
    try:
        focus_warnings = json.loads(focusWarningsJson or "[]")
    except Exception:
        focus_warnings = []

    row = db.fetchone("SELECT * FROM exam_sessions WHERE id = ?", (sessionId.strip(),)) if sessionId.strip() else None
    if row and row["status"] == "submitted":
        raise HTTPException(409, "Bài thi này đã được nộp trước đó (chặn nộp trùng).")

    if row is None:
        dup = db.fetchone(
            "SELECT id FROM exam_sessions WHERE exam_id = ? AND lower(student_code) = lower(?) AND assignment_id = ? AND status = 'submitted'",
            (examId, sid_code, assignmentId.strip()),
        )
        if dup:
            raise HTTPException(409, f"MSSV {sid_code} đã nộp bài thi này rồi (chế độ Thi chỉ cho nộp 1 lần).")

    # Check server clock bounds & near-deadline anomaly
    server_started = _parse_iso(row["started_at"]) if row else (_parse_iso(startedAt) or now)
    due = _parse_iso(row["due_at"]) if row else None
    if due is not None:
        delta_to_due = (due - now).total_seconds()
        if delta_to_due < -20:
            anomalies.append(f"late_submission:{abs(int(delta_to_due))}s")
        elif 0 <= delta_to_due <= 10:
            anomalies.append("submitted_near_deadline")

    if len(focus_warnings) >= 2:
        anomalies.append(f"focus_lost:{len(focus_warnings)}")

    # Store optional zip submission & regrade on server if CLI is available
    sub_key = ""
    final_score = score1000
    verified = 0
    if file is not None:
        raw = await file.read()
        storage = get_storage(_data_dir())
        sub_key = f"exam_submissions/{examId}/{sid_code}_{uuid.uuid4().hex[:8]}.zip"
        storage.put_bytes(sub_key, raw, "application/zip")
        exams_dir = _data_dir() / "exams"
        if exams_dir.exists() and any(exams_dir.glob("*.json")):
            with tempfile.TemporaryDirectory() as td:
                zp = Path(td) / "sub.zip"
                zp.write_bytes(raw)
                res = regrade_submission_detailed(zp, exams_dir)
                if res.get("verified") and res.get("regraded") is not None:
                    verified = 1
                    final_score = int(res["regraded"])
                    if final_score != score1000:
                        anomalies.append(f"claimed_mismatch:client={score1000},server={final_score}")
                    if res.get("tasks"):
                        tasks = res["tasks"]

    class_id = row["class_id"] if row else ""
    if not class_id and className.strip():
        cls = db.fetchone("SELECT id FROM classes WHERE lower(code) = lower(?) OR lower(name) = lower(?)", (className.strip(), className.strip()))
        if cls:
            class_id = cls["id"]

    server_elapsed = max(0.0, (now - server_started).total_seconds()) if row else max(0.0, float(elapsedSeconds))
    final_submitted_at = now.isoformat()

    if row:
        db.execute(
            """UPDATE exam_sessions SET
                exam_title=?, class_id=?, student_name=?, class_name=?, status='submitted',
                submitted_at=?, elapsed_seconds=?, score_1000=?, earned=?, max_points=?,
                regraded_score=?, verified=?, tasks_json=?, focus_warnings_json=?, anomalies_json=?, submission_key=?
               WHERE id=?""",
            (
                examTitle or row["exam_title"] or examId,
                class_id,
                sname,
                className.strip(),
                final_submitted_at,
                round(server_elapsed, 1),
                final_score,
                earned,
                maxPoints,
                final_score if verified else None,
                verified,
                json.dumps(tasks, ensure_ascii=False),
                json.dumps(focus_warnings, ensure_ascii=False),
                json.dumps(anomalies, ensure_ascii=False),
                sub_key,
                row["id"],
            ),
        )
        sid = row["id"]
    else:
        sid = "exs_" + uuid.uuid4().hex[:12]
        db.execute(
            """INSERT INTO exam_sessions(
                id, assignment_id, exam_id, exam_title, class_id, student_code, student_name, class_name,
                mode, status, started_at, due_at, submitted_at, elapsed_seconds, score_1000, earned, max_points,
                regraded_score, verified, tasks_json, focus_warnings_json, anomalies_json, submission_key, created_at
            ) VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)""",
            (
                sid,
                assignmentId.strip(),
                examId,
                examTitle or examId,
                class_id,
                sid_code,
                sname,
                className.strip(),
                "exam",
                "submitted",
                server_started.isoformat(),
                (due or now).isoformat(),
                final_submitted_at,
                round(server_elapsed, 1),
                final_score,
                earned,
                maxPoints,
                final_score if verified else None,
                verified,
                json.dumps(tasks, ensure_ascii=False),
                json.dumps(focus_warnings, ensure_ascii=False),
                json.dumps(anomalies, ensure_ascii=False),
                sub_key,
                now.isoformat(),
            ),
        )
    db.commit()
    return {
        "ok": True,
        "sessionId": sid,
        "score": final_score,
        "verified": bool(verified),
        "anomalies": anomalies,
        "message": "Đã nộp kết quả thi về hệ thống LMS" + (" (đã chấm lại trên server)" if verified else ""),
    }


# --------------------------------------------------------------------------- Reports & Export
def _teacher_class_ids(db, user: dict) -> list[str]:
    if user["role"] == "admin":
        return []
    return [r["id"] for r in db.fetchall("SELECT id FROM classes WHERE teacher_id = ?", (user["id"],))]


def _query_exam_reports(db, user: dict, class_name: str = "", exam_id: str = "", student_id: str = "", anomaly_only: bool = False):
    sql = "SELECT * FROM exam_sessions WHERE status = 'submitted'"
    params: list[Any] = []
    if user["role"] != "admin":
        cids = _teacher_class_ids(db, user)
        if not cids:
            sql += " AND 1=0"
        else:
            ph = ",".join("?" for _ in cids)
            sql += f" AND class_id IN ({ph})"
            params.extend(cids)
    if class_name:
        sql += " AND lower(class_name) LIKE ?"
        params.append(f"%{class_name.lower()}%")
    if exam_id:
        sql += " AND lower(exam_id) LIKE ?"
        params.append(f"%{exam_id.lower()}%")
    if student_id:
        sql += " AND (lower(student_code) LIKE ? OR lower(student_name) LIKE ?)"
        params.extend([f"%{student_id.lower()}%", f"%{student_id.lower()}%"])
    sql += " ORDER BY submitted_at DESC"
    rows = db.fetchall(sql, params)
    out = []
    for r in rows:
        anomalies = json.loads(r["anomalies_json"] or "[]")
        focus = json.loads(r["focus_warnings_json"] or "[]")
        if anomaly_only and not anomalies:
            continue
        out.append(
            {
                "id": r["id"],
                "assignmentId": r["assignment_id"],
                "examId": r["exam_id"],
                "examTitle": r["exam_title"],
                "classId": r["class_id"],
                "className": r["class_name"],
                "studentCode": r["student_code"],
                "studentName": r["student_name"],
                "score1000": r["score_1000"],
                "earned": r["earned"],
                "maxPoints": r["max_points"],
                "verified": bool(r["verified"]),
                "elapsedSeconds": r["elapsed_seconds"],
                "startedAt": r["started_at"],
                "submittedAt": r["submitted_at"],
                "focusWarningsCount": len(focus),
                "anomalies": anomalies,
                "tasksCount": len(json.loads(r["tasks_json"] or "[]")),
            }
        )
    return out


@router.get("/reports/exams")
def get_exam_reports(
    className: str = "",
    examId: str = "",
    student: str = "",
    anomalyOnly: bool = False,
    user: dict = Depends(require_teacher),
):
    db = get_db()
    return _query_exam_reports(db, user, className, examId, student, anomalyOnly)


@router.get("/reports/assignments")
def get_assignment_report_list(user: dict = Depends(require_teacher)):
    db = get_db()
    sql = """SELECT a.id, a.title, a.due_at, a.max_attempts, a.created, c.class_id, c.settings_json,
                    cl.code AS class_code, cl.name AS class_name
             FROM assignments a
             JOIN assignment_configs c ON c.assignment_id = a.id
             JOIN classes cl ON cl.id = c.class_id
             ORDER BY a.created DESC"""
    rows = db.fetchall(sql)
    teacher_ids = _teacher_class_ids(db, user) if user["role"] != "admin" else None
    out = []
    for row in rows:
        if teacher_ids is not None and row["class_id"] not in teacher_ids:
            continue
        subs = db.fetchall("SELECT student_id FROM submissions WHERE assignment_id = ?", (row["id"],))
        out.append({
            "id": row["id"], "title": row["title"], "dueAt": row["due_at"],
            "maxAttempts": row["max_attempts"], "createdAt": row["created"],
            "classId": row["class_id"], "classCode": row["class_code"], "className": row["class_name"],
            "studentCount": db.fetchone("SELECT COUNT(*) AS n FROM class_students WHERE class_id = ?", (row["class_id"],))["n"],
            "submittedCount": len({str(s["student_id"]).lower() for s in subs}),
        })
    return out


@router.get("/reports/assignments/{assignment_id}")
def get_assignment_report(assignment_id: str, user: dict = Depends(require_teacher)):
    db = get_db()
    assignment = db.fetchone(
        """SELECT a.id, a.title, a.description, a.due_at, a.max_attempts, a.created,
                  c.class_id, c.duration_minutes, c.scoring_policy, cl.code AS class_code, cl.name AS class_name
           FROM assignments a JOIN assignment_configs c ON c.assignment_id = a.id
           JOIN classes cl ON cl.id = c.class_id WHERE a.id = ?""",
        (assignment_id,),
    )
    if not assignment:
        raise HTTPException(404, "Không tìm thấy bài giao cho lớp")
    _require_class_access(db, assignment["class_id"], user)
    roster = db.fetchall(
        "SELECT student_code, full_name, email FROM class_students WHERE class_id = ? ORDER BY lower(full_name), lower(student_code)",
        (assignment["class_id"],),
    )
    subs = db.fetchall(
        """SELECT student_id, score, verified, attempt, created, note
           FROM submissions WHERE assignment_id = ? ORDER BY created ASC""",
        (assignment_id,),
    )
    by_student: dict[str, list[dict[str, Any]]] = {}
    for sub in subs:
        by_student.setdefault(str(sub["student_id"]).strip().lower(), []).append(sub)
    policy = assignment["scoring_policy"] or "highest"
    students = []
    for person in roster:
        attempts = by_student.get(str(person["student_code"]).strip().lower(), [])
        scores = [int(s["score"] or 0) for s in attempts]
        final_score = compute_policy_score(scores, policy)
        last = attempts[-1] if attempts else None
        students.append({
            "studentCode": person["student_code"], "studentName": person["full_name"], "email": person["email"],
            "attempts": len(attempts), "score": final_score, "latestScore": scores[-1] if scores else None,
            "bestScore": max(scores) if scores else None, "submittedAt": last["created"] if last else "",
            "verified": bool(last["verified"]) if last else False, "note": last["note"] if last else "",
        })
    return {
        "assignment": {
            "id": assignment["id"], "title": assignment["title"], "dueAt": assignment["due_at"],
            "maxAttempts": assignment["max_attempts"], "durationMinutes": assignment["duration_minutes"],
            "scoringPolicy": policy, "classId": assignment["class_id"],
            "classCode": assignment["class_code"], "className": assignment["class_name"],
        },
        "students": students,
    }


@router.get("/reports/exams.csv")
def export_exam_reports_csv(
    className: str = "",
    examId: str = "",
    student: str = "",
    anomalyOnly: bool = False,
    user: dict = Depends(require_teacher),
):
    db = get_db()
    rows = _query_exam_reports(db, user, className, examId, student, anomalyOnly)
    buf = io.StringIO()
    w = csv.writer(buf)
    w.writerow(["StudentCode", "StudentName", "ClassName", "ExamId", "ExamTitle", "Score1000", "VerifiedOnServer", "ElapsedSeconds", "SubmittedAt", "FocusWarnings", "Anomalies"])
    for r in rows:
        w.writerow([
            r["studentCode"],
            r["studentName"],
            r["className"],
            r["examId"],
            r["examTitle"],
            r["score1000"],
            "yes" if r["verified"] else "no",
            r["elapsedSeconds"],
            r["submittedAt"],
            r["focusWarningsCount"],
            "; ".join(r["anomalies"]),
        ])
    return PlainTextResponse("\ufeff" + buf.getvalue(), media_type="text/csv; charset=utf-8")


@router.get("/reports/exams/{session_id}")
def get_exam_report_detail(session_id: str, user: dict = Depends(require_teacher)):
    db = get_db()
    r = db.fetchone("SELECT * FROM exam_sessions WHERE id = ?", (session_id,))
    if not r:
        raise HTTPException(404, "Không tìm thấy bài thi")
    if user["role"] != "admin" and r["class_id"] not in _teacher_class_ids(db, user):
        raise HTTPException(403, "Không có quyền xem bài thi này")
    return {
        "id": r["id"],
        "examId": r["exam_id"],
        "examTitle": r["exam_title"],
        "className": r["class_name"],
        "studentCode": r["student_code"],
        "studentName": r["student_name"],
        "score1000": r["score_1000"],
        "earned": r["earned"],
        "maxPoints": r["max_points"],
        "verified": bool(r["verified"]),
        "elapsedSeconds": r["elapsed_seconds"],
        "startedAt": r["started_at"],
        "dueAt": r["due_at"],
        "submittedAt": r["submitted_at"],
        "tasks": json.loads(r["tasks_json"] or "[]"),
        "focusWarnings": json.loads(r["focus_warnings_json"] or "[]"),
        "anomalies": json.loads(r["anomalies_json"] or "[]"),
    }


@router.get("/reports/questions-stats")
def question_stats(examId: str = "", user: dict = Depends(require_teacher)):
    db = get_db()
    sql = "SELECT tasks_json, class_id FROM exam_sessions WHERE status = 'submitted'"
    params: list[Any] = []
    if examId:
        sql += " AND exam_id = ?"
        params.append(examId)
    if user["role"] != "admin":
        cids = _teacher_class_ids(db, user)
        if not cids:
            return []
        sql += f" AND class_id IN ({','.join('?' for _ in cids)})"
        params.extend(cids)
    agg: dict[str, dict[str, Any]] = {}
    for row in db.fetchall(sql, params):
        for t in json.loads(row["tasks_json"] or "[]"):
            tid = str(t.get("task") or t.get("id") or "")
            if not tid:
                continue
            st = agg.setdefault(tid, {"taskId": tid, "attempts": 0, "correct": 0, "totalSeconds": 0.0})
            st["attempts"] += 1
            if t.get("correct"):
                st["correct"] += 1
            st["totalSeconds"] += float(t.get("seconds") or 0.0)
    return [
        {
            "taskId": v["taskId"],
            "attempts": v["attempts"],
            "correctRate": round(100.0 * v["correct"] / v["attempts"], 1) if v["attempts"] else 0.0,
            "avgSeconds": round(v["totalSeconds"] / v["attempts"], 1) if v["attempts"] else 0.0,
        }
        for v in sorted(agg.values(), key=lambda x: x["correctRate"])
    ]


# --------------------------------------------------------------------------- Student Portal
def compute_policy_score(scores: list[int], policy: str) -> int | None:
    if not scores:
        return None
    if policy == "latest":
        return scores[-1]
    if policy == "average":
        return round(sum(scores) / len(scores))
    return max(scores)


@router.get("/student/overview")
def student_overview(
    studentCode: str = Query(""),
    classCode: str = Query(""),
    user: dict = Depends(require_user),
):
    db = get_db()
    if user.get("role") in ("admin", "teacher"):
        code = studentCode.strip() or str(user.get("studentCode") or user.get("username") or "").strip()
    else:
        code = str(user.get("studentCode") or user.get("username") or "").strip()
    my = db.fetchall(
        "SELECT cs.class_id, c.code, c.name FROM class_students cs JOIN classes c ON c.id = cs.class_id WHERE lower(cs.student_code) = lower(?)",
        (code,),
    )
    my_ids = {r["class_id"] for r in my}
    cls = None
    if classCode.strip():
        cls = db.fetchone("SELECT * FROM classes WHERE lower(code) = lower(?)", (classCode.strip(),))
    elif my:
        cls = {"id": my[0]["class_id"], "code": my[0]["code"], "name": my[0]["name"]}
    assignments = db.fetchall("SELECT * FROM assignments ORDER BY created DESC")
    items = []
    for a in assignments:
        cfg = db.fetchone("SELECT * FROM assignment_configs WHERE assignment_id = ?", (a["id"],))
        if cfg and cfg["class_id"] and cfg["class_id"] not in my_ids:
            continue
        subs = db.fetchall(
            "SELECT score, created FROM submissions WHERE assignment_id = ? AND lower(student_id) = lower(?) ORDER BY created ASC",
            (a["id"], code),
        )
        policy = cfg["scoring_policy"] if cfg else "highest"
        items.append(
            {
                "id": a["id"],
                "title": a["title"],
                "description": a["description"],
                "dueAt": a["due_at"],
                "maxAttempts": a["max_attempts"],
                "scoringPolicy": policy,
                "examMode": cfg["exam_mode"] if cfg else "assignment",
                "myAttempts": len(subs),
                "myScore": compute_policy_score([int(s["score"]) for s in subs], policy),
            }
        )
    exams = db.fetchall(
        "SELECT id, exam_id, exam_title, score_1000, elapsed_seconds, submitted_at, verified FROM exam_sessions WHERE lower(student_code) = lower(?) AND status = 'submitted' ORDER BY submitted_at DESC",
        (code,),
    )
    return {"class": cls, "assignments": items, "examHistory": exams}
