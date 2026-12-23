"""Phase 4: GMetrix-grade Attempt Lifecycle, Saved/Completed Tests, Active Time,
Incremental Rollups (user_objective_mastery, class_objective_stats, exam_stats),
and Review Missed Questions API.
"""
from __future__ import annotations

import json
import os
import uuid
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

from fastapi import APIRouter, Depends, HTTPException, Query
from pydantic import BaseModel, Field

from auth import require_user
from db import DbConn, get_db
from mos_objectives import (
    DEFAULT_TARGET_SEC_PER_TASK,
    METRIC_DEFINITIONS,
    clamp_active_duration,
    compute_recency_weighted_mastery,
    normalize_objective,
)
from storage import build_object_key, get_storage

router = APIRouter(tags=["attempts-phase4"])


def _db() -> DbConn:
    data_dir = Path(os.environ.get("LMS_DATA", "data"))
    return get_db(data_dir)


def _now_iso() -> str:
    return datetime.now(timezone.utc).isoformat()


def _recompute_user_mastery(db: DbConn, user_id: str, app: str, objective_id: str) -> dict[str, Any]:
    """Incrementally recompute one (user_id, app, objective_id) row in user_objective_mastery."""
    if not objective_id:
        return {}
    rows = db.fetchall(
        """SELECT earned_points, max_points, passed, active_seconds, created_at
           FROM task_results
           WHERE user_id = ? AND app = ? AND objective_id = ?
           ORDER BY created_at DESC LIMIT 50""",
        (user_id, app, objective_id),
    )
    if not rows:
        return {}
    ratios = [
        (float(r["earned_points"]) / float(r["max_points"])) if float(r["max_points"]) > 0 else (1.0 if r["passed"] else 0.0)
        for r in rows
    ]
    m = compute_recency_weighted_mastery(ratios)
    task_count = len(rows)
    passed_count = sum(1 for r in rows if int(r["passed"] or 0) == 1)
    total_earned = sum(float(r["earned_points"] or 0) for r in rows)
    total_max = sum(float(r["max_points"] or 0) for r in rows)
    avg_sec = round(sum(float(r["active_seconds"] or 0) for r in rows) / task_count, 2)
    weighted_pct = round(m["masteryScore"] * 100.0, 2)
    last_at = str(rows[0]["created_at"] or _now_iso())

    existing = db.fetchone(
        "SELECT user_id FROM user_objective_mastery WHERE user_id = ? AND app = ? AND objective_id = ?",
        (user_id, app, objective_id),
    )
    if existing:
        db.execute(
            """UPDATE user_objective_mastery
               SET task_count=?, passed_count=?, total_earned=?, total_max=?, weighted_mastery=?, avg_seconds=?, last_practiced_at=?
               WHERE user_id=? AND app=? AND objective_id=?""",
            (task_count, passed_count, total_earned, total_max, weighted_pct, avg_sec, last_at, user_id, app, objective_id),
        )
    else:
        db.execute(
            """INSERT INTO user_objective_mastery(user_id, app, objective_id, task_count, passed_count, total_earned, total_max, weighted_mastery, avg_seconds, last_practiced_at)
               VALUES(?, ?, ?, ?, ?, ?, ?, ?, ?, ?)""",
            (user_id, app, objective_id, task_count, passed_count, total_earned, total_max, weighted_pct, avg_sec, last_at),
        )
    return {
        "objectiveId": objective_id,
        "taskCount": task_count,
        "passedCount": passed_count,
        "weightedMasteryPct": weighted_pct,
        "avgSeconds": avg_sec,
        **m,
    }


def _recompute_class_objective_stats(db: DbConn, class_id: str, app: str, objective_id: str) -> None:
    if not class_id or not objective_id:
        return
    rows = db.fetchall(
        """SELECT DISTINCT a.user_id, uom.weighted_mastery
           FROM attempts a
           JOIN user_objective_mastery uom ON uom.user_id = a.user_id AND uom.app = a.app
           WHERE a.class_id = ? AND a.app = ? AND uom.objective_id = ?""",
        (class_id, app, objective_id),
    )
    if not rows:
        return
    student_count = len(rows)
    pass_count = sum(1 for r in rows if float(r["weighted_mastery"] or 0) >= 60.0)
    avg_mastery = round(sum(float(r["weighted_mastery"] or 0) for r in rows) / student_count, 2)
    now = _now_iso()
    existing = db.fetchone(
        "SELECT class_id FROM class_objective_stats WHERE class_id = ? AND app = ? AND objective_id = ?",
        (class_id, app, objective_id),
    )
    if existing:
        db.execute(
            """UPDATE class_objective_stats
               SET student_count=?, pass_count=?, avg_mastery=?, updated_at=?
               WHERE class_id=? AND app=? AND objective_id=?""",
            (student_count, pass_count, avg_mastery, now, class_id, app, objective_id),
        )
    else:
        db.execute(
            """INSERT INTO class_objective_stats(class_id, app, objective_id, student_count, pass_count, avg_mastery, updated_at)
               VALUES(?, ?, ?, ?, ?, ?, ?)""",
            (class_id, app, objective_id, student_count, pass_count, avg_mastery, now),
        )


def _recompute_exam_stats(db: DbConn, exam_id: str, app: str) -> None:
    if not exam_id:
        return
    agg = db.fetchone(
        """SELECT COUNT(*) AS n,
                  COALESCE(SUM(CASE WHEN passed = 1 THEN 1 ELSE 0 END), 0) AS pass_count,
                  COALESCE(AVG(score_1000), 0) AS avg_score,
                  COALESCE(AVG(elapsed_seconds), 0) AS avg_sec
           FROM attempts
           WHERE exam_id = ? AND status = 'submitted'""",
        (exam_id,),
    )
    if not agg or int(agg.get("n") or 0) == 0:
        return
    n = int(agg["n"])
    pass_count = int(agg["pass_count"])
    avg_score = round(float(agg["avg_score"] or 0), 2)
    avg_sec = round(float(agg["avg_sec"] or 0), 2)
    now = _now_iso()
    existing = db.fetchone("SELECT exam_id FROM exam_stats WHERE exam_id = ?", (exam_id,))
    if existing:
        db.execute(
            """UPDATE exam_stats
               SET app=?, attempt_count=?, pass_count=?, avg_score_1000=?, avg_seconds=?, updated_at=?
               WHERE exam_id=?""",
            (app, n, pass_count, avg_score, avg_sec, now, exam_id),
        )
    else:
        db.execute(
            """INSERT INTO exam_stats(exam_id, app, attempt_count, pass_count, avg_score_1000, avg_seconds, updated_at)
               VALUES(?, ?, ?, ?, ?, ?, ?)""",
            (exam_id, app, n, pass_count, avg_score, avg_sec, now),
        )


class StartAttemptBody(BaseModel):
    app: str = "excel"
    examId: str
    examTitle: str = ""
    assignmentId: str = ""
    classId: str = ""
    mode: str = "training"  # training | testing | assignment | practice | exam | live
    passThreshold: int = Field(default=700, ge=0, le=1000)
    taskIds: list[str] = Field(default_factory=list)  # Optional filter for Study Guide / Review Missed
    sourceAttemptId: str = ""


class SaveStateBody(BaseModel):
    status: str = "paused"  # in_progress | paused
    currentProjectIdx: int = 0
    currentTaskIdx: int = 0
    elapsedSeconds: float = 0
    flaggedTasks: list[str] = Field(default_factory=list)
    skippedTasks: list[str] = Field(default_factory=list)
    extra: dict[str, Any] = Field(default_factory=dict)


class CheckDetail(BaseModel):
    type: str = ""
    passed: bool = False
    earned: float = 0
    maxPoints: float = 1
    message: str = ""


class SubmitTaskBody(BaseModel):
    projectId: str = "p1"
    objective: Any = ""
    earnedPoints: float = 0
    maxPoints: float = 1
    checks: list[CheckDetail] = Field(default_factory=list)
    activeSeconds: float = 0
    usedHint: bool = False
    flagged: bool = False
    skipped: bool = False


class FinishAttemptBody(BaseModel):
    elapsedSeconds: float | None = None
    snapshotKey: str = ""


@router.get("/api/mos/objectives")
def list_mos_objectives(app: str | None = Query(default=None)):
    db = _db()
    if app:
        rows = db.fetchall(
            "SELECT * FROM mos_objectives WHERE app = ? ORDER BY domain_code, objective_code",
            (app.strip().lower(),),
        )
    else:
        rows = db.fetchall("SELECT * FROM mos_objectives ORDER BY app, domain_code, objective_code")
    return {
        "objectives": [dict(r) for r in rows],
        "targetSecondsPerTask": DEFAULT_TARGET_SEC_PER_TASK,
        "metrics": METRIC_DEFINITIONS,
    }


@router.post("/api/attempts/start")
def start_attempt(body: StartAttemptBody, user: dict = Depends(require_user)):
    db = _db()
    app = body.app.strip().lower()
    if app not in ("excel", "word", "powerpoint"):
        raise HTTPException(400, "Môn không hợp lệ (excel | word | powerpoint)")
    mode = body.mode.strip().lower()
    if mode not in ("training", "testing", "assignment", "practice", "exam", "live"):
        raise HTTPException(400, "Chế độ thi không hợp lệ")

    aid = "att_" + uuid.uuid4().hex[:14]
    now = _now_iso()
    state = {"taskIds": body.taskIds, "flaggedTasks": [], "skippedTasks": []}
    db.execute(
        """INSERT INTO attempts(
               id, user_id, app, exam_id, exam_title, assignment_id, class_id,
               mode, status, current_project_idx, current_task_idx,
               score_1000, pass_threshold, passed, earned_points, max_points,
               elapsed_seconds, state_json, source_attempt_id, started_at, updated_at, submitted_at
           ) VALUES(?, ?, ?, ?, ?, ?, ?, ?, 'in_progress', 0, 0, 0, ?, 0, 0, 0, 0, ?, ?, ?, ?, '')""",
        (
            aid, user["id"], app, body.examId, body.examTitle or body.examId,
            body.assignmentId, body.classId, mode, int(body.passThreshold),
            json.dumps(state, ensure_ascii=False), body.sourceAttemptId, now, now,
        ),
    )
    db.commit()
    return {
        "attemptId": aid,
        "app": app,
        "examId": body.examId,
        "mode": mode,
        "status": "in_progress",
        "passThreshold": int(body.passThreshold),
        "taskIds": body.taskIds,
        "startedAt": now,
    }


@router.get("/api/attempts/saved")
def list_saved_attempts(app: str | None = None, user: dict = Depends(require_user)):
    db = _db()
    if app:
        rows = db.fetchall(
            """SELECT * FROM attempts
               WHERE user_id = ? AND app = ? AND status IN ('in_progress', 'paused')
               ORDER BY updated_at DESC""",
            (user["id"], app.strip().lower()),
        )
    else:
        rows = db.fetchall(
            """SELECT * FROM attempts
               WHERE user_id = ? AND status IN ('in_progress', 'paused')
               ORDER BY updated_at DESC""",
            (user["id"],),
        )
    return {"items": [dict(r) for r in rows]}


@router.get("/api/attempts/completed")
def list_completed_attempts(app: str | None = None, limit: int = 50, user: dict = Depends(require_user)):
    db = _db()
    lim = max(1, min(200, int(limit)))
    if app:
        rows = db.fetchall(
            """SELECT * FROM attempts
               WHERE user_id = ? AND app = ? AND status = 'submitted'
               ORDER BY submitted_at DESC LIMIT ?""",
            (user["id"], app.strip().lower(), lim),
        )
    else:
        rows = db.fetchall(
            """SELECT * FROM attempts
               WHERE user_id = ? AND status = 'submitted'
               ORDER BY submitted_at DESC LIMIT ?""",
            (user["id"], lim),
        )
    return {"items": [dict(r) for r in rows]}


@router.patch("/api/attempts/{attempt_id}/state")
def save_attempt_state(attempt_id: str, body: SaveStateBody, user: dict = Depends(require_user)):
    db = _db()
    att = db.fetchone("SELECT * FROM attempts WHERE id = ?", (attempt_id,))
    if not att:
        raise HTTPException(404, "Không tìm thấy phiên làm bài")
    if att["user_id"] != user["id"]:
        raise HTTPException(403, "Không có quyền cập nhật phiên làm bài này")
    if att["status"] == "submitted":
        raise HTTPException(409, "Bài đã nộp, không thể cập nhật trạng thái")

    status = body.status if body.status in ("in_progress", "paused") else "paused"
    cur_state = json.loads(att["state_json"] or "{}")
    cur_state.update({
        "flaggedTasks": body.flaggedTasks,
        "skippedTasks": body.skippedTasks,
        **body.extra,
    })
    now = _now_iso()
    db.execute(
        """UPDATE attempts
           SET status=?, current_project_idx=?, current_task_idx=?, elapsed_seconds=?, state_json=?, updated_at=?
           WHERE id=?""",
        (status, body.currentProjectIdx, body.currentTaskIdx, max(0.0, float(body.elapsedSeconds)), json.dumps(cur_state, ensure_ascii=False), now, attempt_id),
    )
    db.commit()
    return {"ok": True, "attemptId": attempt_id, "status": status, "updatedAt": now}


@router.post("/api/attempts/{attempt_id}/tasks/{task_id}/submit")
def submit_attempt_task(attempt_id: str, task_id: str, body: SubmitTaskBody, user: dict = Depends(require_user)):
    db = _db()
    att = db.fetchone("SELECT * FROM attempts WHERE id = ?", (attempt_id,))
    if not att:
        raise HTTPException(404, "Không tìm thấy phiên làm bài")
    if att["user_id"] != user["id"]:
        raise HTTPException(403, "Không có quyền nộp câu trong phiên này")
    if att["status"] == "submitted":
        raise HTTPException(409, "Phiên làm bài đã kết thúc")

    obj = normalize_objective(body.objective, att["app"])
    active_sec = clamp_active_duration(body.activeSeconds)

    checks_total = len(body.checks) if body.checks else 1
    if body.checks:
        checks_passed = sum(1 for c in body.checks if c.passed)
        max_pts = sum(max(0.0, float(c.maxPoints)) for c in body.checks) or float(body.maxPoints or 1)
        earned_pts = sum(max(0.0, float(c.earned if c.passed else 0.0)) for c in body.checks)
        full_pass = checks_passed == checks_total and checks_total > 0
    else:
        max_pts = max(0.0, float(body.maxPoints or 1))
        earned_pts = max(0.0, min(max_pts, float(body.earnedPoints or 0)))
        full_pass = max_pts > 0 and earned_pts >= max_pts - 1e-6
        checks_passed = 1 if full_pass else 0

    now = _now_iso()
    existing = db.fetchone(
        "SELECT id, submit_count, active_seconds, used_hint FROM task_results WHERE attempt_id = ? AND task_id = ?",
        (attempt_id, task_id),
    )
    checks_serialized = json.dumps([c.model_dump() for c in body.checks], ensure_ascii=False)
    if existing:
        submit_count = int(existing["submit_count"] or 0) + 1
        total_active = clamp_active_duration(float(existing["active_seconds"] or 0) + active_sec)
        used_hint = 1 if (body.usedHint or int(existing["used_hint"] or 0) == 1) else 0
        db.execute(
            """UPDATE task_results
               SET project_id=?, objective_id=?, passed=?, earned_points=?, max_points=?,
                   checks_passed=?, checks_total=?, active_seconds=?, submit_count=?,
                   used_hint=?, flagged=?, skipped=?, checks_json=?, created_at=?
               WHERE id=?""",
            (
                body.projectId, obj["objectiveId"], 1 if full_pass else 0, earned_pts, max_pts,
                checks_passed, checks_total, total_active, submit_count,
                used_hint, 1 if body.flagged else 0, 1 if body.skipped else 0, checks_serialized, now, existing["id"],
            ),
        )
    else:
        submit_count = 1
        tr_id = "tr_" + uuid.uuid4().hex[:14]
        db.execute(
            """INSERT INTO task_results(
                   id, attempt_id, user_id, app, exam_id, project_id, task_id, objective_id,
                   passed, earned_points, max_points, checks_passed, checks_total,
                   active_seconds, submit_count, used_hint, flagged, skipped, checks_json, created_at
               ) VALUES(?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 1, ?, ?, ?, ?, ?)""",
            (
                tr_id, attempt_id, user["id"], att["app"], att["exam_id"], body.projectId, task_id, obj["objectiveId"],
                1 if full_pass else 0, earned_pts, max_pts, checks_passed, checks_total,
                active_sec, 1 if body.usedHint else 0, 1 if body.flagged else 0, 1 if body.skipped else 0, checks_serialized, now,
            ),
        )
    db.execute("UPDATE attempts SET updated_at=? WHERE id=?", (now, attempt_id))
    db.commit()

    # In Testing/Exam mode, withhold per-check feedback until finish
    show_feedback = att["mode"] in ("training", "practice")
    return {
        "ok": True,
        "attemptId": attempt_id,
        "taskId": task_id,
        "objective": obj,
        "submitCount": submit_count,
        "activeSeconds": active_sec,
        "feedback": {
            "fullPass": full_pass,
            "earnedPoints": earned_pts,
            "maxPoints": max_pts,
            "checksPassed": checks_passed,
            "checksTotal": checks_total,
            "checks": [c.model_dump() for c in body.checks],
        } if show_feedback else None,
    }


@router.post("/api/attempts/{attempt_id}/finish")
def finish_attempt(attempt_id: str, body: FinishAttemptBody, user: dict = Depends(require_user)):
    db = _db()
    att = db.fetchone("SELECT * FROM attempts WHERE id = ?", (attempt_id,))
    if not att:
        raise HTTPException(404, "Không tìm thấy phiên làm bài")
    if att["user_id"] != user["id"]:
        raise HTTPException(403, "Không có quyền kết thúc phiên làm bài này")

    tasks = db.fetchall(
        "SELECT * FROM task_results WHERE attempt_id = ? ORDER BY project_id, task_id",
        (attempt_id,),
    )
    total_earned = sum(float(t["earned_points"] or 0) for t in tasks)
    total_max = sum(float(t["max_points"] or 0) for t in tasks)
    accuracy = round(total_earned / total_max, 4) if total_max > 0 else 0.0
    score_1000 = int(round(accuracy * 1000))
    pass_threshold = int(att["pass_threshold"] or 700)
    passed = 1 if score_1000 >= pass_threshold else 0
    elapsed = float(body.elapsedSeconds) if body.elapsedSeconds is not None else sum(float(t["active_seconds"] or 0) for t in tasks)
    now = _now_iso()

    # Archive check-level raw records to B2/local storage as compressed JSONL.gz
    archive_key = ""
    if tasks:
        try:
            st = get_storage(Path(os.environ.get("LMS_DATA", "data")))
            archive_key = build_object_key(att["app"], "archives", attempt_id, "checks.jsonl.gz")
            records = [
                {
                    "taskId": t["task_id"],
                    "projectId": t["project_id"],
                    "objectiveId": t["objective_id"],
                    "passed": bool(t["passed"]),
                    "earnedPoints": float(t["earned_points"]),
                    "maxPoints": float(t["max_points"]),
                    "activeSeconds": float(t["active_seconds"]),
                    "submitCount": int(t["submit_count"]),
                    "usedHint": bool(t["used_hint"]),
                    "checks": json.loads(t["checks_json"] or "[]"),
                }
                for t in tasks
            ]
            st.put_jsonl_gz(archive_key, records)
        except Exception:
            archive_key = ""

    db.execute(
        """UPDATE attempts
           SET status='submitted', score_1000=?, passed=?, earned_points=?, max_points=?,
               elapsed_seconds=?, snapshot_key=?, checks_archive_key=?, updated_at=?, submitted_at=?
           WHERE id=?""",
        (score_1000, passed, total_earned, total_max, elapsed, body.snapshotKey or att["snapshot_key"], archive_key, now, now, attempt_id),
    )

    # Incremental rollup into user_objective_mastery, class_objective_stats, exam_stats
    touched_objectives = sorted({str(t["objective_id"]) for t in tasks if t["objective_id"]})
    mastery_updates = []
    for oid in touched_objectives:
        mu = _recompute_user_mastery(db, user["id"], att["app"], oid)
        if mu:
            mastery_updates.append(mu)
        if att["class_id"]:
            _recompute_class_objective_stats(db, att["class_id"], att["app"], oid)
    _recompute_exam_stats(db, att["exam_id"], att["app"])
    db.commit()

    # Objectives Breakdown for post-exam GMetrix report
    obj_groups: dict[str, dict[str, Any]] = {}
    missed_task_ids: list[str] = []
    for t in tasks:
        if not int(t["passed"] or 0):
            missed_task_ids.append(str(t["task_id"]))
        oid = str(t["objective_id"] or "UNASSIGNED")
        g = obj_groups.setdefault(oid, {"objectiveId": oid, "tasks": 0, "fullPass": 0, "earned": 0.0, "max": 0.0, "activeSeconds": 0.0})
        g["tasks"] += 1
        g["fullPass"] += 1 if int(t["passed"] or 0) else 0
        g["earned"] += float(t["earned_points"] or 0)
        g["max"] += float(t["max_points"] or 0)
        g["activeSeconds"] += float(t["active_seconds"] or 0)

    breakdown = []
    for oid, g in obj_groups.items():
        acc = round(g["earned"] / g["max"], 4) if g["max"] > 0 else 0.0
        breakdown.append({**g, "accuracy": acc, "avgSeconds": round(g["activeSeconds"] / g["tasks"], 1)})

    avg_task_sec = round(sum(float(t["active_seconds"] or 0) for t in tasks) / len(tasks), 1) if tasks else 0.0
    return {
        "attemptId": attempt_id,
        "app": att["app"],
        "examId": att["exam_id"],
        "mode": att["mode"],
        "status": "submitted",
        "score1000": score_1000,
        "passThreshold": pass_threshold,
        "passed": bool(passed),
        "accuracy": accuracy,
        "fullPassTasks": sum(1 for t in tasks if int(t["passed"] or 0)),
        "totalTasks": len(tasks),
        "avgSecondsPerTask": avg_task_sec,
        "targetSecondsPerTask": DEFAULT_TARGET_SEC_PER_TASK,
        "missedTaskIds": missed_task_ids,
        "objectivesBreakdown": breakdown,
        "masteryUpdates": mastery_updates,
        "checksArchiveKey": archive_key,
        "metrics": METRIC_DEFINITIONS,
    }


@router.post("/api/attempts/{attempt_id}/review-missed")
def review_missed_questions(attempt_id: str, user: dict = Depends(require_user)):
    """GMetrix 'Ôn lại câu sai': opens a brand-new Training attempt containing ONLY missed tasks."""
    db = _db()
    att = db.fetchone("SELECT * FROM attempts WHERE id = ?", (attempt_id,))
    if not att:
        raise HTTPException(404, "Không tìm thấy bài thi gốc")
    if att["user_id"] != user["id"]:
        raise HTTPException(403, "Không có quyền ôn lại bài thi này")
    if att["status"] != "submitted":
        raise HTTPException(400, "Chỉ có thể ôn lại câu sai sau khi hoàn thành bài thi")

    missed = db.fetchall(
        "SELECT task_id FROM task_results WHERE attempt_id = ? AND passed = 0 ORDER BY project_id, task_id",
        (attempt_id,),
    )
    missed_ids = [str(r["task_id"]) for r in missed]
    if not missed_ids:
        raise HTTPException(400, "Bạn đã làm đúng tất cả các câu trong bài này!")

    new_id = "att_" + uuid.uuid4().hex[:14]
    now = _now_iso()
    state = {"taskIds": missed_ids, "flaggedTasks": [], "skippedTasks": [], "reviewMissedFrom": attempt_id}
    db.execute(
        """INSERT INTO attempts(
               id, user_id, app, exam_id, exam_title, assignment_id, class_id,
               mode, status, current_project_idx, current_task_idx,
               score_1000, pass_threshold, passed, earned_points, max_points,
               elapsed_seconds, state_json, source_attempt_id, started_at, updated_at, submitted_at
           ) VALUES(?, ?, ?, ?, ?, '', '', 'training', 'in_progress', 0, 0, 0, ?, 0, 0, 0, 0, ?, ?, ?, ?, '')""",
        (
            new_id, user["id"], att["app"], att["exam_id"],
            f"Ôn lại câu sai — {att['exam_title'] or att['exam_id']}",
            int(att["pass_threshold"] or 700),
            json.dumps(state, ensure_ascii=False), attempt_id, now, now,
        ),
    )
    db.commit()
    return {
        "attemptId": new_id,
        "sourceAttemptId": attempt_id,
        "mode": "training",
        "missedCount": len(missed_ids),
        "taskIds": missed_ids,
    }
