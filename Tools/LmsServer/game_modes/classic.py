"""Classic (Cổ điển) game mode: teacher-controlled synchronous questions with live leaderboard."""
from typing import Any
from game_modes.base import GameMode


class ClassicMode(GameMode):
    mode_id = "classic"
    display_name = "Cổ điển"
    is_synchronous = True

    def can_player_submit(self, room: dict[str, Any], player: dict[str, Any], q_index: int) -> tuple[bool, str]:
        if room.get("status") != "question":
            return False, "Câu hỏi hiện tại chưa mở hoặc đã khóa"
        if int(room.get("current_index", -1)) != int(q_index):
            return False, "Không khớp chỉ số câu hỏi hiện tại"
        return True, ""
