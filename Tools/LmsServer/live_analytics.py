"""GĐ5 Analytics, Achievement Unlocks, Match Badges, Post-Match Reports, and Workbook Integrity Checks."""
import csv
import io
import json
import uuid
import xml.etree.ElementTree as ET
import zipfile
from datetime import datetime, timezone
from typing import Any

from fastapi import HTTPException

from db import DbConn

UNLOCK_CATALOG: list[dict[str, Any]] = [
    {"id": "owl", "kind": "character", "label": "🦉 Cú thông thái", "rule": "free", "desc": "Mặc định"},
    {"id": "fox", "kind": "character", "label": "🦊 Cáo nhanh nhẹn", "rule": "free", "desc": "Mặc định"},
    {"id": "cat", "kind": "character", "label": "🐱 Mèo tinh anh", "rule": "free", "desc": "Mặc định"},
    {"id": "panda", "kind": "character", "label": "🐼 Gấu trúc", "rule": "free", "desc": "Mặc định"},
    {"id": "rocket", "kind": "character", "label": "🚀 Tên lửa", "rule": "points>=1000", "desc": "Đạt 1.000 điểm tích lũy"},
    {"id": "star", "kind": "character", "label": "⭐ Ngôi sao", "rule": "points>=2500", "desc": "Đạt 2.500 điểm tích lũy"},
    {"id": "none", "kind": "accessory", "label": "Không phụ kiện", "rule": "free", "desc": "Mặc định"},
    {"id": "glasses", "kind": "accessory", "label": "🕶️ Kính tri thức", "rule": "free", "desc": "Mặc định"},
    {"id": "hat", "kind": "accessory", "label": "🎓 Mũ tốt nghiệp", "rule": "matches>=1", "desc": "Hoàn thành 1 trận"},
    {"id": "headphone", "kind": "accessory", "label": "🎧 Tai nghe Pro", "rule": "points>=2000", "desc": "Đạt 2.000 điểm tích lũy"},
    {"id": "cape", "kind": "accessory", "label": "🦸 Áo choàng", "rule": "streak>=3", "desc": "Đạt chuỗi đúng 3 câu"},
    {"id": "crown", "kind": "accessory", "label": "👑 Vương miện", "rule": "wins>=1", "desc": "Giành hạng #1 một trận"},
    {"id": "happy", "kind": "expression", "label": "😊 Tươi vui", "rule": "free", "desc": "Mặc định"},
    {"id": "focus", "kind": "expression", "label": "🧐 Tập trung", "rule": "free", "desc": "Mặc định"},
    {"id": "cool", "kind": "expression", "label": "😎 Ngầu", "rule": "matches>=2", "desc": "Tham gia 2 trận"},
    {"id": "star_eyes", "kind": "expression", "label": "🤩 Mắt sao", "rule": "streak>=5", "desc": "Đạt chuỗi đúng 5 câu"},
]


def compute_unlocked(total_points: int, matches_played: int, wins: int, best_streak: int) -> list[str]:
    unlocked: list[str] = []
    for item in UNLOCK_CATALOG:
        rule = item["rule"]
        ok = (
            rule == "free"
            or (rule == "points>=1000" and total_points >= 1000)
            or (rule == "points>=2000" and total_points >= 2000)
            or (rule == "points>=2500" and total_points >= 2500)
            or (rule == "matches>=1" and matches_played >= 1)
            or (rule == "matches>=2" and matches_played >= 2)
            or (rule == "streak>=3" and best_streak >= 3)
            or (rule == "streak>=5" and best_streak >= 5)
            or (rule == "wins>=1" and (wins >= 1 or total_points >= 5000))
        )
        if ok:
            unlocked.append(item["id"])
    return unlocked


def get_or_create_profile(db: DbConn, student_key: str, display_name: str = "") -> dict[str, Any]:
    key = student_key.strip().lower()
    if not key:
        key = "guest"
    row = db.fetchone("SELECT * FROM student_profiles WHERE student_key = ?", (key,))
    now = datetime.now(timezone.utc).isoformat()
    if not row:
        unlocked = compute_unlocked(0, 0, 0, 0)
        default_avatar = {"character": "owl", "color": "#4f46e5", "accessory": "none", "expression": "happy"}
        db.execute(
            """INSERT INTO student_profiles(
                student_key, display_name, total_points, matches_played, wins, best_streak, avatar_json, unlocked_json, updated_at
            ) VALUES(?,?,?,?,?,?,?,?,?)""",
            (key, display_name.strip(), 0, 0, 0, 0, json.dumps(default_avatar), json.dumps(unlocked), now),
        )
        db.commit()
        row = db.fetchone("SELECT * FROM student_profiles WHERE student_key = ?", (key,))
    unlocked = compute_unlocked(int(row["total_points"]), int(row["matches_played"]), int(row["wins"]), int(row["best_streak"]))
    return {
        "studentKey": row["student_key"],
        "displayName": row["display_name"],
        "totalPoints": int(row["total_points"]),
        "matchesPlayed": int(row["matches_played"]),
        "wins": int(row["wins"]),
        "bestStreak": int(row["best_streak"]),
        "avatar": json.loads(row["avatar_json"] or "{}"),
        "unlocked": unlocked,
        "catalog": UNLOCK_CATALOG,
    }


def update_avatar_profile(db: DbConn, student_key: str, avatar: dict[str, Any], display_name: str = "") -> dict[str, Any]:
    prof = get_or_create_profile(db, student_key, display_name)
    allowed = set(prof["unlocked"])
    char_id = str(avatar.get("character") or "owl")
    acc_id = str(avatar.get("accessory") or "none")
    exp_id = str(avatar.get("expression") or "happy")
    for val in (char_id, acc_id, exp_id):
        if val not in allowed:
            raise HTTPException(403, f"Vật phẩm '{val}' chưa được mở khóa")
    clean = {
        "character": char_id,
        "color": str(avatar.get("color") or "#4f46e5")[:20],
        "accessory": acc_id,
        "expression": exp_id,
    }
    db.execute(
        "UPDATE student_profiles SET avatar_json = ?, display_name = COALESCE(NULLIF(?, ''), display_name), updated_at = ? WHERE student_key = ?",
        (json.dumps(clean, ensure_ascii=False), display_name.strip(), datetime.now(timezone.utc).isoformat(), prof["studentKey"]),
    )
    db.commit()
    return get_or_create_profile(db, prof["studentKey"])


def record_match_profiles(db: DbConn, leaderboard: list[dict[str, Any]]) -> None:
    if not leaderboard:
        return
    now = datetime.now(timezone.utc).isoformat()
    for p in leaderboard:
        code = str(p.get("studentCode") or "").strip().lower()
        key = code if code else f"nick:{str(p.get('nickname') or 'guest').strip().lower()}"
        prof = get_or_create_profile(db, key, str(p.get("studentName") or p.get("nickname") or ""))
        new_pts = prof["totalPoints"] + int(p.get("score", 0))
        new_matches = prof["matchesPlayed"] + 1
        new_wins = prof["wins"] + (1 if int(p.get("rank", 0)) == 1 and int(p.get("score", 0)) > 0 else 0)
        new_streak = max(prof["bestStreak"], int(p.get("maxStreak", 0)))
        unlocked = compute_unlocked(new_pts, new_matches, new_wins, new_streak)
        db.execute(
            """UPDATE student_profiles SET
                total_points=?, matches_played=?, wins=?, best_streak=?, unlocked_json=?, updated_at=?
               WHERE student_key=?""",
            (new_pts, new_matches, new_wins, new_streak, json.dumps(unlocked), now, key),
        )
    db.commit()


def compute_match_badges(leaderboard: list[dict[str, Any]], total_questions: int) -> list[dict[str, Any]]:
    badges: list[dict[str, Any]] = []
    if not leaderboard:
        return badges

    champ = leaderboard[0]
    if int(champ.get("score", 0)) > 0:
        badges.append({
            "id": "champion",
            "title": "👑 Quán quân",
            "playerId": champ["id"],
            "nickname": champ["nickname"],
            "value": f"{champ['score']} điểm",
        })

    with_hits = [p for p in leaderboard if int(p.get("correctCount", 0)) > 0 and int(p.get("totalTimeMs", 0)) > 0]
    if with_hits:
        fastest = min(with_hits, key=lambda p: int(p["totalTimeMs"]) / max(1, int(p["correctCount"])))
        avg_s = round((int(fastest["totalTimeMs"]) / max(1, int(fastest["correctCount"]))) / 1000.0, 2)
        badges.append({
            "id": "fastest",
            "title": "⚡ Nhanh nhất",
            "playerId": fastest["id"],
            "nickname": fastest["nickname"],
            "value": f"{avg_s}s/câu đúng",
        })

    streak_top = max(leaderboard, key=lambda p: (int(p.get("maxStreak", 0)), int(p.get("score", 0))))
    if int(streak_top.get("maxStreak", 0)) >= 2:
        badges.append({
            "id": "longest_streak",
            "title": "🔥 Chuỗi dài nhất",
            "playerId": streak_top["id"],
            "nickname": streak_top["nickname"],
            "value": f"{streak_top['maxStreak']} câu liên tiếp",
        })

    acc_top = max(leaderboard, key=lambda p: (int(p.get("correctCount", 0)), int(p.get("score", 0))))
    if int(acc_top.get("correctCount", 0)) > 0:
        pct = round(100.0 * int(acc_top["correctCount"]) / max(1, total_questions))
        badges.append({
            "id": "most_accurate",
            "title": "🎯 Chính xác nhất",
            "playerId": acc_top["id"],
            "nickname": acc_top["nickname"],
            "value": f"{acc_top['correctCount']}/{total_questions} ({pct}%)",
        })

    return badges


def build_room_report(db: DbConn, room: dict[str, Any], leaderboard: list[dict[str, Any]]) -> dict[str, Any]:
    questions = json.loads(room["questions_json"] or "[]")
    answers = db.fetchall("SELECT * FROM room_answers WHERE room_id = ?", (room["id"],))
    by_q: dict[int, list[dict[str, Any]]] = {}
    for a in answers:
        by_q.setdefault(int(a["question_index"]), []).append(a)

    q_stats = []
    for idx, q in enumerate(questions):
        arr = by_q.get(idx, [])
        attempts = len(arr)
        correct = sum(1 for x in arr if x["is_correct"])
        avg_ms = round(sum(int(x["response_ms"]) for x in arr) / attempts) if attempts else 0
        q_stats.append({
            "index": idx,
            "id": q.get("id", f"q_{idx}"),
            "title": q.get("title", ""),
            "qType": q.get("qType", "mcq_single"),
            "attempts": attempts,
            "correctCount": correct,
            "correctRate": round(100.0 * correct / attempts, 1) if attempts else 0.0,
            "avgResponseMs": avg_ms,
        })

    audits = db.fetchall(
        "SELECT actor_id, action, detail_json, created_at FROM audit_logs WHERE target_id = ? ORDER BY created_at DESC",
        (room["id"],),
    )

    p_map = {p["id"]: p.get("nickname", "") for p in leaderboard}
    player_details = [
        {
            "playerId": a["player_id"],
            "nickname": p_map.get(a["player_id"], ""),
            "questionIndex": int(a["question_index"]),
            "isCorrect": bool(a["is_correct"]),
            "criteriaPassed": int(a["criteria_passed"]),
            "criteriaTotal": int(a["criteria_total"]),
            "pointsAwarded": int(a["points_awarded"]),
            "responseMs": int(a["response_ms"]),
            "submittedAt": a["submitted_at"],
        }
        for a in sorted(answers, key=lambda x: (int(x["question_index"]), str(x["submitted_at"])))
    ]

    return {
        "roomId": room["id"],
        "pin": room["pin"],
        "title": room["title"],
        "mode": room["mode"],
        "roomType": room.get("room_type") or "live_quiz",
        "status": room["status"],
        "startedAt": room["started_at"],
        "endedAt": room["ended_at"],
        "playerCount": len(leaderboard),
        "questionCount": len(questions),
        "badges": compute_match_badges(leaderboard, len(questions)),
        "leaderboard": leaderboard,
        "questionStats": sorted(q_stats, key=lambda x: x["correctRate"]),
        "playerDetails": player_details,
        "auditEvents": [
            {**a, "detail": json.loads(a["detail_json"] or "{}")}
            for a in audits
        ],
    }


def export_room_report_csv(report: dict[str, Any]) -> str:
    buf = io.StringIO()
    w = csv.writer(buf)
    w.writerow(["Rank", "Nickname", "StudentName", "StudentCode", "Team", "Score", "CorrectCount", "MaxStreak", "TotalTimeSec", "Eliminated"])
    for p in report["leaderboard"]:
        w.writerow([
            p.get("rank", 0),
            p.get("nickname", ""),
            p.get("studentName", ""),
            p.get("studentCode", ""),
            p.get("teamId", ""),
            p.get("score", 0),
            p.get("correctCount", 0),
            p.get("maxStreak", 0),
            round(int(p.get("totalTimeMs", 0)) / 1000.0, 2),
            "yes" if p.get("eliminated") else "no",
        ])
    return "\ufeff" + buf.getvalue()


def verify_xlsx_workbook(raw_bytes: bytes, expected_sheet: str = "") -> list[str]:
    """Validate uploaded Excel file structure and optional target worksheet presence."""
    if not raw_bytes or len(raw_bytes) < 100:
        raise HTTPException(400, "File workbook không hợp lệ hoặc quá nhỏ")
    try:
        with zipfile.ZipFile(io.BytesIO(raw_bytes)) as z:
            names = set(z.namelist())
            if "[Content_Types].xml" not in names or "xl/workbook.xml" not in names:
                raise HTTPException(400, "File tải lên không phải workbook Excel (.xlsx) hợp lệ")
            wb_xml = ET.fromstring(z.read("xl/workbook.xml"))
            sheets = [el.attrib.get("name", "") for el in wb_xml.iter() if el.tag.endswith("}sheet") or el.tag == "sheet"]
            if expected_sheet and expected_sheet not in sheets:
                raise HTTPException(400, f"Workbook nộp thiếu worksheet '{expected_sheet}' (có: {', '.join(sheets)})")
            return sheets
    except HTTPException:
        raise
    except Exception:
        raise HTTPException(400, "Không đọc được cấu trúc file Excel (.xlsx)")


def log_room_audit(db: DbConn, actor_id: str, action: str, room_id: str, detail: Any = None) -> None:
    try:
        db.execute(
            "INSERT INTO audit_logs(id, actor_id, action, target_type, target_id, detail_json, created_at) VALUES(?,?,?,?,?,?,?)",
            ("log_" + uuid.uuid4().hex[:10], actor_id, action, "room", room_id, json.dumps(detail or {}, ensure_ascii=False), datetime.now(timezone.utc).isoformat()),
        )
        db.commit()
    except Exception:
        pass


def export_room_report_xlsx(report: dict[str, Any]) -> bytes:
    """Build a 3-sheet Excel report (.xlsx) using excelpractice-cli build-spec."""
    import tempfile
    from pathlib import Path
    from grader_bridge import build_workbook_from_spec

    lb_rows = [["Hạng", "Nickname", "Họ tên", "MSSV", "Đội", "Điểm", "Câu đúng", "Chuỗi tối đa", "Tổng thời gian (s)"]]
    for p in report.get("leaderboard", []):
        lb_rows.append([
            p.get("rank", 0),
            p.get("nickname", ""),
            p.get("studentName", ""),
            p.get("studentCode", ""),
            p.get("teamId", ""),
            p.get("score", 0),
            p.get("correctCount", 0),
            p.get("maxStreak", 0),
            round(int(p.get("totalTimeMs", 0)) / 1000.0, 2),
        ])

    q_rows = [["Câu", "Tiêu đề", "Loại", "Số lượt nộp", "Số đúng", "Tỉ lệ đúng (%)", "Thời gian TB (ms)"]]
    for qs in sorted(report.get("questionStats", []), key=lambda x: x["index"]):
        q_rows.append([
            qs["index"] + 1,
            qs.get("title", ""),
            qs.get("qType", ""),
            qs.get("attempts", 0),
            qs.get("correctCount", 0),
            qs.get("correctRate", 0),
            qs.get("avgResponseMs", 0),
        ])

    d_rows = [["Nickname", "Câu số", "Kết quả", "Tiêu chí đạt", "Điểm", "Thời gian (ms)", "Thời điểm nộp"]]
    for d in report.get("playerDetails", []):
        d_rows.append([
            d.get("nickname", ""),
            d["questionIndex"] + 1,
            "Đúng" if d.get("isCorrect") else "Chưa đạt",
            f"{d.get('criteriaPassed', 0)}/{d.get('criteriaTotal', 1)}",
            d.get("pointsAwarded", 0),
            d.get("responseMs", 0),
            d.get("submittedAt", ""),
        ])

    spec = {
        "sheets": [
            {"name": "BangXepHang", "blocks": [{"at": "A1", "rows": lb_rows}]},
            {"name": "ThongKeCauHoi", "blocks": [{"at": "A1", "rows": q_rows}]},
            {"name": "ChiTietBaiLam", "blocks": [{"at": "A1", "rows": d_rows}]},
        ]
    }
    with tempfile.TemporaryDirectory() as td:
        out_path = Path(td) / "report.xlsx"
        build_workbook_from_spec(spec, out_path)
        return out_path.read_bytes()
