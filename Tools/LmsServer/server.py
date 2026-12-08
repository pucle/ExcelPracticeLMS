"""LMS tham chiếu cho Excel Practice (FastAPI + SQLite/Postgres).
Chạy:
  uvicorn server:app --host 0.0.0.0 --port 8000

Giữ nguyên toàn bộ hợp đồng HTTP cũ với add-in (/api/assignments, /api/submissions, /api/leaderboard, /api/publickey, /api/admin/assignments...)
và mở rộng thêm LMS v2 (/api/lms/*) + Live Game (/api/live/*, /ws/live/*) theo feature flags.
"""
import csv
import io
import json
import os
import shlex
import sqlite3
import zipfile
from datetime import datetime, timezone
from pathlib import Path

from fastapi import FastAPI, File, Form, Header, HTTPException, UploadFile
from fastapi.middleware.cors import CORSMiddleware
from fastapi.responses import FileResponse, PlainTextResponse

from auth import ensure_bootstrap_admin
from db import get_db
from grader_bridge import regrade_submission_detailed
from migrate import upgrade

DATA = Path(os.environ.get("LMS_DATA", "data"))
(DATA / "packages").mkdir(parents=True, exist_ok=True)
(DATA / "exams").mkdir(exist_ok=True)
(DATA / "submissions").mkdir(exist_ok=True)
ADMIN_TOKEN = os.environ.get("ADMIN_TOKEN", "")
STUDENT_TOKENS = {t for t in os.environ.get("STUDENT_TOKENS", "").split(",") if t}   # trống = ai có link cũng dùng được (chỉ nên dùng khi thử)
CLI = shlex.split(os.environ.get("EXPRACTICE_CLI", ""), posix=os.name != "nt") if os.environ.get("EXPRACTICE_CLI") else []

# Giữ bảng legacy cho hợp đồng cũ + chạy migration mở rộng
db = sqlite3.connect(DATA / "lms.db", check_same_thread=False)
db.row_factory = sqlite3.Row
db.executescript("""
create table if not exists assignments(id text primary key, title text, description text, due_at text, version integer, exam_id text, signed integer, max_attempts integer, created text);
create table if not exists submissions(id integer primary key autoincrement, assignment_id text, student_id text, student_name text, class_name text, claimed integer, score integer,
  verified integer, attempt integer, file text, created text, note text);
""")

# Khởi tạo schema mở rộng (có thể rollback qua migrate.py)
def init_runtime():
    global DATA
    DATA = Path(os.environ.get("LMS_DATA", "data"))
    (DATA / "packages").mkdir(parents=True, exist_ok=True)
    (DATA / "exams").mkdir(exist_ok=True)
    (DATA / "submissions").mkdir(exist_ok=True)
    v2_db = get_db(DATA)
    upgrade(v2_db)
    ensure_bootstrap_admin(v2_db)
    return v2_db


_v2_db = init_runtime()

app = FastAPI(title="Excel Practice LMS")


cors_origins = [
    origin.strip().rstrip("/")
    for origin in os.environ.get(
        "CORS_ORIGINS",
        "http://localhost:5173,http://127.0.0.1:5173"
    ).split(",")
    if origin.strip()
]

app.add_middleware(
    CORSMiddleware,
    allow_origins=cors_origins,
    allow_credentials=True,
    allow_methods=["*"],
    allow_headers=["*"],
)



def _flag_on(name: str, default: str = "true") -> bool:
    return os.environ.get(name, default).strip().lower() not in ("0", "false", "no", "off")


if _flag_on("ENABLE_LMS_V2", "true"):
    import lms_routes
    app.include_router(lms_routes.router)

if _flag_on("ENABLE_LIVE_GAME", "true"):
    import live_routes
    app.include_router(live_routes.router)


@app.get("/healthz")
def healthz():
    return {"ok": True, "serverNow": datetime.now(timezone.utc).isoformat()}


def need_admin(authorization):
    if not ADMIN_TOKEN or authorization != f"Bearer {ADMIN_TOKEN}":
        raise HTTPException(401, "Cần token giáo viên")


def need_student(authorization):
    if STUDENT_TOKENS and (authorization or "").removeprefix("Bearer ") not in STUDENT_TOKENS | {ADMIN_TOKEN}:
        raise HTTPException(401, "Token không hợp lệ")


def regrade(zip_path):
    """Chấm lại bằng excelpractice-cli (chạy được trên Linux/Windows, không cần Excel). Trả (điểm, ghi chú) hoặc (None, lý do)."""
    res = regrade_submission_detailed(Path(zip_path), DATA / "exams")
    if not res.get("verified"):
        return None, res.get("note", "Chấm lại thất bại")
    return res.get("regraded"), res.get("note", "")


@app.get("/api/assignments")
def list_assignments(studentId: str = "", authorization: str = Header(None)):
    need_student(authorization)
    out = []
    for a in db.execute("select * from assignments order by created desc"):
        mine = db.execute("select count(*) n, max(score) best from submissions where assignment_id=? and student_id=?", (a["id"], studentId)).fetchone() if studentId else None
        out.append({"id": a["id"], "title": a["title"], "description": a["description"], "dueAt": a["due_at"], "version": a["version"], "signed": bool(a["signed"]), "maxAttempts": a["max_attempts"],
                    "packageUrl": f"/api/assignments/{a['id']}/package", "myAttempts": mine["n"] if mine else 0, "myBestScore": mine["best"] if mine else None})
    return out


@app.get("/api/assignments/{aid}/package")
def package(aid: str, authorization: str = Header(None)):
    need_student(authorization)
    p = DATA / "packages" / f"{aid}.expractice"
    if not p.exists():
        raise HTTPException(404, "Không có bài này")
    return FileResponse(p, media_type="application/octet-stream", filename=f"{aid}.expractice")


@app.get("/api/publickey")
def publickey():
    p = DATA / "public.pem"
    if not p.exists():
        raise HTTPException(404, "Chưa cấu hình khoá công khai")
    return PlainTextResponse(p.read_text())


@app.post("/api/admin/assignments")
async def create_assignment(id: str = Form(...), title: str = Form(...), description: str = Form(""), dueAt: str = Form(""), maxAttempts: int = Form(0), version: int = Form(1),
                            file: UploadFile = File(...), authorization: str = Header(None)):
    need_admin(authorization)
    raw = await file.read()
    pkg = DATA / "packages" / f"{id}.expractice"
    pkg.write_bytes(raw)
    with zipfile.ZipFile(pkg) as z:
        man = json.loads(z.read("manifest.json"))
        for n in z.namelist():                               # đưa đề + file mẫu ra thư mục đề dùng để chấm lại
            if n == "manifest.json" or n.endswith("/"):
                continue
            target = (man["examId"].replace("/", "_") + ".json") if n == "exam.json" else Path(n).name
            (DATA / "exams" / target).write_bytes(z.read(n))
    db.execute("insert or replace into assignments values(?,?,?,?,?,?,?,?,?)", (id, title, description, dueAt, version, man["examId"], 1 if man.get("signature") else 0, maxAttempts, datetime.utcnow().isoformat()))
    db.commit()
    return {"ok": True, "examId": man["examId"], "signed": bool(man.get("signature"))}


@app.post("/api/submissions")
async def submit(assignmentId: str = Form(...), studentId: str = Form(...), studentName: str = Form(""), className: str = Form(""), score: int = Form(0),
                 file: UploadFile = File(...), authorization: str = Header(None)):
    need_student(authorization)
    a = db.execute("select * from assignments where id=?", (assignmentId,)).fetchone()
    if not a:
        raise HTTPException(404, "Không có bài này")
    if a["due_at"] and datetime.fromisoformat(a["due_at"].replace("Z", "")) < datetime.utcnow():
        raise HTTPException(403, "Đã quá hạn nộp")
    n = db.execute("select count(*) from submissions where assignment_id=? and student_id=?", (assignmentId, studentId)).fetchone()[0]
    if a["max_attempts"] and n >= a["max_attempts"]:
        raise HTTPException(403, f"Đã nộp đủ {a['max_attempts']} lần")
    d = DATA / "submissions" / assignmentId / studentId
    d.mkdir(parents=True, exist_ok=True)
    path = d / f"{n + 1}.zip"
    path.write_bytes(await file.read())
    graded, note = regrade(path)
    final = graded if graded is not None else score
    db.execute("insert into submissions(assignment_id,student_id,student_name,class_name,claimed,score,verified,attempt,file,created,note) values(?,?,?,?,?,?,?,?,?,?,?)",
               (assignmentId, studentId, studentName, className, score, final, 1 if graded is not None else 0, n + 1, str(path), datetime.utcnow().isoformat(), note))
    db.commit()
    return {"ok": True, "score": final, "attempt": n + 1, "message": ("Đã chấm lại trên server" if graded is not None else "Đã nhận bài (chưa chấm lại)") + (f". {note}" if note else "")}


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
