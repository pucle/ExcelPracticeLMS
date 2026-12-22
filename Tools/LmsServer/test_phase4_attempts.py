"""Phase 4 unit & integration tests:
- Official MOS objectives catalog (MO-210, MO-110, MO-310) & objective normalization (legacy string + structured object)
- Metric formulas: accuracy, full-pass task, idle > 5 min clamping, recency-weighted mastery (>= 3 samples, < 60% weak, < 3 gap)
- GMetrix attempt lifecycle: Training vs Testing, pause/resume Saved Tests, Completed Tests
- Incremental rollup into user_objective_mastery, class_objective_stats, exam_stats + B2 JSONL.gz check archive
- Review Missed Questions ('Ôn lại câu sai') launching a Training session with only missed tasks
- Legacy exam JSON migration script
"""
from __future__ import annotations

import json
import os
import sys
import tempfile
from pathlib import Path

import pytest
from fastapi.testclient import TestClient

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT))

from mos_objectives import (  # noqa: E402
    clamp_active_duration,
    compute_recency_weighted_mastery,
    normalize_objective,
)


@pytest.fixture(scope="module", autouse=True)
def _isolated_env():
    tmp = tempfile.mkdtemp(prefix="mp_phase4_")
    os.environ["LMS_DATA"] = tmp
    os.environ["DATABASE_URL"] = ""
    os.environ["STORAGE_BACKEND"] = "local"
    os.environ["JWT_SECRET"] = "phase4-test-secret-key-32-characters-min"
    os.environ["BOOTSTRAP_ADMIN_USER"] = "admin"
    os.environ["BOOTSTRAP_ADMIN_PASS"] = "admin1234"
    import db as db_mod
    db_mod.reset_db_cache()
    import server
    server._v2_db = server.init_runtime()
    server.db = server._v2_db
    yield tmp


def test_metric_formulas_and_objective_normalization():
    # Idle > 5 minutes (300s) is clamped to 300s
    assert clamp_active_duration(45) == 45
    assert clamp_active_duration(900) == 300
    assert clamp_active_duration(-5) == 0

    # < 3 tasks => coverage gap, NOT weak
    m2 = compute_recency_weighted_mastery([0.2, 0.3])
    assert m2["sampleCount"] == 2
    assert m2["conclusive"] is False
    assert m2["isGap"] is True
    assert m2["isWeak"] is False

    # >= 3 tasks, newest-first weighted: [0.2, 0.5, 0.9] -> (0.2*1 + 0.5*0.7 + 0.9*0.49) / (1+0.7+0.49) = 0.4525 < 0.60 => weak
    m_weak = compute_recency_weighted_mastery([0.2, 0.5, 0.9])
    assert m_weak["conclusive"] is True
    assert m_weak["isGap"] is False
    assert m_weak["isWeak"] is True
    assert abs(m_weak["masteryScore"] - 0.4525) < 0.002

    # >= 3 tasks, improving recently: [1.0, 0.9, 0.2] -> (1.0 + 0.63 + 0.098)/2.19 = 0.789 >= 0.60 => not weak
    m_good = compute_recency_weighted_mastery([1.0, 0.9, 0.2])
    assert m_good["conclusive"] is True
    assert m_good["isWeak"] is False
    assert m_good["masteryScore"] > 0.78

    # Legacy string objective & structured object objective both normalize cleanly
    legacy = normalize_objective("4.4.1 Perform conditional operations with SUMIFS", "excel")
    assert legacy["objectiveId"] == "MO210.4.4"
    assert legacy["examCode"] == "MO-210"

    structured = normalize_objective({"app": "word", "objectiveId": "MO110.4.2", "name": "Table of Contents"}, "word")
    assert structured["objectiveId"] == "MO110.4.2"
    assert structured["examCode"] == "MO-110"


def test_gmetrix_attempt_lifecycle_rollups_and_review_missed():
    import server
    client = TestClient(server.app)

    # 1. Verify official MOS objectives seeded across all 3 apps
    for app_name, min_count in [("excel", 15), ("word", 12), ("powerpoint", 10)]:
        r = client.get(f"/api/mos/objectives?app={app_name}")
        assert r.status_code == 200
        data = r.json()
        assert len(data["objectives"]) >= min_count
        assert "mastery" in data["metrics"]

    # Login as admin
    tok = client.post("/api/lms/auth/login", json={"username": "admin", "password": "admin1234"}).json()["token"]
    hdr = {"Authorization": f"Bearer {tok}"}

    # 2. Start Testing Mode attempt (withholds per-task feedback until finish)
    start = client.post(
        "/api/attempts/start",
        headers=hdr,
        json={"app": "excel", "examId": "mo210-mock-01", "examTitle": "MO-210 Mock 1", "classId": "cls_demo", "mode": "testing", "passThreshold": 700},
    )
    assert start.status_code == 200
    att_id = start.json()["attemptId"]

    # Pause -> appears in Saved Tests
    sv = client.patch(
        f"/api/attempts/{att_id}/state",
        headers=hdr,
        json={"status": "paused", "currentProjectIdx": 0, "currentTaskIdx": 1, "elapsedSeconds": 120, "flaggedTasks": ["p1t2"]},
    )
    assert sv.status_code == 200
    saved = client.get("/api/attempts/saved?app=excel", headers=hdr).json()["items"]
    assert any(x["id"] == att_id and x["status"] == "paused" for x in saved)

    # Submit 3 tasks on MO210.4.4 (2 passed, 1 missed; idle 600s gets clamped to 300s)
    t1 = client.post(
        f"/api/attempts/{att_id}/tasks/p1t1/submit",
        headers=hdr,
        json={
            "projectId": "p1",
            "objective": "4.4 SUMIFS",
            "activeSeconds": 600,
            "checks": [{"type": "formulaUses", "passed": True, "earned": 1, "maxPoints": 1}],
        },
    )
    assert t1.status_code == 200
    assert t1.json()["activeSeconds"] == 300
    assert t1.json()["feedback"] is None  # Testing mode hides feedback

    client.post(
        f"/api/attempts/{att_id}/tasks/p1t2/submit",
        headers=hdr,
        json={
            "projectId": "p1",
            "objective": {"app": "excel", "objectiveId": "MO210.4.4"},
            "activeSeconds": 40,
            "flagged": True,
            "checks": [
                {"type": "formulaUses", "passed": True, "earned": 1, "maxPoints": 1},
                {"type": "cellValue", "passed": False, "earned": 0, "maxPoints": 1},
            ],
        },
    )
    client.post(
        f"/api/attempts/{att_id}/tasks/p1t3/submit",
        headers=hdr,
        json={
            "projectId": "p1",
            "objective": "MO210.4.4",
            "activeSeconds": 50,
            "checks": [{"type": "cellValue", "passed": True, "earned": 1, "maxPoints": 1}],
        },
    )

    # 3. Finish attempt -> 3/4 pts = 750/1000 (>= 700 pass), incremental rollup updates mastery + class + exam stats
    fin = client.post(f"/api/attempts/{att_id}/finish", headers=hdr, json={})
    assert fin.status_code == 200
    f = fin.json()
    assert f["score1000"] == 750
    assert f["passed"] is True
    assert f["fullPassTasks"] == 2
    assert f["missedTaskIds"] == ["p1t2"]
    assert f["checksArchiveKey"].endswith("checks.jsonl.gz")
    assert len(f["masteryUpdates"]) == 1
    assert f["masteryUpdates"][0]["objectiveId"] == "MO210.4.4"
    assert f["masteryUpdates"][0]["conclusive"] is True

    # Verify DB rollups were written immediately
    db = server._v2_db
    uom = db.fetchone("SELECT * FROM user_objective_mastery WHERE objective_id = 'MO210.4.4'")
    assert uom is not None and int(uom["task_count"]) == 3
    cos = db.fetchone("SELECT * FROM class_objective_stats WHERE class_id = 'cls_demo' AND objective_id = 'MO210.4.4'")
    assert cos is not None and int(cos["student_count"]) == 1
    es = db.fetchone("SELECT * FROM exam_stats WHERE exam_id = 'mo210-mock-01'")
    assert es is not None and int(es["attempt_count"]) == 1 and int(es["pass_count"]) == 1

    # Completed Tests contains att_id; Saved Tests no longer contains att_id
    comp = client.get("/api/attempts/completed?app=excel", headers=hdr).json()["items"]
    assert any(x["id"] == att_id for x in comp)
    saved_after = client.get("/api/attempts/saved?app=excel", headers=hdr).json()["items"]
    assert not any(x["id"] == att_id for x in saved_after)

    # 4. GMetrix "Ôn lại câu sai" -> launches Training attempt containing ONLY p1t2
    rev = client.post(f"/api/attempts/{att_id}/review-missed", headers=hdr)
    assert rev.status_code == 200
    rd = rev.json()
    assert rd["mode"] == "training"
    assert rd["taskIds"] == ["p1t2"]
    assert rd["sourceAttemptId"] == att_id

    # In Training mode, submitting p1t2 returns immediate check feedback
    t_retry = client.post(
        f"/api/attempts/{rd['attemptId']}/tasks/p1t2/submit",
        headers=hdr,
        json={
            "projectId": "p1",
            "objective": "MO210.4.4",
            "activeSeconds": 25,
            "usedHint": True,
            "checks": [{"type": "cellValue", "passed": True, "earned": 1, "maxPoints": 1}],
        },
    )
    assert t_retry.status_code == 200
    assert t_retry.json()["feedback"]["fullPass"] is True


def test_legacy_exam_objective_migration_script():
    from scripts.migrate_exam_objectives import migrate_exam_file

    tmp_dir = Path(tempfile.mkdtemp(prefix="mp_mig_exam_"))
    sample = tmp_dir / "legacy_exam.json"
    sample.write_text(
        json.dumps(
            {
                "id": "legacy-01",
                "title": "Legacy Excel Exam",
                "projects": [
                    {
                        "id": "p1",
                        "tasks": [
                            {"id": "p1t1", "text": "Use SUMIFS", "objective": "4.4 Conditional functions", "checks": []},
                            {"id": "p1t2", "text": "Create Clustered Column chart", "checks": []},
                        ],
                    }
                ],
            }
        ),
        encoding="utf-8",
    )
    total, updated = migrate_exam_file(sample, dry_run=False)
    assert total == 2 and updated == 2
    out = json.loads(sample.read_text(encoding="utf-8"))
    assert out["app"] == "excel"
    assert out["passingScore"] == 700
    # Legacy string objective is preserved untouched!
    assert out["projects"][0]["tasks"][0]["objective"] == "4.4 Conditional functions"
    assert out["projects"][0]["tasks"][0]["objectiveSpec"]["objectiveId"] == "MO210.4.4"
    assert out["projects"][0]["tasks"][1]["objectiveSpec"]["objectiveId"] == "MO210.5.3"
