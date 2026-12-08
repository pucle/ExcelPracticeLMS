"""Configurable scoring engine for Live Game (Kahoot/Quizizz/Blooket-inspired original formula)."""
from dataclasses import dataclass
from typing import Any


SCORING_PRESETS: dict[str, dict[str, Any]] = {
    "classic": {
        "name": "Cổ điển",
        "basePoints": 1000,
        "minSpeedRatio": 0.50,
        "practicalMinSpeedRatio": 0.80,
        "streakStep": 100,
        "streakCap": 500,
        "partialCredit": True,
        "questionTimeSec": 25,
        "practicalTimeSec": 90,
    },
    "fair": {
        "name": "Công bằng (ít phụ thuộc tốc độ)",
        "basePoints": 1000,
        "minSpeedRatio": 0.85,
        "practicalMinSpeedRatio": 0.90,
        "streakStep": 50,
        "streakCap": 250,
        "partialCredit": True,
        "questionTimeSec": 30,
        "practicalTimeSec": 120,
    },
    "speed": {
        "name": "Tốc độ cao",
        "basePoints": 1000,
        "minSpeedRatio": 0.30,
        "practicalMinSpeedRatio": 0.65,
        "streakStep": 150,
        "streakCap": 750,
        "partialCredit": True,
        "questionTimeSec": 15,
        "practicalTimeSec": 60,
    },
}


def resolve_room_settings(raw_settings: dict[str, Any] | None = None) -> dict[str, Any]:
    raw = raw_settings or {}
    preset_key = str(raw.get("preset") or "classic")
    base = dict(SCORING_PRESETS.get(preset_key, SCORING_PRESETS["classic"]))
    for k in (
        "basePoints",
        "minSpeedRatio",
        "practicalMinSpeedRatio",
        "streakStep",
        "streakCap",
        "partialCredit",
        "questionTimeSec",
        "practicalTimeSec",
        "showLeaderboardAfterEach",
        "teamCount",
        "teamScoring",
        "eliminatePerRound",
        "contestTimeSec",
        "pvpBracket",
        "countdownSec",
        "introSec",
    ):
        if k in raw and raw[k] is not None:
            base[k] = raw[k]
    base["preset"] = preset_key if preset_key in SCORING_PRESETS else "classic"
    return base


@dataclass
class ScoreBreakdown:
    points_awarded: int
    base_earned: int
    streak_bonus: int
    new_streak: int
    speed_multiplier: float


def compute_question_score(
    *,
    is_correct: bool,
    criteria_passed: int,
    criteria_total: int,
    response_ms: int,
    time_limit_ms: int,
    prev_streak: int,
    is_practical: bool,
    settings: dict[str, Any],
    question_points: int | None = None,
) -> ScoreBreakdown:
    base_points = int(question_points if question_points and question_points > 0 else settings.get("basePoints", 1000))
    partial = bool(settings.get("partialCredit", True))
    min_ratio = float(settings.get("practicalMinSpeedRatio", 0.80) if is_practical else settings.get("minSpeedRatio", 0.50))
    min_ratio = max(0.1, min(1.0, min_ratio))
    streak_step = int(settings.get("streakStep", 100))
    streak_cap = int(settings.get("streakCap", 500))

    total_c = max(1, int(criteria_total))
    passed_c = max(0, min(total_c, int(criteria_passed)))
    limit = max(1000, int(time_limit_ms))
    elapsed = max(0, min(limit, int(response_ms)))
    elapsed_ratio = elapsed / limit
    speed_mult = 1.0 - (1.0 - min_ratio) * elapsed_ratio

    if passed_c == 0 or (not partial and not is_correct):
        return ScoreBreakdown(
            points_awarded=0,
            base_earned=0,
            streak_bonus=0,
            new_streak=0,
            speed_multiplier=round(speed_mult, 4),
        )

    accuracy = 1.0 if is_correct else (passed_c / total_c)
    base_earned = round(base_points * accuracy * speed_mult)
    if is_correct:
        new_streak = prev_streak + 1
        streak_bonus = min(streak_cap, max(0, new_streak - 1) * streak_step)
    else:
        new_streak = prev_streak
        streak_bonus = 0

    return ScoreBreakdown(
        points_awarded=base_earned + streak_bonus,
        base_earned=base_earned,
        streak_bonus=streak_bonus,
        new_streak=new_streak,
        speed_multiplier=round(speed_mult, 4),
    )


def sort_leaderboard(players: list[dict[str, Any]]) -> list[dict[str, Any]]:
    ordered = sorted(
        players,
        key=lambda p: (
            -int(p.get("score", 0)),
            int(p.get("total_time_ms", 0)),
            -int(p.get("correct_count", 0)),
            str(p.get("joined_at", "")),
        ),
    )
    out = []
    for idx, p in enumerate(ordered, start=1):
        out.append({**p, "rank": idx})
    return out
