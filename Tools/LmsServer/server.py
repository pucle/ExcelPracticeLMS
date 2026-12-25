"""LMS tham chiếu cho Excel Practice (FastAPI + SQLite/Postgres).
Chạy:
  uvicorn server:app --host 0.0.0.0 --port 8000

Giữ nguyên toàn bộ hợp đồng HTTP cũ với add-in (/api/assignments, /api/submissions, /api/leaderboard, /api/publickey, /api/admin/assignments...)
và mở rộng thêm LMS v2 (/api/lms/*) + Live Game (/api/live/*, /ws/live/*) theo feature flags.
"""
import asyncio
import csv
import io
import json
import logging
import os
import re
import shlex
import threading
import time
import uuid
import zipfile
from collections import deque
from datetime import datetime, timezone
from pathlib import Path

from fastapi import FastAPI, File, Form, Header, HTTPException, Request, UploadFile
from fastapi.middleware.cors import CORSMiddleware
from fastapi.middleware.gzip import GZipMiddleware
from fastapi.responses import FileResponse, JSONResponse, PlainTextResponse, Response

from auth import decode_token, ensure_bootstrap_admin
from db import get_db
from grader_bridge import regrade_submission_detailed
from migrate import upgrade
from mos_objectives import seed_mos_objectives
from storage import get_storage

DATA = Path(os.environ.get("LMS_DATA", "data"))
(DATA / "packages").mkdir(parents=True, exist_ok=True)
(DATA / "exams").mkdir(exist_ok=True)
(DATA / "submissions").mkdir(exist_ok=True)
ADMIN_TOKEN = os.environ.get("ADMIN_TOKEN", "")
STUDENT_TOKENS = {t for t in os.environ.get("STUDENT_TOKENS", "").split(",") if t}   # trống = ai có link cũng dùng được (chỉ nên dùng khi thử)
_cli_raw = (os.environ.get("MOSPRACTICE_CLI") or os.environ.get("EXPRACTICE_CLI") or "").strip()
CLI = shlex.split(_cli_raw, posix=os.name != "nt") if _cli_raw else []

# Khởi tạo schema mở rộng (có thể rollback qua migrate.py)
def init_runtime():
    global DATA
    DATA = Path(os.environ.get("LMS_DATA", "data"))
    (DATA / "packages").mkdir(parents=True, exist_ok=True)
    (DATA / "exams").mkdir(exist_ok=True)
    (DATA / "submissions").mkdir(exist_ok=True)
    v2_db = get_db(DATA)
    if v2_db.backend == "sqlite":
        v2_db.executescript("""
        CREATE TABLE IF NOT EXISTS assignments(id text primary key, title text, description text, due_at text, version integer, exam_id text, signed integer, max_attempts integer, created text);
        CREATE TABLE IF NOT EXISTS submissions(id integer primary key autoincrement, assignment_id text, student_id text, student_name text, class_name text, claimed integer, score integer,
          verified integer, attempt integer, file text, created text, note text);
        """)
        v2_db.commit()
    upgrade(v2_db)
    seed_mos_objectives(v2_db)
    ensure_bootstrap_admin(v2_db)
    return v2_db


_v2_db = init_runtime()
# Keep legacy Add-in endpoints on the same database as the LMS. Previously they
# used a separate SQLite file even when production was configured for PostgreSQL.
db = _v2_db

app = FastAPI(title="MosPractice LMS")

# Bỏ khoảng trắng và dấu "/" cuối (lỗi hay gặp khi dán địa chỉ: "https://app.vercel.app/" không khớp với "https://app.vercel.app").
cors_origins = [
    o.strip().rstrip("/")
    for o in os.environ.get("CORS_ORIGINS", "http://localhost:5173,http://127.0.0.1:5173,http://localhost:8000").split(",")
    if o.strip()
]
# Tuỳ chọn: cho phép cả bản xem trước của Vercel, ví dụ CORS_ORIGIN_REGEX=https://ten-app(-[a-z0-9-]+)?\.vercel\.app
cors_origin_regex = (os.environ.get("CORS_ORIGIN_REGEX") or "").strip() or None
app.add_middleware(
    CORSMiddleware,
    allow_origins=cors_origins,
    allow_origin_regex=cors_origin_regex,
    allow_credentials=True,
    allow_methods=["*"],
    allow_headers=["*"],
)
app.add_middleware(GZipMiddleware, minimum_size=512)

# Lightweight bounded per-IP rate limiter & structured request observability (Render Free safe)
_RATE_LIMIT_PER_MIN = max(30, int(os.environ.get("RATE_LIMIT_PER_MIN", "240")))
_SLOW_REQ_MS = max(100.0, float(os.environ.get("SLOW_REQUEST_MS", "500")))
_rate_buckets: dict[str, deque[float]] = {}
_rate_lock = threading.Lock()
_perf_log = logging.getLogger("mospractice.perf")


@app.middleware("http")
async def _observability_and_rate_limit(request: Request, call_next):
    path = request.url.path
    req_id = request.headers.get("x-request-id") or uuid.uuid4().hex[:12]
    if path not in ("/healthz", "/readyz") and request.method != "OPTIONS":
        ip = (request.headers.get("x-forwarded-for") or (request.client.host if request.client else "unknown")).split(",")[0].strip()
        now = time.monotonic()
        with _rate_lock:
            if len(_rate_buckets) > 2000:
                _rate_buckets.clear()
            dq = _rate_buckets.setdefault(ip, deque())
            cutoff = now - 60.0
            while dq and dq[0] < cutoff:
                dq.popleft()
            if len(dq) >= _RATE_LIMIT_PER_MIN:
                return JSONResponse(
                    {"detail": "Bạn thao tác quá nhanh. Vui lòng đợi vài giây rồi thử lại."},
                    status_code=429,
                    headers={"Retry-After": "10", "X-Request-ID": req_id},
                )
            dq.append(now)

    t0 = time.perf_counter()
    response = await call_next(request)
    dur_ms = round((time.perf_counter() - t0) * 1000.0, 1)
    response.headers["X-Request-ID"] = req_id
    response.headers["X-Response-Time-Ms"] = str(dur_ms)
    if dur_ms >= _SLOW_REQ_MS:
        _perf_log.warning("slow_request req_id=%s method=%s path=%s status=%d duration_ms=%.1f", req_id, request.method, path, response.status_code, dur_ms)
    return response


@app.exception_handler(Exception)
async def _unhandled_error(request: Request, exc: Exception):
    """Lỗi 500 chưa được bắt đi ra ngoài middleware CORS nên KHÔNG có header CORS: trình duyệt chỉ báo "Failed to fetch"
    dù CORS cấu hình đúng và che mất lỗi thật. Trả JSON kèm header CORS để web hiện được thông báo."""
    logging.getLogger("server").exception("Lỗi chưa xử lý: %s %s", request.method, request.url.path)
    headers: dict[str, str] = {}
    origin = (request.headers.get("origin") or "").rstrip("/")
    if origin and (origin in cors_origins or (cors_origin_regex and re.fullmatch(cors_origin_regex, origin))):
        headers = {"Access-Control-Allow-Origin": origin, "Access-Control-Allow-Credentials": "true", "Vary": "Origin"}
    return JSONResponse(
        {"detail": "Lỗi máy chủ nội bộ. Hãy thử lại; nếu lặp lại, báo giáo viên kèm giờ xảy ra lỗi."},
        status_code=500,
        headers=headers,
    )


def _flag_on(name: str, default: str = "true") -> bool:
    return os.environ.get(name, default).strip().lower() not in ("0", "false", "no", "off")


if _flag_on("ENABLE_LMS_V2", "true"):
    import lms_routes
    import self_study_routes
    app.include_router(lms_routes.router)
    app.include_router(self_study_routes.router)

if _flag_on("ENABLE_LIVE_GAME", "true"):
    import live_routes
    app.include_router(live_routes.router)


import addin_routes
import attempts_routes
import auth_oauth_routes
import authoring_routes
import community_routes
import ops_routes
import session_package_routes
import student_analytics_routes
import teacher_analytics_routes
app.include_router(addin_routes.router)
app.include_router(attempts_routes.router)
app.include_router(auth_oauth_routes.router)
app.include_router(authoring_routes.router)
app.include_router(community_routes.router)
app.include_router(ops_routes.router)
app.include_router(session_package_routes.router)
app.include_router(student_analytics_routes.router)
app.include_router(teacher_analytics_routes.router)


@app.api_route("/", methods=["GET", "HEAD"])
def root_probe():
    return {"ok": True, "service": "mospractice-lms"}


@app.api_route("/health", methods=["GET", "HEAD"])
@app.api_route("/healthz", methods=["GET", "HEAD"])
def healthz():
    return {"status": "ok", "ok": True, "serverNow": datetime.now(timezone.utc).isoformat()}


@app.get("/readyz")
def readyz():
    try:
        _v2_db.fetchone("SELECT 1 AS ok")
        return {"ok": True, "db": _v2_db.backend}
    except Exception:
        return JSONResponse({"ok": False, "detail": "Database temporarily unavailable"}, status_code=503)


def need_admin(authorization):
    if not ADMIN_TOKEN or authorization != f"Bearer {ADMIN_TOKEN}":
        raise HTTPException(401, "Cần token giáo viên")


def need_student(authorization):
    """Yêu cầu phiên đăng nhập JWT (hoặc STUDENT_TOKENS / ADMIN_TOKEN).
    Chỉ mở ẩn danh khi đặt rõ ALLOW_ANON_LEGACY=true (môi trường thử nghiệm cục bộ)."""
    if os.environ.get("ALLOW_ANON_LEGACY", "").strip().lower() == "true" and not STUDENT_TOKENS:
        return
    tok = (authorization or "").removeprefix("Bearer ").strip()
    if tok in STUDENT_TOKENS or (ADMIN_TOKEN and tok == ADMIN_TOKEN):
        return
    if tok:
        try:
            decode_token(tok)
            return
        except HTTPException:
            pass
    raise HTTPException(401, "Cần đăng nhập để thực hiện thao tác này")


def regrade(zip_path):
    """Chấm lại bằng excelpractice-cli (chạy được trên Linux/Windows, không cần Excel). Trả (điểm, ghi chú) hoặc (None, lý do)."""
    res = regrade_submission_detailed(Path(zip_path), DATA / "exams")
    if not res.get("verified"):
        return None, res.get("note", "Chấm lại thất bại")
    return res.get("regraded"), res.get("note", "")


def ensure_exam_cache(assignment: dict):
    """Restore the grading exam from durable package storage after a Render restart."""
    exam_id = str(assignment.get("exam_id") or "")
    if not exam_id:
        return
    target = DATA / "exams" / f"{exam_id.replace('/', '_')}.json"
    if target.exists():
        return
    storage = get_storage(DATA)
    key = f"packages/{assignment['id']}.mospractice"
    if not storage.exists(key):
        key = f"packages/{assignment['id']}.expractice"
    try:
        raw = storage.get_bytes(key)
        with zipfile.ZipFile(io.BytesIO(raw)) as archive:
            exam = archive.read("exam.json")
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(exam)
    except Exception:
        logging.getLogger("server").exception("Không khôi phục được đề chấm cho assignment %s", assignment["id"])


def _is_staff(authorization) -> bool:
    tok = (authorization or "").removeprefix("Bearer ").strip()
    if not tok:
        return False
    if ADMIN_TOKEN and tok == ADMIN_TOKEN:
        return True
    try:
        return decode_token(tok).get("role") in ("admin", "teacher")
    except HTTPException:
        return False


def _student_class_ids(student_id: str) -> set[str]:
    """Các lớp mà MSSV này có tên trong danh sách. Không cần học viên nhập mã lớp."""
    if not student_id.strip():
        return set()
    rows = _v2_db.fetchall("SELECT class_id FROM class_students WHERE lower(student_code) = lower(?)", (student_id.strip(),))
    return {r["class_id"] for r in rows}


@app.get("/api/assignments")
def list_assignments(studentId: str = "", code: str = "", authorization: str = Header(None)):
    """Danh sách bài được giao (batched 2 queries — không còn N+1 query)."""
    need_student(authorization)
    my_classes = _student_class_ids(studentId)
    staff = _is_staff(authorization)

    rows = _v2_db.fetchall(
        """SELECT a.id, a.title, a.description, a.due_at, a.version, a.signed, a.max_attempts,
                  c.class_id, c.scoring_policy, c.exam_mode, c.duration_minutes
           FROM assignments a
           LEFT JOIN assignment_configs c ON c.assignment_id = a.id
           ORDER BY a.created DESC"""
    )
    sub_map: dict[str, dict] = {}
    if studentId:
        for s in _v2_db.fetchall(
            "SELECT assignment_id, COUNT(*) AS n, MAX(score) AS best FROM submissions WHERE student_id = ? GROUP BY assignment_id",
            (studentId,),
        ):
            sub_map[str(s["assignment_id"])] = s

    out = []
    for a in rows:
        class_id = a.get("class_id") or ""
        if class_id and class_id not in my_classes and not staff:
            continue
        mine = sub_map.get(str(a["id"]))
        out.append({
            "id": a["id"],
            "title": a["title"],
            "description": a["description"],
            "dueAt": a["due_at"],
            "version": a["version"],
            "signed": bool(a["signed"]),
            "maxAttempts": a["max_attempts"],
            "packageUrl": f"/api/assignments/{a['id']}/package",
            "myAttempts": int(mine["n"]) if mine else 0,
            "myBestScore": mine["best"] if mine else None,
            "classId": class_id,
            "scoringPolicy": a.get("scoring_policy") or "highest",
            "examMode": a.get("exam_mode") or "assignment",
            "durationMinutes": a.get("duration_minutes") or 30,
        })
    return out


@app.get("/api/assignments/{aid}/package")
def package(aid: str, authorization: str = Header(None)):
    need_student(authorization)
    storage = get_storage(DATA)
    key = f"packages/{aid}.mospractice"
    if not storage.exists(key):
        key = f"packages/{aid}.expractice"
    if not storage.exists(key):
        raise HTTPException(404, "Không có bài này")
    return Response(storage.get_bytes(key), media_type="application/octet-stream", headers={"Content-Disposition": f'attachment; filename="{aid}.mospractice"'})


@app.get("/api/publickey")
def publickey():
    p = DATA / "public.pem"
    if not p.exists():
        raise HTTPException(404, "Chưa cấu hình khoá công khai")
    return PlainTextResponse(p.read_text())


MAX_PACKAGE_BYTES = 50 * 1024 * 1024
MAX_SUBMISSION_BYTES = 25 * 1024 * 1024
_inflight_submits: set[str] = set()
_inflight_submits_lock = threading.Lock()


async def _read_upload_limited(upload: UploadFile, max_bytes: int) -> bytes:
    chunks: list[bytes] = []
    total = 0
    while True:
        chunk = await upload.read(256 * 1024)
        if not chunk:
            break
        total += len(chunk)
        if total > max_bytes:
            raise HTTPException(413, f"Tệp tải lên vượt quá giới hạn {max_bytes // (1024 * 1024)} MB.")
        chunks.append(chunk)
    return b"".join(chunks)


@app.post("/api/admin/assignments")
async def create_assignment(id: str = Form(...), title: str = Form(...), description: str = Form(""), dueAt: str = Form(""), maxAttempts: int = Form(0), version: int = Form(1),
                            file: UploadFile = File(...), authorization: str = Header(None)):
    need_admin(authorization)
    raw = await _read_upload_limited(file, MAX_PACKAGE_BYTES)
    with zipfile.ZipFile(io.BytesIO(raw)) as z:
        man = json.loads(z.read("manifest.json"))
        for n in z.namelist():                               # đưa đề + file mẫu ra thư mục đề dùng để chấm lại
            if n == "manifest.json" or n.endswith("/"):
                continue
            target = (man["examId"].replace("/", "_") + ".json") if n == "exam.json" else Path(n).name
            (DATA / "exams" / target).write_bytes(z.read(n))
    get_storage(DATA).put_bytes(f"packages/{id}.mospractice", raw, "application/octet-stream")
    db.execute("""INSERT INTO assignments(id,title,description,due_at,version,exam_id,signed,max_attempts,created)
                  VALUES(?,?,?,?,?,?,?,?,?) ON CONFLICT(id) DO UPDATE SET title=excluded.title, description=excluded.description,
                  due_at=excluded.due_at, version=excluded.version, exam_id=excluded.exam_id, signed=excluded.signed,
                  max_attempts=excluded.max_attempts""", (id, title, description, dueAt, version, man["examId"], 1 if man.get("signature") else 0, maxAttempts, datetime.utcnow().isoformat()))
    db.commit()
    return {"ok": True, "examId": man["examId"], "signed": bool(man.get("signature"))}


@app.post("/api/submissions")
async def submit(assignmentId: str = Form(...), studentId: str = Form(...), studentName: str = Form(""), className: str = Form(""), score: int = Form(0),
                 file: UploadFile = File(...), authorization: str = Header(None)):
    need_student(authorization)
    sub_key = f"{assignmentId}|{studentId.strip().lower()}"
    with _inflight_submits_lock:
        if sub_key in _inflight_submits:
            raise HTTPException(409, "Bài nộp của bạn đang được xử lý, vui lòng không bấm nộp hai lần.")
        _inflight_submits.add(sub_key)
    try:
        a = db.execute("select * from assignments where id=?", (assignmentId,)).fetchone()
        if not a:
            raise HTTPException(404, "Không có bài này")
        if a["due_at"] and datetime.fromisoformat(a["due_at"].replace("Z", "")) < datetime.utcnow():
            raise HTTPException(403, "Đã quá hạn nộp")
        count_row = db.execute("select count(*) AS n from submissions where assignment_id=? and student_id=?", (assignmentId, studentId)).fetchone()
        n = count_row["n"]
        if a["max_attempts"] and n >= a["max_attempts"]:
            raise HTTPException(403, f"Đã nộp đủ {a['max_attempts']} lần")
        raw = await _read_upload_limited(file, MAX_SUBMISSION_BYTES)
        await asyncio.to_thread(ensure_exam_cache, {"id": a["id"], "exam_id": a["exam_id"]})
        d = DATA / "submissions" / assignmentId / studentId
        d.mkdir(parents=True, exist_ok=True)
        path = d / f"{n + 1}.zip"
        path.write_bytes(raw)
        graded, note = await asyncio.to_thread(regrade, path)
        final = graded if graded is not None else score
        db.execute("insert into submissions(assignment_id,student_id,student_name,class_name,claimed,score,verified,attempt,file,created,note) values(?,?,?,?,?,?,?,?,?,?,?)",
                   (assignmentId, studentId, studentName, className, score, final, 1 if graded is not None else 0, n + 1, str(path), datetime.utcnow().isoformat(), note))
        db.commit()
        return {"ok": True, "score": final, "attempt": n + 1, "message": ("Đã chấm lại trên server" if graded is not None else "Đã nhận bài (chưa chấm lại)") + (f". {note}" if note else "")}
    finally:
        with _inflight_submits_lock:
            _inflight_submits.discard(sub_key)


def rows_for(aid):
    return [dict(r) for r in db.execute("select student_id, student_name, class_name, claimed, score, verified, attempt, created, note from submissions where assignment_id=? order by created", (aid,))]


@app.get("/api/leaderboard/{aid}")
def leaderboard(aid: str, authorization: str = Header(None)):
    need_student(authorization)
    cfg = _v2_db.fetchone("SELECT scoring_policy FROM assignment_configs WHERE assignment_id = ?", (aid,))
    policy = cfg["scoring_policy"] if cfg else "highest"
    grouped: dict[str, list[dict]] = {}
    for r in rows_for(aid):
        grouped.setdefault(r["student_id"], []).append(r)
    agg = []
    for sid, items in grouped.items():
        scores = [int(x["score"]) for x in items]
        val = scores[-1] if policy == "latest" else (round(sum(scores) / len(scores)) if policy == "average" else max(scores))
        last = items[-1]
        agg.append({"studentName": last["student_name"], "className": last["class_name"], "score": val, "created": last["created"]})
    top = sorted(agg, key=lambda r: (-r["score"], r["created"]))
    return [{"rank": i + 1, "studentName": r["studentName"], "className": r["className"], "score": r["score"]} for i, r in enumerate(top)]


@app.get("/api/admin/assignments/{aid}/results")
def results(aid: str, authorization: str = Header(None)):
    need_admin(authorization)
    return rows_for(aid)


@app.get("/api/admin/assignments/{aid}/results.csv")
def results_csv(aid: str, authorization: str = Header(None)):
    need_admin(authorization)
    rows = rows_for(aid)
    buf = io.StringIO()
    w = csv.writer(buf)
    w.writerow(["StudentId", "StudentName", "Class", "ClaimedScore", "Score", "RegradedOnServer", "Attempt", "SubmittedAt", "Notes"])
    for r in rows:
        w.writerow([r["student_id"], r["student_name"], r["class_name"], r["claimed"], r["score"], "yes" if r["verified"] else "no", r["attempt"], r["created"], r["note"]])
    return PlainTextResponse("\ufeff" + buf.getvalue(), media_type="text/csv; charset=utf-8")
