using System.Globalization;

namespace ExamEngine;

[Flags]
public enum CaptureOptions
{
    None = 0,
    Values = 1,         // giá trị / công thức
    NumberFormat = 2,
    Fill = 4,
    Bold = 8,
    Alignment = 16,
    Merged = 32,
    All = 63
}

/// <summary>Sinh check tự động từ một file Excel "đáp án" (người ra đề làm đúng task rồi chọn vùng).</summary>
public static class CheckCapture
{
    public static List<CheckDef> FromRange(string xlsxPath, string sheet, string range, CaptureOptions opt, int maxChecks = 60)
    {
        var list = new List<CheckDef>();
        using var wb = XBook.Open(xlsxPath);
        var ws = wb.Sheet(sheet);
        Addr.TryParseRange(range.Replace("$", ""), out var rc1, out var rr1, out var rc2, out var rr2);

        foreach (var cell in ws.Range(range))
        {
            if (list.Count >= maxChecks) break;
            var addr = cell.Address;

            if ((opt & CaptureOptions.Values) != 0)
            {
                if (cell.HasFormula)
                    list.Add(new CheckDef { Type = "cellFormula", Sheet = sheet, Cell = addr, Accept = new List<string> { "=" + cell.FormulaA1 } });
                else if (!cell.IsEmpty)
                    list.Add(new CheckDef { Type = "cellValue", Sheet = sheet, Cell = addr, Expected = ValueText(cell) });
            }
            if ((opt & CaptureOptions.NumberFormat) != 0)
            {
                var nf = cell.Style.NumberFormat;
                if (!string.IsNullOrEmpty(nf) && !string.Equals(nf, "General", StringComparison.OrdinalIgnoreCase))
                    list.Add(new CheckDef { Type = "numberFormat", Sheet = sheet, Cell = addr, Format = nf });
            }
            if ((opt & CaptureOptions.Fill) != 0 && cell.Style.FillSolid && cell.Style.FillColor != null)
                list.Add(new CheckDef { Type = "cellFill", Sheet = sheet, Cell = addr, Color = cell.Style.FillColor });
            if ((opt & CaptureOptions.Bold) != 0 && cell.Style.Bold)
                list.Add(new CheckDef { Type = "fontBold", Sheet = sheet, Cell = addr });
            if ((opt & CaptureOptions.Alignment) != 0 && cell.Style.Horizontal != "General")
                list.Add(new CheckDef { Type = "horizontalAlignment", Sheet = sheet, Cell = addr, Expected = cell.Style.Horizontal });
        }

        if ((opt & CaptureOptions.Merged) != 0)
            foreach (var m in ws.Merged)
            {
                if (!Addr.TryParseRange(m, out var c1, out var r1, out var c2, out var r2)) continue;
                bool intersects = !(r2 < rr1 || r1 > rr2 || c2 < rc1 || c1 > rc2);
                if (intersects) list.Add(new CheckDef { Type = "mergedRange", Sheet = sheet, Range = m });
            }
        return list;
    }

    static string ValueText(XCell v) =>
        v.IsNumber ? v.Number.ToString("R", CultureInfo.InvariantCulture) : v.ToString();
}
