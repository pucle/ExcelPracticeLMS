"""Kiểm thử đầu-cuối LMS tham chiếu với công cụ dòng lệnh thật (không cần Excel/LibreOffice).
   set EXPRACTICE_CLI=dotnet <đường dẫn>\\excelpractice-cli.dll   rồi   python test_server.py"""
import json, os, shlex, subprocess, sys, tempfile, shutil
from pathlib import Path
CLI = shlex.split(os.environ["EXPRACTICE_CLI"], posix=os.name != "nt")
ROOT = Path(__file__).resolve().parents[2]; EX = ROOT / "AddIn" / "Exams"
W = Path(tempfile.mkdtemp()); os.environ.update(LMS_DATA=str(W / "data"), ADMIN_TOKEN="adm", STUDENT_TOKENS="stu")
def cli(*a): r = subprocess.run([*CLI, *a], capture_output=True, text=True); assert r.returncode == 0, (a, r.stdout, r.stderr); return r.stdout
cli("keygen", "--out", str(W / "keys")); exam = EX / "buoi1-nhap-lieu-mini.json"
cli("pack", "--exam", str(exam), "--out", str(W / "a.expractice"), "--assignment", "b1", "--submit-url", "/api/submissions", "--key", str(W / "keys" / "private.pem"))
key = json.loads((EX / "answers" / "buoi1-nhap-lieu-mini.answer.json").read_text(encoding="utf-8"))
(W / "ans.json").write_text(json.dumps(key["projects"]["p1"])); cli("build-spec", "--spec", str(W / "ans.json"), "--out", str(W / "ans.xlsx"))
start = json.loads(exam.read_text(encoding="utf-8"))["projects"][0]["workbook"]; (W / "st.json").write_text(json.dumps(start)); cli("build-spec", "--spec", str(W / "st.json"), "--out", str(W / "st.xlsx"))
os.makedirs(W / "subs")
cli("make-submission", "--exam", str(exam), "--output", f"p1={W / 'ans.xlsx'}", "--student-id", "S1", "--student-name", "An", "--out", str(W / "subs" / "a.zip"))
cli("make-submission", "--exam", str(exam), "--output", f"p1={W / 'st.xlsx'}", "--student-id", "S2", "--student-name", "Binh", "--out", str(W / "subs" / "b.zip"))
sys.path.insert(0, str(Path(__file__).parent)); from fastapi.testclient import TestClient; import server
c = TestClient(server.app); adm = {"Authorization": "Bearer adm"}; stu = {"Authorization": "Bearer stu"}
assert c.post("/api/admin/assignments", headers=adm, data={"id": "b1", "title": "B1"}, files={"file": open(W / "a.expractice", "rb")}).json()["signed"]
assert c.get("/api/assignments").status_code == 401
ra = c.post("/api/submissions", headers=stu, data={"assignmentId": "b1", "studentId": "S1", "studentName": "An", "score": 1000}, files={"file": open(W / "subs" / "a.zip", "rb")}).json()
rb = c.post("/api/submissions", headers=stu, data={"assignmentId": "b1", "studentId": "S2", "studentName": "Binh", "score": 1000}, files={"file": open(W / "subs" / "b.zip", "rb")}).json()
print("An (làm đúng):", ra["score"], "| Binh (khai 1000 nhưng chưa làm):", rb["score"])
assert ra["score"] == 1000 and rb["score"] < 1000, "chấm lại trên server phải phát hiện khai gian"
print("Bảng xếp hạng:", c.get("/api/leaderboard/b1", headers=stu).json()); shutil.rmtree(W, ignore_errors=True); print("OK")
