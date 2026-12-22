using System.IO.Compression;
using System.Xml.Linq;

namespace ExamEngine;

/// <summary>
/// Full MO-210 Excel extended OOXML checkers covering remaining MOS Skills Measured items:
/// - chartStyle: reads both legacy c:style and extended xl/charts/style*.xml (cs:chartStyle id)
/// - quickLayout: verifies composite chart layout components (title, legend, dataLabels, gridlines, axes)
/// - accessibility: checks Alt Text on charts/drawings and descriptive sheet naming
/// - sheetOrder: verifies exact tab order or relative position (before/after)
/// - chartSheet: verifies a chart was moved to a dedicated chart sheet (xl/chartsheets/)
/// - printTitles: verifies Print Titles rows/columns (_xlnm.Print_Titles) and print gridlines/headings/fitToPage
/// - pageBreaks: verifies manual row/column page breaks on a worksheet
/// - workbookInspect: verifies Document Inspector cleanup (personal properties, comments, hidden sheets)
/// </summary>
public static class ExcelExtendedChecks
{
    public static CheckResult? TryRun(XBook book, string xlsxPath, CheckDef c) => c.Type switch
    {
        "chartStyle" => CheckChartStyle(xlsxPath, c),
        "quickLayout" => CheckQuickLayout(xlsxPath, c),
        "accessibility" => CheckAccessibility(book, xlsxPath, c),
        "sheetOrder" => CheckSheetOrder(book, c),
        "chartSheet" => CheckChartSheet(xlsxPath, c),
        "printTitles" => CheckPrintTitles(xlsxPath, c),
        "pageBreaks" => CheckPageBreaks(xlsxPath, c),
        "workbookInspect" => CheckWorkbookInspect(book, xlsxPath, c),
        _ => null
    };

    static CheckResult CheckChartStyle(string xlsxPath, CheckDef c)
    {
        var want = (c.Expected ?? c.Value ?? "").Trim();
        using var zip = ZipFile.OpenRead(xlsxPath);
        var foundIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            if (name.StartsWith("xl/charts/style", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            {
                using var s = entry.Open();
                var doc = XDocument.Load(s);
                var id = doc.Root?.Attribute("id")?.Value?.Trim();
                if (!string.IsNullOrEmpty(id)) foundIds.Add(id);
            }
            else if (name.StartsWith("xl/charts/chart", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            {
                using var s = entry.Open();
                var doc = XDocument.Load(s);
                var st = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "style")?.Attribute("val")?.Value?.Trim();
                if (!string.IsNullOrEmpty(st)) foundIds.Add(st);
            }
        }

        var ok = !string.IsNullOrEmpty(want)
            ? foundIds.Contains(want) || (c.Accept?.Any(a => foundIds.Contains(a.Trim())) ?? false)
            : foundIds.Count > 0;
        return new CheckResult(c, ok, $"Chart style expected '{want}', found [{string.Join(", ", foundIds)}]");
    }

    static CheckResult CheckQuickLayout(string xlsxPath, CheckDef c)
    {
        var req = (c.Expected ?? c.Value ?? "title,legend")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => x.ToLowerInvariant())
            .ToList();

        using var zip = ZipFile.OpenRead(xlsxPath);
        var chartEntries = zip.Entries
            .Where(e => e.FullName.Replace('\\', '/').StartsWith("xl/charts/chart", StringComparison.OrdinalIgnoreCase)
                        && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (chartEntries.Count == 0) return new CheckResult(c, false, "No chart found in workbook");

        foreach (var entry in chartEntries)
        {
            using var s = entry.Open();
            var doc = XDocument.Load(s);
            var localNames = new HashSet<string>(doc.Descendants().Select(e => e.Name.LocalName), StringComparer.OrdinalIgnoreCase);

            bool allMatch = true;
            foreach (var part in req)
            {
                bool has = part switch
                {
                    "title" => localNames.Contains("title"),
                    "legend" => localNames.Contains("legend"),
                    "datalabels" => localNames.Contains("dLbls"),
                    "datatable" => localNames.Contains("dTable"),
                    "gridlines" => localNames.Contains("majorGridlines") || localNames.Contains("minorGridlines"),
                    "axes" => localNames.Contains("catAx") || localNames.Contains("valAx"),
                    _ => localNames.Contains(part)
                };
                if (!has) { allMatch = false; break; }
            }
            if (allMatch) return new CheckResult(c, true, $"QuickLayout matched [{string.Join(", ", req)}]");
        }
        return new CheckResult(c, false, $"No chart matched QuickLayout components [{string.Join(", ", req)}]");
    }

    static CheckResult CheckAccessibility(XBook book, string xlsxPath, CheckDef c)
    {
        var prop = (c.Property ?? "chartAltText").Trim().ToLowerInvariant();
        if (prop == "sheetnames")
        {
            var bad = book.SheetNames.Where(n => n.StartsWith("Sheet", StringComparison.OrdinalIgnoreCase) && int.TryParse(n[5..], out _)).ToList();
            var ok = bad.Count == 0;
            return new CheckResult(c, ok, ok ? "All worksheet names are descriptive" : $"Default sheet names remain: {string.Join(", ", bad)}");
        }

        using var zip = ZipFile.OpenRead(xlsxPath);
        var drawingEntries = zip.Entries
            .Where(e => e.FullName.Replace('\\', '/').StartsWith("xl/drawings/drawing", StringComparison.OrdinalIgnoreCase)
                        && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (drawingEntries.Count == 0) return new CheckResult(c, false, "No drawings/charts found to inspect Alt Text");

        var want = (c.Expected ?? c.Value ?? "").Trim();
        int totalObjs = 0, withAlt = 0;
        bool matchedText = string.IsNullOrEmpty(want);
        foreach (var entry in drawingEntries)
        {
            using var s = entry.Open();
            var doc = XDocument.Load(s);
            foreach (var nv in doc.Descendants().Where(e => e.Name.LocalName == "cNvPr"))
            {
                var name = nv.Attribute("name")?.Value ?? "";
                if (string.IsNullOrEmpty(name)) continue;
                totalObjs++;
                var descr = nv.Attribute("descr")?.Value?.Trim() ?? "";
                var title = nv.Attribute("title")?.Value?.Trim() ?? "";
                var combined = $"{title} {descr}".Trim();
                if (combined.Length > 0)
                {
                    withAlt++;
                    if (!string.IsNullOrEmpty(want) && combined.Contains(want, StringComparison.OrdinalIgnoreCase))
                        matchedText = true;
                }
            }
        }
        var passed = totalObjs > 0 && withAlt == totalObjs && matchedText;
        return new CheckResult(c, passed, $"Alt Text present on {withAlt}/{totalObjs} objects" + (string.IsNullOrEmpty(want) ? "" : $" (wanted '{want}')"));
    }

    static CheckResult CheckSheetOrder(XBook book, CheckDef c)
    {
        var names = book.SheetNames.ToList();
        var want = (c.Expected ?? c.Value ?? "").Trim();
        var prop = (c.Property ?? "exact").Trim().ToLowerInvariant();
        if (prop == "index" && !string.IsNullOrWhiteSpace(c.Sheet) && int.TryParse(want, out var idx))
        {
            int actual = names.FindIndex(n => n.Equals(c.Sheet, StringComparison.OrdinalIgnoreCase)) + 1; // 1-based
            return new CheckResult(c, actual == idx, $"Sheet '{c.Sheet}' position is {actual} (expected {idx})");
        }
        if (prop == "before" && !string.IsNullOrWhiteSpace(c.Sheet))
        {
            int a = names.FindIndex(n => n.Equals(c.Sheet, StringComparison.OrdinalIgnoreCase));
            int b = names.FindIndex(n => n.Equals(want, StringComparison.OrdinalIgnoreCase));
            bool ok = a >= 0 && b >= 0 && a < b;
            return new CheckResult(c, ok, $"Sheet '{c.Sheet}' before '{want}': {ok}");
        }
        var expectedOrder = want.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        bool exact = expectedOrder.Length > 0 && expectedOrder.Length == names.Count
            && expectedOrder.Zip(names, (e, a) => e.Equals(a, StringComparison.OrdinalIgnoreCase)).All(x => x);
        return new CheckResult(c, exact, $"Sheet order [{string.Join(", ", names)}] (expected [{string.Join(", ", expectedOrder)}])");
    }

    static CheckResult CheckChartSheet(string xlsxPath, CheckDef c)
    {
        using var zip = ZipFile.OpenRead(xlsxPath);
        var chartSheets = zip.Entries.Where(e => e.FullName.Replace('\\', '/').StartsWith("xl/chartsheets/sheet", StringComparison.OrdinalIgnoreCase)).ToList();
        var wantName = (c.Expected ?? c.Value ?? c.Sheet ?? "").Trim();
        if (string.IsNullOrEmpty(wantName))
            return new CheckResult(c, chartSheets.Count > 0, $"Chart sheets found: {chartSheets.Count}");

        var wbEntry = zip.Entries.FirstOrDefault(e => e.FullName.Replace('\\', '/').Equals("xl/workbook.xml", StringComparison.OrdinalIgnoreCase));
        if (wbEntry == null) return new CheckResult(c, false, "Missing xl/workbook.xml");
        using var s = wbEntry.Open();
        var doc = XDocument.Load(s);
        bool namedExists = doc.Descendants().Any(e => e.Name.LocalName == "sheet" && string.Equals(e.Attribute("name")?.Value, wantName, StringComparison.OrdinalIgnoreCase));
        bool ok = chartSheets.Count > 0 && namedExists;
        return new CheckResult(c, ok, ok ? $"Chart sheet '{wantName}' exists" : $"Chart sheet '{wantName}' not found (chartsheets={chartSheets.Count})");
    }

    static CheckResult CheckPrintTitles(string xlsxPath, CheckDef c)
    {
        var prop = (c.Property ?? "rows").Trim().ToLowerInvariant();
        var want = (c.Expected ?? c.Value ?? "").Trim();
        using var zip = ZipFile.OpenRead(xlsxPath);
        var wbEntry = zip.Entries.FirstOrDefault(e => e.FullName.Replace('\\', '/').Equals("xl/workbook.xml", StringComparison.OrdinalIgnoreCase));
        if (wbEntry == null) return new CheckResult(c, false, "Missing xl/workbook.xml");

        if (prop is "rows" or "columns" or "cols")
        {
            using var s = wbEntry.Open();
            var doc = XDocument.Load(s);
            var defs = doc.Descendants().Where(e => e.Name.LocalName == "definedName" && string.Equals(e.Attribute("name")?.Value, "_xlnm.Print_Titles", StringComparison.OrdinalIgnoreCase)).ToList();
            if (defs.Count == 0) return new CheckResult(c, false, "No Print Titles defined");
            var texts = defs.Select(d => d.Value.Replace("$", "")).ToList();
            var cleanWant = want.Replace("$", "");
            bool ok = string.IsNullOrEmpty(cleanWant) || texts.Any(t => t.Contains(cleanWant, StringComparison.OrdinalIgnoreCase));
            return new CheckResult(c, ok, $"Print Titles: [{string.Join("; ", texts)}] (expected '{want}')");
        }

        // printGridlines, printHeadings, fitToWidth, fitToHeight on worksheet XML
        foreach (var entry in zip.Entries.Where(e => e.FullName.Replace('\\', '/').StartsWith("xl/worksheets/sheet", StringComparison.OrdinalIgnoreCase) && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            using var s = entry.Open();
            var doc = XDocument.Load(s);
            if (prop == "gridlines")
            {
                var po = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "printOptions");
                if (po?.Attribute("gridLines")?.Value == "1") return new CheckResult(c, true, "Print gridlines enabled");
            }
            else if (prop == "headings")
            {
                var po = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "printOptions");
                if (po?.Attribute("headings")?.Value == "1") return new CheckResult(c, true, "Print headings enabled");
            }
            else if (prop == "fittowidth" || prop == "fittoheight")
            {
                var ps = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "pageSetup");
                var attr = prop == "fittowidth" ? "fitToWidth" : "fitToHeight";
                if (string.Equals(ps?.Attribute(attr)?.Value, want, StringComparison.OrdinalIgnoreCase))
                    return new CheckResult(c, true, $"{attr}={want} matched");
            }
        }
        return new CheckResult(c, false, $"Print option '{prop}'='{want}' not matched");
    }

    static CheckResult CheckPageBreaks(string xlsxPath, CheckDef c)
    {
        var prop = (c.Property ?? "row").Trim().ToLowerInvariant();
        var want = (c.Expected ?? c.Value ?? "").Trim();
        using var zip = ZipFile.OpenRead(xlsxPath);
        var tag = prop.StartsWith("col") ? "colBreaks" : "rowBreaks";
        foreach (var entry in zip.Entries.Where(e => e.FullName.Replace('\\', '/').StartsWith("xl/worksheets/sheet", StringComparison.OrdinalIgnoreCase) && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            using var s = entry.Open();
            var doc = XDocument.Load(s);
            var brks = doc.Descendants().Where(e => e.Name.LocalName == tag).SelectMany(b => b.Elements().Where(k => k.Name.LocalName == "brk")).ToList();
            if (brks.Count == 0) continue;
            if (string.IsNullOrEmpty(want)) return new CheckResult(c, true, $"Found {brks.Count} manual {tag}");
            if (brks.Any(b => b.Attribute("id")?.Value == want)) return new CheckResult(c, true, $"Manual page break at {prop} {want}");
        }
        return new CheckResult(c, false, $"No manual {prop} page break matched '{want}'");
    }

    static CheckResult CheckWorkbookInspect(XBook book, string xlsxPath, CheckDef c)
    {
        var prop = (c.Property ?? "noPersonalInfo").Trim().ToLowerInvariant();
        using var zip = ZipFile.OpenRead(xlsxPath);
        if (prop == "nopersonalinfo")
        {
            var core = zip.Entries.FirstOrDefault(e => e.FullName.Replace('\\', '/').Equals("docProps/core.xml", StringComparison.OrdinalIgnoreCase));
            if (core == null) return new CheckResult(c, true, "Personal properties removed");
            using var s = core.Open();
            var doc = XDocument.Load(s);
            var creator = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "creator")?.Value?.Trim() ?? "";
            var lastMod = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "lastModifiedBy")?.Value?.Trim() ?? "";
            bool ok = creator.Length == 0 && lastMod.Length == 0;
            return new CheckResult(c, ok, ok ? "Personal info cleared" : $"Personal info remains (creator='{creator}', lastModifiedBy='{lastMod}')");
        }
        if (prop == "nocomments")
        {
            bool hasComments = zip.Entries.Any(e => e.FullName.Replace('\\', '/').StartsWith("xl/comments", StringComparison.OrdinalIgnoreCase));
            return new CheckResult(c, !hasComments, !hasComments ? "All comments removed" : "Workbook still contains comments");
        }
        if (prop == "nohiddensheets")
        {
            var wb = zip.Entries.FirstOrDefault(e => e.FullName.Replace('\\', '/').Equals("xl/workbook.xml", StringComparison.OrdinalIgnoreCase));
            if (wb == null) return new CheckResult(c, false, "Missing xl/workbook.xml");
            using var s = wb.Open();
            var doc = XDocument.Load(s);
            var hidden = doc.Descendants().Where(e => e.Name.LocalName == "sheet" && !string.IsNullOrEmpty(e.Attribute("state")?.Value) && e.Attribute("state")?.Value != "visible").ToList();
            return new CheckResult(c, hidden.Count == 0, hidden.Count == 0 ? "No hidden sheets" : $"{hidden.Count} hidden sheets remain");
        }
        return new CheckResult(c, false, $"Unknown workbookInspect property '{prop}'");
    }
}
