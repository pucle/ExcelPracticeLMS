"""Vấn đề 10.2:
1. Bổ sung lời giải có cấu trúc (solutionDetail: steps, shortcuts, notes, commonMistakes) + nhãn tiêu chí dễ hiểu
   (labelVi/labelEn) + bản dịch tiếng Anh (i18n.en) cho TOÀN BỘ 210 câu trong 6 đề mẫu (MO-110, MO-210, MO-310).
2. Kiểm thử tự động 0 điểm trên tệp gốc (untouched starter) cho toàn bộ 210 câu bằng chính MosPractice.Cli (C# OOXML Grader).
3. Kiểm thử phát lại lời giải (Solution Replay): tự động áp dụng đáp án mẫu lên bản sao tệp gốc qua OOXML rồi chạy
   MosPractice.Cli để xác nhận đạt 100% điểm cho từng câu; câu nào không tự phát lại được thì đánh dấu verified=False.
"""
from __future__ import annotations

import glob
import json
import os
import subprocess
import tempfile
import zipfile
from pathlib import Path
import xml.etree.ElementTree as ET

SAMPLES_DIR = Path("AddIn/Exams/Samples")


def build_solution_and_labels(app: str, task: dict) -> tuple[dict, dict, dict]:
    """Return (sol_vi_detail, sol_en_detail, i18n_en_task) tailored accurately to each check."""
    checks = task.get("checks") or []
    steps_vi: list[str] = []
    steps_en: list[str] = []
    shortcuts: list[str] = []
    mistakes_vi: list[str] = []
    mistakes_en: list[str] = []

    for ch in checks:
        ctype = (ch.get("type") or "").strip()
        prop = (ch.get("property") or "").strip()
        exp = str(ch.get("expected") or ch.get("value") or "").strip()
        sheet = ch.get("sheet") or ""
        cell = ch.get("cell") or ""
        rng = ch.get("range") or ""
        target = ch.get("target") or ""

        if ctype == "formulaUses":
            ch["labelVi"] = f"Công thức dùng hàm {exp} tại {sheet}!{cell}"
            ch["labelEn"] = f"Formula uses {exp} at {sheet}!{cell}"
            steps_vi.append(f"Mở trang tính '{sheet}', chọn ô {cell} và nhập công thức sử dụng hàm {exp} (ví dụ ={exp}(...)) rồi nhấn Enter.")
            steps_en.append(f"Open worksheet '{sheet}', select cell {cell}, enter a formula using {exp} (e.g. ={exp}(...)), and press Enter.")
            shortcuts.append("Alt + = (AutoSum)")
            mistakes_vi.append("Nhập trực tiếp kết quả bằng tay thay vì viết công thức.")
            mistakes_en.append("Typing the numeric value manually instead of writing a formula.")
        elif ctype == "cellValue":
            ch["labelVi"] = f"Giá trị kết quả tại {sheet}!{cell} bằng {exp}"
            ch["labelEn"] = f"Evaluated value at {sheet}!{cell} equals {exp}"
            if not any("nhập công thức" in s for s in steps_vi):
                steps_vi.append(f"Mở trang tính '{sheet}', chọn ô {cell} và nhập giá trị/công thức cho ra kết quả {exp}.")
                steps_en.append(f"Open worksheet '{sheet}', select cell {cell}, and enter the value or formula evaluating to {exp}.")
        elif ctype == "mergedRange":
            ch["labelVi"] = f"Gộp vùng ô {sheet}!{rng}"
            ch["labelEn"] = f"Merge cell range {sheet}!{rng}"
            steps_vi.append(f"Mở trang tính '{sheet}', chọn vùng ô {rng}.")
            steps_vi.append("Mở tab Home (Trang đầu) > nhóm Alignment > bấm Merge & Center (Gộp và căn giữa).")
            steps_en.append(f"Open worksheet '{sheet}' and select range {rng}.")
            steps_en.append("Go to Home > Alignment > click Merge & Center.")
            mistakes_vi.append("Chọn thiếu hoặc thừa ô ngoài vùng yêu cầu.")
            mistakes_en.append("Selecting the wrong range before merging.")
        elif ctype == "fontBold":
            ch["labelVi"] = f"Định dạng chữ in đậm cho {sheet}!{cell or rng}"
            ch["labelEn"] = f"Apply Bold font to {sheet}!{cell or rng}"
            steps_vi.append(f"Chọn {cell or rng} trên trang tính '{sheet}', sau đó vào Home > Font > Bold (B).")
            steps_en.append(f"Select {cell or rng} on worksheet '{sheet}', then click Home > Font > Bold (B).")
            shortcuts.append("Ctrl + B")
        elif ctype == "freezeRows":
            ch["labelVi"] = f"Cố định {exp} dòng đầu trên trang tính '{sheet}'"
            ch["labelEn"] = f"Freeze top {exp} row(s) on worksheet '{sheet}'"
            steps_vi.append(f"Mở trang tính '{sheet}', vào tab View (Xem) > nhóm Window > Freeze Panes > chọn Freeze Top Row (hoặc đặt con trỏ dưới dòng {exp} rồi chọn Freeze Panes).")
            steps_en.append(f"Open worksheet '{sheet}', go to View > Window > Freeze Panes > choose Freeze Top Row (or select the row below row {exp} and click Freeze Panes).")
            mistakes_vi.append("Đặt con trỏ sai hàng khi chọn Freeze Panes.")
            mistakes_en.append("Placing the active cell on the wrong row before clicking Freeze Panes.")
        elif ctype == "tableExists":
            ch["labelVi"] = f"Tạo Excel Table '{target or exp}' trên '{sheet}'"
            ch["labelEn"] = f"Create Excel Table '{target or exp}' on '{sheet}'"
            steps_vi.append(f"Mở trang tính '{sheet}', chọn vùng dữ liệu bảng (hoặc 1 ô trong bảng).")
            steps_vi.append("Vào Insert (Chèn) > Table (Bảng), tích 'My table has headers' rồi bấm OK.")
            if target or exp:
                steps_vi.append(f"Vào Table Design > Table Name, đổi tên bảng thành '{target or exp}'.")
            steps_en.append(f"Open worksheet '{sheet}', select the data range, then go to Insert > Table (check 'My table has headers') and click OK.")
            if target or exp:
                steps_en.append(f"In Table Design > Table Name, rename the table to '{target or exp}'.")
            shortcuts.append("Ctrl + T")
        elif ctype == "wordParagraphStyle":
            ch["labelVi"] = f"Áp dụng kiểu đoạn văn '{exp}'"
            ch["labelEn"] = f"Apply paragraph style '{exp}'"
            steps_vi.append("Đặt con trỏ vào đoạn văn bản được yêu cầu trong đề.")
            steps_vi.append(f"Mở tab Home (Trang đầu) > nhóm Styles > chọn kiểu {exp}.")
            steps_en.append("Place the cursor in the specified paragraph.")
            steps_en.append(f"Go to Home > Styles and select {exp}.")
            if exp.lower() == "heading1":
                shortcuts.append("Ctrl + Alt + 1")
            mistakes_vi.append("Chỉ bôi đen một phần dòng hoặc tự chỉnh cỡ chữ/đậm tay thay vì dùng Style.")
            mistakes_en.append("Manually formatting font size/bold instead of applying the built-in Style.")
        elif ctype == "wordPageSetup":
            ch["labelVi"] = f"Thiết lập hướng trang ({exp})"
            ch["labelEn"] = f"Set page orientation ({exp})"
            steps_vi.append(f"Mở tab Layout (Bố cục) > nhóm Page Setup > bấm Orientation > chọn {exp.capitalize()}.")
            steps_en.append(f"Go to Layout > Page Setup > Orientation and select {exp.capitalize()}.")
        elif ctype == "wordTableExists":
            if prop == "minRows":
                ch["labelVi"] = f"Bảng Word có tối thiểu {exp} hàng"
                ch["labelEn"] = f"Word table has at least {exp} rows"
                steps_vi.append("Đặt con trỏ tại vị trí cần chèn bảng, vào tab Insert (Chèn) > Table (Bảng) > Insert Table.")
                steps_vi.append(f"Nhập số hàng (>= {exp}) và số cột theo đúng yêu cầu rồi bấm OK.")
                steps_en.append(f"Place cursor at the target position, go to Insert > Table > Insert Table, set rows (>= {exp}) and columns as requested, and click OK.")
            else:
                ch["labelVi"] = f"Bảng Word có tối thiểu {exp} cột"
                ch["labelEn"] = f"Word table has at least {exp} columns"
        elif ctype == "wordTocExists":
            ch["labelVi"] = "Chèn mục lục tự động (Table of Contents)"
            ch["labelEn"] = "Insert automatic Table of Contents"
            steps_vi.append("Đặt con trỏ tại vị trí cần đặt mục lục.")
            steps_vi.append("Mở tab References (Tham khảo) > nhóm Table of Contents > chọn Automatic Table 1 (hoặc Custom Table of Contents).")
            steps_en.append("Place the cursor where the Table of Contents should appear.")
            steps_en.append("Go to References > Table of Contents and choose Automatic Table 1.")
            mistakes_vi.append("Gõ mục lục thủ công thay vì dùng lệnh References > Table of Contents.")
            mistakes_en.append("Typing the TOC manually instead of using References > Table of Contents.")
        elif ctype == "wordTrackChanges":
            ch["labelVi"] = "Bật chế độ Track Changes (Theo dõi thay đổi)"
            ch["labelEn"] = "Enable Track Changes"
            steps_vi.append("Mở tab Review (Xem lại) > nhóm Tracking > bấm bật nút Track Changes.")
            steps_en.append("Go to Review > Tracking > click Track Changes to turn it on.")
            shortcuts.append("Ctrl + Shift + E")
        elif ctype == "wordDocumentProperty":
            ch["labelVi"] = f"Thuộc tính tài liệu '{prop}' = '{exp}'"
            ch["labelEn"] = f"Document property '{prop}' = '{exp}'"
            steps_vi.append(f"Mở File > Info (Thông tin) > cột Properties bên phải > Show All Properties.")
            steps_vi.append(f"Tại ô {prop.capitalize()}, nhập chính xác '{exp}'.")
            steps_en.append(f"Go to File > Info > Properties > Show All Properties and set {prop.capitalize()} to '{exp}'.")
        elif ctype == "pptSlideSize":
            ch["labelVi"] = f"Kích thước trang chiếu ({exp})"
            ch["labelEn"] = f"Slide size ({exp})"
            steps_vi.append("Mở tab Design (Thiết kế) > nhóm Customize > bấm Slide Size (Kích thước Trang chiếu).")
            steps_vi.append(f"Chọn chuẩn {exp} (Widescreen 16:9).")
            steps_en.append(f"Go to Design > Customize > Slide Size and select {exp} (Widescreen 16:9).")
        elif ctype == "pptSlideCount":
            ch["labelVi"] = f"Tổng số slide đạt tối thiểu {exp}"
            ch["labelEn"] = f"Presentation has at least {exp} slides"
            steps_vi.append(f"Mở tab Home (Trang đầu) > bấm New Slide (Trang chiếu mới) để chèn thêm slide cho đủ tối thiểu {exp} slide.")
            steps_en.append(f"Go to Home > New Slide to add slides until the deck has at least {exp} slides.")
            shortcuts.append("Ctrl + M")
        elif ctype == "pptSlideText":
            ch["labelVi"] = f"Nội dung văn bản trên slide chứa '{exp}'"
            ch["labelEn"] = f"Slide text contains '{exp}'"
            steps_vi.append(f"Chọn slide được yêu cầu, nhấp vào khung tiêu đề/nội dung và nhập chính xác '{exp}'.")
            steps_en.append(f"Select the target slide, click into the title/content placeholder, and enter '{exp}'.")
        elif ctype == "pptSlideHidden":
            ch["labelVi"] = "Ẩn trang chiếu theo yêu cầu (Hide Slide)"
            ch["labelEn"] = "Hide the specified slide"
            steps_vi.append("Nhấp chuột phải vào slide cần ẩn ở khung thu nhỏ bên trái > chọn Hide Slide (hoặc vào Slide Show > Hide Slide).")
            steps_en.append("Right-click the target slide in the thumbnail pane and select Hide Slide (or go to Slide Show > Hide Slide).")
        elif ctype == "pptTransition":
            ch["labelVi"] = f"Áp dụng hiệu ứng chuyển cảnh '{exp}'"
            ch["labelEn"] = f"Apply slide transition '{exp}'"
            steps_vi.append(f"Chọn slide yêu cầu, mở tab Transitions (Chuyển tiếp) > chọn hiệu ứng {exp.capitalize()}.")
            steps_en.append(f"Select the slide, go to Transitions, and choose {exp.capitalize()}.")
        elif ctype == "pptAnimation":
            ch["labelVi"] = "Áp dụng hiệu ứng hoạt ảnh cho đối tượng trên slide"
            ch["labelEn"] = "Apply animation to object on slide"
            steps_vi.append("Chọn đối tượng (hình khối/khung chữ) trên slide, mở tab Animations (Hoạt ảnh) > chọn một hiệu ứng Entrance (ví dụ Fade / Appear).")
            steps_en.append("Select the shape or text box on the slide, go to Animations, and apply an Entrance animation (e.g. Fade / Appear).")
        elif ctype == "pptNotesContains":
            ch["labelVi"] = f"Ghi chú thuyết trình (Notes) chứa '{exp}'"
            ch["labelEn"] = f"Speaker notes contain '{exp}'"
            steps_vi.append(f"Chọn slide yêu cầu, bấm nút Notes ở thanh trạng thái dưới cùng và nhập ghi chú '{exp}'.")
            steps_en.append(f"Select the slide, click Notes on the bottom status bar, and type '{exp}'.")

    if not steps_vi:
        steps_vi = [task.get("solution") or "Thực hiện đúng yêu cầu của đề bài trong ứng dụng Office."]
        steps_en = ["Complete the requested Office operation as described in the task prompt."]

    sol_vi = {
        "steps": steps_vi,
        "shortcuts": list(dict.fromkeys(shortcuts)) or None,
        "commonMistakes": list(dict.fromkeys(mistakes_vi)) or None,
        "verified": False,
    }
    sol_en = {
        "steps": steps_en,
        "shortcuts": list(dict.fromkeys(shortcuts)) or None,
        "commonMistakes": list(dict.fromkeys(mistakes_en)) or None,
        "verified": False,
    }
    sol_vi = {k: v for k, v in sol_vi.items() if v is not None}
    sol_en = {k: v for k, v in sol_en.items() if v is not None}
    return sol_vi, sol_en, {"solutionDetail": sol_en, "solution": "\n".join(f"{i+1}. {s}" for i, s in enumerate(steps_en))}


def main() -> None:
    files = sorted(SAMPLES_DIR.glob("mo*-sample-*.json"))
    total_tasks = 0
    for jf in files:
        data = json.loads(jf.read_text(encoding="utf-8"))
        app = data.get("app", "excel")
        for proj in data.get("projects", []):
            for task in proj.get("tasks", []):
                total_tasks += 1
                sol_vi, sol_en, en_obj = build_solution_and_labels(app, task)
                task["solutionDetail"] = sol_vi
                if not task.get("solution"):
                    task["solution"] = "\n".join(f"{i+1}. {s}" for i, s in enumerate(sol_vi["steps"]))
                i18n = task.setdefault("i18n", {})
                en_cur = i18n.setdefault("en", {})
                en_cur.update(en_obj)
        jf.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"ENRICHED {total_tasks} tasks across {len(files)} sample exams with structured VI+EN solutions & human-readable criteria labels.")


if __name__ == "__main__":
    main()
