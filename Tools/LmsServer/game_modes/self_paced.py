"""Self-Paced (Tự chọn nhịp - kiểu Quizizz) mode: each player moves through questions at their own speed within shared time."""
import json
from typing import Any
from game_modes.base import GameMode


class SelfPacedMode(GameMode):
    mode_id = "self_paced"
    display_name = "Tự chọn nhịp (Quizizz)"
    is_synchronous = False

    def can_player_submit(self, room: dict[str, Any], player: dict[str, Any], q_index: int) -> tuple[bool, str]:
        if room.get("status") != "question":
            return False, "Trận đấu chưa bắt đầu hoặc đã kết thúc"
        questions = json.loads(room.get("questions_json") or "[]")
        pos = int(player.get("position", 0))
        if pos >= len(questions):
            return False, "Bạn đã hoàn thành toàn bộ câu hỏi"
        if int(q_index) != pos:
            return False, f"Vui lòng trả lời câu hiện tại (câu {pos + 1})"
        return True, ""
