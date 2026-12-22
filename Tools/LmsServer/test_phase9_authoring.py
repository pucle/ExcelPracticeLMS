"""Phase 9 pytest suite: Authoring Studio (versioning/fork), Before/After OOXML Diff Recorder,
Auto-Compose from Bank, Deterministic Seed Variants, Assignment Windows & Item Analysis.
"""
from __future__ import annotations

import io
import os
import sys
import zipfile
from datetime import datetime, timezone
from pathlib import Path

from fastapi.testclient import TestClient

SERVER_DIR = Path(__file__).resolve().parent
if str(SERVER_DIR) not in sys.path:
    sys.path.insert(0, str(SERVER_DIR))

os.environ.setdefault("LMS_DATA", str(SERVER_DIR / "_test_phase9_data"))
os.environ.setdefault("DATABASE_URL", "")
os.environ.setdefault("STORAGE_BACKEND", "local")

import server  # noqa: E402
from auth import issue_token  # noqa: E402

client = TestClient(server.app)


def _seed_user(uid: str, name: str, role: str = "teacher") -> dict[str, str]:
    db = server._v2_db
    db.execute(
        "INSERT OR REPLACE INTO users (id, username, display_name, role, password_hash, student_code, avatar_json, created_at) VALUES (?, ?, ?, ?, 'x', '', '{}', ?)",
        (uid, uid, name, role, datetime.now(timezone.utc).isoformat()),
    )
    db.commit()
    tok = issue_token({"id": uid, "sub": uid, "name": name, "role": role})
    return {"Authorization": f"Bearer {tok}"}


def _make_docx_bytes(landscape: bool = False, heading: bool = False, track: bool = False) -> bytes:
    buf = io.BytesIO()
    with zipfile.ZipFile(buf, "w", zipfile.ZIP_DEFLATED) as z:
        p_style = "<w:pPr><w:pStyle w:val='Heading1'/></w:pPr>" if heading else ""
        orient = " w:orient='landscape'" if landscape else ""
        z.writestr(
            "word/document.xml",
            f"<w:document xmlns:w='http://schemas.openxmlformats.org/wordprocessingml/2006/main'><w:body><w:p>{p_style}<w:r><w:t>Hello</w:t></w:r></w:p><w:sectPr><w:pgSz w:w='12240' w:h='15840'{orient}/></w:sectPr></w:body></w:document>",
        )
        z.writestr(
            "word/settings.xml",
            "<w:settings xmlns:w='http://schemas.openxmlformats.org/wordprocessingml/2006/main'>"
            + ("<w:trackRevisions/>" if track else "")
            + "</w:settings>",
        )
    return buf.getvalue()


def test_versioning_revisions_and_fork():
    hdr_t = _seed_user("p9_t1", "Thầy Nam", "teacher")
    hdr_t2 = _seed_user("p9_t2", "Cô Hoa", "teacher")

    # Create v1
    r1 = client.post("/api/authoring/exams", json={
        "app": "excel", "office_version": "M365", "title": "Đề Excel Q1",
        "passing_score": 720, "duration_minutes": 45, "is_public": True,
        "summary": "Bản đầu tiên", "exam": {"projects": []},
    }, headers=hdr_t)
    assert r1.status_code == 200 and r1.json()["version"] == 1
    eid = r1.json()["id"]

    # Update to v2
    r2 = client.post("/api/authoring/exams", json={
        "id": eid, "app": "excel", "office_version": "M365", "title": "Đề Excel Q1 (v2)",
        "passing_score": 700, "duration_minutes": 50, "is_public": True,
        "summary": "Chỉnh ngưỡng điểm 700", "exam": {"projects": []},
    }, headers=hdr_t)
    assert r2.status_code == 200 and r2.json()["version"] == 2

    revs = client.get(f"/api/authoring/exams/{eid}/revisions", headers=hdr_t).json()["items"]
    assert len(revs) == 2

    # Another teacher forks public exam
    fk = client.post(f"/api/authoring/exams/{eid}/fork", headers=hdr_t2)
    assert fk.status_code == 200 and fk.json()["parent_exam_id"] == eid


def test_diff_suggest_compose_and_seed_variant():
    hdr = _seed_user("p9_t3", "Giáo viên", "teacher")
    before = _make_docx_bytes(landscape=False, heading=False, track=False)
    after = _make_docx_bytes(landscape=True, heading=True, track=True)

    r = client.post(
        "/api/authoring/diff-suggest",
        data={"app": "word", "wrap_any_of": "true"},
        files={
            "before_file": ("before.docx", before, "application/vnd.openxmlformats-officedocument.wordprocessingml.document"),
            "after_file": ("after.docx", after, "application/vnd.openxmlformats-officedocument.wordprocessingml.document"),
        },
        headers=hdr,
    )
    assert r.status_code == 200
    chks = r.json()["checks"]
    assert len(chks) == 1 and chks[0]["type"] == "anyOf"
    types = {c["type"] for c in chks[0]["checks"]}
    assert {"wordPageSetup", "wordParagraphStyle", "wordTrackChanges"}.issubset(types)

    # Auto-compose from sample bank
    comp = client.post("/api/authoring/compose", json={
        "app": "excel", "title": "Đề ghép tự động", "task_count": 6, "duration_minutes": 25, "shuffle": True, "seed": "cls10A",
    }, headers=hdr)
    assert comp.status_code == 200 and comp.json()["task_count"] == 6

    # Seed variant deterministic scaling
    ex = comp.json()["exam"]
    sv1 = client.post("/api/authoring/seed-variant", json={"exam": ex, "student_seed": "MSSV001"}, headers=hdr).json()
    sv2 = client.post("/api/authoring/seed-variant", json={"exam": ex, "student_seed": "MSSV001"}, headers=hdr).json()
    assert sv1["multiplier"] == sv2["multiplier"] and sv1["multiplier"] in (2, 3, 4, 5)
    assert sv1["exam"]["id"] == sv2["exam"]["id"]


def test_assignment_window_and_item_analysis():
    hdr_t = _seed_user("p9_t4", "Thầy Minh", "teacher")
    w = client.put("/api/authoring/assignments/asg_p9_1/window", json={
        "class_id": "cls_1", "allowed_modes": "testing", "time_limit_minutes": 50,
        "max_attempts": 2, "open_at": "2026-12-01T00:00:00Z", "close_at": "2026-12-31T23:59:59Z",
        "score_visibility": "after_close", "allow_review": False,
    }, headers=hdr_t)
    assert w.status_code == 200
    got = client.get("/api/authoring/assignments/asg_p9_1/window", headers=hdr_t).json()
    assert got["allowed_modes"] == "testing" and got["allow_review"] is False

    # Seed task_results for item analysis (hard task + high blank rate)
    db = server._v2_db
    now = datetime.now(timezone.utc).isoformat()
    for i in range(4):
        db.execute(
            """INSERT OR REPLACE INTO task_results
               (id, attempt_id, user_id, app, exam_id, project_id, task_id, objective_id, passed, earned_points, max_points, active_seconds, created_at)
               VALUES (?, 'a1', ?, 'excel', 'ex_ia_1', 'p1', 'p1t1', 'MO210.4.3', 0, 0, 2, 1, ?)""",
            (f"tr_ia_{i}", f"u_{i}", now),
        )
    db.commit()

    ia = client.get("/api/authoring/exams/ex_ia_1/item-analysis", headers=hdr_t)
    assert ia.status_code == 200
    item = ia.json()["items"][0]
    assert item["task_id"] == "p1t1"
    assert "Quá khó (<25%)" in item["flags"]
    assert "Bỏ trống cao (>30%)" in item["flags"]
