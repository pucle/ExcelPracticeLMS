"""Unit & integration tests for GĐ1: migrations (upgrade + rollback), roles & scoping,
CSV class roster import, question bank + Exam JSON import, Exam mode (start/submit/duplicate/anomaly),
per-task regrading via excelpractice-cli, and scoring policy."""
import json
import os
import shlex
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
SERVER_DIR = Path(__file__).resolve().parents[1]
EXAMS_DIR = ROOT / "AddIn" / "Exams"
CLI_DLL = ROOT / "Tools" / "GradeCli" / "bin" / "Release" / "net8.0" / "excelpractice-cli.dll"

sys.path.insert(0, str(SERVER_DIR))


def test_gd1_end_to_end():
    w = Path(tempfile.mkdtemp(prefix="ep_gd1_"))
    try:
        os.environ.update(
            LMS_DATA=str(w / "data"),
            DATABASE_URL="",
            STORAGE_BACKEND="local",
            ADMIN_TOKEN="adm-secret",
            JWT_SECRET="test-jwt-secret-key-32-chars-minimum",
            BOOTSTRAP_ADMIN_USER="admin",
            BOOTSTRAP_ADMIN_PASS="pass1234",
            EXPRACTICE_CLI=f"dotnet {CLI_DLL}",
        )

        # Reset cached modules / DB if any
        import db as db_mod
        db_mod.reset_db_cache()
        import migrate
        import server
        server._v2_db = server.init_runtime()
        from fastapi.testclient import TestClient

        # 1. Verify reversible migration (downgrade + upgrade)
        test_db = db_mod.create_connection(w / "mig_test")
        assert migrate.upgrade(test_db, target="001_lms_core") == ["001_lms_core"]
        assert migrate.applied_versions(test_db) == ["001_lms_core"]
        assert migrate.downgrade(test_db, 1) == ["001_lms_core"]
        assert migrate.applied_versions(test_db) == []
        assert migrate.upgrade(test_db, target="001_lms_core") == ["001_lms_core"]
        test_db.conn.close()

        c = TestClient(server.app)
        assert c.get("/healthz").json()["ok"] is True

        # 2. Admin login & create 2 teachers (verify teacher isolation)
        r_login = c.post("/api/lms/auth/login", json={"username": "admin", "password": "pass1234"})
        assert r_login.status_code == 200, r_login.text
        adm_hdr = {"Authorization": f"Bearer {r_login.json()['token']}"}

        c.post("/api/lms/users", headers=adm_hdr, json={"username": "gv1", "password": "pw11", "role": "teacher", "displayName": "Cô Lan"})
        c.post("/api/lms/users", headers=adm_hdr, json={"username": "gv2", "password": "pw22", "role": "teacher", "displayName": "Thầy Minh"})

        gv1_tok = c.post("/api/lms/auth/login", json={"username": "gv1", "password": "pw11"}).json()["token"]
        gv2_tok = c.post("/api/lms/auth/login", json={"username": "gv2", "password": "pw22"}).json()["token"]
        gv1_hdr = {"Authorization": f"Bearer {gv1_tok}"}
        gv2_hdr = {"Authorization": f"Bearer {gv2_tok}"}

        # 3. Class creation + CSV import + teacher scoping
        cls_r = c.post("/api/lms/classes", headers=gv1_hdr, json={"code": "MOS-A1", "name": "MOS Excel K1"})
        assert cls_r.status_code == 200, cls_r.text
        cid = cls_r.json()["id"]

        assert c.get("/api/lms/classes", headers=gv2_hdr).json() == []
        assert c.get(f"/api/lms/classes/{cid}/students", headers=gv2_hdr).status_code == 403

        csv_data = "\ufeffHọ tên,MSSV,Email\nNguyễn Văn An,SV001,an@edu.vn\nTrần Thị Bình,SV002,binh@edu.vn\n"
        imp_r = c.post(f"/api/lms/classes/{cid}/import-csv", headers=gv1_hdr, data={"csvText": csv_data})
        assert imp_r.status_code == 200 and imp_r.json()["inserted"] == 2
        assert len(c.get(f"/api/lms/classes/{cid}/students", headers=gv1_hdr).json()) == 2

        # Student login against CSV roster
        stu_login = c.post("/api/lms/auth/login", json={"classCode": "MOS-A1", "studentCode": "SV001"})
        assert stu_login.status_code == 200 and stu_login.json()["user"]["displayName"] == "Nguyễn Văn An"
        assert c.post("/api/lms/auth/login", json={"classCode": "MOS-A1", "studentCode": "SV999"}).status_code == 403

        # 4. Question bank CRUD + import from existing Exam JSON
        q1 = c.post("/api/lms/questions", headers=gv1_hdr, json={
            "title": "Hàm tính tổng có điều kiện là gì?",
            "qType": "mcq_single",
            "topicTag": "Functions",
            "difficulty": "easy",
            "points": 100,
            "payload": {"options": ["SUMIF", "COUNTIF", "VLOOKUP", "IF"], "correctIndices": [0]},
        })
        assert q1.status_code == 200
        exam_json = json.loads((EXAMS_DIR / "buoi1-nhap-lieu-mini.json").read_text(encoding="utf-8"))
        q_imp = c.post("/api/lms/questions/import-exam-json", headers=gv1_hdr, json={"examJson": exam_json})
        assert q_imp.status_code == 200 and q_imp.json()["imported"] >= 1
        assert len(c.get("/api/lms/questions", headers=gv2_hdr).json()) == 0

        # 5. Exam set creation
        qids = [q1.json()["id"], q_imp.json()["questions"][0]["id"]]
        es = c.post("/api/lms/exam-sets", headers=gv1_hdr, json={
            "title": "Đề kiểm tra buổi 1",
            "mode": "exam",
            "durationMinutes": 15,
            "maxAttempts": 1,
            "scoringPolicy": "highest",
            "questionIds": qids,
        })
        assert es.status_code == 200 and len(es.json()["items"]) == 2

        # 6. Exam mode: start + submit with real .zip regraded on server + duplicate block + anomalies + report/CSV
        cli = shlex.split(os.environ["EXPRACTICE_CLI"], posix=os.name != "nt")
        exam_file = EXAMS_DIR / "buoi1-nhap-lieu-mini.json"
        (w / "data" / "exams").mkdir(parents=True, exist_ok=True)
        shutil.copy2(exam_file, w / "data" / "exams" / "buoi1-nhap-lieu-mini.json")
        key = json.loads((EXAMS_DIR / "answers" / "buoi1-nhap-lieu-mini.answer.json").read_text(encoding="utf-8"))
        (w / "ans.json").write_text(json.dumps(key["projects"]["p1"]), encoding="utf-8")
        subprocess.run([*cli, "build-spec", "--spec", str(w / "ans.json"), "--out", str(w / "ans.xlsx")], check=True)
        subprocess.run([*cli, "make-submission", "--exam", str(exam_file), "--output", f"p1={w / 'ans.xlsx'}", "--student-id", "SV001", "--student-name", "Nguyễn Văn An", "--class", "MOS-A1", "--out", str(w / "sub1.zip")], check=True)

        st_res = c.post("/api/lms/exams/start", json={
            "examId": "buoi1-nhap-lieu-mini",
            "examTitle": "Buổi 1",
            "studentId": "SV001",
            "studentName": "Nguyễn Văn An",
            "className": "MOS-A1",
            "durationMinutes": 15,
        })
        assert st_res.status_code == 200, st_res.text
        sid = st_res.json()["sessionId"]

        with open(w / "sub1.zip", "rb") as f:
            sub_res = c.post("/api/lms/exams/submit", data={
                "sessionId": sid,
                "examId": "buoi1-nhap-lieu-mini",
                "examTitle": "Buổi 1",
                "studentId": "SV001",
                "studentName": "Nguyễn Văn An",
                "className": "MOS-A1",
                "score1000": 1000,
                "earned": 10,
                "maxPoints": 10,
                "elapsedSeconds": 120,
                "tasksJson": json.dumps([{"project": "p1", "task": "p1t1", "earned": 3, "max": 3, "correct": True}]),
                "focusWarningsJson": json.dumps([{"timestamp": "2026-12-06T00:00:00Z", "durationSeconds": 4}, {"timestamp": "2026-12-06T00:01:00Z", "durationSeconds": 5}]),
            }, files={"file": ("sub1.zip", f, "application/zip")})
        assert sub_res.status_code == 200, sub_res.text
        sj = sub_res.json()
        assert sj["verified"] is True and sj["score"] == 1000
        assert any(a.startswith("focus_lost:") for a in sj["anomalies"])

        # Duplicate submit blocked (409) & re-start blocked (403)
        dup_res = c.post("/api/lms/exams/submit", data={
            "sessionId": sid, "examId": "buoi1-nhap-lieu-mini", "studentId": "SV001", "studentName": "Nguyễn Văn An", "score1000": 1000
        })
        assert dup_res.status_code == 409
        assert c.post("/api/lms/exams/start", json={
            "examId": "buoi1-nhap-lieu-mini", "studentId": "SV001", "studentName": "Nguyễn Văn An"
        }).status_code == 403

        # Teacher 1 sees report + detail + CSV; Teacher 2 does NOT see Teacher 1's class results
        rep1 = c.get("/api/lms/reports/exams", headers=gv1_hdr).json()
        assert len(rep1) == 1 and rep1[0]["studentCode"] == "SV001" and rep1[0]["focusWarningsCount"] == 2
        assert len(c.get("/api/lms/reports/exams", headers=gv2_hdr).json()) == 0
        det = c.get(f"/api/lms/reports/exams/{sid}", headers=gv1_hdr).json()
        assert len(det["tasks"]) > 0
        csv_rep = c.get("/api/lms/reports/exams.csv", headers=gv1_hdr)
        assert csv_rep.status_code == 200 and "SV001" in csv_rep.text

        # 7. Scoring policy helper unit checks
        from lms_routes import compute_policy_score
        assert compute_policy_score([400, 900, 700], "highest") == 900
        assert compute_policy_score([400, 900, 700], "latest") == 700
        assert compute_policy_score([400, 900, 800], "average") == 700

        # 8. Kahoot CSV bulk import -> Exam Set creation & PUT edit
        kahoot_csv = (
            "Question,Answer 1,Answer 2,Answer 3,Answer 4,Time limit,Correct answer(s),Topic\n"
            "\"Ham tinh tong?\",SUM,AVG,MIN,MAX,20,1,MO-210\n"
            "\"Excel la phan mem bang tinh?\",Dung,Sai,,,15,1,MO-210\n"
        )
        imp = c.post("/api/lms/questions/import-bulk", headers=gv1_hdr, json={
            "content": kahoot_csv,
            "createExamSet": True,
            "examSetTitle": "Quiz CSV Kahoot",
            "mode": "live",
        })
        assert imp.status_code == 200, imp.text
        imp_j = imp.json()
        assert imp_j["imported"] == 2
        es_id = imp_j["examSet"]["id"]
        q0_id = imp_j["questions"][0]["id"]
        upd_es = c.put(f"/api/lms/exam-sets/{es_id}", headers=gv1_hdr, json={
            "title": "Quiz CSV Kahoot (Updated)",
            "mode": "live",
            "durationMinutes": 15,
            "maxAttempts": 1,
            "scoringPolicy": "highest",
            "questionIds": [q0_id],
        })
        assert upd_es.status_code == 200 and len(upd_es.json()["items"]) == 1
        assert upd_es.json()["title"] == "Quiz CSV Kahoot (Updated)"

        # 9. Profile view & update (/auth/me) + bulk-delete questions/exam-sets
        prof_upd = c.put("/api/lms/auth/me", headers=gv1_hdr, json={"displayName": "Cô Lan (MOS)"})
        assert prof_upd.status_code == 200 and prof_upd.json()["user"]["displayName"] == "Cô Lan (MOS)"

        q_ids = [x["id"] for x in imp_j["questions"]]
        bd_q = c.post("/api/lms/questions/bulk-delete", headers=gv1_hdr, json={"ids": q_ids})
        assert bd_q.status_code == 200 and bd_q.json()["deleted"] == 2
        bd_es = c.post("/api/lms/exam-sets/bulk-delete", headers=gv1_hdr, json={"ids": [es_id]})
        assert bd_es.status_code == 200 and bd_es.json()["deleted"] == 1
    finally:
        shutil.rmtree(w, ignore_errors=True)
