"""Migrate existing legacy Exam JSON files to include structured MOS objectiveSpec
while preserving legacy string `objective` for 100% backward compatibility.

Usage:
    python Tools/LmsServer/scripts/migrate_exam_objectives.py --dir AddIn/Exams [--dry-run]
"""
from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

from mos_objectives import normalize_objective  # noqa: E402


def migrate_exam_file(path: Path, dry_run: bool = False) -> tuple[int, int]:
    """Returns (tasks_total, tasks_updated)."""
    raw = json.loads(path.read_text(encoding="utf-8-sig"))
    if not isinstance(raw, dict) or not isinstance(raw.get("projects"), list):
        return 0, 0
    app = str(raw.get("app") or "excel").lower()
    changed = False
    if "app" not in raw:
        raw["app"] = app
        changed = True
    if "passingScore" not in raw:
        raw["passingScore"] = 700
        changed = True

    total = 0
    updated = 0
    for proj in raw.get("projects", []):
        for task in proj.get("tasks", []):
            total += 1
            if not task.get("objectiveSpec"):
                raw_obj = task.get("objective") or task.get("text") or ""
                norm = normalize_objective(raw_obj, app)
                if norm.get("objectiveId"):
                    task["objectiveSpec"] = norm
                    updated += 1
                    changed = True

    if changed and not dry_run:
        path.write_text(json.dumps(raw, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    return total, updated


def main() -> int:
    ap = argparse.ArgumentParser(description="Annotate legacy Exam JSONs with standardized MOS objectiveSpec.")
    ap.add_argument("--dir", required=True, help="Directory containing *.json exam files")
    ap.add_argument("--dry-run", action="store_true", help="Preview changes without modifying files")
    args = ap.parse_args()

    target_dir = Path(args.dir)
    if not target_dir.exists():
        print(f"Directory not found: {target_dir}", file=sys.stderr)
        return 1

    files = sorted(p for p in target_dir.glob("*.json") if not p.name.endswith(".answer.json"))
    tot_files = 0
    tot_tasks = 0
    tot_updated = 0
    for f in files:
        t, u = migrate_exam_file(f, dry_run=args.dry_run)
        if t > 0:
            tot_files += 1
            tot_tasks += t
            tot_updated += u
            print(f"{'[DRY] ' if args.dry_run else ''}{f.name}: {u}/{t} tasks annotated")
    print(f"Done: {tot_files} exams, {tot_updated}/{tot_tasks} tasks updated.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
