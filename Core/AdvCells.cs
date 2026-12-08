
namespace ExamEngine;

/// <summary>Checker nâng cao đọc dữ liệu ô bằng trình đọc OOXML riêng (cellProperty, rangeStat).</summary>
internal static partial class Adv
{
    /// <summary>Bỏ các tiền tố hàm mới của Excel (_xlfn., _xlws., _xlpm.) để so sánh công thức dễ hơn.</summary>
    public static string CleanFormula(string? f) =>
        (f ?? "").Replace("_xlfn.", "", StringComparison.OrdinalIgnoreCase)
                 .Replace("_xlws.", "", StringComparison.OrdinalIgnoreCase)
                 .Replace("_xlpm.", "", StringComparison.OrdinalIgnoreCase);

    public static CheckResult? DispatchCells(XBook wb, string path, CheckDef c) => c.Type switch
    {
        "cellProperty" => CellProperty(wb, path, c),
        "rangeStat" => RangeStat(wb, path, c),
        _ => null
    };

    static (bool, string) Pair(bool actual, CheckDef c) => (actual == Want(c), actual.ToString());


    // =====================================================================
    //  cellProperty
    // =====================================================================
    static CheckResult CellProperty(XBook wb, string path, CheckDef c)
    {
        var ws = wb.Sheet(c.Sheet!);
        var cells = !string.IsNullOrWhiteSpace(c.Range)
            ? ws.Range(c.Range).Take(400).ToList()
            : new List<XCell> { ws.Cell(c.Cell!) };
        var p = Prop(c);
        using var pkg = new Pkg(path);
        string detail = "";
        foreach (var cell in cells)
        {
            var (ok, d) = EvalCell(pkg, cell, p, c);
            detail = $"{cell.Address}: {d}";
            if (!ok) return R(c, false, $"{c.Sheet}!{c.Range ?? c.Cell} {c.Property} -> {detail}");
        }
        return R(c, true, $"{c.Sheet}!{c.Range ?? c.Cell} {c.Property} OK ({detail})");
    }

    static (bool, string) EvalCell(Pkg pkg, XCell cell, string p, CheckDef c)
    {
        var st = cell.Style;
        var addr = cell.Address;
        switch (p)
        {
            case "bold": return Pair(st.Bold, c);
            case "italic": return Pair(st.Italic, c);
            case "underline": return Pair(st.Underline, c);
            case "strikethrough": return Pair(st.Strikethrough, c);
            case "fontname": return (Same(st.FontName, c.Value), st.FontName);
            case "fontsize": return (NumNear(st.FontSize, c.Value, 0.01), st.FontSize.ToString(Inv));
            case "fontcolor": { var h = st.FontColor ?? "auto"; return (ColorEq(st.FontColor, c.Value), h); }
            case "fillcolor":
            {
                var h = st.FillSolid ? st.FillColor ?? "none" : "none";
                bool any = string.Equals((c.Value ?? "").Trim(), "any", StringComparison.OrdinalIgnoreCase);
                return (st.FillSolid && (any || ColorEq(st.FillColor, c.Value)), h);
            }
            case "horizontalalignment": case "halign": return (Same(st.Horizontal, c.Value), st.Horizontal);
            case "verticalalignment": case "valign": return (Same(st.Vertical, c.Value), st.Vertical);
            case "wraptext": return Pair(st.Wrap, c);
            case "indent": return (NumNear(st.Indent, c.Value, 0), st.Indent.ToString());
            case "rotation": case "textrotation": return (NumNear(st.Rotation, c.Value, 0), st.Rotation.ToString());
            case "numberformat":
            {
                var code = st.NumberFormat;
                var accepted = c.Accept is { Count: > 0 } ? c.Accept : new List<string> { c.Value ?? "" };
                return (FormatClass.AnyMatch(code, accepted), code);
            }
            case "bordertop": case "borderbottom": case "borderleft": case "borderright":
            {
                var name = p == "bordertop" ? st.BorderTop : p == "borderbottom" ? st.BorderBottom : p == "borderleft" ? st.BorderLeft : st.BorderRight;
                bool ok = string.Equals(c.Value, "any", StringComparison.OrdinalIgnoreCase) ? name != "None" : Same(name, c.Value);
                return (ok, name);
            }
            case "locked": return Pair(st.Locked, c);
            case "hiddenformula": return Pair(st.HiddenFormula, c);
            case "merged": return Pair(cell.IsMerged, c);
            case "hasformula": return Pair(cell.HasFormula, c);
            case "formulacontains":
            {
                var f = Grader.FormulaKey(cell.HasFormula ? cell.FormulaA1 : "");
                var miss = Tokens(c).Where(t => !f.Contains(Grader.FormulaKey(t))).ToList();
                return (cell.HasFormula && miss.Count == 0, cell.HasFormula ? cell.FormulaA1 : "(no formula)");
            }
            case "isempty": return Pair(cell.IsEmpty, c);
            case "iserror": return Pair(cell.IsError, c);
            case "valuetype":
            {
                var t = cell.IsEmpty ? "blank" : cell.IsError ? "error" : cell.IsNumber ? (cell.DataType == "DateTime" ? "number" : "number") : cell.IsBoolean ? "boolean" : cell.IsText ? "text" : "other";
                return (Same(t, c.Value), t);
            }
            case "datatype": { var t = cell.DataType; return (Same(t, c.Value), t); }
            case "hyperlink":
            {
                var (ex, target) = HyperlinkAt(pkg, cell.Sheet.Name, addr);
                bool ok = string.IsNullOrWhiteSpace(c.Value) || c.Value.Equals("true", StringComparison.OrdinalIgnoreCase) ? ex
                        : c.Value.Equals("false", StringComparison.OrdinalIgnoreCase) ? !ex : ex && Contains(target, c.Value);
                return (ok, ex ? "link to " + target : "no hyperlink");
            }
            case "comment":
            {
                // chấp nhận cả Note (ghi chú cũ) lẫn Comment (threaded) để người thi không bị chấm sai vì chọn nhầm loại
                var note = NoteAt(pkg, cell.Sheet.Name, addr);
                var thr = ThreadedCommentAt(pkg, cell.Sheet.Name, addr);
                var ex = note.exists || thr.exists;
                var text = (note.text + " " + thr.text).Trim();
                bool ok = string.IsNullOrWhiteSpace(c.Value) || c.Value.Equals("true", StringComparison.OrdinalIgnoreCase) ? ex
                        : c.Value.Equals("false", StringComparison.OrdinalIgnoreCase) ? !ex : ex && Contains(text, c.Value);
                return (ok, ex ? "note: " + text : "no note");
            }
            case "threadedcomment":
            {
                var (ex, text) = ThreadedCommentAt(pkg, cell.Sheet.Name, addr);
                bool ok = string.IsNullOrWhiteSpace(c.Value) || c.Value.Equals("true", StringComparison.OrdinalIgnoreCase) ? ex
                        : c.Value.Equals("false", StringComparison.OrdinalIgnoreCase) ? !ex : ex && Contains(text, c.Value);
                return (ok, ex ? "comment: " + text : "no comment");
            }
            case "stylename": { var n = StyleNameAt(pkg, cell.Sheet.Name, addr); return (TextMatch(n, c.Value), n); }
            case "arrayformula": return Pair(IsArrayFormulaAt(pkg, cell.Sheet.Name, addr), c);
            default: return (false, $"Unknown cellProperty '{c.Property}'");
        }
    }

    // =====================================================================
    //  rangeStat
    // =====================================================================
    static int CmpVals(XCell a, XCell b) =>
        a.IsNumber && b.IsNumber ? a.Number.CompareTo(b.Number) : string.Compare(a.ToString(), b.ToString(), StringComparison.OrdinalIgnoreCase);

    static CheckResult RangeStat(XBook wb, string path, CheckDef c)
    {
        var ws = wb.Sheet(c.Sheet!);
        if (!Addr.TryParseRange(c.Range!.Replace("$", ""), out var c1, out var r1, out var c2, out var r2))
        {
            if (!Addr.TryParse(c.Range.Replace("$", ""), out c1, out r1)) return R(c, false, $"Vùng không hợp lệ: {c.Range}");
            c2 = c1; r2 = r1;
        }
        var cells = ws.Range(c.Range).ToList();
        var p = Prop(c);
        var nums = cells.Where(x => x.IsNumber).Select(x => x.Number).ToList();
        double tol = c.Tolerance;
        string where = $"{c.Sheet}!{c.Range}";

        string RowText(int r) => string.Join("\u001f", Enumerable.Range(c1, c2 - c1 + 1).Select(ci => ws.Cell(r, ci).ToString().Trim().ToLowerInvariant()));
        bool RowEmpty(int r) => Enumerable.Range(c1, c2 - c1 + 1).All(ci => ws.Cell(r, ci).IsEmpty);

        switch (p)
        {
            case "count": { int n = cells.Count(x => !x.IsEmpty); return R(c, NumNear(n, c.Value, 0), $"{where} non-empty cells: {n}"); }
            case "countblank": { int n = cells.Count(x => x.IsEmpty); return R(c, NumNear(n, c.Value, 0), $"{where} blank cells: {n}"); }
            case "countnumbers": return R(c, NumNear(nums.Count, c.Value, 0), $"{where} numeric cells: {nums.Count}");
            case "distinct":
            {
                int n = cells.Where(x => !x.IsEmpty).Select(x => x.ToString().Trim().ToLowerInvariant()).Distinct().Count();
                return R(c, NumNear(n, c.Value, 0), $"{where} distinct values: {n}");
            }
            case "sum": { var v = nums.Sum(); return R(c, NumNear(v, c.Value, tol), $"{where} sum: {v}"); }
            case "average": { var v = nums.Count == 0 ? double.NaN : nums.Average(); return R(c, !double.IsNaN(v) && NumNear(v, c.Value, Math.Max(tol, 1e-6)), $"{where} average: {v}"); }
            case "min": { var v = nums.Count == 0 ? double.NaN : nums.Min(); return R(c, !double.IsNaN(v) && NumNear(v, c.Value, tol), $"{where} minimum: {v}"); }
            case "max": { var v = nums.Count == 0 ? double.NaN : nums.Max(); return R(c, !double.IsNaN(v) && NumNear(v, c.Value, tol), $"{where} maximum: {v}"); }
            case "rows":
            {
                int n = 0;
                for (int r = r1; r <= r2; r++) if (!RowEmpty(r)) n++;
                return R(c, NumNear(n, c.Value, 0), $"{where} non-empty rows: {n}");
            }
            case "contains":
            {
                bool v = cells.Any(x => Contains(x.ToString(), c.Value));
                return R(c, v, v ? $"{where} contains '{c.Value}'" : $"{where} does not contain '{c.Value}'");
            }
            case "notcontains":
            {
                bool v = cells.Any(x => Contains(x.ToString(), c.Value));
                return R(c, !v, !v ? $"{where} does not contain '{c.Value}'" : $"{where} still contains '{c.Value}'");
            }
            case "duplicaterows":
            {
                var rows = Enumerable.Range(r1, r2 - r1 + 1).Where(r => !RowEmpty(r)).Select(RowText).ToList();
                int dup = rows.Count - rows.Distinct().Count();
                return R(c, NumNear(dup, c.Value ?? "0", 0), $"{where} duplicate rows: {dup}");
            }
            case "visiblerows":
            {
                using var pkg = new Pkg(path);
                var hidden = HiddenRows(pkg, c.Sheet!);
                int n = Enumerable.Range(r1, r2 - r1 + 1).Count(r => !hidden.Contains(r));
                return R(c, NumNear(n, c.Value, 0), $"{where} visible rows: {n}");
            }
            case "sorted":
            {
                var vals = cells.Where(x => !x.IsEmpty).ToList();
                bool desc = Same(c.Value, "desc") || Same(c.Value, "descending");
                bool ok = true;
                for (int i = 1; i < vals.Count && ok; i++) { int cmp = CmpVals(vals[i - 1], vals[i]); ok = desc ? cmp >= 0 : cmp <= 0; }
                return R(c, ok, $"{where} sorted {(desc ? "descending" : "ascending")}: {ok}");
            }
            case "sortedmulti":
            {
                // Value: "B:desc,A:asc"  (cột tuyệt đối trong sheet; Range = các hàng dữ liệu, không gồm tiêu đề)
                var keys = (c.Value ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(k =>
                {
                    var parts = k.Split(':');
                    return (col: Addr.ColOf(parts[0]), desc: parts.Length > 1 && parts[1].Trim().StartsWith("d", StringComparison.OrdinalIgnoreCase));
                }).ToList();
                bool ok = keys.Count > 0;
                for (int r = r1 + 1; r <= r2 && ok; r++)
                {
                    foreach (var (col, desc) in keys)
                    {
                        int cmp = CmpVals(ws.Cell(r - 1, col), ws.Cell(r, col));
                        if (desc) cmp = -cmp;
                        if (cmp < 0) break;          // đã đúng thứ tự ở khoá này
                        if (cmp > 0) { ok = false; break; }
                    }
                }
                return R(c, ok, $"{where} ordered by {c.Value}: {ok}");
            }
            default:
                return R(c, false, $"Unknown rangeStat property '{c.Property}'");
        }
    }
}
