"""Pluggable GameMode interface for Live Game modes (Classic, Self-Paced, Team PK, PvP 1v1, Race, Survival)."""
from abc import ABC, abstractmethod
from typing import Any

from scoring import sort_leaderboard


class GameMode(ABC):
    mode_id: str
    display_name: str
    is_synchronous: bool = True

    @abstractmethod
    def can_player_submit(self, room: dict[str, Any], player: dict[str, Any], q_index: int) -> tuple[bool, str]:
        """Return (allowed, error_message)."""

    def on_contest_start(self, room: dict[str, Any], players: list[dict[str, Any]]) -> dict[str, Any]:
        return {}

    def on_question_start(self, room: dict[str, Any], q_index: int, question: dict[str, Any]) -> dict[str, Any]:
        return {}

    def on_answer_recorded(
        self,
        room: dict[str, Any],
        player: dict[str, Any],
        answer_result: dict[str, Any],
        all_players: list[dict[str, Any]],
    ) -> dict[str, Any]:
        return {}

    def on_question_end(
        self,
        room: dict[str, Any],
        q_index: int,
        all_players: list[dict[str, Any]],
        question_answers: list[dict[str, Any]] | None = None,
    ) -> dict[str, Any]:
        return {}

    def build_mode_summary(self, room: dict[str, Any], players: list[dict[str, Any]]) -> dict[str, Any]:
        return {}

    def build_leaderboard(self, room: dict[str, Any], players: list[dict[str, Any]]) -> list[dict[str, Any]]:
        return sort_leaderboard(players)
