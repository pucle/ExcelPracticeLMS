"""Xuất 6 gói + my-items.json từ máy chủ thật (in-process TestClient) rồi chạy kiểm thử phía app C# trên các tệp đó."""
from __future__ import annotations

import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

os.environ["DATABASE_URL"] = ""
tmp = tempfile.mkdtemp(prefix="mos_e2e_open_")
os.environ["LMS_DATA"] = tmp
os.environ["LMS_DB"] = str(Path(tmp) / "lms.db")
sys.path.insert(0, str(Path(__file__).resolve().parent))

from fastapi.testclient import TestClient  # noqa: E402

import server  # noqa: E402
from auth import issue_token  # noqa: E402
from db import get_db  # noqa: E402


def main() -> int:
    exe = sys.argv[1]
    out_dir = sys.argv[2] if len(sys.argv) > 2 else ""
    c = TestClient(server.app)
    db = get_db(Path(tmp))
    db.execute("INSERT OR REPLACE INTO users (id, username, password_hash, display_name, role, created_at) VALUES ('stu_e2e', 'SV777', 'x', 'Le Dinh Phuc', 'student', '2026-01-01T00:00:00Z')")
    token = issue_token({"sub": "stu_e2e", "role": "student", "displayName": "Le Dinh Phuc", "studentCode": "SV777"}, ttl_seconds=3600)
    h = {"Authorization": f"Bearer {token}"}
    for app in ("excel", "word", "powerpoint"):
        obj = db.fetchone("SELECT id FROM mos_objectives WHERE app = ? ORDER BY domain_code, objective_code LIMIT 1", (app,))["id"]
        for body in ({"app": app, "mode": "training", "objectiveId": obj}, {"app": app, "mode": "training"}):
            assert c.post("/api/student/analytics/study-guide/start", json=body, headers=h).status_code == 200

    export = Path(tempfile.mkdtemp(prefix="mos_export_"))
    mi = c.get("/api/desktop/my-items", headers=h)
    assert mi.status_code == 200, mi.text
    data = mi.json()
    (export / "my-items.json").write_text(json.dumps(data, ensure_ascii=False), encoding="utf-8")
    for it in data["savedTests"]:
        pk = c.get(it["packageUrl"], headers=h)
        assert pk.status_code == 200, (it["id"], pk.status_code)
        (export / f"{it['id']}.mospractice").write_bytes(pk.content)

    cmd = [exe, "--self-test-open", str(export)] + ([out_dir] if out_dir else [])
    p = subprocess.run(cmd, capture_output=True, text=True, timeout=120, encoding="utf-8", errors="replace")
    print(p.stdout)
    if p.stderr.strip():
        print(p.stderr)
    return p.returncode


if __name__ == "__main__":
    sys.exit(main())
