"""Học viên lấy bài tập từ add-in chỉ bằng MSSV: không mã lớp, không dán token; bài gán lớp chỉ hiện đúng lớp."""
import io
import json
import os
import shutil
import sys
import tempfile
import zipfile
from pathlib import Path

SERVER_DIR = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SERVER_DIR))


def _pkg(exam_id: str) -> bytes:
    b = io.BytesIO()
    with zipfile.ZipFile(b, "w") as z:
        z.writestr("manifest.json", json.dumps({"examId": exam_id}))
        z.writestr("exam.json", json.dumps({"id": exam_id, "title": exam_id, "tasks": []}))
    return b.getvalue()


def test_student_flow_without_class_code_or_token():
    w = Path(tempfile.mkdtemp(prefix="ep_stu_"))
    try:
        os.environ.update(
            LMS_DATA=str(w / "data"), DATABASE_URL="", STORAGE_BACKEND="local", ADMIN_TOKEN="adm-secret",
            STUDENT_TOKENS="shared-tok", JWT_SECRET="test-jwt-secret-key-32-chars-minimum",
            BOOTSTRAP_ADMIN_USER="admin", BOOTSTRAP_ADMIN_PASS="pass1234",
        )
        import db as db_mod
        db_mod.reset_db_cache()
        import server
        server._v2_db = server.init_runtime()
        # Các test khác có thể đã import server trước đó với cấu hình khác: đặt lại trực tiếp.
        import sqlite3
        server.db = sqlite3.connect(server.DATA / "lms.db", check_same_thread=False)
        server.db.row_factory = sqlite3.Row
        server.db.executescript(
            "create table if not exists assignments(id text primary key, title text, description text, due_at text, version integer, exam_id text, signed integer, max_attempts integer, created text);"
            "create table if not exists submissions(id integer primary key autoincrement, assignment_id text, student_id text, student_name text, class_name text, claimed integer, score integer, verified integer, attempt integer, file text, created text, note text);"
        )
        server.STUDENT_TOKENS = {"shared-tok"}
        server.ADMIN_TOKEN = "adm-secret"
        from fastapi.testclient import TestClient

        c = TestClient(server.app)
        adm = {"Authorization": "Bearer " + c.post("/api/lms/auth/login", json={"username": "admin", "password": "pass1234"}).json()["token"]}
        a1 = c.post("/api/lms/classes", headers=adm, json={"code": "A1", "name": "Lớp A1"}).json()
        b1 = c.post("/api/lms/classes", headers=adm, json={"code": "B1", "name": "Lớp B1"}).json()
        c.post(f"/api/lms/classes/{a1['id']}/import-csv", headers=adm, data={"csvText": "full_name,student_code\nAn,SV001\n"})
        c.post(f"/api/lms/classes/{b1['id']}/import-csv", headers=adm, data={"csvText": "full_name,student_code\nBình,SV002\n"})
        for aid in ("chung", "chi-a1"):
            r = c.post("/api/admin/assignments", headers={"Authorization": "Bearer adm-secret"},
                       data={"id": aid, "title": aid}, files={"file": ("p.expractice", _pkg(aid))})
            assert r.status_code == 200, r.text
        c.post("/api/lms/assignments/configure", headers=adm, json={"assignmentId": "chi-a1", "classId": a1["id"]})

        # 1. Đăng nhập chỉ bằng MSSV (không mã lớp); MSSV lạ bị từ chối với lý do rõ ràng
        ok = c.post("/api/lms/auth/login", json={"studentCode": "SV001"})
        assert ok.status_code == 200 and ok.json()["user"]["classCode"] == "A1"
        bad = c.post("/api/lms/auth/login", json={"studentCode": "KHONGCO"})
        assert bad.status_code == 403 and "MSSV" in bad.json()["detail"]
        # Mã lớp vẫn dùng được (tương thích), sai lớp thì từ chối
        assert c.post("/api/lms/auth/login", json={"studentCode": "SV001", "classCode": "A1"}).status_code == 200
        assert c.post("/api/lms/auth/login", json={"studentCode": "SV001", "classCode": "B1"}).status_code == 403

        # 2. Danh sách bài: cần phiên; phiên đăng nhập MSSV hoặc token dùng chung đều được
        assert c.get("/api/assignments?studentId=SV001").status_code == 401
        sess = {"Authorization": "Bearer " + ok.json()["token"]}
        titles = lambda r: sorted(a["id"] for a in r.json())
        assert titles(c.get("/api/assignments?studentId=SV001", headers=sess)) == ["chi-a1", "chung"]
        # 3. Học viên lớp khác không thấy bài của lớp A1; không đăng ký MSSV thì chỉ thấy bài chung
        sess_b = {"Authorization": "Bearer " + c.post("/api/lms/auth/login", json={"studentCode": "SV002"}).json()["token"]}
        assert titles(c.get("/api/assignments?studentId=SV002", headers=sess_b)) == ["chung"]
        assert titles(c.get("/api/assignments", headers=sess)) == ["chung"]
        # 4. Giáo viên/admin thấy tất cả để gán lớp
        assert titles(c.get("/api/assignments", headers=adm)) == ["chi-a1", "chung"]
        assert titles(c.get("/api/assignments", headers={"Authorization": "Bearer shared-tok"})) == ["chung"]
        # 5. Cổng học viên trên web cũng lọc theo lớp, không cần mã lớp
        ov = c.get("/api/lms/student/overview", params={"studentCode": "SV002"}).json()
        assert [a["id"] for a in ov["assignments"]] == ["chung"] and ov["class"]["code"] == "B1"
    finally:
        shutil.rmtree(w, ignore_errors=True)
