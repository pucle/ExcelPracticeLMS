"""Survival (Sinh tồn) mode: after each question, the slowest/lowest-accuracy active player(s) are eliminated."""
import json
from typing import Any
from game_modes.base import GameMode


class SurvivalMode(GameMode):
    mode_id = "survival"
    display_name = "Sinh tồn (Loại trực tiếp)"
    is_synchronous = True

    def can_player_submit(self, room: dict[str, Any], player: dict[str, Any], q_index: int) -> tuple[bool, str]:
        if player.get("eliminated"):
            return False, "Bạn đã bị loại ở câu trước — đang ở chế độ khán giả"
        if room.get("status") != "question":
            return False, "Câu hỏi hiện tại chưa mở hoặc đã khóa"
        if int(room.get("current_index", -1)) != int(q_index):
            return False, "Không khớp chỉ số câu hỏi hiện tại"
        return True, ""

    def on_question_end(
        self,
        room: dict[str, Any],
        q_index: int,
        all_players: list[dict[str, Any]],
        question_answers: list[dict[str, Any]] | None = None,
    ) -> dict[str, Any]:
        active = [p for p in all_players if not p.get("eliminated")]
        if len(active) <= 1:
            return {"eliminatedIds": [], "survivors": len(active)}

        settings = json.loads(room.get("settings_json") or "{}")
        elim_count = min(max(1, int(settings.get("eliminatePerRound", 1))), len(active) - 1)
        ans_by_pid = {a["player_id"]: a for a in (question_answers or [])}

        # Worst first: unanswered / incorrect first, then fewest criteria passed, then slowest response_ms, then lowest total score
        def rank_worst(p: dict[str, Any]):
            a = ans_by_pid.get(p["id"])
            if not a:
                return (0, 0, -999_999, int(p.get("score", 0)))
            return (
                1 if a.get("is_correct") else 0,
                int(a.get("criteria_passed", 0)),
                -int(a.get("response_ms", 999_999)),
                int(p.get("score", 0)),
            )

        worst_sorted = sorted(active, key=rank_worst)
        eliminated_ids = [p["id"] for p in worst_sorted[:elim_count]]
        return {"eliminatedIds": eliminated_ids, "survivors": len(active) - len(eliminated_ids)}

    def build_mode_summary(self, room: dict[str, Any], players: list[dict[str, Any]]) -> dict[str, Any]:
        survivors = [p["id"] for p in players if not p.get("eliminated")]
        return {"survivorIds": survivors, "survivorCount": len(survivors)}
