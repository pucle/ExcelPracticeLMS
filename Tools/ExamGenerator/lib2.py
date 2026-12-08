"""Template bổ sung: mẫu task lồng ghép, tìm lỗi, tra cứu, pivot, ..."""
from core import *
from lib import *

def t_text_percent(tb, h):
    vals = [v for v in tb.values(h)]            # trong bảng gốc là chuỗi "15%"
    nums = [float(v.strip("%")) / 100 for v in vals]
    def do(bk):
        for i, v in enumerate(nums): bk[tb.name].set(tb.cell(h, i), v)
        bk[tb.name].style(tb.rng(h), numberFormat="0%")
    return Task(f"The percentages in {b(tb.rng(h))} on {b(tb.name)} were typed as **text** (for example \"{vals[0]}\"). Convert them to real percentages (numbers formatted as %).",
                f"Các tỷ lệ trong {b(tb.rng(h))} trên {b(tb.name)} bị nhập thành **văn bản** (ví dụ \"{vals[0]}\"). Chuyển thành phần trăm thật (số có định dạng %).", O_DATA,
                [stat(tb.name, tb.rng(h), "countNumbers", tb.n, 1.5, hint="Convert to Number, then apply the Percent style"), nf(tb.name, tb.cell(h, 0), "@percent", pts=0.5), cv(tb.name, tb.cell(h, 0), nums[0], 1, tol=0.001)], do,
                "1. Select the cells > warning icon > **Convert to Number**.\n2. Home > **Percent Style** (%).", "1. Chọn các ô > biểu tượng cảnh báo > **Convert to Number**.\n2. Home > **Percent Style** (%).")

def t_hide_sheet(sh):
    def do(bk): bk[sh].extra["hidden"] = True
    return Task(f"Hide the {b(sh)} worksheet.", f"Ẩn worksheet {b(sh)}.", O_WS, [shp(sh, "state", "hidden", pts=2)], do, f"1. Right-click the {sh} tab > **Hide**.", f"1. Chuột phải tab {sh} > **Hide**.")

def t_unhide_col(sh, col):
    def do(bk):
        bk[sh].extra["hiddenColumns"] = [c for c in bk[sh].extra.get("hiddenColumns", []) if c != col]
    return Task(f"Column {b(col)} on {b(sh)} is hidden. **Unhide** it.", f"Cột {b(col)} trên {b(sh)} đang bị ẩn. Hãy **hiện** lại.", O_WS, [shp(sh, "columnHidden", "false", cell=f"{col}1", pts=2)], do,
                f"1. Select the columns on both sides of {col}.\n2. Right-click > **Unhide**.", f"1. Chọn hai cột kề {col}.\n2. Chuột phải > **Unhide**.")

def t_protect(sh):
    def do(bk): bk[sh].extra["protect"] = True
    return Task(f"Protect the {b(sh)} worksheet (no password).", f"Bảo vệ (Protect) worksheet {b(sh)} (không đặt mật khẩu).", O_WS, [shp(sh, "protected", "true", pts=2)], do,
                "1. Review > **Protect Sheet** > OK.", "1. Review > **Protect Sheet** > OK.")

def t_named_formula(name, ref, out_sheet, out_cell, formula, expected, what_en, what_vi, token):
    """Tạo name rồi dùng name trong công thức."""
    def do(bk):
        bk.names.append({"name": name, "ref": ref}); bk[out_sheet].set(out_cell, formula)
    return Task(f"Create a named range **{name}** for {b(ref.replace('$', ''))}. Then, in {b(out_cell)} of {b(out_sheet)}, calculate {what_en} using the name in the formula.",
                f"Tạo named range **{name}** cho {b(ref.replace('$', ''))}. Sau đó ở ô {b(out_cell)} của {b(out_sheet)}, tính {what_vi} và dùng tên đó trong công thức.", O_FN,
                [dname(name, ref, 1, hint="Name Box or Formulas > Define Name"), fu(out_sheet, out_cell, name, token, pts=1), cv(out_sheet, out_cell, expected, pts=1)], do,
                f"1. Select the range and type {name} in the Name Box.\n2. In {out_cell} type {formula}.", f"1. Chọn vùng, gõ {name} vào Name Box.\n2. Ở {out_cell} gõ {formula}.")

def t_mixed_grid(sh, top_left, row_vals, col_vals, label=""):
    """Bảng cửu chương với tham chiếu hỗn hợp: ô = $A? * ?$1."""
    r0, c0 = rc(top_left)
    first = addr(r0 + 1, c0 + 1)
    f_first = f"=${CL(c0)}{r0 + 1}*{CL(c0 + 1)}${r0}"
    def do(bk):
        for i in range(len(col_vals)):
            for j in range(len(row_vals)):
                bk[sh].set(addr(r0 + 1 + i, c0 + 1 + j), f"=${CL(c0)}{r0 + 1 + i}*{CL(c0 + 1 + j)}${r0}")
    last_i, last_j = len(col_vals) - 1, len(row_vals) - 1
    last = addr(r0 + 1 + last_i, c0 + 1 + last_j)
    chk = [fu(sh, first, f"${CL(c0)}", f"${r0}", pts=1.5, hint="Lock the column of the left headings and the row of the top headings (F4)"), cv(sh, first, col_vals[0] * row_vals[0]),
           cv(sh, last, col_vals[-1] * row_vals[-1]), fu(sh, last, f"${CL(c0)}", f"${r0}", pts=0.5)]
    return Task(f"Fill the multiplication grid {b(first + ':' + last)} on {b(sh)} with **one formula** that uses **mixed references** and copy it across and down.",
                f"Điền bảng nhân {b(first + ':' + last)} trên {b(sh)} bằng **một công thức** dùng **tham chiếu hỗn hợp**, rồi sao chép sang phải và xuống dưới.", O_FN, chk, do,
                f"1. In {first} type {f_first}.\n2. Copy to the whole grid.", f"1. Ở {first} gõ {f_first}.\n2. Sao chép ra cả bảng.")

def t_pivot(en, vi, checks, sol_en="", sol_vi=""):
    """Task pivot: không có đáp án tự động (không dựng được PivotTable từ JSON)."""
    return Task(en, vi, O_TBL, checks, None, sol_en or "1. Insert > **PivotTable**.\n2. Drag the fields to Rows / Values.", sol_vi or "1. Insert > **PivotTable**.\n2. Kéo các trường vào Rows / Values.")

def t_chart_type_change(sh, idx, new_type, title=None, labels=None, legend=None, trend=None):
    changes = {"type": new_type}
    chk = [chart(sh, idx + 1, "type", new_type, 2, hint="Chart Design > Change Chart Type")]
    en = f"change the chart type to **{new_type}**"; vi = f"đổi loại biểu đồ thành **{new_type}**"
    if title: changes["title"] = title; chk.append(chart(sh, idx + 1, "title", title, 1)); en += f", and change the title to \"{title}\""; vi += f", đổi tiêu đề thành \"{title}\""
    if labels: changes["dataLabels"] = True; chk.append(chart(sh, idx + 1, "dataLabels", "true", 1)); en += ", and add data labels"; vi += ", và thêm nhãn dữ liệu"
    if legend: changes["legend"] = legend; chk.append(chart(sh, idx + 1, "legend", legend, 1)); en += f", and move the legend to the {legend}"; vi += f", và chuyển chú giải sang phía {legend}"
    if trend: changes["trendline"] = True; chk.append(chart(sh, idx + 1, "trendline", "true", 1)); en += ", and add a linear trendline"; vi += ", và thêm đường xu hướng tuyến tính"
    return t_chart_edit(sh, idx, changes, en + ".", vi + ".", chk)
