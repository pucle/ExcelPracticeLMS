"""Vấn đề 12: Bổ sung đầy đủ i18n.en cho cả 6 đề mẫu (MO-110, MO-210, MO-310):
- exam.i18n.en.title
- project.i18n.en.title & project.i18n.en.overview
- task.i18n.en.text & task.i18n.en.hints
- Đánh dấu trung thực i18n.en.reviewStatus = "auto-draft-needs-human-review"
"""
from __future__ import annotations

import json
import re
from pathlib import Path

SAMPLES_DIR = Path("AddIn/Exams/Samples")

EXAM_TITLES_EN = {
    "mo110-sample-1": "MOS Word MO-110 Practice Exam — Sample 1",
    "mo110-sample-2": "MOS Word MO-110 Practice Exam — Sample 2",
    "mo210-sample-1": "MOS Excel MO-210 Practice Exam — Sample 1",
    "mo210-sample-2": "MOS Excel MO-210 Practice Exam — Sample 2",
    "mo310-sample-1": "MOS PowerPoint MO-310 Practice Exam — Sample 1",
    "mo310-sample-2": "MOS PowerPoint MO-310 Practice Exam — Sample 2",
}


def translate_task_text(app: str, task: dict) -> tuple[str, list[str]]:
    checks = task.get("checks") or []
    parts: list[str] = []
    hints_en: list[str] = []

    for ch in checks:
        ctype = (ch.get("type") or "").strip()
        prop = (ch.get("property") or "").strip()
        exp = str(ch.get("expected") or ch.get("value") or "").strip()
        sheet = ch.get("sheet") or ""
        cell = ch.get("cell") or ""
        rng = ch.get("range") or ""
        target = ch.get("target") or ""

        if ctype == "formulaUses":
            parts.append(f"On worksheet '{sheet}', enter a formula in cell {cell} using the {exp} function.")
            hints_en.append(f"Select {sheet}!{cell} and write a formula using {exp}(...).")
        elif ctype == "cellValue":
            if not any(f"in cell {cell}" in p for p in parts):
                parts.append(f"Ensure the evaluated value of cell {cell} on worksheet '{sheet}' equals {exp}.")
                hints_en.append(f"Verify the result of {sheet}!{cell} is {exp}.")
        elif ctype == "mergedRange":
            parts.append(f"On worksheet '{sheet}', merge the cell range {rng} (Merge & Center).")
            hints_en.append(f"Select {sheet}!{rng} -> Home > Alignment > Merge & Center.")
        elif ctype == "fontBold":
            parts.append(f"On worksheet '{sheet}', apply Bold formatting to {cell or rng}.")
            hints_en.append(f"Select {sheet}!{cell or rng} and press Ctrl+B.")
        elif ctype == "freezeRows":
            parts.append(f"On worksheet '{sheet}', freeze the top {exp} row(s) so headers stay visible while scrolling.")
            hints_en.append(f"View > Window > Freeze Panes (freeze top {exp} row(s)).")
        elif ctype == "tableExists":
            name_note = f" named '{target or exp}'" if (target or exp) else ""
            parts.append(f"On worksheet '{sheet}', convert the data range into an Excel Table{name_note}.")
            hints_en.append("Insert > Table (Ctrl+T), then rename it in Table Design.")
        elif ctype == "wordParagraphStyle":
            parts.append(f"Apply the built-in '{exp}' paragraph style to the designated heading paragraph.")
            hints_en.append(f"Home > Styles > {exp}.")
        elif ctype == "wordPageSetup":
            parts.append(f"Change the document page orientation to {exp.capitalize()}.")
            hints_en.append(f"Layout > Page Setup > Orientation > {exp.capitalize()}.")
        elif ctype == "wordTableExists":
            if prop == "minRows":
                parts.append(f"Insert a Word table with at least {exp} rows.")
                hints_en.append(f"Insert > Table > Insert Table (at least {exp} rows).")
            elif prop == "minCols":
                parts.append(f"Ensure the Word table has at least {exp} columns.")
        elif ctype == "wordTocExists":
            parts.append("Insert an automatic Table of Contents into the document.")
            hints_en.append("References > Table of Contents > Automatic Table 1.")
        elif ctype == "wordTrackChanges":
            parts.append("Turn on Track Changes for the document.")
            hints_en.append("Review > Tracking > Track Changes (Ctrl+Shift+E).")
        elif ctype == "wordDocumentProperty":
            parts.append(f"Set the document '{prop}' property to '{exp}'.")
            hints_en.append(f"File > Info > Properties > {prop.capitalize()} = '{exp}'.")
        elif ctype == "pptSlideSize":
            parts.append(f"Change the presentation slide size to {exp} (Widescreen 16:9).")
            hints_en.append(f"Design > Customize > Slide Size > {exp}.")
        elif ctype == "pptSlideCount":
            parts.append(f"Add slides so the presentation contains at least {exp} slides.")
            hints_en.append("Home > New Slide (Ctrl+M).")
        elif ctype == "pptSlideText":
            parts.append(f"Add the text '{exp}' to the requested slide.")
            hints_en.append(f"Enter '{exp}' inside the slide placeholder.")
        elif ctype == "pptSlideHidden":
            parts.append("Hide the specified slide during Slide Show.")
            hints_en.append("Right-click the slide thumbnail > Hide Slide.")
        elif ctype == "pptTransition":
            parts.append(f"Apply the '{exp.capitalize()}' transition effect to the slide.")
            hints_en.append(f"Transitions > {exp.capitalize()}.")
        elif ctype == "pptAnimation":
            parts.append("Apply an entrance animation effect to an object on the slide.")
            hints_en.append("Select the object > Animations > choose an Entrance effect.")
        elif ctype == "pptNotesContains":
            parts.append(f"Add speaker notes containing '{exp}' to the slide.")
            hints_en.append(f"Open Notes pane at the bottom and type '{exp}'.")

    text_en = " ".join(parts).strip()
    if not text_en:
        text_en = f"Complete this {app.title()} task according to the project instructions."
    return text_en, hints_en


def main() -> None:
    files = sorted(SAMPLES_DIR.glob("mo*-sample-*.json"))
    stats = {"exams": 0, "projects": 0, "tasks": 0, "checks": 0}
    for jf in files:
        data = json.loads(jf.read_text(encoding="utf-8"))
        app = data.get("app", "excel")
        stem = jf.stem
        exam_en = data.setdefault("i18n", {}).setdefault("en", {})
        exam_en["title"] = EXAM_TITLES_EN.get(stem, f"MOS {app.title()} Practice Exam — {stem}")
        exam_en["reviewStatus"] = "auto-draft-needs-human-review"
        stats["exams"] += 1

        for idx, proj in enumerate(data.get("projects", []), 1):
            p_en = proj.setdefault("i18n", {}).setdefault("en", {})
            p_en["title"] = f"Project {idx}: {app.title()} Practical Tasks"
            p_en["overview"] = f"Complete all tasks in Project {idx} directly inside Microsoft {app.title()}. You can check each task immediately without pressing Ctrl+S."
            stats["projects"] += 1

            for task in proj.get("tasks", []):
                t_en = task.setdefault("i18n", {}).setdefault("en", {})
                text_en, hints_en = translate_task_text(app, task)
                t_en["text"] = text_en
                if hints_en:
                    t_en["hints"] = hints_en
                stats["tasks"] += 1
                stats["checks"] += len(task.get("checks") or [])

        jf.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    print("I18N_EN_ENRICHED:", stats)


if __name__ == "__main__":
    main()
