from core import *; from lib import *; from lib2 import *; from data import *

def ids_text_task(tb, h, codes):
    """Mã (vd 0005) đang là số: nhập lại thành văn bản có số 0 đứng đầu."""
    def do(bk):
        for i, cd in enumerate(codes): bk[tb.name].set(tb.cell(h, i), cd)
    n = len(codes)
    chk = [cp(tb.name, tb.cell(h, 0), "valueType", "text", 1.5, hint="Format as Text first or type an apostrophe before the code"), cv(tb.name, tb.cell(h, 0), codes[0], 1),
           cp(tb.name, tb.cell(h, n - 1), "valueType", "text", 0.5), cv(tb.name, tb.cell(h, n - 1), codes[-1], 1)]
    return Task(f"The order IDs in {b(tb.rng(h))} on {b(tb.name)} must keep their leading zeros (for example {b(codes[0])}). Re-enter them as **text**.",
                f"Mã đơn hàng trong {b(tb.rng(h))} trên {b(tb.name)} phải giữ số 0 đứng đầu (ví dụ {b(codes[0])}). Hãy nhập lại dưới dạng **văn bản**.", O_DATA, chk, do,
                "1. Select the cells > Home > Number format > **Text**.\n2. Re-type each code (or type an apostrophe before it).", "1. Chọn các ô > Home > Number format > **Text**.\n2. Gõ lại từng mã (hoặc gõ dấu nháy trước mã).")

def text_dates_task(tb, h, iso):
    nums = [ (datetime.date.fromisoformat(s) - datetime.date(1899, 12, 30)).days for s in iso ]
    def do(bk):
        for i, v in enumerate(nums): bk[tb.name].set(tb.cell(h, i), v)
        bk[tb.name].style(tb.rng(h), numberFormat="yyyy-mm-dd")
    chk = [cp(tb.name, tb.cell(h, 0), "valueType", "number", 1, hint="Data > Text to Columns > Date, or retype as a date"), cv(tb.name, tb.cell(h, 0), iso[0], 1), nf(tb.name, tb.cell(h, 0), "@date", pts=1),
           cv(tb.name, tb.cell(h, tb.n - 1), iso[-1], 1)]
    return Task(f"The dates in {b(tb.rng(h))} on {b(tb.name)} were imported as **text**. Convert them to real dates (they must be calculable) with a date format.",
                f"Các ngày trong {b(tb.rng(h))} trên {b(tb.name)} bị nhập thành **văn bản**. Chuyển thành ngày thật (tính toán được) có định dạng ngày.", O_DATA, chk, do,
                "1. Select the cells > Data > **Text to Columns** > Next > Next > Column data format **Date** > Finish.\n2. Apply a date format.", "1. Chọn các ô > Data > **Text to Columns** > Next > Next > Column data format **Date** > Finish.\n2. Áp dụng định dạng ngày.")

import datetime

# ---------------------------------------------------------------- BUỔI 1
def e_b1_mini(v=0):
    r = rnd(101 + v); bk = Book(); sh = bk.sheet("Contacts")
    names = r.sample(NAMES, 5); cities = r.sample(CITIES, 5)
    sh.set("A1", "Class contacts")
    tb = Table(sh, ["Name", "City", "Age"], [[n, c, r.randint(18, 30)] for n, c in zip(names, cities)], at="A3")
    sh.put("K3", [["old"], ["temp"], ["x1"], ["x2"]])        # dữ liệu rác cần xóa
    p = Project("p1", "Contact list", "Danh sách liên lạc", "Practice basic data entry on the Contacts worksheet.", "Luyện nhập liệu cơ bản trên worksheet Contacts.", bk)
    nm, ct = r.choice(NAMES), r.choice(CITIES)
    p.add(t_enter("Contacts", [("A9", nm), ("B9", ct), ("C9", r.randint(19, 28))]))
    p.add(t_autofill("Contacts", "E3", (MONTHS if v == 0 else DAYS * 2)[: 12 if v == 0 else 10], "the month names January to December" if v == 0 else "the weekday names (Monday, Tuesday, ... repeating) for 10 rows", "tên các tháng từ January đến December" if v == 0 else "tên các thứ trong tuần (Monday, Tuesday, ... lặp lại) cho 10 hàng"))
    p.add(t_text_code("Contacts", "G3", "00" + str(r.randint(100, 999))))
    p.add(t_clear("Contacts", "K3:K6"))
    p.add(t_enter("Contacts", [("A11", "Total people"), ("C11", 5)]))
    return Exam(f"buoi1-nhap-lieu-mini" + ("-moi" if v else ""), "Session 1 - Data entry (mini)", "Buổi 1 - Nhập liệu (mini)", 15, [p])

def e_b1_tonghop(v=0):
    r = rnd(110 + v); bk = Book(); sh = bk.sheet("Roster"); plan = bk.sheet("Plan"); scr = bk.sheet("Scratch")
    names = r.sample(NAMES, 8)
    sh.set("A1", "Class roster")
    fee = [str(r.choice([120, 150, 180, 200, 220])) for _ in names]
    paid = [f"{r.choice([40, 50, 60, 75, 80, 90, 100])}%" for _ in names]
    joined = [serial(2026, r.randint(1, 6), r.randint(1, 28)) for _ in names]
    tb = Table(sh, ["Student", "Class", "Fee", "Paid", "Joined"], [[n, r.choice(["IT1", "IT2", "IT3"]), f, pc, j] for n, f, pc, j in zip(names, fee, paid, joined)], at="A3")
    plan.set("A1", "Plan"); scr.put("A1", [["scratch"], ["temp1"], ["temp2"], ["temp3"]])
    p = Project("p1", "Class roster", "Danh sách lớp", "Clean and complete the roster. Work on the Roster, Plan and Scratch worksheets.", "Làm sạch và hoàn thiện danh sách lớp. Làm việc trên các worksheet Roster, Plan và Scratch.", bk)
    p.add(t_text_to_numbers(tb, "Fee"))
    p.add(t_text_percent(tb, "Paid"))
    p.add(t_numfmt(tb, "Joined", "@date", "a **date** (Short Date)", "**ngày** (Short Date)", "m/d/yyyy"))
    p.add(t_style("Roster", tb.hdr(), bold=True, fill="FFFF00"))
    p.add(t_merge("Roster", "A1:E1"))
    p.add(t_autofill("Plan", "A2", MONTHS[:12] if v == 0 else [f"Q{i}" for i in range(1, 5)] * 3, "the month names January to December" if v == 0 else "Q1, Q2, Q3, Q4 repeating for 12 rows", "tên các tháng January đến December" if v == 0 else "Q1, Q2, Q3, Q4 lặp lại cho 12 hàng"))
    p.add(t_text_code("Plan", "D2", "00" + str(r.randint(100, 999))))
    p.add(t_clear("Scratch", "A1:A4"))
    return Exam("buoi1-thi-dua-tong-hop" + ("-moi" if v else ""), "Session 1 - Data entry challenge", "Buổi 1 - Thi đua tổng hợp nhập liệu", 30, [p])

def e_b1_timloi():
    r = rnd(120); bk = Book(); sh = bk.sheet("Orders")
    n = 6; ids = [str(i * 3 + 2).zfill(4) for i in range(1, n + 1)]
    sh.set("A1", "Orders with data-type errors")
    rows = [[int(i), str(r.choice([2, 4, 5, 8, 10])), str(r.choice([12, 18, 25, 40])), f"{r.choice([5, 10, 15])}%", f"2026-0{r.randint(1, 6)}-{r.randint(10, 28)}"] for i in ids]
    tb = Table(sh, ["OrderID", "Qty", "Price", "Discount", "Date"], rows, at="A3")
    p = Project("p1", "Orders", "Đơn hàng", "This worksheet contains several data-type errors. Find and fix them.", "Worksheet này có nhiều lỗi kiểu dữ liệu. Hãy tìm và sửa.", bk)
    p.add(ids_text_task(tb, "OrderID", ids))
    p.add(t_text_to_numbers(tb, "Qty"))
    p.add(t_text_to_numbers(tb, "Price"))
    p.add(t_text_percent(tb, "Discount"))
    p.add(text_dates_task(tb, "Date", [row[4] for row in rows]))
    return Exam("buoi1-tim-loi-kieu-du-lieu", "Session 1 - Find the data-type errors", "Buổi 1 - Tìm lỗi kiểu dữ liệu", 20, [p])

# ---------------------------------------------------------------- BUỔI 2
def e_b2_mini():
    r = rnd(201); bk = Book(); sh = bk.sheet("Prices")
    items = r.sample(FRUITS, 6)
    sh.set("A1", "Price list")
    tb = Table(sh, ["Item", "Price", "Qty", "Discount"], [[i, r.choice([1.5, 2.25, 3.75, 4.5, 6]), r.randint(5, 40), r.choice([0.05, 0.1, 0.15, 0.2])] for i in items], at="A3", header_style=False)
    p = Project("p1", "Price list", "Bảng giá", "Practice cell formatting.", "Luyện định dạng ô.", bk)
    p.add(t_style("Prices", tb.hdr(), bold=True, fill="92D050", align="Center"))
    p.add(t_numfmt(tb, "Price", "@currency:2", "**Currency** with 2 decimal places", "**Currency** với 2 chữ số thập phân", '"$"#,##0.00'))
    p.add(t_numfmt(tb, "Discount", "@percent:0", "**Percentage** with no decimals", "**Phần trăm** không có số lẻ", "0%"))
    p.add(t_style("Prices", tb.all(), border=True))
    p.add(t_colwidth("Prices", "A", 18))
    return Exam("buoi2-fill-dinh-dang-mini", "Session 2 - Fill and formatting (mini)", "Buổi 2 - Fill và định dạng (mini)", 15, [p])

def e_b2_table(v=0):
    r = rnd(210 + v); bk = Book(); sh = bk.sheet("Staff")
    names = r.sample(NAMES, 8)
    sh.set("A1", "Staff list")
    tb = Table(sh, ["Name", "Dept", "Salary", "Bonus", "Hired"], [[n, r.choice(DEPTS), r.choice([900, 1100, 1250, 1400, 1650, 1800, 2200]), r.choice([0.02, 0.05, 0.08, 0.1]), serial(2020 + r.randint(0, 5), r.randint(1, 12), r.randint(1, 28))] for n in names], at="A3", header_style=False)
    p = Project("p1", "Staff list", "Danh sách nhân viên", "Format the staff list and turn it into a Table.", "Định dạng danh sách nhân viên và chuyển thành Table.", bk)
    p.add(t_merge("Staff", "A1:E1"))
    p.add(t_make_table(tb, "TableStyleMedium2" if v == 0 else "TableStyleMedium9"))
    p.add(t_numfmt(tb, "Salary", "@currency:0", "**Currency** with no decimals", "**Currency** không có số lẻ", '"$"#,##0'))
    p.add(t_numfmt(tb, "Bonus", "@percent:0", "**Percentage** with no decimals", "**Phần trăm** không có số lẻ", "0%"))
    p.add(t_numfmt(tb, "Hired", "@date", "a **date** (Short Date)", "**ngày** (Short Date)", "m/d/yyyy"))
    p.add(t_colwidth("Staff", "A", 16 if v == 0 else 20))
    p.add(t_rowheight("Staff", 3, 24 if v == 0 else 30))
    p.add(t_freeze("Staff", 3))
    p.add(t_tabcolor("Staff", "00B0F0" if v == 0 else "FFC000"))
    return Exam("buoi2-thi-dua-table-dinh-dang" + ("-moi" if v else ""), "Session 2 - Table and formatting challenge", "Buổi 2 - Thi đua Table và định dạng", 30, [p])

def e_b2_timloi():
    r = rnd(220); bk = Book(); sh = bk.sheet("Report")
    sh.set("A1", "Monthly revenue report")
    rows = [[m, r.choice([12000, 15500, 18250, 21000, 24500]), round(r.uniform(0.05, 0.35), 3), serial(2026, i + 1, 1)] for i, m in enumerate(MONTHS[:6])]
    tb = Table(sh, ["Month", "Revenue", "Growth", "Report date", "Notes"], [row + ["Details to review"] for row in rows], at="A3", header_style=False)
    sh.extra["hiddenColumns"] = ["F"]; sh.put("F3", [["Internal"]] + [["x"]] * 6)
    p = Project("p1", "Revenue report", "Báo cáo doanh thu", "This report has formatting errors. Fix them.", "Báo cáo này có lỗi định dạng. Hãy sửa.", bk)
    p.add(t_merge("Report", "A1:E1"))
    p.add(t_style("Report", tb.hdr(), bold=True, align="Center", fill="FFC000"))
    p.add(t_numfmt(tb, "Revenue", "@currency:0", "**Currency** with no decimals", "**Currency** không có số lẻ", '"$"#,##0'))
    p.add(t_numfmt(tb, "Growth", "@percent:1", "**Percentage** with 1 decimal place", "**Phần trăm** với 1 chữ số thập phân", "0.0%"))
    p.add(t_numfmt(tb, "Report date", "@date", "a **date** (Short Date)", "**ngày** (Short Date)", "m/d/yyyy"))
    p.add(t_unhide_col("Report", "F"))
    p.add(t_colwidth("Report", "E", 22))
    return Exam("buoi2-tim-loi-bao-cao", "Session 2 - Find the report errors", "Buổi 2 - Tìm lỗi báo cáo", 25, [p])

EXAMS = [lambda: e_b1_mini(0), lambda: e_b1_tonghop(0), lambda: e_b1_tonghop(1), e_b1_timloi, e_b2_mini, lambda: e_b2_table(0), lambda: e_b2_table(1), e_b2_timloi]
