"""Lỗi 500 chưa bắt vẫn phải kèm header CORS (nếu không trình duyệt chỉ báo "Failed to fetch"); CORS_ORIGINS chịu được dấu "/" cuối."""
import os
import shutil
import sys
import tempfile
from pathlib import Path

SERVER_DIR = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SERVER_DIR))


def test_unhandled_error_keeps_cors_headers_and_origin_slash_is_ignored():
    w = Path(tempfile.mkdtemp(prefix="ep_cors_"))
    try:
        os.environ.update(
            LMS_DATA=str(w / "data"), DATABASE_URL="", STORAGE_BACKEND="local", ADMIN_TOKEN="a",
            JWT_SECRET="test-jwt-secret-key-32-chars-minimum", BOOTSTRAP_ADMIN_USER="admin", BOOTSTRAP_ADMIN_PASS="pass1234",
            CORS_ORIGINS="https://app.example.com/ , http://localhost:5173",
        )
        import importlib
        import db as db_mod
        db_mod.reset_db_cache()
        import server
        server = importlib.reload(server)
        from fastapi.testclient import TestClient

        @server.app.get("/__boom")
        def boom():
            raise RuntimeError("lỗi giả lập")

        c = TestClient(server.app, raise_server_exceptions=False)
        r = c.get("/__boom", headers={"Origin": "https://app.example.com"})
        assert r.status_code == 500
        assert r.headers.get("access-control-allow-origin") == "https://app.example.com"
        assert "Lỗi máy chủ" in r.json()["detail"]
        # Nguồn lạ không được cấp header
        r2 = c.get("/__boom", headers={"Origin": "https://evil.example.org"})
        assert r2.status_code == 500 and "access-control-allow-origin" not in r2.headers
        # Dấu "/" cuối trong CORS_ORIGINS không làm hỏng preflight
        pre = c.options("/healthz", headers={"Origin": "https://app.example.com", "Access-Control-Request-Method": "GET"})
        assert pre.headers.get("access-control-allow-origin") == "https://app.example.com"
    finally:
        shutil.rmtree(w, ignore_errors=True)
