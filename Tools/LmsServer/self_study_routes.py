"""Phase 4: Self-Authoring, Self-Taking LMS, Visual Excel Task Builder, Sample Add-in Templates & Bulk .xlsx Import.

All logged-in users (students, teachers, admins) can create their own private exam sets & questions,
practice/take exams, review wrong questions, and retry wrong questions.
Only teachers/admins can set visibility to 'public'/'class' or assign to classes.
Every created exam set is stored in the standard exam_sets/questions tables so it works with Live Quiz too.
"""
import csv
import io
import json
import os
import random
import tempfile
import uuid
import xml.etree.ElementTree as ET
import zipfile
from datetime import datetime, timezone
from pathlib import Path
from typing import Any
from xml.sax.saxutils import escape

from fastapi import APIRouter, Depends, File, Form, HTTPException, Query, UploadFile
from fastapi.responses import Response
from pydantic import BaseModel, Field

from auth import require_user
from db import get_db
from grader_bridge import grade_task_workbook
from quiz_grader import grade_quiz_answer, reveal_payload, sanitize_question_for_client

router = APIRouter(prefix="/api/lms/self", tags=["self-study"])

TEMPLATES_DIR = Path(__file__).resolve().parent / "templates" / "addin_samples"


def _now_iso() -> str:
    return datetime.now(timezone.utc).isoformat()


def _is_staff(user: dict[str, Any]) -> bool:
    return user.get("role") in ("admin", "teacher")


# ---------------------------------------------------------------------------
# Visual Criteria -> ExamEngine graderSpec compiler (zero JSON for end users)
# ---------------------------------------------------------------------------
def compile_visual_criteria(criteria: list[dict[str, Any]], default_sheet: str = "Sheet1") -> dict[str, Any]:
    """Convert user-friendly visual criteria rows into ExamEngine graderSpec checks."""
    checks: list[dict[str, Any]] = []
    for c in criteria or []:
        ctype = str(c.get("checkType") or "value").strip()
        sheet = str(c.get("sheet") or default_sheet or "Sheet1").strip()
        cell = str(c.get("cell") or "A1").strip().upper()
        expected = c.get("expected", "")
        pts = float(c.get("points") or 10)
        label = str(c.get("label") or "").strip()

        if ctype == "formula":
            fn_name = str(expected or "").strip().lstrip("=").split("(")[0].upper()
            checks.append({
                "type": "formula",
                "sheet": sheet,
                "cell": cell,
                "contains": fn_name or str(expected),
                "points": pts,
                "label": label or f"Công thức tại {sheet}!{cell} dùng {fn_name or expected}",
            })
        elif ctype == "value":
            val: Any = expected
            try:
                if isinstance(expected, str) and expected.strip() != "":
                    val = float(expected) if "." in expected else int(expected)
            except ValueError:
                val = expected
            checks.append({
                "type": "cell_value",
                "sheet": sheet,
                "cell": cell,
                "expected": val,
                "points": pts,
                "label": label or f"Giá trị tại {sheet}!{cell} = {expected}",
            })
        elif ctype == "format_bold":
            checks.append({
                "type": "font",
                "sheet": sheet,
                "cell": cell,
                "bold": True,
                "points": pts,
                "label": label or f"In đậm tại {sheet}!{cell}",
            })
        elif ctype == "format_fill":
            checks.append({
                "type": "fill",
                "sheet": sheet,
                "cell": cell,
                "color": str(expected or "FFFF00").lstrip("#").upper(),
                "points": pts,
                "label": label or f"Tô màu nền tại {sheet}!{cell}",
            })
        elif ctype == "number_format":
            checks.append({
                "type": "number_format",
                "sheet": sheet,
                "cell": cell,
                "format": str(expected or "#,##0"),
                "points": pts,
                "label": label or f"Định dạng số tại {sheet}!{cell}",
            })
        elif ctype == "sheet_exists":
            checks.append({
                "type": "sheet_exists",
                "sheet": str(expected or sheet),
                "points": pts,
                "label": label or f"Có sheet {expected or sheet}",
            })
    return {"checks": checks}


# ---------------------------------------------------------------------------
# Sample Add-in Templates (3 sample exams / 23 tasks from excel-practice-live-mau + starter templates)
# ---------------------------------------------------------------------------
STARTER_TASK_TEMPLATES: list[dict[str, Any]] = [
    {
        "id": "starter-formula-sumif",
        "kind": "task_template",
        "category": "Công thức",
        "title": "Tính tổng có điều kiện với SUMIF",
        "description": "Mẫu task thực hành công thức SUMIF trên bảng doanh thu.",
        "sheet": "Cau01_SUMIF",
        "prompt": "Tại ô E2 trên sheet Cau01_SUMIF, lập công thức SUMIF tính tổng DoanhThu của khu vực HN.",
        "visualCriteria": [
            {"checkType": "formula", "sheet": "Cau01_SUMIF", "cell": "E2", "expected": "SUMIF", "points": 50, "label": "Ô E2 dùng hàm SUMIF"},
            {"checkType": "value", "sheet": "Cau01_SUMIF", "cell": "E2", "expected": "450", "points": 50, "label": "Giá trị E2 bằng 450"},
        ],
    },
    {
        "id": "starter-format-header",
        "kind": "task_template",
        "category": "Định dạng",
        "title": "Định dạng tiêu đề & số tiền",
        "description": "Mẫu task định dạng in đậm, tô nền tiêu đề và định dạng số #,##0.",
        "sheet": "BaoCao",
        "prompt": "Trên sheet BaoCao, in đậm ô A1, định dạng số #,##0 cho ô C2.",
        "visualCriteria": [
            {"checkType": "format_bold", "sheet": "BaoCao", "cell": "A1", "expected": "true", "points": 50, "label": "In đậm ô A1"},
            {"checkType": "number_format", "sheet": "BaoCao", "cell": "C2", "expected": "#,##0", "points": 50, "label": "Định dạng số C2 là #,##0"},
        ],
    },
    {
        "id": "starter-lookup-vlookup",
        "kind": "task_template",
        "category": "Dò tìm & Logic",
        "title": "Tra cứu đơn giá bằng VLOOKUP",
        "description": "Mẫu task hàm VLOOKUP tìm kiếm chính xác (FALSE/0).",
        "sheet": "TraCuu",
        "prompt": "Tại ô C2 trên sheet TraCuu, dùng VLOOKUP tra cứu đơn giá theo mã hàng ở A2.",
        "visualCriteria": [
            {"checkType": "formula", "sheet": "TraCuu", "cell": "C2", "expected": "VLOOKUP", "points": 50, "label": "Ô C2 dùng hàm VLOOKUP"},
            {"checkType": "value", "sheet": "TraCuu", "cell": "C2", "expected": "150000", "points": 50, "label": "Kết quả C2 đúng"},
        ],
    },
    {
        "id": "starter-sheet-rename",
        "kind": "task_template",
        "category": "Bảng tính",
        "title": "Đổi tên Worksheet & nhập dữ liệu",
        "description": "Mẫu task thao tác quản lý trang tính MOS.",
        "sheet": "TongHop",
        "prompt": "Đổi tên sheet thành TongHop và nhập chữ 'Hoàn thành' vào ô A1.",
        "visualCriteria": [
            {"checkType": "sheet_exists", "sheet": "TongHop", "cell": "A1", "expected": "TongHop", "points": 50, "label": "Tồn tại sheet TongHop"},
            {"checkType": "value", "sheet": "TongHop", "cell": "A1", "expected": "Hoàn thành", "points": 50, "label": "Ô A1 chứa 'Hoàn thành'"},
        ],
    },
]


MOS_SAMPLES_DIR = Path(__file__).resolve().parent.parent.parent / "AddIn" / "Exams" / "Samples"

LIVE_QUIZ_SAMPLE_TEMPLATES: list[dict[str, Any]] = [
    {
        "id": "quiz-mo210-excel",
        "app": "excel",
        "examCode": "MO-210",
        "title": "Đề Live Quiz mẫu — MOS Excel (MO-210)",
        "description": "8 câu trắc nghiệm & điền hàm trọng tâm MO-210: công thức, tham chiếu tuyệt đối, Table, biểu đồ, in ấn.",
        "durationMinutes": 15,
        "questions": [
            {"title": "Hàm nào dùng để tính tổng các ô thỏa mãn MỘT điều kiện trong Excel?", "qType": "mcq_single", "topicTag": "MO-210", "difficulty": "easy", "points": 1000, "payload": {"prompt": "Hàm nào dùng để tính tổng các ô thỏa mãn MỘT điều kiện trong Excel?", "options": ["SUMIF", "COUNTIF", "AVERAGEIF", "IF"], "correctIndices": [0]}},
            {"title": "Phím tắt nào chuyển đổi nhanh giữa tham chiếu tương đối và tuyệt đối ($A$1)?", "qType": "mcq_single", "topicTag": "MO-210", "difficulty": "easy", "points": 1000, "payload": {"prompt": "Phím tắt nào chuyển đổi nhanh giữa tham chiếu tương đối và tuyệt đối ($A$1)?", "options": ["F2", "F4", "F9", "Ctrl + $"], "correctIndices": [1]}},
            {"title": "Khi chuyển vùng dữ liệu sang Excel Table (Ctrl+T), dòng Total Row có thể tính tổng tự động bằng hàm SUBTOTAL.", "qType": "true_false", "topicTag": "MO-210", "difficulty": "easy", "points": 1000, "payload": {"prompt": "Khi chuyển vùng dữ liệu sang Excel Table (Ctrl+T), dòng Total Row có thể tính tổng tự động bằng hàm SUBTOTAL.", "options": ["Đúng", "Sai"], "correctIndices": [0]}},
            {"title": "Những hàm nào sau đây thuộc nhóm hàm xử lý văn bản (Text Functions)?", "qType": "mcq_multi", "topicTag": "MO-210", "difficulty": "medium", "points": 1000, "payload": {"prompt": "Những hàm nào sau đây thuộc nhóm hàm xử lý văn bản (Text Functions)?", "options": ["LEFT", "TEXTJOIN", "SUMIFS", "UPPER"], "correctIndices": [0, 1, 3]}},
            {"title": "Nhập tên hàm đếm các ô KHÔNG RỖNG trong một vùng dữ liệu Excel:", "qType": "short_text", "topicTag": "MO-210", "difficulty": "medium", "points": 1000, "payload": {"prompt": "Nhập tên hàm đếm các ô KHÔNG RỖNG trong một vùng dữ liệu Excel:", "acceptedAnswers": ["COUNTA", "=COUNTA", "counta"]}},
            {"title": "Để cố định dòng tiêu đề trên cùng khi cuộn trang tính, chọn lệnh nào trong thẻ View?", "qType": "mcq_single", "topicTag": "MO-210", "difficulty": "easy", "points": 1000, "payload": {"prompt": "Để cố định dòng tiêu đề trên cùng khi cuộn trang tính, chọn lệnh nào trong thẻ View?", "options": ["Split", "Freeze Top Row", "Print Titles", "Page Break Preview"], "correctIndices": [1]}},
            {"title": "Để lặp lại dòng tiêu đề ở mọi trang khi IN bảng tính dài, cấu hình ở mục nào?", "qType": "mcq_single", "topicTag": "MO-210", "difficulty": "medium", "points": 1000, "payload": {"prompt": "Để lặp lại dòng tiêu đề ở mọi trang khi IN bảng tính dài, cấu hình ở mục nào?", "options": ["View > Freeze Panes", "Page Layout > Print Titles (Rows to repeat at top)", "Insert > Header & Footer", "Data > Outline"], "correctIndices": [1]}},
            {"title": "Sắp xếp đúng thứ tự các bước tạo biểu đồ cột từ vùng dữ liệu A1:D6:", "qType": "order", "topicTag": "MO-210", "difficulty": "medium", "points": 1000, "payload": {"prompt": "Sắp xếp đúng thứ tự các bước tạo biểu đồ cột từ vùng dữ liệu A1:D6:", "items": ["Bôi đen vùng dữ liệu A1:D6", "Mở thẻ Insert trên Ribbon", "Chọn nhóm Charts > Clustered Column", "Thêm Chart Title và Alt Text"], "correctOrder": ["Bôi đen vùng dữ liệu A1:D6", "Mở thẻ Insert trên Ribbon", "Chọn nhóm Charts > Clustered Column", "Thêm Chart Title và Alt Text"]}},
        ],
    },
    {
        "id": "quiz-mo110-word",
        "app": "word",
        "examCode": "MO-110",
        "title": "Đề Live Quiz mẫu — MOS Word (MO-110)",
        "description": "8 câu trắc nghiệm & điền từ trọng tâm MO-110: Styles, Section Break, Bảng, Mục lục (TOC), Đồ họa, Track Changes.",
        "durationMinutes": 15,
        "questions": [
            {"title": "Để mục lục tự động (Table of Contents) nhận diện được các đề mục, cần áp dụng kiểu nào cho tiêu đề?", "qType": "mcq_single", "topicTag": "MO-110", "difficulty": "easy", "points": 1000, "payload": {"prompt": "Để mục lục tự động (Table of Contents) nhận diện được các đề mục, cần áp dụng kiểu nào cho tiêu đề?", "options": ["Heading 1 / Heading 2", "Bold + Cỡ chữ 16", "Title + Underline", "Quote"], "correctIndices": [0]}},
            {"title": "Để chỉ trang 3 xoay ngang (Landscape) còn các trang khác vẫn dọc (Portrait), cần chèn loại ngắt nào?", "qType": "mcq_single", "topicTag": "MO-110", "difficulty": "medium", "points": 1000, "payload": {"prompt": "Để chỉ trang 3 xoay ngang (Landscape) còn các trang khác vẫn dọc (Portrait), cần chèn loại ngắt nào?", "options": ["Page Break", "Column Break", "Section Break (Next Page)", "Text Wrapping Break"], "correctIndices": [2]}},
            {"title": "Tính năng Repeat Header Rows trong Table Layout giúp tự động lặp lại hàng tiêu đề bảng khi bảng tràn sang trang mới.", "qType": "true_false", "topicTag": "MO-110", "difficulty": "easy", "points": 1000, "payload": {"prompt": "Tính năng Repeat Header Rows trong Table Layout giúp tự động lặp lại hàng tiêu đề bảng khi bảng tràn sang trang mới.", "options": ["Đúng", "Sai"], "correctIndices": [0]}},
            {"title": "Những thao tác nào nằm trong thẻ References của Microsoft Word?", "qType": "mcq_multi", "topicTag": "MO-110", "difficulty": "medium", "points": 1000, "payload": {"prompt": "Những thao tác nào nằm trong thẻ References của Microsoft Word?", "options": ["Insert Footnote", "Table of Contents", "Track Changes", "Insert Caption"], "correctIndices": [0, 1, 3]}},
            {"title": "Tên tính năng trong thẻ Review giúp ghi nhận mọi chỉnh sửa thêm/xóa văn bản để cộng tác duyệt bài là gì?", "qType": "short_text", "topicTag": "MO-110", "difficulty": "easy", "points": 1000, "payload": {"prompt": "Tên tính năng trong thẻ Review giúp ghi nhận mọi chỉnh sửa thêm/xóa văn bản để cộng tác duyệt bài là gì?", "acceptedAnswers": ["Track Changes", "track changes"]}},
            {"title": "Kiểu bao chữ (Wrap Text) nào cho phép văn bản ôm sát đường viền xung quanh hình ảnh?", "qType": "mcq_single", "topicTag": "MO-110", "difficulty": "easy", "points": 1000, "payload": {"prompt": "Kiểu bao chữ (Wrap Text) nào cho phép văn bản ôm sát đường viền xung quanh hình ảnh?", "options": ["In Line with Text", "Tight", "Behind Text", "Top and Bottom"], "correctIndices": [1]}},
            {"title": "Để xóa toàn bộ thông tin cá nhân và thuộc tính ẩn trước khi chia sẻ tài liệu Word, dùng công cụ nào?", "qType": "mcq_single", "topicTag": "MO-110", "difficulty": "medium", "points": 1000, "payload": {"prompt": "Để xóa toàn bộ thông tin cá nhân và thuộc tính ẩn trước khi chia sẻ tài liệu Word, dùng công cụ nào?", "options": ["File > Info > Check for Issues > Inspect Document", "Review > Restrict Editing", "Home > Clear All Formatting", "View > Draft"], "correctIndices": [0]}},
            {"title": "Sắp xếp đúng thứ tự các bước chèn Mục lục tự động vào đầu tài liệu:", "qType": "order", "topicTag": "MO-110", "difficulty": "medium", "points": 1000, "payload": {"prompt": "Sắp xếp đúng thứ tự các bước chèn Mục lục tự động vào đầu tài liệu:", "items": ["Áp dụng Heading 1/2 cho các tiêu đề", "Đặt con trỏ tại vị trí đầu tài liệu", "Mở thẻ References > Table of Contents", "Chọn Automatic Table 1"], "correctOrder": ["Áp dụng Heading 1/2 cho các tiêu đề", "Đặt con trỏ tại vị trí đầu tài liệu", "Mở thẻ References > Table of Contents", "Chọn Automatic Table 1"]}},
        ],
    },
    {
        "id": "quiz-mo310-ppt",
        "app": "powerpoint",
        "examCode": "MO-310",
        "title": "Đề Live Quiz mẫu — MOS PowerPoint (MO-310)",
        "description": "8 câu trắc nghiệm & sắp xếp trọng tâm MO-310: Slide Master, Section, SmartArt, Media, Transition & Animation.",
        "durationMinutes": 15,
        "questions": [
            {"title": "Để chèn logo xuất hiện đồng bộ trên TẤT CẢ các slide dùng cùng bố cục, cần chỉnh sửa ở đâu?", "qType": "mcq_single", "topicTag": "MO-310", "difficulty": "easy", "points": 1000, "payload": {"prompt": "Để chèn logo xuất hiện đồng bộ trên TẤT CẢ các slide dùng cùng bố cục, cần chỉnh sửa ở đâu?", "options": ["View > Slide Master", "Design > Format Background", "Slide Show > Set Up Slide Show", "Insert > Header & Footer"], "correctIndices": [0]}},
            {"title": "Thẻ nào dùng để đổi kích thước bài trình chiếu từ Standard (4:3) sang Widescreen (16:9)?", "qType": "mcq_single", "topicTag": "MO-310", "difficulty": "easy", "points": 1000, "payload": {"prompt": "Thẻ nào dùng để đổi kích thước bài trình chiếu từ Standard (4:3) sang Widescreen (16:9)?", "options": ["Home", "Design > Slide Size", "Transitions", "View > Slide Sorter"], "correctIndices": [1]}},
            {"title": "Slide bị đánh dấu Hide Slide vẫn hiển thị trong chế độ chỉnh sửa (Normal View) nhưng sẽ bị bỏ qua khi trình chiếu.", "qType": "true_false", "topicTag": "MO-310", "difficulty": "easy", "points": 1000, "payload": {"prompt": "Slide bị đánh dấu Hide Slide vẫn hiển thị trong chế độ chỉnh sửa (Normal View) nhưng sẽ bị bỏ qua khi trình chiếu.", "options": ["Đúng", "Sai"], "correctIndices": [0]}},
            {"title": "Những tùy chọn nào dùng để cấu hình hiệu ứng chuyển cảnh (Transitions) trong PowerPoint?", "qType": "mcq_multi", "topicTag": "MO-310", "difficulty": "medium", "points": 1000, "payload": {"prompt": "Những tùy chọn nào dùng để cấu hình hiệu ứng chuyển cảnh (Transitions) trong PowerPoint?", "options": ["Duration (Thời lượng)", "Effect Options (Hướng hiệu ứng)", "Apply To All", "Animation Painter"], "correctIndices": [0, 1, 2]}},
            {"title": "Trong Animations, nhóm hiệu ứng giúp đối tượng di chuyển theo một quỹ đạo vẽ sẵn có tên tiếng Anh là gì?", "qType": "short_text", "topicTag": "MO-310", "difficulty": "medium", "points": 1000, "payload": {"prompt": "Trong Animations, nhóm hiệu ứng giúp đối tượng di chuyển theo một quỹ đạo vẽ sẵn có tên tiếng Anh là gì?", "acceptedAnswers": ["Motion Paths", "Motion Path", "motion paths", "motion path"]}},
            {"title": "Để chuyển nhanh một danh sách bullet trên slide thành sơ đồ SmartArt, chọn lệnh nào ở thẻ Home?", "qType": "mcq_single", "topicTag": "MO-310", "difficulty": "easy", "points": 1000, "payload": {"prompt": "Để chuyển nhanh một danh sách bullet trên slide thành sơ đồ SmartArt, chọn lệnh nào ở thẻ Home?", "options": ["Convert to SmartArt", "Arrange > Group", "Reset Slide", "Section > Add Section"], "correctIndices": [0]}},
            {"title": "Tùy chọn nào trong Audio/Video Playback giúp ẩn biểu tượng loa khi đang trình chiếu?", "qType": "mcq_single", "topicTag": "MO-310", "difficulty": "medium", "points": 1000, "payload": {"prompt": "Tùy chọn nào trong Audio/Video Playback giúp ẩn biểu tượng loa khi đang trình chiếu?", "options": ["Hide During Show", "Play Across Slides", "Loop until Stopped", "Rewind after Playing"], "correctIndices": [0]}},
            {"title": "Sắp xếp đúng thứ tự tạo một Custom Slide Show chỉ trình chiếu các slide được chọn:", "qType": "order", "topicTag": "MO-310", "difficulty": "medium", "points": 1000, "payload": {"prompt": "Sắp xếp đúng thứ tự tạo một Custom Slide Show chỉ trình chiếu các slide được chọn:", "items": ["Mở thẻ Slide Show trên Ribbon", "Chọn Custom Slide Show > Custom Shows", "Bấm New và đặt tên nhóm trình chiếu", "Đánh dấu các slide cần chiếu rồi bấm Add > OK"], "correctOrder": ["Mở thẻ Slide Show trên Ribbon", "Chọn Custom Slide Show > Custom Shows", "Bấm New và đặt tên nhóm trình chiếu", "Đánh dấu các slide cần chiếu rồi bấm Add > OK"]}},
        ],
    },
]


def _load_bundled_sample_exams() -> list[dict[str, Any]]:
    out: list[dict[str, Any]] = []
    seen_ids: set[str] = set()

    # 1. Load 3-subject MOS full sample exams (Excel MO-210, Word MO-110, PowerPoint MO-310)
    if MOS_SAMPLES_DIR.exists():
        for p in sorted(MOS_SAMPLES_DIR.glob("*.json")):
            try:
                raw = json.loads(p.read_text(encoding="utf-8"))
            except Exception:
                continue
            exam_id = str(raw.get("id") or p.stem)
            if exam_id in seen_ids:
                continue
            seen_ids.add(exam_id)
            app = str(raw.get("app") or "excel").lower()
            exam_code = "MO-110" if app == "word" else "MO-310" if app == "powerpoint" else "MO-210"
            title = str(raw.get("title") or exam_id)
            projects = raw.get("projects") or []
            tasks = []
            for proj in projects:
                wb = proj.get("workbook") or {}
                sheets_map = {str(s.get("name") or ""): s for s in (wb.get("sheets") or [])}
                for t in (proj.get("tasks") or []):
                    checks = list(t.get("checks") or [])
                    sheet_name = str(t.get("sheet") or (checks[0].get("sheet") if checks else "") or "")
                    sh_spec = sheets_map.get(sheet_name)
                    tasks.append({
                        "taskId": str(t.get("id") or f"t_{len(tasks)+1}"),
                        "title": str(t.get("title") or f"{proj.get('id', 'p1')} · {t.get('id', f'Câu {len(tasks)+1}')}"),
                        "prompt": str(t.get("text") or t.get("instruction") or t.get("prompt") or ""),
                        "promptEn": str(t.get("text") or ""),
                        "sheet": sheet_name,
                        "points": int(t.get("points") or 100),
                        "checks": checks,
                        "workbookSpec": {"sheets": [sh_spec]} if sh_spec else None,
                        "solution": str(t.get("solution") or ""),
                    })
            out.append({
                "id": exam_id,
                "kind": "sample_exam",
                "app": app,
                "examCode": exam_code,
                "category": f"Đề Add-in {exam_code}",
                "title": title,
                "description": f"{len(projects)} project · {len(tasks)} câu thực hành MOS {app.upper()} ({exam_code}).",
                "durationMinutes": int(raw.get("durationMinutes") or 50),
                "taskCount": len(tasks),
                "hasStarterXlsx": False,
                "hasAnswerXlsx": False,
                "tasks": tasks,
            })

    # 2. Keep legacy Excel Practice Live templates
    de_dir = TEMPLATES_DIR / "de-json"
    if not de_dir.exists():
        return out
    for p in sorted(de_dir.glob("*.json")):
        try:
            raw = json.loads(p.read_text(encoding="utf-8"))
        except Exception:
            continue
        exam_id = str(raw.get("id") or p.stem)
        if exam_id in seen_ids:
            continue
        seen_ids.add(exam_id)
        title = str((raw.get("i18n") or {}).get("vi", {}).get("title") or raw.get("title") or exam_id)
        projects = raw.get("projects") or []
        tasks = []
        for proj in projects:
            wb = proj.get("workbook") or {}
            sheets_map = {str(s.get("name") or ""): s for s in (wb.get("sheets") or [])}
            for t in (proj.get("tasks") or []):
                vi = (t.get("i18n") or {}).get("vi") or {}
                sheet_name = str(t.get("sheet") or "")
                checks = list(t.get("checks") or [])
                if not sheet_name and checks:
                    sheet_name = str(checks[0].get("sheet") or "")
                sh_spec = sheets_map.get(sheet_name)
                tasks.append({
                    "taskId": str(t.get("id") or f"t_{len(tasks)+1}"),
                    "title": str(vi.get("title") or t.get("title") or f"Câu {len(tasks)+1}"),
                    "prompt": str(vi.get("instruction") or t.get("instruction") or t.get("prompt") or ""),
                    "promptEn": str(t.get("instruction") or ""),
                    "sheet": sheet_name,
                    "points": int(t.get("points") or 100),
                    "checks": checks,
                    "workbookSpec": {"sheets": [sh_spec]} if sh_spec else None,
                    "solution": str(vi.get("solution") or t.get("solution") or ""),
                })
        overview = ""
        if projects:
            overview = str((projects[0].get("i18n") or {}).get("vi", {}).get("overview") or projects[0].get("overview") or "")
        out.append({
            "id": exam_id,
            "kind": "sample_exam",
            "app": "excel",
            "examCode": "MO-210",
            "category": "Đề Add-in mẫu (Live nhanh)",
            "title": title,
            "description": overview,
            "durationMinutes": int(raw.get("durationMinutes") or 20),
            "taskCount": len(tasks),
            "hasStarterXlsx": (TEMPLATES_DIR / "file-de-xlsx" / f"{exam_id}-file-de.xlsx").exists(),
            "hasAnswerXlsx": (TEMPLATES_DIR / "file-dap-an-xlsx" / f"{exam_id}-dap-an.xlsx").exists(),
            "tasks": tasks,
        })
    return out


@router.get("/quiz-templates")
def list_quiz_templates(user: dict = Depends(require_user)):
    return {
        "templates": [
            {
                "id": t["id"],
                "app": t["app"],
                "examCode": t["examCode"],
                "title": t["title"],
                "description": t["description"],
                "durationMinutes": t["durationMinutes"],
                "questionCount": len(t["questions"]),
            }
            for t in LIVE_QUIZ_SAMPLE_TEMPLATES
        ]
    }


@router.post("/quiz-templates/{tpl_id}/clone")
def clone_quiz_template(tpl_id: str, user: dict = Depends(require_user)):
    """Nhân bản 1 đề Live Quiz mẫu (Excel/Word/PowerPoint) về bộ đề cá nhân để tự luyện hoặc tổ chức Live Quiz."""
    found = next((t for t in LIVE_QUIZ_SAMPLE_TEMPLATES if t["id"] == tpl_id), None)
    if not found:
        raise HTTPException(404, "Không tìm thấy đề Live Quiz mẫu này")
    db = get_db()
    now = _now_iso()
    set_id = "es_" + uuid.uuid4().hex[:10]
    settings = {"visibility": "private", "isDraft": False, "contentKind": "quiz", "app": found["app"], "sourceTemplate": tpl_id}
    db.execute(
        """INSERT INTO exam_sets(id, owner_id, title, description, mode, duration_minutes, max_attempts, scoring_policy, source_exam_id, exam_json_key, settings_json, created_at)
           VALUES(?,?,?,?,?,?,?,?,?,?,?,?)""",
        (set_id, user["id"], found["title"], found["description"], "live", found["durationMinutes"], 0, "highest", tpl_id, "", json.dumps(settings, ensure_ascii=False), now),
    )
    for idx, q in enumerate(found["questions"]):
        qid = "q_" + uuid.uuid4().hex[:10]
        db.execute(
            """INSERT INTO questions(id, owner_id, title, q_type, topic_tag, difficulty, points, payload_json, grader_spec_json, template_key, created_at, updated_at)
               VALUES(?,?,?,?,?,?,?,?,?,?,?,?)""",
            (qid, user["id"], q["title"], q["qType"], q["topicTag"], q["difficulty"], q["points"], json.dumps(q["payload"], ensure_ascii=False), "{}", tpl_id, now, now),
        )
        db.execute(
            "INSERT INTO exam_set_items(id, exam_set_id, question_id, order_index, points_override) VALUES(?,?,?,?,?)",
            ("esi_" + uuid.uuid4().hex[:10], set_id, qid, idx, q["points"]),
        )
    db.commit()
    return {"ok": True, "examSetId": set_id, "title": found["title"], "app": found["app"], "questionCount": len(found["questions"])}


@router.get("/addin-templates")
def list_addin_templates(user: dict = Depends(require_user)):
    samples = _load_bundled_sample_exams()
    return {
        "sampleExams": [
            {k: v for k, v in s.items() if k != "tasks"} | {"taskTitles": [t["title"] for t in s["tasks"]]}
            for s in samples
        ],
        "starterTasks": STARTER_TASK_TEMPLATES,
    }


@router.get("/addin-templates/{tpl_id}/json")
def download_template_json(tpl_id: str, user: dict = Depends(require_user)):
    safe_id = "".join(ch for ch in tpl_id if ch.isalnum() or ch in ("-", "_"))
    p = TEMPLATES_DIR / "de-json" / f"{safe_id}.json"
    if not p.exists():
        raise HTTPException(404, "Không tìm thấy file đề JSON mẫu")
    return Response(
        content=p.read_bytes(),
        media_type="application/json; charset=utf-8",
        headers={"Content-Disposition": f'attachment; filename="{safe_id}.json"'},
    )


@router.get("/addin-templates/{tpl_id}/xlsx")
def download_template_xlsx(tpl_id: str, kind: str = Query("starter"), user: dict = Depends(require_user)):
    safe_id = "".join(ch for ch in tpl_id if ch.isalnum() or ch in ("-", "_"))
    if kind == "answer" and _is_staff(user):
        p = TEMPLATES_DIR / "file-dap-an-xlsx" / f"{safe_id}-dap-an.xlsx"
        fname = f"{safe_id}-dap-an.xlsx"
    else:
        p = TEMPLATES_DIR / "file-de-xlsx" / f"{safe_id}-file-de.xlsx"
        fname = f"{safe_id}-file-de.xlsx"
    if not p.exists():
        raise HTTPException(404, "Không tìm thấy file Excel mẫu")
    return Response(
        content=p.read_bytes(),
        media_type="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        headers={"Content-Disposition": f'attachment; filename="{fname}"'},
    )


@router.post("/addin-templates/{tpl_id}/clone")
def clone_sample_exam_template(tpl_id: str, user: dict = Depends(require_user)):
    """Nhân bản một đề Add-in mẫu (từ bộ 3 đề 23 câu) thành bộ đề cá nhân của người dùng (dùng được cho cả tự làm và Live)."""
    samples = _load_bundled_sample_exams()
    found = next((s for s in samples if s["id"] == tpl_id), None)
    if not found:
        raise HTTPException(404, "Không tìm thấy đề mẫu này")

    db = get_db()
    now = _now_iso()
    set_id = "es_" + uuid.uuid4().hex[:10]
    settings = {"visibility": "private", "isDraft": False, "contentKind": "practice", "app": found.get("app", "excel"), "sourceTemplate": tpl_id}
    db.execute(
        """INSERT INTO exam_sets(id, owner_id, title, description, mode, duration_minutes, max_attempts, scoring_policy, source_exam_id, exam_json_key, settings_json, created_at)
           VALUES(?,?,?,?,?,?,?,?,?,?,?,?)""",
        (set_id, user["id"], found["title"], found["description"], "practice", found["durationMinutes"], 0, "highest", tpl_id, "", json.dumps(settings, ensure_ascii=False), now),
    )
    for idx, t in enumerate(found["tasks"]):
        qid = "q_" + uuid.uuid4().hex[:10]
        payload = {
            "prompt": t["prompt"],
            "promptEn": t["promptEn"],
            "sheet": t["sheet"],
            "taskId": t["taskId"],
            "solution": t["solution"],
        }
        if t.get("workbookSpec"):
            payload["workbookSpec"] = t["workbookSpec"]
        grader_spec = {"checks": t["checks"], "sheet": t["sheet"]}
        db.execute(
            """INSERT INTO questions(id, owner_id, title, q_type, topic_tag, difficulty, points, payload_json, grader_spec_json, template_key, created_at, updated_at)
               VALUES(?,?,?,?,?,?,?,?,?,?,?,?)""",
            (qid, user["id"], t["title"], "excel_task", found["title"], "medium", t["points"], json.dumps(payload, ensure_ascii=False), json.dumps(grader_spec, ensure_ascii=False), tpl_id, now, now),
        )
        db.execute(
            "INSERT INTO exam_set_items(id, exam_set_id, question_id, order_index, points_override) VALUES(?,?,?,?,?)",
            ("esi_" + uuid.uuid4().hex[:10], set_id, qid, idx, t["points"]),
        )
    db.commit()
    return {"ok": True, "examSetId": set_id, "title": found["title"], "questionCount": len(found["tasks"])}


@router.post("/test-excel-task")
async def test_excel_task_grading(
    sheet: str = Form("Sheet1"),
    visualCriteriaJson: str = Form("[]"),
    file: UploadFile = File(...),
    user: dict = Depends(require_user),
):
    """Chạy thử chấm điểm task thực hành Excel trước khi lưu."""
    try:
        criteria = json.loads(visualCriteriaJson or "[]")
    except Exception:
        raise HTTPException(400, "Danh sách tiêu chí chấm không hợp lệ")
    spec = compile_visual_criteria(criteria, default_sheet=sheet)
    if not spec["checks"]:
        raise HTTPException(400, "Cần khai báo ít nhất 1 tiêu chí chấm")
    raw = await file.read()
    if len(raw) < 100 or not raw.startswith(b"PK"):
        raise HTTPException(400, "File tải lên không phải định dạng .xlsx hợp lệ")
    with tempfile.TemporaryDirectory() as td:
        p = Path(td) / "test_work.xlsx"
        p.write_bytes(raw)
        res = grade_task_workbook(p, task_spec=spec, tmp_dir=Path(td))
    return {"ok": True, "result": res, "compiledChecks": len(spec["checks"])}


# ---------------------------------------------------------------------------
# Self-Authoring Exam Sets & Question Bank (private by default for all users)
# ---------------------------------------------------------------------------
class QuestionDraftIn(BaseModel):
    id: str = ""
    title: str = ""
    qType: str = "mcq_single"
    topicTag: str = ""
    difficulty: str = "medium"
    points: int = 100
    payload: dict[str, Any] = Field(default_factory=dict)
    visualCriteria: list[dict[str, Any]] | None = None
    graderSpec: dict[str, Any] | None = None


class SelfExamSetIn(BaseModel):
    title: str
    description: str = ""
    mode: str = "practice"  # practice | exam
    durationMinutes: int = 15
    maxAttempts: int = 0
    visibility: str = "private"  # private | class | public (non-staff forced private)
    isDraft: bool = False
    questions: list[QuestionDraftIn] = Field(default_factory=list)


def _load_set_with_questions(db, set_row: dict[str, Any]) -> dict[str, Any]:
    settings = json.loads(set_row.get("settings_json") or "{}")
    items = db.fetchall(
        """SELECT q.*, esi.order_index, esi.points_override
           FROM exam_set_items esi
           JOIN questions q ON q.id = esi.question_id
           WHERE esi.exam_set_id = ?
           ORDER BY esi.order_index ASC""",
        (set_row["id"],),
    )
    qs = []
    for r in items:
        qs.append({
            "id": r["id"],
            "title": r["title"],
            "qType": r["q_type"],
            "topicTag": r["topic_tag"],
            "difficulty": r["difficulty"],
            "points": int(r["points_override"] or r["points"] or 100),
            "payload": json.loads(r["payload_json"] or "{}"),
            "graderSpec": json.loads(r["grader_spec_json"] or "{}"),
        })
    return {
        "id": set_row["id"],
        "ownerId": set_row["owner_id"],
        "title": set_row["title"],
        "description": set_row["description"],
        "mode": set_row["mode"],
        "durationMinutes": int(set_row["duration_minutes"] or 15),
        "maxAttempts": int(set_row["max_attempts"] or 0),
        "visibility": settings.get("visibility", "private"),
        "isDraft": bool(settings.get("isDraft", False)),
        "contentKind": "practice" if any(q["qType"] == "excel_task" for q in qs) else "quiz",
        "questionCount": len(qs),
        "questions": qs,
        "createdAt": set_row["created_at"],
    }


@router.get("/exam-sets")
def list_self_exam_sets(user: dict = Depends(require_user)):
    db = get_db()
    rows = db.fetchall("SELECT * FROM exam_sets ORDER BY created_at DESC")
    out = []
    for r in rows:
        settings = json.loads(r.get("settings_json") or "{}")
        vis = settings.get("visibility", "private")
        is_owner = r["owner_id"] == user["id"]
        if is_owner or vis == "public" or _is_staff(user):
            d = _load_set_with_questions(db, r)
            d["isOwner"] = is_owner
            # Không lộ đáp án nếu người xem không phải chủ đề và không phải giáo viên
            if not is_owner and not _is_staff(user):
                d["questions"] = [sanitize_question_for_client(q, i, len(d["questions"])) for i, q in enumerate(d["questions"])]
            out.append(d)
    return out


def _save_exam_set_questions(db, user_id: str, set_id: str, questions: list[QuestionDraftIn]):
    now = _now_iso()
    db.execute("DELETE FROM exam_set_items WHERE exam_set_id = ?", (set_id,))
    for idx, q in enumerate(questions):
        qid = q.id.strip() if q.id and q.id.startswith("q_") else ("q_" + uuid.uuid4().hex[:10])
        payload = dict(q.payload or {})
        grader_spec = dict(q.graderSpec or {})
        if q.qType == "excel_task" and q.visualCriteria is not None:
            compiled = compile_visual_criteria(q.visualCriteria, default_sheet=str(payload.get("sheet") or "Sheet1"))
            grader_spec = {**grader_spec, **compiled}
            payload["visualCriteria"] = q.visualCriteria

        existing = db.fetchone("SELECT id, owner_id FROM questions WHERE id = ?", (qid,))
        if existing and existing["owner_id"] == user_id:
            db.execute(
                """UPDATE questions SET title=?, q_type=?, topic_tag=?, difficulty=?, points=?, payload_json=?, grader_spec_json=?, updated_at=?
                   WHERE id=?""",
                (q.title or payload.get("prompt", "")[:80] or f"Câu {idx+1}", q.qType, q.topicTag, q.difficulty, q.points, json.dumps(payload, ensure_ascii=False), json.dumps(grader_spec, ensure_ascii=False), now, qid),
            )
        else:
            if existing:
                qid = "q_" + uuid.uuid4().hex[:10]
            db.execute(
                """INSERT INTO questions(id, owner_id, title, q_type, topic_tag, difficulty, points, payload_json, grader_spec_json, template_key, created_at, updated_at)
                   VALUES(?,?,?,?,?,?,?,?,?,?,?,?)""",
                (qid, user_id, q.title or payload.get("prompt", "")[:80] or f"Câu {idx+1}", q.qType, q.topicTag, q.difficulty, q.points, json.dumps(payload, ensure_ascii=False), json.dumps(grader_spec, ensure_ascii=False), "", now, now),
            )
        db.execute(
            "INSERT INTO exam_set_items(id, exam_set_id, question_id, order_index, points_override) VALUES(?,?,?,?,?)",
            ("esi_" + uuid.uuid4().hex[:10], set_id, qid, idx, q.points),
        )


@router.post("/exam-sets")
def create_self_exam_set(req: SelfExamSetIn, user: dict = Depends(require_user)):
    vis = req.visibility if req.visibility in ("private", "class", "public") else "private"
    if vis != "private" and not _is_staff(user):
        raise HTTPException(403, "Chỉ giáo viên hoặc quản trị viên mới được công khai hoặc giao đề cho lớp")
    db = get_db()
    set_id = "es_" + uuid.uuid4().hex[:10]
    now = _now_iso()
    content_kind = "practice" if any(q.qType == "excel_task" for q in req.questions) else "quiz"
    settings = {"visibility": vis, "isDraft": req.isDraft, "contentKind": content_kind}
    db.execute(
        """INSERT INTO exam_sets(id, owner_id, title, description, mode, duration_minutes, max_attempts, scoring_policy, source_exam_id, exam_json_key, settings_json, created_at)
           VALUES(?,?,?,?,?,?,?,?,?,?,?,?)""",
        (set_id, user["id"], req.title.strip() or "Đề tự tạo", req.description.strip(), req.mode, max(1, req.durationMinutes), max(0, req.maxAttempts), "highest", "", "", json.dumps(settings, ensure_ascii=False), now),
    )
    _save_exam_set_questions(db, user["id"], set_id, req.questions)
    db.commit()
    row = db.fetchone("SELECT * FROM exam_sets WHERE id = ?", (set_id,))
    return _load_set_with_questions(db, row)


@router.put("/exam-sets/{set_id}")
def update_self_exam_set(set_id: str, req: SelfExamSetIn, user: dict = Depends(require_user)):
    db = get_db()
    row = db.fetchone("SELECT * FROM exam_sets WHERE id = ?", (set_id,))
    if not row:
        raise HTTPException(404, "Không tìm thấy bộ đề")
    if row["owner_id"] != user["id"] and user.get("role") != "admin":
        raise HTTPException(403, "Bạn chỉ được chỉnh sửa bộ đề của mình")
    vis = req.visibility if req.visibility in ("private", "class", "public") else "private"
    if vis != "private" and not _is_staff(user):
        raise HTTPException(403, "Chỉ giáo viên hoặc quản trị viên mới được công khai hoặc giao đề cho lớp")
    old_settings = json.loads(row.get("settings_json") or "{}")
    content_kind = "practice" if any(q.qType == "excel_task" for q in req.questions) else "quiz"
    new_settings = {**old_settings, "visibility": vis, "isDraft": req.isDraft, "contentKind": content_kind}
    db.execute(
        """UPDATE exam_sets SET title=?, description=?, mode=?, duration_minutes=?, max_attempts=?, settings_json=?
           WHERE id=?""",
        (req.title.strip() or "Đề tự tạo", req.description.strip(), req.mode, max(1, req.durationMinutes), max(0, req.maxAttempts), json.dumps(new_settings, ensure_ascii=False), set_id),
    )
    _save_exam_set_questions(db, row["owner_id"], set_id, req.questions)
    db.commit()
    updated = db.fetchone("SELECT * FROM exam_sets WHERE id = ?", (set_id,))
    return _load_set_with_questions(db, updated)


@router.post("/exam-sets/{set_id}/duplicate")
def duplicate_self_exam_set(set_id: str, user: dict = Depends(require_user)):
    db = get_db()
    row = db.fetchone("SELECT * FROM exam_sets WHERE id = ?", (set_id,))
    if not row:
        raise HTTPException(404, "Không tìm thấy bộ đề")
    settings = json.loads(row.get("settings_json") or "{}")
    if row["owner_id"] != user["id"] and settings.get("visibility") != "public" and not _is_staff(user):
        raise HTTPException(403, "Không có quyền nhân bản bộ đề này")
    orig = _load_set_with_questions(db, row)
    new_id = "es_" + uuid.uuid4().hex[:10]
    now = _now_iso()
    new_settings = {**settings, "visibility": "private", "isDraft": False}
    db.execute(
        """INSERT INTO exam_sets(id, owner_id, title, description, mode, duration_minutes, max_attempts, scoring_policy, source_exam_id, exam_json_key, settings_json, created_at)
           VALUES(?,?,?,?,?,?,?,?,?,?,?,?)""",
        (new_id, user["id"], f"{orig['title']} (Bản sao)", orig["description"], orig["mode"], orig["durationMinutes"], orig["maxAttempts"], "highest", "", "", json.dumps(new_settings, ensure_ascii=False), now),
    )
    drafts = [QuestionDraftIn(title=q["title"], qType=q["qType"], topicTag=q["topicTag"], difficulty=q["difficulty"], points=q["points"], payload=q["payload"], graderSpec=q["graderSpec"]) for q in orig["questions"]]
    _save_exam_set_questions(db, user["id"], new_id, drafts)
    db.commit()
    return _load_set_with_questions(db, db.fetchone("SELECT * FROM exam_sets WHERE id = ?", (new_id,)))


@router.delete("/exam-sets/{set_id}")
def delete_self_exam_set(set_id: str, user: dict = Depends(require_user)):
    db = get_db()
    row = db.fetchone("SELECT * FROM exam_sets WHERE id = ?", (set_id,))
    if not row:
        raise HTTPException(404, "Không tìm thấy bộ đề")
    if row["owner_id"] != user["id"] and user.get("role") != "admin":
        raise HTTPException(403, "Bạn chỉ được xóa bộ đề của mình")
    db.execute("DELETE FROM exam_set_items WHERE exam_set_id = ?", (set_id,))
    db.execute("DELETE FROM exam_sets WHERE id = ?", (set_id,))
    db.commit()
    return {"ok": True}


@router.get("/questions")
def list_self_questions(topic: str = "", difficulty: str = "", qType: str = "", user: dict = Depends(require_user)):
    db = get_db()
    rows = db.fetchall("SELECT * FROM questions WHERE owner_id = ? ORDER BY updated_at DESC LIMIT 300", (user["id"],))
    out = []
    for r in rows:
        if topic and topic.lower() not in (r["topic_tag"] or "").lower():
            continue
        if difficulty and r["difficulty"] != difficulty:
            continue
        if qType and r["q_type"] != qType:
            continue
        out.append({
            "id": r["id"],
            "title": r["title"],
            "qType": r["q_type"],
            "topicTag": r["topic_tag"],
            "difficulty": r["difficulty"],
            "points": int(r["points"] or 100),
            "payload": json.loads(r["payload_json"] or "{}"),
            "graderSpec": json.loads(r["grader_spec_json"] or "{}"),
        })
    return out


class RandomMixIn(BaseModel):
    title: str = "Đề trộn ngẫu nhiên"
    topics: list[str] = Field(default_factory=list)
    difficulties: list[str] = Field(default_factory=list)
    count: int = 10
    mode: str = "practice"
    durationMinutes: int = 15


@router.post("/exam-sets/random-mix")
def create_random_mix_set(req: RandomMixIn, user: dict = Depends(require_user)):
    """Trộn đề ngẫu nhiên từ ngân hàng câu hỏi cá nhân theo chủ đề và độ khó."""
    db = get_db()
    rows = db.fetchall("SELECT * FROM questions WHERE owner_id = ?", (user["id"],))
    pool = []
    topics_lc = {t.strip().lower() for t in req.topics if t.strip()}
    diffs_lc = {d.strip().lower() for d in req.difficulties if d.strip()}
    for r in rows:
        if topics_lc and (r["topic_tag"] or "").strip().lower() not in topics_lc:
            continue
        if diffs_lc and (r["difficulty"] or "").strip().lower() not in diffs_lc:
            continue
        pool.append(r)
    if not pool:
        raise HTTPException(400, "Không có câu hỏi nào trong ngân hàng khớp chủ đề/độ khó đã chọn")
    picked = random.sample(pool, min(max(1, req.count), len(pool)))
    set_id = "es_" + uuid.uuid4().hex[:10]
    now = _now_iso()
    settings = {"visibility": "private", "isDraft": False, "contentKind": "practice" if any(r["q_type"] == "excel_task" for r in picked) else "quiz"}
    db.execute(
        """INSERT INTO exam_sets(id, owner_id, title, description, mode, duration_minutes, max_attempts, scoring_policy, source_exam_id, exam_json_key, settings_json, created_at)
           VALUES(?,?,?,?,?,?,?,?,?,?,?,?)""",
        (set_id, user["id"], req.title.strip() or "Đề trộn ngẫu nhiên", f"Trộn ngẫu nhiên {len(picked)} câu", req.mode, max(1, req.durationMinutes), 0, "highest", "", "", json.dumps(settings, ensure_ascii=False), now),
    )
    for idx, r in enumerate(picked):
        db.execute(
            "INSERT INTO exam_set_items(id, exam_set_id, question_id, order_index, points_override) VALUES(?,?,?,?,?)",
            ("esi_" + uuid.uuid4().hex[:10], set_id, r["id"], idx, int(r["points"] or 100)),
        )
    db.commit()
    return _load_set_with_questions(db, db.fetchone("SELECT * FROM exam_sets WHERE id = ?", (set_id,)))


# ---------------------------------------------------------------------------
# Bulk Import from Excel (.xlsx) with Row-Level Error Reporting (stdlib zipfile)
# ---------------------------------------------------------------------------
def _col_letter(idx_0: int) -> str:
    res = ""
    n = idx_0 + 1
    while n > 0:
        n, rem = divmod(n - 1, 26)
        res = chr(65 + rem) + res
    return res


def _build_simple_xlsx(sheet_name: str, rows: list[list[Any]]) -> bytes:
    row_xmls = []
    for r_idx, row in enumerate(rows, start=1):
        cells = []
        for c_idx, val in enumerate(row):
            ref = f"{_col_letter(c_idx)}{r_idx}"
            if isinstance(val, (int, float)) and not isinstance(val, bool):
                cells.append(f'<c r="{ref}"><v>{val}</v></c>')
            else:
                cells.append(f'<c r="{ref}" t="inlineStr"><is><t>{escape(str(val or ""))}</t></is></c>')
        row_xmls.append(f'<row r="{r_idx}">{"".join(cells)}</row>')
    sheet_xml = (
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
        '<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>'
        + "".join(row_xmls)
        + "</sheetData></worksheet>"
    )
    ct = (
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
        '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">'
        '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
        '<Default Extension="xml" ContentType="application/xml"/>'
        '<Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>'
        '<Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>'
        "</Types>"
    )
    rels = (
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
        '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">'
        '<Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>'
        "</Relationships>"
    )
    wb = (
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
        '<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">'
        f'<sheets><sheet name="{escape(sheet_name)}" sheetId="1" r:id="rId1"/></sheets></workbook>'
    )
    wb_rels = (
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
        '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">'
        '<Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>'
        "</Relationships>"
    )
    buf = io.BytesIO()
    with zipfile.ZipFile(buf, "w", zipfile.ZIP_DEFLATED) as z:
        z.writestr("[Content_Types].xml", ct)
        z.writestr("_rels/.rels", rels)
        z.writestr("xl/workbook.xml", wb)
        z.writestr("xl/_rels/workbook.xml.rels", wb_rels)
        z.writestr("xl/worksheets/sheet1.xml", sheet_xml)
    return buf.getvalue()


def _parse_xlsx_rows(raw: bytes) -> list[list[str]]:
    ns = {"s": "http://schemas.openxmlformats.org/spreadsheetml/2006/main"}
    with zipfile.ZipFile(io.BytesIO(raw)) as z:
        shared: list[str] = []
        if "xl/sharedStrings.xml" in z.namelist():
            root = ET.fromstring(z.read("xl/sharedStrings.xml"))
            for si in root.findall("s:si", ns):
                texts = [t.text or "" for t in si.findall(".//s:t", ns)]
                shared.append("".join(texts))
        sheet_names = sorted(n for n in z.namelist() if n.startswith("xl/worksheets/sheet") and n.endswith(".xml"))
        if not sheet_names:
            raise HTTPException(400, "File Excel không có trang tính nào")
        sroot = ET.fromstring(z.read(sheet_names[0]))
        out: list[list[str]] = []
        for row in sroot.findall(".//s:sheetData/s:row", ns):
            cells_map: dict[int, str] = {}
            max_col = -1
            for c in row.findall("s:c", ns):
                ref = c.attrib.get("r", "")
                col_str = "".join(ch for ch in ref if ch.isalpha()).upper()
                c_idx = 0
                for ch in col_str:
                    c_idx = c_idx * 26 + (ord(ch) - 64)
                c_idx = max(0, c_idx - 1) if col_str else (max_col + 1)
                t = c.attrib.get("t", "")
                val = ""
                if t == "s":
                    v = c.find("s:v", ns)
                    if v is not None and v.text and v.text.isdigit():
                        idx = int(v.text)
                        val = shared[idx] if idx < len(shared) else ""
                elif t == "inlineStr":
                    val = "".join(x.text or "" for x in c.findall(".//s:t", ns))
                else:
                    v = c.find("s:v", ns)
                    val = (v.text or "") if v is not None else ""
                cells_map[c_idx] = val.strip()
                max_col = max(max_col, c_idx)
            if max_col >= 0:
                out.append([cells_map.get(i, "") for i in range(max_col + 1)])
        return out


@router.get("/import-template.xlsx")
def download_import_template_xlsx(user: dict = Depends(require_user)):
    rows = [
        ["LoaiCau", "CauHoi", "DapAnA", "DapAnB", "DapAnC", "DapAnD", "DapAnDung", "ChuDe", "DoKho", "Diem", "GiaiThich"],
        ["mcq_single", "Hàm nào dùng để tính tổng trong Excel?", "SUM", "COUNT", "MIN", "MAX", "A", "Hàm cơ bản", "easy", 100, "SUM dùng để tính tổng các ô số."],
        ["mcq_multi", "Chọn các hàm có điều kiện:", "SUMIF", "COUNTIFS", "AVERAGE", "SUMIFS", "A,B,D", "Hàm điều kiện", "medium", 100, "SUMIF, COUNTIFS, SUMIFS đều nhận điều kiện."],
        ["short_text", "Nhập tên hàm đếm ô không rỗng:", "", "", "", "", "COUNTA|=COUNTA", "Hàm thống kê", "easy", 100, "COUNTA đếm mọi ô không rỗng."],
        ["order", "Sắp xếp các bước tạo bảng Excel Table:", "Chọn ô trong vùng dữ liệu", "Nhấn Ctrl+T", "Kiểm tra vùng chọn", "Nhấn OK", "1,2,3,4", "Bảng dữ liệu", "medium", 100, "Nhấn Ctrl+T trong vùng dữ liệu rồi OK."],
    ]
    raw = _build_simple_xlsx("MauCauHoi", rows)
    return Response(
        content=raw,
        media_type="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        headers={"Content-Disposition": 'attachment; filename="excelpractice-mau-nhap-cau-hoi.xlsx"'},
    )


@router.post("/import-xlsx")
async def import_questions_from_xlsx(file: UploadFile = File(...), user: dict = Depends(require_user)):
    """Nhập hàng loạt câu hỏi từ file Excel (.xlsx) hoặc CSV, báo lỗi chi tiết theo từng dòng."""
    raw = await file.read()
    fname = (file.filename or "").lower()
    if fname.endswith(".csv"):
        text = raw.decode("utf-8-sig", errors="replace")
        rows = list(csv.reader(io.StringIO(text)))
    elif raw.startswith(b"PK"):
        rows = _parse_xlsx_rows(raw)
    else:
        raise HTTPException(400, "Chỉ hỗ trợ file Excel (.xlsx) hoặc .csv theo mẫu")

    if len(rows) < 2:
        raise HTTPException(400, "File chưa có dữ liệu câu hỏi (cần ít nhất 1 dòng tiêu đề và 1 dòng dữ liệu)")

    imported: list[dict[str, Any]] = []
    row_errors: list[dict[str, Any]] = []
    letter_to_idx = {"A": 0, "B": 1, "C": 2, "D": 3}

    for r_num, row in enumerate(rows[1:], start=2):
        padded = row + [""] * max(0, 11 - len(row))
        q_type, prompt, a, b, c, d, ans_raw, topic, diff, pts_s, exp = [x.strip() for x in padded[:11]]
        if not any(padded[:7]):
            continue
        q_type = q_type or "mcq_single"
        if q_type not in ("mcq_single", "mcq_multi", "short_text", "order"):
            row_errors.append({"row": r_num, "field": "LoaiCau", "message": f"Loại câu '{q_type}' không hợp lệ (dùng mcq_single, mcq_multi, short_text, order)"})
            continue
        if not prompt:
            row_errors.append({"row": r_num, "field": "CauHoi", "message": "Thiếu nội dung câu hỏi"})
            continue
        try:
            pts = int(float(pts_s)) if pts_s else 100
        except ValueError:
            row_errors.append({"row": r_num, "field": "Diem", "message": f"Điểm '{pts_s}' không phải số"})
            continue
        diff = diff.lower() if diff.lower() in ("easy", "medium", "hard") else "medium"

        payload: dict[str, Any] = {"prompt": prompt, "explanation": exp}
        if q_type in ("mcq_single", "mcq_multi"):
            opts = [x for x in (a, b, c, d) if x]
            if len(opts) < 2:
                row_errors.append({"row": r_num, "field": "DapAnA-D", "message": "Cần ít nhất 2 phương án trả lời"})
                continue
            tokens = [t.strip().upper() for t in ans_raw.replace(";", ",").split(",") if t.strip()]
            indices = [letter_to_idx[t] for t in tokens if t in letter_to_idx and letter_to_idx[t] < len(opts)]
            if not indices:
                row_errors.append({"row": r_num, "field": "DapAnDung", "message": "Đáp án đúng phải là A, B, C hoặc D (nhiều đáp án cách nhau dấu phẩy)"})
                continue
            payload["options"] = opts
            payload["correctIndices"] = indices[:1] if q_type == "mcq_single" else sorted(set(indices))
        elif q_type == "short_text":
            accepted = [t.strip() for t in ans_raw.split("|") if t.strip()]
            if not accepted:
                row_errors.append({"row": r_num, "field": "DapAnDung", "message": "Thiếu đáp án chấp nhận cho câu trả lời ngắn"})
                continue
            payload["acceptedAnswers"] = accepted
            payload["caseSensitive"] = False
        elif q_type == "order":
            items = [x for x in (a, b, c, d) if x]
            if len(items) < 2:
                row_errors.append({"row": r_num, "field": "DapAnA-D", "message": "Câu sắp xếp cần ít nhất 2 mục"})
                continue
            payload["items"] = items
            payload["correctOrder"] = list(items)

        imported.append({
            "title": prompt[:80],
            "qType": q_type,
            "topicTag": topic,
            "difficulty": diff,
            "points": pts,
            "payload": payload,
        })

    return {"ok": True, "imported": imported, "rowErrors": row_errors, "totalRows": len(rows) - 1}


# ---------------------------------------------------------------------------
# Self-Taking Attempts & "Retry Wrong Questions" ("Làm lại câu sai")
# ---------------------------------------------------------------------------
class StartSelfAttemptIn(BaseModel):
    examSetId: str
    mode: str = ""  # practice | exam (defaults to exam set mode)
    wrongOnlyFromAttemptId: str = ""


@router.post("/attempts/start")
def start_self_attempt(req: StartSelfAttemptIn, user: dict = Depends(require_user)):
    db = get_db()
    row = db.fetchone("SELECT * FROM exam_sets WHERE id = ?", (req.examSetId,))
    if not row:
        raise HTTPException(404, "Không tìm thấy bộ đề")
    settings = json.loads(row.get("settings_json") or "{}")
    if row["owner_id"] != user["id"] and settings.get("visibility") != "public" and not _is_staff(user):
        raise HTTPException(403, "Bạn không có quyền làm bộ đề riêng tư này")

    max_att = int(row["max_attempts"] or 0)
    if max_att > 0 and not req.wrongOnlyFromAttemptId:
        used = db.fetchone(
            "SELECT COUNT(*) AS n FROM self_attempts WHERE user_id = ? AND exam_set_id = ? AND status = 'submitted'",
            (user["id"], req.examSetId),
        )["n"]
        if used >= max_att:
            raise HTTPException(403, f"Bạn đã làm hết {max_att} lượt cho bộ đề này")

    full_set = _load_set_with_questions(db, row)
    qs = full_set["questions"]
    if not qs:
        raise HTTPException(400, "Bộ đề chưa có câu hỏi nào")

    if req.wrongOnlyFromAttemptId:
        prev = db.fetchone("SELECT * FROM self_attempts WHERE id = ? AND user_id = ?", (req.wrongOnlyFromAttemptId, user["id"]))
        if not prev:
            raise HTTPException(404, "Không tìm thấy lần làm bài trước")
        prev_results = json.loads(prev["results_json"] or "[]")
        wrong_ids = {r["questionId"] for r in prev_results if not r.get("isCorrect")}
        qs = [q for q in qs if q["id"] in wrong_ids]
        if not qs:
            raise HTTPException(400, "Bạn đã làm đúng tất cả câu ở lần trước!")

    att_id = "sa_" + uuid.uuid4().hex[:10]
    mode = req.mode if req.mode in ("practice", "exam") else (row["mode"] if row["mode"] in ("practice", "exam") else "practice")
    time_limit_sec = max(60, int(row["duration_minutes"] or 15) * 60)
    now = _now_iso()
    db.execute(
        """INSERT INTO self_attempts(id, user_id, exam_set_id, exam_title, mode, status, question_ids_json, answers_json, results_json, score, max_score, correct_count, total_count, time_limit_sec, started_at, submitted_at)
           VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)""",
        (att_id, user["id"], row["id"], row["title"], mode, "in_progress", json.dumps([q["id"] for q in qs]), "{}", "[]", 0, sum(q["points"] for q in qs), 0, len(qs), time_limit_sec, now, ""),
    )
    db.commit()
    sanitized = [sanitize_question_for_client(q, i, len(qs)) for i, q in enumerate(qs)]
    return {
        "attemptId": att_id,
        "examSetId": row["id"],
        "examTitle": row["title"],
        "mode": mode,
        "timeLimitSec": time_limit_sec,
        "startedAt": now,
        "questions": sanitized,
    }


class SubmitSelfAttemptIn(BaseModel):
    answers: dict[str, Any] = Field(default_factory=dict)  # { questionId: answerPayload }


@router.post("/attempts/{attempt_id}/submit")
def submit_self_attempt(attempt_id: str, req: SubmitSelfAttemptIn, user: dict = Depends(require_user)):
    db = get_db()
    att = db.fetchone("SELECT * FROM self_attempts WHERE id = ? AND user_id = ?", (attempt_id, user["id"]))
    if not att:
        raise HTTPException(404, "Không tìm thấy lượt làm bài")
    if att["status"] == "submitted":
        raise HTTPException(409, "Lượt làm bài này đã được nộp rồi")

    q_ids: list[str] = json.loads(att["question_ids_json"] or "[]")
    results: list[dict[str, Any]] = []
    total_score = 0
    max_score = 0
    correct_count = 0

    for idx, qid in enumerate(q_ids):
        qrow = db.fetchone("SELECT * FROM questions WHERE id = ?", (qid,))
        if not qrow:
            continue
        q_obj = {
            "id": qrow["id"],
            "title": qrow["title"],
            "qType": qrow["q_type"],
            "points": int(qrow["points"] or 100),
            "payload": json.loads(qrow["payload_json"] or "{}"),
            "graderSpec": json.loads(qrow["grader_spec_json"] or "{}"),
        }
        max_score += q_obj["points"]
        user_ans = req.answers.get(qid) or req.answers.get(str(idx)) or {}
        if q_obj["qType"] == "excel_task":
            # Nếu đã nộp kèm kết quả chấm từ endpoint excel hoặc chưa làm
            is_ok = bool(user_ans.get("_gradedCorrect", False))
            passed_c = int(user_ans.get("_criteriaPassed", 1 if is_ok else 0))
            total_c = max(1, int(user_ans.get("_criteriaTotal", 1)))
        else:
            is_ok, passed_c, total_c = grade_quiz_answer(q_obj, user_ans)
        earned = round(q_obj["points"] * (passed_c / max(1, total_c))) if (is_ok or passed_c > 0) else 0
        if is_ok:
            correct_count += 1
        total_score += earned
        results.append({
            "questionId": qid,
            "index": idx,
            "title": q_obj["title"],
            "qType": q_obj["qType"],
            "prompt": q_obj["payload"].get("prompt") or q_obj["title"],
            "options": q_obj["payload"].get("options"),
            "userAnswer": user_ans,
            "isCorrect": is_ok,
            "pointsAwarded": earned,
            "maxPoints": q_obj["points"],
            "reveal": reveal_payload(q_obj),
        })

    now = _now_iso()
    db.execute(
        """UPDATE self_attempts SET status='submitted', answers_json=?, results_json=?, score=?, max_score=?, correct_count=?, total_count=?, submitted_at=?
           WHERE id=?""",
        (json.dumps(req.answers, ensure_ascii=False), json.dumps(results, ensure_ascii=False), total_score, max_score, correct_count, len(results), now, attempt_id),
    )
    db.commit()
    return {
        "attemptId": attempt_id,
        "examSetId": att["exam_set_id"],
        "examTitle": att["exam_title"],
        "mode": att["mode"],
        "score": total_score,
        "maxScore": max_score,
        "correctCount": correct_count,
        "totalCount": len(results),
        "wrongCount": len(results) - correct_count,
        "submittedAt": now,
        "results": results,
    }


@router.get("/attempts")
def list_self_attempts(user: dict = Depends(require_user)):
    db = get_db()
    rows = db.fetchall(
        "SELECT id, exam_set_id, exam_title, mode, status, score, max_score, correct_count, total_count, started_at, submitted_at FROM self_attempts WHERE user_id = ? ORDER BY started_at DESC LIMIT 50",
        (user["id"],),
    )
    return rows


@router.get("/attempts/{attempt_id}")
def get_self_attempt_detail(attempt_id: str, user: dict = Depends(require_user)):
    db = get_db()
    att = db.fetchone("SELECT * FROM self_attempts WHERE id = ? AND user_id = ?", (attempt_id, user["id"]))
    if not att:
        raise HTTPException(404, "Không tìm thấy lượt làm bài")
    return {
        "attemptId": att["id"],
        "examSetId": att["exam_set_id"],
        "examTitle": att["exam_title"],
        "mode": att["mode"],
        "status": att["status"],
        "score": att["score"],
        "maxScore": att["max_score"],
        "correctCount": att["correct_count"],
        "totalCount": att["total_count"],
        "wrongCount": int(att["total_count"]) - int(att["correct_count"]),
        "startedAt": att["started_at"],
        "submittedAt": att["submitted_at"],
        "results": json.loads(att["results_json"] or "[]"),
    }
