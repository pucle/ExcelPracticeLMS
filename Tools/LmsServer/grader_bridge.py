"""Bridge to mospractice-cli (fallback excelpractice-cli) for cross-platform OOXML grading and package building.

Render Free safety controls:
- Bounded concurrency semaphore (GRADER_MAX_CONCURRENCY, default 2) prevents simultaneous .NET processes from OOM-killing 512MB containers.
- DOTNET_GCHeapHardLimit (128MB) caps each .NET CLI subprocess heap.
- Unique UUID temp filenames eliminate concurrent thread collisions.
"""
import json
import logging
import os
import shlex
import subprocess
import threading
import time
import uuid
from pathlib import Path
from typing import Any

log = logging.getLogger("mospractice.grader")

_MAX_CONC = max(1, int(os.environ.get("GRADER_MAX_CONCURRENCY", "2")))
_QUEUE_TIMEOUT = max(5.0, float(os.environ.get("GRADER_QUEUE_TIMEOUT_SEC", "30")))
_GRADER_SEM = threading.BoundedSemaphore(_MAX_CONC)


def _cli_env() -> dict[str, str]:
    env = os.environ.copy()
    # Cap .NET GC heap at 128 MiB per CLI invocation for Render Free 512 MiB safety
    env.setdefault("DOTNET_GCHeapHardLimit", "0x8000000")
    env.setdefault("DOTNET_EnableDiagnostics", "0")
    return env


def get_cli_cmd() -> list[str]:
    raw = (os.environ.get("MOSPRACTICE_CLI") or os.environ.get("EXPRACTICE_CLI") or "").strip()
    if not raw:
        return []
    return shlex.split(raw, posix=os.name != "nt")


def regrade_submission_detailed(zip_path: Path, exams_dir: Path) -> dict[str, Any]:
    """Run `mospractice-cli grade` with bounded concurrency and return parsed JSON."""
    cli = get_cli_cmd()
    if not cli:
        return {
            "verified": False,
            "regraded": None,
            "note": "Server chưa cấu hình MOSPRACTICE_CLI: điểm chưa được chấm lại",
            "tasks": [],
        }
    acquired = _GRADER_SEM.acquire(timeout=_QUEUE_TIMEOUT)
    if not acquired:
        return {
            "verified": False,
            "regraded": None,
            "note": "Hệ thống chấm đang bận, bài đã được lưu để chấm lại sau.",
            "tasks": [],
        }
    t0 = time.perf_counter()
    try:
        r = subprocess.run(
            [*cli, "grade", "--submission", str(zip_path), "--exams", str(exams_dir), "--json"],
            capture_output=True,
            text=True,
            timeout=90,
            env=_cli_env(),
        )
    except subprocess.TimeoutExpired:
        return {"verified": False, "regraded": None, "note": "Quá thời gian chấm bài (timeout).", "tasks": []}
    finally:
        _GRADER_SEM.release()
        dur_ms = round((time.perf_counter() - t0) * 1000.0, 1)
        log.info("grade_submission duration_ms=%.1f", dur_ms)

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
    """Run `mospractice-cli grade-task` against an Office file for a single task."""
    cli = get_cli_cmd()
    if not cli:
        raise RuntimeError("Server chưa cấu hình MOSPRACTICE_CLI")
    if not _GRADER_SEM.acquire(timeout=_QUEUE_TIMEOUT):
        raise RuntimeError("Hệ thống chấm đang bận, vui lòng thử lại sau giây lát.")
    spec_file: Path | None = None
    try:
        cmd = [*cli, "grade-task", "--file", str(workbook_path), "--json"]
        if task_spec is not None:
            work = tmp_dir or workbook_path.parent
            spec_file = work / f"task_spec_{uuid.uuid4().hex[:12]}.json"
            spec_file.write_text(json.dumps(task_spec, ensure_ascii=False), encoding="utf-8")
            cmd.extend(["--spec", str(spec_file)])
        elif exam_path is not None:
            cmd.extend(["--exam", str(exam_path), "--project", project_id, "--task", task_id])
        else:
            raise ValueError("Cần task_spec hoặc exam_path")
        r = subprocess.run(cmd, capture_output=True, text=True, timeout=60, env=_cli_env())
        if r.returncode != 0:
            raise RuntimeError((r.stderr or r.stdout or "grade-task failed").strip()[-300:])
        return json.loads(r.stdout.strip().splitlines()[-1])
    finally:
        _GRADER_SEM.release()
        if spec_file and spec_file.exists():
            try:
                spec_file.unlink()
            except Exception:
                pass


def build_workbook_from_spec(spec: dict[str, Any], out_path: Path) -> None:
    """Invoke `mospractice-cli build-spec` to generate an .xlsx file from a WorkbookSpec dict."""
    cli = get_cli_cmd()
    if not cli:
        raise RuntimeError("Server chưa cấu hình MOSPRACTICE_CLI")
    if not _GRADER_SEM.acquire(timeout=_QUEUE_TIMEOUT):
        raise RuntimeError("Hệ thống đang bận, vui lòng thử lại sau giây lát.")
    spec_file = out_path.with_suffix(f".{uuid.uuid4().hex[:8]}.spec.json")
    try:
        spec_file.write_text(json.dumps(spec, ensure_ascii=False), encoding="utf-8")
        r = subprocess.run([*cli, "build-spec", "--spec", str(spec_file), "--out", str(out_path)], capture_output=True, text=True, timeout=60, env=_cli_env())
        if r.returncode != 0:
            raise RuntimeError((r.stderr or r.stdout or "build-spec failed").strip()[-300:])
    finally:
        _GRADER_SEM.release()
        if spec_file.exists():
            try:
                spec_file.unlink()
            except Exception:
                pass
