"""Seed script for separated 10-question Live Quiz and 10-question Excel Practice Live sets + rooms.

Run from Tools/LmsServer:
    python seed_excel_practice_live.py
"""
import json
import os
import sys
import uuid
from datetime import datetime, timezone
from pathlib import Path

SERVER_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(SERVER_DIR))
os.environ.setdefault("LMS_DATA", str(SERVER_DIR / "data"))

from db import get_db  # noqa: E402
from live_engine import create_room  # noqa: E402


def build_quiz_questions() -> list[dict]:
    return [
        {
            "id": "q_lq_01",
            "title": "Hàm tìm kiếm theo chiều dọc",
            "q_type": "mcq_single",
            "topic_tag": "Hàm dò tìm",
            "difficulty": "easy",
            "points": 1000,
            "payload": {
                "prompt": "Hàm nào trong Excel tìm kiếm giá trị ở cột đầu tiên và trả về giá trị tương ứng theo chiều dọc?",
                "options": ["VLOOKUP", "HLOOKUP", "INDEX", "TRANSPOSE"],
                "correctIndices": [0],
                "explanation": "VLOOKUP (Vertical Lookup) dò theo cột dọc đầu tiên của table_array.",
            },
        },
        {
            "id": "q_lq_02",
            "title": "Tham chiếu tuyệt đối $A$1",
            "q_type": "true_false",
            "topic_tag": "Tham chiếu ô",
            "difficulty": "easy",
            "points": 1000,
            "payload": {
                "prompt": "Đúng hay Sai: Tham chiếu $A$1 là tham chiếu tuyệt đối (cố định cả cột A và hàng 1).",
                "options": ["Đúng", "Sai"],
                "correctIndices": [0],
                "explanation": "Dấu $ trước cả cột ($A) và hàng ($1) khóa cố định tọa độ ô khi sao chép công thức.",
            },
        },
        {
            "id": "q_lq_03",
            "title": "Nhóm hàm có điều kiện",
            "q_type": "mcq_multi",
            "topic_tag": "Hàm điều kiện",
            "difficulty": "medium",
            "points": 1000,
            "payload": {
                "prompt": "Chọn TẤT CẢ các hàm tính toán/thống kê có điều kiện trong Excel:",
                "options": ["SUMIF", "COUNTIFS", "AVERAGEIF", "CONCAT"],
                "correctIndices": [0, 1, 2],
                "explanation": "SUMIF, COUNTIFS, AVERAGEIF là các hàm có điều kiện; CONCAT dùng để nối chuỗi.",
            },
        },
        {
            "id": "q_lq_04",
            "title": "Hàm đếm ô không rỗng",
            "q_type": "short_text",
            "topic_tag": "Hàm thống kê",
            "difficulty": "medium",
            "points": 1000,
            "payload": {
                "prompt": "Nhập tên hàm đếm số ô KHÔNG RỖNG (chứa số, chữ hoặc công thức) trong một vùng:",
                "acceptedAnswers": ["COUNTA", "=COUNTA", "COUNTA()"],
                "caseSensitive": False,
                "explanation": "COUNT chỉ đếm ô chứa số, còn COUNTA đếm mọi ô không trống.",
            },
        },
        {
            "id": "q_lq_05",
            "title": "Các bước tạo PivotTable",
            "q_type": "order",
            "topic_tag": "PivotTable",
            "difficulty": "medium",
            "points": 1000,
            "payload": {
                "prompt": "Sắp xếp đúng trình tự 4 bước tạo PivotTable:",
                "items": [
                    "Kéo các trường vào Rows, Columns, Values",
                    "Chọn một ô trong bảng dữ liệu nguồn",
                    "Chọn vị trí đặt PivotTable và nhấn OK",
                    "Vào thẻ Insert > chọn PivotTable",
                ],
                "shuffledItems": [
                    "Kéo các trường vào Rows, Columns, Values",
                    "Chọn một ô trong bảng dữ liệu nguồn",
                    "Chọn vị trí đặt PivotTable và nhấn OK",
                    "Vào thẻ Insert > chọn PivotTable",
                ],
                "correctOrder": [
                    "Chọn một ô trong bảng dữ liệu nguồn",
                    "Vào thẻ Insert > chọn PivotTable",
                    "Chọn vị trí đặt PivotTable và nhấn OK",
                    "Kéo các trường vào Rows, Columns, Values",
                ],
                "explanation": "Trình tự chuẩn: Chọn ô nguồn → Insert > PivotTable → Chọn vị trí → Kéo trường.",
            },
        },
        {
            "id": "q_lq_06",
            "title": "Nhận diện biểu đồ tỉ trọng phần trăm",
            "q_type": "mcq_single",
            "topic_tag": "Biểu đồ",
            "difficulty": "easy",
            "points": 1000,
            "payload": {
                "prompt": "Quan sát hình minh họa: loại biểu đồ nào phù hợp nhất để so sánh tỉ lệ phần trăm trong tổng 100%?",
                "imageUrl": "/assets/charts/chart-compare.svg",
                "imageAlt": "Biểu đồ tỉ trọng phần trăm 4 nhóm sản phẩm",
                "options": [
                    "Biểu đồ tròn / vành khuyên (Pie / Doughnut)",
                    "Biểu đồ phân tán (Scatter)",
                    "Biểu đồ chứng khoán (Stock)",
                    "Biểu đồ bề mặt (Surface)",
                ],
                "correctIndices": [0],
                "explanation": "Pie/Doughnut Chart trực quan hóa tốt nhất tỉ trọng phần trăm trong một tổng thể 100%.",
            },
        },
        {
            "id": "q_lq_07",
            "title": "Tính giá trị công thức đơn giản",
            "q_type": "short_text",
            "topic_tag": "Công thức",
            "difficulty": "medium",
            "points": 1000,
            "payload": {
                "prompt": "Cho A1 = 10, A2 = 20, A3 = 30. Kết quả của công thức =SUM(A1:A3)/3 là bao nhiêu?",
                "acceptedAnswers": ["20", "20.0", "20,0"],
                "caseSensitive": False,
                "explanation": "SUM(A1:A3) = 60, chia 3 bằng 20.",
            },
        },
        {
            "id": "q_lq_08",
            "title": "Lỗi chia cho 0 trong Excel",
            "q_type": "mcq_single",
            "topic_tag": "Xử lý lỗi",
            "difficulty": "medium",
            "points": 1000,
            "payload": {
                "prompt": "Lỗi nào xuất hiện khi công thức thực hiện phép chia cho số 0 hoặc ô rỗng?",
                "options": ["#DIV/0!", "#N/A", "#VALUE!", "#REF!"],
                "correctIndices": [0],
                "explanation": "#DIV/0! (Division by zero) xảy ra khi mẫu số bằng 0 hoặc trống.",
            },
        },
        {
            "id": "q_lq_09",
            "title": "Phím tắt tạo Excel Table",
            "q_type": "true_false",
            "topic_tag": "Phím tắt",
            "difficulty": "easy",
            "points": 1000,
            "payload": {
                "prompt": "Đúng hay Sai: Tổ hợp phím Ctrl + T dùng để chuyển vùng dữ liệu đang chọn thành Excel Table.",
                "options": ["Đúng", "Sai"],
                "correctIndices": [0],
                "explanation": "Ctrl + T (hoặc Ctrl + L) mở hộp thoại Create Table.",
            },
        },
        {
            "id": "q_lq_10",
            "title": "Thứ tự đối số hàm VLOOKUP",
            "q_type": "order",
            "topic_tag": "Hàm dò tìm",
            "difficulty": "hard",
            "points": 1000,
            "payload": {
                "prompt": "Sắp xếp đúng thứ tự 4 đối số của hàm VLOOKUP:",
                "items": ["col_index_num", "range_lookup", "lookup_value", "table_array"],
                "shuffledItems": ["col_index_num", "range_lookup", "lookup_value", "table_array"],
                "correctOrder": ["lookup_value", "table_array", "col_index_num", "range_lookup"],
                "explanation": "=VLOOKUP(lookup_value, table_array, col_index_num, [range_lookup]).",
            },
        },
    ]


def build_practice_questions() -> list[dict]:
    return [
        {
            "id": "q_pl_01",
            "title": "Câu 1: Tính tổng có điều kiện SUMIF",
            "q_type": "excel_task",
            "topic_tag": "Hàm điều kiện",
            "difficulty": "easy",
            "points": 1000,
            "payload": {
                "sheet": "Cau01_SUMIF",
                "taskId": "pl_t01",
                "prompt": "Trên sheet Cau01_SUMIF, tại ô E2 nhập công thức SUMIF tính tổng cột DoanhThu (C2:C6) cho KhuVuc (B2:B6) là \"HN\".",
                "expectedFormula": "=SUMIF(B2:B6,\"HN\",C2:C6)",
                "criteriaLabels": ["Ô E2 dùng hàm SUMIF(", "Giá trị ô E2 bằng 350"],
                "explanation": "=SUMIF(B2:B6,\"HN\",C2:C6) cộng 150 + 200 = 350.",
                "workbookSpec": {"sheets": [{"name": "Cau01_SUMIF", "blocks": [{"at": "A1", "rows": [
                    ["MaNV", "KhuVuc", "DoanhThu", "", "TongHN"],
                    ["NV01", "HN", 150, "", ""],
                    ["NV02", "HCM", 220, "", ""],
                    ["NV03", "HN", 200, "", ""],
                    ["NV04", "DN", 120, "", ""],
                    ["NV05", "HCM", 180, "", ""],
                ]}]}]},
            },
            "grader_spec": {"id": "pl_t01", "checks": [
                {"type": "formulaUses", "sheet": "Cau01_SUMIF", "cell": "E2", "accept": ["SUMIF("]},
                {"type": "cellValue", "sheet": "Cau01_SUMIF", "cell": "E2", "expected": "350", "tolerance": 0.01},
            ]},
        },
        {
            "id": "q_pl_02",
            "title": "Câu 2: Đếm theo 2 điều kiện COUNTIFS",
            "q_type": "excel_task",
            "topic_tag": "Hàm điều kiện",
            "difficulty": "medium",
            "points": 1000,
            "payload": {
                "sheet": "Cau02_COUNTIFS",
                "taskId": "pl_t02",
                "prompt": "Trên sheet Cau02_COUNTIFS, tại ô E2 dùng COUNTIFS đếm số đơn có KhuVuc (B2:B6) là \"HN\" VÀ SoLuong (C2:C6) >= 10.",
                "expectedFormula": "=COUNTIFS(B2:B6,\"HN\",C2:C6,\">=10\")",
                "criteriaLabels": ["Ô E2 dùng hàm COUNTIFS(", "Giá trị ô E2 bằng 2"],
                "explanation": "Có 2 dòng thỏa đồng thời KhuVuc=\"HN\" và SoLuong>=10.",
                "workbookSpec": {"sheets": [{"name": "Cau02_COUNTIFS", "blocks": [{"at": "A1", "rows": [
                    ["MaDH", "KhuVuc", "SoLuong", "", "KetQua"],
                    ["DH1", "HN", 12, "", ""],
                    ["DH2", "HN", 5, "", ""],
                    ["DH3", "HCM", 20, "", ""],
                    ["DH4", "HN", 15, "", ""],
                    ["DH5", "DN", 18, "", ""],
                ]}]}]},
            },
            "grader_spec": {"id": "pl_t02", "checks": [
                {"type": "formulaUses", "sheet": "Cau02_COUNTIFS", "cell": "E2", "accept": ["COUNTIFS("]},
                {"type": "cellValue", "sheet": "Cau02_COUNTIFS", "cell": "E2", "expected": "2", "tolerance": 0.01},
            ]},
        },
        {
            "id": "q_pl_03",
            "title": "Câu 3: Tra cứu giá theo mã (VLOOKUP)",
            "q_type": "excel_task",
            "topic_tag": "Hàm dò tìm",
            "difficulty": "medium",
            "points": 1000,
            "payload": {
                "sheet": "Cau03_VLOOKUP",
                "taskId": "pl_t03",
                "prompt": "Trên sheet Cau03_VLOOKUP, tại ô F2 dùng VLOOKUP (hoặc XLOOKUP) tra cứu DonGia của mã ở E2 (\"SP02\") từ bảng A1:C4.",
                "expectedFormula": "=VLOOKUP(E2,A2:C4,3,FALSE)",
                "criteriaLabels": ["Ô F2 dùng VLOOKUP hoặc XLOOKUP", "Giá trị ô F2 bằng 18000"],
                "explanation": "VLOOKUP(E2, A2:C4, 3, FALSE) trả về cột thứ 3 của mã SP02 là 18000.",
                "workbookSpec": {"sheets": [{"name": "Cau03_VLOOKUP", "blocks": [{"at": "A1", "rows": [
                    ["MaSP", "TenSP", "DonGia", "", "MaCanTim", "GiaTraVe"],
                    ["SP01", "But bi", 5000, "", "SP02", ""],
                    ["SP02", "Vo 200T", 18000, "", "", ""],
                    ["SP03", "Thuoc ke", 7000, "", "", ""],
                ]}]}]},
            },
            "grader_spec": {"id": "pl_t03", "checks": [
                {"type": "formulaUses", "sheet": "Cau03_VLOOKUP", "cell": "F2", "accept": ["VLOOKUP(", "XLOOKUP("]},
                {"type": "cellValue", "sheet": "Cau03_VLOOKUP", "cell": "F2", "expected": "18000", "tolerance": 0.01},
            ]},
        },
        {
            "id": "q_pl_04",
            "title": "Câu 4: Tạo Excel Table & Style",
            "q_type": "excel_task",
            "topic_tag": "Bảng & Định dạng",
            "difficulty": "medium",
            "points": 1000,
            "payload": {
                "sheet": "Cau04_Table",
                "taskId": "pl_t04",
                "prompt": "Trên sheet Cau04_Table, định dạng vùng A1:C5 thành Excel Table tên \"BangSanPham\" với style \"TableStyleMedium2\".",
                "expectedFormula": "Insert > Table (A1:C5) · Table Name: BangSanPham · Style: TableStyleMedium2",
                "criteriaLabels": ["Vùng A1:C5 là Table với style TableStyleMedium2", "Tên Table là BangSanPham"],
                "explanation": "Chọn A1:C5 → Insert > Table → đặt Table Name = BangSanPham và chọn TableStyleMedium2.",
                "workbookSpec": {"sheets": [{"name": "Cau04_Table", "blocks": [{"at": "A1", "rows": [
                    ["MaSP", "TenSP", "DonGia"],
                    ["SP01", "But bi", 5000],
                    ["SP02", "Vo 200T", 18000],
                    ["SP03", "Thuoc ke", 7000],
                    ["SP04", "Tay chi", 4000],
                ]}]}]},
            },
            "grader_spec": {"id": "pl_t04", "checks": [
                {"type": "tableExists", "sheet": "Cau04_Table", "range": "A1:C5", "expected": "TableStyleMedium2"},
                {"type": "tableProperty", "sheet": "Cau04_Table", "range": "A1:C5", "property": "name", "value": "BangSanPham"},
            ]},
        },
        {
            "id": "q_pl_05",
            "title": "Câu 5: Sắp xếp bảng theo 2 cột",
            "q_type": "excel_task",
            "topic_tag": "Quản lý dữ liệu",
            "difficulty": "medium",
            "points": 1000,
            "payload": {
                "sheet": "Cau05_Sort",
                "taskId": "pl_t05",
                "prompt": "Trên sheet Cau05_Sort, sắp xếp vùng A1:C6 tăng dần theo Nhom (A→Z), sau đó giảm dần theo SoLuong (Largest to Smallest).",
                "expectedFormula": "Data > Sort: Nhom (A→Z) → SoLuong (Largest to Smallest)",
                "criteriaLabels": ["Vùng A2:C6 được sắp xếp tăng theo cột B, giảm theo cột C"],
                "explanation": "Dùng Data > Sort với 2 cấp độ sắp xếp.",
                "workbookSpec": {"sheets": [{"name": "Cau05_Sort", "blocks": [{"at": "A1", "rows": [
                    ["MaDH", "Nhom", "SoLuong"],
                    ["DH01", "B", 10],
                    ["DH02", "A", 20],
                    ["DH03", "B", 40],
                    ["DH04", "A", 50],
                    ["DH05", "A", 30],
                ]}]}]},
            },
            "grader_spec": {"id": "pl_t05", "checks": [
                {"type": "rangeStat", "sheet": "Cau05_Sort", "range": "A2:C6", "property": "sortedMulti", "value": "B:asc,C:desc"},
            ]},
        },
        {
            "id": "q_pl_06",
            "title": "Câu 6: Lọc dữ liệu (AutoFilter)",
            "q_type": "excel_task",
            "topic_tag": "Quản lý dữ liệu",
            "difficulty": "medium",
            "points": 1000,
            "payload": {
                "sheet": "Cau06_Filter",
                "taskId": "pl_t06",
                "prompt": "Trên sheet Cau06_Filter, bật Filter cho bảng A1:C6 và lọc chỉ hiển thị các dòng có KhuVuc là \"HN\" (còn 2 dòng dữ liệu hiển thị).",
                "expectedFormula": "Data > Filter > KhuVuc = \"HN\"",
                "criteriaLabels": ["AutoFilter đang bật", "Số dòng dữ liệu hiển thị (visibleRows) bằng 2"],
                "explanation": "Chọn A1:C6 → Data > Filter → chọn chỉ \"HN\" ở cột KhuVuc.",
                "workbookSpec": {"sheets": [{"name": "Cau06_Filter", "blocks": [{"at": "A1", "rows": [
                    ["MaNV", "KhuVuc", "DoanhSo"],
                    ["NV01", "HN", 100],
                    ["NV02", "HCM", 200],
                    ["NV03", "HN", 150],
                    ["NV04", "DN", 90],
                    ["NV05", "HCM", 180],
                ]}]}]},
            },
            "grader_spec": {"id": "pl_t06", "checks": [
                {"type": "tableProperty", "sheet": "Cau06_Filter", "target": "autofilter", "property": "filterActive", "value": "true"},
                {"type": "rangeStat", "sheet": "Cau06_Filter", "range": "A2:C6", "property": "visibleRows", "value": "2"},
            ]},
        },
        {
            "id": "q_pl_07",
            "title": "Câu 7: Định dạng có điều kiện (Conditional Formatting)",
            "q_type": "excel_task",
            "topic_tag": "Định dạng",
            "difficulty": "medium",
            "points": 1000,
            "payload": {
                "sheet": "Cau07_CF",
                "taskId": "pl_t07",
                "prompt": "Trên sheet Cau07_CF, áp dụng Conditional Formatting (Highlight Cells Rules > Greater Than) cho vùng B2:B6 với giá trị > 80.",
                "expectedFormula": "Home > Conditional Formatting > Highlight Cells Rules > Greater Than 80",
                "criteriaLabels": ["Vùng B2:B6 có rule Conditional Formatting kiểu cellIs"],
                "explanation": "Chọn B2:B6 → Conditional Formatting → Highlight Cells Rules → Greater Than 80.",
                "workbookSpec": {"sheets": [{"name": "Cau07_CF", "blocks": [{"at": "A1", "rows": [
                    ["HocVien", "Diem"],
                    ["An", 92],
                    ["Binh", 75],
                    ["Chi", 88],
                    ["Dung", 64],
                    ["Ha", 85],
                ]}]}]},
            },
            "grader_spec": {"id": "pl_t07", "checks": [
                {"type": "conditionalFormat", "sheet": "Cau07_CF", "range": "B2:B6", "property": "type", "value": "cellIs"},
            ]},
        },
        {
            "id": "q_pl_08",
            "title": "Câu 8: Định dạng Tiền tệ & Ngày tháng",
            "q_type": "excel_task",
            "topic_tag": "Định dạng",
            "difficulty": "easy",
            "points": 1000,
            "payload": {
                "sheet": "Cau08_Format",
                "taskId": "pl_t08",
                "prompt": "Trên sheet Cau08_Format, định dạng cột B2:B4 thành kiểu Tiền tệ (Currency) và ô C2 thành định dạng Ngày (Date).",
                "expectedFormula": "B2:B4 = Currency · C2 = Short Date / dd/mm/yyyy",
                "criteriaLabels": ["Ô B2 định dạng @currency", "Ô C2 định dạng @date"],
                "explanation": "Chọn B2:B4 áp dụng Currency; chọn C2 áp dụng Date.",
                "workbookSpec": {"sheets": [{"name": "Cau08_Format", "blocks": [{"at": "A1", "rows": [
                    ["KhoanMuc", "SoTien", "Ngay"],
                    ["Thu", 1500000, "2026-12-01"],
                    ["Chi", 450000, "2026-12-02"],
                    ["Ton", 1050000, "2026-12-03"],
                ]}]}]},
            },
            "grader_spec": {"id": "pl_t08", "checks": [
                {"type": "numberFormat", "sheet": "Cau08_Format", "cell": "B2", "format": "@currency"},
                {"type": "numberFormat", "sheet": "Cau08_Format", "cell": "C2", "format": "@date"},
            ]},
        },
        {
            "id": "q_pl_09",
            "title": "Câu 9: Tạo biểu đồ cột (Column Chart)",
            "q_type": "excel_task",
            "topic_tag": "Biểu đồ",
            "difficulty": "medium",
            "points": 1000,
            "payload": {
                "sheet": "Cau09_Chart",
                "taskId": "pl_t09",
                "prompt": "Trên sheet Cau09_Chart, từ vùng A1:B5 tạo biểu đồ cột (Clustered Column Chart) và đặt tiêu đề biểu đồ là \"Doanh thu theo quy\".",
                "expectedFormula": "Insert > Clustered Column Chart (A1:B5) · Title: Doanh thu theo quy",
                "criteriaLabels": ["Có biểu đồ dạng column trên sheet Cau09_Chart", "Tiêu đề biểu đồ là \"Doanh thu theo quy\""],
                "explanation": "Chọn A1:B5 → Insert > Column Chart → sửa Chart Title thành \"Doanh thu theo quy\".",
                "workbookSpec": {"sheets": [{"name": "Cau09_Chart", "blocks": [{"at": "A1", "rows": [
                    ["Quy", "DoanhThu"],
                    ["Q1", 120],
                    ["Q2", 180],
                    ["Q3", 150],
                    ["Q4", 220],
                ]}]}]},
            },
            "grader_spec": {"id": "pl_t09", "checks": [
                {"type": "chartExists", "sheet": "Cau09_Chart", "chartType": "column"},
                {"type": "chartTitle", "sheet": "Cau09_Chart", "expected": "Doanh thu theo quy"},
            ]},
        },
        {
            "id": "q_pl_10",
            "title": "Câu 10: Xếp loại học lực bằng hàm IF / IFS",
            "q_type": "excel_task",
            "topic_tag": "Hàm logic",
            "difficulty": "hard",
            "points": 1000,
            "payload": {
                "sheet": "Cau10_IFS",
                "taskId": "pl_t10",
                "prompt": "Trên sheet Cau10_IFS, tại ô C2 dùng hàm IF (hoặc IFS) xếp loại theo cột Diem (B2): >=8 -> \"Gioi\", >=6.5 -> \"Kha\", ngược lại -> \"TB\".",
                "expectedFormula": "=IF(B2>=8,\"Gioi\",IF(B2>=6.5,\"Kha\",\"TB\"))",
                "criteriaLabels": ["Ô C2 dùng hàm IF hoặc IFS", "Kết quả ô C2 là \"Gioi\" (với B2 = 8.5)"],
                "explanation": "B2 = 8.5 >= 8 nên công thức IF/IFS trả về \"Gioi\".",
                "workbookSpec": {"sheets": [{"name": "Cau10_IFS", "blocks": [{"at": "A1", "rows": [
                    ["HocVien", "Diem", "XepLoai"],
                    ["Minh Anh", 8.5, ""],
                    ["Tuan Kiet", 7.0, ""],
                    ["Ha Linh", 5.5, ""],
                ]}]}]},
            },
            "grader_spec": {"id": "pl_t10", "checks": [
                {"type": "formulaUses", "sheet": "Cau10_IFS", "cell": "C2", "accept": ["IF(", "IFS("]},
                {"type": "cellValue", "sheet": "Cau10_IFS", "cell": "C2", "expected": "Gioi"},
            ]},
        },
    ]


def _upsert_set_and_room(db, owner_id: str, es_id: str, title: str, desc: str, content_kind: str, room_type: str, questions: list[dict], room_title: str) -> dict:
    now = datetime.now(timezone.utc).isoformat()
    db.execute("DELETE FROM exam_set_items WHERE exam_set_id = ?", (es_id,))
    db.execute("DELETE FROM exam_sets WHERE id = ?", (es_id,))

    for q in questions:
        db.execute("DELETE FROM questions WHERE id = ?", (q["id"],))
        db.execute(
            """INSERT INTO questions(
                id, owner_id, title, q_type, question_kind, topic_tag, difficulty, points,
                payload_json, grader_spec_json, template_key, created_at, updated_at
            ) VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?)""",
            (
                q["id"], owner_id, q["title"], q["q_type"], content_kind, q["topic_tag"],
                q["difficulty"], q["points"], json.dumps(q["payload"], ensure_ascii=False),
                json.dumps(q.get("grader_spec") or {}, ensure_ascii=False), "", now, now,
            ),
        )

    db.execute(
        """INSERT INTO exam_sets(
            id, owner_id, title, description, mode, content_kind, duration_minutes, max_attempts,
            scoring_policy, source_exam_id, exam_json_key, settings_json, created_at
        ) VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?)""",
        (es_id, owner_id, title, desc, "live", content_kind, 20, 3, "highest", "", "", "{}", now),
    )

    for idx, q in enumerate(questions):
        db.execute(
            "INSERT INTO exam_set_items(id, exam_set_id, question_id, order_index, points_override) VALUES(?,?,?,?,?)",
            ("esi_" + uuid.uuid4().hex[:10], es_id, q["id"], idx, 1000),
        )
    db.commit()

    return create_room(
        host_user={"id": owner_id, "role": "admin"},
        exam_set_id=es_id,
        title=room_title,
        mode="classic",
        room_type=room_type,
        official_mode=False,
        allow_late_join=True,
        raw_settings={
            "preset": "classic",
            "basePoints": 1000,
            "minSpeedRatio": 0.5,
            "practicalMinSpeedRatio": 0.8,
            "streakStep": 100,
            "streakCap": 500,
            "partialCredit": True,
            "questionTimeSec": 25,
            "practicalTimeSec": 90,
            "countdownSec": 3,
            "introSec": 3,
            "showLeaderboardAfterEach": True,
        },
    )


def seed() -> dict:
    db = get_db()
    admin = db.fetchone("SELECT id FROM users WHERE role = 'admin' LIMIT 1")
    owner_id = admin["id"] if admin else "usr_admin"

    quiz_room = _upsert_set_and_room(
        db,
        owner_id=owner_id,
        es_id="es_live_quiz_10",
        title="Live Quiz — Bộ đề 10 câu Quiz thuần túy",
        desc="10 câu hỏi Quiz (Trắc nghiệm, Đúng/Sai, Nhiều đáp án, Điền ngắn, Sắp xếp, Hình minh họa).",
        content_kind="quiz",
        room_type="live_quiz",
        questions=build_quiz_questions(),
        room_title="Phòng Live Quiz Test 10 Câu (Thuần Quiz)",
    )

    practice_room = _upsert_set_and_room(
        db,
        owner_id=owner_id,
        es_id="es_excel_practice_live_10",
        title="Excel Practice Live (10 câu thực hành Add-in)",
        desc="10 câu thực hành Excel thuần túy (SUMIF, COUNTIFS, VLOOKUP, Table, Sort, Filter, CF, Format, Chart, IF/IFS).",
        content_kind="practice",
        room_type="practice_live",
        questions=build_practice_questions(),
        room_title="Excel Practice Live — Đấu trường 10 Câu Thực Hành",
    )
    return {"liveQuizRoom": quiz_room, "practiceLiveRoom": practice_room}


if __name__ == "__main__":
    print(json.dumps(seed(), ensure_ascii=False, indent=2))
