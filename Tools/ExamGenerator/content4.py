from core import *; from lib import *; from lib2 import *; from data import *

def mini_sheet(bk, name, header, rows, title=None):
    sh = bk.sheet(name)
    if title: sh.set("A1", title)
    return sh, Table(sh, header, rows, at="A3", header_style=True)

# ---------------------------------------------------------------- BUỔI 6
def e_b6_mini():
    r = rnd(601); bk = Book()
    months = MONTHS[:6]
    sh1, t1 = mini_sheet(bk, "Column", ["Month", "Sales"], [[m, r.choice([120, 150, 180, 210, 240])] for m in months], "Monthly sales")
    sh2, t2 = mini_sheet(bk, "Line", ["Month", "Visitors"], [[m, r.choice([300, 340, 410, 480, 520])] for m in months], "Website visitors")
    sh3, t3 = mini_sheet(bk, "Pie", ["Product", "Share"], [[p_, r.choice([10, 15, 20, 25, 30])] for p_ in r.sample(PRODUCTS, 5)], "Sales share")
    sh4, t4 = mini_sheet(bk, "Bar", ["Region", "Profit"], [[g, r.choice([40, 55, 70, 90])] for g in REGIONS], "Profit by region")
    p = Project("p1", "Basic charts", "Biểu đồ cơ bản", "Create one chart on each worksheet (Column, Line, Pie, Bar).", "Tạo một biểu đồ trên mỗi worksheet (Column, Line, Pie, Bar).", bk)
    p.add(t_chart("Column", "column", t1.all(), "Monthly sales", "D3", xt="Month", yt="Sales (units)", legend="none"))
    p.add(t_chart("Line", "line", t2.all(), "Website visitors", "D3", labels=True))
    p.add(t_chart("Pie", "pie", t3.all(), "Sales share by product", "D3", labels=True, legend="right"))
    p.add(t_chart("Bar", "bar", t4.all(), "Profit by region", "D3", xt="Region", yt="Profit"))
    return Exam("buoi6-bieu-do-co-ban-mini", "Session 6 - Basic charts (mini)", "Buổi 6 - Biểu đồ cơ bản (mini)", 20, [p])

def e_b6_thidua():
    r = rnd(610); bk = Book(); sh = bk.sheet("Sales"); sh.set("A1", "Quarterly sales")
    regs = REGIONS
    tb = Table(sh, ["Region", "Q1", "Q2", "Q3", "Total"], [row[:4] + [None] for row in quarters_rows(r, regs)], at="A3")
    sh2, t2 = mini_sheet(bk, "Share", ["Region", "Total"], [[g, r.randint(120, 260)] for g in regs], "Share of total")
    sh3, t3 = mini_sheet(bk, "Trend", ["Month", "Orders"], [[m, 100 + 15 * i + r.randint(-8, 8)] for i, m in enumerate(MONTHS[:8])], "Orders trend")
    sh4, t4 = mini_sheet(bk, "Combo", ["Month", "Revenue", "Margin"], [[m, r.choice([200, 240, 310, 360]), r.choice([0.12, 0.15, 0.2, 0.25])] for m in MONTHS[:6]], "Revenue and margin")
    p = Project("p1", "Charts challenge", "Thi đua biểu đồ", "Prepare the data and build the charts on the Sales, Share, Trend and Combo worksheets.", "Chuẩn bị dữ liệu và dựng biểu đồ trên các worksheet Sales, Share, Trend và Combo.", bk)
    p.add(t_rowfn(tb, "Total", ["Q1", "Q2", "Q3"], "SUM"))
    p.add(t_chart("Sales", "column", f"A3:D{tb.last}", "Sales by region and quarter", "H3", xt="Region", yt="Units", legend="bottom", labels=False))
    p.add(t_chart("Share", "pie", t2.all(), "Share of total sales", "D3", labels=True, legend="right"))
    p.add(t_chart("Trend", "line", t3.all(), "Orders trend", "D3", extra={"trendline": True}, legend="none"))
    # combo: cột (Revenue) + đường (Margin) trên trục phụ
    spec = dict(type="column", title="Revenue and margin", position="E3", series=[
        {"name": "B3", "values": f"B4:B{t4.last}", "categories": f"A4:A{t4.last}", "type": "column"},
        {"name": "C3", "values": f"C4:C{t4.last}", "categories": f"A4:A{t4.last}", "type": "line", "secondary": True}])
    def do_combo(bk_): bk_["Combo"].add("charts", spec)
    p.add(Task("On **Combo**, create a **combo chart**: Revenue as columns and Margin as a **line on the secondary axis**. Title it \"Revenue and margin\".",
               "Trên **Combo**, tạo **biểu đồ kết hợp**: Revenue dạng cột và Margin dạng **đường trên trục phụ**. Đặt tiêu đề \"Revenue and margin\".", O_CH,
               [chart("Combo", 1, "type", "combo", 1.5, hint="Chart Design > Change Chart Type > Combo"), chart("Combo", 1, "secondaryAxis", "true", 1.5), chart("Combo", 1, "title", "Revenue and margin", 1)], do_combo,
               "1. Select A3:C9.\n2. Insert > Charts > **Combo** > tick **Secondary Axis** for Margin and set its type to Line.", "1. Chọn A3:C9.\n2. Insert > Charts > **Combo** > tích **Secondary Axis** cho Margin và đặt kiểu Line."))
    p.add(t_style("Sales", tb.hdr(), bold=True, fill="00B0F0"))
    return Exam("buoi6-thi-dua-du-lieu-bieu-do", "Session 6 - Data and charts challenge", "Buổi 6 - Thi đua dữ liệu và biểu đồ", 35, [p])

def e_b6_pivot_moi():
    r = rnd(620); bk = Book(); sh = bk.sheet("Data"); sh.set("A1", "Sales records")
    rows = [[r.choice(REGIONS[:4]), r.choice(PRODUCTS[:4]), r.choice(["Q1", "Q2", "Q3", "Q4"]), r.choice([100, 150, 220, 340, 410, 500])] for _ in range(24)]
    tb = Table(sh, ["Region", "Product", "Quarter", "Sales"], rows, at="A3")
    for nm in ["Pivot1", "Pivot2", "Pivot3"]: bk.sheet(nm).set("A1", nm)
    p = Project("p1", "PivotTables", "PivotTable", "Create PivotTables from the Sales records on the Data worksheet. Place each PivotTable on the worksheet named in the task, starting at cell A3.", "Tạo PivotTable từ dữ liệu Sales records trên worksheet Data. Đặt mỗi PivotTable vào worksheet nêu trong đề, bắt đầu từ ô A3.", bk)
    p.add(t_pivot("Create a PivotTable on **Pivot1** (cell A3) that shows the **sum of Sales** for each **Region** (Region in Rows).", "Tạo PivotTable trên **Pivot1** (ô A3) hiển thị **tổng Sales** theo từng **Region** (Region ở Rows).",
                  [pivot("Pivot1", "count", "1", None, 1, hint="Insert > PivotTable > Existing Worksheet"), pivot("Pivot1", "rowField", "Region", None, 1), pivot("Pivot1", "summary", "Sales=sum", None, 1)]))
    p.add(t_pivot("On **Pivot2** (cell A3), create a PivotTable that shows the **average of Sales** for each **Product** (Rows) and each **Quarter** (Columns).", "Trên **Pivot2** (ô A3), tạo PivotTable hiển thị **trung bình Sales** theo **Product** (Rows) và **Quarter** (Columns).",
                  [pivot("Pivot2", "rowField", "Product", None, 1), pivot("Pivot2", "columnField", "Quarter", None, 1), pivot("Pivot2", "summary", "Sales=average", None, 2, hint="Value Field Settings > Average")],
                  "1. Insert > PivotTable (existing worksheet Pivot2!A3).\n2. Product to Rows, Quarter to Columns, Sales to Values.\n3. Value Field Settings > **Average**."))
    p.add(t_pivot("On **Pivot3** (cell A3), create a PivotTable that **counts** the records by **Region** and has **Quarter** as a **filter**.", "Trên **Pivot3** (ô A3), tạo PivotTable **đếm** số bản ghi theo **Region** và dùng **Quarter** làm **bộ lọc**.",
                  [pivot("Pivot3", "rowField", "Region", None, 1), pivot("Pivot3", "filterField", "Quarter", None, 1.5), pivot("Pivot3", "summary", "count", None, 1.5, hint="Value Field Settings > Count")]))
    return Exam("buoi6-thi-dua-pivot-moi", "Session 6 - PivotTable challenge", "Buổi 6 - Thi đua PivotTable", 25, [p])

def e_b6_cap(v=0):
    r = rnd(630 + v); bk = Book()
    sh1, t1 = mini_sheet(bk, "Sales", ["Month", "Online", "Store"], [[m, r.choice([80, 110, 140, 170]), r.choice([60, 90, 120, 150])] for m in MONTHS[:6]], "Sales by channel")
    sh1.add("charts", dict(type="column", title="Sales by channel", range=t1.all(), position="F3"))
    sh2, t2 = mini_sheet(bk, "Traffic", ["Week", "Visits"], [[f"W{i}", 200 + 30 * i + r.randint(-20, 20)] for i in range(1, 9)], "Visits per week")
    sh2.add("charts", dict(type="column", title="Visits", range=t2.all(), position="E3", legend="none"))
    sh3, t3 = mini_sheet(bk, "Mix", ["Product", "Units"], [[p_, r.choice([10, 20, 30, 40])] for p_ in r.sample(PRODUCTS, 5)], "Product mix")
    sh3.add("charts", dict(type="pie", title="Mix", range=t3.all(), position="D3"))
    sh4, t4 = mini_sheet(bk, "Profit", ["Quarter", "Cost", "Revenue"], [[q, r.choice([100, 130, 160]), r.choice([180, 210, 260])] for q in ["Q1", "Q2", "Q3", "Q4"]], "Cost vs revenue")
    sh4.add("charts", dict(type="column", title="Cost vs revenue", range=t4.all(), position="F3", legend="bottom"))
    p = Project("p1", "Advanced chart editing", "Chỉnh biểu đồ nâng cao", "Each worksheet already has a chart. Modify the charts as instructed.", "Mỗi worksheet đã có một biểu đồ. Hãy chỉnh các biểu đồ theo yêu cầu.", bk)
    p.add(t_chart_edit("Sales", 0, {"type": "line", "title": "Sales by channel (trend)", "dataLabels": True}, "change the chart to a **line** chart, retitle it \"Sales by channel (trend)\" and add data labels.", "đổi thành biểu đồ **đường**, đặt lại tiêu đề \"Sales by channel (trend)\" và thêm nhãn dữ liệu.",
                       [chart("Sales", 1, "type", "line", 1.5), chart("Sales", 1, "title", "Sales by channel (trend)", 1), chart("Sales", 1, "dataLabels", "true", 1)]))
    p.add(t_chart_edit("Traffic", 0, {"trendline": True, "xTitle": "Week", "yTitle": "Visits"}, "add a **linear trendline** and the axis titles \"Week\" (horizontal) and \"Visits\" (vertical).", "thêm **đường xu hướng tuyến tính** và tiêu đề trục \"Week\" (ngang), \"Visits\" (dọc).",
                       [chart("Traffic", 1, "trendline", "true", 1.5), chart("Traffic", 1, "axisTitleCategory", "Week", 1), chart("Traffic", 1, "axisTitleValue", "Visits", 1)]))
    p.add(t_chart_edit("Mix", 0, {"type": "doughnut", "dataLabels": True, "legend": "bottom"}, "change the chart to a **doughnut** chart, add data labels and move the legend to the bottom.", "đổi thành biểu đồ **doughnut**, thêm nhãn dữ liệu và chuyển chú giải xuống dưới.",
                       [chart("Mix", 1, "type", "doughnut", 1.5), chart("Mix", 1, "dataLabels", "true", 1), chart("Mix", 1, "legend", "bottom", 1)]))
    p.add(t_chart_edit("Profit", 0, {"grouping": "stacked", "legend": "none"}, "change the chart to a **stacked column** chart and remove the legend.", "đổi thành biểu đồ **cột xếp chồng** và xóa chú giải.",
                       [chart("Profit", 1, "type", "columnStacked", 2, hint="Change Chart Type > Stacked Column"), chart("Profit", 1, "legend", "none", 1)]))
    return Exam("buoi6-thu-thach-bieu-do-cap" + ("-moi" if v else ""), "Session 6 - Challenge: advanced charts", "Buổi 6 - Thử thách biểu đồ nâng cao", 30, [p])

# ---------------------------------------------------------------- BUỔI 7
def report_book(r, n=8, name="Report"):
    bk = Book(); sh = bk.sheet(name); sh.set("A1", "Regional sales report")
    tb = Table(sh, ["Region", "Product", "Units", "Revenue", "Share"], [[r.choice(REGIONS + CITIES), r.choice(PRODUCTS), r.randint(10, 90), r.choice([1500, 2300, 4100, 5600, 7200]), 0.1] for _ in range(n)], at="A3")
    return bk, sh, tb

def e_b7_mock():
    r = rnd(701); bk, sh, tb = report_book(r, 12)
    notes = bk.sheet("Notes"); notes.put("A1", [["Notes"], ["Back to report"]])
    p1 = Project("p1", "Print setup", "Thiết lập in", "Prepare the Report worksheet for printing.", "Chuẩn bị worksheet Report để in.", bk)
    p1.add(t_page("Report", {"orientation": "landscape", "paperSize": "a4"}, [page("Report", "orientation", "landscape", 1), page("Report", "paperSize", "a4", 1)], "set the orientation to **Landscape** and the paper size to **A4**.", "đặt hướng giấy **Landscape** và khổ giấy **A4**."))
    p1.add(t_page("Report", {"fitToWidth": 1, "fitToHeight": 0}, [page("Report", "fitToWidth", "1", 1), page("Report", "fitToHeight", "0", 1)], "scale the sheet so that **all columns fit on one page** (width 1 page, height automatic).", "co giãn để **tất cả cột vừa một trang** (rộng 1 trang, cao tự động)."))
    p1.add(t_page("Report", {"titleRows": "3:3"}, [page("Report", "printTitleRows", "3:3", 2, hint="Page Layout > Print Titles")], "repeat **row 3** (the column headings) at the top of every printed page.", "lặp lại **hàng 3** (tiêu đề cột) ở đầu mỗi trang in."))
    p1.add(t_page("Report", {"footer": "Page &P of &N"}, [page("Report", "footer", "~Page", 1), page("Report", "pageNumber", "true", 1)], "add a footer with the page number (for example \"Page 1 of 3\").", "thêm footer có số trang (ví dụ \"Page 1 of 3\")."))
    r2 = rnd(702); bk2 = Book(); d = bk2.sheet("Directory"); d.set("A1", "Contact directory")
    dt = Table(d, ["Name", "Email", "Dept", "Phone"], [[nm, f"{nm.lower()}@example.com", r2.choice(DEPTS), f"0{r2.randint(900000000, 999999999)}"] for nm in r2.sample(NAMES, 14)], at="A3")
    bk2.sheet("Help").put("A1", [["Help page"]])
    p2 = Project("p2", "Navigation", "Điều hướng", "Make the Directory worksheet easier to use.", "Làm worksheet Directory dễ dùng hơn.", bk2)
    p2.add(t_freeze("Directory", 3, 1))
    p2.add(t_hyperlink("Directory", "F1", location="Help!A1", display="Help"))
    p2.add(t_comment("Directory", "A3", "Sorted by joining date"))
    p2.add(t_hide_sheet("Help"))
    r3 = rnd(703); bk3 = Book(); s3 = bk3.sheet("Summary"); s3.set("A1", "Final workbook settings")
    s3.put("A3", [["Region", "Revenue"]] + [[g, r3.choice([1200, 2400, 3600])] for g in REGIONS])
    p3 = Project("p3", "Workbook settings", "Thiết lập workbook", "Finish the workbook.", "Hoàn thiện workbook.", bk3)
    p3.add(t_props(title="Regional summary", author="Finance team"))
    p3.add(t_name("RevenueData", "Summary!$B$4:$B$8", "the revenue values", "các giá trị doanh thu"))
    p3.add(t_zoom_grid("Summary", 110, grid=False))
    p3.add(t_protect("Summary"))
    return Exam("buoi7-mock-mini-exam", "Session 7 - Mock mini exam (finishing a report)", "Buổi 7 - Mock mini exam (hoàn thiện báo cáo)", 45, [p1, p2, p3])

def e_b7_mock_moi():
    r = rnd(710); bk = Book(); sh = bk.sheet("Summary"); sh.set("A1", "Quarterly summary")
    sh.put("A3", [["Region", "Revenue"]] + [[g, r.choice([1500, 2500, 3500])] for g in REGIONS[:4]])
    bk.sheet("Archive").put("A1", [["Old data"]])
    p = Project("p1", "Finishing touches", "Hoàn thiện", "Apply the final settings to the workbook.", "Áp dụng các thiết lập cuối cùng cho workbook.", bk)
    p.add(t_props(title="Quarterly summary", subject="Finance"))
    p.add(t_tabcolor("Summary", "00B050"))
    p.add(t_hide_sheet("Archive"))
    p.add(t_freeze("Summary", 3))
    p.add(t_page("Summary", {"orientation": "landscape"}, [page("Summary", "orientation", "landscape", 2)], "set the page orientation to **Landscape**.", "đặt hướng giấy **Landscape**."))
    return Exam("buoi7-mock-mini-exam-moi", "Session 7 - Mock mini exam (short)", "Buổi 7 - Mock mini exam (ngắn)", 20, [p])

def e_b7_sua_loi():
    r = rnd(720); bk = Book(); sh = bk.sheet("Sales"); sh.set("A1", "Sales file with errors")
    rows = [[g, str(r.choice([10, 20, 30, 40])), r.choice([12, 18, 25]), None] for g in REGIONS]
    tb = Table(sh, ["Region", "Units", "Price", "Revenue"], rows, at="A3")
    for i in range(tb.n): sh.set(f"D{4 + i}", f"=B{4 + i}*C{4 + i}")           # B là văn bản -> nhân vẫn ra số trong Excel nhưng COUNT/SUM thì không
    sh.put("G3", [["Internal code"]] + [["x"]] * 5); sh.extra["hiddenColumns"] = ["G"]
    sh.put(f"A{tb.last + 2}", [["Total units"], ["Average price"]])
    sh.set(f"B{tb.last + 2}", f"=SUM(B4:B{tb.last})")
    units = [int(row[1]) for row in rows]
    p = Project("p1", "Broken file", "File bị lỗi", "This file contains several mistakes. Fix them all.", "File này có nhiều lỗi. Hãy sửa tất cả.", bk)
    p.add(t_text_to_numbers(tb, "Units"))
    p.add(Task(f"The total units in **B{tb.last + 2}** shows 0 because the Units were text. After fixing the Units column it must show the correct total ({sum(units)}). Make sure the cell contains a **SUM** formula.", f"Tổng số lượng ở **B{tb.last + 2}** hiển thị 0 vì Units là văn bản. Sau khi sửa cột Units, ô này phải hiển thị tổng đúng ({sum(units)}). Đảm bảo ô chứa công thức **SUM**.", O_FN,
               [fu("Sales", f"B{tb.last + 2}", "SUM(", pts=1), cv("Sales", f"B{tb.last + 2}", sum(units), 1.5)], lambda bk_: None, "1. Convert the Units to numbers.\n2. The SUM updates automatically.", "1. Chuyển cột Units thành số.\n2. SUM sẽ tự cập nhật."))
    p.add(t_summary_fn("Sales", f"B{tb.last + 3}", f"=AVERAGE({tb.rng('Price')})", sum(rw[2] for rw in rows) / len(rows), "AVERAGE(", "the average price (this cell is empty)", "giá trung bình (ô này đang trống)"))
    p.add(t_numfmt(tb, "Revenue", "@currency:0", "**Currency** with no decimals", "**Currency** không có số lẻ", '"$"#,##0'))
    p.add(t_unhide_col("Sales", "G"))
    p.add(t_style("Sales", tb.hdr(), bold=True, fill="FFFF00", align="Center"))
    p.add(t_freeze("Sales", 3))
    p.add(t_page("Sales", {"orientation": "landscape"}, [page("Sales", "orientation", "landscape", 2)], "set the orientation to **Landscape** for printing.", "đặt hướng giấy **Landscape** để in."))
    return Exam("buoi7-thi-dua-sua-file-loi", "Session 7 - Fix the broken file", "Buổi 7 - Thi đua sửa file lỗi", 35, [p])

def finishing(v):
    r = rnd(730 + v); bk, sh, tb = report_book(r, 10)
    bk.sheet("Notes").put("A1", [["Notes page"]])
    sh.put("G3", [["Comment"]] + [[""]] * 10)
    cities = ("A1:E14", "1:3")
    p = Project("p1", "Report finishing", "Hoàn thiện báo cáo", "Finish the Report worksheet so that it is ready to be printed and shared.", "Hoàn thiện worksheet Report để sẵn sàng in và chia sẻ.", bk)
    p.add(t_page("Report", {"paperSize": "a4", "orientation": "landscape", "margins": "narrow"}, [page("Report", "paperSize", "a4", 1), page("Report", "orientation", "landscape", 1), page("Report", "marginPreset", "narrow", 1)], "paper size **A4**, orientation **Landscape**, **Narrow** margins.", "khổ giấy **A4**, hướng **Landscape**, lề **Narrow**."))
    p.add(t_page("Report", {"printArea": "A1:E" + str(tb.last)}, [page("Report", "printArea", f"A1:E{tb.last}", 2, hint="Page Layout > Print Area > Set Print Area")], f"set the **print area** to **A1:E{tb.last}**.", f"đặt **vùng in** là **A1:E{tb.last}**."))
    p.add(t_page("Report", {"titleRows": "3:3", "fitToWidth": 1, "fitToHeight": 0}, [page("Report", "printTitleRows", "3:3", 1.5), page("Report", "fitToWidth", "1", 0.75), page("Report", "fitToHeight", "0", 0.75)], "repeat row 3 on every page and fit **all columns on one page**.", "lặp hàng 3 trên mọi trang và cho **tất cả cột vừa một trang**."))
    p.add(t_page("Report", {"header": "Regional sales report", "footer": "Page &P of &N", "centerHorizontally": True}, [page("Report", "header", "~Regional sales", 1), page("Report", "footer", "~Page", 1), page("Report", "pageNumber", "true", 0.5), page("Report", "centerHorizontally", "true", 0.5)], "add the header \"Regional sales report\", a footer with the page number and center the data horizontally on the page.", "thêm header \"Regional sales report\", footer có số trang và căn giữa dữ liệu theo chiều ngang trang."))
    p.add(t_hyperlink("Report", "G1", location="Notes!A1", display="See notes"))
    p.add(t_comment("Report", "D3", "Revenue in USD"))
    p.add(t_props(title="Regional sales report", author="Sales team", keywords="sales;report"))
    p.add(t_name("RevenueRange", f"Report!$D$4:$D${tb.last}", "the Revenue values", "các giá trị Revenue"))
    return Exam("buoi7-thu-thach-hoan-thien-bao-cao" + ("-moi" if v else ""), "Session 7 - Challenge: finish the report", "Buổi 7 - Thử thách hoàn thiện báo cáo", 35, [p])

def e_b7_view():
    r = rnd(740); bk = Book(); sh = bk.sheet("Roster"); sh.set("A1", "Long roster")
    tb = Table(sh, ["ID", "Name", "Dept", "Salary", "City", "Phone"], [[i, nm, r.choice(DEPTS), r.choice([900, 1200, 1500]), r.choice(CITIES), "0123"] for i, nm in enumerate(NAMES * 2, 1)], at="A3")
    sh.put("H3", [["Internal"]] + [["x"]] * 5)
    bk.sheet("Scratch").put("A1", [["scratch"]])
    p = Project("p1", "View settings", "Thiết lập hiển thị", "Adjust how the Roster worksheet is displayed.", "Điều chỉnh cách hiển thị worksheet Roster.", bk)
    p.add(t_freeze("Roster", 3, 2))
    p.add(t_zoom_grid("Roster", 90, grid=False))
    p.add(t_hide_col("Roster", "H"))
    p.add(t_tabcolor("Roster", "FFC000"))
    p.add(t_hide_sheet("Scratch"))
    return Exam("buoi7-view-freeze-mini", "Session 7 - View and freeze panes (mini)", "Buổi 7 - View và freeze (mini)", 15, [p])

EXAMS = [e_b6_mini, e_b6_thidua, e_b6_pivot_moi, lambda: e_b6_cap(0), lambda: e_b6_cap(1), e_b7_mock, e_b7_mock_moi, e_b7_sua_loi, lambda: finishing(0), lambda: finishing(1), e_b7_view]
