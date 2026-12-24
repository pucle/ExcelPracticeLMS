"""Kiểm thử tự động luồng "mở phiên từ máy chủ" cho Bài của tôi (Vấn đề 8).

Phủ: 6 mục (Study Guide + Quick Review x Excel/Word/PowerPoint) đều có packageUrl, tải được, gói hợp lệ
(giống SessionOpener.ValidatePackage bên C#), tiêu đề đọc được, khóa bất biến chống trùng, dọn bản trùng
(không đụng điểm), "Làm mới" (restart) và RBAC.
"""
from __future__ import annotations

import io
import json
import os
import sys
import tempfile
import zipfile
from pathlib import Path

os.environ["DATABASE_URL"] = ""
_tmp = tempfile.mkdtemp(prefix="mos_open_test_")
os.environ["LMS_DATA"] = _tmp
os.environ["LMS_DB"] = str(Path(_tmp) / "lms.db")
sys.path.insert(0, str(Path(__file__).resolve().parent))

from fastapi.testclient import TestClient  # noqa: E402

import server  # noqa: E402
from auth import issue_token  # noqa: E402
from db import get_db  # noqa: E402

APPS = ("excel", "word", "powerpoint")
START = "/api/student/analytics/study-guide/start"


def _token(uid: str, name: str, code: str) -> str:
    db = get_db(Path(os.environ["LMS_DATA"]))
    db.execute(
        "INSERT OR REPLACE INTO users (id, username, password_hash, display_name, role, created_at) VALUES (?, ?, 'x', ?, 'student', '2026-01-01T00:00:00Z')",
        (uid, code, name),
    )
    return issue_token({"sub": uid, "role": "student", "displayName": name, "studentCode": code}, ttl_seconds=7200)


def validate_package(raw: bytes, expected_app: str) -> int:
    """Python mirror of SessionOpener.ValidatePackage. Returns task count."""
    z = zipfile.ZipFile(io.BytesIO(raw))
    names = set(z.namelist())
    for n in names:
        assert ".." not in n and not n.startswith("/"), f"unsafe path {n}"
    assert "exam.json" in names, "thiếu exam.json"
    exam = json.loads(z.read("exam.json").decode("utf-8"))
    assert exam.get("projects"), "không có project"
    tasks = 0
    for p in exam["projects"]:
        tasks += len(p.get("tasks") or [])
        tpl = (p.get("template") or "").strip()
        if tpl:
            assert tpl in names, f"thiếu tệp project {tpl}"
    assert tasks > 0, "không có câu hỏi"
    assert exam.get("app", expected_app) == expected_app, "sai môn"
    return tasks


def run_all() -> None:
    c = TestClient(server.app)
    db = get_db(Path(os.environ["LMS_DATA"]))
    hdr = {"Authorization": "Bearer " + _token("stu_open_a", "Hoc Vien A", "SV900001")}
    hdr_b = {"Authorization": "Bearer " + _token("stu_open_b", "Hoc Vien B", "SV900002")}

    # 1. Tạo 6 mục: mỗi môn 1 Study Guide (mục tiêu cụ thể) + 1 Quick Review
    created: dict[str, str] = {}
    for app in APPS:
        obj = db.fetchone("SELECT id FROM mos_objectives WHERE app = ? ORDER BY domain_code, objective_code LIMIT 1", (app,))
        assert obj, f"chưa seed mục tiêu cho {app}"
        r = c.post(START, headers=hdr, json={"app": app, "mode": "training", "objectiveId": obj["id"]})
        assert r.status_code == 200, r.text
        created[f"sg-{app}"] = r.json()["attemptId"]
        r = c.post(START, headers=hdr, json={"app": app, "mode": "training"})
        assert r.status_code == 200, r.text
        created[f"quick-{app}"] = r.json()["attemptId"]
    assert len(set(created.values())) == 6
    print("[PASS] 1. Tạo 6 phiên (3 môn x Study Guide/Quick Review)")

    # 2. Bấm lại nhiều lần -> không sinh bản ghi mới (khóa bất biến)
    for key, aid in list(created.items()):
        app = key.split("-", 1)[1]
        body = {"app": app, "mode": "training"}
        if key.startswith("sg-"):
            body["objectiveId"] = db.fetchone("SELECT id FROM mos_objectives WHERE app = ? ORDER BY domain_code, objective_code LIMIT 1", (app,))["id"]
        for _ in range(3):
            r = c.post(START, headers=hdr, json=body)
            assert r.json()["attemptId"] == aid and r.json()["reused"] is True, (key, r.json())
    n = db.fetchone("SELECT COUNT(*) AS n FROM attempts WHERE user_id = 'stu_open_a' AND status IN ('in_progress','paused')")["n"]
    assert n == 6, f"kỳ vọng 6 bản ghi, thực tế {n}"
    print("[PASS] 2. Bấm lặp lại 3 lần/mục: vẫn đúng 6 bản ghi (idempotent), reused=True")

    # 3. my-items: tiêu đề đọc được, đủ trường, có packageUrl, tải + giải nén hợp lệ cả 6 mục
    items = c.get("/api/desktop/my-items", headers=hdr).json()["savedTests"]
    assert len(items) == 6, len(items)
    seen_titles = set()
    for it in items:
        assert it["packageUrl"] == f"/api/sessions/{it['id']}/package.mospractice"
        assert it["displayTitle"].startswith(("Study Guide ·", "Quick Review ·")), it["displayTitle"]
        assert it["displayTitle"].endswith("· Training"), it["displayTitle"]
        assert it["examCode"] in ("MO-210", "MO-110", "MO-310")
        assert "elapsedSeconds" in it and "questionCount" in it and "updatedAt" in it
        seen_titles.add(it["displayTitle"])
        pk = c.get(it["packageUrl"], headers=hdr)
        assert pk.status_code == 200, (it["id"], pk.status_code, pk.text[:200])
        tasks = validate_package(pk.content, it["app"])
        print(f"      - {it['app']:<10} {it['displayTitle']}  ({tasks} câu, gói {len(pk.content)//1024} KB)")
    assert len(seen_titles) == 6, "6 dòng phải có tên khác nhau"
    print("[PASS] 3. Cả 6 mục: tiêu đề đầy đủ & khác nhau, packageUrl tải được, gói hợp lệ (exam.json + tệp project)")

    # 4. RBAC: người khác không tải được
    any_id = items[0]["id"]
    assert c.get(f"/api/sessions/{any_id}/package.mospractice", headers=hdr_b).status_code == 403
    assert c.get(f"/api/sessions/{any_id}/package.mospractice").status_code in (401, 403)
    print("[PASS] 4. RBAC: tài khoản khác bị 403, không token bị 401/403")

    # 5. Dọn bản trùng cũ: chèn bản trùng 0 tiến độ + 1 bản trùng có tiến độ + 1 bản đã nộp (điểm)
    import uuid
    first = items[0]
    key_row = db.fetchone("SELECT * FROM attempts WHERE id = ?", (first["id"],))

    def ins(status: str, elapsed: int, score: int = 0, updated: str = "2026-01-01T00:00:00+00:00") -> str:
        aid = "att_" + uuid.uuid4().hex[:14]
        db.execute(
            """INSERT INTO attempts(id, user_id, app, exam_id, exam_title, assignment_id, class_id, mode, status,
               current_project_idx, current_task_idx, score_1000, pass_threshold, passed, earned_points, max_points,
               elapsed_seconds, state_json, source_attempt_id, started_at, updated_at, submitted_at)
               VALUES(?, ?, ?, ?, ?, '', '', ?, ?, 0, 0, ?, 700, 0, 0, 0, ?, ?, '', ?, ?, '')""",
            (aid, "stu_open_a", key_row["app"], key_row["exam_id"], key_row["exam_title"], key_row["mode"], status,
             score, elapsed, key_row["state_json"], updated, updated),
        )
        db.commit()
        return aid

    dup_zero1, dup_zero2 = ins("in_progress", 0), ins("paused", 0)
    dup_progress = ins("in_progress", 900)
    done_id = ins("submitted", 1200, score=820)
    c.get("/api/desktop/my-items", headers=hdr)  # kích hoạt dọn
    st = {r["id"]: r["status"] for r in db.fetchall("SELECT id, status FROM attempts WHERE user_id = 'stu_open_a'")}
    assert st[dup_zero1] == "archived" and st[dup_zero2] == "archived", st
    assert st[dup_progress] == "in_progress", "bản có tiến độ không được archive"
    assert st[done_id] == "submitted", "bản đã có điểm không được đụng"
    assert db.fetchone("SELECT score_1000 FROM attempts WHERE id = ?", (done_id,))["score_1000"] == 820
    print("[PASS] 5. Dọn trùng: archive bản 0 tiến độ; giữ bản có tiến độ & bản có điểm (820/1000) nguyên vẹn, không xóa dữ liệu")

    # 6. Làm mới (restart): bản cũ archived, bản mới sinh ra, vẫn 1 bản đang làm cho khóa đó
    app = first["app"]
    body = {"app": app, "mode": "training"}
    if first["displayTitle"].startswith("Study Guide"):
        body["objectiveId"] = json.loads(key_row["state_json"])["studyGuideObjectives"][0]
    r = c.post(START, headers=hdr, json={**body, "restart": True})
    assert r.status_code == 200 and r.json()["reused"] is False and r.json()["attemptId"] != first["id"], r.text
    assert db.fetchone("SELECT status FROM attempts WHERE id = ?", (first["id"],))["status"] == "archived"
    print("[PASS] 6. 'Làm mới' (restart): bản cũ archived, bản mới được tạo")

    print("\nALL OPEN-SESSION TESTS PASSED!")


if __name__ == "__main__":
    run_all()
