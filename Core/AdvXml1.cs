using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ExamEngine;

/// <summary>Các checker nâng cao đọc trực tiếp XML của file Excel (trang tính, in ấn, workbook...).</summary>
internal static partial class Adv
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    static CheckResult R(CheckDef c, bool ok, string msg) => new(c, ok, msg);
    static string Prop(CheckDef c) => (c.Property ?? "").Trim().ToLowerInvariant();

    /// <summary>Value = "false" nghĩa là mong đợi KHÔNG có; còn lại là mong đợi có.</summary>
    static bool Want(CheckDef c) => !string.Equals(c.Value?.Trim(), "false", StringComparison.OrdinalIgnoreCase);
    static bool Bool(bool actual, CheckDef c) => actual == Want(c);
    static bool Same(string? a, string? b) => string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>So văn bản: "~abc" = chứa abc; còn lại bằng nhau (không phân biệt hoa thường).</summary>
    static bool TextMatch(string? actual, string? expected)
    {
        var e = (expected ?? "").Trim();
        if (e.StartsWith("~")) return (actual ?? "").Contains(e.Substring(1), StringComparison.OrdinalIgnoreCase);
        return Same(actual, e);
    }

    static bool NumNear(double actual, string? expected, double tol) =>
        double.TryParse(expected, NumberStyles.Float, Inv, out var d) && Math.Abs(actual - d) <= tol;

    static double Tol(CheckDef c, double dflt) => c.Tolerance > 1e-6 ? c.Tolerance : dflt;

    static double Dbl(string? s, double dflt) => double.TryParse(s, NumberStyles.Float, Inv, out var d) ? d : dflt;

    /// <summary>Thuộc tính XML kiểu bool: "1"/"true" là true; null thì dùng mặc định.</summary>
    static bool B(string? attr, bool dflt) => attr == null ? dflt : attr == "1" || attr.Equals("true", StringComparison.OrdinalIgnoreCase);

    static string NormRef(string? s) => (s ?? "").Replace("$", "").Replace("'", "").Replace(" ", "").ToUpperInvariant();

    static string NormFormula(string? s) => (s ?? "").TrimStart('=').Replace("\"", "").Replace(" ", "").ToUpperInvariant();

    static bool RefHas(string? sqref, string? range)
    {
        if (string.IsNullOrWhiteSpace(range)) return true;
        var want = NormRef(range);
        return (sqref ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(t => NormRef(t) == want);
    }

    static IEnumerable<string> Tokens(CheckDef c) =>
        (c.Accept is { Count: > 0 } ? c.Accept : (c.Value ?? "").Split(';').ToList()).Select(x => x.Trim()).Where(x => x.Length > 0);

    // ---------- điều phối ----------
    /// <summary>Trả về null nếu type không thuộc nhóm checker XML.</summary>
    public static CheckResult? DispatchXml(string path, CheckDef c)
    {
        switch (c.Type)
        {
            case "sheetProperty": case "pageSetup": case "workbookProperty": case "tableProperty": case "chartProperty":
            case "pivotProperty": case "sparkline": case "conditionalFormat": case "dataValidation": case "externalData":
            case "packagePart": case "macroExists": case "protectionProperty": case "macroProperty": case "drawingProperty":
            case "queryProperty": case "modelProperty":
                break;
            case "imageMatch":
                return ImageMatch(path, c);
            case "fileExists": case "fileContains":
                return FileCheck(c);
            default:
                return null;
        }

        using var pkg = new Pkg(path);
        return c.Type switch
        {
            "sheetProperty" => SheetProperty(pkg, c),
            "pageSetup" => PageSetup(pkg, c),
            "workbookProperty" => WorkbookProperty(pkg, c),
            "tableProperty" => TableProperty(pkg, c),
            "chartProperty" => ChartProperty(pkg, c),
            "pivotProperty" => PivotProperty(pkg, c),
            "sparkline" => SparklineCheck(pkg, c),
            "conditionalFormat" => ConditionalFormatEx(pkg, c),
            "dataValidation" => DataValidationEx(pkg, c),
            "externalData" => ExternalData(pkg, c),
            "packagePart" => PackagePart(pkg, c),
            "macroExists" => MacroExists(pkg, c),
            "macroProperty" => MacroProperty(pkg, c),
            "drawingProperty" => DrawingProperty(pkg, c),
            "queryProperty" => QueryProperty(pkg, c),
            "modelProperty" => ModelProperty(pkg, c),
            _ => R(c, false, "Unsupported checker")
        };
    }

    // =====================================================================
    //  sheetProperty
    // =====================================================================
    static double ColWidthChars(XDocument sd, int colIndex)
    {
        foreach (var col in sd.Desc("col"))
        {
            int min = (int)Dbl(col.A("min"), 0), max = (int)Dbl(col.A("max"), 0);
            if (colIndex >= min && colIndex <= max)
            {
                var w = Dbl(col.A("width"), 9.140625);
                return (w * 7 - 5) / 7;     // đổi độ rộng lưu trong file về "số ký tự" hiển thị trong Excel
            }
        }
        var d = sd.First("sheetFormatPr")?.A("defaultColWidth");
        return d != null ? (Dbl(d, 9.140625) * 7 - 5) / 7 : 8.43;
    }

    static XElement? ColEl(XDocument sd, int colIndex) =>
        sd.Desc("col").FirstOrDefault(col => colIndex >= (int)Dbl(col.A("min"), 0) && colIndex <= (int)Dbl(col.A("max"), 0));

    static XElement? RowEl(XDocument sd, int row) => sd.Desc("row").FirstOrDefault(r => (int)Dbl(r.A("r"), 0) == row);

    public static CheckResult SheetProperty(Pkg pkg, CheckDef c)
    {
        var sh = pkg.Sheet(c.Sheet);
        if (sh == null) return R(c, false, $"Worksheet '{c.Sheet}' not found");
        var sd = pkg.Xml(sh.Path) ?? new XDocument(new XElement("worksheet"));
        var view = sd.First("sheetView");
        var p = Prop(c);
        switch (p)
        {
            case "state":
            case "visibility":
                return R(c, Same(sh.State, c.Value), $"{c.Sheet} state: {sh.State}");
            case "index":
            case "position":
                return R(c, NumNear(sh.Index + 1, c.Value, 0), $"{c.Sheet} position: {sh.Index + 1}");
            case "tabcolor":
            {
                var rgb = sd.First("tabColor")?.A("rgb");
                var hex = rgb is { Length: 8 } ? rgb.Substring(2) : rgb;
                return R(c, Same(hex, (c.Value ?? "").TrimStart('#')), $"{c.Sheet} tab color: {hex ?? "(none)"}");
            }
            case "zoom":
            {
                var z = Dbl(view?.A("zoomScale"), 100);
                return R(c, NumNear(z, c.Value, 0.5), $"{c.Sheet} zoom: {z}%");
            }
            case "view":
            {
                var v = view?.A("view") ?? "normal";
                return R(c, Same(v, c.Value), $"{c.Sheet} view: {v}");
            }
            case "showgridlines": { var v = B(view?.A("showGridLines"), true); return R(c, Bool(v, c), $"{c.Sheet} gridlines shown: {v}"); }
            case "showheadings": { var v = B(view?.A("showRowColHeaders"), true); return R(c, Bool(v, c), $"{c.Sheet} headings shown: {v}"); }
            case "showformulas": { var v = B(view?.A("showFormulas"), false); return R(c, Bool(v, c), $"{c.Sheet} formulas shown: {v}"); }
            case "freezerows":
            case "freezecolumns":
            {
                var pane = view?.First("pane");
                bool frozen = pane != null && (pane.A("state") == "frozen" || pane.A("state") == "frozenSplit");
                int n = (int)Dbl(pane?.A(p == "freezerows" ? "ySplit" : "xSplit"), 0);
                bool okFreeze = frozen ? NumNear(n, c.Value, 0) : NumNear(0, c.Value, 0);     // Value 0 = không freeze
                return R(c, okFreeze, frozen ? $"{c.Sheet}: {n} frozen" : $"{c.Sheet}: no frozen panes");
            }
            case "columnwidth":
            {
                var w = ColWidthChars(sd, Addr.ColOf(c.Cell ?? "A"));
                return R(c, NumNear(w, c.Value, Tol(c, 0.5)), $"{c.Sheet} column {c.Cell} width: {w:0.##}");
            }
            case "columnhidden":
            {
                var v = B(ColEl(sd, Addr.ColOf(c.Cell ?? "A"))?.A("hidden"), false);
                return R(c, Bool(v, c), $"{c.Sheet} column {c.Cell} hidden: {v}");
            }
            case "columnoutline":
            {
                var lv = (int)Dbl(ColEl(sd, Addr.ColOf(c.Cell ?? "A"))?.A("outlineLevel"), 0);
                return R(c, NumNear(lv, c.Value, 0), $"{c.Sheet} column {c.Cell} outline level: {lv}");
            }
            case "rowheight":
            {
                var r = Addr.RowOf(c.Cell ?? "1");
                var def = Dbl(sd.First("sheetFormatPr")?.A("defaultRowHeight"), 15);
                var h = Dbl(RowEl(sd, r)?.A("ht"), def);
                return R(c, NumNear(h, c.Value, Tol(c, 0.5)), $"{c.Sheet} row {r} height: {h:0.##}");
            }
            case "rowhidden":
            {
                var r = Addr.RowOf(c.Cell ?? "1");
                var v = B(RowEl(sd, r)?.A("hidden"), false);
                return R(c, Bool(v, c), $"{c.Sheet} row {r} hidden: {v}");
            }
            case "rowoutline":
            {
                var r = Addr.RowOf(c.Cell ?? "1");
                var lv = (int)Dbl(RowEl(sd, r)?.A("outlineLevel"), 0);
                return R(c, NumNear(lv, c.Value, 0), $"{c.Sheet} row {r} outline level: {lv}");
            }
            case "summarybelow":
            {
                var v = B(sd.First("outlinePr")?.A("summaryBelow"), true);
                return R(c, Bool(v, c), $"{c.Sheet} summary rows below: {v}");
            }
            case "protected":
            {
                var v = B(sd.First("sheetProtection")?.A("sheet"), false);
                return R(c, Bool(v, c), $"{c.Sheet} protected: {v}");
            }
            case "protectedrange":
            {
                var ranges = sd.Desc("protectedRange").ToList();
                bool ok = ranges.Count > 0 && (string.IsNullOrWhiteSpace(c.Value) ||
                    ranges.Any(r => Same(r.A("name"), c.Value) || RefHas(r.A("sqref"), c.Value)));
                return R(c, ok, ranges.Count == 0 ? "No editable (protected) ranges" : $"{ranges.Count} editable range(s)");
            }
            case "autofilter":
            {
                var f = sd.Desc("autoFilter").FirstOrDefault(a => a.Parent?.Name.LocalName == "worksheet");
                bool ok = f != null && (string.IsNullOrWhiteSpace(c.Value) || c.Value.Equals("true", StringComparison.OrdinalIgnoreCase) || NormRef(f.A("ref")) == NormRef(c.Value));
                if (c.Value != null && c.Value.Equals("false", StringComparison.OrdinalIgnoreCase)) ok = f == null;
                return R(c, ok, f == null ? $"{c.Sheet}: no AutoFilter" : $"{c.Sheet} AutoFilter: {f.A("ref")}");
            }
            case "scenario":
            {
                var names = sd.Desc("scenario").Select(s => s.A("name") ?? "").ToList();
                bool ok = string.IsNullOrWhiteSpace(c.Value) ? names.Count > 0 : names.Any(n => Same(n, c.Value));
                return R(c, ok, names.Count == 0 ? "No scenarios" : "Scenarios: " + string.Join(", ", names));
            }
            case "hascomments":
            {
                var v = pkg.Related(sh.Path, "/comments").Count > 0;
                return R(c, Bool(v, c), $"{c.Sheet} has notes: {v}");
            }
            default:
                return R(c, false, $"Unknown sheetProperty '{c.Property}'");
        }
    }

    // =====================================================================
    //  pageSetup
    // =====================================================================
    static readonly Dictionary<string, int> PaperSizes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["letter"] = 1, ["legal"] = 5, ["executive"] = 7, ["a3"] = 8, ["a4"] = 9, ["a5"] = 11, ["b4"] = 12, ["b5"] = 13, ["tabloid"] = 3
    };

    static string? DefinedNameFor(Pkg pkg, string name, int sheetIndex)
    {
        var wb = pkg.Xml("xl/workbook.xml");
        return wb?.Desc("definedName").FirstOrDefault(d => d.A("name") == name && (int)Dbl(d.A("localSheetId"), -1) == sheetIndex)?.Value;
    }

    public static CheckResult PageSetup(Pkg pkg, CheckDef c)
    {
        var sh = pkg.Sheet(c.Sheet);
        if (sh == null) return R(c, false, $"Worksheet '{c.Sheet}' not found");
        var sd = pkg.Xml(sh.Path) ?? new XDocument(new XElement("worksheet"));
        var ps = sd.First("pageSetup");
        var pm = sd.First("pageMargins");
        var po = sd.First("printOptions");
        var hf = sd.First("headerFooter");
        var p = Prop(c);

        string HF(string kind) => hf?.First(kind)?.Value ?? "";
        bool HFAny(string suffix, string needle)
        {
            if (hf == null) return false;
            var n = needle.StartsWith("~") ? needle.Substring(1) : needle;     // "~chữ" = chứa chữ (như các checker khác)
            return hf.Elements().Where(e => e.Name.LocalName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                     .Any(e => e.Value.Contains(n, StringComparison.OrdinalIgnoreCase));
        }

        switch (p)
        {
            case "orientation":
            {
                var v = ps?.A("orientation") ?? "portrait";
                return R(c, Same(v, c.Value), $"{c.Sheet} orientation: {v}");
            }
            case "papersize":
            {
                int actual = (int)Dbl(ps?.A("paperSize"), 1);
                int want = PaperSizes.TryGetValue((c.Value ?? "").Trim(), out var w) ? w : (int)Dbl(c.Value, -1);
                return R(c, actual == want, $"{c.Sheet} paper size code: {actual}");
            }
            case "scale":
            {
                var v = Dbl(ps?.A("scale"), 100);
                return R(c, NumNear(v, c.Value, 0.5), $"{c.Sheet} print scale: {v}%");
            }
            case "fittopage":
            {
                var v = B(sd.First("pageSetUpPr")?.A("fitToPage"), false);
                return R(c, Bool(v, c), $"{c.Sheet} fit to page: {v}");
            }
            case "fittowidth":
            case "fittoheight":
            {
                bool fit = B(sd.First("pageSetUpPr")?.A("fitToPage"), false);
                var v = Dbl(ps?.A(p == "fittowidth" ? "fitToWidth" : "fitToHeight"), 1);
                return R(c, fit && NumNear(v, c.Value, 0), fit ? $"{c.Sheet} {p}: {v}" : $"{c.Sheet}: scaling is not set to fit");
            }
            case "marginleft": case "marginright": case "margintop": case "marginbottom": case "marginheader": case "marginfooter":
            {
                var key = p.Substring("margin".Length);
                var v = Dbl(pm?.A(key), double.NaN);
                return R(c, !double.IsNaN(v) && NumNear(v, c.Value, Tol(c, 0.01)), $"{c.Sheet} {p}: {(double.IsNaN(v) ? "(default)" : v.ToString("0.##", Inv))}");
            }
            case "marginpreset":
            {
                double l = Dbl(pm?.A("left"), 0.7), r = Dbl(pm?.A("right"), 0.7), t = Dbl(pm?.A("top"), 0.75), b = Dbl(pm?.A("bottom"), 0.75);
                string name = (Math.Abs(l - 0.7) < .01 && Math.Abs(r - 0.7) < .01 && Math.Abs(t - 0.75) < .01 && Math.Abs(b - 0.75) < .01) ? "normal"
                    : (Math.Abs(l - 1) < .01 && Math.Abs(r - 1) < .01 && Math.Abs(t - 1) < .01 && Math.Abs(b - 1) < .01) ? "wide"
                    : (Math.Abs(l - 0.25) < .01 && Math.Abs(r - 0.25) < .01 && Math.Abs(t - 0.75) < .01 && Math.Abs(b - 0.75) < .01) ? "narrow" : "custom";
                return R(c, Same(name, c.Value), $"{c.Sheet} margins: {name}");
            }
            case "centerhorizontally": { var v = B(po?.A("horizontalCentered"), false); return R(c, Bool(v, c), $"{c.Sheet} center horizontally: {v}"); }
            case "centervertically": { var v = B(po?.A("verticalCentered"), false); return R(c, Bool(v, c), $"{c.Sheet} center vertically: {v}"); }
            case "printgridlines": { var v = B(po?.A("gridLines"), false); return R(c, Bool(v, c), $"{c.Sheet} print gridlines: {v}"); }
            case "printheadings": { var v = B(po?.A("headings"), false); return R(c, Bool(v, c), $"{c.Sheet} print row/column headings: {v}"); }
            case "printarea":
            {
                var t = DefinedNameFor(pkg, "_xlnm.Print_Area", sh.Index);
                bool ok = t != null && (string.IsNullOrWhiteSpace(c.Value) || NormRef(t).EndsWith(NormRef(c.Value).Split('!').Last()));
                return R(c, ok, t == null ? $"{c.Sheet}: no print area" : $"{c.Sheet} print area: {t}");
            }
            case "printtitlerows":
            case "printtitlecolumns":
            {
                var t = DefinedNameFor(pkg, "_xlnm.Print_Titles", sh.Index);
                var parts = (t ?? "").Split(',').Select(x => NormRef(x).Split('!').Last()).ToList();
                bool rows = p == "printtitlerows";
                var hit = parts.FirstOrDefault(x => rows ? Regex.IsMatch(x, @"^\d+:\d+$") : Regex.IsMatch(x, @"^[A-Z]+:[A-Z]+$"));
                return R(c, hit != null && Same(hit, NormRef(c.Value)), t == null ? $"{c.Sheet}: no print titles" : $"{c.Sheet} print titles: {t}");
            }
            case "header": { var v = HFAny("Header", c.Value ?? "\u0001"); return R(c, v, $"{c.Sheet} header: {HF("oddHeader")}"); }
            case "footer": { var v = HFAny("Footer", c.Value ?? "\u0001"); return R(c, v, $"{c.Sheet} footer: {HF("oddFooter")}"); }
            case "pagenumber":
            {
                bool v = HFAny("Header", "&P") || HFAny("Footer", "&P");
                return R(c, Bool(v, c), $"{c.Sheet} page number in header/footer: {v}");
            }
            case "differentfirstpage": { var v = B(hf?.A("differentFirst"), false); return R(c, Bool(v, c), $"{c.Sheet} different first page: {v}"); }
            case "differentoddeven": { var v = B(hf?.A("differentOddEven"), false); return R(c, Bool(v, c), $"{c.Sheet} different odd & even: {v}"); }
            case "rowbreaks": { var n = sd.First("rowBreaks")?.Kids("brk").Count() ?? 0; return R(c, NumNear(n, c.Value, 0), $"{c.Sheet} manual row page breaks: {n}"); }
            case "colbreaks": { var n = sd.First("colBreaks")?.Kids("brk").Count() ?? 0; return R(c, NumNear(n, c.Value, 0), $"{c.Sheet} manual column page breaks: {n}"); }
            default:
                return R(c, false, $"Unknown pageSetup property '{c.Property}'");
        }
    }

    // =====================================================================
    //  workbookProperty
    // =====================================================================
    static string? CoreProp(Pkg pkg, string local) => pkg.Xml("docProps/core.xml")?.First(local)?.Value;
    static string? AppProp(Pkg pkg, string local) => pkg.Xml("docProps/app.xml")?.First(local)?.Value;

    public static CheckResult WorkbookProperty(Pkg pkg, CheckDef c)
    {
        var wb = pkg.Xml("xl/workbook.xml");
        var calc = wb?.First("calcPr");
        var p = Prop(c);
        switch (p)
        {
            case "title": case "subject": case "author": case "keywords": case "category": case "comments": case "lastmodifiedby":
            {
                var local = p switch { "author" => "creator", "comments" => "description", "lastmodifiedby" => "lastModifiedBy", _ => p };
                var v = CoreProp(pkg, local);
                return R(c, TextMatch(v, c.Value), $"Workbook {p}: {v ?? "(empty)"}");
            }
            case "company": case "manager":
            {
                var v = AppProp(pkg, p == "company" ? "Company" : "Manager");
                return R(c, TextMatch(v, c.Value), $"Workbook {p}: {v ?? "(empty)"}");
            }
            case "calcmode":
            {
                var v = calc?.A("calcMode") ?? "auto";
                return R(c, Same(v, c.Value), $"Calculation mode: {v}");
            }
            case "iterate": { var v = B(calc?.A("iterate"), false); return R(c, Bool(v, c), $"Iterative calculation: {v}"); }
            case "iteratecount": { var v = Dbl(calc?.A("iterateCount"), 100); return R(c, NumNear(v, c.Value, 0), $"Max iterations: {v}"); }
            case "iteratedelta": { var v = Dbl(calc?.A("iterateDelta"), 0.001); return R(c, NumNear(v, c.Value, 1e-9), $"Max change: {v}"); }
            case "fullprecision": { var v = B(calc?.A("fullPrecision"), true); return R(c, Bool(v, c), $"Full precision: {v}"); }
            case "structureprotected": { var v = B(wb?.First("workbookProtection")?.A("lockStructure"), false); return R(c, Bool(v, c), $"Workbook structure protected: {v}"); }
            case "windowsprotected": { var v = B(wb?.First("workbookProtection")?.A("lockWindows"), false); return R(c, Bool(v, c), $"Workbook windows protected: {v}"); }
            case "sheetcount": return R(c, NumNear(pkg.Sheets.Count, c.Value, 0), $"Sheets: {pkg.Sheets.Count}");
            case "sheetorder":
            {
                var names = pkg.Sheets.Select(s => s.Name).ToList();
                var want = (c.Value ?? "").Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).ToList();
                bool ok = names.Count >= want.Count && want.Select((n, i) => Same(names[i], n)).All(x => x);
                return R(c, ok, "Sheet order: " + string.Join(", ", names));
            }
            case "activesheet":
            {
                int i = (int)Dbl(wb?.First("workbookView")?.A("activeTab"), 0);
                var name = i >= 0 && i < pkg.Sheets.Count ? pkg.Sheets[i].Name : "";
                return R(c, Same(name, c.Value), $"Active sheet: {name}");
            }
            case "hasmacros": { var v = pkg.Has("xl/vbaProject.bin"); return R(c, Bool(v, c), $"Contains macros (VBA): {v}"); }
            case "hasexternallinks": { var v = pkg.PartNames.Any(n => n.StartsWith("xl/externalLinks/", StringComparison.OrdinalIgnoreCase)); return R(c, Bool(v, c), $"Has external links: {v}"); }
            case "hasdatamodel": { var v = pkg.PartNames.Any(n => n.StartsWith("xl/model/", StringComparison.OrdinalIgnoreCase)); return R(c, Bool(v, c), $"Has data model: {v}"); }
            case "themename":
            {
                var v = pkg.Xml("xl/theme/theme1.xml")?.Root?.A("name");
                return R(c, TextMatch(v, c.Value), $"Theme: {v ?? "(none)"}");
            }
            case "themefontmajor":
            case "themefontminor":
            {
                var scheme = pkg.Xml("xl/theme/theme1.xml")?.First(p == "themefontmajor" ? "majorFont" : "minorFont");
                var v = scheme?.First("latin")?.A("typeface");
                return R(c, TextMatch(v, c.Value), $"Theme font ({p}): {v ?? "(none)"}");
            }
            default:
                return R(c, false, $"Unknown workbookProperty '{c.Property}'");
        }
    }
}
