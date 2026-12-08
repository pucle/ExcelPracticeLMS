"""Team PK (PK đồng đội): 2-4 teams compete with sum or average team score and tug-of-war progress."""
import json
from collections import defaultdict
from typing import Any
from game_modes.base import GameMode

TEAM_NAMES = {
    "team_1": "Đội Đỏ",
    "team_2": "Đội Xanh",
    "team_3": "Đội Vàng",
    "team_4": "Đội Tím",
}

TEAM_COLORS = {
    "team_1": "#e11d48",
    "team_2": "#2563eb",
    "team_3": "#d97706",
    "team_4": "#7c3aed",
}


class TeamPkMode(GameMode):
    mode_id = "team_pk"
    display_name = "PK Đồng đội"
    is_synchronous = True

    def can_player_submit(self, room: dict[str, Any], player: dict[str, Any], q_index: int) -> tuple[bool, str]:
        if room.get("status") != "question":
            return False, "Câu hỏi hiện tại chưa mở hoặc đã khóa"
        if int(room.get("current_index", -1)) != int(q_index):
            return False, "Không khớp chỉ số câu hỏi hiện tại"
        return True, ""

    def build_mode_summary(self, room: dict[str, Any], players: list[dict[str, Any]]) -> dict[str, Any]:
        settings = json.loads(room.get("settings_json") or "{}")
        policy = str(settings.get("teamScoring") or "avg")
        by_team: dict[str, list[dict[str, Any]]] = defaultdict(list)
        for p in players:
            tid = p.get("team_id") or "team_1"
            by_team[tid].append(p)

        teams = []
        for tid, members in by_team.items():
            total = sum(int(m.get("score", 0)) for m in members)
            avg = round(total / len(members)) if members else 0
            score = total if policy == "sum" else avg
            teams.append({
                "teamId": tid,
                "name": TEAM_NAMES.get(tid, tid),
                "color": TEAM_COLORS.get(tid, "#4f46e5"),
                "memberCount": len(members),
                "totalScore": total,
                "avgScore": avg,
                "score": score,
            })
        teams.sort(key=lambda t: (-t["score"], -t["totalScore"], t["teamId"]))
        for i, t in enumerate(teams, 1):
            t["rank"] = i
        return {"teamScoring": policy, "teams": teams}
