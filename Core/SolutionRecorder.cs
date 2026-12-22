using System.IO.Compression;
using System.Xml.Linq;

namespace ExamEngine;

/// <summary>
/// "Ghi lời giải" (Solution Recorder): compares a starter Office file (.xlsx / .docx / .pptx)
/// against a teacher-solved file and automatically suggests ready-to-use CheckDef items.
/// Supports wrapping multiple alternative solutions into an `anyOf` check.
/// </summary>
public static class SolutionRecorder
{
    public static List<CheckDef> SuggestChecks(string beforePath, string afterPath, string? app = null)
    {
        var kind = Grader.NormalizeApp(app, afterPath);
        return kind switch
        {
            "word" => DiffWord(beforePath, afterPath),
            "powerpoint" => DiffPowerPoint(beforePath, afterPath),
            _ => DiffExcel(beforePath, afterPath)
        };
    }

    public static CheckDef WrapAnyOf(IEnumerable<CheckDef> alternatives, double points = 1) => new()
    {
        Type = "anyOf",
        Points = points,
        Checks = alternatives.ToList()
    };

    static List<CheckDef> DiffExcel(string beforePath, string afterPath)
    {
        var list = new List<CheckDef>();
        using var bBook = XBook.Open(beforePath);
        using var aBook = XBook.Open(afterPath);

        // 1. New worksheets
        var oldSheets = new HashSet<string>(bBook.SheetNames, StringComparer.OrdinalIgnoreCase);
        foreach (var sh in aBook.SheetNames)
        {
            if (!oldSheets.Contains(sh))
                list.Add(new CheckDef { Type = "sheetExists", Sheet = sh, Points = 1 });
        }

        // 2. Changed cells & newly added formulas
        foreach (var sh in aBook.SheetNames)
        {
            var aSheet = aBook.Sheet(sh);
            var bSheet = bBook.Contains(sh) ? bBook.Sheet(sh) : null;
            foreach (var ac in aSheet.UsedCells())
            {
                var addr = ac.Address;
                var bc = bSheet?.Cell(addr);
                var aFormula = (ac.FormulaA1 ?? "").Trim();
                var bFormula = (bc?.FormulaA1 ?? "").Trim();
                var aVal = ac.ToString().Trim();
                var bVal = (bc?.ToString() ?? "").Trim();

                if (!string.IsNullOrEmpty(aFormula) && !aFormula.Equals(bFormula, StringComparison.OrdinalIgnoreCase))
                {
                    var fnMatch = System.Text.RegularExpressions.Regex.Match(aFormula, @"([A-Z0-9_.]+)\(", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    if (fnMatch.Success)
                    {
                        list.Add(new CheckDef
                        {
                            Type = "formulaUses",
                            Sheet = sh,
                            Cell = addr,
                            Accept = new List<string> { fnMatch.Groups[1].Value.ToUpperInvariant() + "(" },
                            Points = 1
                        });
                    }
                    else
                    {
                        list.Add(new CheckDef { Type = "cellFormula", Sheet = sh, Cell = addr, Expected = aFormula, Points = 1 });
                    }
                }
                if (!string.IsNullOrEmpty(aVal) && !aVal.Equals(bVal, StringComparison.OrdinalIgnoreCase))
                {
                    list.Add(new CheckDef { Type = "cellValue", Sheet = sh, Cell = addr, Expected = aVal, Points = 1 });
                }
            }
        }

        // 3. New tables (xl/tables/table*.xml)
        var oldTables = ReadTableNames(beforePath);
        foreach (var tbl in ReadTableNames(afterPath))
        {
            if (!oldTables.Contains(tbl))
                list.Add(new CheckDef { Type = "tableExists", Expected = tbl, Points = 1 });
        }

        // 4. New chart styles
        using var bZip = ZipFile.OpenRead(beforePath);
        using var aZip = ZipFile.OpenRead(afterPath);
        int bCharts = bZip.Entries.Count(e => e.FullName.Contains("xl/charts/chart", StringComparison.OrdinalIgnoreCase));
        int aCharts = aZip.Entries.Count(e => e.FullName.Contains("xl/charts/chart", StringComparison.OrdinalIgnoreCase));
        if (aCharts > bCharts)
            list.Add(new CheckDef { Type = "chartExists", Points = 1 });

        return list;
    }

    static HashSet<string> ReadTableNames(string xlsxPath)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var zip = ZipFile.OpenRead(xlsxPath);
        foreach (var e in zip.Entries.Where(x => x.FullName.Replace('\\', '/').StartsWith("xl/tables/table", StringComparison.OrdinalIgnoreCase)))
        {
            using var s = e.Open();
            var doc = XDocument.Load(s);
            var n = doc.Root?.Attribute("displayName")?.Value ?? doc.Root?.Attribute("name")?.Value;
            if (!string.IsNullOrWhiteSpace(n)) set.Add(n);
        }
        return set;
    }

    static List<CheckDef> DiffWord(string beforePath, string afterPath)
    {
        var list = new List<CheckDef>();
        XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        using var bZip = ZipFile.OpenRead(beforePath);
        using var aZip = ZipFile.OpenRead(afterPath);

        XDocument? Load(ZipArchive z, string p)
        {
            var e = z.Entries.FirstOrDefault(x => x.FullName.Replace('\\', '/').Equals(p, StringComparison.OrdinalIgnoreCase));
            if (e == null) return null;
            using var s = e.Open();
            return XDocument.Load(s);
        }

        var bDoc = Load(bZip, "word/document.xml");
        var aDoc = Load(aZip, "word/document.xml");
        if (aDoc != null)
        {
            // Orientation changed to landscape
            bool bLand = bDoc?.Descendants(W + "pgSz").Any(x => x.Attribute(W + "orient")?.Value == "landscape") ?? false;
            bool aLand = aDoc.Descendants(W + "pgSz").Any(x => x.Attribute(W + "orient")?.Value == "landscape");
            if (aLand && !bLand)
                list.Add(new CheckDef { Type = "wordPageSetup", Property = "orientation", Value = "landscape", Points = 1 });

            // Newly applied paragraph styles (e.g., Heading1)
            var bStyles = bDoc?.Descendants(W + "pStyle").Select(s => s.Attribute(W + "val")?.Value ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new();
            foreach (var p in aDoc.Descendants(W + "p"))
            {
                var st = p.Element(W + "pPr")?.Element(W + "pStyle")?.Attribute(W + "val")?.Value ?? "";
                if (!string.IsNullOrEmpty(st) && !bStyles.Contains(st))
                {
                    var txt = string.Concat(p.Descendants(W + "t").Select(t => t.Value)).Trim();
                    list.Add(new CheckDef { Type = "wordParagraphStyle", Target = txt.Length > 40 ? txt[..40] : txt, Expected = st, Points = 1 });
                    bStyles.Add(st);
                }
            }

            // New tables
            int bTbl = bDoc?.Descendants(W + "tbl").Count() ?? 0;
            int aTbl = aDoc.Descendants(W + "tbl").Count();
            if (aTbl > bTbl)
            {
                var lastTbl = aDoc.Descendants(W + "tbl").Last();
                int rows = lastTbl.Elements(W + "tr").Count();
                list.Add(new CheckDef { Type = "wordTableExists", Property = "minRows", Value = rows.ToString(), Points = 1 });
            }

            // TOC added
            bool bToc = bDoc?.Descendants(W + "instrText").Any(t => t.Value.Contains("TOC", StringComparison.OrdinalIgnoreCase)) ?? false;
            bool aToc = aDoc.Descendants(W + "instrText").Any(t => t.Value.Contains("TOC", StringComparison.OrdinalIgnoreCase));
            if (aToc && !bToc)
                list.Add(new CheckDef { Type = "wordTocExists", Points = 1 });
        }

        // Track changes enabled
        var bSet = Load(bZip, "word/settings.xml");
        var aSet = Load(aZip, "word/settings.xml");
        bool bTrk = bSet?.Descendants(W + "trackRevisions").Any() ?? false;
        bool aTrk = aSet?.Descendants(W + "trackRevisions").Any() ?? false;
        if (aTrk && !bTrk)
            list.Add(new CheckDef { Type = "wordTrackChanges", Value = "true", Points = 1 });

        return list;
    }

    static List<CheckDef> DiffPowerPoint(string beforePath, string afterPath)
    {
        var list = new List<CheckDef>();
        XNamespace P = "http://schemas.openxmlformats.org/presentationml/2006/main";
        using var bZip = ZipFile.OpenRead(beforePath);
        using var aZip = ZipFile.OpenRead(afterPath);

        XDocument? Load(ZipArchive z, string p)
        {
            var e = z.Entries.FirstOrDefault(x => x.FullName.Replace('\\', '/').Equals(p, StringComparison.OrdinalIgnoreCase));
            if (e == null) return null;
            using var s = e.Open();
            return XDocument.Load(s);
        }

        var bPres = Load(bZip, "ppt/presentation.xml");
        var aPres = Load(aZip, "ppt/presentation.xml");
        int bCount = bPres?.Descendants(P + "sldId").Count() ?? 0;
        int aCount = aPres?.Descendants(P + "sldId").Count() ?? 0;
        if (aCount != bCount && aCount > 0)
            list.Add(new CheckDef { Type = "pptSlideCount", Expected = aCount.ToString(), Points = 1 });

        // Slide size switched to 16:9
        var bSz = bPres?.Descendants(P + "sldSz").FirstOrDefault();
        var aSz = aPres?.Descendants(P + "sldSz").FirstOrDefault();
        double Ratio(XElement? el) => el == null ? 0 : (double)(long.TryParse(el.Attribute("cx")?.Value, out var x) ? x : 0) / Math.Max(1, long.TryParse(el.Attribute("cy")?.Value, out var y) ? y : 1);
        if (Math.Abs(Ratio(aSz) - 16.0 / 9.0) < 0.08 && Math.Abs(Ratio(bSz) - 16.0 / 9.0) >= 0.08)
            list.Add(new CheckDef { Type = "pptSlideSize", Expected = "widescreen", Points = 1 });

        // Check per-slide hidden / transition / animation additions
        for (int i = 1; i <= aCount; i++)
        {
            var bSlide = Load(bZip, $"ppt/slides/slide{i}.xml");
            var aSlide = Load(aZip, $"ppt/slides/slide{i}.xml");
            if (aSlide == null) continue;
            if (aSlide.Root?.Attribute("show")?.Value == "0" && bSlide?.Root?.Attribute("show")?.Value != "0")
                list.Add(new CheckDef { Type = "pptSlideHidden", Target = i.ToString(), Value = "true", Points = 1 });
            var aTr = aSlide.Descendants().FirstOrDefault(e => e.Name.LocalName == "transition");
            var bTr = bSlide?.Descendants().FirstOrDefault(e => e.Name.LocalName == "transition");
            if (aTr != null && bTr == null)
            {
                var kind = aTr.Elements().FirstOrDefault()?.Name.LocalName ?? "fade";
                list.Add(new CheckDef { Type = "pptTransition", Target = i.ToString(), Expected = kind, Points = 1 });
            }
            bool aAnim = aSlide.Descendants().Any(e => e.Name.LocalName == "timing" && e.Descendants().Any(k => k.Name.LocalName == "par"));
            bool bAnim = bSlide?.Descendants().Any(e => e.Name.LocalName == "timing" && e.Descendants().Any(k => k.Name.LocalName == "par")) ?? false;
            if (aAnim && !bAnim)
                list.Add(new CheckDef { Type = "pptAnimation", Target = i.ToString(), Points = 1 });
        }

        return list;
    }
}
