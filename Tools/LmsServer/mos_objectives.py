"""Official Microsoft MOS Skills Measured catalog (MO-210 Excel, MO-110 Word, MO-310 PowerPoint)
plus canonical metric formulas and objective normalization (backward-compatible with legacy string objectives).
"""
from __future__ import annotations

import re
from typing import Any

# Target pace for standard 50-minute (~35-task) MOS exams: ~85.7s/task
DEFAULT_TARGET_SEC_PER_TASK = 86
IDLE_CLAMP_SECONDS = 300  # Exclude idle gaps > 5 minutes per task
MASTERY_MIN_SAMPLES = 3
WEAK_MASTERY_THRESHOLD = 0.60
RECENCY_DECAY = 0.70

METRIC_DEFINITIONS: dict[str, dict[str, str]] = {
    "accuracy": {
        "nameVi": "Độ chính xác",
        "nameEn": "Accuracy",
        "formula": "Tổng điểm đạt / Tổng điểm tối đa",
    },
    "fullPassTask": {
        "nameVi": "Câu đúng hoàn toàn",
        "nameEn": "Full-pass Task",
        "formula": "Đạt toàn bộ tiêu chí (check) của câu hỏi",
    },
    "avgTimePerTask": {
        "nameVi": "Thời gian trung bình / câu",
        "nameEn": "Average Time / Task",
        "formula": "Tổng thời gian làm bài chủ động (trừ lúc nghỉ > 5 phút) / Số câu đã làm; so với mục tiêu ~86 giây/câu (đề 50 phút / 35 câu)",
    },
    "mastery": {
        "nameVi": "Mức nắm vững theo mục tiêu",
        "nameEn": "Objective Mastery",
        "formula": "Trung bình có trọng số giảm dần theo thời gian (w_k = 0.7^k, lần gần nhất nặng nhất); cần tối thiểu 3 câu để kết luận",
    },
    "weakTopic": {
        "nameVi": "Chủ đề yếu",
        "nameEn": "Weak Objective",
        "formula": "Mục tiêu đã làm >= 3 câu và mức nắm vững < 60%",
    },
    "gapTopic": {
        "nameVi": "Phần còn hổng",
        "nameEn": "Coverage Gap",
        "formula": "Mục tiêu chưa làm hoặc làm ít hơn 3 câu",
    },
}

# Official Microsoft 365 Apps Associate Skills Measured (MO-210, MO-110, MO-310)
OFFICIAL_MOS_OBJECTIVES: list[dict[str, str]] = [
    # --- MO-210: Microsoft Excel (Microsoft 365 Apps) ---
    {"id": "MO210.1.1", "app": "excel", "exam_code": "MO-210", "domain": "1. Manage Worksheets and Workbooks", "name_en": "Import data into workbooks", "name_vi": "Nhập dữ liệu từ tệp văn bản/CSV vào sổ làm việc"},
    {"id": "MO210.1.2", "app": "excel", "exam_code": "MO-210", "domain": "1. Manage Worksheets and Workbooks", "name_en": "Navigate within workbooks", "name_vi": "Điều hướng, tìm kiếm, siêu liên kết & vùng đặt tên"},
    {"id": "MO210.1.3", "app": "excel", "exam_code": "MO-210", "domain": "1. Manage Worksheets and Workbooks", "name_en": "Format worksheets and workbooks", "name_vi": "Định dạng trang tính, thiết lập trang in, Header/Footer"},
    {"id": "MO210.1.4", "app": "excel", "exam_code": "MO-210", "domain": "1. Manage Worksheets and Workbooks", "name_en": "Customize options and views", "name_vi": "Tùy chỉnh chế độ xem, Freeze Panes, thuộc tính tệp"},
    {"id": "MO210.1.5", "app": "excel", "exam_code": "MO-210", "domain": "1. Manage Worksheets and Workbooks", "name_en": "Configure content for collaboration", "name_vi": "Thiết lập vùng in, kiểm tra trợ năng & xuất tệp"},

    {"id": "MO210.2.1", "app": "excel", "exam_code": "MO-210", "domain": "2. Manage Data Cells and Ranges", "name_en": "Manipulate data in worksheets", "name_vi": "Dán đặc biệt, AutoFill, chèn/xóa hàng cột & ô"},
    {"id": "MO210.2.2", "app": "excel", "exam_code": "MO-210", "domain": "2. Manage Data Cells and Ranges", "name_en": "Format cells and ranges", "name_vi": "Gộp ô, căn lề, Wrap Text, định dạng số & Cell Styles"},
    {"id": "MO210.2.3", "app": "excel", "exam_code": "MO-210", "domain": "2. Manage Data Cells and Ranges", "name_en": "Define and reference named ranges", "name_vi": "Đặt tên vùng (Named Ranges) và tham chiếu"},
    {"id": "MO210.2.4", "app": "excel", "exam_code": "MO-210", "domain": "2. Manage Data Cells and Ranges", "name_en": "Summarize data visually", "name_vi": "Sparklines và Định dạng có điều kiện (Conditional Formatting)"},

    {"id": "MO210.3.1", "app": "excel", "exam_code": "MO-210", "domain": "3. Manage Tables and Table Data", "name_en": "Create and format tables", "name_vi": "Tạo bảng (Table), Table Style và chuyển về vùng thường"},
    {"id": "MO210.3.2", "app": "excel", "exam_code": "MO-210", "domain": "3. Manage Tables and Table Data", "name_en": "Modify tables", "name_vi": "Thêm/xóa dòng cột bảng, Banded Rows, Total Row"},
    {"id": "MO210.3.3", "app": "excel", "exam_code": "MO-210", "domain": "3. Manage Tables and Table Data", "name_en": "Filter and sort table data", "name_vi": "Lọc và sắp xếp dữ liệu đa cấp trong bảng"},

    {"id": "MO210.4.1", "app": "excel", "exam_code": "MO-210", "domain": "4. Perform Operations by using Formulas and Functions", "name_en": "Insert references", "name_vi": "Tham chiếu tương đối, tuyệt đối, hỗn hợp & tham chiếu bảng"},
    {"id": "MO210.4.2", "app": "excel", "exam_code": "MO-210", "domain": "4. Perform Operations by using Formulas and Functions", "name_en": "Calculate and transform datas", "name_vi": "Hàm tính toán cơ bản (AVERAGE, MAX, MIN, SUM, COUNT)"},
    {"id": "MO210.4.3", "app": "excel", "exam_code": "MO-210", "domain": "4. Perform Operations by using Formulas and Functions", "name_en": "Format and modify text", "name_vi": "Hàm xử lý chuỗi (LEFT, RIGHT, MID, UPPER, LOWER, LEN, CONCAT, TEXTJOIN)"},
    {"id": "MO210.4.4", "app": "excel", "exam_code": "MO-210", "domain": "4. Perform Operations by using Formulas and Functions", "name_en": "Perform conditional operations", "name_vi": "Hàm điều kiện & tra cứu (IF, SUMIF/S, COUNTIF/S, AVERAGEIF/S, XLOOKUP/VLOOKUP)"},

    {"id": "MO210.5.1", "app": "excel", "exam_code": "MO-210", "domain": "5. Manage Charts", "name_en": "Create charts", "name_vi": "Tạo biểu đồ và chọn chuỗi dữ liệu"},
    {"id": "MO210.5.2", "app": "excel", "exam_code": "MO-210", "domain": "5. Manage Charts", "name_en": "Modify charts", "name_vi": "Thêm chuỗi dữ liệu, đổi hàng/cột, di chuyển biểu đồ"},
    {"id": "MO210.5.3", "app": "excel", "exam_code": "MO-210", "domain": "5. Manage Charts", "name_en": "Format charts", "name_vi": "Tiêu đề, chú giải, Data Labels, Chart Style, Quick Layout & Alt Text"},

    # --- MO-110: Microsoft Word (Microsoft 365 Apps) ---
    {"id": "MO110.1.1", "app": "word", "exam_code": "MO-110", "domain": "1. Manage Documents", "name_en": "Navigate within documents", "name_vi": "Điều hướng tài liệu, Bookmark, Hyperlink & Go To"},
    {"id": "MO110.1.2", "app": "word", "exam_code": "MO-110", "domain": "1. Manage Documents", "name_en": "Format documents", "name_vi": "Thiết lập trang, lề, hướng giấy, Header/Footer & Watermark"},
    {"id": "MO110.1.3", "app": "word", "exam_code": "MO-110", "domain": "1. Manage Documents", "name_en": "Save and share documents", "name_vi": "Lưu định dạng tệp, thuộc tính tài liệu & kiểm tra trợ năng"},

    {"id": "MO110.2.1", "app": "word", "exam_code": "MO-110", "domain": "2. Insert and Format Text, Paragraphs, and Sections", "name_en": "Insert text and paragraphs", "name_vi": "Tìm & thay thế, chèn ký tự đặc biệt & tệp văn bản"},
    {"id": "MO110.2.2", "app": "word", "exam_code": "MO-110", "domain": "2. Insert and Format Text, Paragraphs, and Sections", "name_en": "Format text and paragraphs", "name_vi": "Định dạng phông chữ, đoạn văn, giãn dòng, Style & Clear Formatting"},
    {"id": "MO110.2.3", "app": "word", "exam_code": "MO-110", "domain": "2. Insert and Format Text, Paragraphs, and Sections", "name_en": "Create and configure document sections", "name_vi": "Chia cột, ngắt trang & ngắt Section (Section Breaks)"},

    {"id": "MO110.3.1", "app": "word", "exam_code": "MO-110", "domain": "3. Manage Tables and Lists", "name_en": "Create tables", "name_vi": "Tạo bảng, chuyển đổi văn bản ↔ bảng"},
    {"id": "MO110.3.2", "app": "word", "exam_code": "MO-110", "domain": "3. Manage Tables and Lists", "name_en": "Modify tables", "name_vi": "Sắp xếp bảng, gộp/tách ô, lặp dòng tiêu đề & AutoFit"},
    {"id": "MO110.3.3", "app": "word", "exam_code": "MO-110", "domain": "3. Manage Tables and Lists", "name_en": "Create and modify lists", "name_vi": "Danh sách đánh dấu (Bullets), đánh số & danh sách đa cấp"},

    {"id": "MO110.4.1", "app": "word", "exam_code": "MO-110", "domain": "4. Create and Manage References", "name_en": "Create and manage reference elements", "name_vi": "Chú thích chân trang (Footnote/Endnote) & Trích dẫn (Citations)"},
    {"id": "MO110.4.2", "app": "word", "exam_code": "MO-110", "domain": "4. Create and Manage References", "name_en": "Create and manage reference tables", "name_vi": "Mục lục tự động (Table of Contents) & Tài liệu tham khảo"},

    {"id": "MO110.5.1", "app": "word", "exam_code": "MO-110", "domain": "5. Insert and Format Graphic Elements", "name_en": "Insert illustrations and text boxes", "name_vi": "Chèn hình ảnh, Shapes, SmartArt, Text Box & 3D Models"},
    {"id": "MO110.5.2", "app": "word", "exam_code": "MO-110", "domain": "5. Insert and Format Graphic Elements", "name_en": "Format illustrations and text boxes", "name_vi": "Hiệu ứng ảnh, Wrap Text, vị trí & Alt Text"},

    {"id": "MO110.6.1", "app": "word", "exam_code": "MO-110", "domain": "6. Manage Document Collaboration", "name_en": "Add and manage comments", "name_vi": "Thêm, phản hồi, giải quyết và xóa bình luận (Comments)"},
    {"id": "MO110.6.2", "app": "word", "exam_code": "MO-110", "domain": "6. Manage Document Collaboration", "name_en": "Manage change tracking", "name_vi": "Theo dõi thay đổi (Track Changes), chấp nhận/từ chối sửa đổi"},

    # --- MO-310: Microsoft PowerPoint (Microsoft 365 Apps) ---
    {"id": "MO310.1.1", "app": "powerpoint", "exam_code": "MO-310", "domain": "1. Manage Presentations", "name_en": "Modify slide masters, handout masters, and note masters", "name_vi": "Chỉnh sửa Slide Master, Handout Master & Notes Master"},
    {"id": "MO310.1.2", "app": "powerpoint", "exam_code": "MO-310", "domain": "1. Manage Presentations", "name_en": "Change presentation options and views", "name_vi": "Kích thước slide (16:9), chế độ xem & thuộc tính tệp"},
    {"id": "MO310.1.3", "app": "powerpoint", "exam_code": "MO-310", "domain": "1. Manage Presentations", "name_en": "Configure print settings and slide shows", "name_vi": "Thiết lập in ấn, Custom Slide Show & Presenter View"},

    {"id": "MO310.2.1", "app": "powerpoint", "exam_code": "MO-310", "domain": "2. Manage Slides", "name_en": "Insert slides", "name_vi": "Chèn slide từ Outline, nhân bản & tái sử dụng slide"},
    {"id": "MO310.2.2", "app": "powerpoint", "exam_code": "MO-310", "domain": "2. Manage Slides", "name_en": "Modify slides", "name_vi": "Ẩn/hiện slide, đổi Layout, nền slide & Header/Footer"},
    {"id": "MO310.2.3", "app": "powerpoint", "exam_code": "MO-310", "domain": "2. Manage Slides", "name_en": "Order and group slides", "name_vi": "Tạo Section, đổi tên Section & sắp xếp thứ tự slide"},

    {"id": "MO310.3.1", "app": "powerpoint", "exam_code": "MO-310", "domain": "3. Insert and Format Text, Shapes, and Images", "name_en": "Format text", "name_vi": "Định dạng văn bản, chia cột, danh sách & liên kết"},
    {"id": "MO310.3.2", "app": "powerpoint", "exam_code": "MO-310", "domain": "3. Insert and Format Text, Shapes, and Images", "name_en": "Insert and format images and shapes", "name_vi": "Chèn & cắt ảnh, căn chỉnh, nhóm đối tượng (Group) & Alt Text"},

    {"id": "MO310.4.1", "app": "powerpoint", "exam_code": "MO-310", "domain": "4. Insert Tables, Charts, SmartArt, 3D Models, and Media", "name_en": "Insert and format tables and charts", "name_vi": "Chèn & định dạng bảng, biểu đồ dữ liệu trên slide"},
    {"id": "MO310.4.2", "app": "powerpoint", "exam_code": "MO-310", "domain": "4. Insert Tables, Charts, SmartArt, 3D Models, and Media", "name_en": "Insert and format SmartArt, 3D models, and media", "name_vi": "SmartArt, mô hình 3D, chèn âm thanh/video & tùy chọn phát"},

    {"id": "MO310.5.1", "app": "powerpoint", "exam_code": "MO-310", "domain": "5. Apply Transitions and Animations", "name_en": "Apply and configure slide transitions", "name_vi": "Áp dụng hiệu ứng chuyển cảnh (Transition), hướng & thời lượng"},
    {"id": "MO310.5.2", "app": "powerpoint", "exam_code": "MO-310", "domain": "5. Apply Transitions and Animations", "name_en": "Animate slide content", "name_vi": "Áp dụng Animation (Entrance/Emphasis/Exit), Motion Path"},
    {"id": "MO310.5.3", "app": "powerpoint", "exam_code": "MO-310", "domain": "5. Apply Transitions and Animations", "name_en": "Set timing for transitions and animations", "name_vi": "Thiết lập thứ tự, Trigger, Delay & Duration cho hiệu ứng"},
]

_OBJ_BY_ID: dict[str, dict[str, str]] = {o["id"]: o for o in OFFICIAL_MOS_OBJECTIVES}


def seed_mos_objectives(db) -> int:
    """Idempotently seed official MO-210, MO-110, MO-310 objectives into mos_objectives."""
    inserted = 0
    for o in OFFICIAL_MOS_OBJECTIVES:
        exists = db.fetchone("SELECT id FROM mos_objectives WHERE id = ?", (o["id"],))
        if not exists:
            domain_num = o["domain"].split(".", 1)[0].strip()
            domain_code = f"D{domain_num}" if domain_num.isdigit() else "D0"
            obj_code = o["id"].split(".", 1)[1] if "." in o["id"] else o["id"]
            db.execute(
                """INSERT INTO mos_objectives(id, app, exam_code, domain_code, domain_title, objective_code, title_vi, title_en, weight)
                   VALUES(?, ?, ?, ?, ?, ?, ?, ?, 1.0)""",
                (o["id"], o["app"], o["exam_code"], domain_code, o["domain"], obj_code, o["name_vi"], o["name_en"]),
            )
            inserted += 1
    db.commit()
    return inserted


def normalize_objective(raw: Any, app: str = "excel") -> dict[str, str]:
    """Normalize either a legacy string objective (e.g. '2.1.1 Paste data') or a new structured dict
    into a canonical {app, examCode, domain, objectiveId, name} object.
    """
    app_norm = (app or "excel").strip().lower()
    prefix = {"excel": "MO210", "word": "MO110", "powerpoint": "MO310"}.get(app_norm, "MO210")
    exam_code = {"excel": "MO-210", "word": "MO-110", "powerpoint": "MO-310"}.get(app_norm, "MO-210")

    if isinstance(raw, dict):
        oid = str(raw.get("objectiveId") or raw.get("id") or "").strip().upper()
        if oid in _OBJ_BY_ID:
            ref = _OBJ_BY_ID[oid]
            return {
                "app": ref["app"],
                "examCode": ref["exam_code"],
                "domain": ref["domain"],
                "objectiveId": ref["id"],
                "name": str(raw.get("name") or ref["name_vi"]),
            }
        return {
            "app": str(raw.get("app") or app_norm),
            "examCode": str(raw.get("examCode") or exam_code),
            "domain": str(raw.get("domain") or ""),
            "objectiveId": oid,
            "name": str(raw.get("name") or ""),
        }

    text = str(raw or "").strip()
    if not text:
        return {"app": app_norm, "examCode": exam_code, "domain": "", "objectiveId": "", "name": ""}

    # Match explicit objective ID like MO210.2.1 or numeric prefix like 2.1 / 4.2.3
    m_full = re.search(r"(MO(?:110|210|310)\.\d+\.\d+)", text, re.IGNORECASE)
    if m_full:
        oid = m_full.group(1).upper()
        if oid in _OBJ_BY_ID:
            ref = _OBJ_BY_ID[oid]
            return {"app": ref["app"], "examCode": ref["exam_code"], "domain": ref["domain"], "objectiveId": ref["id"], "name": ref["name_vi"]}

    m_num = re.match(r"^\s*(\d+)\.(\d+)", text)
    if m_num:
        cand = f"{prefix}.{m_num.group(1)}.{m_num.group(2)}"
        if cand in _OBJ_BY_ID:
            ref = _OBJ_BY_ID[cand]
            return {"app": ref["app"], "examCode": ref["exam_code"], "domain": ref["domain"], "objectiveId": ref["id"], "name": ref["name_vi"]}

    # Keyword heuristic fallback for legacy free-text objectives
    low = text.lower()
    if app_norm == "excel":
        if any(k in low for k in ("chart", "biểu đồ", "bieu do")):
            oid = "MO210.5.3"
        elif any(k in low for k in ("table", "bảng", "bang", "filter", "sort")):
            oid = "MO210.3.1"
        elif any(k in low for k in ("sumif", "countif", "if(", "xlookup", "vlookup", "điều kiện")):
            oid = "MO210.4.4"
        elif any(k in low for k in ("left", "right", "mid", "concat", "text", "chuỗi")):
            oid = "MO210.4.3"
        elif any(k in low for k in ("formula", "sum", "average", "max", "min", "hàm", "công thức")):
            oid = "MO210.4.2"
        elif any(k in low for k in ("sparkline", "conditional", "có điều kiện")):
            oid = "MO210.2.4"
        elif any(k in low for k in ("format", "merge", "wrap", "định dạng", "number")):
            oid = "MO210.2.2"
        elif any(k in low for k in ("print", "header", "footer", "freeze", "page", "in")):
            oid = "MO210.1.3"
        elif any(k in low for k in ("import", "csv", "txt")):
            oid = "MO210.1.1"
        else:
            oid = "MO210.2.1"
        ref = _OBJ_BY_ID[oid]
        return {"app": ref["app"], "examCode": ref["exam_code"], "domain": ref["domain"], "objectiveId": ref["id"], "name": ref["name_vi"]}

    return {"app": app_norm, "examCode": exam_code, "domain": "", "objectiveId": "", "name": text}


def clamp_active_duration(raw_seconds: float | int) -> int:
    """Exclude idle gaps > 5 minutes (300s) per task."""
    val = int(max(0, round(float(raw_seconds or 0))))
    return min(val, IDLE_CLAMP_SECONDS)


def compute_recency_weighted_mastery(task_ratios_newest_first: list[float]) -> dict[str, Any]:
    """Compute recency-weighted mastery (w_k = 0.7^k, newest first).
    Requires >= 3 tasks for conclusive classification:
      - sampleCount < 3 -> isGap = True, isWeak = False
      - sampleCount >= 3 and mastery < 0.60 -> isWeak = True
    """
    n = len(task_ratios_newest_first)
    if n == 0:
        return {
            "sampleCount": 0,
            "masteryScore": 0.0,
            "conclusive": False,
            "isWeak": False,
            "isGap": True,
        }
    weighted_sum = 0.0
    weight_total = 0.0
    for idx, ratio in enumerate(task_ratios_newest_first):
        w = RECENCY_DECAY ** idx
        clamped = max(0.0, min(1.0, float(ratio)))
        weighted_sum += clamped * w
        weight_total += w
    mastery = round(weighted_sum / weight_total, 4) if weight_total > 0 else 0.0
    conclusive = n >= MASTERY_MIN_SAMPLES
    return {
        "sampleCount": n,
        "masteryScore": mastery,
        "conclusive": conclusive,
        "isWeak": conclusive and mastery < WEAK_MASTERY_THRESHOLD,
        "isGap": not conclusive,
    }
