"""Phase 5: Multi-Subject Teacher Analytics Dashboard API.
- Class & multi-subject overview (avg score, pass rate, score distribution, trend, course usage)
- Student table with sorting, filtering, score-drop & inactivity alerts
- Individual student profile with Domain Radar, weak objectives (<60%), and coverage gaps (<3)
- Exam analysis (most missed tasks, slowest tasks, per-check pass rates)
- Class x MOS Objective Heatmap + Objectives Breakdown + Remedial Suggestions
- CSV & Print/PDF-ready report export (archived temporarily in B2/local storage)
Strict backend RBAC: teachers only see classes/students they own; admins see all.
"""
from __future__ import annotations

import csv
import io
import json
import os
import uuid
from datetime import datetime, timedelta, timezone
from pathlib import Path
from typing import Any

from fastapi import APIRouter, Depends, HTTPException, Query
from fastapi.responses import Response

from auth import require_teacher
from db import DbConn, get_db
from mos_objectives import DEFAULT_TARGET_SEC_PER_TASK, MASTERY_MIN_SAMPLES, METRIC_DEFINITIONS, WEAK_MASTERY_THRESHOLD
from storage import build_object_key, get_storage

router = APIRouter(prefix="/api/teacher/analytics", tags=["teacher-analytics-phase5"])


def _db() -> DbConn:
    return get_db(Path(os.environ.get("LMS_DATA", "data")))


def _now() -> datetime:
    return datetime.now(timezone.utc)


def _teacher_allowed_class_ids(db: DbConn, user: dict) -> list[str] | None:
    """Returns None for admin (all classes), or list of class IDs owned by this teacher."""
    if user.get("role") == "admin":
        return None
    rows = db.fetchall("SELECT id FROM classes WHERE teacher_id = ?", (user["id"],))
    return [str(r["id"]) for r in rows]


def _assert_class_access(db: DbConn, user: dict, class_id: str) -> None:
    if not class_id or user.get("role") == "admin":
        return
    row = db.fetchone("SELECT id, teacher_id FROM classes WHERE id = ?", (class_id,))
    if not row:
        raise HTTPException(404, "Không tìm thấy lớp học")
    if row["teacher_id"] != user["id"]:
        raise HTTPException(403, "Bạn chỉ có quyền xem dữ liệu của lớp mình phụ trách")


def _class_filter_sql(db: DbConn, user: dict, class_id: str | None) -> tuple[str, list[Any]]:
    """Build safe WHERE clause fragment for attempts table scoped to teacher's classes."""
    if class_id:
        _assert_class_access(db, user, class_id)
        return " AND class_id = ?", [class_id]
    allowed = _teacher_allowed_class_ids(db, user)
    if allowed is None:
        return "", []
    if not allowed:
        return " AND 1 = 0", []
    ph = ",".join("?" for _ in allowed)
    return f" AND class_id IN ({ph})", allowed


@router.get("/overview")
def teacher_overview(
    app: str = Query(default="all"),
    classId: str = Query(default=""),
    user: dict = Depends(require_teacher),
):
    db = _db()
    app_norm = app.strip().lower()
    where = "WHERE status = 'submitted'"
    params: list[Any] = []
    if app_norm in ("excel", "word", "powerpoint"):
        where += " AND app = ?"
        params.append(app_norm)
    c_sql, c_params = _class_filter_sql(db, user, classId or None)
    where += c_sql
    params.extend(c_params)

    attempts = db.fetchall(
        f"SELECT id, user_id, app, exam_id, score_1000, passed, earned_points, max_points, elapsed_seconds, submitted_at FROM attempts {where} ORDER BY submitted_at ASC",
        tuple(params),
    )

    # Also count total in-progress/paused for completion rate
    inprog_where = where.replace("status = 'submitted'", "status IN ('in_progress', 'paused')")
    inprog_row = db.fetchone(f"SELECT COUNT(*) AS n FROM attempts {inprog_where}", tuple(params))
    in_progress_count = int(inprog_row["n"] or 0) if inprog_row else 0

    n = len(attempts)
    total_started = n + in_progress_count
    avg_score = round(sum(int(a["score_1000"] or 0) for a in attempts) / n, 1) if n else 0.0
    pass_count = sum(1 for a in attempts if int(a["passed"] or 0) == 1)
    pass_rate = round(pass_count / n * 100.0, 1) if n else 0.0
    tot_earned = sum(float(a["earned_points"] or 0) for a in attempts)
    tot_max = sum(float(a["max_points"] or 0) for a in attempts)
    accuracy = round(tot_earned / tot_max * 100.0, 1) if tot_max > 0 else 0.0
    avg_sec = round(sum(float(a["elapsed_seconds"] or 0) for a in attempts) / n, 1) if n else 0.0
    completion_rate = round(n / total_started * 100.0, 1) if total_started else 0.0

    buckets = {"<500": 0, "500-699": 0, "700-849": 0, "850-1000": 0}
    by_day: dict[str, list[int]] = {}
    by_app: dict[str, int] = {"excel": 0, "word": 0, "powerpoint": 0}
    by_app_scores: dict[str, list[int]] = {"excel": [], "word": [], "powerpoint": []}
    active_users: set[str] = set()
    for a in attempts:
        sc = int(a["score_1000"] or 0)
        if sc < 500:
            buckets["<500"] += 1
        elif sc < 700:
            buckets["500-699"] += 1
        elif sc < 850:
            buckets["700-849"] += 1
        else:
            buckets["850-1000"] += 1
        day = str(a["submitted_at"] or "")[:10]
        if day:
            by_day.setdefault(day, []).append(sc)
        ap = str(a["app"] or "excel")
        if ap in by_app:
            by_app[ap] += 1
            by_app_scores[ap].append(sc)
        active_users.add(str(a["user_id"]))

    avg_by_app = {
        k: (round(sum(v) / len(v), 1) if v else 0.0)
        for k, v in by_app_scores.items()
    }

    trend = [
        {"date": d, "attempts": len(vals), "avgScore": round(sum(vals) / len(vals), 1)}
        for d, vals in sorted(by_day.items())[-14:]
    ]

    # Available classes for filter dropdown
    if user.get("role") == "admin":
        cls_rows = db.fetchall("SELECT id, name, code FROM classes ORDER BY created_at DESC")
    else:
        cls_rows = db.fetchall("SELECT id, name, code FROM classes WHERE teacher_id = ? ORDER BY created_at DESC", (user["id"],))

    return {
        "app": app_norm,
        "classId": classId,
        "classes": [dict(c) for c in cls_rows],
        "summary": {
            "submittedAttempts": n,
            "inProgressAttempts": in_progress_count,
            "activeStudents": len(active_users),
            "avgScore1000": avg_score,
            "passRatePct": pass_rate,
            "completionRatePct": completion_rate,
            "accuracyPct": accuracy,
            "avgDurationSeconds": avg_sec,
        },
        "distribution": buckets,
        "trend": trend,
        "usageByApp": by_app,
        "avgScoreByApp": avg_by_app,
        "metrics": METRIC_DEFINITIONS,
    }


@router.get("/students")
def teacher_students_table(
    app: str = Query(default="all"),
    classId: str = Query(default=""),
    inactiveDays: int = Query(default=7, ge=1, le=90),
    user: dict = Depends(require_teacher),
):
    db = _db()
    app_norm = app.strip().lower()
    where = "WHERE status = 'submitted'"
    params: list[Any] = []
    if app_norm in ("excel", "word", "powerpoint"):
        where += " AND app = ?"
        params.append(app_norm)
    c_sql, c_params = _class_filter_sql(db, user, classId or None)
    where += c_sql
    params.extend(c_params)

    rows = db.fetchall(
        f"SELECT user_id, score_1000, passed, earned_points, max_points, elapsed_seconds, submitted_at FROM attempts {where} ORDER BY submitted_at ASC",
        tuple(params),
    )

    by_user: dict[str, list[dict[str, Any]]] = {}
    for r in rows:
        by_user.setdefault(str(r["user_id"]), []).append(dict(r))

    cutoff = (_now() - timedelta(days=inactiveDays)).isoformat()
    out: list[dict[str, Any]] = []
    for uid, items in by_user.items():
        u_row = db.fetchone("SELECT id, username, display_name, student_code FROM users WHERE id = ?", (uid,))
        scores = [int(x["score_1000"] or 0) for x in items]
        latest = scores[-1]
        avg_sc = round(sum(scores) / len(scores), 1)
        tot_e = sum(float(x["earned_points"] or 0) for x in items)
        tot_m = sum(float(x["max_points"] or 0) for x in items)
        acc = round(tot_e / tot_m * 100.0, 1) if tot_m > 0 else 0.0
        avg_sec = round(sum(float(x["elapsed_seconds"] or 0) for x in items) / len(items), 1)
        last_at = str(items[-1]["submitted_at"] or "")

        alerts: list[str] = []
        if len(scores) >= 2:
            prev_avg = sum(scores[:-1]) / len(scores[:-1])
            if prev_avg - latest >= 150:
                alerts.append("score_drop")
        if last_at and last_at < cutoff:
            alerts.append("inactive")

        out.append({
            "userId": uid,
            "displayName": (u_row["display_name"] if u_row else "") or (u_row["username"] if u_row else uid),
            "studentCode": (u_row["student_code"] if u_row else "") or "",
            "attempts": len(items),
            "latestScore": latest,
            "avgScore": avg_sc,
            "accuracyPct": acc,
            "avgSeconds": avg_sec,
            "lastActiveAt": last_at,
            "alerts": alerts,
        })

    out.sort(key=lambda x: (-len(x["alerts"]), x["avgScore"]))
    return {"students": out, "inactiveThresholdDays": inactiveDays}


@router.get("/students/{student_user_id}")
def teacher_student_profile(
    student_user_id: str,
    app: str = Query(default="excel"),
    user: dict = Depends(require_teacher),
):
    db = _db()
    app_norm = app.strip().lower()
    if app_norm not in ("excel", "word", "powerpoint"):
        app_norm = "excel"

    # RBAC: non-admin teacher can only view students who have attempts or membership in teacher's classes
    if user.get("role") != "admin":
        allowed = _teacher_allowed_class_ids(db, user) or []
        if not allowed:
            raise HTTPException(403, "Bạn chưa quản lý lớp học nào")
        ph = ",".join("?" for _ in allowed)
        has_att = db.fetchone(
            f"SELECT id FROM attempts WHERE user_id = ? AND class_id IN ({ph}) LIMIT 1",
            tuple([student_user_id, *allowed]),
        )
        if not has_att:
            u_info = db.fetchone("SELECT student_code FROM users WHERE id = ?", (student_user_id,))
            scode = (u_info["student_code"] if u_info else "") or ""
            in_cls = db.fetchone(
                f"SELECT id FROM class_students WHERE lower(student_code) = lower(?) AND class_id IN ({ph}) LIMIT 1",
                tuple([scode, *allowed]),
            ) if scode else None
            if not in_cls:
                raise HTTPException(403, "Học sinh này không thuộc lớp bạn phụ trách")

    u_row = db.fetchone("SELECT id, username, display_name, student_code FROM users WHERE id = ?", (student_user_id,))
    if not u_row:
        raise HTTPException(404, "Không tìm thấy học sinh")

    attempts = db.fetchall(
        """SELECT id, exam_id, exam_title, mode, score_1000, passed, earned_points, max_points, elapsed_seconds, submitted_at
           FROM attempts
           WHERE user_id = ? AND app = ? AND status = 'submitted'
           ORDER BY submitted_at DESC LIMIT 30""",
        (student_user_id, app_norm),
    )

    objs = db.fetchall("SELECT * FROM mos_objectives WHERE app = ? ORDER BY domain_code, objective_code", (app_norm,))
    mastery_rows = db.fetchall(
        "SELECT * FROM user_objective_mastery WHERE user_id = ? AND app = ?",
        (student_user_id, app_norm),
    )
    m_map = {str(r["objective_id"]): dict(r) for r in mastery_rows}

    domains: dict[str, dict[str, Any]] = {}
    weak: list[dict[str, Any]] = []
    gaps: list[dict[str, Any]] = []
    for o in objs:
        oid = str(o["id"])
        dtitle = str(o["domain_title"])
        mr = m_map.get(oid)
        tcnt = int(mr["task_count"]) if mr else 0
        wm = float(mr["weighted_mastery"]) if mr else 0.0
        dg = domains.setdefault(dtitle, {"domain": dtitle, "domainCode": o["domain_code"], "sumMastery": 0.0, "coveredCount": 0, "totalObjectives": 0})
        dg["totalObjectives"] += 1
        if tcnt >= MASTERY_MIN_SAMPLES:
            dg["sumMastery"] += wm
            dg["coveredCount"] += 1
            if wm < WEAK_MASTERY_THRESHOLD * 100.0:
                weak.append({"objectiveId": oid, "titleVi": o["title_vi"], "domain": dtitle, "masteryPct": wm, "taskCount": tcnt})
        else:
            gaps.append({"objectiveId": oid, "titleVi": o["title_vi"], "domain": dtitle, "taskCount": tcnt})

    radar = [
        {
            "domain": d["domain"],
            "domainCode": d["domainCode"],
            "masteryPct": round(d["sumMastery"] / d["coveredCount"], 1) if d["coveredCount"] else 0.0,
            "coveredObjectives": d["coveredCount"],
            "totalObjectives": d["totalObjectives"],
        }
        for d in sorted(domains.values(), key=lambda x: x["domainCode"])
    ]

    tot_e = sum(float(a["earned_points"] or 0) for a in attempts)
    tot_m = sum(float(a["max_points"] or 0) for a in attempts)
    return {
        "student": {
            "userId": u_row["id"],
            "displayName": u_row["display_name"] or u_row["username"],
            "studentCode": u_row["student_code"] or "",
        },
        "app": app_norm,
        "accuracyPct": round(tot_e / tot_m * 100.0, 1) if tot_m > 0 else 0.0,
        "avgDurationSeconds": round(sum(float(a["elapsed_seconds"] or 0) for a in attempts) / len(attempts), 1) if attempts else 0.0,
        "history": [dict(a) for a in attempts],
        "radar": radar,
        "weakObjectives": sorted(weak, key=lambda x: x["masteryPct"]),
        "gapObjectives": gaps,
    }


@router.get("/exams/{exam_id}")
def teacher_exam_analysis(
    exam_id: str,
    classId: str = Query(default=""),
    user: dict = Depends(require_teacher),
):
    db = _db()
    c_sql, c_params = _class_filter_sql(db, user, classId or None)
    att_rows = db.fetchall(
        f"SELECT id FROM attempts WHERE exam_id = ? AND status = 'submitted'{c_sql}",
        tuple([exam_id, *c_params]),
    )
    att_ids = [str(r["id"]) for r in att_rows]
    if not att_ids:
        return {"examId": exam_id, "attemptCount": 0, "tasks": [], "hardestTasks": [], "slowestTasks": []}

    ph = ",".join("?" for _ in att_ids)
    tr_rows = db.fetchall(f"SELECT * FROM task_results WHERE attempt_id IN ({ph})", tuple(att_ids))

    by_task: dict[str, dict[str, Any]] = {}
    for tr in tr_rows:
        tid = str(tr["task_id"])
        g = by_task.setdefault(tid, {
            "taskId": tid,
            "projectId": tr["project_id"],
            "objectiveId": tr["objective_id"],
            "attempts": 0,
            "passed": 0,
            "totalSeconds": 0.0,
            "checks": {},
        })
        g["attempts"] += 1
        g["passed"] += 1 if int(tr["passed"] or 0) == 1 else 0
        g["totalSeconds"] += float(tr["active_seconds"] or 0)
        try:
            cks = json.loads(tr["checks_json"] or "[]")
        except Exception:
            cks = []
        for idx, ck in enumerate(cks):
            ck_key = f"{idx}:{ck.get('type', 'check')}"
            cs = g["checks"].setdefault(ck_key, {"type": ck.get("type", "check"), "attempts": 0, "passed": 0})
            cs["attempts"] += 1
            if ck.get("passed"):
                cs["passed"] += 1

    tasks_out = []
    for g in by_task.values():
        n = g["attempts"]
        pass_rate = round(g["passed"] / n * 100.0, 1) if n else 0.0
        avg_sec = round(g["totalSeconds"] / n, 1) if n else 0.0
        checks_out = [
            {"type": v["type"], "passRatePct": round(v["passed"] / v["attempts"] * 100.0, 1)}
            for v in g["checks"].values()
        ]
        tasks_out.append({
            "taskId": g["taskId"],
            "projectId": g["projectId"],
            "objectiveId": g["objectiveId"],
            "attempts": n,
            "passRatePct": pass_rate,
            "avgSeconds": avg_sec,
            "checks": checks_out,
        })

    return {
        "examId": exam_id,
        "attemptCount": len(att_ids),
        "targetSecondsPerTask": DEFAULT_TARGET_SEC_PER_TASK,
        "tasks": tasks_out,
        "hardestTasks": sorted(tasks_out, key=lambda x: x["passRatePct"])[:5],
        "slowestTasks": sorted(tasks_out, key=lambda x: -x["avgSeconds"])[:5],
    }


@router.get("/heatmap")
def teacher_class_heatmap(
    classId: str = Query(default=""),
    app: str = Query(default="excel"),
    user: dict = Depends(require_teacher),
):
    db = _db()
    app_norm = app.strip().lower()
    if app_norm not in ("excel", "word", "powerpoint"):
        app_norm = "excel"
    if classId:
        _assert_class_access(db, user, classId)

    objs = db.fetchall("SELECT * FROM mos_objectives WHERE app = ? ORDER BY domain_code, objective_code", (app_norm,))
    c_sql, c_params = _class_filter_sql(db, user, classId or None)
    att_users = db.fetchall(
        f"SELECT DISTINCT user_id FROM attempts WHERE app = ? AND status = 'submitted'{c_sql}",
        tuple([app_norm, *c_params]),
    )
    user_ids = [str(r["user_id"]) for r in att_users]

    students_meta: list[dict[str, str]] = []
    cells: list[dict[str, Any]] = []
    obj_totals: dict[str, dict[str, Any]] = {
        str(o["id"]): {"objectiveId": str(o["id"]), "titleVi": o["title_vi"], "domain": o["domain_title"], "students": 0, "passed": 0, "sumMastery": 0.0}
        for o in objs
    }

    if user_ids:
        ph = ",".join("?" for _ in user_ids)
        u_rows = db.fetchall(f"SELECT id, username, display_name, student_code FROM users WHERE id IN ({ph})", tuple(user_ids))
        u_map = {str(r["id"]): dict(r) for r in u_rows}
        m_rows = db.fetchall(
            f"SELECT * FROM user_objective_mastery WHERE app = ? AND user_id IN ({ph})",
            tuple([app_norm, *user_ids]),
        )
        m_lookup = {(str(r["user_id"]), str(r["objective_id"])): dict(r) for r in m_rows}

        for uid in user_ids:
            u = u_map.get(uid, {})
            students_meta.append({
                "userId": uid,
                "displayName": u.get("display_name") or u.get("username") or uid,
                "studentCode": u.get("student_code") or "",
            })
            for o in objs:
                oid = str(o["id"])
                mr = m_lookup.get((uid, oid))
                tcnt = int(mr["task_count"]) if mr else 0
                wm = float(mr["weighted_mastery"]) if mr else 0.0
                status = "gap" if tcnt < MASTERY_MIN_SAMPLES else ("weak" if wm < WEAK_MASTERY_THRESHOLD * 100.0 else "ok")
                cells.append({"userId": uid, "objectiveId": oid, "masteryPct": wm, "taskCount": tcnt, "status": status})
                if tcnt > 0:
                    ot = obj_totals[oid]
                    ot["students"] += 1
                    ot["sumMastery"] += wm
                    if wm >= WEAK_MASTERY_THRESHOLD * 100.0:
                        ot["passed"] += 1

    objectives_breakdown = []
    remedial_suggestions = []
    for o in objs:
        oid = str(o["id"])
        ot = obj_totals[oid]
        st_n = ot["students"]
        avg_m = round(ot["sumMastery"] / st_n, 1) if st_n else 0.0
        pass_pct = round(ot["passed"] / st_n * 100.0, 1) if st_n else 0.0
        row = {
            "objectiveId": oid,
            "domain": ot["domain"],
            "titleVi": ot["titleVi"],
            "studentsAttempted": st_n,
            "avgMasteryPct": avg_m,
            "passRatePct": pass_pct,
        }
        objectives_breakdown.append(row)
        if st_n > 0 and avg_m < WEAK_MASTERY_THRESHOLD * 100.0:
            remedial_suggestions.append({
                "objectiveId": oid,
                "titleVi": ot["titleVi"],
                "avgMasteryPct": avg_m,
                "recommendedTasks": 5,
                "reason": f"Trung bình lớp đạt {avg_m}% (< 60%) trên {st_n} học sinh",
            })

    remedial_suggestions.sort(key=lambda x: x["avgMasteryPct"])
    return {
        "app": app_norm,
        "classId": classId,
        "students": students_meta,
        "objectives": [{"id": str(o["id"]), "domain": o["domain_title"], "titleVi": o["title_vi"]} for o in objs],
        "cells": cells,
        "objectivesBreakdown": objectives_breakdown,
        "remedialSuggestions": remedial_suggestions[:6],
    }


@router.get("/reports/export")
def export_teacher_report(
    classId: str = Query(default=""),
    app: str = Query(default="excel"),
    format: str = Query(default="csv"),
    user: dict = Depends(require_teacher),
):
    """Export Objectives Breakdown report as CSV (UTF-8 BOM) or print-ready HTML/PDF,
    and save a temporary archive copy on B2/local storage.
    """
    hm = teacher_class_heatmap(classId=classId, app=app, user=user)
    rep_id = "rep_" + uuid.uuid4().hex[:10]
    st = get_storage(Path(os.environ.get("LMS_DATA", "data")))

    if format.lower() == "html":
        rows_html = "".join(
            f"<tr><td>{r['objectiveId']}</td><td>{r['domain']}</td><td>{r['titleVi']}</td>"
            f"<td>{r['studentsAttempted']}</td><td>{r['avgMasteryPct']}%</td><td>{r['passRatePct']}%</td></tr>"
            for r in hm["objectivesBreakdown"]
        )
        html = (
            "<!doctype html><html lang='vi'><head><meta charset='utf-8'/>"
            f"<title>MosPractice Objectives Breakdown — {hm['app'].upper()}</title>"
            "<style>body{font-family:Segoe UI,Arial,sans-serif;padding:24px;color:#0f172a}"
            "table{width:100%;border-collapse:collapse;margin-top:16px;font-size:13px}"
            "th,td{border:1px solid #cbd5e1;padding:8px;text-align:left}th{background:#f1f5f9}</style></head><body>"
            f"<h1>Báo cáo Phân tích Mục tiêu MOS ({hm['app'].upper()})</h1>"
            f"<p>Lớp: {classId or 'Tất cả lớp phụ trách'} · Xuất lúc: {_now().strftime('%Y-%m-%d %H:%M UTC')}</p>"
            "<table><thead><tr><th>Mã mục tiêu</th><th>Domain</th><th>Tên mục tiêu</th><th>Số HS</th><th>Mastery TB</th><th>Tỷ lệ đạt (≥60%)</th></tr></thead>"
            f"<tbody>{rows_html}</tbody></table></body></html>"
        ).encode("utf-8")
        key = build_object_key(hm["app"], "reports", rep_id, "objectives-breakdown.html")
        try:
            st.put_bytes(key, html, "text/html; charset=utf-8")
        except Exception:
            pass
        return Response(
            html,
            media_type="text/html; charset=utf-8",
            headers={
                "Content-Disposition": f'attachment; filename="mospractice-objectives-{hm["app"]}.html"',
                "X-Report-Storage-Key": key,
            },
        )

    buf = io.StringIO()
    w = csv.writer(buf)
    w.writerow(["ObjectiveId", "Domain", "TitleVi", "StudentsAttempted", "AvgMasteryPct", "PassRatePct"])
    for r in hm["objectivesBreakdown"]:
        w.writerow([r["objectiveId"], r["domain"], r["titleVi"], r["studentsAttempted"], r["avgMasteryPct"], r["passRatePct"]])
    payload = ("\ufeff" + buf.getvalue()).encode("utf-8")
    key = build_object_key(hm["app"], "reports", rep_id, "objectives-breakdown.csv")
    try:
        st.put_bytes(key, payload, "text/csv; charset=utf-8")
    except Exception:
        pass
    return Response(
        payload,
        media_type="text/csv; charset=utf-8",
        headers={
            "Content-Disposition": f'attachment; filename="mospractice-objectives-{hm["app"]}.csv"',
            "X-Report-Storage-Key": key,
        },
    )
