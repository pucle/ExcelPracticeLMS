"""Phase 6: Personalized Student / Self-Learner Dashboard & GMetrix Study Guide API.
- Personal dashboard per subject (latest score, accuracy, avg time/task vs 86s target, streak, exam-date study plan)
- Domain Radar, weak objectives (<60%, >=3 tasks), coverage gaps (<3 tasks), progress timeline, subtle badges
- Study Guide objective tree + targeted objective drill (Training/Testing) + Quick Review (weakest/stalest pool)
- Saved Tests & Completed Tests with one-click Review Missed Questions
"""
from __future__ import annotations

import json
import os
import uuid
from datetime import date, datetime, timedelta, timezone
from pathlib import Path
from typing import Any

from fastapi import APIRouter, Depends, HTTPException, Query
from pydantic import BaseModel, Field

from auth import require_user
from db import DbConn, get_db
from mos_objectives import (
    DEFAULT_TARGET_SEC_PER_TASK,
    MASTERY_MIN_SAMPLES,
    METRIC_DEFINITIONS,
    WEAK_MASTERY_THRESHOLD,
)

router = APIRouter(prefix="/api/student/analytics", tags=["student-analytics-phase6"])


def _db() -> DbConn:
    return get_db(Path(os.environ.get("LMS_DATA", "data")))


def _uid(user: dict) -> str:
    return str(user.get("id") or user.get("sub") or "")


def _compute_streak(iso_dates: list[str]) -> int:
    """Count consecutive active calendar days ending today or yesterday (UTC)."""
    days = sorted({d[:10] for d in iso_dates if len(d) >= 10}, reverse=True)
    if not days:
        return 0
    today = datetime.now(timezone.utc).date()
    try:
        first = date.fromisoformat(days[0])
    except ValueError:
        return 0
    if (today - first).days > 1:
        return 0
    streak = 1
    cur = first
    for s in days[1:]:
        try:
            d = date.fromisoformat(s)
        except ValueError:
            continue
        if (cur - d).days == 1:
            streak += 1
            cur = d
        elif (cur - d).days > 1:
            break
    return streak


@router.get("/dashboard")
def student_personal_dashboard(
    app: str = Query(default="excel"),
    user: dict = Depends(require_user),
):
    db = _db()
    uid = _uid(user)
    app_norm = app.strip().lower()
    if app_norm not in ("excel", "word", "powerpoint"):
        app_norm = "excel"

    # Profile (target exam date & target exams)
    prof = db.fetchone("SELECT * FROM user_profiles WHERE user_id = ?", (uid,))
    exam_date_str = str(prof["target_exam_date"] or "") if prof and "target_exam_date" in prof.keys() else ""
    days_left: int | None = None
    if exam_date_str:
        try:
            days_left = max(0, (date.fromisoformat(exam_date_str[:10]) - datetime.now(timezone.utc).date()).days)
        except ValueError:
            days_left = None

    completed = db.fetchall(
        """SELECT id, exam_id, exam_title, mode, score_1000, pass_threshold, passed,
                  earned_points, max_points, elapsed_seconds, snapshot_key, submitted_at
           FROM attempts
           WHERE user_id = ? AND app = ? AND status = 'submitted'
           ORDER BY submitted_at DESC LIMIT 30""",
        (uid, app_norm),
    )
    saved = db.fetchall(
        """SELECT id, exam_id, exam_title, mode, status, current_project_idx, current_task_idx,
                  elapsed_seconds, updated_at
           FROM attempts
           WHERE user_id = ? AND app = ? AND status IN ('in_progress', 'paused')
           ORDER BY updated_at DESC LIMIT 10""",
        (uid, app_norm),
    )

    # All-app activity dates for streak
    all_dates = db.fetchall(
        "SELECT submitted_at FROM attempts WHERE user_id = ? AND status = 'submitted' ORDER BY submitted_at DESC LIMIT 120",
        (uid,),
    )
    streak = _compute_streak([str(r["submitted_at"] or "") for r in all_dates])

    # Task-level average time for this subject
    tr_agg = db.fetchone(
        "SELECT COUNT(*) AS n, AVG(active_seconds) AS avg_sec FROM task_results WHERE user_id = ? AND app = ?",
        (uid, app_norm),
    )
    avg_sec_per_task = round(float(tr_agg["avg_sec"] or 0), 1) if tr_agg and tr_agg["n"] else 0.0

    # Objectives & Mastery
    objs = db.fetchall("SELECT * FROM mos_objectives WHERE app = ? ORDER BY domain_code, objective_code", (app_norm,))
    m_rows = db.fetchall("SELECT * FROM user_objective_mastery WHERE user_id = ? AND app = ?", (uid, app_norm))
    m_map = {str(r["objective_id"]): dict(r) for r in m_rows}

    domains: dict[str, dict[str, Any]] = {}
    weak: list[dict[str, Any]] = []
    gaps: list[dict[str, Any]] = []
    proficient_count = 0

    for o in objs:
        oid = str(o["id"])
        dtitle = str(o["domain_title"])
        mr = m_map.get(oid)
        tcnt = int(mr["task_count"]) if mr else 0
        wm = float(mr["weighted_mastery"]) if mr else 0.0
        dg = domains.setdefault(dtitle, {"domain": dtitle, "domainCode": o["domain_code"], "sumMastery": 0.0, "covered": 0, "total": 0})
        dg["total"] += 1
        if tcnt >= MASTERY_MIN_SAMPLES:
            dg["sumMastery"] += wm
            dg["covered"] += 1
            if wm >= WEAK_MASTERY_THRESHOLD * 100.0:
                proficient_count += 1
            else:
                weak.append({"objectiveId": oid, "titleVi": o["title_vi"], "domain": dtitle, "masteryPct": round(wm, 1), "taskCount": tcnt})
        else:
            gaps.append({"objectiveId": oid, "titleVi": o["title_vi"], "domain": dtitle, "taskCount": tcnt})

    radar = [
        {
            "domain": d["domain"],
            "domainCode": d["domainCode"],
            "masteryPct": round(d["sumMastery"] / d["covered"], 1) if d["covered"] else 0.0,
            "covered": d["covered"],
            "total": d["total"],
        }
        for d in sorted(domains.values(), key=lambda x: x["domainCode"])
    ]

    readiness_pct = round(proficient_count / len(objs) * 100.0, 1) if objs else 0.0
    latest_score = int(completed[0]["score_1000"] or 0) if completed else 0
    best_score = max((int(a["score_1000"] or 0) for a in completed), default=0)
    tot_e = sum(float(a["earned_points"] or 0) for a in completed)
    tot_m = sum(float(a["max_points"] or 0) for a in completed)
    accuracy_pct = round(tot_e / tot_m * 100.0, 1) if tot_m > 0 else 0.0

    # Professional badges
    badges: list[dict[str, str]] = []
    if streak >= 3:
        badges.append({"id": "streak_3", "label": f"Chuỗi {streak} ngày liên tiếp", "tone": "warn"})
    if best_score >= 700:
        badges.append({"id": "mos_pass", "label": "Đạt chuẩn MOS (≥ 700)", "tone": "ok"})
    if best_score >= 900:
        badges.append({"id": "mos_excel", "label": "Xuất sắc (≥ 900)", "tone": "ok"})
    if any(r["covered"] == r["total"] and r["masteryPct"] >= 70 for r in radar if r["total"] > 0):
        badges.append({"id": "domain_master", "label": "Hoàn thành trọn 1 Domain", "tone": "ok"})

    # Exam-date study plan
    remaining_objs = len(weak) + len(gaps)
    recommended_daily_tasks = max(3, min(15, round((remaining_objs * 3) / max(1, days_left or 14))))

    return {
        "app": app_norm,
        "summary": {
            "latestScore": latest_score,
            "bestScore": best_score,
            "accuracyPct": accuracy_pct,
            "avgSecondsPerTask": avg_sec_per_task,
            "targetSecondsPerTask": DEFAULT_TARGET_SEC_PER_TASK,
            "streakDays": streak,
            "readinessPct": readiness_pct,
            "proficientObjectives": proficient_count,
            "totalObjectives": len(objs),
            "completedCount": len(completed),
            "savedCount": len(saved),
        },
        "studyPlan": {
            "targetExamDate": exam_date_str,
            "daysLeft": days_left,
            "remainingObjectives": remaining_objs,
            "recommendedDailyTasks": recommended_daily_tasks,
            "nextFocus": [w["objectiveId"] for w in sorted(weak, key=lambda x: x["masteryPct"])[:3]]
                         or [g["objectiveId"] for g in gaps[:3]],
        },
        "badges": badges,
        "radar": radar,
        "weakObjectives": sorted(weak, key=lambda x: x["masteryPct"]),
        "gapObjectives": gaps,
        "progress": [
            {"id": a["id"], "examTitle": a["exam_title"], "score1000": int(a["score_1000"] or 0), "passed": bool(a["passed"]), "submittedAt": a["submitted_at"]}
            for a in reversed(completed[:15])
        ],
        "savedTests": [dict(s) for s in saved],
        "completedTests": [dict(c) for c in completed[:15]],
        "metrics": METRIC_DEFINITIONS,
    }


@router.get("/study-guide")
def student_study_guide(
    app: str = Query(default="excel"),
    user: dict = Depends(require_user),
):
    db = _db()
    uid = _uid(user)
    app_norm = app.strip().lower()
    if app_norm not in ("excel", "word", "powerpoint"):
        app_norm = "excel"

    objs = db.fetchall("SELECT * FROM mos_objectives WHERE app = ? ORDER BY domain_code, objective_code", (app_norm,))
    m_rows = db.fetchall("SELECT * FROM user_objective_mastery WHERE user_id = ? AND app = ?", (uid, app_norm))
    m_map = {str(r["objective_id"]): dict(r) for r in m_rows}

    tree: dict[str, dict[str, Any]] = {}
    for o in objs:
        oid = str(o["id"])
        dcode = str(o["domain_code"])
        dtitle = str(o["domain_title"])
        mr = m_map.get(oid)
        tcnt = int(mr["task_count"]) if mr else 0
        wm = round(float(mr["weighted_mastery"]), 1) if mr else 0.0
        status = "gap" if tcnt < MASTERY_MIN_SAMPLES else ("weak" if wm < WEAK_MASTERY_THRESHOLD * 100.0 else "ok")
        node = tree.setdefault(dcode, {"domainCode": dcode, "domainTitle": dtitle, "objectives": []})
        node["objectives"].append({
            "id": oid,
            "code": o["objective_code"],
            "titleVi": o["title_vi"],
            "titleEn": o["title_en"],
            "taskCount": tcnt,
            "masteryPct": wm,
            "status": status,
            "lastPracticedAt": (mr["last_practiced_at"] if mr else "") or "",
        })

    return {"app": app_norm, "domains": list(tree.values())}


class StartStudyGuideBody(BaseModel):
    app: str = "excel"
    mode: str = "training"  # training | testing
    objectiveId: str = ""   # empty = Quick Review from weakest/stalest objectives
    questionCount: int = Field(default=5, ge=3, le=35)
    restart: bool = False   # True = archive the active session and create a fresh one ("Làm mới")


@router.post("/study-guide/start")
def start_study_guide_session(body: StartStudyGuideBody, user: dict = Depends(require_user)):
    """Start a targeted Study Guide drill (for one objective or Quick Review from weakest pool)."""
    db = _db()
    uid = _uid(user)
    app_norm = body.app.strip().lower()
    if app_norm not in ("excel", "word", "powerpoint"):
        raise HTTPException(400, "Môn không hợp lệ")
    mode = "testing" if body.mode.strip().lower() == "testing" else "training"

    target_objs: list[str] = []
    if body.objectiveId.strip():
        target_objs = [body.objectiveId.strip().upper()]
        orow = db.fetchone("SELECT title_vi FROM mos_objectives WHERE id = ?", (target_objs[0],))
        oname = f" {orow['title_vi']}" if orow and orow["title_vi"] else ""
        title = f"Study Guide · {target_objs[0]}{oname} · {'Testing' if mode == 'testing' else 'Training'}"
    else:
        # Quick Review: prioritize weakest (<60%) then least practiced
        objs = db.fetchall("SELECT id FROM mos_objectives WHERE app = ? ORDER BY domain_code, objective_code", (app_norm,))
        m_rows = db.fetchall("SELECT objective_id, weighted_mastery, task_count FROM user_objective_mastery WHERE user_id = ? AND app = ?", (uid, app_norm))
        m_map = {str(r["objective_id"]): (float(r["weighted_mastery"] or 0), int(r["task_count"] or 0)) for r in m_rows}
        ranked = sorted(
            [str(o["id"]) for o in objs],
            key=lambda oid: (m_map.get(oid, (0.0, 0))[0] if m_map.get(oid, (0.0, 0))[1] >= 3 else 50.0, m_map.get(oid, (0.0, 0))[1]),
        )
        target_objs = ranked[:3]
        title = f"Quick Review ({body.questionCount} câu) — {app_norm.upper()}"

    # Stable idempotency key: Quick Review never depends on the (changing) weakest-objective ranking
    exam_key = f"sg_{app_norm}_{target_objs[0]}" if body.objectiveId.strip() else f"sg_{app_norm}_quick"
    # Idempotency: reuse existing active session for same user + app + mode + exam_key
    if body.restart:
        db.execute(
            "UPDATE attempts SET status = 'archived' WHERE user_id = ? AND app = ? AND mode = ? AND exam_id = ? AND status IN ('in_progress', 'paused')",
            (uid, app_norm, mode, exam_key),
        )
        db.commit()
    existing = db.fetchone(
        """SELECT id, exam_title, state_json FROM attempts
           WHERE user_id = ? AND app = ? AND mode = ? AND exam_id = ? AND status IN ('in_progress', 'paused')
           ORDER BY updated_at DESC LIMIT 1""",
        (uid, app_norm, mode, exam_key),
    )
    if existing:
        st_old = json.loads(existing["state_json"] or "{}")
        return {
            "attemptId": existing["id"],
            "app": app_norm,
            "mode": mode,
            "title": existing["exam_title"],
            "targetObjectives": st_old.get("studyGuideObjectives") or target_objs,
            "questionCount": int(st_old.get("questionCount") or body.questionCount),
            "reused": True,
        }

    aid = "att_" + uuid.uuid4().hex[:14]
    now = datetime.now(timezone.utc).isoformat()
    state = {"studyGuideObjectives": target_objs, "questionCount": int(body.questionCount), "flaggedTasks": [], "skippedTasks": []}
    db.execute(
        """INSERT INTO attempts(
               id, user_id, app, exam_id, exam_title, assignment_id, class_id,
               mode, status, current_project_idx, current_task_idx,
               score_1000, pass_threshold, passed, earned_points, max_points,
               elapsed_seconds, state_json, source_attempt_id, started_at, updated_at, submitted_at
           ) VALUES(?, ?, ?, ?, ?, '', '', ?, 'in_progress', 0, 0, 0, 700, 0, 0, 0, 0, ?, '', ?, ?, '')""",
        (aid, uid, app_norm, exam_key, title, mode, json.dumps(state, ensure_ascii=False), now, now),
    )
    db.commit()
    return {
        "attemptId": aid,
        "app": app_norm,
        "mode": mode,
        "title": title,
        "targetObjectives": target_objs,
        "questionCount": int(body.questionCount),
        "reused": False,
    }
