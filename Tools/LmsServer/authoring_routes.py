"""Phase 9: Authoring Studio API
- Versioned multi-app MOS exams (create, edit, revision history, fork, export/import)
- "Ghi lời giải" (Before/After OOXML diff auto-suggesting checks + anyOf wrapper)
- Auto-compose exam from Question/Sample Bank (by subject, objectives, count, shuffle)
- Deterministic Seed-based anti-cheat exam variants
- Flexible Assignment Windows (modes, open/close dates, max attempts, score visibility, review toggle)
- Item Analysis (difficulty index, blank/skip rate, avg active seconds, check failure diagnostics)
"""
from __future__ import annotations

import hashlib
import json
import random
import tempfile
import uuid
import zipfile
import xml.etree.ElementTree as ET
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

from fastapi import APIRouter, Depends, File, Form, HTTPException, Query, UploadFile
from pydantic import BaseModel

from auth import require_user

router = APIRouter(prefix="/api/authoring", tags=["authoring-phase9"])


def _db():
    import server
    return server._v2_db


def _uid(user: dict[str, Any]) -> str:
    return str(user.get("id") or user.get("sub") or "")


def _now_iso() -> str:
    return datetime.now(timezone.utc).isoformat()


def _require_author(user=Depends(require_user)):
    # Teachers, admins, and self-learners creating personal practice exams are all allowed;
    # class assignment windows remain teacher/admin only.
    return user


def _require_staff(user=Depends(require_user)):
    if user.get("role") not in ("admin", "teacher"):
        raise HTTPException(403, "Chỉ giáo viên hoặc quản trị viên mới có quyền thực hiện thao tác này.")
    return user


# ---------------------------------------------------------------------------
# 1. Versioned Exams, Revisions & Forking
# ---------------------------------------------------------------------------
class SaveExamReq(BaseModel):
    id: str | None = None
    app: str = "excel"
    office_version: str = "M365"
    title: str
    passing_score: int = 700
    duration_minutes: int = 50
    is_public: bool = False
    summary: str = "Cập nhật đề"
    exam: dict[str, Any]


@router.get("/exams")
def list_authoring_exams(app: str = Query("all"), user=Depends(_require_author)):
    db = _db()
    uid = _uid(user)
    is_staff = user.get("role") in ("admin", "teacher")
    sql = "SELECT id, owner_id, app, office_version, title, version, parent_exam_id, passing_score, duration_minutes, is_public, updated_at FROM authoring_exams WHERE (owner_id=? OR is_public=1)"
    params: list[Any] = [uid]
    if is_staff and user.get("role") == "admin":
        sql = "SELECT id, owner_id, app, office_version, title, version, parent_exam_id, passing_score, duration_minutes, is_public, updated_at FROM authoring_exams WHERE 1=1"
        params = []
    if app and app.lower() != "all":
        sql += " AND LOWER(app)=?"
        params.append(app.lower())
    sql += " ORDER BY updated_at DESC LIMIT 100"
    return {"items": db.fetchall(sql, tuple(params))}


@router.post("/exams")
def save_authoring_exam(req: SaveExamReq, user=Depends(_require_author)):
    db = _db()
    uid = _uid(user)
    now = _now_iso()
    app_norm = (req.app or "excel").strip().lower()
    if app_norm not in ("excel", "word", "powerpoint"):
        raise HTTPException(400, "Môn không hợp lệ.")
    exam_id = (req.id or "").strip() or f"ex_{app_norm}_{uuid.uuid4().hex[:8]}"
    existing = db.fetchone("SELECT * FROM authoring_exams WHERE id=?", (exam_id,))
    exam_payload = dict(req.exam or {})
    exam_payload.setdefault("id", exam_id)
    exam_payload["app"] = app_norm
    exam_payload["title"] = req.title.strip()
    exam_payload["durationMinutes"] = req.duration_minutes
    exam_payload["passingScore"] = req.passing_score
    exam_json_str = json.dumps(exam_payload, ensure_ascii=False)

    if existing:
        if existing["owner_id"] != uid and user.get("role") != "admin":
            raise HTTPException(403, "Bạn không có quyền sửa đề này (hãy dùng Nhân bản / Fork).")
        new_ver = int(existing["version"]) + 1
        db.execute(
            """UPDATE authoring_exams
               SET app=?, office_version=?, title=?, version=?, passing_score=?, duration_minutes=?, is_public=?, exam_json=?, updated_at=?
               WHERE id=?""",
            (app_norm, req.office_version, req.title.strip(), new_ver, req.passing_score, req.duration_minutes, 1 if req.is_public else 0, exam_json_str, now, exam_id),
        )
    else:
        new_ver = 1
        db.execute(
            """INSERT INTO authoring_exams
               (id, owner_id, app, office_version, title, version, parent_exam_id, passing_score, duration_minutes, is_public, exam_json, created_at, updated_at)
               VALUES (?, ?, ?, ?, ?, 1, '', ?, ?, ?, ?, ?, ?)""",
            (exam_id, uid, app_norm, req.office_version, req.title.strip(), req.passing_score, req.duration_minutes, 1 if req.is_public else 0, exam_json_str, now, now),
        )

    db.execute(
        """INSERT INTO authoring_exam_revisions (id, exam_id, version, editor_id, summary, exam_json, created_at)
           VALUES (?, ?, ?, ?, ?, ?, ?)""",
        (uuid.uuid4().hex[:12], exam_id, new_ver, uid, (req.summary or "").strip()[:240], exam_json_str, now),
    )
    db.commit()
    return {"id": exam_id, "version": new_ver, "app": app_norm, "title": req.title.strip(), "updated_at": now}


@router.get("/exams/{exam_id}/revisions")
def list_exam_revisions(exam_id: str, user=Depends(_require_author)):
    db = _db()
    rows = db.fetchall(
        "SELECT id, exam_id, version, editor_id, summary, created_at FROM authoring_exam_revisions WHERE exam_id=? ORDER BY version DESC LIMIT 50",
        (exam_id,),
    )
    return {"exam_id": exam_id, "items": rows}


@router.post("/exams/{exam_id}/fork")
def fork_exam(exam_id: str, user=Depends(_require_author)):
    db = _db()
    uid = _uid(user)
    src = db.fetchone("SELECT * FROM authoring_exams WHERE id=?", (exam_id,))
    if not src:
        raise HTTPException(404, "Không tìm thấy đề gốc để nhân bản.")
    if not src["is_public"] and src["owner_id"] != uid and user.get("role") != "admin":
        raise HTTPException(403, "Đề gốc đang ở chế độ riêng tư.")
    now = _now_iso()
    new_id = f"ex_{src['app']}_{uuid.uuid4().hex[:8]}"
    new_title = f"{src['title']} (Bản sao)"
    payload = json.loads(src["exam_json"])
    payload["id"] = new_id
    payload["title"] = new_title
    raw = json.dumps(payload, ensure_ascii=False)
    db.execute(
        """INSERT INTO authoring_exams
           (id, owner_id, app, office_version, title, version, parent_exam_id, passing_score, duration_minutes, is_public, exam_json, created_at, updated_at)
           VALUES (?, ?, ?, ?, ?, 1, ?, ?, ?, 0, ?, ?, ?)""",
        (new_id, uid, src["app"], src["office_version"], new_title, exam_id, src["passing_score"], src["duration_minutes"], raw, now, now),
    )
    db.execute(
        "INSERT INTO authoring_exam_revisions (id, exam_id, version, editor_id, summary, exam_json, created_at) VALUES (?, ?, 1, ?, ?, ?, ?)",
        (uuid.uuid4().hex[:12], new_id, uid, f"Nhân bản từ {exam_id}", raw, now),
    )
    db.commit()
    return {"id": new_id, "parent_exam_id": exam_id, "title": new_title, "version": 1}


# ---------------------------------------------------------------------------
# 2. "Ghi lời giải" — Before/After OOXML Diff Auto-Suggester (+ anyOf)
# ---------------------------------------------------------------------------
def _python_ooxml_diff(before_bytes: bytes, after_bytes: bytes, app: str) -> list[dict[str, Any]]:
    """Fast pure-Python OOXML diff mirroring Core/SolutionRecorder.cs so it works even without CLI invocation."""
    checks: list[dict[str, Any]] = []
    with tempfile.TemporaryDirectory() as td:
        bp = Path(td) / "before.bin"
        ap = Path(td) / "after.bin"
        bp.write_bytes(before_bytes)
        ap.write_bytes(after_bytes)
        with zipfile.ZipFile(bp, "r") as bz, zipfile.ZipFile(ap, "r") as az:
            def read_xml(z: zipfile.ZipFile, name: str):
                try:
                    return ET.fromstring(z.read(name))
                except Exception:
                    return None

            if app == "word":
                b_doc = read_xml(bz, "word/document.xml")
                a_doc = read_xml(az, "word/document.xml")
                if a_doc is not None:
                    b_land = any(el.attrib.get("{http://schemas.openxmlformats.org/wordprocessingml/2006/main}orient") == "landscape" for el in (b_doc.iter() if b_doc is not None else []))
                    a_land = any(el.attrib.get("{http://schemas.openxmlformats.org/wordprocessingml/2006/main}orient") == "landscape" for el in a_doc.iter())
                    if a_land and not b_land:
                        checks.append({"type": "wordPageSetup", "property": "orientation", "value": "landscape", "points": 1})
                    b_styles = {el.attrib.get("{http://schemas.openxmlformats.org/wordprocessingml/2006/main}val", "") for el in (b_doc.iter() if b_doc is not None else []) if el.tag.endswith("}pStyle")}
                    for el in a_doc.iter():
                        if el.tag.endswith("}pStyle"):
                            st = el.attrib.get("{http://schemas.openxmlformats.org/wordprocessingml/2006/main}val", "")
                            if st and st not in b_styles:
                                checks.append({"type": "wordParagraphStyle", "expected": st, "points": 1})
                                b_styles.add(st)
                    b_tbl = sum(1 for el in (b_doc.iter() if b_doc is not None else []) if el.tag.endswith("}tbl"))
                    a_tbl = sum(1 for el in a_doc.iter() if el.tag.endswith("}tbl"))
                    if a_tbl > b_tbl:
                        checks.append({"type": "wordTableExists", "property": "minRows", "value": "2", "points": 1})
                    if any("TOC" in (el.text or "").upper() for el in a_doc.iter() if el.tag.endswith("}instrText")):
                        checks.append({"type": "wordTocExists", "points": 1})
                a_set = read_xml(az, "word/settings.xml")
                b_set = read_xml(bz, "word/settings.xml")
                if a_set is not None and any(el.tag.endswith("}trackRevisions") for el in a_set.iter()) and not (b_set is not None and any(el.tag.endswith("}trackRevisions") for el in b_set.iter())):
                    checks.append({"type": "wordTrackChanges", "value": "true", "points": 1})

            elif app == "powerpoint":
                b_p = read_xml(bz, "ppt/presentation.xml")
                a_p = read_xml(az, "ppt/presentation.xml")
                b_cnt = sum(1 for el in (b_p.iter() if b_p is not None else []) if el.tag.endswith("}sldId"))
                a_cnt = sum(1 for el in (a_p.iter() if a_p is not None else []) if el.tag.endswith("}sldId"))
                if a_cnt != b_cnt and a_cnt > 0:
                    checks.append({"type": "pptSlideCount", "expected": str(a_cnt), "points": 1})
                for i in range(1, a_cnt + 1):
                    bs = read_xml(bz, f"ppt/slides/slide{i}.xml")
                    as_ = read_xml(az, f"ppt/slides/slide{i}.xml")
                    if as_ is None:
                        continue
                    if as_.attrib.get("show") == "0" and (bs is None or bs.attrib.get("show") != "0"):
                        checks.append({"type": "pptSlideHidden", "target": str(i), "value": "true", "points": 1})
                    if any(el.tag.endswith("}transition") for el in as_.iter()) and not (bs is not None and any(el.tag.endswith("}transition") for el in bs.iter())):
                        checks.append({"type": "pptTransition", "target": str(i), "expected": "fade", "points": 1})
                    if any(el.tag.endswith("}timing") for el in as_.iter()) and not (bs is not None and any(el.tag.endswith("}timing") for el in bs.iter())):
                        checks.append({"type": "pptAnimation", "target": str(i), "points": 1})

            else:
                # Excel diff: new tables, new charts, new sheets
                b_tables = {n for n in bz.namelist() if n.startswith("xl/tables/table")}
                a_tables = {n for n in az.namelist() if n.startswith("xl/tables/table")}
                for t in sorted(a_tables - b_tables):
                    tdoc = read_xml(az, t)
                    tname = (tdoc.attrib.get("displayName") or tdoc.attrib.get("name") or "Table1") if tdoc is not None else "Table1"
                    checks.append({"type": "tableExists", "expected": tname, "points": 1})
                b_charts = sum(1 for n in bz.namelist() if n.startswith("xl/charts/chart"))
                a_charts = sum(1 for n in az.namelist() if n.startswith("xl/charts/chart"))
                if a_charts > b_charts:
                    checks.append({"type": "chartExists", "points": 1})
                b_wb = read_xml(bz, "xl/workbook.xml")
                a_wb = read_xml(az, "xl/workbook.xml")
                b_sh = {el.attrib.get("name", "") for el in (b_wb.iter() if b_wb is not None else []) if el.tag.endswith("}sheet")}
                for el in (a_wb.iter() if a_wb is not None else []):
                    if el.tag.endswith("}sheet"):
                        nm = el.attrib.get("name", "")
                        if nm and nm not in b_sh:
                            checks.append({"type": "sheetExists", "sheet": nm, "points": 1})
    return checks


@router.post("/diff-suggest")
async def diff_suggest_checks(
    app: str = Form("excel"),
    wrap_any_of: bool = Form(False),
    before_file: UploadFile = File(...),
    after_file: UploadFile = File(...),
    user=Depends(_require_author),
):
    b_bytes = await before_file.read()
    a_bytes = await after_file.read()
    try:
        suggested = _python_ooxml_diff(b_bytes, a_bytes, (app or "excel").strip().lower())
    except zipfile.BadZipFile:
        raise HTTPException(400, "File tải lên không phải định dạng Office OOXML hợp lệ (.xlsx / .docx / .pptx).")
    if wrap_any_of and len(suggested) > 1:
        suggested = [{"type": "anyOf", "points": 1, "checks": suggested}]
    return {"app": app, "count": len(suggested), "checks": suggested}


# ---------------------------------------------------------------------------
# 3. Question Bank Auto-Compose & Deterministic Seed Variant
# ---------------------------------------------------------------------------
class ComposeExamReq(BaseModel):
    app: str = "excel"
    title: str = "Đề luyện tập tổng hợp"
    objectives: list[str] = []
    task_count: int = 10
    duration_minutes: int = 30
    passing_score: int = 700
    shuffle: bool = True
    seed: str = ""


@router.post("/compose")
def compose_exam_from_bank(req: ComposeExamReq, user=Depends(_require_author)):
    app_norm = (req.app or "excel").strip().lower()
    samples_dir = Path(__file__).resolve().parent.parent.parent / "AddIn" / "Exams" / "Samples"
    pool: list[tuple[dict[str, Any], dict[str, Any]]] = []
    if samples_dir.exists():
        for jf in sorted(samples_dir.glob("*.json")):
            try:
                ex = json.loads(jf.read_text(encoding="utf-8"))
                if (ex.get("app") or "excel").lower() != app_norm:
                    continue
                for proj in ex.get("projects") or []:
                    for t in proj.get("tasks") or []:
                        obj = t.get("objective")
                        obj_id = obj.get("objectiveId", "") if isinstance(obj, dict) else str(obj or "")
                        if req.objectives and not any(o.lower() in obj_id.lower() for o in req.objectives):
                            continue
                        pool.append((proj, t))
            except Exception:
                continue

    if req.shuffle:
        rng = random.Random(req.seed or uuid.uuid4().hex)
        rng.shuffle(pool)

    chosen = pool[: max(1, min(req.task_count, len(pool)))]
    by_proj: dict[str, dict[str, Any]] = {}
    for proj, task in chosen:
        pid = proj["id"]
        if pid not in by_proj:
            by_proj[pid] = {
                "id": pid,
                "title": proj.get("title", pid),
                "template": proj.get("template", ""),
                "workbook": proj.get("workbook"),
                "tasks": [],
            }
        by_proj[pid]["tasks"].append(task)

    composed = {
        "id": f"composed_{app_norm}_{uuid.uuid4().hex[:6]}",
        "title": req.title,
        "app": app_norm,
        "durationMinutes": req.duration_minutes,
        "passingScore": req.passing_score,
        "projects": list(by_proj.values()),
    }
    return {"exam": composed, "task_count": sum(len(p["tasks"]) for p in composed["projects"])}


class SeedVariantReq(BaseModel):
    exam: dict[str, Any]
    student_seed: str


@router.post("/seed-variant")
def generate_seed_variant(req: SeedVariantReq, user=Depends(_require_author)):
    seed = (req.student_seed or "default").strip()
    digest = hashlib.sha256(seed.encode("utf-8")).digest()
    mult = 2 + (digest[0] % 4)  # deterministic integer multiplier 2..5
    clone = json.loads(json.dumps(req.exam))
    clone["id"] = f"{clone.get('id', 'exam')}__seed_{''.join(c for c in seed.lower() if c.isalnum())[:10]}"

    def scale_checks(chks: list[dict[str, Any]]):
        for c in chks:
            if c.get("type") == "cellValue" and c.get("expected") is not None:
                try:
                    c["expected"] = str(round(float(c["expected"]) * mult, 4)).rstrip("0").rstrip(".")
                except Exception:
                    pass
            if isinstance(c.get("checks"), list):
                scale_checks(c["checks"])

    for p in clone.get("projects") or []:
        wb = p.get("workbook")
        if isinstance(wb, dict):
            for sh in wb.get("sheets") or []:
                for blk in sh.get("blocks") or []:
                    for row in blk.get("rows") or []:
                        for idx, val in enumerate(row):
                            if isinstance(val, (int, float)) and not isinstance(val, bool):
                                row[idx] = round(val * mult, 4)
        for t in p.get("tasks") or []:
            scale_checks(t.get("checks") or [])

    return {"seed": seed, "multiplier": mult, "exam": clone}


# ---------------------------------------------------------------------------
# 4. Flexible Assignment Windows (Open/Close, Modes, Attempts, Visibility)
# ---------------------------------------------------------------------------
class AssignmentWindowReq(BaseModel):
    class_id: str = ""
    allowed_modes: str = "both"  # training | testing | both
    time_limit_minutes: int = 50
    max_attempts: int = 0
    open_at: str = ""
    close_at: str = ""
    score_visibility: str = "immediate"  # immediate | after_close | manual
    allow_review: bool = True


@router.put("/assignments/{assignment_id}/window")
def upsert_assignment_window(assignment_id: str, req: AssignmentWindowReq, user=Depends(_require_staff)):
    if req.allowed_modes not in ("training", "testing", "both"):
        raise HTTPException(400, "allowed_modes phải là training | testing | both.")
    if req.score_visibility not in ("immediate", "after_close", "manual"):
        raise HTTPException(400, "score_visibility phải là immediate | after_close | manual.")
    db = _db()
    now = _now_iso()
    db.execute(
        """INSERT OR REPLACE INTO assignment_windows
           (assignment_id, owner_id, class_id, allowed_modes, time_limit_minutes, max_attempts, open_at, close_at, score_visibility, allow_review, updated_at)
           VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)""",
        (assignment_id, _uid(user), req.class_id, req.allowed_modes, req.time_limit_minutes, req.max_attempts, req.open_at, req.close_at, req.score_visibility, 1 if req.allow_review else 0, now),
    )
    db.commit()
    return {"ok": True, "assignment_id": assignment_id, "updated_at": now}


@router.get("/assignments/{assignment_id}/window")
def get_assignment_window(assignment_id: str, user=Depends(require_user)):
    db = _db()
    row = db.fetchone("SELECT * FROM assignment_windows WHERE assignment_id=?", (assignment_id,))
    if not row:
        return {"assignment_id": assignment_id, "allowed_modes": "both", "time_limit_minutes": 50, "max_attempts": 0, "score_visibility": "immediate", "allow_review": True}
    return {**row, "allow_review": bool(row.get("allow_review"))}


# ---------------------------------------------------------------------------
# 5. Item Analysis (Exam Quality Diagnostics for Teachers)
# ---------------------------------------------------------------------------
@router.get("/exams/{exam_id}/item-analysis")
def get_exam_item_analysis(exam_id: str, user=Depends(_require_staff)):
    db = _db()
    rows = db.fetchall(
        """SELECT task_id,
                  MAX(objective_id) AS objective_id,
                  COUNT(*) AS total_responses,
                  SUM(CASE WHEN passed = 1 THEN 1 ELSE 0 END) AS passed_count,
                  SUM(CASE WHEN earned_points = 0 AND active_seconds < 3 THEN 1 ELSE 0 END) AS blank_count,
                  AVG(active_seconds) AS avg_seconds,
                  AVG(CASE WHEN max_points > 0 THEN (earned_points * 100.0 / max_points) ELSE 0 END) AS avg_accuracy
           FROM task_results
           WHERE exam_id = ?
           GROUP BY task_id
           ORDER BY avg_accuracy ASC""",
        (exam_id,),
    )
    items = []
    for r in rows:
        tot = max(1, int(r.get("total_responses") or 0))
        pass_rate = round(int(r.get("passed_count") or 0) * 100.0 / tot, 1)
        blank_rate = round(int(r.get("blank_count") or 0) * 100.0 / tot, 1)
        flags: list[str] = []
        if pass_rate < 25.0:
            flags.append("Quá khó (<25%)")
        elif pass_rate > 95.0:
            flags.append("Quá dễ (>95%)")
        if blank_rate > 30.0:
            flags.append("Bỏ trống cao (>30%)")
        items.append({
            "task_id": r["task_id"],
            "objective_id": r.get("objective_id") or "",
            "total_responses": int(r.get("total_responses") or 0),
            "pass_rate_pct": pass_rate,
            "blank_rate_pct": blank_rate,
            "avg_accuracy_pct": round(float(r.get("avg_accuracy") or 0), 1),
            "avg_seconds": round(float(r.get("avg_seconds") or 0), 1),
            "flags": flags,
        })
    return {"exam_id": exam_id, "task_count": len(items), "items": items}


# ---------------------------------------------------------------------------
# 6. Phase 5: Subject Classification Inbox, Batch Confirmation & Subject Validator
# ---------------------------------------------------------------------------
_EXAM_CODE_BY_APP = {"excel": "MO-210", "word": "MO-110", "powerpoint": "MO-310", "unclassified": ""}


def _suggest_subject(title: str, topic_tag: str = "", raw_blob: str = "") -> tuple[str, str]:
    text = f"{title} {topic_tag} {raw_blob}".lower()
    if any(k in text for k in ("mo-110", "mo110", "wordparagraph", "wordtable", "wordpage", "wordtoc", "track changes", "heading 1", "microsoft word", "docx")):
        return "word", "Phát hiện từ khóa/check đặc trưng của Word (MO-110)"
    if any(k in text for k in ("mo-310", "mo310", "pptslide", "ppttransition", "pptanimation", "slide master", "powerpoint", "pptx", "widescreen")):
        return "powerpoint", "Phát hiện từ khóa/check đặc trưng của PowerPoint (MO-310)"
    if any(k in text for k in ("mo-210", "mo210", "formulauses", "cellvalue", "vlookup", "xlookup", "sumif", "pivot", "excel", "xlsx", "worksheet")):
        return "excel", "Phát hiện từ khóa/check đặc trưng của Excel (MO-210)"
    return "unclassified", "Chưa đủ dấu hiệu rõ ràng — đưa vào hộp 'Chưa phân loại' để xác nhận"


@router.get("/classification/map")
def get_subject_classification_map(user=Depends(_require_author)):
    db = _db()
    rows = db.fetchall("SELECT entity_type, entity_id, app, exam_code, status FROM subject_classifications")
    out: dict[str, dict[str, dict[str, str]]] = {"question": {}, "exam_set": {}, "authoring_exam": {}}
    for r in rows:
        et = r["entity_type"]
        if et in out:
            out[et][r["entity_id"]] = {
                "app": r["app"],
                "exam_code": r["exam_code"],
                "status": r["status"],
            }
    return out


@router.get("/classification/inbox")
def get_classification_inbox(user=Depends(_require_author)):
    db = _db()
    existing = {
        (r["entity_type"], r["entity_id"]): r
        for r in db.fetchall("SELECT entity_type, entity_id, app, status FROM subject_classifications")
    }
    inbox: list[dict[str, Any]] = []

    for q in db.fetchall("SELECT id, title, topic_tag, q_type, payload_json FROM questions ORDER BY created_at DESC LIMIT 300"):
        rec = existing.get(("question", q["id"]))
        cur_app = rec["app"] if rec else "excel"
        cur_status = rec["status"] if rec else "unconfirmed"
        sug_app, reason = _suggest_subject(q["title"], q.get("topic_tag") or "", q.get("payload_json") or "")
        if cur_app == "unclassified" or cur_status != "confirmed" or (sug_app != "unclassified" and sug_app != cur_app):
            inbox.append({
                "entity_type": "question",
                "id": q["id"],
                "title": q["title"],
                "current_app": cur_app,
                "suggested_app": sug_app if sug_app != "unclassified" else "excel",
                "status": "unclassified" if sug_app == "unclassified" and cur_status != "confirmed" else "needs_review",
                "reason": reason,
            })

    for s in db.fetchall("SELECT id, title, description, settings_json FROM exam_sets ORDER BY created_at DESC LIMIT 200"):
        rec = existing.get(("exam_set", s["id"]))
        cur_app = rec["app"] if rec else "excel"
        cur_status = rec["status"] if rec else "unconfirmed"
        sug_app, reason = _suggest_subject(s["title"], s.get("description") or "", s.get("settings_json") or "")
        if cur_app == "unclassified" or cur_status != "confirmed" or (sug_app != "unclassified" and sug_app != cur_app):
            inbox.append({
                "entity_type": "exam_set",
                "id": s["id"],
                "title": s["title"],
                "current_app": cur_app,
                "suggested_app": sug_app if sug_app != "unclassified" else "excel",
                "status": "unclassified" if sug_app == "unclassified" and cur_status != "confirmed" else "needs_review",
                "reason": reason,
            })

    return {"count": len(inbox), "items": inbox}


class ClassifyBatchItem(BaseModel):
    entity_type: str
    id: str
    app: str
    suggested_app: str = ""


class ClassifyBatchReq(BaseModel):
    items: list[ClassifyBatchItem]


@router.post("/classification/confirm")
def confirm_classification_batch(req: ClassifyBatchReq, user=Depends(_require_author)):
    db = _db()
    now = _utc()
    confirmed = 0
    for it in req.items:
        et = it.entity_type if it.entity_type in ("question", "exam_set", "authoring_exam") else "question"
        new_app = it.app.strip().lower()
        if new_app not in ("excel", "word", "powerpoint", "unclassified"):
            continue
        code = _EXAM_CODE_BY_APP[new_app]
        status = "unclassified" if new_app == "unclassified" else "confirmed"
        prev = db.fetchone(
            "SELECT app FROM subject_classifications WHERE entity_type = ? AND entity_id = ?",
            (et, it.id),
        )
        old_app = prev["app"] if prev else "excel"
        if prev:
            db.execute(
                """UPDATE subject_classifications
                   SET app = ?, exam_code = ?, status = ?, suggested_app = ?, updated_by = ?, updated_at = ?
                   WHERE entity_type = ? AND entity_id = ?""",
                (new_app, code, status, it.suggested_app, user["id"], now, et, it.id),
            )
        else:
            db.execute(
                """INSERT INTO subject_classifications
                   (entity_type, entity_id, app, exam_code, status, suggested_app, updated_by, updated_at)
                   VALUES (?, ?, ?, ?, ?, ?, ?, ?)""",
                (et, it.id, new_app, code, status, it.suggested_app, user["id"], now),
            )
        db.execute(
            """INSERT INTO subject_classification_log
               (id, entity_type, entity_id, old_app, new_app, suggested_app, confirmed_by, created_at)
               VALUES (?, ?, ?, ?, ?, ?, ?, ?)""",
            (f"scl_{uuid.uuid4().hex[:10]}", et, it.id, old_app, new_app, it.suggested_app, user["id"], now),
        )
        confirmed += 1
    return {"confirmed": confirmed}


class ValidateExamReq(BaseModel):
    app: str
    title: str = ""
    exam: dict[str, Any] = {}


@router.post("/validate")
def validate_authoring_exam(req: ValidateExamReq, user=Depends(_require_author)):
    app_norm = (req.app or "").strip().lower()
    errors: list[str] = []
    warnings: list[str] = []
    if app_norm not in ("excel", "word", "powerpoint"):
        errors.append("Môn thi (app) bắt buộc phải là excel, word hoặc powerpoint.")
    if not (req.title or req.exam.get("title") or "").strip():
        errors.append("Thiếu tiêu đề đề thi.")

    projects = req.exam.get("projects") or []
    if not projects:
        warnings.append("Đề hiện chưa có project/câu hỏi nào (có thể ghép tự động hoặc ghi lời giải).")

    for p_idx, proj in enumerate(projects, 1):
        for t_idx, task in enumerate(proj.get("tasks") or [], 1):
            for chk in task.get("checks") or []:
                ctype = str(chk.get("type") or "")
                low = ctype.lower()
                if app_norm == "excel" and (low.startswith("word") or low.startswith("ppt")):
                    errors.append(f"Project {p_idx} Câu {t_idx}: check '{ctype}' không thuộc môn Excel.")
                elif app_norm == "word" and (low.startswith("ppt") or low in ("formulauses", "cellvalue", "tableexists", "chartproperty")):
                    errors.append(f"Project {p_idx} Câu {t_idx}: check '{ctype}' không thuộc môn Word.")
                elif app_norm == "powerpoint" and (low.startswith("word") or low in ("formulauses", "cellvalue", "tableexists", "chartproperty")):
                    errors.append(f"Project {p_idx} Câu {t_idx}: check '{ctype}' không thuộc môn PowerPoint.")

    return {"valid": len(errors) == 0, "app": app_norm, "errors": errors, "warnings": warnings}
