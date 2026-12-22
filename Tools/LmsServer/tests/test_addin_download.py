"""Phát gói cài add-in từ LMS: gói gốc tải lên một lần, mỗi lần học viên tải thì máy chủ tự gắn địa chỉ ĐÚNG của mình."""
import io
import os
import shutil
import sys
import tempfile
import zipfile
from pathlib import Path

SERVER_DIR = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SERVER_DIR))


def _base_zip(backslash=False, with_old_url=False) -> bytes:
    sep = "\\" if backslash else "/"
    b = io.BytesIO()
    with zipfile.ZipFile(b, "w", zipfile.ZIP_DEFLATED) as z:
        z.writestr("Install.cmd", "@echo off\r\n")
        z.writestr("Install-ExcelPractice.ps1", "# installer\r\n")
        z.writestr("version.txt", "2026.12.13.0900+abc1234")
        z.writestr(f"app{sep}ExcelPractice.xll", b"MZ-fake-xll")
        z.writestr(f"app{sep}launcher.ps1", "# launcher")
        if with_old_url:
            z.writestr("lms-server.txt", "http://localhost:8000")
            z.writestr(f"app{sep}lms-server.txt", "http://localhost:8000")
    return b.getvalue()


def test_upload_personalize_and_download():
    w = Path(tempfile.mkdtemp(prefix="ep_addin_"))
    try:
        os.environ.update(
            LMS_DATA=str(w / "data"), DATABASE_URL="", STORAGE_BACKEND="local", ADMIN_TOKEN="a",
            JWT_SECRET="test-jwt-secret-key-32-chars-minimum", BOOTSTRAP_ADMIN_USER="admin", BOOTSTRAP_ADMIN_PASS="pass1234",
        )
        os.environ.pop("PUBLIC_API_URL", None)
        os.environ.pop("ADDIN_GITHUB_REPO", None)
        import db as db_mod
        db_mod.reset_db_cache()
        import server
        import addin_routes
        addin_routes._state["personalized"].clear()
        server._v2_db = server.init_runtime()
        from fastapi.testclient import TestClient

        c = TestClient(server.app)
        # Chưa có gói: báo rõ, không lỗi 500
        assert c.get("/api/addin/info").json()["available"] is False
        assert c.get("/api/addin/download").status_code == 503

        adm = {"Authorization": "Bearer " + c.post("/api/lms/auth/login", json={"username": "admin", "password": "pass1234"}).json()["token"]}
        # Chỉ giáo viên/admin được tải lên
        assert c.post("/api/addin/upload", files={"file": ("x.zip", _base_zip())}).status_code in (401, 403)
        # File sai bị từ chối với lý do rõ ràng
        assert c.post("/api/addin/upload", headers=adm, files={"file": ("x.zip", b"khong phai zip")}).status_code == 400
        bad = io.BytesIO()
        with zipfile.ZipFile(bad, "w") as z:
            z.writestr("readme.txt", "x")
        r = c.post("/api/addin/upload", headers=adm, files={"file": ("x.zip", bad.getvalue())})
        assert r.status_code == 400 and "Install.cmd" in r.json()["detail"]

        # Tải gói gốc (kiểu đường dẫn Windows PowerShell 5.1 dùng "\"), có sẵn địa chỉ cũ sai bên trong
        up = c.post("/api/addin/upload", headers=adm, files={"file": ("base.zip", _base_zip(backslash=True, with_old_url=True))})
        assert up.status_code == 200 and up.json()["version"] == "2026.12.13.0900+abc1234"

        # Học viên tải qua địa chỉ Render (có X-Forwarded-*): gói tự mang địa chỉ đó
        hdr = {"host": "excelpractice-lms-api.onrender.com", "x-forwarded-proto": "https"}
        info = c.get("/api/addin/info", headers=hdr).json()
        assert info["available"] and "serverUrl" not in info
        d = c.get("/api/addin/download", headers=hdr)
        assert d.status_code == 200 and d.headers["content-type"] == "application/zip"
        assert "MosPractice-Student.zip" in d.headers.get("content-disposition", "")
        assert d.headers["x-content-sha256"] == info["sha256"]       # hash hiển thị trên web khớp file thật
        z = zipfile.ZipFile(io.BytesIO(d.content))
        names = z.namelist()
        assert z.read("lms-server.txt").decode().strip() == "https://excelpractice-lms-api.onrender.com"
        app_srv = "app\\lms-server.txt" if "app\\lms-server.txt" in names else "app/lms-server.txt"
        assert z.read(app_srv).decode().strip() == "https://excelpractice-lms-api.onrender.com"
        assert "http://localhost:8000" not in "".join(z.read(n).decode("utf-8", "ignore") for n in names if n.endswith("lms-server.txt"))
        assert names.count("lms-server.txt") == 1 and names.count(app_srv) == 1      # không bị trùng với bản cũ
        assert "Install.cmd" in names and any(n.endswith("ExcelPractice.xll") for n in names)
        assert b"excelpractice-lms-api.onrender.com" in z.read("THONG-TIN-GOI-CAI.txt")

        # PUBLIC_API_URL (nếu đặt) thắng
        os.environ["PUBLIC_API_URL"] = "https://lms.truong.edu.vn/"
        z2 = zipfile.ZipFile(io.BytesIO(c.get("/api/addin/download", headers=hdr).content))
        assert z2.read("lms-server.txt").decode().strip() == "https://lms.truong.edu.vn"
        os.environ.pop("PUBLIC_API_URL")

        # Gói gốc kiểu "/" cũng chạy
        c.post("/api/addin/upload", headers=adm, files={"file": ("base.zip", _base_zip())})
        z3 = zipfile.ZipFile(io.BytesIO(c.get("/api/addin/download", headers=hdr).content))
        assert "app/lms-server.txt" in z3.namelist()

        # Đồng bộ GitHub chưa cấu hình: nói rõ
        assert c.post("/api/addin/sync-github", headers=adm).status_code == 400
    finally:
        shutil.rmtree(w, ignore_errors=True)


def test_github_release_sync_with_mocked_github():
    import httpx

    w = Path(tempfile.mkdtemp(prefix="ep_addin_gh_"))
    try:
        os.environ.update(LMS_DATA=str(w / "data"), STORAGE_BACKEND="local", ADDIN_GITHUB_REPO="pucle/ExcelPracticeLMS")
        os.environ.pop("GITHUB_TOKEN", None)
        import addin_routes
        addin_routes._state["personalized"].clear()
        calls = {"api": 0, "dl": 0}
        state = {"updated": "2026-12-13T01:00:00Z", "release_ok": True}

        def handler(request: httpx.Request) -> httpx.Response:
            if request.url.path.endswith("/releases/tags/addin-latest"):
                calls["api"] += 1
                if not state["release_ok"]:
                    return httpx.Response(404, json={"message": "Not Found"})
                return httpx.Response(200, json={"assets": [{"id": 7, "name": "ExcelPractice-Student-base.zip", "url": "https://api.github.com/repos/x/assets/7", "updated_at": state["updated"]}]})
            if request.url.path.endswith("/assets/7"):
                calls["dl"] += 1
                assert request.headers["accept"] == "application/octet-stream"
                return httpx.Response(200, content=_base_zip())
            return httpx.Response(500)

        real_client = httpx.Client
        addin_routes.httpx.Client = lambda **kw: real_client(transport=httpx.MockTransport(handler), **kw)
        try:
            meta = addin_routes.sync_from_github(force=True)
            assert meta["source"] == "github" and meta["repo"] == "pucle/ExcelPracticeLMS" and calls == {"api": 1, "dl": 1}
            assert addin_routes.sync_from_github() is None and calls == {"api": 2, "dl": 1}      # chưa có bản mới: không tải lại
            state["updated"] = "2026-12-13T02:00:00Z"
            assert addin_routes.sync_from_github() is not None and calls["dl"] == 2                # có bản mới: tải lại
            state["release_ok"] = False
            try:
                addin_routes.sync_from_github(force=True)
                assert False, "phải báo lỗi"
            except RuntimeError as ex:
                assert "404" in str(ex) and "GITHUB_TOKEN" in str(ex)
        finally:
            addin_routes.httpx.Client = real_client
            os.environ.pop("ADDIN_GITHUB_REPO", None)
    finally:
        shutil.rmtree(w, ignore_errors=True)
