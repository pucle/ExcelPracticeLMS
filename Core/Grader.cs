using System.Globalization;
using System.Xml.Linq;

namespace ExamEngine;

/// <summary>
/// Chấm điểm. Toàn bộ đọc file bằng trình đọc OOXML riêng (XBook + Pkg), KHÔNG dùng ClosedXML/OpenXML SDK, nên một tính năng lạ trong file
/// (pivot, slicer, data model, chart đặc biệt...) không bao giờ làm hỏng việc chấm.
/// </summary>
public static class Grader
{
    /// <summary>Chấm một project trên một file xlsx (nên là bản SaveCopyAs, không bị Excel khoá).</summary>
    public static ProjectResult GradeProject(string path, ProjectDef project)
    {
        using var book = XBook.Open(path);
        var pr = new ProjectResult { Project = project };
        foreach (var t in project.Tasks) pr.Tasks.Add(GradeTask(book, path, t));
        return pr;
    }

    /// <summary>Chấm đa ứng dụng (Excel MO-210, Word MO-110, PowerPoint MO-310) dựa theo app hoặc phần mở rộng file.</summary>
    public static ProjectResult GradeProjectAuto(string? app, string path, ProjectDef project)
    {
        var kind = NormalizeApp(app, path);
        return kind switch
        {
            "word" => WordGrader.GradeProject(path, project),
            "powerpoint" => PptGrader.GradeProject(path, project),
            _ => GradeProject(path, project)
        };
    }

    /// <summary>Chấm 1 task đa ứng dụng (Excel / Word / PowerPoint).</summary>
    public static TaskResult GradeTaskAuto(string? app, string path, TaskDef task)
    {
        var kind = NormalizeApp(app, path);
        return kind switch
        {
            "word" => WordGrader.GradeTask(path, task),
            "powerpoint" => PptGrader.GradeTask(path, task),
            _ => GradeTask(path, task)
        };
    }

    public static string NormalizeApp(string? app, string? path = null)
    {
        var a = (app ?? "").Trim().ToLowerInvariant();
        if (a is "word" or "docx" or "mo-110" or "mo110") return "word";
        if (a is "powerpoint" or "ppt" or "pptx" or "mo-310" or "mo310") return "powerpoint";
        if (a is "excel" or "xlsx" or "mo-210" or "mo210") return "excel";
        var ext = Path.GetExtension(path ?? "").ToLowerInvariant();
        return ext switch
        {
            ".docx" or ".docm" => "word",
            ".pptx" or ".pptm" => "powerpoint",
            _ => "excel"
        };
    }

    /// <summary>Kết quả 0 điểm cho project chưa được chấm (để tính đúng tổng điểm tối đa).</summary>
    public static ProjectResult Ungraded(ProjectDef project, string reason = "Project not graded")
    {
        var pr = new ProjectResult { Project = project, Graded = false };
        foreach (var t in project.Tasks)
        {
            var tr = new TaskResult { Task = t };
            foreach (var c in t.Checks) tr.Checks.Add(new CheckResult(c, false, reason));
            pr.Tasks.Add(tr);
        }
        return pr;
    }

    /// <summary>Chấm một check đơn lẻ trên một file (dùng cho kiểm thử/công cụ).</summary>
    public static CheckResult GradeCheck(string path, CheckDef check)
    {
        try
        {
            using var book = XBook.Open(path);
            return Run(book, path, check);
        }
        catch (Exception ex) { return new CheckResult(check, false, "Could not evaluate: " + ex.Message); }
    }

    /// <summary>Chấm riêng một task (chế độ Practice).</summary>
    public static TaskResult GradeTask(string path, TaskDef task)
    {
        using var book = XBook.Open(path);
        return GradeTask(book, path, task);
    }

    static TaskResult GradeTask(XBook book, string path, TaskDef t)
    {
        var tr = new TaskResult { Task = t };
        foreach (var c in t.Checks)
        {
            try { tr.Checks.Add(Run(book, path, c)); }
            catch (Exception ex) { tr.Checks.Add(new CheckResult(c, false, "Could not evaluate: " + ex.Message)); }
        }
        return tr;
    }

    static CheckResult Run(XBook book, string path, CheckDef c)
    {
        // anyOf: đúng một trong nhiều cách (mỗi cách có điểm riêng); allOf: phải đúng tất cả
        if (c.Type == "anyOf" || c.Type == "allOf")
        {
            var kids = (c.Checks ?? new List<CheckDef>()).Select(k =>
            {
                try { return Run(book, path, k); }
                catch (Exception ex) { return new CheckResult(k, false, "Could not evaluate: " + ex.Message); }
            }).ToList();
            if (c.Type == "anyOf")
            {
                var best = kids.Where(k => k.Passed).OrderByDescending(k => k.Score).FirstOrDefault();
                return best != null
                    ? new CheckResult(c, true, best.Message, best.Score)
                    : new CheckResult(c, false, "None of the accepted approaches matched: " + string.Join(" | ", kids.Select(k => k.Message)), 0);
            }
            bool all = kids.Count > 0 && kids.All(k => k.Passed);
            return new CheckResult(c, all, all ? "All conditions met" : "Not met: " + string.Join(" | ", kids.Where(k => !k.Passed).Select(k => k.Message)), all ? c.Points : 0);
        }

        // conditionalFormat/dataValidation chỉ dùng bản nâng cao khi có Property; còn lại giữ cách chấm cũ bên dưới
        bool legacy = (c.Type == "conditionalFormat" || c.Type == "dataValidation") && string.IsNullOrWhiteSpace(c.Property);
        if (!legacy)
        {
            var adv = Adv.DispatchCells(book, path, c) ?? Adv.DispatchXml(path, c) ?? ExcelExtendedChecks.TryRun(book, path, c);
            if (adv != null) return adv;
        }

        bool ok; string msg;
        switch (c.Type)
        {
            case "sheetExists":
                ok = book.Contains(c.Sheet!); msg = $"Worksheet '{c.Sheet}'"; break;

            case "cellValue":
            {
                var v = Cell(book, c);
                ok = Expected(c).Any(e => ValueEquals(v, e, c.Tolerance));
                msg = $"{c.Sheet}!{c.Cell} value: {v}"; break;
            }
            case "cellFormula":
            {
                var cell = Cell(book, c);
                var got = Norm(cell.FormulaA1);
                ok = cell.HasFormula && Expected(c).Any(e => Norm(e) == got);
                msg = $"{c.Sheet}!{c.Cell} formula: {(cell.HasFormula ? cell.FormulaA1 : "(none)")}"; break;
            }
            case "numberFormat":
            {
                var f = Cell(book, c).Style.NumberFormat;
                var accepted = c.Accept is { Count: > 0 } ? c.Accept : new List<string> { c.Format ?? "" };
                ok = FormatClass.AnyMatch(f, accepted);      // hỗ trợ cả loại định dạng (@currency, @percent:0, @date...)
                msg = $"{c.Sheet}!{c.Cell} number format: {f}"; break;
            }
            case "cellFill":
            {
                var st = Cell(book, c).Style;
                var hex = st.FillSolid ? st.FillColor ?? "" : "";
                ok = st.FillSolid && (string.Equals(c.Color, "any", StringComparison.OrdinalIgnoreCase) || Adv.ColorEq(hex, c.Color));
                msg = $"{c.Sheet}!{c.Cell} fill: {(st.FillSolid ? hex : "none")}"; break;
            }
            case "fontBold":
                ok = Cell(book, c).Style.Bold; msg = $"{c.Sheet}!{c.Cell} bold"; break;

            case "horizontalAlignment":
            {
                var h = Cell(book, c).Style.Horizontal;
                ok = string.Equals(h, c.Expected, StringComparison.OrdinalIgnoreCase);
                msg = $"{c.Sheet}!{c.Cell} alignment: {h}"; break;
            }
            case "mergedRange":
            {
                var ws = book.Sheet(c.Sheet!);
                bool merged = ws.Merged.Any(r => NormRef(r) == NormRef(c.Range));
                ok = string.Equals(c.Value?.Trim(), "false", StringComparison.OrdinalIgnoreCase) ? !merged : merged;
                msg = merged ? $"Merged range {c.Range}" : $"{c.Range} is not merged"; break;
            }
            case "freezeRows":
            {
                var pane = Adv.PaneOf(path, c.Sheet!);
                var rows = pane.rows;
                ok = pane.frozen && rows == int.Parse(c.Expected!);
                msg = pane.frozen ? $"{c.Sheet}: {rows} row(s) frozen" : $"{c.Sheet}: no frozen panes"; break;
            }
            case "chartExists":
            {
                var (n, any) = Adv.LegacyChartType(path, c.Sheet, c.ChartType);
                ok = any;
                msg = n == 0 ? "No chart found" : $"{n} chart(s) found"; break;
            }
            case "chartTitle":
            {
                var titles = Adv.LegacyChartTitles(path, c.Sheet);
                ok = titles.Any(t => string.Equals(t?.Trim(), c.Expected?.Trim(), StringComparison.OrdinalIgnoreCase));
                msg = titles.Count == 0 ? "No chart found" : "Chart title: " + (titles[0] ?? "(none)"); break;
            }
            case "tableExists":
            {
                var tables = Adv.TablesOf(path, c.Sheet!);
                bool wantTable = !string.Equals(c.Value?.Trim(), "false", StringComparison.OrdinalIgnoreCase);
                bool found = tables.Any(tb =>
                    (c.Range == null || string.Equals(tb.reference, c.Range, StringComparison.OrdinalIgnoreCase)) &&
                    (c.Expected == null || string.Equals(tb.style, c.Expected, StringComparison.OrdinalIgnoreCase)));
                ok = found == wantTable;
                msg = tables.Count == 0 ? "No table found" : $"Table {tables[0].reference}, style {tables[0].style ?? "(none)"}";
                break;
            }
            case "formulaUses":
            {
                var cell = Cell(book, c);
                var f = cell.HasFormula ? FormulaKey(cell.FormulaA1) : "";
                var tokens = Expected(c).Select(FormulaKey).Where(t => t.Length > 0).ToList();
                ok = cell.HasFormula && tokens.Count > 0 && tokens.All(t => f.Contains(t));
                msg = $"{c.Sheet}!{c.Cell} formula: {(cell.HasFormula ? cell.FormulaA1 : "(none)")}"; break;
            }
            case "definedName":
            {
                var names = Adv.DefinedNamesOf(path);
                var hit = names.FirstOrDefault(n => string.Equals(n.name, c.Expected, StringComparison.OrdinalIgnoreCase));
                ok = hit.name != null && (c.Range == null || NormRef(hit.text) == NormRef(c.Range)) &&
                     (c.Accept == null || c.Accept.All(t => FormulaKey(hit.text).Contains(FormulaKey(t))));   // Accept: đoạn bắt buộc có trong công thức của name
                msg = hit.name == null ? $"Name '{c.Expected}' not found" : $"Name '{c.Expected}' refers to {hit.text}"; break;
            }
            case "conditionalFormat":
            {
                var cfs = Adv.LegacyCf(path, c.Sheet!);
                ok = cfs.Any(cf => RefMatch(cf.sqref, c.Range) && (c.Expected == null || cf.types.Any(t => string.Equals(t, c.Expected, StringComparison.OrdinalIgnoreCase))));
                msg = cfs.Count == 0 ? "No conditional formatting found" : $"{cfs.Count} conditional format rule set(s) found"; break;
            }
            case "dataValidation":
            {
                var dvs = Adv.LegacyDv(path, c.Sheet!);
                ok = dvs.Any(dv => RefMatch(dv.sqref, c.Range) && (c.Expected == null || string.Equals(dv.type, c.Expected, StringComparison.OrdinalIgnoreCase)));
                msg = dvs.Count == 0 ? "No data validation found" : $"{dvs.Count} data validation rule(s) found"; break;
            }
            default:
                return new CheckResult(c, false, $"Unsupported checker '{c.Type}'");
        }
        return new CheckResult(c, ok, msg);
    }

    // ---------- helpers ----------
    // Excel lưu các định dạng có sẵn (vd "#,##0") chỉ bằng số hiệu (numFmtId=3); đổi số hiệu về chuỗi định dạng để so sánh được.
    internal static string BuiltInFormat(int id) => BuiltInFormats.TryGetValue(id, out var code) ? code : $"numFmtId={id}";

    static readonly Dictionary<int, string> BuiltInFormats = new()
    {
        [0] = "General", [1] = "0", [2] = "0.00", [3] = "#,##0", [4] = "#,##0.00", [5] = "$#,##0_);($#,##0)", [6] = "$#,##0_);[Red]($#,##0)",
        [7] = "$#,##0.00_);($#,##0.00)", [8] = "$#,##0.00_);[Red]($#,##0.00)", [9] = "0%", [10] = "0.00%",
        [11] = "0.00E+00", [12] = "# ?/?", [13] = "# ??/??", [14] = "mm-dd-yy", [15] = "d-mmm-yy", [16] = "d-mmm",
        [17] = "mmm-yy", [18] = "h:mm AM/PM", [19] = "h:mm:ss AM/PM", [20] = "h:mm", [21] = "h:mm:ss", [22] = "m/d/yy h:mm",
        [37] = "#,##0 ;(#,##0)", [38] = "#,##0 ;[Red](#,##0)", [39] = "#,##0.00;(#,##0.00)", [40] = "#,##0.00;[Red](#,##0.00)",
        [41] = "_(* #,##0_);_(* (#,##0);_(* \"-\"_);_(@_)", [42] = "_($* #,##0_);_($* (#,##0);_($* \"-\"_);_(@_)",
        [43] = "_(* #,##0.00_);_(* (#,##0.00);_(* \"-\"??_);_(@_)", [44] = "_($* #,##0.00_);_($* (#,##0.00);_($* \"-\"??_);_(@_)",
        [45] = "mm:ss", [46] = "[h]:mm:ss", [47] = "mmss.0", [48] = "##0.0E+0", [49] = "@"
    };

    static string NormRef(string? s) => (s ?? "").Replace("$", "").Replace("'", "").Replace(" ", "").ToUpperInvariant();

    /// <summary>sqref (có thể nhiều vùng cách nhau bởi dấu cách) có chứa đúng vùng range không.</summary>
    static bool RefMatch(string? sqref, string? range)
    {
        if (string.IsNullOrWhiteSpace(range)) return true;
        var want = NormRef(range);
        return (sqref ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(t => NormRef(t) == want);
    }

    static XCell Cell(XBook book, CheckDef c) => book.Sheet(c.Sheet!).Cell(c.Cell!);

    static IEnumerable<string> Expected(CheckDef c) =>
        c.Accept is { Count: > 0 } ? c.Accept : new List<string> { c.Expected ?? "" };

    static string Norm(string f) => FormulaKey(f);

    /// <summary>Công thức dạng chuẩn để so sánh: bỏ =, khoảng trắng, tiền tố _xlfn., viết hoa.</summary>
    public static string FormulaKey(string? f) => Adv.CleanFormula(f).TrimStart('=').Replace(" ", "").ToUpperInvariant();

    static readonly string[] DateFormats = { "yyyy-MM-dd", "d/M/yyyy", "dd/MM/yyyy", "M/d/yyyy", "yyyy/MM/dd", "d-M-yyyy" };

    static bool ValueEquals(XCell v, string exp, double tol)
    {
        if (v.IsNumber)
        {
            if (double.TryParse(exp, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                return Math.Abs(v.Number - d) <= tol;
            // kỳ vọng là một ngày (vd 2026-03-15): so với số serial của ô ngày
            if (DateTime.TryParseExact(exp.Trim(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                return Math.Abs(v.Number - dt.ToOADate()) <= Math.Max(tol, 1e-6);
        }
        return string.Equals(v.ToString().Trim(), exp.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
