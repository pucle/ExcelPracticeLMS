"""PvP 1v1 mode: head-to-head matchups with optional multi-round elimination bracket."""
import json
from typing import Any
from game_modes.base import GameMode


class Pvp1v1Mode(GameMode):
    mode_id = "pvp_1v1"
    display_name = "PvP 1v1 (Đối kháng)"
    is_synchronous = True

    def can_player_submit(self, room: dict[str, Any], player: dict[str, Any], q_index: int) -> tuple[bool, str]:
        if player.get("eliminated"):
            return False, "Bạn đã dừng bước ở vòng trước (đang xem trực tiếp)"
        if room.get("status") != "question":
            return False, "Câu hỏi hiện tại chưa mở hoặc đã khóa"
        if int(room.get("current_index", -1)) != int(q_index):
            return False, "Không khớp chỉ số câu hỏi hiện tại"
        return True, ""

    def build_mode_summary(self, room: dict[str, Any], players: list[dict[str, Any]]) -> dict[str, Any]:
        settings = json.loads(room.get("settings_json") or "{}")
        bracket = settings.get("pvpBracket") or {"round": 1, "matches": []}
        pmap = {p["id"]: p for p in players}
        enriched = []
        for m in bracket.get("matches", []):
            p1 = pmap.get(m.get("p1Id"))
            p2 = pmap.get(m.get("p2Id"))
            enriched.append({
                "matchId": m.get("matchId"),
                "round": m.get("round", 1),
                "p1": {"id": p1["id"], "nickname": p1["nickname"], "score": int(p1["score"])} if p1 else None,
                "p2": {"id": p2["id"], "nickname": p2["nickname"], "score": int(p2["score"])} if p2 else None,
                "winnerId": m.get("winnerId", ""),
            })
        return {"round": bracket.get("round", 1), "matches": enriched}
