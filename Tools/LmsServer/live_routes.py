"""Live Game REST & WebSocket routes (/api/live/*, /ws/live/{room_id})."""
import json
import os
from pathlib import Path
from typing import Any

from fastapi import APIRouter, Depends, File, Form, Header, HTTPException, Query, Request, UploadFile, WebSocket, WebSocketDisconnect
from fastapi.responses import PlainTextResponse, Response
from pydantic import BaseModel, Field

from auth import decode_token, require_teacher, require_user, resolve_user
from db import get_db
from game_modes import list_modes
from live_analytics import build_room_report, export_room_report_csv, export_room_report_xlsx, get_or_create_profile, update_avatar_profile
from live_engine import (
    advance_if_phase_expired,
    advance_pvp_round,
    assign_teams,
    build_room_state,
    create_room,
    finish_room,
    get_leaderboard,
    hub,
    join_room_by_pin,
    lock_current_question,
    pause_room,
    resume_room,
    setup_pvp_pairings,
    skip_question,
    start_or_advance_question,
    submit_player_answer,
    toggle_leaderboard,
)
from scoring import SCORING_PRESETS
from storage import get_storage

router = APIRouter(tags=["live"])


def _extract_bearer(authorization: str | None) -> str:
    if not authorization:
        return ""
    if authorization.lower().startswith("bearer "):
        return authorization[7:].strip()
    return authorization.strip()


def _require_room_player(room_id: str, authorization: str | None) -> dict[str, Any]:
    tok = _extract_bearer(authorization)
    if not tok:
        raise HTTPException(401, "Thiếu token người chơi")
    claims = decode_token(tok)
    if claims.get("role") != "player" or claims.get("roomId") != room_id or not claims.get("playerId"):
        raise HTTPException(403, "Token không thuộc phòng thi đấu này")
    return claims


def _require_room_host(room_id: str, authorization: str | None) -> tuple[str, bool]:
    tok = _extract_bearer(authorization)
    if not tok:
        raise HTTPException(401, "Thiếu token chủ phòng")
    db = get_db()
    room = db.fetchone("SELECT id, host_id FROM rooms WHERE id = ?", (room_id,))
    if not room:
        raise HTTPException(404, "Không tìm thấy phòng")
    # Try standard user / ADMIN_TOKEN first
    user = resolve_user(authorization)
    if user and user.get("role") in ("admin", "teacher"):
        if user["role"] == "admin" or room["host_id"] == user["id"]:
            return user["id"], user["role"] == "admin"
        raise HTTPException(403, "Chỉ chủ phòng hoặc quản trị viên mới có quyền điều khiển phòng này")
    claims = decode_token(tok)
    if claims.get("role") == "host" and claims.get("roomId") == room_id:
        return str(claims.get("hostId") or ""), False
    raise HTTPException(403, "Không có quyền điều khiển phòng này")


class CreateRoomIn(BaseModel):
    examSetId: str = ""
    title: str = ""
    mode: str = "classic"
    roomType: str = ""
    officialMode: bool = False
    allowLateJoin: bool = True
    settings: dict[str, Any] = Field(default_factory=dict)
    questions: list[dict[str, Any]] | None = None


class JoinRoomIn(BaseModel):
    pin: str
    nickname: str
    avatar: dict[str, Any] = Field(default_factory=dict)
    studentName: str = ""
    studentCode: str = ""
    expectedRoomType: str = ""


class SubmitQuizAnswerIn(BaseModel):
    questionIndex: int
    answer: dict[str, Any] = Field(default_factory=dict)


@router.get("/api/live/presets")
def live_presets():
    return {"presets": SCORING_PRESETS, "modes": list_modes()}


@router.get("/api/live/rooms")
def list_rooms(roomType: str = "", user: dict = Depends(require_user)):
    db = get_db()
    rows = (
        db.fetchall("SELECT id, pin, host_id, exam_set_id, title, mode, room_type, status, official_mode, current_index, created_at, started_at, ended_at FROM rooms ORDER BY created_at DESC LIMIT 50")
        if user["role"] == "admin"
        else db.fetchall("SELECT id, pin, host_id, exam_set_id, title, mode, room_type, status, official_mode, current_index, created_at, started_at, ended_at FROM rooms WHERE host_id = ? ORDER BY created_at DESC LIMIT 50", (user["id"],))
    )
    if roomType in ("live_quiz", "practice_live"):
        rows = [r for r in rows if (r.get("room_type") or "live_quiz") == roomType]
    return rows


@router.post("/api/live/rooms")
def api_create_room(req: CreateRoomIn, user: dict = Depends(require_user)):
    return create_room(
        host_user=user,
        exam_set_id=req.examSetId,
        title=req.title,
        mode=req.mode,
        official_mode=req.officialMode,
        allow_late_join=req.allowLateJoin,
        raw_settings=req.settings,
        inline_questions=req.questions,
        room_type=req.roomType,
    )


@router.post("/api/live/rooms/join")
async def api_join_room(req: JoinRoomIn, request: Request):
    forwarded = request.headers.get("x-forwarded-for", "").split(",")[0].strip()
    client_ip = forwarded or (request.client.host if request.client else "unknown")
    joined = join_room_by_pin(
        pin=req.pin,
        nickname=req.nickname,
        avatar=req.avatar,
        student_name=req.studentName,
        student_code=req.studentCode,
        client_key=client_ip,
        expected_room_type=req.expectedRoomType,
    )
    state = build_room_state(joined["roomId"], player_id=joined["playerId"])
    await hub.broadcast(
        joined["roomId"],
        "player_joined",
        {
            "player": joined["player"],
            "players": state["players"],
            "playerCount": state["playerCount"],
        },
    )
    return {**joined, "state": state}


class UpdateRoomPlayerIn(BaseModel):
    nickname: str = ""
    avatar: dict[str, Any] = Field(default_factory=dict)


@router.put("/api/live/rooms/{room_id}/player")
async def api_update_room_player(room_id: str, req: UpdateRoomPlayerIn, authorization: str | None = Header(None)):
    claims = _require_room_player(room_id, authorization)
    player_id = str(claims.get("playerId") or "")
    db = get_db()
    room = db.fetchone("SELECT id, status FROM rooms WHERE id = ?", (room_id,))
    if not room:
        raise HTTPException(404, "Không tìm thấy phòng")
    player = db.fetchone("SELECT * FROM room_players WHERE id = ? AND room_id = ?", (player_id, room_id))
    if not player:
        raise HTTPException(404, "Không tìm thấy người chơi")
    new_nick = req.nickname.strip() or player["nickname"]
    if new_nick != player["nickname"]:
        dup = db.fetchone(
            "SELECT id FROM room_players WHERE room_id = ? AND LOWER(nickname) = LOWER(?) AND id != ?",
            (room_id, new_nick, player_id),
        )
        if dup:
            raise HTTPException(409, "Nickname này đã có người dùng trong phòng")
    cur_avatar = json.loads(player["avatar_json"] or "{}")
    merged_avatar = {**cur_avatar, **{k: v for k, v in req.avatar.items() if v is not None}}
    db.execute(
        "UPDATE room_players SET nickname = ?, avatar_json = ? WHERE id = ? AND room_id = ?",
        (new_nick, json.dumps(merged_avatar, ensure_ascii=False), player_id, room_id),
    )
    db.commit()
    state = build_room_state(room_id, player_id=player_id)
    await hub.broadcast(
        room_id,
        "player_joined",
        {
            "player": state.get("me"),
            "players": state["players"],
            "playerCount": state["playerCount"],
        },
    )
    return state


@router.get("/api/live/rooms/{room_id}/state")
async def api_room_state(room_id: str, authorization: str | None = Header(None)):
    tok = _extract_bearer(authorization)
    if not tok:
        raise HTTPException(401, "Cần token để xem trạng thái phòng")
    user = resolve_user(authorization)
    if user and user.get("role") in ("admin", "teacher"):
        await advance_if_phase_expired(room_id)
        return build_room_state(room_id, include_host_info=True)
    claims = decode_token(tok)
    if claims.get("roomId") != room_id:
        raise HTTPException(403, "Token không thuộc phòng này")
    await advance_if_phase_expired(room_id)
    if claims.get("role") == "host":
        return build_room_state(room_id, include_host_info=True)
    return build_room_state(room_id, player_id=str(claims.get("playerId") or ""))


@router.post("/api/live/rooms/{room_id}/start")
async def api_start_room(room_id: str, authorization: str | None = Header(None)):
    host_id, is_admin = _require_room_host(room_id, authorization)
    return await start_or_advance_question(room_id, host_id, is_admin=is_admin)


@router.post("/api/live/rooms/{room_id}/next")
async def api_next_question(room_id: str, authorization: str | None = Header(None)):
    host_id, is_admin = _require_room_host(room_id, authorization)
    return await start_or_advance_question(room_id, host_id, is_admin=is_admin)


@router.post("/api/live/rooms/{room_id}/lock")
async def api_lock_question(room_id: str, authorization: str | None = Header(None)):
    _require_room_host(room_id, authorization)
    return await lock_current_question(room_id)


@router.post("/api/live/rooms/{room_id}/pause")
async def api_pause_room(room_id: str, authorization: str | None = Header(None)):
    host_id, is_admin = _require_room_host(room_id, authorization)
    return await pause_room(room_id, host_id, is_admin=is_admin)


@router.post("/api/live/rooms/{room_id}/resume")
async def api_resume_room(room_id: str, authorization: str | None = Header(None)):
    host_id, is_admin = _require_room_host(room_id, authorization)
    return await resume_room(room_id, host_id, is_admin=is_admin)


@router.post("/api/live/rooms/{room_id}/skip")
async def api_skip_question(room_id: str, authorization: str | None = Header(None)):
    host_id, is_admin = _require_room_host(room_id, authorization)
    return await skip_question(room_id, host_id, is_admin=is_admin)


@router.post("/api/live/rooms/{room_id}/leaderboard")
async def api_toggle_leaderboard(room_id: str, authorization: str | None = Header(None)):
    host_id, is_admin = _require_room_host(room_id, authorization)
    return await toggle_leaderboard(room_id, host_id, is_admin=is_admin)


@router.post("/api/live/rooms/{room_id}/finish")
async def api_finish_room(room_id: str, authorization: str | None = Header(None)):
    host_id, is_admin = _require_room_host(room_id, authorization)
    return await finish_room(room_id, host_id, is_admin=is_admin)


class AssignTeamsIn(BaseModel):
    assignments: dict[str, str] = Field(default_factory=dict)


@router.post("/api/live/rooms/{room_id}/teams")
async def api_assign_teams(room_id: str, req: AssignTeamsIn, authorization: str | None = Header(None)):
    host_id, is_admin = _require_room_host(room_id, authorization)
    return await assign_teams(room_id, host_id, req.assignments, is_admin=is_admin)


class PvpPairingsIn(BaseModel):
    pairs: list[list[str]] | None = None


@router.post("/api/live/rooms/{room_id}/pvp-pairings")
async def api_pvp_pairings(room_id: str, req: PvpPairingsIn, authorization: str | None = Header(None)):
    host_id, is_admin = _require_room_host(room_id, authorization)
    return await setup_pvp_pairings(room_id, host_id, req.pairs, is_admin=is_admin)


@router.post("/api/live/rooms/{room_id}/pvp-next-round")
async def api_pvp_next_round(room_id: str, authorization: str | None = Header(None)):
    host_id, is_admin = _require_room_host(room_id, authorization)
    return await advance_pvp_round(room_id, host_id, is_admin=is_admin)


@router.post("/api/live/rooms/{room_id}/answer")
async def api_submit_quiz(room_id: str, req: SubmitQuizAnswerIn, authorization: str | None = Header(None)):
    claims = _require_room_player(room_id, authorization)
    return await submit_player_answer(
        room_id=room_id,
        player_id=str(claims["playerId"]),
        q_index=req.questionIndex,
        answer=req.answer,
    )


@router.post("/api/live/rooms/{room_id}/answer-practical")
async def api_submit_practical(
    room_id: str,
    questionIndex: int = Form(...),
    file: UploadFile = File(...),
    authorization: str | None = Header(None),
):
    claims = _require_room_player(room_id, authorization)
    wb_bytes = await file.read()
    return await submit_player_answer(
        room_id=room_id,
        player_id=str(claims["playerId"]),
        q_index=questionIndex,
        answer={"type": "excel_task", "filename": file.filename or "work.xlsx"},
        workbook_bytes=wb_bytes,
    )


def _practical_sheet_names(questions_json: str) -> list[str]:
    try:
        qs = json.loads(questions_json or "[]")
    except Exception:
        return []
    names: list[str] = []
    for q in qs:
        if (q.get("qType") or "") != "excel_task":
            continue
        n = str((q.get("payload") or {}).get("sheet") or "").strip()
        if n and n not in names:
            names.append(n)
    return names


def blank_workbook_bytes(sheet_names: list[str]) -> bytes:
    """Tạo file .xlsx trống hợp lệ (chỉ dùng zipfile, không cần thư viện Excel)."""
    import io
    import zipfile
    from xml.sax.saxutils import escape, quoteattr

    safe = []
    for n in sheet_names:
        n = "".join(ch for ch in n if ch not in '[]:*?/\\')[:31] or "Sheet"
        if n not in safe:
            safe.append(n)
    ct = ('<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
          '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">'
          '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
          '<Default Extension="xml" ContentType="application/xml"/>'
          '<Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>'
          + "".join(f'<Override PartName="/xl/worksheets/sheet{i+1}.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>' for i in range(len(safe)))
          + '</Types>')
    rels = ('<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
            '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">'
            '<Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>'
            '</Relationships>')
    wb = ('<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
          '<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets>'
          + "".join(f'<sheet name={quoteattr(escape(n))} sheetId="{i+1}" r:id="rId{i+1}"/>' for i, n in enumerate(safe))
          + '</sheets></workbook>')
    wb_rels = ('<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
               '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">'
               + "".join(f'<Relationship Id="rId{i+1}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet{i+1}.xml"/>' for i in range(len(safe)))
               + '</Relationships>')
    sheet = ('<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
             '<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData/></worksheet>')
    buf = io.BytesIO()
    with zipfile.ZipFile(buf, "w", zipfile.ZIP_DEFLATED) as z:
        z.writestr("[Content_Types].xml", ct)
        z.writestr("_rels/.rels", rels)
        z.writestr("xl/workbook.xml", wb)
        z.writestr("xl/_rels/workbook.xml.rels", wb_rels)
        for i in range(len(safe)):
            z.writestr(f"xl/worksheets/sheet{i+1}.xml", sheet)
    return buf.getvalue()


@router.get("/api/live/rooms/{room_id}/workbook")
def api_download_room_workbook(room_id: str, authorization: str | None = Header(None)):
    tok = _extract_bearer(authorization)
    if not tok:
        raise HTTPException(401, "Thiếu token")
    user = resolve_user(authorization)
    if not (user and user.get("role") in ("admin", "teacher")):
        claims = decode_token(tok)
        if claims.get("roomId") != room_id:
            raise HTTPException(403, "Không thuộc phòng này")
    db = get_db()
    room = db.fetchone("SELECT id, pin, workbook_key FROM rooms WHERE id = ?", (room_id,))
    if not room:
        raise HTTPException(404, "Không tìm thấy phòng")
    wb_key = room.get("workbook_key") or ""
    storage = get_storage(Path(os.environ.get("LMS_DATA", "data")))
    if wb_key and storage.exists(wb_key):
        raw = storage.get_bytes(wb_key)
    else:
        # Phòng không có workbook đề (hoặc file đã mất khi máy chủ khởi động lại): cấp file trống có đủ các sheet
        # mà các câu thực hành yêu cầu, để học viên vẫn làm được bằng Excel của mình.
        row = db.fetchone("SELECT questions_json FROM rooms WHERE id = ?", (room_id,))
        sheets = _practical_sheet_names(row["questions_json"] if row else "[]")
        if not sheets and not wb_key:
            raise HTTPException(404, "Phòng này không có câu thực hành")
        raw = blank_workbook_bytes(sheets or ["Sheet1"])
    return Response(
        content=raw,
        media_type="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        headers={"Content-Disposition": f'attachment; filename="contest_{room["pin"]}.xlsx"'},
    )


@router.post("/api/live/rooms/{room_id}/workbook")
async def api_upload_room_workbook(room_id: str, file: UploadFile = File(...), authorization: str | None = Header(None)):
    _require_room_host(room_id, authorization)
    db = get_db()
    room = db.fetchone("SELECT id FROM rooms WHERE id = ?", (room_id,))
    if not room:
        raise HTTPException(404, "Không tìm thấy phòng")
    raw = await file.read()
    storage = get_storage(Path(os.environ.get("LMS_DATA", "data")))
    ext = Path(file.filename or "contest.xlsx").suffix.lower()
    if ext not in (".xlsx", ".xlsm"):
        ext = ".xlsx"
    key = f"live_workbooks/{room_id}{ext}"
    storage.put_bytes(key, raw, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")
    db.execute("UPDATE rooms SET workbook_key = ? WHERE id = ?", (key, room_id))
    db.commit()
    return {"ok": True, "workbookKey": key}


@router.get("/api/live/rooms/{room_id}/leaderboard")
def api_room_leaderboard(room_id: str, authorization: str | None = Header(None)):
    tok = _extract_bearer(authorization)
    if not tok:
        raise HTTPException(401, "Thiếu token")
    user = resolve_user(authorization)
    if not (user and user.get("role") in ("admin", "teacher")):
        claims = decode_token(tok)
        if claims.get("roomId") != room_id:
            raise HTTPException(403, "Không thuộc phòng này")
    db = get_db()
    room = db.fetchone("SELECT * FROM rooms WHERE id = ?", (room_id,))
    if not room:
        raise HTTPException(404, "Không tìm thấy phòng")
    return get_leaderboard(db, room)


@router.get("/api/live/rooms/{room_id}/report")
def api_room_report(room_id: str, authorization: str | None = Header(None)):
    _require_room_host(room_id, authorization)
    db = get_db()
    room = db.fetchone("SELECT * FROM rooms WHERE id = ?", (room_id,))
    if not room:
        raise HTTPException(404, "Không tìm thấy phòng")
    return build_room_report(db, room, get_leaderboard(db, room))


@router.get("/api/live/rooms/{room_id}/report.csv")
def api_room_report_csv(room_id: str, authorization: str | None = Header(None)):
    _require_room_host(room_id, authorization)
    db = get_db()
    room = db.fetchone("SELECT * FROM rooms WHERE id = ?", (room_id,))
    if not room:
        raise HTTPException(404, "Không tìm thấy phòng")
    rep = build_room_report(db, room, get_leaderboard(db, room))
    return PlainTextResponse(export_room_report_csv(rep), media_type="text/csv; charset=utf-8")


@router.get("/api/live/rooms/{room_id}/report.xlsx")
def api_room_report_xlsx(room_id: str, authorization: str | None = Header(None)):
    _require_room_host(room_id, authorization)
    db = get_db()
    room = db.fetchone("SELECT * FROM rooms WHERE id = ?", (room_id,))
    if not room:
        raise HTTPException(404, "Không tìm thấy phòng")
    rep = build_room_report(db, room, get_leaderboard(db, room))
    raw = export_room_report_xlsx(rep)
    return Response(
        content=raw,
        media_type="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        headers={"Content-Disposition": f'attachment; filename="bao-cao-{room["pin"]}.xlsx"'},
    )


class UpdateProfileIn(BaseModel):
    studentKey: str
    displayName: str = ""
    avatar: dict[str, Any] = Field(default_factory=dict)


@router.get("/api/live/profile")
def api_get_profile(studentKey: str = Query("guest"), displayName: str = Query(""), authorization: str | None = Header(None)):
    user = resolve_user(authorization)
    if not user:
        raise HTTPException(401, "Cần đăng nhập để xem hồ sơ")
    if user.get("role") not in ("admin", "teacher"):
        own_key = user.get("studentCode") or user.get("username") or user.get("id")
        if studentKey != own_key:
            raise HTTPException(403, "Không có quyền xem hồ sơ của người khác")
    return get_or_create_profile(get_db(), studentKey, displayName)


@router.put("/api/live/profile")
def api_update_profile(req: UpdateProfileIn, authorization: str | None = Header(None)):
    user = resolve_user(authorization)
    if not user:
        raise HTTPException(401, "Cần đăng nhập để cập nhật hồ sơ")
    if user.get("role") not in ("admin", "teacher"):
        own_key = user.get("studentCode") or user.get("username") or user.get("id")
        if req.studentKey != own_key:
            raise HTTPException(403, "Không có quyền sửa hồ sơ của người khác")
    return update_avatar_profile(get_db(), req.studentKey, req.avatar, req.displayName)


@router.websocket("/ws/live/{room_id}")
async def ws_live_room(websocket: WebSocket, room_id: str, token: str = Query(...)):
    role = "player"
    player_id = ""
    try:
        user = resolve_user(f"Bearer {token}")
        if user and user.get("role") in ("admin", "teacher"):
            room = get_db().fetchone("SELECT host_id FROM rooms WHERE id = ?", (room_id,))
            if not room:
                await websocket.close(code=4404)
                return
            if user.get("role") != "admin" and room["host_id"] != user.get("id"):
                await websocket.close(code=4403)
                return
            role = "host"
        else:
            claims = decode_token(token)
            if claims.get("roomId") != room_id:
                await websocket.close(code=4403)
                return
            role = str(claims.get("role") or "player")
            player_id = str(claims.get("playerId") or "")
    except Exception:
        await websocket.close(code=4401)
        return

    await hub.connect(room_id, websocket, role, player_id)
    try:
        state = build_room_state(room_id, player_id=player_id, include_host_info=(role == "host"))
        await websocket.send_text(json.dumps({"event": "room_state", "data": state, "serverNow": state["serverNow"]}, ensure_ascii=False))
        if role == "host":
            await hub.broadcast(room_id, "host_status", {"online": True}, exclude_ws=websocket)
        elif player_id:
            await hub.broadcast(room_id, "player_connection", {"playerId": player_id, "online": True, "onlinePlayerIds": list(hub.online_player_ids(room_id))}, exclude_ws=websocket)
        while True:
            raw = await websocket.receive_text()
            try:
                msg = json.loads(raw)
            except Exception:
                continue
            if msg.get("type") == "ping":
                from datetime import datetime, timezone
                await websocket.send_text(json.dumps({"event": "pong", "clientTs": msg.get("ts"), "serverNow": datetime.now(timezone.utc).isoformat()}))
    except WebSocketDisconnect:
        hub.disconnect(room_id, websocket)
    except Exception:
        hub.disconnect(room_id, websocket)
    finally:
        if role == "host" and not hub.has_online_host(room_id):
            await hub.broadcast(room_id, "host_status", {"online": False})
        elif player_id and player_id not in hub.online_player_ids(room_id):
            await hub.broadcast(room_id, "player_connection", {"playerId": player_id, "online": False, "onlinePlayerIds": list(hub.online_player_ids(room_id))})
