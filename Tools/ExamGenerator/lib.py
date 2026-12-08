"""Thư viện mẫu task: mỗi hàm trả về Task (đề EN + VI, check, đáp án, lời giải)."""
import copy, random, statistics
from core import *

O_DATA = "MO-210 | Manage data in cells and ranges"
O_WS = "MO-210 | Manage worksheets and workbooks"
O_TBL = "MO-210 | Manage tables and table data"
O_FN = "MO-210 | Formulas and functions"
O_CH = "MO-210 | Manage charts"

COLORS = {"FFFF00": "Yellow", "92D050": "Light Green", "00B050": "Green", "00B0F0": "Light Blue", "0070C0": "Blue", "FF0000": "Red",
          "FFC000": "Orange", "C00000": "Dark Red", "7030A0": "Purple", "002060": "Dark Blue"}
COLORS_VI = {"Yellow": "Vàng", "Light Green": "Xanh lá nhạt", "Green": "Xanh lá", "Light Blue": "Xanh dương nhạt", "Blue": "Xanh dương", "Red": "Đỏ",
             "Orange": "Cam", "Dark Red": "Đỏ đậm", "Purple": "Tím", "Dark Blue": "Xanh dương đậm"}

def b(x): return f"**{x}**"

# ------------------------------------------------------------------ nhập liệu, kiểu dữ liệu
def t_enter(sh, items, obj=O_DATA):
    parts = [f"{b(c)}: {v}" for c, v in items]; parts_vi = parts
    def do(bk):
        for c, v in items: bk[sh].set(c, v)
    return Task(f"On the {b(sh)} worksheet, enter the following values: " + "; ".join(parts) + ".",
                f"Trên worksheet {b(sh)}, nhập các giá trị sau: " + "; ".join(parts_vi) + ".", obj,
                [cv(sh, c, v, hint="Type the value exactly as shown") for c, v in items], do,
                "1. Select each cell.\n2. Type the value and press Enter.", "1. Chọn từng ô.\n2. Gõ giá trị rồi nhấn Enter.")

def t_text_code(sh, cell, code):
    return Task(f"In cell {b(cell)} of {b(sh)}, enter the code {b(code)} so that the leading zeros are kept (the cell must contain text).",
                f"Ở ô {b(cell)} của {b(sh)}, nhập mã {b(code)} sao cho giữ nguyên các số 0 đứng đầu (ô phải chứa văn bản).", O_DATA,
                [cv(sh, cell, code, 2, hint="Format the cell as Text first, or type an apostrophe before the code")],
                lambda bk: bk[sh].set(cell, code),
                "1. Select the cell > Home > Number format > **Text**.\n2. Type the code.\n(or type an apostrophe ' first)", "1. Chọn ô > Home > Number format > **Text**.\n2. Gõ mã.\n(hoặc gõ dấu nháy ' trước mã)")

def t_autofill(sh, first_cell, labels, what_en, what_vi):
    r0, c0 = rc(first_cell)
    def do(bk):
        for i, l in enumerate(labels): bk[sh].set(addr(r0 + i, c0), l)
    last = addr(r0 + len(labels) - 1, c0)
    chk = [cv(sh, first_cell, labels[0]), cv(sh, addr(r0 + len(labels) // 2, c0), labels[len(labels) // 2]), cv(sh, last, labels[-1])]
    return Task(f"On the {b(sh)} worksheet, use **AutoFill** to complete {b(first_cell + ':' + last)} with {what_en}.",
                f"Trên worksheet {b(sh)}, dùng **AutoFill** điền đầy {b(first_cell + ':' + last)} với {what_vi}.", O_DATA, chk, do,
                f"1. Type the first value in {first_cell}.\n2. Drag the fill handle down to {last}.", f"1. Gõ giá trị đầu vào {first_cell}.\n2. Kéo nút fill handle xuống {last}.")

def t_text_to_numbers(tb, h, pts=3):
    col = tb.col(h); rng = tb.rng(h); vals = [float(v) if "." in str(v) else int(v) for v in tb.values(h)]   # giá trị số thật sau khi chuyển
    def do(bk):
        for i, v in enumerate(vals): bk[tb.name].set(tb.cell(h, i), v)
    return Task(f"The values in column {b(h)} ({b(rng)}) on {b(tb.name)} were imported as **text**, so they cannot be calculated. Convert them to real numbers.",
                f"Các giá trị ở cột {b(h)} ({b(rng)}) trên {b(tb.name)} bị nhập thành **văn bản** nên không tính toán được. Hãy chuyển chúng thành số thật.", O_DATA,
                [stat(tb.name, rng, "countNumbers", tb.n, pts - 1, hint="Select the cells, use the warning icon > Convert to Number"),
                 cv(tb.name, tb.cell(h, 0), vals[0]), ],
                do, "1. Select the cells.\n2. Select the yellow warning icon > **Convert to Number**.", "1. Chọn các ô.\n2. Bấm biểu tượng cảnh báo màu vàng > **Convert to Number**.")

def t_clear(sh, rng):
    def do(bk): bk[sh].clear(rng)
    return Task(f"Delete all the data in {b(rng)} on {b(sh)} (keep the rest of the worksheet).", f"Xóa toàn bộ dữ liệu trong {b(rng)} trên {b(sh)} (giữ nguyên phần còn lại).", O_DATA,
                [stat(sh, rng, "count", 0, 2)], do, "1. Select the range.\n2. Press **Delete**.", "1. Chọn vùng.\n2. Nhấn **Delete**.")

# ------------------------------------------------------------------ định dạng
STYLE_PHRASE = {"bold": ("bold", "in đậm"), "italic": ("italic", "in nghiêng"), "underline": ("underline", "gạch chân"), "wrap": ("wrap text", "xuống dòng trong ô"),
                "border": ("all borders", "viền cho mọi ô")}
def t_style(sh, rng, pts=None, obj=O_DATA, **st):
    en, vi, chk = [], [], []
    for k, v in st.items():
        if k in ("bold", "italic", "underline"):
            en.append(STYLE_PHRASE[k][0]); vi.append(STYLE_PHRASE[k][1]); chk.append(cp(sh, rng, {"bold": "bold", "italic": "italic", "underline": "underline"}[k], "true"))
        elif k == "wrap": en.append("wrap text"); vi.append("xuống dòng trong ô (Wrap Text)"); chk.append(cp(sh, rng, "wrapText", "true"))
        elif k == "fill":
            n = COLORS[v]; en.append(f"{n} fill color (Standard Colors)"); vi.append(f"màu nền {COLORS_VI[n]} (Standard Colors)"); chk.append(cp(sh, rng, "fillColor", v))
        elif k == "fontColor":
            n = COLORS[v]; en.append(f"{n} font color (Standard Colors)"); vi.append(f"màu chữ {COLORS_VI[n]} (Standard Colors)"); chk.append(cp(sh, rng, "fontColor", v))
        elif k == "align": en.append(f"{v.lower()} alignment"); vi.append(f"căn {v.lower()}"); chk.append(cp(sh, rng, "horizontalAlignment", v))
        elif k == "border":
            en.append("all borders"); vi.append("viền cho mọi ô (All Borders)")
            chk += [cp(sh, rng, "borderBottom", "any", 0.5), cp(sh, rng, "borderRight", "any", 0.5)]
        elif k == "fontSize": en.append(f"font size {v}"); vi.append(f"cỡ chữ {v}"); chk.append(cp(sh, rng, "fontSize", str(v)))
        elif k == "fontName": en.append(f"font {v}"); vi.append(f"phông {v}"); chk.append(cp(sh, rng, "fontName", v))
        elif k == "indent": en.append(f"indent level {v}"); vi.append(f"thụt lề {v} cấp"); chk.append(cp(sh, rng, "indent", str(v)))
    def do(bk): bk[sh].style(rng, **st)
    return Task(f"On the {b(sh)} worksheet, format {b(rng)} with: " + ", ".join(en) + ".", f"Trên worksheet {b(sh)}, định dạng {b(rng)} với: " + ", ".join(vi) + ".", obj, chk, do,
                f"1. Select {rng}.\n2. Use the Home tab (Font, Alignment, Number groups) to apply the formatting.", f"1. Chọn {rng}.\n2. Dùng tab Home (nhóm Font, Alignment, Number) để áp dụng.")

def t_numfmt(tb, h, token, label_en, label_vi, sample_fmt):
    """token: @currency:2, @percent:0, @comma:0, @date ... ; sample_fmt: mã định dạng dùng cho đáp án."""
    rng = tb.rng(h)
    def do(bk): bk[tb.name].style(rng, numberFormat=sample_fmt)
    return Task(f"Format the values in {b(rng)} on {b(tb.name)} as {label_en}.", f"Định dạng các giá trị trong {b(rng)} trên {b(tb.name)} theo kiểu {label_vi}.", O_DATA,
                [nf(tb.name, tb.cell(h, 0), token, pts=1, hint="Home > Number group"), nf(tb.name, tb.cell(h, tb.n - 1), token, pts=1)], do,
                f"1. Select {rng}.\n2. Home > Number format list (or the buttons in the Number group) > choose the format.", f"1. Chọn {rng}.\n2. Home > danh sách Number format (hoặc các nút trong nhóm Number) > chọn định dạng.")

def t_merge(sh, rng, center=True):
    first = rng.split(":")[0]
    chk = [merged(sh, rng, 2, hint="Home > Merge & Center")] + ([cp(sh, first, "horizontalAlignment", "Center")] if center else [])
    def do(bk):
        bk[sh].style(rng, merge=True, **({"align": "Center"} if center else {}))
    return Task(f"Merge {b(rng)} on {b(sh)}" + (" and center the title." if center else "."), f"Gộp {b(rng)} trên {b(sh)}" + (" và căn giữa tiêu đề." if center else "."), O_DATA, chk, do,
                f"1. Select {rng}.\n2. Home > **Merge & Center**.", f"1. Chọn {rng}.\n2. Home > **Merge & Center**.")

def t_colwidth(sh, col, width):
    def do(bk): bk[sh].extra.setdefault("columnWidths", {})[col] = width
    return Task(f"Set the width of column {b(col)} on {b(sh)} to {b(width)} characters.", f"Đặt độ rộng cột {b(col)} trên {b(sh)} là {b(width)} ký tự.", O_DATA,
                [shp(sh, "columnWidth", width, cell=f"{col}1", tol=1.0, pts=2)], do,
                f"1. Right-click the column {col} header > **Column Width**.\n2. Type {width}.", f"1. Chuột phải tiêu đề cột {col} > **Column Width**.\n2. Gõ {width}.")

def t_rowheight(sh, row, height):
    def do(bk): bk[sh].extra.setdefault("rowHeights", {})[str(row)] = height
    return Task(f"Set the height of row {b(row)} on {b(sh)} to {b(height)} points.", f"Đặt chiều cao hàng {b(row)} trên {b(sh)} là {b(height)} point.", O_DATA,
                [shp(sh, "rowHeight", height, cell=f"A{row}", tol=1.0, pts=2)], do,
                f"1. Right-click the row {row} header > **Row Height**.\n2. Type {height}.", f"1. Chuột phải tiêu đề hàng {row} > **Row Height**.\n2. Gõ {height}.")

def t_hide_col(sh, col):
    def do(bk): bk[sh].extra.setdefault("hiddenColumns", []).append(col)
    return Task(f"Hide column {b(col)} on {b(sh)}.", f"Ẩn cột {b(col)} trên {b(sh)}.", O_WS, [shp(sh, "columnHidden", "true", cell=f"{col}1", pts=2)], do,
                f"1. Right-click the column {col} header > **Hide**.", f"1. Chuột phải tiêu đề cột {col} > **Hide**.")

def t_freeze(sh, rows, cols=0):
    def do(bk):
        bk[sh].extra["freezeRows"] = rows
        if cols: bk[sh].extra["freezeColumns"] = cols
    chk = [shp(sh, "freezeRows", str(rows), pts=1.5)] + ([shp(sh, "freezeColumns", str(cols), pts=1.5)] if cols else [shp(sh, "freezeColumns", "0", pts=0.5)])
    what = f"the top {rows} row(s)" + (f" and the first {cols} column(s)" if cols else "")
    what_vi = f"{rows} hàng đầu" + (f" và {cols} cột đầu" if cols else "")
    return Task(f"On the {b(sh)} worksheet, freeze {what} so they stay visible while scrolling.", f"Trên worksheet {b(sh)}, cố định (freeze) {what_vi} để luôn hiển thị khi cuộn.", O_WS, chk, do,
                f"1. Select the cell just below{' and to the right of' if cols else ''} the area to freeze.\n2. View > Freeze Panes > **Freeze Panes**.", "1. Chọn ô ngay dưới (và bên phải) vùng cần cố định.\n2. View > Freeze Panes > **Freeze Panes**.")

def t_zoom_grid(sh, zoom, grid=False):
    def do(bk): bk[sh].extra["zoom"] = zoom; bk[sh].extra["showGridlines"] = grid
    return Task(f"On {b(sh)}, set the zoom to {b(str(zoom) + '%')}" + ("" if grid else " and hide the gridlines") + ".", f"Trên {b(sh)}, đặt zoom {b(str(zoom) + '%')}" + ("" if grid else " và ẩn đường lưới (gridlines)") + ".", O_WS,
                [shp(sh, "zoom", str(zoom), pts=1)] + ([] if grid else [shp(sh, "showGridlines", "false", pts=1)]), do,
                "1. View > **Zoom** > Custom.\n2. View > untick **Gridlines**.", "1. View > **Zoom** > Custom.\n2. View > bỏ chọn **Gridlines**.")

def t_tabcolor(sh, color):
    def do(bk): bk[sh].extra["tabColor"] = color
    n = COLORS.get(color, color)
    return Task(f"Change the tab color of the {b(sh)} worksheet to {n}.", f"Đổi màu tab của worksheet {b(sh)} thành {COLORS_VI.get(n, n)}.", O_WS, [shp(sh, "tabColor", color, pts=2)], do,
                "1. Right-click the sheet tab > **Tab Color**.", "1. Chuột phải tab sheet > **Tab Color**.")

def t_make_table(tb, style="TableStyleMedium2", name=None):
    def do(bk): bk[tb.name].add("tables", {"name": name or "tblData", "range": tb.all(), "style": style})
    chk = [tbl(tb.name, tb.all(), style, pts=2, hint="Insert > Table (My table has headers) or Ctrl+T")]
    return Task(f"Convert the data in {b(tb.all())} on {b(tb.name)} to an Excel **Table** with the style **{style.replace('TableStyle', 'Table Style ')}**.",
                f"Chuyển dữ liệu {b(tb.all())} trên {b(tb.name)} thành **Table** của Excel với style **{style.replace('TableStyle', 'Table Style ')}**.", O_TBL, chk, do,
                f"1. Select a cell in the data.\n2. Insert > **Table** (My table has headers) > OK.\n3. Table Design > choose the style.", "1. Chọn một ô trong dữ liệu.\n2. Insert > **Table** (My table has headers) > OK.\n3. Table Design > chọn style.")

# ------------------------------------------------------------------ công thức
def t_rowfn(tb, target, src_cols, fn="SUM", pts=3):
    """Tính theo từng hàng: =SUM(B4:D4) ... fn: SUM, AVERAGE, MAX, MIN."""
    def val(row):
        xs = [row[tb.headers.index(h)] for h in src_cols]
        return {"SUM": sum, "AVERAGE": lambda v: sum(v) / len(v), "MAX": max, "MIN": min}[fn](xs)
    c1, c2 = tb.col(src_cols[0]), tb.col(src_cols[-1])
    def do(bk):
        for i, row in enumerate(tb.rows):
            bk[tb.name].set(tb.cell(target, i), f"={fn}({c1}{tb.first + i}:{c2}{tb.first + i})")
    exp = [val(r) for r in tb.rows]
    name = {"SUM": "total", "AVERAGE": "average", "MAX": "highest value", "MIN": "lowest value"}[fn]
    name_vi = {"SUM": "tổng", "AVERAGE": "trung bình", "MAX": "giá trị lớn nhất", "MIN": "giá trị nhỏ nhất"}[fn]
    mid = tb.n // 2
    chk = [fu(tb.name, tb.cell(target, 0), fn + "(", pts=1, hint=f"Use the {fn} function"), cv(tb.name, tb.cell(target, 0), exp[0]), cv(tb.name, tb.cell(target, mid), exp[mid]), cv(tb.name, tb.cell(target, tb.n - 1), exp[-1])]
    return Task(f"In column {b(target)} ({b(tb.rng(target))}) of {b(tb.name)}, use the **{fn}** function to calculate the {name} of {src_cols[0]}–{src_cols[-1]} for every row.",
                f"Ở cột {b(target)} ({b(tb.rng(target))}) của {b(tb.name)}, dùng hàm **{fn}** tính {name_vi} của {src_cols[0]}–{src_cols[-1]} cho từng hàng.", O_FN, chk, do,
                f"1. In {tb.cell(target, 0)} type =${fn}({c1}{tb.first}:{c2}{tb.first}) and press Enter.\n2. Double-click the fill handle to copy down.".replace("=$", "="),
                f"1. Ở {tb.cell(target, 0)} gõ ={fn}({c1}{tb.first}:{c2}{tb.first}) rồi Enter.\n2. Nhấp đúp fill handle để sao chép xuống.")

def t_colfn(tb, h, fn, out_cell, label_en=None, label_vi=None, sheet=None):
    vals = [v for v in tb.values(h)]
    f = {"SUM": sum, "AVERAGE": lambda v: sum(v) / len(v), "MAX": max, "MIN": min, "COUNT": len}[fn]
    exp = f(vals); sh = sheet or tb.name
    def do(bk): bk[sh].set(out_cell, f"={fn}({tb.rng(h)})" if sh == tb.name else f"={fn}({tb.qrng(h)})")
    ex_n = {"SUM": "total", "AVERAGE": "average", "MAX": "highest value", "MIN": "lowest value", "COUNT": "number of numeric entries"}[fn]
    ex_v = {"SUM": "tổng", "AVERAGE": "trung bình", "MAX": "giá trị lớn nhất", "MIN": "giá trị nhỏ nhất", "COUNT": "số ô chứa số"}[fn]
    return Task(f"In cell {b(out_cell)} of {b(sh)}, use **{fn}** to calculate the {ex_n} of {b(h)} ({b(tb.rng(h))}).", f"Ở ô {b(out_cell)} của {b(sh)}, dùng **{fn}** tính {ex_v} của {b(h)} ({b(tb.rng(h))}).", O_FN,
                [fu(sh, out_cell, fn + "(", pts=1), cv(sh, out_cell, exp, pts=2)], do,
                f"1. Select {out_cell}.\n2. Type ={fn}({tb.rng(h)}) and press Enter.", f"1. Chọn {out_cell}.\n2. Gõ ={fn}({tb.rng(h)}) rồi Enter.")

def t_calc(tb, target, expr_en, expr_vi, fmla_fn, val_fn, pts=3):
    """Cột tính toán tự do: fmla_fn(row_number) -> '=B4*C4'; val_fn(row) -> giá trị."""
    def do(bk):
        for i in range(tb.n): bk[tb.name].set(tb.cell(target, i), fmla_fn(tb.first + i))
    exp = [val_fn(r) for r in tb.rows]; mid = tb.n // 2
    chk = [cp(tb.name, tb.cell(target, 0), "hasFormula", "true", 1, hint="Use a formula, do not type the result"), cv(tb.name, tb.cell(target, 0), exp[0]), cv(tb.name, tb.cell(target, mid), exp[mid]), cv(tb.name, tb.cell(target, tb.n - 1), exp[-1])]
    return Task(f"In column {b(target)} ({b(tb.rng(target))}) of {b(tb.name)}, calculate {expr_en} for every row using a formula.", f"Ở cột {b(target)} ({b(tb.rng(target))}) của {b(tb.name)}, dùng công thức tính {expr_vi} cho từng hàng.", O_FN, chk, do,
                f"1. In {tb.cell(target, 0)} type the formula {fmla_fn(tb.first)} and press Enter.\n2. Double-click the fill handle to copy it down.", f"1. Ở {tb.cell(target, 0)} gõ công thức {fmla_fn(tb.first)} rồi Enter.\n2. Nhấp đúp fill handle để sao chép xuống.")

def t_abs(tb, target, rate_cell, expr_fn, val_fn, expr_en, expr_vi):
    """Tham chiếu tuyệt đối tới ô tham số (vd $F$1)."""
    ab = "$" + rate_cell[0] + "$" + rate_cell[1:]
    def do(bk):
        for i in range(tb.n): bk[tb.name].set(tb.cell(target, i), expr_fn(tb.first + i, ab))
    exp = [val_fn(r) for r in tb.rows]; mid = tb.n // 2
    chk = [fu(tb.name, tb.cell(target, 0), ab, pts=1.5, hint="Lock the rate cell with $ (F4)"), fu(tb.name, tb.cell(target, tb.n - 1), ab, pts=0.5), cv(tb.name, tb.cell(target, mid), exp[mid]), cv(tb.name, tb.cell(target, tb.n - 1), exp[-1])]
    return Task(f"In column {b(target)} ({b(tb.rng(target))}) of {b(tb.name)}, calculate {expr_en} using the value in {b(rate_cell)}. Use an **absolute reference** so the formula can be copied down correctly.",
                f"Ở cột {b(target)} ({b(tb.rng(target))}) của {b(tb.name)}, tính {expr_vi} dựa trên giá trị ở {b(rate_cell)}. Dùng **tham chiếu tuyệt đối** để sao chép công thức xuống đúng.", O_FN, chk, do,
                f"1. In {tb.cell(target, 0)} type {expr_fn(tb.first, ab)}.\n2. Press F4 on the rate cell reference to add the $ signs.\n3. Copy the formula down.", f"1. Ở {tb.cell(target, 0)} gõ {expr_fn(tb.first, ab)}.\n2. Nhấn F4 trên tham chiếu ô tham số để thêm dấu $.\n3. Sao chép công thức xuống.")

def t_cross(sh, cell, src_ref, expected, label_en, label_vi, src_sheet):
    def do(bk): bk[sh].set(cell, "=" + src_ref)
    return Task(f"In cell {b(cell)} of {b(sh)}, show {label_en} by referencing {b(src_ref)} on the {b(src_sheet)} worksheet (use a formula).", f"Ở ô {b(cell)} của {b(sh)}, hiển thị {label_vi} bằng cách tham chiếu {b(src_ref)} trên worksheet {b(src_sheet)} (dùng công thức).", O_FN,
                [fu(sh, cell, src_sheet, pts=1), cv(sh, cell, expected, pts=2)], do, f"1. In {cell} type = then select {src_ref} on {src_sheet}.\n2. Press Enter.", f"1. Ở {cell} gõ = rồi chọn {src_ref} trên {src_sheet}.\n2. Nhấn Enter.")

def t_if(tb, target, cond_fn, tv, fv, cond_en, cond_vi, fmla_fn, pts=3):
    def do(bk):
        for i in range(tb.n): bk[tb.name].set(tb.cell(target, i), fmla_fn(tb.first + i))
    exp = [tv if cond_fn(r) else fv for r in tb.rows]; mid = tb.n // 2
    chk = [fu(tb.name, tb.cell(target, 0), "IF(", pts=1, hint="Use the IF function"), cv(tb.name, tb.cell(target, 0), exp[0]), cv(tb.name, tb.cell(target, mid), exp[mid]), cv(tb.name, tb.cell(target, tb.n - 1), exp[-1])]
    return Task(f"In column {b(target)} ({b(tb.rng(target))}) of {b(tb.name)}, use the **IF** function to show \"{tv}\" {cond_en}; otherwise show \"{fv}\".", f"Ở cột {b(target)} ({b(tb.rng(target))}) của {b(tb.name)}, dùng hàm **IF** hiển thị \"{tv}\" {cond_vi}; ngược lại hiển thị \"{fv}\".", O_FN, chk, do,
                f"1. In {tb.cell(target, 0)} type {fmla_fn(tb.first)}.\n2. Copy it down.", f"1. Ở {tb.cell(target, 0)} gõ {fmla_fn(tb.first)}.\n2. Sao chép xuống.")

def t_summary_fn(sh, out_cell, formula, expected, fn_token, desc_en, desc_vi, obj=O_FN):
    def do(bk): bk[sh].set(out_cell, formula)
    return Task(f"In cell {b(out_cell)} of {b(sh)}, calculate {desc_en} using **{fn_token.rstrip('(')}**.", f"Ở ô {b(out_cell)} của {b(sh)}, tính {desc_vi} bằng hàm **{fn_token.rstrip('(')}**.", obj,
                [fu(sh, out_cell, fn_token, pts=1, hint=f"Use {fn_token.rstrip('(')}"), cv(sh, out_cell, expected, pts=2)], do, f"1. Select {out_cell}.\n2. Type {formula} and press Enter.", f"1. Chọn {out_cell}.\n2. Gõ {formula} rồi Enter.")

def t_lookup_col(tb, target, fmla_fn, val_fn, desc_en, desc_vi, token="VLOOKUP("):
    def do(bk):
        for i in range(tb.n): bk[tb.name].set(tb.cell(target, i), fmla_fn(tb.first + i))
    exp = [val_fn(r) for r in tb.rows]; mid = tb.n // 2
    chk = [fu(tb.name, tb.cell(target, 0), token, pts=1, hint=f"Use {token.rstrip('(')}"), cv(tb.name, tb.cell(target, 0), exp[0]), cv(tb.name, tb.cell(target, mid), exp[mid]), cv(tb.name, tb.cell(target, tb.n - 1), exp[-1])]
    return Task(f"In column {b(target)} ({b(tb.rng(target))}) of {b(tb.name)}, use **{token.rstrip('(')}** to {desc_en}.", f"Ở cột {b(target)} ({b(tb.rng(target))}) của {b(tb.name)}, dùng **{token.rstrip('(')}** để {desc_vi}.", O_FN, chk, do,
                f"1. In {tb.cell(target, 0)} type {fmla_fn(tb.first)}.\n2. Copy down.", f"1. Ở {tb.cell(target, 0)} gõ {fmla_fn(tb.first)}.\n2. Sao chép xuống.")

def t_text_col(tb, target, fmla_fn, val_fn, token, desc_en, desc_vi):
    def do(bk):
        for i in range(tb.n): bk[tb.name].set(tb.cell(target, i), fmla_fn(tb.first + i))
    exp = [val_fn(r) for r in tb.rows]; mid = tb.n // 2
    chk = [fu(tb.name, tb.cell(target, 0), token, pts=1, hint=f"Use {token.rstrip('(')}"), cv(tb.name, tb.cell(target, 0), exp[0]), cv(tb.name, tb.cell(target, mid), exp[mid]), cv(tb.name, tb.cell(target, tb.n - 1), exp[-1])]
    return Task(f"In column {b(target)} ({b(tb.rng(target))}) of {b(tb.name)}, {desc_en} using **{token.rstrip('(')}**.", f"Ở cột {b(target)} ({b(tb.rng(target))}) của {b(tb.name)}, {desc_vi} bằng hàm **{token.rstrip('(')}**.", O_FN, chk, do,
                f"1. In {tb.cell(target, 0)} type {fmla_fn(tb.first)}.\n2. Copy down.", f"1. Ở {tb.cell(target, 0)} gõ {fmla_fn(tb.first)}.\n2. Sao chép xuống.")

def t_fix_formula(sh, cell, wrong, right_formula, expected, why_en, why_vi, token=None):
    """Tìm lỗi: ô đang có công thức sai; đáp án = công thức đúng. (start đã chứa công thức sai trong book)"""
    def do(bk): bk[sh].set(cell, right_formula)
    chk = [cv(sh, cell, expected, 2, hint=why_en)] + ([fu(sh, cell, token, pts=1)] if token else [cp(sh, cell, "hasFormula", "true", 1)])
    return Task(f"Cell {b(cell)} on {b(sh)} contains a wrong formula ({why_en}). Fix it so it shows the correct result.", f"Ô {b(cell)} trên {b(sh)} có công thức sai ({why_vi}). Hãy sửa để ra kết quả đúng.", O_FN, chk, do,
                f"1. Select {cell} and look at the formula bar.\n2. Change it to {right_formula}.", f"1. Chọn {cell} và xem thanh công thức.\n2. Sửa thành {right_formula}.")

# ------------------------------------------------------------------ quản lý dữ liệu
def t_sort(tb, key, desc=False, secondary=None):
    keys = [(key, desc)] + ([secondary] if secondary else [])
    def do(bk):
        rows = list(tb.rows)
        for h, d in reversed(keys): rows.sort(key=lambda r: r[tb.headers.index(h)], reverse=d)
        for i, r in enumerate(rows):
            for j, v in enumerate(r):
                if v is not None: bk[tb.name].set(addr(tb.first + i, tb.c0 + j), v)
    spec = ",".join(f"{tb.col(h)}:{'desc' if d else 'asc'}" for h, d in keys)
    ordtxt = ", then ".join(f"{h} ({'Z to A / largest to smallest' if d else 'A to Z / smallest to largest'})" for h, d in keys)
    ordvi = ", sau đó ".join(f"{h} ({'Z đến A / lớn đến nhỏ' if d else 'A đến Z / nhỏ đến lớn'})" for h, d in keys)
    rng = f"{addr(tb.first, tb.c0)}:{addr(tb.last, tb.c0 + len(tb.headers) - 1)}"
    return Task(f"Sort the table {b(tb.all())} on {b(tb.name)} by {ordtxt}. Keep every row together.", f"Sắp xếp bảng {b(tb.all())} trên {b(tb.name)} theo {ordvi}. Giữ nguyên từng hàng.", O_TBL,
                [stat(tb.name, rng, "sortedMulti", spec, 3, hint="Data > Sort; tick 'My data has headers'")], do,
                "1. Select a cell in the data.\n2. Data > **Sort** > choose the column(s) and order > OK.", "1. Chọn một ô trong dữ liệu.\n2. Data > **Sort** > chọn cột và thứ tự > OK.")

def t_find_replace(sh, rng, old, new, expect_count):
    def do(bk):
        r1, c1 = rc(rng.split(":")[0]); r2, c2 = rc(rng.split(":")[1])
        for r in range(r1, r2 + 1):
            for c in range(c1, c2 + 1):
                v = bk[sh].cells.get((r, c))
                if isinstance(v, str) and old.lower() in v.lower(): bk[sh].cells[(r, c)] = v.replace(old, new)
    return Task(f"On {b(sh)}, use **Find and Replace** to replace every \"{old}\" in {b(rng)} with \"{new}\".", f"Trên {b(sh)}, dùng **Find and Replace** thay mọi \"{old}\" trong {b(rng)} bằng \"{new}\".", O_DATA,
                [stat(sh, rng, "notContains", old, 1.5, hint="Ctrl+H"), stat(sh, rng, "contains", new, 1.5)], do, "1. Select the range.\n2. Ctrl+H > Find what / Replace with > **Replace All**.", "1. Chọn vùng.\n2. Ctrl+H > Find what / Replace with > **Replace All**.")

def t_remove_dups(tb, unique_rows):
    def do(bk):
        for i in range(tb.n):
            for j in range(len(tb.headers)): bk[tb.name].cells.pop((tb.first + i, tb.c0 + j), None)
        for i, r in enumerate(unique_rows):
            for j, v in enumerate(r):
                if v is not None: bk[tb.name].set(addr(tb.first + i, tb.c0 + j), v)
    rng = f"{addr(tb.first, tb.c0)}:{addr(tb.last, tb.c0 + len(tb.headers) - 1)}"
    return Task(f"The table {b(tb.all())} on {b(tb.name)} contains duplicate rows. Remove the duplicates so that each row appears only once.", f"Bảng {b(tb.all())} trên {b(tb.name)} có các hàng trùng lặp. Hãy xóa trùng để mỗi hàng chỉ xuất hiện một lần.", O_TBL,
                [stat(tb.name, rng, "duplicateRows", 0, 2, hint="Data > Remove Duplicates"), stat(tb.name, rng, "rows", len(unique_rows), 1)], do,
                "1. Select a cell in the data.\n2. Data > **Remove Duplicates** > select all columns > OK.", "1. Chọn một ô trong dữ liệu.\n2. Data > **Remove Duplicates** > chọn mọi cột > OK.")

def t_paste_values(tb, h):
    vals = [v for v in tb.values(h)]
    def do(bk):
        for i, v in enumerate(vals): bk[tb.name].set(tb.cell(h, i), v)
    return Task(f"Column {b(h)} ({b(tb.rng(h))}) on {b(tb.name)} contains formulas. Convert them to fixed **values** (Paste Special > Values) so they no longer change.", f"Cột {b(h)} ({b(tb.rng(h))}) trên {b(tb.name)} đang là công thức. Chuyển thành **giá trị** cố định (Paste Special > Values) để không còn thay đổi.", O_DATA,
                [cp(tb.name, tb.rng(h), "hasFormula", "false", 2, hint="Copy, then Paste Special > Values"), cv(tb.name, tb.cell(h, 0), vals[0], 1)], do,
                "1. Select the range and copy (Ctrl+C).\n2. Home > Paste > **Paste Values**.", "1. Chọn vùng và sao chép (Ctrl+C).\n2. Home > Paste > **Paste Values**.")

def t_cf(sh, rng, rule, desc_en, desc_vi, fill="FFC7CE", font="9C0006"):
    """rule: dict conditional spec (type, operator, formula...)"""
    spec = dict(range=rng, fill=fill, fontColor=font, **rule)
    def do(bk): bk[sh].add("conditionalFormats", spec)
    chk = [cond(sh, rng, "type", rule["type"], 1, hint="Home > Conditional Formatting")]
    if rule.get("operator"): chk.append(cond(sh, rng, "operator", rule["operator"], 1))
    if rule.get("formula") and rule["type"] == "cellIs": chk.append(cond(sh, rng, "formula", rule["formula"], 1))
    return Task(f"On {b(sh)}, apply conditional formatting to {b(rng)}: {desc_en}", f"Trên {b(sh)}, áp dụng conditional formatting cho {b(rng)}: {desc_vi}", O_DATA, chk, do,
                f"1. Select {rng}.\n2. Home > **Conditional Formatting** > choose the rule type and set it.", f"1. Chọn {rng}.\n2. Home > **Conditional Formatting** > chọn kiểu quy tắc và thiết lập.")

def t_dv(sh, rng, spec, desc_en, desc_vi, checks_extra=None):
    d = dict(range=rng, **spec)
    def do(bk): bk[sh].add("validations", d)
    chk = [dval(sh, rng, "type", spec["type"], 1.5, hint="Data > Data Validation")] + (checks_extra or [])
    return Task(f"On {b(sh)}, restrict the entries in {b(rng)} with data validation: {desc_en}", f"Trên {b(sh)}, hạn chế dữ liệu nhập ở {b(rng)} bằng data validation: {desc_vi}", O_DATA, chk, do,
                f"1. Select {rng}.\n2. Data > **Data Validation** > Settings.", f"1. Chọn {rng}.\n2. Data > **Data Validation** > Settings.")

def t_name(name, ref, desc_en, desc_vi):
    def do(bk): bk.names.append({"name": name, "ref": ref})
    return Task(f"Create a named range called {b(name)} for {desc_en} ({b(ref.replace('$', ''))}).", f"Tạo named range tên {b(name)} cho {desc_vi} ({b(ref.replace('$', ''))}).", O_FN, [dname(name, ref, 2, hint="Formulas > Define Name, or type in the Name Box")], do,
                f"1. Select the range.\n2. Type {name} in the Name Box and press Enter.", f"1. Chọn vùng.\n2. Gõ {name} vào Name Box rồi Enter.")

# ------------------------------------------------------------------ biểu đồ
def t_chart(sh, ctype, rng, title, pos, extra=None, labels=False, xt=None, yt=None, legend=None, desc_en=""):
    spec = dict(type=ctype, range=rng, title=title, position=pos, **(extra or {}))
    if labels: spec["dataLabels"] = True
    if xt: spec["xTitle"] = xt
    if yt: spec["yTitle"] = yt
    if legend: spec["legend"] = legend
    def do(bk): bk[sh].add("charts", copy.deepcopy(spec))
    tmap = {"column": "clustered column", "bar": "clustered bar", "line": "line", "pie": "pie", "doughnut": "doughnut", "area": "area", "scatter": "scatter (XY)"}
    chk = [chart(sh, 1, "type", ctype if ctype != "bar" else "bar", 1.5, hint="Insert > Charts"), chart(sh, 1, "title", title, 1)]
    if labels: chk.append(chart(sh, 1, "dataLabels", "true", 1))
    if xt: chk.append(chart(sh, 1, "axisTitleCategory", xt, 1))
    if yt: chk.append(chart(sh, 1, "axisTitleValue", yt, 1))
    if legend: chk.append(chart(sh, 1, "legend", "none" if legend == "none" else legend, 1))
    more = (" Add data labels." if labels else "") + (f" Add the axis titles \"{xt}\" (horizontal) and \"{yt}\" (vertical)." if xt and yt else "") + (f" Place the legend {legend}." if legend and legend != "none" else (" Remove the legend." if legend == "none" else ""))
    more_vi = (" Thêm nhãn dữ liệu." if labels else "") + (f" Thêm tiêu đề trục \"{xt}\" (ngang) và \"{yt}\" (dọc)." if xt and yt else "") + (f" Đặt chú giải ở phía {legend}." if legend and legend != "none" else (" Xóa chú giải." if legend == "none" else ""))
    return Task(f"On {b(sh)}, create a **{tmap[ctype]}** chart from {b(rng)} with the title \"{title}\".{more}", f"Trên {b(sh)}, tạo biểu đồ **{tmap[ctype]}** từ {b(rng)} với tiêu đề \"{title}\".{more_vi}", O_CH, chk, do,
                f"1. Select {rng}.\n2. Insert > Charts > choose the chart type.\n3. Chart Design > Add Chart Element for the title, labels, axis titles and legend.", f"1. Chọn {rng}.\n2. Insert > Charts > chọn loại biểu đồ.\n3. Chart Design > Add Chart Element để thêm tiêu đề, nhãn, tiêu đề trục, chú giải.")

def t_chart_edit(sh, idx, changes, en, vi, checks):
    """Sửa chart có sẵn trong file mẫu: changes = dict cập nhật vào spec chart thứ idx (0-based)."""
    def do(bk): bk[sh].extra["charts"][idx].update(changes)
    return Task(f"On {b(sh)}, modify the existing chart: {en}", f"Trên {b(sh)}, chỉnh biểu đồ có sẵn: {vi}", O_CH, checks, do,
                "1. Select the chart.\n2. Use Chart Design (Change Chart Type, Add Chart Element, Quick Layout) to make the change.", "1. Chọn biểu đồ.\n2. Dùng Chart Design (Change Chart Type, Add Chart Element, Quick Layout) để chỉnh.")

# ------------------------------------------------------------------ hoàn thiện báo cáo
def t_page(sh, spec, checks, en, vi):
    def do(bk): bk[sh].extra["page"] = {**bk[sh].extra.get("page", {}), **spec}
    return Task(f"On {b(sh)}: {en}", f"Trên {b(sh)}: {vi}", O_WS, checks, do, "Use the Page Layout tab (Orientation, Size, Margins, Print Titles, Scale to Fit) or File > Print > Page Setup.", "Dùng tab Page Layout (Orientation, Size, Margins, Print Titles, Scale to Fit) hoặc File > Print > Page Setup.")

def t_hyperlink(sh, cell, location=None, url=None, display=None):
    d = {"cell": cell, **({"location": location} if location else {"url": url})}
    def do(bk):
        bk[sh].add("hyperlinks", d)
        if display and bk[sh].get(cell) is None: bk[sh].set(cell, display)
    tgt = location or url
    return Task(f"On {b(sh)}, make cell {b(cell)} a **hyperlink** to {b(tgt)}.", f"Trên {b(sh)}, tạo **hyperlink** ở ô {b(cell)} liên kết tới {b(tgt)}.", O_DATA,
                [cp(sh, cell, "hyperlink", tgt.split("!")[0] if location else tgt.split("//")[-1].split("/")[0], 2, hint="Insert > Link (Ctrl+K)")], do, f"1. Select {cell}.\n2. Insert > **Link** (Ctrl+K) and enter the target.", f"1. Chọn {cell}.\n2. Insert > **Link** (Ctrl+K) và nhập đích liên kết.")

def t_comment(sh, cell, text):
    def do(bk): bk[sh].add("comments", {"cell": cell, "text": text, "author": "Author"})
    return Task(f"On {b(sh)}, add a note to cell {b(cell)} with the text: {b(text)}.", f"Trên {b(sh)}, thêm ghi chú (Note) vào ô {b(cell)} với nội dung: {b(text)}.", O_DATA, [cp(sh, cell, "comment", "~" + text[:20], 2, hint="Review > New Note")], do,
                f"1. Right-click {cell} > **New Note**.\n2. Type the text.", f"1. Chuột phải {cell} > **New Note**.\n2. Gõ nội dung.")

def t_props(**p):
    def do(bk): bk.props = {**(bk.props or {}), **p}
    en = ", ".join(f"{k} = \"{v}\"" for k, v in p.items())
    return Task(f"Set the workbook properties: {en}.", f"Đặt thuộc tính tài liệu (workbook properties): {en}.", O_WS, [wbp(k, "~" + v if k in ("keywords",) else v, 1, hint="File > Info > Properties") for k, v in p.items()], do,
                "1. File > **Info**.\n2. Edit Title, Tags (keywords), Author... in the Properties panel.", "1. File > **Info**.\n2. Sửa Title, Tags (keywords), Author... trong khung Properties.")
