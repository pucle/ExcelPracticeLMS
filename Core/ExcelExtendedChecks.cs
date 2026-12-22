using System.IO.Compression;
using System.Xml.Linq;

namespace ExamEngine;

/// <summary>
/// Additional MO-210 Excel OOXML checkers:
/// - chartStyle: reads both legacy c:style and extended xl/charts/style*.xml (cs:chartStyle id)
/// - quickLayout: verifies composite chart layout components (title, legend, dataLabels, gridlines)
/// - accessibility: checks Alt Text on charts/drawings and descriptive sheet naming
/// </summary>
public static class ExcelExtendedChecks
{
    public static CheckResult? TryRun(XBook book, string xlsxPath, CheckDef c) => c.Type switch
    {
        "chartStyle" => CheckChartStyle(xlsxPath, c),
        "quickLayout" => CheckQuickLayout(xlsxPath, c),
        "accessibility" => CheckAccessibility(book, xlsxPath, c),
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
        // Composite verification: Value/Expected lists required parts e.g. "title,legend,dataLabels"
        var req = (c.Value ?? c.Expected ?? "title,legend")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => s.ToLowerInvariant())
            .ToList();

        using var zip = ZipFile.OpenRead(xlsxPath);
        var chartEntries = zip.Entries
            .Where(e => e.FullName.Replace('\\', '/').StartsWith("xl/charts/chart", StringComparison.OrdinalIgnoreCase) && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (chartEntries.Count == 0) return new CheckResult(c, false, "No chart found for quickLayout check");

        foreach (var ce in chartEntries)
        {
            using var s = ce.Open();
            var doc = XDocument.Load(s);
            bool Has(string local) => doc.Descendants().Any(e => e.Name.LocalName == local);
            bool allMatch = true;
            foreach (var part in req)
            {
                var present = part switch
                {
                    "title" => Has("title"),
                    "legend" => Has("legend"),
                    "datalabels" => Has("dLbls"),
                    "datatable" => Has("dTable"),
                    "gridlines" => Has("majorGridlines"),
                    _ => true
                };
                if (!present) { allMatch = false; break; }
            }
            if (allMatch) return new CheckResult(c, true, $"QuickLayout components matched ({string.Join(", ", req)})");
        }
        return new CheckResult(c, false, $"No chart matched quickLayout components ({string.Join(", ", req)})");
    }

    static CheckResult CheckAccessibility(XBook book, string xlsxPath, CheckDef c)
    {
        var prop = (c.Property ?? "altText").Trim().ToLowerInvariant();
        if (prop == "sheetnames")
        {
            var bad = book.SheetNames.Where(n => n.StartsWith("Sheet", StringComparison.OrdinalIgnoreCase)).ToList();
            return new CheckResult(c, bad.Count == 0, bad.Count == 0 ? "All worksheet names are descriptive" : $"Default sheet names remain: {string.Join(", ", bad)}");
        }

        // Default: verify Alt Text (descr attribute on cNvPr) exists on drawing objects
        using var zip = ZipFile.OpenRead(xlsxPath);
        var drawings = zip.Entries
            .Where(e => e.FullName.Replace('\\', '/').StartsWith("xl/drawings/drawing", StringComparison.OrdinalIgnoreCase) && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var want = (c.Expected ?? c.Value ?? "").Trim();
        var foundDescr = new List<string>();
        foreach (var de in drawings)
        {
            using var s = de.Open();
            var doc = XDocument.Load(s);
            foreach (var el in doc.Descendants().Where(e => e.Name.LocalName == "cNvPr"))
            {
                var d = el.Attribute("descr")?.Value?.Trim();
                if (!string.IsNullOrEmpty(d)) foundDescr.Add(d);
            }
        }
        bool ok = string.IsNullOrEmpty(want)
            ? foundDescr.Count > 0
            : foundDescr.Any(d => d.Contains(want, StringComparison.OrdinalIgnoreCase));
        return new CheckResult(c, ok, ok ? $"Accessibility Alt Text found ({foundDescr.Count})" : $"Missing required Alt Text '{want}'");
    }
}
