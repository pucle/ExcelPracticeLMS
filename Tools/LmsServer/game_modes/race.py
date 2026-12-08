"""Race (Đua tiến độ - kiểu Blooket) mode: answering correctly advances your avatar along the race track."""
import json
from typing import Any
from game_modes.base import GameMode


class RaceMode(GameMode):
    mode_id = "race"
    display_name = "Đua tiến độ (Track)"
    is_synchronous = False

    def can_player_submit(self, room: dict[str, Any], player: dict[str, Any], q_index: int) -> tuple[bool, str]:
        if room.get("status") != "question":
            return False, "Cuộc đua chưa bắt đầu hoặc đã kết thúc"
        questions = json.loads(room.get("questions_json") or "[]")
        pos = int(player.get("position", 0))
        if pos >= len(questions):
            return False, "Bạn đã hoàn thành đường đua"
        if int(q_index) != pos:
            return False, f"Vui lòng trả lời câu hiện tại (câu {pos + 1})"
        return True, ""

    def build_mode_summary(self, room: dict[str, Any], players: list[dict[str, Any]]) -> dict[str, Any]:
        questions = json.loads(room.get("questions_json") or "[]")
        goal = max(1, len(questions))
        track = [
            {
                "id": p["id"],
                "nickname": p["nickname"],
                "avatar": json.loads(p.get("avatar_json") or "{}"),
                "steps": int(p.get("correct_count", 0)),
                "position": int(p.get("position", 0)),
                "goal": goal,
                "progressPct": min(100, round(100 * int(p.get("correct_count", 0)) / goal)),
                "score": int(p.get("score", 0)),
            }
            for p in players
        ]
        track.sort(key=lambda x: (-x["steps"], -x["score"], x["nickname"]))
        return {"goal": goal, "track": track}
