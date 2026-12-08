using System.Globalization;
using System.Text.RegularExpressions;

namespace ExamEngine;

/// <summary>
/// Sinh check tự động bằng cách SO SÁNH file gốc (mẫu) với file đáp án: mọi thay đổi (dữ liệu, công thức, định dạng, sheet, table,
/// chart, pivot, conditional formatting, data validation, thiết lập in, thuộc tính...) trở thành các check đề xuất.
/// </summary>
public static class CheckDiff
{
    public static List<CheckDef> Generate(string originalPath, string solvedPath, int max = 150)
    {
        var list = new List<CheckDef>();
        using (var po = new Pkg(originalPath))
        using (var ps = new Pkg(solvedPath))
            list.AddRange(Adv.DiffXml(po, ps));
        list.AddRange(DiffCells(originalPath, solvedPath));
        return Dedup(list).Take(max).ToList();
    }

    static IEnumerable<CheckDef> Dedup(List<CheckDef> list)
    {
        var seen = new HashSet<string>();
        foreach (var c in list)
        {
            var key = string.Join("|", c.Type, c.Sheet, c.Cell, c.Range, c.Property, c.Target, c.Expected, c.Value, c.Color, c.Format, c.Accept == null ? "" : string.Join(";", c.Accept));
            if (seen.Add(key)) yield return c;
        }
    }

    static string Txt(XCell c) => c.IsNumber ? c.Number.ToString("R", CultureInfo.InvariantCulture) : c.ToString();
    static string B(bool v) => v ? "true" : "false";

    static List<CheckDef> DiffCells(string originalPath, string solvedPath)
    {
        var res = new List<CheckDef>();
        using var o = XBook.Open(originalPath);
        using var s = XBook.Open(solvedPath);
        foreach (var name in s.SheetNames)
        {
            var ws = s.Sheet(name);
            XSheet? ow = o.Contains(name) ? o.Sheet(name) : null;
            if (ow == null) res.Add(new CheckDef { Type = "sheetExists", Sheet = name });

            foreach (var mr in ws.Merged)
            {
                if (ow != null && ow.Merged.Any(x => string.Equals(x, mr, StringComparison.OrdinalIgnoreCase))) continue;
                res.Add(new CheckDef { Type = "mergedRange", Sheet = name, Range = mr });
            }

            var groups = new Dictionary<(string prop, string value), List<XCell>>();
            int valueChecks = 0;
            foreach (var cell in ws.UsedCells().Take(5000))
            {
                var oc = ow?.Cell(cell.Row, cell.Col);
                var addr = cell.Address;

                if (cell.HasFormula)
                {
                    if (oc == null || !oc.HasFormula || oc.FormulaA1 != cell.FormulaA1)
                    {
                        if (valueChecks++ < 60)
                        {
                            var funcs = Regex.Matches(Grader.FormulaKey(cell.FormulaA1), @"[A-Z][A-Z0-9\.]*\(").Select(m => m.Value).Distinct().Take(3).ToList();
                            if (funcs.Count > 0) res.Add(new CheckDef { Type = "formulaUses", Sheet = name, Cell = addr, Accept = funcs });
                            else res.Add(new CheckDef { Type = "cellFormula", Sheet = name, Cell = addr, Accept = new List<string> { "=" + cell.FormulaA1 } });
                            if (!cell.IsError && !cell.IsEmpty) res.Add(new CheckDef { Type = "cellValue", Sheet = name, Cell = addr, Expected = Txt(cell), Tolerance = 0.01 });
                        }
                    }
                }
                else if (!cell.IsEmpty && (oc == null || oc.HasFormula || oc.IsEmpty || Txt(oc) != Txt(cell)) && valueChecks++ < 60)
                    res.Add(new CheckDef { Type = "cellValue", Sheet = name, Cell = addr, Expected = Txt(cell) });

                void Diff(string prop, string now, string? before)
                {
                    if (before != null && string.Equals(now, before, StringComparison.OrdinalIgnoreCase)) return;
                    if (before == null && (now is "false" or "General" or "none" or "0" or "None" or "Bottom")) return;
                    if (!groups.TryGetValue((prop, now), out var l)) groups[(prop, now)] = l = new List<XCell>();
                    l.Add(cell);
                }
                var st = cell.Style; var ost = oc?.Style;
                // định dạng số: ghi theo LOẠI khi nhận ra được, để không chấm sai các mã Excel khác nhau cho cùng một lựa chọn
                string Kind(string code) => FormatClass.Matches(code, "@percent") ? $"@percent:{FormatClass.Decimals(code)}"
                    : FormatClass.Matches(code, "@currency") ? $"@currency:{FormatClass.Decimals(code)}"
                    : FormatClass.Matches(code, "@date") ? "@date" : FormatClass.Matches(code, "@time") ? "@time" : code;
                Diff("numberFormat", Kind(st.NumberFormat), ost == null ? null : Kind(ost.NumberFormat));
                Diff("bold", B(st.Bold), ost == null ? null : B(ost.Bold));
                Diff("italic", B(st.Italic), ost == null ? null : B(ost.Italic));
                Diff("underline", B(st.Underline), ost == null ? null : B(ost.Underline));
                Diff("fontName", st.FontName, ost?.FontName);
                Diff("fontSize", st.FontSize.ToString(CultureInfo.InvariantCulture), ost?.FontSize.ToString(CultureInfo.InvariantCulture));
                Diff("fontColor", st.FontColor ?? "auto", ost == null ? null : (ost.FontColor ?? "auto"));
                if (st.FillSolid && st.FillColor != null)
                    Diff("fillColor", st.FillColor, ost != null && ost.FillSolid && ost.FillColor != null ? ost.FillColor : null);
                Diff("horizontalAlignment", st.Horizontal, ost?.Horizontal);
                Diff("verticalAlignment", st.Vertical, ost?.Vertical);
                Diff("wrapText", B(st.Wrap), ost == null ? null : B(ost.Wrap));
                Diff("indent", st.Indent.ToString(), ost?.Indent.ToString());
                Diff("rotation", st.Rotation.ToString(), ost?.Rotation.ToString());
                Diff("borderTop", st.BorderTop, ost?.BorderTop);
                Diff("borderBottom", st.BorderBottom, ost?.BorderBottom);
                Diff("borderLeft", st.BorderLeft, ost?.BorderLeft);
                Diff("borderRight", st.BorderRight, ost?.BorderRight);
                Diff("locked", B(st.Locked), ost == null ? null : B(ost.Locked));
            }

            foreach (var (key, cells) in groups)
            {
                int minR = cells.Min(c => c.Row), maxR = cells.Max(c => c.Row);
                int minC = cells.Min(c => c.Col), maxC = cells.Max(c => c.Col);
                bool rect = cells.Count == (maxR - minR + 1) * (maxC - minC + 1);
                CheckDef Make(string? cell, string? range) =>
                    key.prop == "numberFormat" && key.value.StartsWith("@")
                        ? new CheckDef { Type = "cellProperty", Sheet = name, Cell = cell, Range = range, Property = "numberFormat", Accept = new List<string> { key.value } }
                        : new CheckDef { Type = "cellProperty", Sheet = name, Cell = cell, Range = range, Property = key.prop, Value = key.value };
                if (cells.Count == 1) res.Add(Make(cells[0].Address, null));
                else if (rect) res.Add(Make(null, $"{cells[0].Address}:{cells[^1].Address}"));
                else { res.Add(Make(cells[0].Address, null)); res.Add(Make(cells[^1].Address, null)); }
            }
        }
        return res;
    }
}
