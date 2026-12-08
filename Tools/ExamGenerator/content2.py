from core import *; from lib import *; from lib2 import *; from data import *
import datetime, statistics

def grades(r, n=8):
    names = r.sample(NAMES, n); rows = grades_rows(r, names)
    return names, rows

# ---------------------------------------------------------------- BUỔI 3: hàm cơ bản và tham chiếu
def sales_book(r, n=6):
    bk = Book(); sh = bk.sheet("Sales"); sh.set("A1", "Quarterly sales")
    names = r.sample(REGIONS + CITIES, n)
    tb = Table(sh, ["Region", "Q1", "Q2", "Q3", "Total"], [row[:4] + [None] for row in quarters_rows(r, names)], at="A3")
    return bk, sh, tb

def e_b3_mock():
    r = rnd(301)
    # Project 1: Sales
    bk, sh, tb = sales_book(r)
    sh.put("G3", [["Commission rate"], [0.05]]); sh.put("H3", [["Commission"]])
    p1 = Project("p1", "Quarterly sales", "Doanh số theo quý", "Calculate totals, averages and commission on the Sales worksheet.", "Tính tổng, trung bình và hoa hồng trên worksheet Sales.", bk)
    p1.add(t_rowfn(tb, "Total", ["Q1", "Q2", "Q3"], "SUM"))
    tbt = tb
    p1.add(t_colfn(tb, "Q1", "AVERAGE", f"B{tb.last + 2}", sheet="Sales"))
    p1.add(t_colfn(tb, "Q2", "MAX", f"C{tb.last + 2}", sheet="Sales"))
    # hoa hồng = Q1 * H$4 (tham chiếu tuyệt đối) - cột H bắt đầu từ H4
    sh2 = bk.sheet("Sales")
    hb = Table(sh2, ["Commission"], [[None] for _ in range(tb.n)], at="H3", header_style=False)
    p1.add(t_abs(Table.__new__(Table), "H", "G4", None, None, "", "")) if False else None
    exp = [row[1] * 0.05 for row in tb.rows]
    def do_comm(b_):
        for i in range(tb.n): b_["Sales"].set(f"H{4 + i}", f"=B{4 + i}*$G$4")
    p1.add(Task(f"In column **H** (**H4:H{3 + tb.n}**) of **Sales**, calculate the commission for Q1 (column B) using the rate in **G4**. Use an **absolute reference** so the formula can be copied down.",
                f"Ở cột **H** (**H4:H{3 + tb.n}**) của **Sales**, tính hoa hồng Q1 (cột B) theo tỷ lệ ở **G4**. Dùng **tham chiếu tuyệt đối** để sao chép công thức xuống đúng.", O_FN,
                [fu("Sales", "H4", "$G$4", pts=1.5, hint="Lock G4 with F4"), fu("Sales", f"H{3 + tb.n}", "$G$4", pts=0.5), cv("Sales", "H4", exp[0], 1), cv("Sales", f"H{3 + tb.n}", exp[-1], 1)], do_comm,
                "1. In H4 type =B4*$G$4.\n2. Copy down.", "1. Ở H4 gõ =B4*$G$4.\n2. Sao chép xuống."))
    # Project 2: Grades
    r2 = rnd(302); bk2 = Book(); g = bk2.sheet("Grades"); names, rows = grades(r2, 8)
    g.set("A1", "Class grades")
    gt = Table(g, ["Student", "Math", "Physics", "English", "Average"], [row + [None] for row in rows], at="A3")
    sm = bk2.sheet("Summary"); sm.put("A1", [["Class summary"], ["Highest math"], ["Lowest physics"], ["Number of students"]])
    p2 = Project("p2", "Class grades", "Điểm lớp", "Calculate averages and summary figures.", "Tính điểm trung bình và các số liệu tổng hợp.", bk2)
    p2.add(t_rowfn(gt, "Average", ["Math", "Physics", "English"], "AVERAGE"))
    p2.add(t_cross("Summary", "B2", f"MAX(Grades!{gt.rng('Math')})", max(gt.values("Math")), "the highest Math score", "điểm Math cao nhất", "Grades"))
    p2.add(t_cross("Summary", "B3", f"MIN(Grades!{gt.rng('Physics')})", min(gt.values("Physics")), "the lowest Physics score", "điểm Physics thấp nhất", "Grades"))
    p2.add(t_cross("Summary", "B4", f"COUNT(Grades!{gt.rng('Math')})", gt.n, "the number of students", "số học sinh", "Grades"))
    p2.add(t_style("Grades", gt.hdr(), bold=True, fill="00B0F0"))
    return Exam("buoi3-mock-mini-exam", "Session 3 - Mock mini exam (functions)", "Buổi 3 - Mock mini exam (hàm)", 35, [p1, p2])

def e_b3_refs_mini():
    r = rnd(310); bk = Book(); sh = bk.sheet("Tables")
    sh.set("A1", "Multiplication grid")
    sh.put("A3", [[None, 1, 2, 3, 4, 5]] + [[i] for i in range(1, 6)])
    p = Project("p1", "References", "Tham chiếu", "Practice relative, absolute and mixed references and named ranges.", "Luyện tham chiếu tương đối, tuyệt đối, hỗn hợp và named range.", bk)
    p.add(t_mixed_grid("Tables", "A3", [1, 2, 3, 4, 5], [1, 2, 3, 4, 5]))
    sh2 = bk.sheet("Price")
    tb = Table(sh2, ["Item", "Price", "Qty", "Cost", "With tax"], [[i, r.choice([5, 8, 12, 20]), r.randint(2, 9), None, None] for i in r.sample(FRUITS, 5)], at="A3")
    sh2.put("G3", [["Tax rate"], [0.1]])
    p.add(t_calc(tb, "Cost", "the cost (Price × Qty)", "chi phí (Price × Qty)", lambda rw: f"=B{rw}*C{rw}", lambda row: row[1] * row[2], 3))
    p.add(t_abs(tb, "With tax", "G4", lambda rw, ab: f"=D{rw}*(1+{ab})", lambda row: row[1] * row[2] * 1.1, "the cost including tax (Cost × (1 + tax rate))", "chi phí đã gồm thuế (Cost × (1 + thuế suất))"))
    p.add(t_named_formula("TaxRate", "Price!$G$4", "Price", "B11", "=SUM(D4:D8)*TaxRate", sum(r_[1] * r_[2] for r_ in tb.rows) * 0.1, "the total tax (total cost × tax rate)", "tổng thuế (tổng chi phí × thuế suất)", "TaxRate"))
    sh3 = bk.sheet("Summary"); sh3.put("A1", [["Total cost"], ["Items"]])
    p.add(t_cross("Summary", "B1", f"SUM(Price!D4:D8)", sum(rw[1] * rw[2] for rw in tb.rows), "the total cost", "tổng chi phí", "Price"))
    return Exam("buoi3-tham-chieu-ham-tong-hop-mini", "Session 3 - References and summary functions (mini)", "Buổi 3 - Tham chiếu và hàm tổng hợp (mini)", 20, [p])

def e_b3_thidua():
    r = rnd(320); bk = Book(); sh = bk.sheet("Scores"); sh.set("A1", "Exam scores")
    names, rows = grades(r, 10)
    tb = Table(sh, ["Student", "Math", "Physics", "English", "Total", "Average", "Best"], [row + [None, None, None] for row in rows], at="A3")
    p = Project("p1", "Exam scores", "Điểm thi", "Use the basic functions to analyse the scores.", "Dùng các hàm cơ bản để phân tích điểm thi.", bk)
    p.add(t_rowfn(tb, "Total", ["Math", "Physics", "English"], "SUM"))
    p.add(t_rowfn(tb, "Average", ["Math", "Physics", "English"], "AVERAGE"))
    p.add(t_rowfn(tb, "Best", ["Math", "Physics", "English"], "MAX"))
    base = tb.last + 2
    sh.put(f"A{base}", [["Class average (Math)"], ["Highest Total"], ["Lowest Total"], ["Students"], ["Rounded average"]])
    mathavg = sum(tb.values("Math")) / tb.n
    tots = [sum(rw[1:4]) for rw in tb.rows]
    p.add(t_summary_fn("Scores", f"B{base}", f"=AVERAGE({tb.rng('Math')})", mathavg, "AVERAGE(", "the class average for Math", "điểm Math trung bình của lớp"))
    # các ô tổng hợp phụ thuộc cột Total (E): dùng giá trị kỳ vọng tính trước
    p.add(t_summary_fn("Scores", f"B{base + 1}", f"=MAX({tb.rng('Total')})", max(tots), "MAX(", "the highest Total", "Total cao nhất"))
    p.add(t_summary_fn("Scores", f"B{base + 2}", f"=MIN({tb.rng('Total')})", min(tots), "MIN(", "the lowest Total", "Total thấp nhất"))
    p.add(t_summary_fn("Scores", f"B{base + 3}", f"=COUNT({tb.rng('Math')})", tb.n, "COUNT(", "the number of students (count the Math scores)", "số học sinh (đếm điểm Math)"))
    avgs = [sum(rw[1:4]) / 3 for rw in tb.rows]
    p.add(t_summary_fn("Scores", f"B{base + 4}", f"=ROUND(AVERAGE({tb.rng('Average')}),1)", round(sum(avgs) / len(avgs), 1), "ROUND(", "the average of the Average column rounded to 1 decimal", "trung bình cột Average làm tròn 1 chữ số thập phân"))
    p.add(t_style("Scores", tb.hdr(), bold=True, fill="92D050", align="Center"))
    p.add(t_numfmt(tb, "Average", "@number:1", "a **number with 1 decimal place**", "**số với 1 chữ số thập phân**", "0.0"))
    return Exam("buoi3-thi-dua-ham-co-ban", "Session 3 - Basic functions challenge", "Buổi 3 - Thi đua hàm cơ bản", 35, [p])

def e_b3_timloi():
    r = rnd(330); bk = Book(); sh = bk.sheet("Budget"); sh.set("A1", "Budget with formula errors")
    items = ["Rent", "Salaries", "Marketing", "Travel", "Supplies", "Training"]
    vals = [[r.choice([800, 1200, 1500, 2500]), r.choice([700, 1100, 1600, 2400])] for _ in items]
    tb = Table(sh, ["Item", "Plan", "Actual", "Difference", "Share"], [[it, a, b_, None, None] for it, (a, b_) in zip(items, vals)], at="A3")
    n = len(items); last = tb.last
    # công thức SAI ở trạng thái mẫu
    sh.set(f"B{last + 2}", f"=SUM(B4:B{last - 1})"); sh.set(f"C{last + 2}", f"=SUM(C4:C{last})")      # tổng Plan thiếu dòng cuối
    sh.set("A" + str(last + 2), "Totals")
    for i in range(n): sh.set(f"D{4 + i}", f"=C{4 + i}-B{4 + i}")
    sh.set("D4", "=C4+B4")                                                                    # sai dấu
    for i in range(n): sh.set(f"E{4 + i}", f"=C{4 + i}/C{last + 2}")                           # thiếu $ khi sao chép
    plan_total = sum(a for a, _ in vals); act_total = sum(b_ for _, b_ in vals)
    p = Project("p1", "Budget", "Ngân sách", "The Budget worksheet contains formula errors. Find and fix them.", "Worksheet Budget có lỗi công thức. Hãy tìm và sửa.", bk)
    p.add(t_fix_formula("Budget", f"B{last + 2}", f"=SUM(B4:B{last - 1})", f"=SUM(B4:B{last})", plan_total, "the range misses the last item", "vùng cộng thiếu dòng cuối", "SUM("))
    d0 = vals[0][1] - vals[0][0]
    p.add(t_fix_formula("Budget", "D4", "=C4+B4", "=C4-B4", d0, "the difference adds instead of subtracting", "chênh lệch đang cộng thay vì trừ"))
    # Share: =C/C$total với tham chiếu tuyệt đối
    shares = [b_ / act_total for _, b_ in vals]
    def do_share(b_):
        for i in range(n): b_["Budget"].set(f"E{4 + i}", f"=C{4 + i}/$C${last + 2}")
    p.add(Task(f"In **E4:E{last}** each share is calculated as Actual ÷ Total, but the total reference moves when the formula is copied down (wrong values). Fix the formulas with an **absolute reference** to **C{last + 2}**.",
               f"Ở **E4:E{last}** mỗi tỷ trọng = Actual ÷ Tổng nhưng tham chiếu tổng bị trượt khi sao chép xuống (kết quả sai). Sửa công thức bằng **tham chiếu tuyệt đối** tới **C{last + 2}**.", O_FN,
               [fu("Budget", "E5", f"$C${last + 2}", pts=1.5, hint="Lock the total cell with F4"), cv("Budget", "E5", shares[1], 1, tol=0.001), cv("Budget", f"E{last}", shares[-1], 1, tol=0.001)], do_share,
               f"1. In E4 type =C4/$C${last + 2}.\n2. Copy down.", f"1. Ở E4 gõ =C4/$C${last + 2}.\n2. Sao chép xuống."))
    p.add(t_numfmt(tb, "Share", "@percent:1", "**Percentage** with 1 decimal place", "**Phần trăm** với 1 chữ số thập phân", "0.0%"))
    return Exam("buoi3-tim-loi-cong-thuc", "Session 3 - Find the formula errors", "Buổi 3 - Tìm lỗi công thức", 25, [p])

# ---------------------------------------------------------------- BUỔI 4: quản lý dữ liệu
def people_rows(r, n=8):
    names = r.sample(NAMES, n)
    return [[nm, r.choice(["West", "East", "North"]), r.choice([5, 8, 12, 15, 20, 30]) * 10] for nm in names]

def e_b4_mini():
    r = rnd(401); bk = Book()
    # sheet riêng cho từng việc để thứ tự không ảnh hưởng nhau
    s1 = bk.sheet("Sort"); s1.set("A1", "Sort practice"); rows = people_rows(r, 7); t1 = Table(s1, ["Name", "Region", "Sales"], rows, at="A3")
    s2 = bk.sheet("Replace"); s2.set("A1", "Find and replace"); t2 = Table(s2, ["Item", "Status"], [[f"Item {i}", r.choice(["N/A", "Done", "N/A", "Open"])] for i in range(1, 8)], at="A3")
    s3 = bk.sheet("Values"); s3.set("A1", "Formulas to values")
    t3 = Table(s3, ["Qty", "Price", "Amount"], [[q, pr, f"=A{4 + i}*B{4 + i}"] for i, (q, pr) in enumerate([(2, 5), (3, 8), (4, 6), (5, 7)])], at="A3")
    for i, (q, pr) in enumerate([(2, 5), (3, 8), (4, 6), (5, 7)]): t3.rows[i][2] = q * pr
    s4 = bk.sheet("Dups"); s4.set("A1", "Duplicates"); base = [["Lan", "IT1"], ["Minh", "IT2"], ["An", "IT1"], ["Chi", "IT3"]]
    dups = base + [base[0], base[2], base[1]]; t4 = Table(s4, ["Name", "Class"], dups, at="A3")
    p = Project("p1", "Data management", "Quản lý dữ liệu", "Practice sort, find and replace, paste values and remove duplicates (one worksheet each).", "Luyện sắp xếp, tìm thay thế, dán giá trị và xóa trùng (mỗi việc một worksheet).", bk)
    p.add(t_sort(t1, "Sales", desc=True))
    p.add(t_find_replace("Replace", "B4:B10", "N/A", "Pending", 0))
    p.add(t_paste_values(t3, "Amount"))
    p.add(t_remove_dups(t4, base))
    return Exam("buoi4-paste-sort-find-mini", "Session 4 - Paste, sort, find (mini)", "Buổi 4 - Paste, sort, find (mini)", 20, [p])

def e_b4_thidua(v=0):
    r = rnd(410 + v); bk = Book()
    s1 = bk.sheet("Sort"); s1.set("A1", "Sales"); rows = people_rows(r, 9)
    # khóa phụ để chắc chắn thứ tự xác định
    t1 = Table(s1, ["Name", "Region", "Sales"], rows, at="A3")
    s2 = bk.sheet("Clean"); s2.set("A1", "Clean-up")
    t2 = Table(s2, ["Product", "Colour"], [[pd_, r.choice(["Grey", "Gray", "Black"])] for pd_ in r.sample(PRODUCTS, 6)], at="A3")
    s3 = bk.sheet("Dups"); s3.set("A1", "Registrations"); base = [[n_, r.choice(["IT1", "IT2"])] for n_ in r.sample(NAMES, 5)]
    t3 = Table(s3, ["Name", "Class"], base + [base[1], base[3], base[0]], at="A3")
    s4 = bk.sheet("View"); s4.set("A1", "Large list")
    t4 = Table(s4, ["ID", "Score", "Note", "Internal"], [[i, r.randint(40, 100), "ok", "x"] for i in range(1, 16)], at="A3")
    s4.extra["hiddenColumns"] = []
    s5 = bk.sheet("Rules"); s5.set("A1", "Rules")
    t5 = Table(s5, ["Student", "Score", "Grade"], [[n_, r.randint(30, 100), None] for n_ in r.sample(NAMES, 8)], at="A3")
    p = Project("p1", "Data management challenge", "Thi đua quản lý dữ liệu", "Manage data on the Sort, Clean, Dups, View and Rules worksheets.", "Quản lý dữ liệu trên các worksheet Sort, Clean, Dups, View và Rules.", bk)
    p.add(t_sort(t1, "Region", secondary=("Sales", True)))
    p.add(t_find_replace("Clean", "B4:B9", "Grey", "Gray", 0))
    p.add(t_remove_dups(t3, base))
    p.add(t_hide_col("View", "D"))
    p.add(t_freeze("View", 3))
    p.add(t_cf("Rules", "B4:B11", dict(type="cellIs", operator="lessThan", formula="50"), "highlight scores **below 50** with a light red fill and dark red text.", "tô sáng điểm **dưới 50** bằng nền đỏ nhạt và chữ đỏ đậm."))
    p.add(t_dv("Rules", "B4:B11", dict(type="whole", operator="between", formula1="0", formula2="100", errorTitle="Invalid score", error="Enter a whole number from 0 to 100"), "allow only **whole numbers between 0 and 100** with the error title \"Invalid score\".", "chỉ cho phép **số nguyên từ 0 đến 100**, tiêu đề lỗi \"Invalid score\".", [dval("Rules", "B4:B11", "operator", "between", 0.5), dval("Rules", "B4:B11", "formula2", "100", 0.5), dval("Rules", "B4:B11", "errorTitle", "Invalid score", 0.5)]))
    p.add(t_dv("Rules", "C4:C11", dict(type="list", formula1="Pass,Fail"), "restrict **C4:C11** to a drop-down list with the items **Pass** and **Fail**.", "giới hạn **C4:C11** là danh sách thả xuống gồm **Pass** và **Fail**.", [dval("Rules", "C4:C11", "formula1", "Pass,Fail", 1)]))
    return Exam("buoi4-thi-dua-quan-ly-du-lieu" + ("-moi" if v else ""), "Session 4 - Data management challenge", "Buổi 4 - Thi đua quản lý dữ liệu", 35, [p])

def e_b4_cfdv():
    r = rnd(420); bk = Book(); sh = bk.sheet("Marks"); sh.set("A1", "Marks")
    tb = Table(sh, ["Student", "Math", "Physics", "Notes", "Status", "Age"], [[n_, r.randint(35, 100), r.randint(35, 100), None, None, None] for n_ in r.sample(NAMES, 10)], at="A3")
    p = Project("p1", "Conditional formatting and validation", "Conditional formatting và validation", "Use conditional formatting and data validation on the Marks worksheet.", "Dùng conditional formatting và data validation trên worksheet Marks.", bk)
    p.add(t_cf("Marks", "B4:B13", dict(type="cellIs", operator="greaterThanOrEqual", formula="90"), "highlight marks **90 or higher** (green fill, dark green text).", "tô sáng điểm **từ 90 trở lên** (nền xanh lá nhạt, chữ xanh đậm).", fill="C6EFCE", font="006100"))
    p.add(t_cf("Marks", "C4:C13", dict(type="top10", rank=3), "highlight the **top 3** Physics marks.", "tô sáng **3 điểm Physics cao nhất**.", fill="FFEB9C", font="9C5700"))
    p.add(t_cf("Marks", "A4:A13", dict(type="duplicateValues"), "highlight **duplicate** student names.", "tô sáng tên học sinh **bị trùng**.", fill="FFC7CE", font="9C0006"))
    p.add(t_cf("Marks", "B4:B13", dict(type="dataBar"), "add **data bars**.", "thêm **data bars**.") ) if False else None
    p.add(t_cf("Marks", "C4:C13", dict(type="expression", formula="C4<B4"), "use a formula rule so that Physics cells lower than the Math mark in the same row are highlighted.", "dùng quy tắc công thức để tô các ô Physics thấp hơn điểm Math cùng hàng."))
    p.add(t_dv("Marks", "E4:E13", dict(type="list", formula1="Pass,Fail,Absent"), "a drop-down list with **Pass, Fail, Absent**.", "danh sách thả xuống gồm **Pass, Fail, Absent**.", [dval("Marks", "E4:E13", "formula1", "Pass,Fail,Absent", 1)]))
    p.add(t_dv("Marks", "F4:F13", dict(type="whole", operator="between", formula1="16", formula2="60", promptTitle="Age", prompt="Enter an age from 16 to 60"), "whole numbers between **16 and 60** with the input message title \"Age\".", "số nguyên từ **16 đến 60** với tiêu đề thông báo nhập \"Age\".", [dval("Marks", "F4:F13", "operator", "between", 0.5), dval("Marks", "F4:F13", "formula1", "16", 0.5), dval("Marks", "F4:F13", "inputTitle", "Age", 0.5)]))
    p.add(t_dv("Marks", "D4:D13", dict(type="textLength", operator="lessThanOrEqual", formula1="20"), "text no longer than **20 characters**.", "văn bản dài **tối đa 20 ký tự**.", [dval("Marks", "D4:D13", "operator", "lessThanOrEqual", 1)]))
    return Exam("buoi4-thu-thach-cf-validation", "Session 4 - Challenge: conditional formatting and validation", "Buổi 4 - Thử thách conditional formatting và validation", 30, [p])

EXAMS = [e_b3_mock, e_b3_refs_mini, e_b3_thidua, e_b3_timloi, e_b4_mini, lambda: e_b4_thidua(0), lambda: e_b4_thidua(1), e_b4_cfdv]
