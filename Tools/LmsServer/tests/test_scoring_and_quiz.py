"""Unit tests for Live Game scoring presets/formula and quiz grading + answer sanitization."""
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from quiz_grader import grade_quiz_answer, reveal_payload, sanitize_question_for_client
from scoring import compute_question_score, resolve_room_settings, sort_leaderboard


def test_scoring_speed_and_streak_and_cap():
    cfg = resolve_room_settings({"preset": "classic"})
    # Immediate answer -> ~100% of basePoints
    fast = compute_question_score(
        is_correct=True, criteria_passed=1, criteria_total=1,
        response_ms=0, time_limit_ms=20000, prev_streak=0, is_practical=False, settings=cfg,
    )
    assert fast.points_awarded == 1000 and fast.streak_bonus == 0 and fast.new_streak == 1

    # At full time -> 50% of basePoints + streak bonus (+100 on 2nd correct)
    slow_streak2 = compute_question_score(
        is_correct=True, criteria_passed=1, criteria_total=1,
        response_ms=20000, time_limit_ms=20000, prev_streak=1, is_practical=False, settings=cfg,
    )
    assert slow_streak2.base_earned == 500
    assert slow_streak2.streak_bonus == 100
    assert slow_streak2.points_awarded == 600
    assert slow_streak2.new_streak == 2

    # Streak cap check (at streak=10 -> capped at 500)
    capped = compute_question_score(
        is_correct=True, criteria_passed=1, criteria_total=1,
        response_ms=0, time_limit_ms=20000, prev_streak=9, is_practical=False, settings=cfg,
    )
    assert capped.streak_bonus == 500 and capped.points_awarded == 1500

    # Wrong answer resets streak & gives 0
    wrong = compute_question_score(
        is_correct=False, criteria_passed=0, criteria_total=1,
        response_ms=1000, time_limit_ms=20000, prev_streak=5, is_practical=False, settings=cfg,
    )
    assert wrong.points_awarded == 0 and wrong.new_streak == 0


def test_scoring_presets_and_practical_partial():
    fair = resolve_room_settings({"preset": "fair"})
    speed = resolve_room_settings({"preset": "speed"})
    r_fair = compute_question_score(
        is_correct=True, criteria_passed=1, criteria_total=1,
        response_ms=25000, time_limit_ms=30000, prev_streak=0, is_practical=False, settings=fair,
    )
    r_speed = compute_question_score(
        is_correct=True, criteria_passed=1, criteria_total=1,
        response_ms=12500, time_limit_ms=15000, prev_streak=0, is_practical=False, settings=speed,
    )
    assert r_fair.base_earned > r_speed.base_earned

    # Practical task with partial credit (2/4 criteria) at half time (practicalMinSpeedRatio=0.80 -> 0.90 mult)
    cls_cfg = resolve_room_settings({"preset": "classic"})
    prac = compute_question_score(
        is_correct=False, criteria_passed=2, criteria_total=4,
        response_ms=45000, time_limit_ms=90000, prev_streak=2, is_practical=True, settings=cls_cfg,
    )
    assert prac.base_earned == 450
    assert prac.streak_bonus == 0
    assert prac.new_streak == 2


def test_tiebreak_leaderboard():
    lb = sort_leaderboard([
        {"id": "p1", "nickname": "Slow", "score": 1500, "total_time_ms": 8000, "correct_count": 2, "joined_at": "1"},
        {"id": "p2", "nickname": "Fast", "score": 1500, "total_time_ms": 3000, "correct_count": 2, "joined_at": "2"},
    ])
    assert [x["id"] for x in lb] == ["p2", "p1"]
    assert [x["rank"] for x in lb] == [1, 2]


def test_quiz_grader_and_sanitization():
    q_single = {"id": "q1", "title": "SUM?", "qType": "mcq_single", "payload": {"options": ["SUM", "AVG"], "correctIndices": [0]}}
    san = sanitize_question_for_client(q_single, 0, 4)
    assert "correctIndices" not in san["payload"]
    assert grade_quiz_answer(q_single, {"index": 0}) == (True, 1, 1)
    assert grade_quiz_answer(q_single, {"index": 1}) == (False, 0, 1)
    assert reveal_payload(q_single)["correctIndices"] == [0]

    q_multi = {"id": "q2", "title": "Lookup", "qType": "mcq_multi", "payload": {"options": ["VLOOKUP", "SUM", "XLOOKUP", "NOW"], "correctIndices": [0, 2]}}
    assert grade_quiz_answer(q_multi, {"indices": [0, 2]}) == (True, 2, 2)
    assert grade_quiz_answer(q_multi, {"indices": [0]}) == (False, 1, 2)
    assert grade_quiz_answer(q_multi, {"indices": [0, 1]}) == (False, 0, 2)

    q_tf = {"id": "q3", "title": "TF", "qType": "true_false", "payload": {"options": ["Đúng", "Sai"], "correctIndices": [1]}}
    assert grade_quiz_answer(q_tf, {"index": 1}) == (True, 1, 1)

    q_text = {"id": "q4", "title": "Short", "qType": "short_text", "payload": {"acceptedAnswers": ["=SUM(A1:A5)", "SUM"]}}
    assert grade_quiz_answer(q_text, {"text": "  =sum(a1:a5) "}) == (True, 1, 1)
    assert "acceptedAnswers" not in sanitize_question_for_client(q_text, 3, 4)["payload"]

    q_order = {"id": "q5", "title": "Order", "qType": "order", "payload": {"items": ["B", "A", "C"], "correctOrder": ["A", "B", "C"]}}
    assert grade_quiz_answer(q_order, {"order": ["A", "B", "C"]}) == (True, 3, 3)
    assert grade_quiz_answer(q_order, {"order": ["A", "C", "B"]}) == (False, 1, 3)
    assert "correctOrder" not in sanitize_question_for_client(q_order, 4, 5)["payload"]
