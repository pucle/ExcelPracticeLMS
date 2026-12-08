"""Quiz question grading & anti-cheat sanitization (never sends answers before question locks)."""
from typing import Any


def sanitize_question_for_client(q: dict[str, Any], index: int, total: int) -> dict[str, Any]:
    payload = dict(q.get("payload") or {})
    q_type = q.get("qType") or "mcq_single"
    client_payload: dict[str, Any] = {
        "prompt": payload.get("prompt") or q.get("title") or "",
    }
    if payload.get("imageUrl"):
        client_payload["imageUrl"] = payload["imageUrl"]
    if payload.get("imageAlt"):
        client_payload["imageAlt"] = payload["imageAlt"]
    if q_type in ("mcq_single", "mcq_multi", "true_false"):
        client_payload["options"] = list(payload.get("options") or (["Đúng", "Sai"] if q_type == "true_false" else []))
    elif q_type == "order":
        items = list(payload.get("shuffledItems") or payload.get("items") or payload.get("options") or [])
        client_payload["items"] = items
    elif q_type == "excel_task":
        client_payload["sheet"] = payload.get("sheet") or ""
        client_payload["promptEn"] = payload.get("promptEn") or ""
        client_payload["taskId"] = payload.get("taskId") or ""

    return {
        "index": index,
        "total": total,
        "id": q.get("id", f"q_{index}"),
        "title": q.get("title", ""),
        "qType": q_type,
        "topicTag": q.get("topicTag", ""),
        "difficulty": q.get("difficulty", "medium"),
        "points": int(q.get("points") or 1000),
        "payload": client_payload,
    }


def reveal_payload(q: dict[str, Any]) -> dict[str, Any]:
    payload = q.get("payload") or {}
    q_type = q.get("qType") or "mcq_single"
    out: dict[str, Any] = {"qType": q_type, "explanation": payload.get("explanation") or payload.get("solution") or ""}
    if q_type in ("mcq_single", "mcq_multi", "true_false"):
        out["correctIndices"] = list(payload.get("correctIndices") or [])
    elif q_type == "short_text":
        out["acceptedAnswers"] = list(payload.get("acceptedAnswers") or [])
    elif q_type == "order":
        out["correctOrder"] = list(payload.get("correctOrder") or payload.get("items") or [])
    elif q_type == "excel_task":
        if payload.get("expectedFormula"):
            out["expectedFormula"] = payload["expectedFormula"]
        if payload.get("criteriaLabels"):
            out["criteriaLabels"] = list(payload["criteriaLabels"])
    return out


def grade_quiz_answer(q: dict[str, Any], answer: dict[str, Any]) -> tuple[bool, int, int]:
    """Return (is_correct, criteria_passed, criteria_total)."""
    payload = q.get("payload") or {}
    q_type = q.get("qType") or "mcq_single"

    if q_type in ("mcq_single", "true_false"):
        expected = [int(i) for i in (payload.get("correctIndices") or [])]
        if not expected:
            return False, 0, 1
        sel = answer.get("index")
        if sel is None and isinstance(answer.get("indices"), list) and answer["indices"]:
            sel = answer["indices"][0]
        try:
            ok = int(sel) in expected
        except (TypeError, ValueError):
            ok = False
        return ok, (1 if ok else 0), 1

    if q_type == "mcq_multi":
        expected_set = {int(i) for i in (payload.get("correctIndices") or [])}
        raw_indices = answer.get("indices")
        if not isinstance(raw_indices, list) or not expected_set:
            return False, 0, max(1, len(expected_set))
        chosen = {int(i) for i in raw_indices}
        is_exact = chosen == expected_set
        net_hits = max(0, len(chosen & expected_set) - len(chosen - expected_set))
        return is_exact, net_hits, len(expected_set)

    if q_type == "short_text":
        accepted = [str(a).strip() for a in (payload.get("acceptedAnswers") or []) if str(a).strip()]
        got = str(answer.get("text") or "").strip()
        if not accepted or not got:
            return False, 0, 1
        case_sensitive = bool(payload.get("caseSensitive", False))
        if not case_sensitive:
            ok = got.lower() in [a.lower() for a in accepted]
        else:
            ok = got in accepted
        return ok, (1 if ok else 0), 1

    if q_type == "order":
        expected = [str(x).strip() for x in (payload.get("correctOrder") or payload.get("items") or [])]
        got = [str(x).strip() for x in (answer.get("order") or [])]
        if not expected or len(got) != len(expected):
            return False, 0, max(1, len(expected))
        matches = sum(1 for a, b in zip(got, expected) if a == b)
        return matches == len(expected), matches, len(expected)

    return False, 0, 1
