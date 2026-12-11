# -*- coding: utf-8 -*-
"""Tạo 3 đề Excel Practice Live mẫu (định dạng đề của add-in), file Excel đề và file Excel đáp án; rồi tự chấm thử."""
import io, json, os, re, shutil, subprocess, sys, zipfile
from pathlib import Path

OUT = Path(os.environ.get("SAMPLES_OUT", "./out")).resolve(); OUT.mkdir(exist_ok=True)
import shlex
CLI = shlex.split(os.environ["EXPRACTICE_CLI"], posix=os.name != "nt")   # ví dụ: dotnet Tools/GradeCli/bin/Release/net8.0/excelpractice-cli.dll
sys.path.insert(0, os.environ.get("LMS_SERVER_DIR", "Tools/LmsServer"))   # để dùng grader_bridge chấm thử

def esc(x): return str(x).replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;")

class Task:
    def __init__(self, n, sheet, objective, title, vi, en, solution_vi, solution_en, hints, rows, checks, answer=None, patch=None, start_sheet=None):
        self.n, self.sheet, self.objective = n, sheet, objective
        self.title, self.vi, self.en, self.sol_vi, self.sol_en, self.hints = title, vi, en, solution_vi, solution_en, hints
        self.rows, self.checks, self.answer, self.patch = rows, checks, answer or {}, patch or {}
        self.start_sheet = start_sheet or sheet
    @property
    def id(self): return f"p1t{self.n}"
    def task_json(self):
        return {"id": self.id, "text": self.en, "solution": self.sol_en, "objective": self.objective, "hints": self.hints[0],
                "i18n": {"vi": {"text": self.vi, "solution": self.sol_vi, "hints": self.hints[1]}}, "checks": self.checks}

def F(formula, cached): return ("f", formula, cached)
def V(value): return ("v", value)

def cell_xml(ref, spec):
    if spec[0] == "v":
        v = spec[1]
        return f'<c r="{ref}"><v>{v}</v></c>' if isinstance(v, (int, float)) else f'<c r="{ref}" t="inlineStr"><is><t xml:space="preserve">{esc(v)}</t></is></c>'
    _, formula, cached = spec
    if isinstance(cached, str):
        return f'<c r="{ref}" t="str"><f>{esc(formula)}</f><v>{esc(cached)}</v></c>'
    return f'<c r="{ref}"><f>{esc(formula)}</f><v>{cached}</v></c>'

def build_start(exam_id, tasks, path):
    spec = {"sheets": [{"name": t.start_sheet, "blocks": [{"at": "A1", "rows": t.rows}], "columnWidths": {"A": 16, "B": 14, "C": 14, "D": 12, "E": 16, "F": 16}} for t in tasks]}
    sp = OUT / f"_{exam_id}_spec.json"; sp.write_text(json.dumps(spec, ensure_ascii=False), encoding="utf-8")
    subprocess.run(CLI + ["build-spec", "--spec", str(sp), "--out", str(path)], check=True, capture_output=True)
    sp.unlink()
    return spec

def build_answer(start, tasks, path):
    zin = zipfile.ZipFile(start); files = {n: zin.read(n) for n in zin.namelist()}; zin.close()
    wb = files["xl/workbook.xml"].decode("utf-8")
    for i, t in enumerate(tasks, 1):
        key = f"xl/worksheets/sheet{i}.xml"; x = files[key].decode("utf-8")
        for ref, spec in t.answer.items():
            pat = re.compile(rf'<c r="{ref}"(?: [^>]*)?>.*?</c>', re.S)
            assert pat.search(x), f"{t.sheet}: ô {ref} chưa có trong bảng dữ liệu đề (thêm \"\" làm chỗ trống)"
            x = pat.sub(lambda m: cell_xml(ref, spec), x, count=1)
        p = t.patch
        if "freeze" in p:
            n = p["freeze"]
            x = x.replace('<sheetViews><sheetView workbookViewId="0" tabSelected="1"></sheetView></sheetViews>', f'<sheetViews><sheetView workbookViewId="0" tabSelected="1"><pane ySplit="{n}" topLeftCell="A{n+1}" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews>')
            x = x.replace('<sheetViews><sheetView workbookViewId="0"></sheetView></sheetViews>', f'<sheetViews><sheetView workbookViewId="0"><pane ySplit="{n}" topLeftCell="A{n+1}" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews>')
            assert "state=\"frozen\"" in x
        tail = ""
        if "merge" in p: tail += f'<mergeCells count="1"><mergeCell ref="{p["merge"]}"/></mergeCells>'
        if "cf" in p: tail += f'<conditionalFormatting sqref="{p["cf"][0]}"><cfRule type="cellIs" priority="1" operator="{p["cf"][1]}"><formula>{p["cf"][2]}</formula></cfRule></conditionalFormatting>'
        if "validation" in p: tail += f'<dataValidations count="1"><dataValidation type="list" allowBlank="1" showErrorMessage="1" sqref="{p["validation"][0]}"><formula1>{esc(p["validation"][1])}</formula1></dataValidation></dataValidations>'
        if tail:
            assert "<pageMargins" in x; x = x.replace("<pageMargins", tail + "<pageMargins", 1)
        files[key] = x.encode("utf-8")
        if "rename" in p: wb = wb.replace(f'<sheet name="{t.start_sheet}"', f'<sheet name="{p["rename"]}"')
        if "defname" in p:
            dn = f'<definedNames><definedName name="{p["defname"][0]}">{esc(p["defname"][1])}</definedName></definedNames>'
            wb = wb.replace("</sheets>", "</sheets>" + dn, 1)
    files["xl/workbook.xml"] = wb.encode("utf-8")
    with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED) as z:
        for n, b in files.items(): z.writestr(n, b)

def exam_json(exam_id, title_vi, title_en, minutes, overview_vi, overview_en, tasks, spec):
    return {"id": exam_id, "title": title_vi, "durationMinutes": minutes, "i18n": {"vi": {"title": title_vi}},
            "projects": [{"id": "p1", "title": title_en, "overview": overview_en, "i18n": {"vi": {"title": title_vi, "overview": overview_vi}},
                          "workbook": spec, "tasks": [t.task_json() for t in tasks]}]}

def cv(sheet, cell, expected, tol=0.01): return {"type": "cellValue", "sheet": sheet, "cell": cell, "expected": str(expected), "tolerance": tol, "points": 1}
def fu(sheet, cell, *parts, hint=None):
    c = {"type": "formulaUses", "sheet": sheet, "cell": cell, "accept": list(parts), "points": 1}
    if hint: c["hint"] = hint
    return c

OBJ1 = "MO-200 | Perform operations by using formulas and functions"
# ----------------------------------------------------------------------------- ĐỀ 1: HÀM THỐNG KÊ & ĐIỀU KIỆN
def set1():
    T = []
    s = "Cau01_SUMIF"; rows = [["MaNV", "KhuVuc", "DoanhThu", "", "TongHN"]] + [[f"NV0{i+1}", r, d, "", ""] for i, (r, d) in enumerate([("HN",120),("HCM",200),("HN",150),("DN",90),("HN",180),("HCM",260)])]
    T.append(Task(1, s, OBJ1, "SUMIF", f"Trên sheet {s}, tại ô **E2** dùng hàm **SUMIF** tính tổng DoanhThu (C2:C7) của các dòng có KhuVuc (B2:B7) là \"HN\".",
        f"On sheet {s}, in cell **E2** use **SUMIF** to total DoanhThu (C2:C7) where KhuVuc (B2:B7) is \"HN\".",
        "1. Chọn E2.\n2. Gõ =SUMIF(B2:B7,\"HN\",C2:C7) rồi Enter.", "1. Select E2.\n2. Type =SUMIF(B2:B7,\"HN\",C2:C7) and press Enter.",
        (["Hàm SUMIF cần 3 phần: vùng điều kiện, điều kiện, vùng cộng."], ["Hàm SUMIF cần 3 phần: vùng điều kiện, điều kiện, vùng cộng.", "Vùng điều kiện là B2:B7, điều kiện \"HN\", vùng cộng là C2:C7."]),
        rows, [fu(s, "E2", "SUMIF("), cv(s, "E2", 450)], {"E2": F('SUMIF(B2:B7,"HN",C2:C7)', 450)}))
    s = "Cau02_COUNTIFS"; rows = [["MaDH", "KhuVuc", "SoLuong", "", "KetQua"]] + [[f"DH0{i+1}", r, q, "", ""] for i, (r, q) in enumerate([("HCM",12),("HN",5),("HCM",20),("HCM",8),("DN",18),("HCM",10),("HN",15)])]
    T.append(Task(2, s, OBJ1, "COUNTIFS", f"Trên sheet {s}, tại ô **E2** dùng **COUNTIFS** đếm số đơn hàng có KhuVuc (B2:B8) là \"HCM\" VÀ SoLuong (C2:C8) từ 10 trở lên.",
        f"On sheet {s}, in **E2** use **COUNTIFS** to count orders where KhuVuc (B2:B8) is \"HCM\" AND SoLuong (C2:C8) is 10 or more.",
        "=COUNTIFS(B2:B8,\"HCM\",C2:C8,\">=10\")", "=COUNTIFS(B2:B8,\"HCM\",C2:C8,\">=10\")",
        (["COUNTIFS nhận từng cặp: vùng, điều kiện."], ["COUNTIFS nhận từng cặp: vùng, điều kiện.", "Cặp 1: B2:B8 và \"HCM\". Cặp 2: C2:C8 và \">=10\"."]),
        rows, [fu(s, "E2", "COUNTIFS("), cv(s, "E2", 3)], {"E2": F('COUNTIFS(B2:B8,"HCM",C2:C8,">=10")', 3)}))
    s = "Cau03_AVERAGEIF"; rows = [["HoTen", "Lop", "Diem", "", "TBLopA1"]] + [[n, l, d, "", ""] for n, l, d in [("An","A1",7),("Binh","A2",6),("Chi","A1",8),("Dung","A2",9),("Em","A1",9),("Ha","A2",5)]]
    T.append(Task(3, s, OBJ1, "AVERAGEIF", f"Trên sheet {s}, tại ô **E2** dùng **AVERAGEIF** tính điểm trung bình (C2:C7) của học sinh lớp \"A1\" (B2:B7).",
        f"On sheet {s}, in **E2** use **AVERAGEIF** to find the average Diem (C2:C7) for class \"A1\" (B2:B7).",
        "=AVERAGEIF(B2:B7,\"A1\",C2:C7)", "=AVERAGEIF(B2:B7,\"A1\",C2:C7)",
        (["AVERAGEIF giống SUMIF nhưng tính trung bình."], ["AVERAGEIF giống SUMIF nhưng tính trung bình.", "=AVERAGEIF(vùng điều kiện, \"A1\", vùng điểm)."]),
        rows, [fu(s, "E2", "AVERAGEIF("), cv(s, "E2", 8)], {"E2": F('AVERAGEIF(B2:B7,"A1",C2:C7)', 8)}))
    s = "Cau04_SUMIFS"; data = [("HN","Q1",100),("HCM","Q1",80),("HN","Q2",60),("HN","Q1",40),("DN","Q1",70),("HN","Q2",30),("HCM","Q2",90),("HN","Q1",25)]
    rows = [["MaDH", "KhuVuc", "Quy", "DoanhThu", "", "KetQua"]] + [[f"D0{i+1}", r, q, d, "", ""] for i, (r, q, d) in enumerate(data)]
    T.append(Task(4, s, OBJ1, "SUMIFS", f"Trên sheet {s}, tại ô **F2** dùng **SUMIFS** tính tổng DoanhThu (D2:D9) của KhuVuc \"HN\" (B2:B9) trong Quy \"Q1\" (C2:C9).",
        f"On sheet {s}, in **F2** use **SUMIFS** to total DoanhThu (D2:D9) for KhuVuc \"HN\" (B2:B9) in Quy \"Q1\" (C2:C9).",
        "=SUMIFS(D2:D9,B2:B9,\"HN\",C2:C9,\"Q1\")", "=SUMIFS(D2:D9,B2:B9,\"HN\",C2:C9,\"Q1\")",
        (["SUMIFS: vùng cộng đứng ĐẦU TIÊN."], ["SUMIFS: vùng cộng đứng ĐẦU TIÊN.", "=SUMIFS(D2:D9, B2:B9,\"HN\", C2:C9,\"Q1\")"]),
        rows, [fu(s, "F2", "SUMIFS("), cv(s, "F2", 165)], {"F2": F('SUMIFS(D2:D9,B2:B9,"HN",C2:C9,"Q1")', 165)}))
    s = "Cau05_MAXMIN"; vals = [45, 80, 62, 91, 33, 75, 58, 88]
    rows = [["Thang", "DoanhThu", "", "", "KetQua"]] + [[f"T{i+1}", v, "", "", ""] for i, v in enumerate(vals)]
    rows[1][4] = "Lon nhat"; rows[2][4] = ""; rows[3][4] = "Nho nhat"; rows[4][4] = ""
    # E2/E3 = lớn nhất, E4/E5 = nhỏ nhất: dùng nhãn ở cột E, kết quả ở cột F
    rows = [["Thang", "DoanhThu", "", "", "Chi tieu", "KetQua"]] + [[f"T{i+1}", v, "", "", lab, ""] for i, (v, lab) in enumerate(zip(vals, ["Lon nhat", "Nho nhat", "", "", "", "", "", ""]))]
    T.append(Task(5, s, OBJ1, "MAX / MIN", f"Trên sheet {s}, tại **F2** dùng hàm **MAX** tìm doanh thu lớn nhất và tại **F3** dùng hàm **MIN** tìm doanh thu nhỏ nhất trong vùng B2:B9.",
        f"On sheet {s}, in **F2** use **MAX** for the highest revenue and in **F3** use **MIN** for the lowest, over B2:B9.",
        "F2: =MAX(B2:B9)\nF3: =MIN(B2:B9)", "F2: =MAX(B2:B9)\nF3: =MIN(B2:B9)",
        (["Hai ô, hai hàm khác nhau."], ["Hai ô, hai hàm khác nhau.", "F2 =MAX(B2:B9), F3 =MIN(B2:B9)."]),
        rows, [fu(s, "F2", "MAX("), cv(s, "F2", 91), fu(s, "F3", "MIN("), cv(s, "F3", 33)], {"F2": F("MAX(B2:B9)", 91), "F3": F("MIN(B2:B9)", 33)}))
    s = "Cau06_ROUND"; items = [("But bi", 12345, 0.075), ("Vo 200T", 28900, 0.08), ("Cap hoc", 150000, 0.1)]
    rows = [["SanPham", "DonGia", "ThueSuat", "", "ThueLamTron"]] + [[n, p, r, "", ""] for n, p, r in items]
    T.append(Task(6, s, OBJ1, "ROUND", f"Trên sheet {s}, tại **E2** dùng **ROUND** làm tròn đến số nguyên của DonGia nhân ThueSuat (B2*C2), rồi sao chép công thức xuống E3:E4.",
        f"On sheet {s}, in **E2** use **ROUND** to round B2*C2 to a whole number, then fill the formula down to E3:E4.",
        "E2: =ROUND(B2*C2,0), kéo xuống E4", "E2: =ROUND(B2*C2,0), fill down to E4",
        (["ROUND(số, số_chữ_số) với 0 là làm tròn tới số nguyên."], ["ROUND(số, số_chữ_số) với 0 là làm tròn tới số nguyên.", "=ROUND(B2*C2,0) rồi kéo núm điền xuống."]),
        rows, [fu(s, "E2", "ROUND("), cv(s, "E2", 926), cv(s, "E3", 2312), cv(s, "E4", 15000)],
        {"E2": F("ROUND(B2*C2,0)", 926), "E3": F("ROUND(B3*C3,0)", 2312), "E4": F("ROUND(B4*C4,0)", 15000)}))
    s = "Cau07_TEXT"; names = ["Nguyen Van An", "Tran Thi Binh", "Le Hoang Chi"]
    rows = [["HoTen", "", "MaHienThi"]] + [[n, "", ""] for n in names]
    T.append(Task(7, s, OBJ1, "Hàm văn bản", f"Trên sheet {s}, tại ô **C2** tạo mã hiển thị gồm 3 chữ cái đầu của HoTen (A2) **viết hoa**, dấu \"-\", rồi độ dài của HoTen. Ví dụ \"NGU-13\". Dùng UPPER, LEFT, LEN.",
        f"On sheet {s}, in **C2** build a code: first 3 letters of A2 in **uppercase**, a \"-\", then the length of A2 (e.g. \"NGU-13\"). Use UPPER, LEFT and LEN.",
        "=UPPER(LEFT(A2,3))&\"-\"&LEN(A2)", "=UPPER(LEFT(A2,3))&\"-\"&LEN(A2)",
        (["Nối chuỗi bằng toán tử &."], ["Nối chuỗi bằng toán tử &.", "=UPPER(LEFT(A2,3))&\"-\"&LEN(A2)"]),
        rows, [fu(s, "C2", "UPPER(", "LEFT(", "LEN("), cv(s, "C2", "NGU-13")], {"C2": F('UPPER(LEFT(A2,3))&"-"&LEN(A2)', "NGU-13")}))
    s = "Cau08_RANK"; sc = [("An", 85), ("Binh", 92), ("Chi", 78), ("Dung", 92), ("Em", 60), ("Ha", 70)]
    rows = [["HoTen", "Diem", "", "XepHang"]] + [[n, d, "", ""] for n, d in sc]
    T.append(Task(8, s, OBJ1, "RANK", f"Trên sheet {s}, tại ô **D2** dùng hàm **RANK** xếp hạng Diem của B2 trong vùng B2:B7 (điểm cao nhất hạng 1), vùng phải **cố định** bằng tham chiếu tuyệt đối, rồi kéo xuống D7.",
        f"On sheet {s}, in **D2** use **RANK** to rank B2 within B2:B7 (highest score is rank 1). Make the range **absolute**, then fill down to D7.",
        "=RANK(B2,$B$2:$B$7) rồi kéo xuống", "=RANK(B2,$B$2:$B$7) then fill down",
        (["Nhấn F4 để thêm dấu $ vào vùng."], ["Nhấn F4 để thêm dấu $ vào vùng.", "=RANK(B2,$B$2:$B$7)"]),
        rows, [fu(s, "D2", "RANK(", "$B$2:$B$7"), cv(s, "D2", 4), cv(s, "D3", 1), cv(s, "D6", 6)],
        {"D2": F("RANK(B2,$B$2:$B$7)", 4), "D3": F("RANK(B3,$B$2:$B$7)", 1), "D4": F("RANK(B4,$B$2:$B$7)", 3), "D5": F("RANK(B5,$B$2:$B$7)", 1), "D6": F("RANK(B6,$B$2:$B$7)", 6), "D7": F("RANK(B7,$B$2:$B$7)", 5)}))
    return T

OBJ2 = "MO-200 | Look up and reference data; use logical functions"
def set2():
    T = []
    cat = [("SP01", "But bi", 5000), ("SP02", "Vo 200T", 18000), ("SP03", "Cap hoc", 150000), ("SP04", "Thuoc ke", 3500)]
    def catalog(n, lookup, extra_header, with_code=True):
        rows = [["MaSP", "TenSP", "DonGia", "", "MaCanTim", extra_header]]
        for i, (a, b, c) in enumerate(cat): rows.append([a, b, c, "", lookup if i == 0 else "", ""])
        return rows
    s = "Cau01_VLOOKUP"
    T.append(Task(1, s, OBJ2, "VLOOKUP", f"Trên sheet {s}, tại ô **F2** dùng **VLOOKUP** tra DonGia (cột thứ 3) của mã ở E2 trong bảng A2:C5, tìm chính xác.",
        f"On sheet {s}, in **F2** use **VLOOKUP** to return the DonGia (3rd column) of the code in E2 from table A2:C5, exact match.",
        "=VLOOKUP(E2,A2:C5,3,FALSE)", "=VLOOKUP(E2,A2:C5,3,FALSE)",
        (["Tham số thứ 4 của VLOOKUP quyết định tìm chính xác hay gần đúng."], ["Tham số thứ 4 của VLOOKUP quyết định tìm chính xác hay gần đúng.", "=VLOOKUP(E2,A2:C5,3,FALSE)"]),
        catalog(1, "SP03", "GiaTraVe"), [fu(s, "F2", "VLOOKUP("), cv(s, "F2", 150000)], {"F2": F("VLOOKUP(E2,A2:C5,3,FALSE)", 150000)}))
    s = "Cau02_XLOOKUP"
    T.append(Task(2, s, OBJ2, "XLOOKUP", f"Trên sheet {s}, tại ô **F2** dùng **XLOOKUP** tìm TenSP (B2:B5) ứng với mã ở E2 trong cột MaSP (A2:A5).",
        f"On sheet {s}, in **F2** use **XLOOKUP** to find the TenSP (B2:B5) matching the code in E2 within MaSP (A2:A5).",
        "=XLOOKUP(E2,A2:A5,B2:B5)", "=XLOOKUP(E2,A2:A5,B2:B5)",
        (["XLOOKUP(giá trị tìm, cột tìm, cột trả về)."], ["XLOOKUP(giá trị tìm, cột tìm, cột trả về).", "=XLOOKUP(E2,A2:A5,B2:B5)"]),
        catalog(2, "SP02", "TenTraVe"), [fu(s, "F2", "XLOOKUP("), cv(s, "F2", "Vo 200T")], {"F2": F("XLOOKUP(E2,A2:A5,B2:B5)", "Vo 200T")}))
    s = "Cau03_INDEXMATCH"
    T.append(Task(3, s, OBJ2, "INDEX + MATCH", f"Trên sheet {s}, tại ô **F2** kết hợp **INDEX** và **MATCH** để lấy DonGia (C2:C5) của mã ở E2 (tìm trong A2:A5, khớp chính xác).",
        f"On sheet {s}, in **F2** combine **INDEX** and **MATCH** to return DonGia (C2:C5) for the code in E2 (look in A2:A5, exact match).",
        "=INDEX(C2:C5,MATCH(E2,A2:A5,0))", "=INDEX(C2:C5,MATCH(E2,A2:A5,0))",
        (["MATCH trả về vị trí, INDEX lấy giá trị tại vị trí đó."], ["MATCH trả về vị trí, INDEX lấy giá trị tại vị trí đó.", "=INDEX(C2:C5,MATCH(E2,A2:A5,0))"]),
        catalog(3, "SP04", "GiaTraVe"), [fu(s, "F2", "INDEX(", "MATCH("), cv(s, "F2", 3500)], {"F2": F("INDEX(C2:C5,MATCH(E2,A2:A5,0))", 3500)}))
    s = "Cau04_IF"; sc = [("An", 7), ("Binh", 4), ("Chi", 5.5)]
    rows = [["HoTen", "Diem", "KetQua"]] + [[n, d, ""] for n, d in sc]
    T.append(Task(4, s, OBJ2, "IF", f"Trên sheet {s}, tại **C2** dùng **IF**: nếu Diem (B2) từ 5 trở lên thì \"Dat\", ngược lại \"Khong dat\". Kéo xuống C4.",
        f"On sheet {s}, in **C2** use **IF**: if Diem (B2) is 5 or more return \"Dat\", otherwise \"Khong dat\". Fill down to C4.",
        "=IF(B2>=5,\"Dat\",\"Khong dat\")", "=IF(B2>=5,\"Dat\",\"Khong dat\")",
        (["IF(điều kiện, nếu đúng, nếu sai)."], ["IF(điều kiện, nếu đúng, nếu sai).", "=IF(B2>=5,\"Dat\",\"Khong dat\")"]),
        rows, [fu(s, "C2", "IF("), cv(s, "C2", "Dat"), cv(s, "C3", "Khong dat"), cv(s, "C4", "Dat")],
        {"C2": F('IF(B2>=5,"Dat","Khong dat")', "Dat"), "C3": F('IF(B3>=5,"Dat","Khong dat")', "Khong dat"), "C4": F('IF(B4>=5,"Dat","Khong dat")', "Dat")}))
    s = "Cau05_IFlong"; sc = [("An", 9.0), ("Binh", 7.2), ("Chi", 5.5), ("Dung", 3.0)]
    rows = [["HoTen", "Diem", "XepLoai"]] + [[n, d, ""] for n, d in sc]
    T.append(Task(5, s, OBJ2, "IF lồng nhau", f"Trên sheet {s}, tại **C2** xếp loại theo Diem (B2) bằng IF lồng nhau: từ 8 là \"Gioi\", từ 6.5 là \"Kha\", từ 5 là \"Trung binh\", còn lại \"Yeu\". Kéo xuống C5.",
        f"On sheet {s}, in **C2** grade B2 with nested IF: 8+ \"Gioi\", 6.5+ \"Kha\", 5+ \"Trung binh\", else \"Yeu\". Fill down to C5.",
        "=IF(B2>=8,\"Gioi\",IF(B2>=6.5,\"Kha\",IF(B2>=5,\"Trung binh\",\"Yeu\")))", "=IF(B2>=8,\"Gioi\",IF(B2>=6.5,\"Kha\",IF(B2>=5,\"Trung binh\",\"Yeu\")))",
        (["Kiểm tra từ ngưỡng cao xuống thấp."], ["Kiểm tra từ ngưỡng cao xuống thấp.", "IF(B2>=8,\"Gioi\", IF(B2>=6.5,\"Kha\", ...))"]),
        rows, [fu(s, "C2", "IF(", "IF("), cv(s, "C2", "Gioi"), cv(s, "C3", "Kha"), cv(s, "C4", "Trung binh"), cv(s, "C5", "Yeu")],
        {"C2": F('IF(B2>=8,"Gioi",IF(B2>=6.5,"Kha",IF(B2>=5,"Trung binh","Yeu")))', "Gioi"), "C3": F('IF(B3>=8,"Gioi",IF(B3>=6.5,"Kha",IF(B3>=5,"Trung binh","Yeu")))', "Kha"),
         "C4": F('IF(B4>=8,"Gioi",IF(B4>=6.5,"Kha",IF(B4>=5,"Trung binh","Yeu")))', "Trung binh"), "C5": F('IF(B5>=8,"Gioi",IF(B5>=6.5,"Kha",IF(B5>=5,"Trung binh","Yeu")))', "Yeu")}))
    s = "Cau06_AND"; sc = [("An", 7, 6), ("Binh", 8, 4), ("Chi", 4, 9)]
    rows = [["HoTen", "Toan", "Van", "KetQua"]] + [[n, a, b, ""] for n, a, b in sc]
    T.append(Task(6, s, OBJ2, "IF + AND", f"Trên sheet {s}, tại **D2** dùng **IF** kết hợp **AND**: nếu cả Toan (B2) và Van (C2) đều từ 5 trở lên thì \"Dau\", ngược lại \"Rot\". Kéo xuống D4.",
        f"On sheet {s}, in **D2** use **IF** with **AND**: if both Toan (B2) and Van (C2) are 5 or more return \"Dau\", else \"Rot\". Fill down to D4.",
        "=IF(AND(B2>=5,C2>=5),\"Dau\",\"Rot\")", "=IF(AND(B2>=5,C2>=5),\"Dau\",\"Rot\")",
        (["AND trả về TRUE khi mọi điều kiện đúng."], ["AND trả về TRUE khi mọi điều kiện đúng.", "=IF(AND(B2>=5,C2>=5),\"Dau\",\"Rot\")"]),
        rows, [fu(s, "D2", "IF(", "AND("), cv(s, "D2", "Dau"), cv(s, "D3", "Rot"), cv(s, "D4", "Rot")],
        {"D2": F('IF(AND(B2>=5,C2>=5),"Dau","Rot")', "Dau"), "D3": F('IF(AND(B3>=5,C3>=5),"Dau","Rot")', "Rot"), "D4": F('IF(AND(B4>=5,C4>=5),"Dau","Rot")', "Rot")}))
    s = "Cau07_IFERROR"
    T.append(Task(7, s, OBJ2, "IFERROR", f"Trên sheet {s}, mã cần tìm ở E2 không có trong bảng. Tại **F2** dùng **IFERROR** bọc VLOOKUP (tra cột 3 của bảng A2:C5, chính xác) để khi lỗi hiện \"Khong co\".",
        f"On sheet {s}, the code in E2 is not in the table. In **F2** wrap a VLOOKUP (3rd column of A2:C5, exact) in **IFERROR** so errors show \"Khong co\".",
        "=IFERROR(VLOOKUP(E2,A2:C5,3,FALSE),\"Khong co\")", "=IFERROR(VLOOKUP(E2,A2:C5,3,FALSE),\"Khong co\")",
        (["IFERROR(giá trị, giá trị nếu lỗi)."], ["IFERROR(giá trị, giá trị nếu lỗi).", "=IFERROR(VLOOKUP(E2,A2:C5,3,FALSE),\"Khong co\")"]),
        catalog(7, "SP99", "KetQua"), [fu(s, "F2", "IFERROR(", "VLOOKUP("), cv(s, "F2", "Khong co")], {"F2": F('IFERROR(VLOOKUP(E2,A2:C5,3,FALSE),"Khong co")', "Khong co")}))
    s = "Cau08_COUNTIF"; names = ["An Phat", "Anh Duong", "Binh Minh", "Cong Danh", "An Khang", "Bao An", "Dai Phat", "Ao Dai"]
    rows = [["TenCongTy", "", "", "", "SoCongTyBatDauBangA"]] + [[n, "", "", "", ""] for n in names]
    T.append(Task(8, s, OBJ2, "COUNTIF ký tự đại diện", f"Trên sheet {s}, tại **E2** dùng **COUNTIF** với ký tự đại diện đếm số công ty có TenCongTy (A2:A9) **bắt đầu bằng chữ A**.",
        f"On sheet {s}, in **E2** use **COUNTIF** with a wildcard to count companies in A2:A9 whose name **starts with A**.",
        "=COUNTIF(A2:A9,\"A*\")", "=COUNTIF(A2:A9,\"A*\")",
        (["Dấu * thay cho nhiều ký tự bất kỳ."], ["Dấu * thay cho nhiều ký tự bất kỳ.", "=COUNTIF(A2:A9,\"A*\")"]),
        rows, [fu(s, "E2", "COUNTIF(", "\"A*\""), cv(s, "E2", 4)], {"E2": F('COUNTIF(A2:A9,"A*")', 4)}))
    return T

OBJ3 = "MO-200 | Manage worksheets and workbook options; format cells and ranges"
def set3():
    T = []
    s = "Cau01_Merge"; rows = [["BANG DOANH THU QUY 1", "", "", ""], ["Thang", "DoanhThu", "ChiPhi", "LoiNhuan"], ["T1", 100, 60, ""], ["T2", 120, 70, ""]]
    T.append(Task(1, s, OBJ3, "Gộp ô tiêu đề", f"Trên sheet {s}, **gộp ô** A1:D1 để làm tiêu đề bảng.", f"On sheet {s}, **merge** cells A1:D1 for the table title.",
        "Chọn A1:D1 > Home > Merge & Center.", "Select A1:D1 > Home > Merge & Center.",
        (["Dùng nhóm Alignment trên tab Home."], ["Dùng nhóm Alignment trên tab Home.", "Chọn A1:D1 rồi bấm Merge & Center."]),
        rows, [{"type": "mergedRange", "sheet": s, "range": "A1:D1", "points": 1}], {}, {"merge": "A1:D1"}))
    s = "Cau02_Freeze"; rows = [["MaNV", "HoTen", "Luong"]] + [[f"NV{i:02d}", f"Nhan vien {i}", 1000 + i * 100] for i in range(1, 9)]
    T.append(Task(2, s, OBJ3, "Cố định hàng tiêu đề", f"Trên sheet {s}, **cố định (freeze)** hàng tiêu đề đầu tiên để luôn thấy khi cuộn xuống.", f"On sheet {s}, **freeze** the first row so the header stays visible while scrolling.",
        "View > Freeze Panes > Freeze Top Row.", "View > Freeze Panes > Freeze Top Row.",
        (["Tab View có nhóm Window."], ["Tab View có nhóm Window.", "View > Freeze Panes > Freeze Top Row."]),
        rows, [{"type": "freezeRows", "sheet": s, "expected": "1", "points": 1}], {}, {"freeze": 1}))
    s = "Du_Lieu"; rows = [["Thang", "DoanhThu"], ["T1", 100], ["T2", 120]]
    T.append(Task(3, s, OBJ3, "Đổi tên sheet", "Đổi tên worksheet **Du_Lieu** thành **BaoCao**.", "Rename the worksheet **Du_Lieu** to **BaoCao**.",
        "Nhấp đúp tên sheet, gõ BaoCao, Enter.", "Double-click the sheet tab, type BaoCao, press Enter.",
        (["Nhấp đúp vào tên sheet ở dưới cùng."], ["Nhấp đúp vào tên sheet ở dưới cùng.", "Gõ BaoCao rồi nhấn Enter."]),
        rows, [{"type": "sheetExists", "sheet": "BaoCao", "points": 1}], {}, {"rename": "BaoCao"}, start_sheet="Du_Lieu"))
    s = "Cau04_Name"; rows = [["SanPham", "DonGia"], ["But bi", 5000], ["Vo 200T", 18000], ["Cap hoc", 150000], ["Thuoc ke", 3500], ["Gom", 2000]]
    T.append(Task(4, s, OBJ3, "Đặt tên vùng", f"Trên sheet {s}, đặt tên vùng **B2:B6** là **DonGia**.", f"On sheet {s}, give range **B2:B6** the name **DonGia**.",
        "Chọn B2:B6, gõ DonGia vào Name Box rồi Enter.", "Select B2:B6, type DonGia in the Name Box and press Enter.",
        (["Name Box nằm bên trái thanh công thức."], ["Name Box nằm bên trái thanh công thức.", "Chọn B2:B6 rồi gõ DonGia vào Name Box."]),
        rows, [{"type": "definedName", "expected": "DonGia", "range": f"{s}!$B$2:$B$6", "points": 1}], {}, {"defname": ("DonGia", f"{s}!$B$2:$B$6")}))
    s = "Cau05_List"; rows = [["HoTen", "GioiTinh"]] + [[n, ""] for n in ["An", "Binh", "Chi", "Dung", "Em", "Ha"]]
    T.append(Task(5, s, OBJ3, "Danh sách thả xuống", f"Trên sheet {s}, tạo **Data Validation** dạng **List** cho vùng **B2:B7` với hai lựa chọn Nam,Nu.".replace("`", "") if False else f"Trên sheet {s}, tạo **Data Validation** dạng **List** cho vùng **B2:B7** với hai lựa chọn: Nam,Nu.",
        f"On sheet {s}, add **Data Validation** of type **List** to **B2:B7** with the choices: Nam,Nu.",
        "Data > Data Validation > Allow: List > Source: Nam,Nu.", "Data > Data Validation > Allow: List > Source: Nam,Nu.",
        (["Tab Data > Data Validation."], ["Tab Data > Data Validation.", "Allow = List, Source = Nam,Nu"]),
        rows, [{"type": "dataValidation", "sheet": s, "range": "B2:B7", "expected": "list", "points": 1}], {}, {"validation": ("B2:B7", '"Nam,Nu"')}))
    s = "Cau06_CF"; rows = [["Thang", "DoanhThu"]] + [[f"T{i}", v] for i, v in enumerate([80, 120, 95, 150, 60, 110, 130], 1)]
    T.append(Task(6, s, OBJ3, "Định dạng có điều kiện", f"Trên sheet {s}, áp **Conditional Formatting** dạng **Greater Than 100** cho vùng **B2:B8** (tô màu tuỳ chọn).", f"On sheet {s}, apply **Conditional Formatting** with **Greater Than 100** to **B2:B8** (any fill).",
        "Home > Conditional Formatting > Highlight Cells Rules > Greater Than... > 100.", "Home > Conditional Formatting > Highlight Cells Rules > Greater Than... > 100.",
        (["Highlight Cells Rules có nhiều quy tắc sẵn."], ["Highlight Cells Rules có nhiều quy tắc sẵn.", "Chọn B2:B8 rồi Greater Than... nhập 100."]),
        rows, [{"type": "conditionalFormat", "sheet": s, "range": "B2:B8", "expected": "cellIs", "points": 1}], {}, {"cf": ("B2:B8", "greaterThan", "100")}))
    s = "Cau07_Nhap"; rows = [["Ten", "ThanhPho", "Tuoi"], ["Xuan", "Ha Noi", 19], ["Hoa", "Hue", 21], ["", "", ""], ["", "", ""]]
    rows[3] = ["", "", ""]; rows[4] = ["", "", ""]
    T.append(Task(7, s, OBJ3, "Nhập dữ liệu", f"Trên sheet {s}, nhập vào hàng 4: **A4**: Phuc; **B4**: Da Nang; **C4**: 20.", f"On sheet {s}, enter in row 4: **A4**: Phuc; **B4**: Da Nang; **C4**: 20.",
        "Chọn từng ô, gõ giá trị rồi Enter.", "Select each cell, type the value and press Enter.",
        (["Gõ dữ liệu trực tiếp vào ô."], ["Gõ dữ liệu trực tiếp vào ô.", "A4: Phuc, B4: Da Nang, C4: 20"]),
        rows, [cv(s, "A4", "Phuc"), cv(s, "B4", "Da Nang"), cv(s, "C4", 20)], {"A4": V("Phuc"), "B4": V("Da Nang"), "C4": V(20)}))
    return T

SETS = [
    ("practice-live-mau-1-ham-thong-ke", "Đề 1 - Hàm thống kê và điều kiện", "Sample 1 - Statistical and conditional functions", 20, set1(),
     "Tám câu về SUMIF, COUNTIFS, AVERAGEIF, SUMIFS, MAX/MIN, ROUND, hàm văn bản và RANK.", "Eight tasks on SUMIF, COUNTIFS, AVERAGEIF, SUMIFS, MAX/MIN, ROUND, text functions and RANK."),
    ("practice-live-mau-2-do-tim-logic", "Đề 2 - Hàm dò tìm và logic", "Sample 2 - Lookup and logical functions", 20, set2(),
     "Tám câu về VLOOKUP, XLOOKUP, INDEX+MATCH, IF, IF lồng, AND, IFERROR và COUNTIF.", "Eight tasks on VLOOKUP, XLOOKUP, INDEX+MATCH, IF, nested IF, AND, IFERROR and COUNTIF."),
    ("practice-live-mau-3-bang-tinh-dinh-dang", "Đề 3 - Quản lý bảng tính và định dạng cơ bản", "Sample 3 - Worksheet management and basic formatting", 15, set3(),
     "Bảy câu về gộp ô, cố định hàng, đổi tên sheet, đặt tên vùng, Data Validation, Conditional Formatting và nhập dữ liệu.", "Seven tasks on merge, freeze, rename, defined names, Data Validation, Conditional Formatting and data entry."),
]

if __name__ == "__main__":
    from grader_bridge import grade_task_workbook
    summary = []
    for exam_id, tvi, ten, minutes, tasks, ovi, oen in SETS:
        start = OUT / f"{exam_id}-file-de.xlsx"; ans = OUT / f"{exam_id}-dap-an.xlsx"
        spec = build_start(exam_id, tasks, start)
        build_answer(start, tasks, ans)
        (OUT / f"{exam_id}.json").write_text(json.dumps(exam_json(exam_id, tvi, ten, minutes, ovi, oen, tasks, spec), ensure_ascii=False, indent=2), encoding="utf-8")
        for label, path, expect_all in (("file đề (chưa làm)", start, False), ("file đáp án", ans, True)):
            for t in tasks:
                r = grade_task_workbook(path, task_spec=t.task_json(), tmp_dir=OUT)
                ok = bool(r.get("correct"))
                tot, passed = int(r.get("criteriaTotal") or 0), int(r.get("criteriaPassed") or 0)
                bad = (expect_all and not ok) or (not expect_all and passed > 0)
                summary.append((exam_id, label, t.n, t.sheet, f"{passed}/{tot}", "LỖI" if bad else "ok"))
                if bad: print("!!", exam_id, label, t.n, t.sheet, passed, tot, [c for c in (r.get("checks") or []) if not c.get("passed")][:3])
    from collections import Counter
    print(Counter((s[1], s[5]) for s in summary))
    json.dump(summary, open(OUT / "_ket-qua-cham.json", "w"), ensure_ascii=False)
