"""Live Game Room Engine: PIN management, rate limiting, server clock, WebSocket broadcast, reconnect & state recovery."""
import asyncio
import json
import logging
import os
import secrets
import tempfile
import time
import uuid
from collections import defaultdict
from datetime import datetime, timedelta, timezone
from pathlib import Path
from typing import Any

from fastapi import HTTPException, WebSocket

from auth import issue_token
from db import DbConn, get_db
from game_modes import get_mode
from grader_bridge import build_workbook_from_spec, grade_task_workbook
from live_analytics import compute_match_badges, log_room_audit, record_match_profiles, verify_xlsx_workbook
from quiz_grader import grade_quiz_answer, reveal_payload, sanitize_question_for_client
from scoring import compute_question_score, resolve_room_settings
from storage import get_storage


def _now() -> datetime:
    return datetime.now(timezone.utc)


def _now_iso() -> str:
    return _now().isoformat()


def _parse_iso(s: str) -> datetime | None:
    if not s:
        return None
    v = s.strip()
    if v.endswith("Z"):
        v = v[:-1] + "+00:00"
    dt = datetime.fromisoformat(v)
    return dt if dt.tzinfo else dt.replace(tzinfo=timezone.utc)


class PinRateLimiter:
    """Sliding-window rate limiter against PIN guessing."""

    def __init__(self, max_failures: int = 8, window_sec: int = 60):
        self.max_failures = max_failures
        self.window_sec = window_sec
        self._failures: dict[str, list[float]] = defaultdict(list)

    def check(self, key: str) -> None:
        now = time.monotonic()
        arr = [t for t in self._failures[key] if now - t < self.window_sec]
        self._failures[key] = arr
        if len(arr) >= self.max_failures:
            raise HTTPException(429, f"Thử sai mã PIN quá {self.max_failures} lần. Vui lòng đợi {self.window_sec} giây.")

    def record_failure(self, key: str) -> None:
        self._failures[key].append(time.monotonic())

    def reset(self, key: str) -> None:
        self._failures.pop(key, None)


class LiveHub:
    """In-memory WebSocket connection registry & auto-lock timers per room."""

    def __init__(self):
        # room_id -> list of (WebSocket, role, player_id)
        self.connections: dict[str, list[tuple[WebSocket, str, str]]] = defaultdict(list)
        self.ever_connected_players: dict[str, set[str]] = defaultdict(set)
        self.timers: dict[str, asyncio.Task] = {}
        self.locks: dict[str, asyncio.Lock] = {}
        self._progress: dict[str, tuple[dict[str, Any], dict[str, Any]]] = {}
        self._progress_task: dict[str, asyncio.Task] = {}

    def room_lock(self, room_id: str) -> asyncio.Lock:
        """Một khoá cho mỗi phòng: hai người cuối cùng nộp bài cùng lúc không được khoá câu hỏi hai lần."""
        lock = self.locks.get(room_id)
        if lock is None:
            lock = self.locks[room_id] = asyncio.Lock()
        return lock

    async def connect(self, room_id: str, ws: WebSocket, role: str, player_id: str):
        await ws.accept()
        self.connections[room_id].append((ws, role, player_id))
        if role == "player" and player_id:
            self.ever_connected_players[room_id].add(player_id)

    def disconnect(self, room_id: str, ws: WebSocket):
        conns = self.connections.get(room_id)
        if not conns:
            return
        self.connections[room_id] = [c for c in conns if c[0] is not ws]

    @staticmethod
    async def _send(ws: WebSocket, msg: str) -> bool:
        try:
            # Một máy khách chậm/treo không được làm chậm cả phòng.
            await asyncio.wait_for(ws.send_text(msg), timeout=3.0)
            return True
        except Exception:
            return False

    async def _drop(self, room_id: str, ws: WebSocket) -> None:
        self.disconnect(room_id, ws)
        try:
            await ws.close(code=1011)       # ép client tự kết nối lại và đồng bộ trạng thái, thay vì giữ kết nối "zombie"
        except Exception:
            pass

    async def broadcast(
        self,
        room_id: str,
        event: str,
        data: dict[str, Any],
        exclude_ws: WebSocket | None = None,
        roles: set[str] | None = None,
    ):
        conns = [
            c for c in (self.connections.get(room_id) or [])
            if (exclude_ws is None or c[0] is not exclude_ws) and (roles is None or c[1] in roles)
        ]
        if not conns:
            return
        msg = json.dumps({"event": event, "data": data, "serverNow": _now_iso()}, ensure_ascii=False)
        # Gửi song song: trước đây gửi lần lượt nên người cuối cùng nhận chậm hơn người đầu hàng trăm mili giây.
        results = await asyncio.gather(*(self._send(ws, msg) for ws, _r, _p in conns))
        for (ws, _r, _p), ok in zip(conns, results):
            if not ok:
                asyncio.create_task(self._drop(room_id, ws))

    async def broadcast_question_ended(
        self,
        room_id: str,
        base_data: dict[str, Any],
        per_player_results: dict[str, dict[str, Any]],
    ):
        """Gửi sự kiện question_ended, kèm kết quả chấm cá nhân (myAnswer) riêng cho từng người chơi tại thời điểm công bố."""
        conns = list(self.connections.get(room_id) or [])
        if not conns:
            return
        now_iso = _now_iso()
        host_msg = json.dumps({"event": "question_ended", "data": base_data, "serverNow": now_iso}, ensure_ascii=False)
        coros = []
        for ws, role, pid in conns:
            if role == "player" and pid and pid in per_player_results:
                p_data = {**base_data, "myAnswer": per_player_results[pid]}
                msg = json.dumps({"event": "question_ended", "data": p_data, "serverNow": now_iso}, ensure_ascii=False)
            else:
                msg = host_msg
            coros.append(self._send(ws, msg))
        results = await asyncio.gather(*coros)
        for (ws, _r, _p), ok in zip(conns, results):
            if not ok:
                asyncio.create_task(self._drop(room_id, ws))

    def queue_progress(self, room_id: str, progress: dict[str, Any], leaderboard: dict[str, Any]) -> None:
        """Gộp thông báo "đã trả lời x/y" và bảng xếp hạng tạm thời: tối đa một lần mỗi ~0.4 giây thay vì mỗi lần có người nộp.
        Người chơi không nhận bảng xếp hạng giữa câu (đã có trong kết quả cuối câu), chỉ chủ phòng nhận."""
        self._progress[room_id] = (progress, leaderboard)
        task = self._progress_task.get(room_id)
        if task and not task.done():
            return

        async def _flush():
            await asyncio.sleep(0.4)
            self._progress_task.pop(room_id, None)
            item = self._progress.pop(room_id, None)
            if not item:
                return
            await self.broadcast(room_id, "answer_progress", item[0])
            await self.broadcast(room_id, "leaderboard_update", item[1], roles={"host"})

        try:
            self._progress_task[room_id] = asyncio.create_task(_flush())
        except RuntimeError:
            pass

    def online_player_ids(self, room_id: str) -> set[str]:
        return {pid for _ws, role, pid in (self.connections.get(room_id) or []) if role == "player" and pid}

    def has_online_host(self, room_id: str) -> bool:
        return any(role == "host" for _ws, role, _pid in (self.connections.get(room_id) or []))

    def cancel_timer(self, room_id: str):
        t = self.timers.pop(room_id, None)
        # Không tự huỷ chính tác vụ đang chạy (khi hẹn giờ gọi khoá câu hỏi, huỷ giữa chừng làm mất thông báo kết quả).
        if t and not t.done() and t is not asyncio.current_task():
            t.cancel()

    def schedule_phase(self, room_id: str, delay_sec: float, coro_factory):
        self.cancel_timer(room_id)

        async def _runner():
            try:
                await asyncio.sleep(max(0.2, delay_sec))
                await coro_factory()
            except asyncio.CancelledError:
                pass

        try:
            self.timers[room_id] = asyncio.create_task(_runner())
        except RuntimeError:
            pass

    def schedule_lock(self, room_id: str, q_index: int, delay_sec: float):
        self.schedule_phase(room_id, delay_sec, lambda: auto_lock_question(room_id, q_index))


hub = LiveHub()
pin_limiter = PinRateLimiter()
submit_limiter = PinRateLimiter(max_failures=20, window_sec=10)


def _db() -> DbConn:
    return get_db()


def generate_unique_pin(db: DbConn) -> str:
    active = {r["pin"] for r in db.fetchall("SELECT pin FROM rooms WHERE status != 'finished'")}
    for _ in range(50):
        pin = str(secrets.randbelow(900000) + 100000)
        if pin not in active:
            return pin
    raise RuntimeError("Không thể sinh mã PIN duy nhất")


def _load_questions_for_room(db: DbConn, exam_set_id: str, inline_questions: list[dict] | None) -> list[dict[str, Any]]:
    if inline_questions:
        return inline_questions
    items = db.fetchall(
        """SELECT q.*, esi.points_override
           FROM exam_set_items esi
           JOIN questions q ON q.id = esi.question_id
           WHERE esi.exam_set_id = ?
           ORDER BY esi.order_index ASC""",
        (exam_set_id,),
    )
    if not items:
        raise HTTPException(400, "Bộ đề chưa có câu hỏi nào")
    out: list[dict[str, Any]] = []
    for r in items:
        out.append(
            {
                "id": r["id"],
                "title": r["title"],
                "qType": r["q_type"],
                "topicTag": r["topic_tag"],
                "difficulty": r["difficulty"],
                "points": int(r["points_override"] or r["points"] or 1000),
                "payload": json.loads(r["payload_json"] or "{}"),
                "graderSpec": json.loads(r["grader_spec_json"] or "{}"),
                "templateKey": r["template_key"],
            }
        )
    return out


def _build_room_workbook(questions: list[dict[str, Any]], room_id: str) -> tuple[str, str]:
    """If room contains practical excel_task questions, build a single combined .xlsx workbook and store it."""
    practical = [(i, q) for i, q in enumerate(questions) if q.get("qType") == "excel_task"]
    if not practical:
        return "", ""

    sheets_by_name: dict[str, dict[str, Any]] = {}
    for idx, q in practical:
        payload = q.get("payload") or {}
        spec = payload.get("workbookSpec")
        if isinstance(spec, dict) and spec.get("sheets"):
            for sh in spec["sheets"]:
                name = str(sh.get("name") or f"Task{idx + 1}")
                if name not in sheets_by_name:
                    sheets_by_name[name] = sh
        else:
            target = str(payload.get("sheet") or f"Task{idx + 1}")
            if target not in sheets_by_name:
                sheets_by_name[target] = {
                    "name": target,
                    "blocks": [{"at": "A1", "rows": [[f"Câu {idx + 1}: {q.get('title', target)}"]]}],
                }

    merged_spec = {"sheets": list(sheets_by_name.values())}
    data_dir = Path(os.environ.get("LMS_DATA", "data"))
    storage = get_storage(data_dir)
    key = f"live_workbooks/{room_id}.xlsx"
    try:
        import hashlib
        with tempfile.TemporaryDirectory() as td:
            out_path = Path(td) / f"{room_id}.xlsx"
            build_workbook_from_spec(merged_spec, out_path)
            raw = out_path.read_bytes()
            wb_hash = hashlib.sha256(raw).hexdigest()
            storage.put_bytes(
                key,
                raw,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            )
        return key, wb_hash
    except Exception:
        return "", ""


def _resolve_room_type(questions: list[dict[str, Any]], requested_type: str = "") -> str:
    has_practice = any(q.get("qType") == "excel_task" for q in questions)
    has_quiz = any(q.get("qType") != "excel_task" for q in questions)
    rt = (requested_type or "").strip()
    if rt == "live_quiz":
        if has_practice:
            raise HTTPException(400, "Phòng Live Quiz chỉ nhận câu hỏi Quiz (trắc nghiệm, đúng/sai, điền ngắn, sắp xếp), không nhận câu thực hành Excel.")
        return "live_quiz"
    if rt == "practice_live":
        if os.environ.get("ENABLE_PRACTICE_LIVE", "true").lower() != "true":
            raise HTTPException(403, "Tính năng Excel Practice Live đang tắt trên server.")
        if has_quiz or not has_practice:
            raise HTTPException(400, "Phòng Excel Practice Live chỉ nhận câu hỏi thực hành Excel (excel_task).")
        return "practice_live"
    if rt:
        raise HTTPException(400, "roomType phải là live_quiz hoặc practice_live")
    if has_practice and not has_quiz:
        return "practice_live"
    if has_quiz and not has_practice:
        return "live_quiz"
    return "mixed"


def create_room(
    host_user: dict[str, Any],
    exam_set_id: str = "",
    title: str = "",
    mode: str = "classic",
    official_mode: bool = False,
    allow_late_join: bool = True,
    raw_settings: dict[str, Any] | None = None,
    inline_questions: list[dict[str, Any]] | None = None,
    room_type: str = "",
) -> dict[str, Any]:
    db = _db()
    questions = _load_questions_for_room(db, exam_set_id, inline_questions)
    resolved_type = _resolve_room_type(questions, room_type)
    es = db.fetchone("SELECT * FROM exam_sets WHERE id = ?", (exam_set_id,)) if exam_set_id else None
    room_title = title.strip() or (es["title"] if es else "Trận thi đấu MOS Excel")
    settings = resolve_room_settings(raw_settings)
    room_id = "rm_" + uuid.uuid4().hex[:10]
    pin = generate_unique_pin(db)
    workbook_key, workbook_hash = _build_room_workbook(questions, room_id)
    now = _now_iso()
    db.execute(
        """INSERT INTO rooms(
            id, pin, host_id, exam_set_id, title, mode, room_type, status, official_mode, allow_late_join,
            settings_json, questions_json, current_index, workbook_key, workbook_hash, created_at
        ) VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)""",
        (
            room_id,
            pin,
            host_user["id"],
            exam_set_id,
            room_title,
            mode,
            resolved_type,
            "lobby",
            1 if official_mode else 0,
            1 if allow_late_join else 0,
            json.dumps(settings, ensure_ascii=False),
            json.dumps(questions, ensure_ascii=False),
            -1,
            workbook_key,
            workbook_hash,
            now,
        ),
    )
    db.commit()
    host_token = issue_token({"roomId": room_id, "role": "host", "hostId": host_user["id"]}, ttl_seconds=12 * 3600)
    return {
        "roomId": room_id,
        "pin": pin,
        "title": room_title,
        "mode": mode,
        "roomType": resolved_type,
        "officialMode": official_mode,
        "allowLateJoin": allow_late_join,
        "questionCount": len(questions),
        "hasWorkbook": bool(workbook_key),
        "workbookHash": workbook_hash,
        "settings": settings,
        "hostToken": host_token,
    }


def _player_public(p: dict[str, Any]) -> dict[str, Any]:
    return {
        "id": p["id"],
        "nickname": p["nickname"],
        "avatar": json.loads(p["avatar_json"] or "{}"),
        "studentName": p["student_name"],
        "studentCode": p["student_code"],
        "teamId": p["team_id"],
        "score": int(p["score"]),
        "streak": int(p["streak"]),
        "maxStreak": int(p["max_streak"]),
        "correctCount": int(p["correct_count"]),
        "totalTimeMs": int(p["total_time_ms"]),
        "eliminated": bool(p["eliminated"]),
        "position": int(p["position"]),
        "rank": p.get("rank", 0),
    }


def get_players(db: DbConn, room_id: str) -> list[dict[str, Any]]:
    return db.fetchall("SELECT * FROM room_players WHERE room_id = ? ORDER BY joined_at ASC", (room_id,))


def get_leaderboard(db: DbConn, room: dict[str, Any]) -> list[dict[str, Any]]:
    mode = get_mode(room["mode"])
    ranked = mode.build_leaderboard(room, get_players(db, room["id"]))
    return [_player_public(p) for p in ranked]


def join_room_by_pin(
    pin: str,
    nickname: str,
    avatar: dict[str, Any] | None = None,
    student_name: str = "",
    student_code: str = "",
    client_key: str = "anon",
    expected_room_type: str = "",
) -> dict[str, Any]:
    pin_limiter.check(client_key)
    clean_pin = pin.strip()
    if len(clean_pin) != 6 or not clean_pin.isdigit():
        pin_limiter.record_failure(client_key)
        raise HTTPException(400, "Mã PIN phải gồm đúng 6 chữ số")

    db = _db()
    room = db.fetchone("SELECT * FROM rooms WHERE pin = ? AND status != 'finished' ORDER BY created_at DESC LIMIT 1", (clean_pin,))
    if not room:
        pin_limiter.record_failure(client_key)
        raise HTTPException(404, "Mã PIN không đúng hoặc phòng đã kết thúc")
    pin_limiter.reset(client_key)

    r_type = room.get("room_type") or "live_quiz"
    if expected_room_type == "practice_live" and r_type != "practice_live":
        raise HTTPException(400, "Mã PIN này thuộc phòng Live Quiz (chơi trên Web), không phải phòng Excel Practice Live.")
    if expected_room_type == "live_quiz" and r_type == "practice_live":
        raise HTTPException(400, "Đây là phòng Excel Practice Live — vui lòng mở Microsoft Excel → Add-in ExcelPractice để tham gia bằng mã PIN này!")

    if room["status"] != "lobby" and not room["allow_late_join"]:
        raise HTTPException(403, "Trận đấu đã bắt đầu và không cho phép vào muộn")

    settings = json.loads(room["settings_json"] or "{}")
    max_players = max(2, int(settings.get("maxPlayers") or 200))
    cur_count = len(get_players(db, room["id"]))
    if cur_count >= max_players:
        raise HTTPException(403, f"Phòng thi đã đầy ({cur_count}/{max_players} người chơi)")

    nick = nickname.strip()
    if not nick:
        raise HTTPException(400, "Vui lòng nhập nickname")
    if room["official_mode"] and (not student_name.strip() or not student_code.strip()):
        raise HTTPException(400, "Phòng thi chính thức yêu cầu nhập Họ tên và MSSV")

    # Prevent duplicate nickname in same room unless same student_code re-joining
    existing = db.fetchone(
        "SELECT * FROM room_players WHERE room_id = ? AND lower(nickname) = lower(?)",
        (room["id"], nick),
    )
    if existing:
        if student_code.strip() and existing["student_code"].lower() == student_code.strip().lower():
            player_id = existing["id"]
        else:
            raise HTTPException(409, f"Nickname '{nick}' đã có người dùng trong phòng này")
    else:
        player_id = "pl_" + uuid.uuid4().hex[:10]
        now = _now_iso()
        team_id = ""
        if room["mode"] == "team_pk":
            settings = json.loads(room["settings_json"] or "{}")
            tcount = max(2, min(4, int(settings.get("teamCount", 2))))
            existing_players = get_players(db, room["id"])
            counts = {f"team_{i}": 0 for i in range(1, tcount + 1)}
            for ep in existing_players:
                tid = ep.get("team_id") or "team_1"
                if tid in counts:
                    counts[tid] += 1
            team_id = min(counts, key=lambda k: counts[k])
        db.execute(
            """INSERT INTO room_players(
                id, room_id, nickname, avatar_json, student_name, student_code, team_id, joined_at, last_seen_at
            ) VALUES(?,?,?,?,?,?,?,?,?)""",
            (
                player_id,
                room["id"],
                nick,
                json.dumps(avatar or {"character": "owl", "color": "#4f46e5"}, ensure_ascii=False),
                student_name.strip(),
                student_code.strip(),
                team_id,
                now,
                now,
            ),
        )
        db.commit()

    token = issue_token({"roomId": room["id"], "playerId": player_id, "role": "player"}, ttl_seconds=6 * 3600)
    player = db.fetchone("SELECT * FROM room_players WHERE id = ?", (player_id,))
    return {
        "roomId": room["id"],
        "pin": room["pin"],
        "title": room["title"],
        "mode": room["mode"],
        "status": room["status"],
        "officialMode": bool(room["official_mode"]),
        "hasWorkbook": bool(room.get("workbook_key")),
        "playerId": player_id,
        "playerToken": token,
        "player": _player_public(player),
    }


def _answer_counts(raw_q: dict[str, Any], q_answers: list[dict[str, Any]]) -> list[int]:
    q_type = raw_q.get("qType") or "mcq_single"
    if q_type not in ("mcq_single", "mcq_multi", "true_false"):
        return []
    payload = raw_q.get("payload") or {}
    opts = payload.get("options") or (["Đúng", "Sai"] if q_type == "true_false" else [])
    counts = [0] * len(opts)
    for row in q_answers:
        try:
            ans = json.loads(row.get("answer_json") or "{}")
        except Exception:
            ans = {}
        if "index" in ans and ans["index"] is not None:
            try:
                i = int(ans["index"])
                if 0 <= i < len(counts):
                    counts[i] += 1
            except (TypeError, ValueError):
                pass
        elif isinstance(ans.get("indices"), list):
            for x in ans["indices"]:
                try:
                    i = int(x)
                    if 0 <= i < len(counts):
                        counts[i] += 1
                except (TypeError, ValueError):
                    pass
    return counts


def _question_duration_sec(q: dict[str, Any], settings: dict[str, Any]) -> int:
    if q.get("timeLimitSec"):
        return max(5, int(q["timeLimitSec"]))
    if q.get("qType") == "excel_task":
        return max(10, int(settings.get("practicalTimeSec", 90)))
    return max(5, int(settings.get("questionTimeSec", 25)))


def _build_rich_reveal(raw_q: dict[str, Any], q_answers: list[dict[str, Any]], players: list[dict[str, Any]]) -> dict[str, Any]:
    rev = reveal_payload(raw_q)
    rev["answerCounts"] = _answer_counts(raw_q, q_answers)
    total_ans = len(q_answers)
    correct_ans = [a for a in q_answers if a.get("is_correct")]
    rev["totalAnswers"] = total_ans
    rev["correctRate"] = round((len(correct_ans) / total_ans) * 100) if total_ans > 0 else 0

    fastest = None
    if correct_ans:
        best = min(correct_ans, key=lambda a: int(a.get("response_ms") or 999999))
        p_map = {p["id"]: p for p in players}
        fp = p_map.get(best["player_id"])
        if fp:
            fastest = {
                "id": fp["id"],
                "nickname": fp["nickname"],
                "avatar": json.loads(fp.get("avatar_json") or "{}"),
                "responseMs": int(best.get("response_ms") or 0),
            }
    rev["fastestPlayer"] = fastest

    if (raw_q.get("qType") or "mcq_single") == "short_text":
        wrong_counts: dict[str, int] = defaultdict(int)
        for a in q_answers:
            if not a.get("is_correct"):
                try:
                    txt = str(json.loads(a.get("answer_json") or "{}").get("text") or "").strip()
                except Exception:
                    txt = ""
                if txt:
                    wrong_counts[txt] += 1
        top_wrong = sorted(wrong_counts.items(), key=lambda kv: -kv[1])[:3]
        rev["topWrongAnswers"] = [{"text": k, "count": v} for k, v in top_wrong]
    return rev


def build_room_state(room_id: str, player_id: str = "", include_host_info: bool = False) -> dict[str, Any]:
    db = _db()
    room = db.fetchone("SELECT * FROM rooms WHERE id = ?", (room_id,))
    if not room:
        raise HTTPException(404, "Không tìm thấy phòng")
    questions = json.loads(room["questions_json"] or "[]")
    settings = json.loads(room["settings_json"] or "{}")
    mode = get_mode(room["mode"])
    idx = int(room["current_index"])
    players = get_players(db, room_id)
    leaderboard = get_leaderboard(db, room)
    mode_summary = mode.build_mode_summary(room, players)

    me = None
    if player_id:
        for row in leaderboard:
            if row["id"] == player_id:
                me = row
                break

    effective_idx = idx
    player_finished = False
    if not mode.is_synchronous and player_id and me is not None and room["status"] == "question":
        effective_idx = int(me.get("position", 0))
        if effective_idx >= len(questions):
            player_finished = True

    current_q = None
    reveal = None
    my_answer = None
    answered_count = 0
    if not player_finished and 0 <= effective_idx < len(questions):
        raw_q = questions[effective_idx]
        current_q = sanitize_question_for_client(raw_q, effective_idx, len(questions))
        current_q["timeLimitSec"] = _question_duration_sec(raw_q, settings)
        answered_count = db.fetchone(
            "SELECT COUNT(*) AS n FROM room_answers WHERE room_id = ? AND question_index = ?",
            (room_id, effective_idx),
        )["n"]
        if room["status"] in ("reveal", "leaderboard", "finished"):
            q_answers = db.fetchall(
                "SELECT * FROM room_answers WHERE room_id = ? AND question_index = ?",
                (room_id, effective_idx),
            )
            reveal = _build_rich_reveal(raw_q, q_answers, players)
        if player_id:
            ans = db.fetchone(
                "SELECT * FROM room_answers WHERE room_id = ? AND player_id = ? AND question_index = ?",
                (room_id, player_id, effective_idx),
            )
            if ans:
                try:
                    parsed_ans = json.loads(ans["answer_json"] or "{}")
                except Exception:
                    parsed_ans = {}
                try:
                    c_details = json.loads(ans.get("criteria_details_json") or "[]")
                except Exception:
                    c_details = []
                if mode.is_synchronous and room["status"] in ("question", "intro", "countdown"):
                    # Không lộ đúng/sai hay điểm trước khi kết thúc câu hỏi ở chế độ đồng bộ.
                    my_answer = {
                        "locked": True,
                        "responseMs": int(ans["response_ms"]),
                        "answer": parsed_ans,
                    }
                else:
                    my_answer = {
                        "locked": True,
                        "isCorrect": bool(ans["is_correct"]),
                        "pointsAwarded": int(ans["points_awarded"]),
                        "streakBonus": int(ans["streak_bonus"]),
                        "responseMs": int(ans["response_ms"]),
                        "criteriaPassed": int(ans["criteria_passed"]),
                        "criteriaTotal": int(ans["criteria_total"]),
                        "criteriaDetails": c_details,
                        "answer": parsed_ans,
                    }

    public_settings = {k: v for k, v in settings.items() if not str(k).startswith("_")}
    state: dict[str, Any] = {
        "roomId": room["id"],
        "pin": room["pin"],
        "title": room["title"],
        "mode": room["mode"],
        "roomType": room.get("room_type") or "live_quiz",
        "isSynchronous": mode.is_synchronous,
        "status": room["status"],
        "paused": bool(settings.get("_paused")),
        "pausedRemainingMs": int(settings.get("_pausedRemainingMs") or 0),
        "countdownEndsAt": str(settings.get("_countdownEndsAt") or ""),
        "introEndsAt": str(settings.get("_introEndsAt") or ""),
        "officialMode": bool(room["official_mode"]),
        "allowLateJoin": bool(room["allow_late_join"]),
        "hasWorkbook": bool(room.get("workbook_key")),
        "workbookHash": room.get("workbook_hash") or "",
        "questionCount": len(questions),
        "currentIndex": effective_idx,
        "playerFinished": player_finished,
        "questionStartedAt": room["question_started_at"],
        "questionEndsAt": room["question_ends_at"],
        "serverNow": _now_iso(),
        "answeredCount": answered_count,
        "playerCount": len(players),
        "onlinePlayerIds": list(hub.online_player_ids(room_id)),
        "hostOnline": hub.has_online_host(room_id),
        "players": [_player_public(p) for p in players],
        "leaderboard": leaderboard,
        "modeSummary": mode_summary,
        "badges": compute_match_badges(leaderboard, len(questions)) if room["status"] == "finished" else [],
        "question": current_q,
        "reveal": reveal,
        "myAnswer": my_answer,
        "me": me,
        "settings": public_settings,
    }
    if include_host_info:
        state["hostId"] = room["host_id"]
    return state


async def assign_teams(room_id: str, host_id: str, assignments: dict[str, str], is_admin: bool = False) -> dict[str, Any]:
    db = _db()
    room = db.fetchone("SELECT * FROM rooms WHERE id = ?", (room_id,))
    if not room:
        raise HTTPException(404, "Không tìm thấy phòng")
    if not is_admin and room["host_id"] != host_id:
        raise HTTPException(403, "Chỉ chủ phòng mới có quyền chia đội")
    for pid, tid in assignments.items():
        db.execute("UPDATE room_players SET team_id = ? WHERE id = ? AND room_id = ?", (tid, pid, room_id))
    db.commit()
    state = build_room_state(room_id, include_host_info=True)
    await hub.broadcast(room_id, "leaderboard_update", {"leaderboard": state["leaderboard"], "modeSummary": state["modeSummary"]})
    return state


async def setup_pvp_pairings(room_id: str, host_id: str, custom_pairs: list[list[str]] | None = None, is_admin: bool = False) -> dict[str, Any]:
    db = _db()
    room = db.fetchone("SELECT * FROM rooms WHERE id = ?", (room_id,))
    if not room:
        raise HTTPException(404, "Không tìm thấy phòng")
    if not is_admin and room["host_id"] != host_id:
        raise HTTPException(403, "Chỉ chủ phòng mới có quyền ghép cặp")
    settings = json.loads(room["settings_json"] or "{}")
    players = [p for p in get_players(db, room_id) if not p.get("eliminated")]
    current_round = int((settings.get("pvpBracket") or {}).get("round", 0)) + 1
    matches = []
    if custom_pairs:
        for i, pair in enumerate(custom_pairs):
            p1 = pair[0] if len(pair) > 0 else ""
            p2 = pair[1] if len(pair) > 1 else ""
            matches.append({"matchId": f"r{current_round}_m{i+1}", "round": current_round, "p1Id": p1, "p2Id": p2, "winnerId": p1 if not p2 else ""})
    else:
        ids = [p["id"] for p in players]
        for i in range(0, len(ids), 2):
            p1 = ids[i]
            p2 = ids[i + 1] if i + 1 < len(ids) else ""
            matches.append({"matchId": f"r{current_round}_m{i//2+1}", "round": current_round, "p1Id": p1, "p2Id": p2, "winnerId": p1 if not p2 else ""})
    settings["pvpBracket"] = {"round": current_round, "matches": matches}
    db.execute("UPDATE rooms SET settings_json = ? WHERE id = ?", (json.dumps(settings, ensure_ascii=False), room_id))
    db.commit()
    state = build_room_state(room_id, include_host_info=True)
    await hub.broadcast(room_id, "leaderboard_update", {"leaderboard": state["leaderboard"], "modeSummary": state["modeSummary"]})
    return state


async def advance_pvp_round(room_id: str, host_id: str, is_admin: bool = False) -> dict[str, Any]:
    db = _db()
    room = db.fetchone("SELECT * FROM rooms WHERE id = ?", (room_id,))
    if not room:
        raise HTTPException(404, "Không tìm thấy phòng")
    if not is_admin and room["host_id"] != host_id:
        raise HTTPException(403, "Chỉ chủ phòng mới có quyền qua vòng")
    settings = json.loads(room["settings_json"] or "{}")
    bracket = settings.get("pvpBracket") or {"round": 1, "matches": []}
    pmap = {p["id"]: p for p in get_players(db, room_id)}
    winners: list[str] = []
    losers: list[str] = []
    for m in bracket.get("matches", []):
        p1 = pmap.get(m.get("p1Id"))
        p2 = pmap.get(m.get("p2Id"))
        if p1 and not p2:
            m["winnerId"] = p1["id"]
            winners.append(p1["id"])
        elif p1 and p2:
            k1 = (int(p1["score"]), -int(p1["total_time_ms"]))
            k2 = (int(p2["score"]), -int(p2["total_time_ms"]))
            w_id, l_id = (p1["id"], p2["id"]) if k1 >= k2 else (p2["id"], p1["id"])
            m["winnerId"] = w_id
            winners.append(w_id)
            losers.append(l_id)
    for lid in losers:
        db.execute("UPDATE room_players SET eliminated = 1 WHERE id = ?", (lid,))
    db.execute("UPDATE rooms SET settings_json = ? WHERE id = ?", (json.dumps(settings, ensure_ascii=False), room_id))
    db.commit()
    if len(winners) <= 1:
        return await finish_room(room_id, host_id, is_admin=is_admin)
    return await setup_pvp_pairings(room_id, host_id, is_admin=is_admin)


async def start_or_advance_question(room_id: str, host_id: str, is_admin: bool = False) -> dict[str, Any]:
    db = _db()
    room = db.fetchone("SELECT * FROM rooms WHERE id = ?", (room_id,))
    if not room:
        raise HTTPException(404, "Không tìm thấy phòng")
    if not is_admin and room["host_id"] != host_id:
        raise HTTPException(403, "Chỉ chủ phòng mới có quyền điều khiển trận đấu")
    if room["status"] == "finished":
        raise HTTPException(400, "Trận đấu đã kết thúc")

    mode = get_mode(room["mode"])
    questions = json.loads(room["questions_json"] or "[]")
    settings = json.loads(room["settings_json"] or "{}")

    if room["mode"] == "pvp_1v1" and not settings.get("pvpBracket"):
        await setup_pvp_pairings(room_id, host_id, is_admin=is_admin)
        room = db.fetchone("SELECT * FROM rooms WHERE id = ?", (room_id,))
        settings = json.loads(room["settings_json"] or "{}")

    if room["mode"] == "survival":
        survivors = [p for p in get_players(db, room_id) if not p.get("eliminated")]
        if int(room["current_index"]) >= 0 and len(survivors) <= 1:
            return await finish_room(room_id, host_id, is_admin=is_admin)

    # Asynchronous modes (self_paced, race): launch all questions with shared contest deadline
    if not mode.is_synchronous:
        if room["status"] != "lobby":
            return await finish_room(room_id, host_id, is_admin=is_admin)
        total_sec = max(30, int(settings.get("contestTimeSec") or sum(_question_duration_sec(q, settings) for q in questions)))
        now = _now()
        ends = now + timedelta(seconds=total_sec)
        db.execute("UPDATE room_players SET position = 0 WHERE room_id = ?", (room_id,))
        db.execute(
            "UPDATE rooms SET status='question', current_index=0, question_started_at=?, question_ends_at=?, started_at=? WHERE id=?",
            (now.isoformat(), ends.isoformat(), now.isoformat(), room_id),
        )
        db.commit()
        sanitized = sanitize_question_for_client(questions[0], 0, len(questions))
        sanitized["timeLimitSec"] = total_sec
        await hub.broadcast(room_id, "contest_started", {"roomId": room_id, "questionCount": len(questions), "isSynchronous": False})
        await hub.broadcast(
            room_id,
            "question_started",
            {
                "index": 0,
                "total": len(questions),
                "question": sanitized,
                "questionStartedAt": now.isoformat(),
                "questionEndsAt": ends.isoformat(),
                "durationSec": total_sec,
            },
        )
        return build_room_state(room_id, include_host_info=True)

    next_idx = int(room["current_index"]) + 1
    if next_idx >= len(questions):
        return await finish_room(room_id, host_id, is_admin=is_admin)

    was_lobby = room["status"] == "lobby"
    started_at = room["started_at"] or _now_iso()
    for k in ("_paused", "_pausedRemainingMs", "_countdownEndsAt", "_introEndsAt"):
        settings.pop(k, None)

    countdown_sec = int(settings.get("countdownSec") or 0) if was_lobby else 0
    if was_lobby:
        db.execute("UPDATE rooms SET started_at=? WHERE id=?", (started_at, room_id))
        db.commit()
        await hub.broadcast(room_id, "contest_started", {"roomId": room_id, "questionCount": len(questions), "isSynchronous": True})

    if countdown_sec > 0:
        now = _now()
        cd_ends = now + timedelta(seconds=countdown_sec)
        settings["_countdownEndsAt"] = cd_ends.isoformat()
        db.execute(
            "UPDATE rooms SET status='countdown', current_index=?, settings_json=? WHERE id=?",
            (next_idx, json.dumps(settings, ensure_ascii=False), room_id),
        )
        db.commit()
        await hub.broadcast(
            room_id,
            "countdown_started",
            {"index": next_idx, "seconds": countdown_sec, "countdownEndsAt": cd_ends.isoformat()},
        )
        hub.schedule_phase(room_id, countdown_sec, lambda: _enter_intro_or_question(room_id, next_idx))
        return build_room_state(room_id, include_host_info=True)

    return await _enter_intro_or_question(room_id, next_idx)


async def _enter_intro_or_question(room_id: str, q_index: int) -> dict[str, Any]:
    db = _db()
    room = db.fetchone("SELECT * FROM rooms WHERE id = ?", (room_id,))
    if not room or room["status"] == "finished":
        return build_room_state(room_id, include_host_info=True) if room else {}
    questions = json.loads(room["questions_json"] or "[]")
    settings = json.loads(room["settings_json"] or "{}")
    if q_index < 0 or q_index >= len(questions):
        return build_room_state(room_id, include_host_info=True)

    intro_sec = int(settings.get("introSec") or 0)
    if intro_sec > 0:
        q = questions[q_index]
        now = _now()
        intro_ends = now + timedelta(seconds=intro_sec)
        settings.pop("_countdownEndsAt", None)
        settings["_introEndsAt"] = intro_ends.isoformat()
        db.execute(
            "UPDATE rooms SET status='intro', current_index=?, settings_json=? WHERE id=?",
            (q_index, json.dumps(settings, ensure_ascii=False), room_id),
        )
        db.commit()
        sanitized = sanitize_question_for_client(q, q_index, len(questions))
        sanitized["timeLimitSec"] = _question_duration_sec(q, settings)
        await hub.broadcast(
            room_id,
            "question_intro",
            {
                "index": q_index,
                "total": len(questions),
                "question": sanitized,
                "introStartedAt": now.isoformat(),
                "introEndsAt": intro_ends.isoformat(),
                "durationSec": intro_sec,
            },
        )
        hub.schedule_phase(room_id, intro_sec, lambda: _enter_question(room_id, q_index))
        return build_room_state(room_id, include_host_info=True)

    return await _enter_question(room_id, q_index)


async def _enter_question(room_id: str, q_index: int) -> dict[str, Any]:
    db = _db()
    room = db.fetchone("SELECT * FROM rooms WHERE id = ?", (room_id,))
    if not room or room["status"] == "finished":
        return build_room_state(room_id, include_host_info=True) if room else {}
    questions = json.loads(room["questions_json"] or "[]")
    settings = json.loads(room["settings_json"] or "{}")
    if q_index < 0 or q_index >= len(questions):
        return build_room_state(room_id, include_host_info=True)

    q = questions[q_index]
    duration_sec = _question_duration_sec(q, settings)
    now = _now()
    ends = now + timedelta(seconds=duration_sec)
    started_at = room["started_at"] or now.isoformat()
    settings.pop("_countdownEndsAt", None)
    settings.pop("_introEndsAt", None)

    db.execute(
        """UPDATE rooms SET status='question', current_index=?, question_started_at=?, question_ends_at=?, started_at=?, settings_json=?
           WHERE id=?""",
        (q_index, now.isoformat(), ends.isoformat(), started_at, json.dumps(settings, ensure_ascii=False), room_id),
    )
    db.commit()

    sanitized = sanitize_question_for_client(q, q_index, len(questions))
    sanitized["timeLimitSec"] = duration_sec

    await hub.broadcast(
        room_id,
        "question_started",
        {
            "index": q_index,
            "total": len(questions),
            "question": sanitized,
            "questionStartedAt": now.isoformat(),
            "questionEndsAt": ends.isoformat(),
            "durationSec": duration_sec,
        },
    )
    hub.schedule_lock(room_id, q_index, duration_sec + 0.5)
    return build_room_state(room_id, include_host_info=True)


def _lock_question_sync(room_id: str, q_index: int | None) -> dict[str, Any]:
    """Phần truy vấn DB của việc khoá câu hỏi (chạy trong luồng riêng để không chặn các kết nối khác)."""
    db = _db()
    room = db.fetchone("SELECT * FROM rooms WHERE id = ?", (room_id,))
    if not room or room["status"] not in ("question", "intro"):
        return {"skip": True, "state": build_room_state(room_id, include_host_info=True) if room else {}}
    cur_idx = int(room["current_index"])
    if q_index is not None and cur_idx != q_index:
        return {"skip": True, "state": build_room_state(room_id, include_host_info=True)}

    questions = json.loads(room["questions_json"] or "[]")
    raw_q = questions[cur_idx]

    # Players who did not answer before deadline get 0 and streak reset
    q_answers = db.fetchall("SELECT * FROM room_answers WHERE room_id = ? AND question_index = ?", (room_id, cur_idx))
    answered_ids = {r["player_id"] for r in q_answers}
    players = get_players(db, room_id)
    now_iso = _now_iso()
    for p in players:
        if p["id"] not in answered_ids:
            db.execute("UPDATE room_players SET streak = 0, last_seen_at = ? WHERE id = ?", (now_iso, p["id"]))
    db.execute("UPDATE rooms SET status='reveal' WHERE id=?", (room_id,))
    db.commit()

    mode = get_mode(room["mode"])
    mode_meta = mode.on_question_end(room, cur_idx, get_players(db, room_id), question_answers=q_answers)
    for elim_id in mode_meta.get("eliminatedIds") or []:
        db.execute("UPDATE room_players SET eliminated = 1 WHERE id = ? AND room_id = ?", (elim_id, room_id))
    if mode_meta.get("eliminatedIds"):
        db.commit()

    updated_players = get_players(db, room_id)
    lb = get_leaderboard(db, {**room, "status": "reveal"})
    mode_summary = mode.build_mode_summary(room, updated_players)
    rev = _build_rich_reveal(raw_q, q_answers, updated_players)
    per_player_results: dict[str, dict[str, Any]] = {}
    for ans in q_answers:
        pid = str(ans["player_id"])
        try:
            parsed_ans = json.loads(ans["answer_json"] or "{}")
        except Exception:
            parsed_ans = {}
        try:
            c_details = json.loads(ans.get("criteria_details_json") or "[]")
        except Exception:
            c_details = []
        per_player_results[pid] = {
            "locked": True,
            "isCorrect": bool(ans["is_correct"]),
            "pointsAwarded": int(ans["points_awarded"]),
            "streakBonus": int(ans["streak_bonus"]),
            "responseMs": int(ans["response_ms"]),
            "criteriaPassed": int(ans["criteria_passed"]),
            "criteriaTotal": int(ans["criteria_total"]),
            "criteriaDetails": c_details,
            "answer": parsed_ans,
        }
    return {
        "skip": False,
        "cur_idx": cur_idx,
        "rev": rev,
        "lb": lb,
        "mode_meta": mode_meta,
        "mode_summary": mode_summary,
        "per_player_results": per_player_results,
    }


async def lock_current_question(room_id: str, q_index: int | None = None) -> dict[str, Any]:
    async with hub.room_lock(room_id):
        res = await asyncio.to_thread(_lock_question_sync, room_id, q_index)
        if res["skip"]:
            return res["state"]
        hub.cancel_timer(room_id)
        cur_idx = res["cur_idx"]
        await hub.broadcast_question_ended(
            room_id,
            {
                "index": cur_idx,
                "reveal": res["rev"],
                "leaderboard": res["lb"],
                "modeMeta": res["mode_meta"],
                "modeSummary": res["mode_summary"],
            },
            res["per_player_results"],
        )
        await hub.broadcast(room_id, "leaderboard_update", {"leaderboard": res["lb"], "modeSummary": res["mode_summary"], "index": cur_idx})
        return await asyncio.to_thread(build_room_state, room_id, "", True)


async def auto_lock_question(room_id: str, q_index: int):
    await lock_current_question(room_id, q_index=q_index)


async def advance_if_phase_expired(room_id: str) -> None:
    """Safeguard: advance countdown/intro/question if its server deadline has elapsed."""
    db = _db()
    room = db.fetchone("SELECT * FROM rooms WHERE id = ?", (room_id,))
    if not room:
        return
    settings = json.loads(room["settings_json"] or "{}")
    if settings.get("_paused"):
        return
    now = _now()
    cur_idx = int(room["current_index"])
    if room["status"] == "countdown":
        ends = _parse_iso(str(settings.get("_countdownEndsAt") or ""))
        if ends and now >= ends:
            await _enter_intro_or_question(room_id, cur_idx)
    elif room["status"] == "intro":
        ends = _parse_iso(str(settings.get("_introEndsAt") or ""))
        if ends and now >= ends:
            await _enter_question(room_id, cur_idx)
    elif room["status"] == "question":
        mode = get_mode(room["mode"])
        if mode.is_synchronous:
            ends = _parse_iso(str(room["question_ends_at"] or ""))
            if ends and now >= ends + timedelta(seconds=0.5):
                await lock_current_question(room_id, q_index=cur_idx)
            else:
                # Lưới an toàn: nếu tác vụ nền "khoá khi mọi người đã nộp" bị mất (khởi động lại, lỗi), lần đọc trạng thái kế tiếp sẽ khoá.
                st = await asyncio.to_thread(_post_submit_state_sync, room_id, cur_idx, room["mode"])
                if _everyone_answered(room_id, st["players"], st["answered"]):
                    await lock_current_question(room_id, q_index=cur_idx)


async def pause_room(room_id: str, host_id: str, is_admin: bool = False) -> dict[str, Any]:
    db = _db()
    room = db.fetchone("SELECT * FROM rooms WHERE id = ?", (room_id,))
    if not room:
        raise HTTPException(404, "Không tìm thấy phòng")
    if not is_admin and room["host_id"] != host_id:
        raise HTTPException(403, "Chỉ chủ phòng mới có quyền tạm dừng")
    if room["status"] not in ("countdown", "intro", "question"):
        raise HTTPException(400, "Chỉ có thể tạm dừng khi câu hỏi đang diễn ra")
    settings = json.loads(room["settings_json"] or "{}")
    if settings.get("_paused"):
        return build_room_state(room_id, include_host_info=True)

    hub.cancel_timer(room_id)
    now = _now()
    target_iso = (
        settings.get("_countdownEndsAt")
        if room["status"] == "countdown"
        else settings.get("_introEndsAt")
        if room["status"] == "intro"
        else room["question_ends_at"]
    )
    ends = _parse_iso(target_iso or "") or now
    remaining_ms = max(200, int((ends - now).total_seconds() * 1000))
    settings["_paused"] = True
    settings["_pausedRemainingMs"] = remaining_ms
    db.execute("UPDATE rooms SET settings_json = ? WHERE id = ?", (json.dumps(settings, ensure_ascii=False), room_id))
    db.commit()
    await hub.broadcast(room_id, "room_paused", {"status": room["status"], "remainingMs": remaining_ms})
    return build_room_state(room_id, include_host_info=True)


async def resume_room(room_id: str, host_id: str, is_admin: bool = False) -> dict[str, Any]:
    db = _db()
    room = db.fetchone("SELECT * FROM rooms WHERE id = ?", (room_id,))
    if not room:
        raise HTTPException(404, "Không tìm thấy phòng")
    if not is_admin and room["host_id"] != host_id:
        raise HTTPException(403, "Chỉ chủ phòng mới có quyền tiếp tục")
    settings = json.loads(room["settings_json"] or "{}")
    if not settings.get("_paused"):
        return build_room_state(room_id, include_host_info=True)

    remaining_ms = max(500, int(settings.get("_pausedRemainingMs") or 5000))
    now = _now()
    new_ends = now + timedelta(milliseconds=remaining_ms)
    cur_idx = int(room["current_index"])
    settings.pop("_paused", None)
    settings.pop("_pausedRemainingMs", None)

    if room["status"] == "countdown":
        settings["_countdownEndsAt"] = new_ends.isoformat()
        db.execute("UPDATE rooms SET settings_json = ? WHERE id = ?", (json.dumps(settings, ensure_ascii=False), room_id))
        db.commit()
        hub.schedule_phase(room_id, remaining_ms / 1000.0, lambda: _enter_intro_or_question(room_id, cur_idx))
    elif room["status"] == "intro":
        settings["_introEndsAt"] = new_ends.isoformat()
        db.execute("UPDATE rooms SET settings_json = ? WHERE id = ?", (json.dumps(settings, ensure_ascii=False), room_id))
        db.commit()
        hub.schedule_phase(room_id, remaining_ms / 1000.0, lambda: _enter_question(room_id, cur_idx))
    elif room["status"] == "question":
        questions = json.loads(room["questions_json"] or "[]")
        raw_q = questions[cur_idx]
        total_ms = _question_duration_sec(raw_q, settings) * 1000
        new_started = new_ends - timedelta(milliseconds=total_ms)
        db.execute(
            "UPDATE rooms SET question_started_at = ?, question_ends_at = ?, settings_json = ? WHERE id = ?",
            (new_started.isoformat(), new_ends.isoformat(), json.dumps(settings, ensure_ascii=False), room_id),
        )
        db.commit()
        hub.schedule_lock(room_id, cur_idx, (remaining_ms / 1000.0) + 0.5)

    updated = db.fetchone("SELECT * FROM rooms WHERE id = ?", (room_id,))
    await hub.broadcast(
        room_id,
        "room_resumed",
        {
            "status": updated["status"],
            "questionStartedAt": updated["question_started_at"],
            "questionEndsAt": updated["question_ends_at"],
            "countdownEndsAt": settings.get("_countdownEndsAt", ""),
            "introEndsAt": settings.get("_introEndsAt", ""),
            "remainingMs": remaining_ms,
        },
    )
    return build_room_state(room_id, include_host_info=True)


async def skip_question(room_id: str, host_id: str, is_admin: bool = False) -> dict[str, Any]:
    db = _db()
    room = db.fetchone("SELECT * FROM rooms WHERE id = ?", (room_id,))
    if not room:
        raise HTTPException(404, "Không tìm thấy phòng")
    if not is_admin and room["host_id"] != host_id:
        raise HTTPException(403, "Chỉ chủ phòng mới có quyền bỏ qua câu")
    hub.cancel_timer(room_id)
    return await start_or_advance_question(room_id, host_id, is_admin=is_admin)


async def toggle_leaderboard(room_id: str, host_id: str, is_admin: bool = False) -> dict[str, Any]:
    db = _db()
    room = db.fetchone("SELECT * FROM rooms WHERE id = ?", (room_id,))
    if not room:
        raise HTTPException(404, "Không tìm thấy phòng")
    if not is_admin and room["host_id"] != host_id:
        raise HTTPException(403, "Chỉ chủ phòng mới có quyền điều khiển bảng xếp hạng")
    if room["status"] not in ("reveal", "leaderboard"):
        raise HTTPException(400, "Chỉ bật/tắt bảng xếp hạng sau khi câu hỏi kết thúc")
    next_status = "leaderboard" if room["status"] == "reveal" else "reveal"
    db.execute("UPDATE rooms SET status = ? WHERE id = ?", (next_status, room_id))
    db.commit()
    lb = get_leaderboard(db, {**room, "status": next_status})
    await hub.broadcast(room_id, "leaderboard_toggled", {"status": next_status, "leaderboard": lb})
    return build_room_state(room_id, include_host_info=True)


async def finish_room(room_id: str, host_id: str, is_admin: bool = False) -> dict[str, Any]:
    db = _db()
    room = db.fetchone("SELECT * FROM rooms WHERE id = ?", (room_id,))
    if not room:
        raise HTTPException(404, "Không tìm thấy phòng")
    if not is_admin and room["host_id"] != host_id:
        raise HTTPException(403, "Chỉ chủ phòng mới có quyền kết thúc")
    hub.cancel_timer(room_id)
    now_iso = _now_iso()
    db.execute("UPDATE rooms SET status='finished', ended_at=? WHERE id=?", (now_iso, room_id))
    db.commit()
    lb = get_leaderboard(db, {**room, "status": "finished"})
    questions = json.loads(room["questions_json"] or "[]")
    badges = compute_match_badges(lb, len(questions))
    try:
        record_match_profiles(db, lb)
    except Exception:
        pass
    await hub.broadcast(room_id, "contest_ended", {"roomId": room_id, "leaderboard": lb, "badges": badges, "endedAt": now_iso})
    return build_room_state(room_id, include_host_info=True)


log = logging.getLogger("live_engine")


def _submit_player_answer_sync(
    room_id: str,
    player_id: str,
    q_index: int,
    answer: dict[str, Any],
    workbook_bytes: bytes | None,
) -> dict[str, Any]:
    """Toàn bộ phần chậm của một lượt nộp bài (đọc DB, chấm bài, ghi DB). Chạy trong luồng riêng nên không chặn
    WebSocket và các yêu cầu khác. Số truy vấn đã giảm từ ~12 xuống ~6: đọc phòng, đọc người chơi, đọc đáp án đã nộp,
    rồi ghi đáp án, cập nhật điểm, commit. Bảng xếp hạng/hạng được tính trong bộ nhớ."""
    db = _db()
    rate_key = f"{room_id}:{player_id}"
    try:
        submit_limiter.check(rate_key)
    except HTTPException:
        log_room_audit(db, player_id, "rate_limited_submit", room_id, {"qIndex": q_index})
        raise
    submit_limiter.record_failure(rate_key)

    room = db.fetchone("SELECT * FROM rooms WHERE id = ?", (room_id,))
    if not room:
        raise HTTPException(404, "Không tìm thấy phòng")
    players_before = get_players(db, room_id)
    player = next((p for p in players_before if p["id"] == player_id), None)
    if not player:
        raise HTTPException(403, "Bạn không thuộc phòng thi này")

    mode = get_mode(room["mode"])
    allowed, err_msg = mode.can_player_submit(room, player, q_index)
    if not allowed:
        raise HTTPException(403, err_msg)

    answered_before = {
        r["player_id"]
        for r in db.fetchall("SELECT player_id FROM room_answers WHERE room_id = ? AND question_index = ?", (room_id, q_index))
    }
    if player_id in answered_before:
        raise HTTPException(409, "Bạn đã nộp câu này rồi (không thể sửa lại)")

    now = _now()
    started = _parse_iso(room["question_started_at"]) or now
    ends = _parse_iso(room["question_ends_at"]) or now
    # 1.5s grace for network latency only
    if now > ends + timedelta(seconds=1.5):
        log_room_audit(db, player_id, "late_submit_rejected", room_id, {"qIndex": q_index})
        raise HTTPException(403, "Đã hết thời gian trả lời câu hỏi này")

    questions = json.loads(room["questions_json"] or "[]")
    settings = json.loads(room["settings_json"] or "{}")
    if settings.get("_paused"):
        raise HTTPException(403, "Trận đấu đang tạm dừng, vui lòng chờ chủ phòng tiếp tục")
    raw_q = questions[q_index]
    q_type = raw_q.get("qType") or "mcq_single"
    limit_sec = _question_duration_sec(raw_q, settings)
    response_ms = max(100, min(limit_sec * 1000, int((now - started).total_seconds() * 1000)))

    is_practical = q_type == "excel_task"
    criteria_details: list[dict[str, Any]] = []
    if is_practical:
        if not workbook_bytes:
            raise HTTPException(400, "Câu thực hành cần gửi kèm file workbook từ Excel Add-in")
        expected_sheet = str((raw_q.get("payload") or {}).get("sheet") or "")
        try:
            verify_xlsx_workbook(workbook_bytes, expected_sheet=expected_sheet)
        except HTTPException as ex:
            log_room_audit(db, player_id, "workbook_verification_failed", room_id, {"qIndex": q_index, "reason": ex.detail})
            raise
        with tempfile.TemporaryDirectory() as td:
            wb_path = Path(td) / "live_work.xlsx"
            wb_path.write_bytes(workbook_bytes)
            gr = grade_task_workbook(wb_path, task_spec=raw_q.get("graderSpec") or {}, tmp_dir=Path(td))
            is_correct = bool(gr.get("correct"))
            passed_c = int(gr.get("criteriaPassed") or 0)
            total_c = max(1, int(gr.get("criteriaTotal") or 1))
            criteria_details = list(gr.get("checks") or [])
    else:
        is_correct, passed_c, total_c = grade_quiz_answer(raw_q, answer)

    breakdown = compute_question_score(
        is_correct=is_correct,
        criteria_passed=passed_c,
        criteria_total=total_c,
        response_ms=response_ms,
        time_limit_ms=limit_sec * 1000,
        prev_streak=int(player["streak"]),
        is_practical=is_practical,
        settings=settings,
        question_points=int(raw_q.get("points") or 1000),
    )

    prev_rank = next((p["rank"] for p in mode.build_leaderboard(room, players_before) if p["id"] == player_id), 0)

    new_score = int(player["score"]) + breakdown.points_awarded
    new_max_streak = max(int(player["max_streak"]), breakdown.new_streak)
    new_correct = int(player["correct_count"]) + (1 if is_correct else 0)
    new_time_ms = int(player["total_time_ms"]) + response_ms
    new_pos = int(player.get("position", 0)) + (1 if not mode.is_synchronous else 0)

    try:
        db.execute(
            """INSERT INTO room_answers(
                id, room_id, player_id, question_index, question_id, answer_json,
                is_correct, criteria_passed, criteria_total, criteria_details_json,
                points_awarded, streak_bonus, response_ms, submitted_at
            ) VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?)""",
            (
                "ra_" + uuid.uuid4().hex[:10],
                room_id,
                player_id,
                q_index,
                raw_q.get("id", f"q_{q_index}"),
                json.dumps(answer, ensure_ascii=False),
                1 if is_correct else 0,
                passed_c,
                total_c,
                json.dumps(criteria_details, ensure_ascii=False),
                breakdown.points_awarded,
                breakdown.streak_bonus,
                response_ms,
                now.isoformat(),
            ),
        )
    except Exception:
        raise HTTPException(409, "Bạn đã nộp câu này rồi")

    db.execute(
        """UPDATE room_players SET
            score=?, streak=?, max_streak=?, correct_count=?, total_time_ms=?, position=?, last_seen_at=?
           WHERE id=?""",
        (new_score, breakdown.new_streak, new_max_streak, new_correct, new_time_ms, new_pos, now.isoformat(), player_id),
    )
    db.commit()

    # Hạng và tóm tắt chế độ tính ngay trong bộ nhớ từ danh sách đã đọc (không đọc lại DB).
    updated_me = {
        **player, "score": new_score, "streak": breakdown.new_streak, "max_streak": new_max_streak,
        "correct_count": new_correct, "total_time_ms": new_time_ms, "position": new_pos, "last_seen_at": now.isoformat(),
    }
    players_after = [updated_me if p["id"] == player_id else p for p in players_before]
    ranked_after = mode.build_leaderboard(room, players_after)
    mode_summary = mode.build_mode_summary(room, players_after)
    new_rank = next((p["rank"] for p in ranked_after if p["id"] == player_id), 0)
    overtook = prev_rank > 0 and new_rank > 0 and new_rank < prev_rank

    next_q = None
    player_finished = False
    if not mode.is_synchronous:
        if new_pos < len(questions):
            next_q = sanitize_question_for_client(questions[new_pos], new_pos, len(questions))
            next_q["timeLimitSec"] = _question_duration_sec(questions[new_pos], settings)
        else:
            player_finished = True

    if mode.is_synchronous:
        # Chế độ đồng bộ: chỉ xác nhận đã ghi nhận đáp án, KHÔNG tiết lộ đúng/sai hay điểm trước lúc công bố.
        response_payload: dict[str, Any] = {
            "ok": True,
            "locked": True,
            "responseMs": response_ms,
        }
    else:
        response_payload = {
            "ok": True,
            "locked": True,
            "isCorrect": is_correct,
            "criteriaPassed": passed_c,
            "criteriaTotal": total_c,
            "criteriaDetails": criteria_details,
            "pointsAwarded": breakdown.points_awarded,
            "baseEarned": breakdown.base_earned,
            "streakBonus": breakdown.streak_bonus,
            "streak": breakdown.new_streak,
            "totalScore": new_score,
            "rank": new_rank,
            "prevRank": prev_rank,
            "overtook": overtook,
            "responseMs": response_ms,
            "nextQuestion": next_q,
            "playerFinished": player_finished,
            "modeSummary": mode_summary,
        }

    return {
        "response": response_payload,
        "post": {"sync": mode.is_synchronous, "q_count": len(questions), "host_id": room["host_id"], "mode": room["mode"]},
    }


def _post_submit_state_sync(room_id: str, q_index: int, mode_name: str) -> dict[str, Any]:
    """Đọc trạng thái MỚI NHẤT sau khi có người nộp (kể cả những người nộp cùng lúc), để quyết định có khoá câu hỏi không."""
    db = _db()
    room = db.fetchone("SELECT * FROM rooms WHERE id = ?", (room_id,))
    players = get_players(db, room_id)
    answered = {
        r["player_id"]
        for r in db.fetchall("SELECT player_id FROM room_answers WHERE room_id = ? AND question_index = ?", (room_id, q_index))
    }
    mode = get_mode(mode_name)
    lb = [_player_public(p) for p in mode.build_leaderboard(room, players)] if room else []
    summary = mode.build_mode_summary(room, players) if room else {}
    return {"players": players, "answered": answered, "lb": lb, "summary": summary}


def _expected_player_ids(room_id: str, players: list[dict[str, Any]]) -> set[str]:
    """Những người câu hỏi còn phải chờ: người chơi còn trong cuộc, trừ người đã từng kết nối WS rồi rớt mạng
    (để một người rớt mạng không làm cả phòng chờ hết giờ). Người chưa từng mở WS vẫn được chờ."""
    active = [p for p in players if not p.get("eliminated")]
    dropped = hub.ever_connected_players.get(room_id, set()) - hub.online_player_ids(room_id)
    expected = [p for p in active if p["id"] not in dropped] or active
    return {p["id"] for p in expected}


def _everyone_answered(room_id: str, players: list[dict[str, Any]], answered: set[str]) -> bool:
    target = _expected_player_ids(room_id, players)
    return bool(target) and target.issubset(answered)


async def _after_submit(room_id: str, q_index: int, post: dict[str, Any]) -> None:
    """Chạy SAU khi đã trả lời HTTP cho người nộp: thông báo tiến độ (gộp) và tự khoá câu khi mọi người đã nộp."""
    try:
        st = await asyncio.to_thread(_post_submit_state_sync, room_id, q_index, post["mode"])
        players, answered = st["players"], st["answered"]
        active = [p for p in players if not p.get("eliminated")]
        target_ids = _expected_player_ids(room_id, players)

        hub.queue_progress(
            room_id,
            {"index": q_index, "answeredCount": len(answered), "playerCount": len(active), "onlineCount": len(target_ids)},
            {"leaderboard": st["lb"], "modeSummary": st["summary"], "index": q_index},
        )
        if post["sync"] and _everyone_answered(room_id, players, answered):
            # Chờ một nhịp ngắn để phản hồi HTTP của người nộp cuối cùng kịp đến máy họ trước thông báo "hết câu".
            await asyncio.sleep(0.1)
            await lock_current_question(room_id, q_index=q_index)
        elif not post["sync"] and all(int(p.get("position", 0)) >= post["q_count"] for p in players):
            await finish_room(room_id, post["host_id"], is_admin=True)
    except Exception:
        log.exception("after_submit failed (room %s, q %s)", room_id, q_index)


async def submit_player_answer(
    room_id: str,
    player_id: str,
    q_index: int,
    answer: dict[str, Any],
    workbook_bytes: bytes | None = None,
) -> dict[str, Any]:
    out = await asyncio.to_thread(_submit_player_answer_sync, room_id, player_id, q_index, answer, workbook_bytes)
    # Trả lời cho người nộp NGAY; thông báo cho cả phòng và khoá câu hỏi xử lý ở nền.
    asyncio.create_task(_after_submit(room_id, q_index, out["post"]))
    return out["response"]
