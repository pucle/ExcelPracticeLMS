from core import *; from lib import *; from lib2 import *; from data import *
import datetime

def d_of(s): return datetime.date(1899, 12, 30) + datetime.timedelta(days=s)

def grade_letter(x): return "A" if x >= 85 else "B" if x >= 70 else "C" if x >= 50 else "F"

# ---------------------------------------------------------------- BUỔI 5
def e_b5_ifmini():
    r = rnd(501); bk = Book(); sh = bk.sheet("Staff"); sh.set("A1", "Staff results")
    rows = [[n_, r.choice(DEPTS[:3]), r.randint(30, 100), r.choice([1000, 1200, 1500, 1800, 2000]), None] for n_ in r.sample(NAMES, 10)]
    tb = Table(sh, ["Name", "Dept", "Score", "Salary", "Result"], rows, at="A3")
    base = tb.last + 2
    sh.put(f"A{base}", [["IT staff"], ["Total IT salary"], ["Average IT salary"], ["Pass count"]])
    p = Project("p1", "Conditional functions", "Hàm điều kiện", "Use IF, COUNTIF, SUMIF and AVERAGEIF on the Staff worksheet.", "Dùng IF, COUNTIF, SUMIF và AVERAGEIF trên worksheet Staff.", bk)
    p.add(t_if(tb, "Result", lambda row: row[2] >= 50, "Pass", "Fail", "when the Score is 50 or more", "khi Score từ 50 trở lên", lambda rw: f'=IF(C{rw}>=50,"Pass","Fail")'))
    it = [rw for rw in tb.rows if rw[1] == "IT"]
    p.add(t_summary_fn("Staff", f"B{base}", f'=COUNTIF({tb.rng("Dept")},"IT")', len(it), "COUNTIF(", "the number of staff in the IT department", "số nhân viên thuộc phòng IT"))
    p.add(t_summary_fn("Staff", f"B{base + 1}", f'=SUMIF({tb.rng("Dept")},"IT",{tb.rng("Salary")})', sum(rw[3] for rw in it), "SUMIF(", "the total salary of the IT department", "tổng lương phòng IT"))
    p.add(t_summary_fn("Staff", f"B{base + 2}", f'=AVERAGEIF({tb.rng("Dept")},"IT",{tb.rng("Salary")})', sum(rw[3] for rw in it) / len(it), "AVERAGEIF(", "the average salary of the IT department", "lương trung bình phòng IT"))
    p.add(t_summary_fn("Staff", f"B{base + 3}", f'=COUNTIF({tb.rng("Result")},"Pass")', sum(1 for rw in tb.rows if rw[2] >= 50), "COUNTIF(", "the number of **Pass** results (use the Result column)", "số kết quả **Pass** (dùng cột Result)"))
    sh2 = bk.sheet("Ratios"); sh2.set("A1", "Sales vs target")
    t2 = Table(sh2, ["Region", "Sales", "Target", "Achieved"], [[reg, r.choice([120, 150, 200]), r.choice([100, 150, 0, 250]), None] for reg in REGIONS], at="A3")
    p.add(t_text_col(t2, "Achieved", lambda rw: f"=IFERROR(B{rw}/C{rw},0)", lambda row: (row[1] / row[2]) if row[2] else 0, "IFERROR(", "calculate Sales ÷ Target but show 0 when the division is impossible", "tính Sales ÷ Target nhưng hiển thị 0 khi không chia được"))
    return Exam("buoi5-ham-dieu-kien-mini", "Session 5 - Conditional functions (mini)", "Buổi 5 - Hàm điều kiện (mini)", 20, [p])

def lookup_book(r, nprod=7, norder=8):
    bk = Book(); pr = bk.sheet("Products"); pr.set("A1", "Price list")
    prods = r.sample(PRODUCTS, nprod); codes = [f"P{100 + i * 5}" for i in range(nprod)]
    ptb = Table(pr, ["Code", "Product", "Price"], [[c, p_, r.choice([12, 25, 40, 55, 80, 120, 299])] for c, p_ in zip(codes, prods)], at="A3")
    od = bk.sheet("Orders"); od.set("A1", "Orders")
    ocodes = [r.choice(codes) for _ in range(norder - 1)] + ["P999"]            # P999 không có trong bảng giá
    otb = Table(od, ["Code", "Product", "Price", "Qty", "Amount"], [[c, None, None, r.randint(1, 9), None] for c in ocodes], at="A3")
    return bk, ptb, otb

def e_b5_mock():
    r = rnd(510); bk = Book(); sh = bk.sheet("Employees"); sh.set("A1", "Employees")
    rows = [[n_, r.choice(DEPTS[:3]), r.randint(30, 100), r.choice([1000, 1500, 2000, 2500]), None, None] for n_ in r.sample(NAMES, 10)]
    tb = Table(sh, ["Name", "Dept", "Score", "Salary", "Grade", "Bonus"], rows, at="A3")
    base = tb.last + 2; sh.put(f"A{base}", [["Staff with Score >= 50 in Sales"], ["Total salary of Sales with Score >= 50"]])
    p1 = Project("p1", "Employees", "Nhân viên", "Use conditional functions to evaluate the employees.", "Dùng hàm điều kiện để đánh giá nhân viên.", bk)
    p1.add(t_text_col(tb, "Grade", lambda rw: f'=IF(C{rw}>=85,"A",IF(C{rw}>=70,"B",IF(C{rw}>=50,"C","F")))', lambda row: grade_letter(row[2]), "IF(", "show the grade: A for 85+, B for 70+, C for 50+, otherwise F", "hiển thị xếp loại: A từ 85, B từ 70, C từ 50, còn lại F"))
    p1.add(t_text_col(tb, "Bonus", lambda rw: f'=IF(B{rw}="Sales",D{rw}*0.1,0)', lambda row: row[3] * 0.1 if row[1] == "Sales" else 0, "IF(", "calculate a bonus of 10% of Salary for the Sales department, 0 for the others", "tính thưởng 10% Salary cho phòng Sales, các phòng khác bằng 0"))
    cnt = sum(1 for rw in tb.rows if rw[1] == "Sales" and rw[2] >= 50); tot = sum(rw[3] for rw in tb.rows if rw[1] == "Sales" and rw[2] >= 50)
    p1.add(t_summary_fn("Employees", f"B{base}", f'=COUNTIFS({tb.rng("Dept")},"Sales",{tb.rng("Score")},">=50")', cnt, "COUNTIFS(", "the number of Sales staff with a Score of 50 or more", "số nhân viên phòng Sales có Score từ 50 trở lên"))
    p1.add(t_summary_fn("Employees", f"B{base + 1}", f'=SUMIFS({tb.rng("Salary")},{tb.rng("Dept")},"Sales",{tb.rng("Score")},">=50")', tot, "SUMIFS(", "the total salary of Sales staff with a Score of 50 or more", "tổng lương nhân viên phòng Sales có Score từ 50 trở lên"))
    # Project 2: tra cứu
    r2 = rnd(511); bk2, ptb, otb = lookup_book(r2)
    price = {row[0]: row[2] for row in ptb.rows}; name = {row[0]: row[1] for row in ptb.rows}
    p2 = Project("p2", "Orders lookup", "Tra cứu đơn hàng", "Look up product information for the orders.", "Tra cứu thông tin sản phẩm cho các đơn hàng.", bk2)
    p2.add(t_lookup_col(otb, "Product", lambda rw: f'=IFERROR(VLOOKUP(A{rw},Products!$A$4:$C${ptb.last},2,FALSE),"Unknown")', lambda row: name.get(row[0], "Unknown"), "the product name from the Products worksheet (show \"Unknown\" when the code is missing)", "lấy tên sản phẩm từ worksheet Products (hiển thị \"Unknown\" khi không có mã)", "VLOOKUP("))
    p2.add(t_lookup_col(otb, "Price", lambda rw: f'=IFERROR(INDEX(Products!$C$4:$C${ptb.last},MATCH(A{rw},Products!$A$4:$A${ptb.last},0)),0)', lambda row: price.get(row[0], 0), "the unit price from the Products worksheet (0 when the code is missing)", "lấy đơn giá từ worksheet Products (bằng 0 khi không có mã)", "MATCH("))
    p2.add(t_calc(otb, "Amount", "Price × Qty", "Price × Qty", lambda rw: f"=C{rw}*D{rw}", lambda row: price.get(row[0], 0) * row[3], 3))
    p2.add(t_summary_fn("Orders", f"B{otb.last + 2}", f'=COUNTIF({otb.rng("Product")},"Unknown")', sum(1 for row in otb.rows if row[0] not in price), "COUNTIF(", "the number of orders with an unknown product", "số đơn hàng có sản phẩm không xác định"))
    return Exam("buoi5-mock-mini-exam", "Session 5 - Mock mini exam (conditional and lookup)", "Buổi 5 - Mock mini exam (điều kiện và tra cứu)", 40, [p1, p2])

def e_b5_tracuu():
    r = rnd(520); bk, ptb, otb = lookup_book(r, 8, 9)
    price = {row[0]: row[2] for row in ptb.rows}; name = {row[0]: row[1] for row in ptb.rows}
    sh = bk.sheet("Commission"); sh.set("A1", "Commission tiers")
    sh.put("A3", [["Sales from", "Rate"], [0, 0.02], [1000, 0.04], [2000, 0.06], [4000, 0.08]])
    reps = bk.sheet("Reps"); reps.set("A1", "Sales per rep")
    rt = Table(reps, ["Rep", "Sales", "Rate"], [[n_, r.choice([500, 1500, 2500, 3200, 4500, 900]), None] for n_ in r.sample(NAMES, 6)], at="A3")
    p = Project("p1", "Lookup functions", "Hàm tra cứu", "Use the lookup functions with the Products, Orders, Commission and Reps worksheets.", "Dùng các hàm tra cứu với các worksheet Products, Orders, Commission và Reps.", bk)
    p.add(t_lookup_col(otb, "Product", lambda rw: f'=IFERROR(VLOOKUP(A{rw},Products!$A$4:$C${ptb.last},2,FALSE),"Unknown")', lambda row: name.get(row[0], "Unknown"), "the product name (exact match) from Products; show \"Unknown\" for missing codes", "lấy tên sản phẩm (khớp chính xác) từ Products; hiển thị \"Unknown\" nếu không có mã", "VLOOKUP("))
    p.add(t_lookup_col(otb, "Price", lambda rw: f'=IFERROR(VLOOKUP(A{rw},Products!$A$4:$C${ptb.last},3,FALSE),0)', lambda row: price.get(row[0], 0), "the unit price (exact match) from Products; 0 for missing codes", "lấy đơn giá (khớp chính xác) từ Products; bằng 0 nếu không có mã", "VLOOKUP("))
    p.add(t_calc(otb, "Amount", "Price × Qty", "Price × Qty", lambda rw: f"=C{rw}*D{rw}", lambda row: price.get(row[0], 0) * row[3], 3))
    tiers = [(0, 0.02), (1000, 0.04), (2000, 0.06), (4000, 0.08)]
    rate = lambda s_: [t_[1] for t_ in tiers if s_ >= t_[0]][-1]
    p.add(t_lookup_col(rt, "Rate", lambda rw: f"=VLOOKUP(B{rw},Commission!$A$4:$B$7,2,TRUE)", lambda row: rate(row[1]), "the commission rate from the Commission tiers using an **approximate match**", "lấy tỷ lệ hoa hồng từ bảng Commission bằng **khớp gần đúng**", "VLOOKUP("))
    pos = list(price.keys()).index(otb.rows[2][0]) + 1 if otb.rows[2][0] in price else 0
    sh2 = bk.sheet("Extra"); sh2.put("A1", [["Position of the 3rd order code in the price list"], ["Orders with Qty above 5"], ["Total quantity of the first product code"]])
    p.add(t_summary_fn("Extra", "B1", f"=MATCH(Orders!A6,Products!A4:A{ptb.last},0)", pos, "MATCH(", "the position of the code in **Orders!A6** within the Products code list", "vị trí của mã ở **Orders!A6** trong danh sách mã của Products"))
    p.add(t_summary_fn("Extra", "B2", f'=COUNTIF(Orders!D4:D{otb.last},">5")', sum(1 for row in otb.rows if row[3] > 5), "COUNTIF(", "the number of orders with a quantity above 5", "số đơn hàng có số lượng lớn hơn 5"))
    first = otb.rows[0][0]
    p.add(t_summary_fn("Extra", "B3", f"=SUMIF(Orders!A4:A{otb.last},Orders!A4,Orders!D4:D{otb.last})", sum(row[3] for row in otb.rows if row[0] == first), "SUMIF(", "the total quantity ordered for the code in **Orders!A4**", "tổng số lượng đặt của mã ở **Orders!A4**"))
    p.add(t_style("Orders", otb.hdr(), bold=True, fill="FFC000"))
    return Exam("buoi5-thi-dua-tra-cuu", "Session 5 - Lookup challenge", "Buổi 5 - Thi đua tra cứu", 40, [p])

def e_b5_vanban_ngay():
    r = rnd(530); bk = Book(); sh = bk.sheet("Text"); sh.set("A1", "Customer codes")
    names = r.sample(NAMES, 6)
    raw = [[f"  {n_.lower()}   {ln.lower()}  ", f"VN-{r.choice(['HN', 'HCM', 'DN'])}-{r.randint(1, 9999):04d}", None, None, None] for n_, ln in zip(names, r.sample(NAMES, 6))]
    tb = Table(sh, ["Raw name", "Code", "Clean name", "City code", "Number"], raw, at="A3")
    p = Project("p1", "Text and dates", "Văn bản và ngày tháng", "Practice text and date functions on the Text and Dates worksheets.", "Luyện hàm văn bản và ngày tháng trên các worksheet Text và Dates.", bk)
    clean = lambda s_: " ".join(w.capitalize() for w in s_.split())
    p.add(t_text_col(tb, "Clean name", lambda rw: f"=PROPER(TRIM(A{rw}))", lambda row: clean(row[0]), "PROPER(", "clean the raw name: remove extra spaces and capitalise each word", "làm sạch tên: bỏ khoảng trắng thừa và viết hoa chữ cái đầu mỗi từ"))
    p.add(t_text_col(tb, "City code", lambda rw: f"=MID(B{rw},4,FIND(\"-\",B{rw},4)-4)", lambda row: row[1].split("-")[1], "MID(", "extract the city code between the two hyphens in Code", "tách mã thành phố nằm giữa hai dấu gạch ngang trong Code"))
    p.add(t_text_col(tb, "Number", lambda rw: f"=VALUE(RIGHT(B{rw},4))", lambda row: int(row[1][-4:]), "RIGHT(", "extract the last 4 characters of Code as a number", "tách 4 ký tự cuối của Code thành số"))
    sh.put(f"A{tb.last + 2}", [["Greeting"], ["Length of first code"]])
    first_clean = clean(raw[0][0])
    p.add(t_summary_fn("Text", f"B{tb.last + 2}", f'="Hello, "&C4', f"Hello, {first_clean}", "&", "a greeting such as \"Hello, Name\" for the first customer by joining text with &", "lời chào dạng \"Hello, Tên\" cho khách đầu tiên bằng cách nối chuỗi với &"))
    p.add(t_summary_fn("Text", f"B{tb.last + 3}", "=LEN(B4)", len(raw[0][1]), "LEN(", "the number of characters in the first code", "số ký tự của mã đầu tiên"))
    d = bk.sheet("Dates"); d.set("A1", "Contracts")
    starts = [serial(2026, r.randint(1, 10), r.randint(1, 28)) for _ in range(6)]
    dt = Table(d, ["Contract", "Start", "Year", "Month label", "Ends in 3 months"], [[f"C-{i + 1}", s_, None, None, None] for i, s_ in enumerate(starts)], at="A3")
    d.style(dt.rng("Start"), numberFormat="m/d/yyyy")
    p.add(t_text_col(dt, "Year", lambda rw: f"=YEAR(B{rw})", lambda row: d_of(row[1]).year, "YEAR(", "extract the year of the start date", "lấy năm của ngày bắt đầu"))
    p.add(t_text_col(dt, "Month label", lambda rw: f'=TEXT(B{rw},"mmm yyyy")', lambda row: d_of(row[1]).strftime("%b %Y"), "TEXT(", "show the start date as text like \"Mar 2026\"", "hiển thị ngày bắt đầu dạng văn bản như \"Mar 2026\""))
    def edate(s_):
        dd = d_of(s_); m = dd.month + 3; y = dd.year + (m - 1) // 12; m = (m - 1) % 12 + 1
        import calendar
        day = min(dd.day, calendar.monthrange(y, m)[1]); return (datetime.date(y, m, day) - datetime.date(1899, 12, 30)).days
    p.add(t_text_col(dt, "Ends in 3 months", lambda rw: f"=EDATE(B{rw},3)", lambda row: edate(row[1]), "EDATE(", "calculate the date 3 months after the start date", "tính ngày sau ngày bắt đầu 3 tháng"))
    p.add(t_numfmt(dt, "Ends in 3 months", "@date", "a **date**", "**ngày**", "m/d/yyyy"))
    return Exam("buoi5-thu-thach-van-ban-ngay-thang", "Session 5 - Challenge: text and date functions", "Buổi 5 - Thử thách hàm văn bản và ngày tháng", 40, [p])

EXAMS = [e_b5_ifmini, e_b5_mock, e_b5_tracuu, e_b5_vanban_ngay]
