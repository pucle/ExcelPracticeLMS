"""Bridge to mospractice-cli (fallback excelpractice-cli) for cross-platform OOXML grading and package building."""
import json
import os
import shlex
import subprocess
from pathlib import Path
from typing import Any


def get_cli_cmd() -> list[str]:
    raw = (os.environ.get("MOSPRACTICE_CLI") or os.environ.get("EXPRACTICE_CLI") or "").strip()
    if not raw:
        return []
    return shlex.split(raw, posix=os.name != "nt")


def regrade_submission_detailed(zip_path: Path, exams_dir: Path) -> dict[str, Any]:
    """Run `excelpractice-cli grade` and return parsed JSON including per-task results."""
    cli = get_cli_cmd()
    if not cli:
        return {
            "verified": False,
            "regraded": None,
            "note": "Server chưa cấu hình EXPRACTICE_CLI: điểm chưa được chấm lại",
            "tasks": [],
        }
    r = subprocess.run(
        [*cli, "grade", "--submission", str(zip_path), "--exams", str(exams_dir), "--json"],
        capture_output=True,
        text=True,
        timeout=120,
    )
    try:
        data = json.loads(r.stdout.strip().splitlines()[-1])
    except Exception:
        return {
            "verified": False,
            "regraded": None,
            "note": "Chấm lại thất bại: " + (r.stderr or r.stdout)[-200:],
            "tasks": [],
        }
    if data.get("error"):
        return {"verified": False, "regraded": None, "note": data["error"], "tasks": []}
    note = "" if data.get("integrityOk") else "Toàn vẹn: " + str(data.get("integrity", ""))
    return {
        "verified": True,
        "regraded": data.get("regraded"),
        "note": note,
        "integrityOk": bool(data.get("integrityOk")),
        "projects": data.get("projects", []),
        "tasks": data.get("tasks", []),
    }


def grade_task_workbook(
    workbook_path: Path,
    task_spec: dict[str, Any] | None = None,
    exam_path: Path | None = None,
    project_id: str = "",
    task_id: str = "",
    tmp_dir: Path | None = None,
) -> dict[str, Any]:
    """Run `excelpractice-cli grade-task` against an Excel file for a single task."""
    cli = get_cli_cmd()
    if not cli:
        raise RuntimeError("Server chưa cấu hình EXPRACTICE_CLI")
    spec_file: Path | None = None
    try:
        cmd = [*cli, "grade-task", "--file", str(workbook_path), "--json"]
        if task_spec is not None:
            work = tmp_dir or workbook_path.parent
            spec_file = work / f"task_spec_{os.getpid()}.json"
            spec_file.write_text(json.dumps(task_spec, ensure_ascii=False), encoding="utf-8")
            cmd.extend(["--spec", str(spec_file)])
        elif exam_path is not None:
            cmd.extend(["--exam", str(exam_path), "--project", project_id, "--task", task_id])
        else:
            raise ValueError("Cần task_spec hoặc exam_path")
        r = subprocess.run(cmd, capture_output=True, text=True, timeout=60)
        if r.returncode != 0:
            raise RuntimeError((r.stderr or r.stdout or "grade-task failed").strip()[-300:])
        return json.loads(r.stdout.strip().splitlines()[-1])
    finally:
        if spec_file and spec_file.exists():
            try:
                spec_file.unlink()
            except Exception:
                pass


def build_workbook_from_spec(spec: dict[str, Any], out_path: Path) -> None:
    """Invoke `excelpractice-cli build-spec` to generate an .xlsx file from a WorkbookSpec dict."""
    cli = get_cli_cmd()
    if not cli:
        raise RuntimeError("Server chưa cấu hình EXPRACTICE_CLI")
    spec_file = out_path.with_suffix(".spec.json")
    try:
        spec_file.write_text(json.dumps(spec, ensure_ascii=False), encoding="utf-8")
        r = subprocess.run([*cli, "build-spec", "--spec", str(spec_file), "--out", str(out_path)], capture_output=True, text=True, timeout=60)
        if r.returncode != 0:
            raise RuntimeError((r.stderr or r.stdout or "build-spec failed").strip()[-300:])
    finally:
        if spec_file.exists():
            try:
                spec_file.unlink()
            except Exception:
                pass
