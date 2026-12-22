using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace ExamEngine;

/// <summary>
/// Direct OOXML grader & starter builder for Microsoft PowerPoint (.pptx) — MO-310.
/// Reads ppt/presentation.xml, ppt/slides/slide*.xml, ppt/notesSlides/*.xml, ppt/slideLayouts/*.xml, docProps/core.xml.
/// </summary>
public static class PptGrader
{
    static readonly XNamespace P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    public static ProjectResult GradeProject(string pptxPath, ProjectDef project)
    {
        var pr = new ProjectResult { Project = project };
        foreach (var t in project.Tasks) pr.Tasks.Add(GradeTask(pptxPath, t));
        return pr;
    }

    public static TaskResult GradeTask(string pptxPath, TaskDef task)
    {
        var tr = new TaskResult { Task = task };
        foreach (var c in task.Checks)
        {
            try { tr.Checks.Add(Run(pptxPath, c)); }
            catch (Exception ex) { tr.Checks.Add(new CheckResult(c, false, "PowerPoint check error: " + ex.Message)); }
        }
        return tr;
    }

    public static CheckResult Run(string pptxPath, CheckDef c)
    {
        if (c.Type == "anyOf" || c.Type == "allOf")
        {
            var kids = (c.Checks ?? new List<CheckDef>()).Select(k => Run(pptxPath, k)).ToList();
            if (c.Type == "anyOf")
            {
                var best = kids.Where(k => k.Passed).OrderByDescending(k => k.Score).FirstOrDefault();
                return best != null
                    ? new CheckResult(c, true, best.Message, best.Score)
                    : new CheckResult(c, false, "No accepted PowerPoint approach matched", 0);
            }
            bool all = kids.Count > 0 && kids.All(k => k.Passed);
            return new CheckResult(c, all, all ? "All PowerPoint checks passed" : "Some PowerPoint checks failed", all ? c.Points : 0);
        }

        using var zip = ZipFile.OpenRead(pptxPath);
        return c.Type switch
        {
            "pptSlideCount" => CheckSlideCount(zip, c),
            "pptSlideText" => CheckSlideText(zip, c),
            "pptSlideHidden" => CheckSlideHidden(zip, c),
            "pptTransition" => CheckTransition(zip, c),
            "pptAnimation" => CheckAnimation(zip, c),
            "pptNotesContains" => CheckNotesContains(zip, c),
            "pptSectionExists" => CheckSectionExists(zip, c),
            "pptSmartArtExists" => CheckSmartArtExists(zip, c),
            "pptSlideSize" => CheckSlideSize(zip, c),
            "pptAccessibility" => CheckAccessibility(zip, c),
            _ => PptExtendedChecks.TryRun(zip, c) ?? new CheckResult(c, false, $"Unsupported PowerPoint check type '{c.Type}'")
        };
    }

    static List<ZipArchiveEntry> SlideEntries(ZipArchive zip) =>
        zip.Entries
            .Where(e =>
            {
                var n = e.FullName.Replace('\\', '/');
                return n.StartsWith("ppt/slides/slide", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase);
            })
            .OrderBy(e =>
            {
                var fn = Path.GetFileNameWithoutExtension(e.FullName);
                return int.TryParse(fn.Replace("slide", "", StringComparison.OrdinalIgnoreCase), out var idx) ? idx : 9999;
            })
            .ToList();

    static XDocument? LoadEntry(ZipArchiveEntry? e)
    {
        if (e == null) return null;
        using var s = e.Open();
        return XDocument.Load(s);
    }

    static XDocument? LoadSlide(ZipArchive zip, string? target)
    {
        var slides = SlideEntries(zip);
        if (int.TryParse(target, out var num) && num >= 1 && num <= slides.Count)
            return LoadEntry(slides[num - 1]);
        return slides.Count > 0 ? LoadEntry(slides[0]) : null;
    }

    static CheckResult CheckSlideCount(ZipArchive zip, CheckDef c)
    {
        var cnt = SlideEntries(zip).Count;
        var want = int.TryParse(c.Expected ?? c.Value, out var n) ? n : 1;
        var ok = cnt == want;
        return new CheckResult(c, ok, $"Slides: {cnt} (expected {want})");
    }

    static CheckResult CheckSlideText(ZipArchive zip, CheckDef c)
    {
        var doc = LoadSlide(zip, c.Target);
        if (doc == null) return new CheckResult(c, false, $"Slide '{c.Target}' not found");
        var txt = string.Join(" ", doc.Descendants(A + "t").Select(t => t.Value));
        var want = (c.Expected ?? c.Value ?? "").Trim();
        var ok = !string.IsNullOrEmpty(want) && txt.Contains(want, StringComparison.OrdinalIgnoreCase);
        return new CheckResult(c, ok, ok ? $"Slide {c.Target} contains '{want}'" : $"Slide {c.Target} missing text '{want}'");
    }

    static CheckResult CheckSlideHidden(ZipArchive zip, CheckDef c)
    {
        var doc = LoadSlide(zip, c.Target);
        if (doc == null) return new CheckResult(c, false, $"Slide '{c.Target}' not found");
        var show = doc.Root?.Attribute("show")?.Value;
        bool isHidden = show == "0" || string.Equals(show, "false", StringComparison.OrdinalIgnoreCase);
        bool expectHidden = !string.Equals(c.Value, "false", StringComparison.OrdinalIgnoreCase);
        return new CheckResult(c, isHidden == expectHidden, $"Slide {c.Target} hidden={isHidden}");
    }

    static CheckResult CheckTransition(ZipArchive zip, CheckDef c)
    {
        var doc = LoadSlide(zip, c.Target);
        if (doc == null) return new CheckResult(c, false, $"Slide '{c.Target}' not found");
        var tr = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "transition");
        if (tr == null) return new CheckResult(c, false, $"Slide {c.Target} has no transition");
        var want = (c.Expected ?? c.Value ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(want)) return new CheckResult(c, true, $"Slide {c.Target} has transition");
        var kind = tr.Elements().FirstOrDefault()?.Name.LocalName.ToLowerInvariant() ?? "";
        var ok = kind.Contains(want);
        return new CheckResult(c, ok, $"Slide {c.Target} transition='{kind}' (expected '{want}')");
    }

    static CheckResult CheckAnimation(ZipArchive zip, CheckDef c)
    {
        var doc = LoadSlide(zip, c.Target);
        if (doc == null) return new CheckResult(c, false, $"Slide '{c.Target}' not found");
        var hasTiming = doc.Descendants().Any(e => e.Name.LocalName == "timing" && e.Descendants().Any(k => k.Name.LocalName == "par"));
        return new CheckResult(c, hasTiming, hasTiming ? $"Slide {c.Target} has animation" : $"Slide {c.Target} has no animation");
    }

    static CheckResult CheckNotesContains(ZipArchive zip, CheckDef c)
    {
        var want = (c.Expected ?? c.Value ?? "").Trim();
        foreach (var e in zip.Entries.Where(x => x.FullName.Replace('\\', '/').StartsWith("ppt/notesSlides/notesSlide", StringComparison.OrdinalIgnoreCase)))
        {
            var doc = LoadEntry(e);
            var txt = doc == null ? "" : string.Join(" ", doc.Descendants(A + "t").Select(t => t.Value));
            if (txt.Contains(want, StringComparison.OrdinalIgnoreCase))
                return new CheckResult(c, true, $"Speaker notes contain '{want}'");
        }
        return new CheckResult(c, false, $"Speaker notes missing '{want}'");
    }

    static CheckResult CheckSectionExists(ZipArchive zip, CheckDef c)
    {
        var pres = zip.Entries.FirstOrDefault(e => e.FullName.Replace('\\', '/').Equals("ppt/presentation.xml", StringComparison.OrdinalIgnoreCase));
        var doc = LoadEntry(pres);
        var want = (c.Expected ?? c.Value ?? "").Trim();
        var names = doc?.Descendants().Where(e => e.Name.LocalName == "section").Select(e => e.Attribute("name")?.Value ?? "").ToList() ?? new();
        var ok = string.IsNullOrEmpty(want) ? names.Count > 0 : names.Any(n => n.Equals(want, StringComparison.OrdinalIgnoreCase));
        return new CheckResult(c, ok, ok ? $"Section '{want}' found" : $"Section '{want}' not found");
    }

    static CheckResult CheckSmartArtExists(ZipArchive zip, CheckDef c)
    {
        var doc = LoadSlide(zip, c.Target);
        var ok = doc?.Descendants().Any(e => e.Name.LocalName == "relIds") ?? false;
        return new CheckResult(c, ok, ok ? $"SmartArt detected on slide {c.Target}" : $"No SmartArt on slide {c.Target}");
    }

    static CheckResult CheckSlideSize(ZipArchive zip, CheckDef c)
    {
        var pres = zip.Entries.FirstOrDefault(e => e.FullName.Replace('\\', '/').Equals("ppt/presentation.xml", StringComparison.OrdinalIgnoreCase));
        var doc = LoadEntry(pres);
        var sz = doc?.Descendants(P + "sldSz").FirstOrDefault();
        long cx = long.TryParse(sz?.Attribute("cx")?.Value, out var x) ? x : 0;
        long cy = long.TryParse(sz?.Attribute("cy")?.Value, out var y) ? y : 1;
        double ratio = (double)cx / Math.Max(1, cy);
        var want = (c.Expected ?? c.Value ?? "16:9").Trim().ToLowerInvariant();
        bool wantWide = want is "16:9" or "widescreen" or "16x9";
        bool wantStd = want is "4:3" or "standard" or "4x3";
        bool ok = wantWide
            ? Math.Abs(ratio - 16.0 / 9.0) < 0.08
            : wantStd
                ? Math.Abs(ratio - 4.0 / 3.0) < 0.08
                : false;
        return new CheckResult(c, ok, $"Slide aspect ratio {ratio:F2} (expected {want})");
    }

    static CheckResult CheckAccessibility(ZipArchive zip, CheckDef c)
    {
        var doc = LoadSlide(zip, c.Target);
        if (doc == null) return new CheckResult(c, false, $"Slide '{c.Target}' not found");
        var want = (c.Expected ?? c.Value ?? "").Trim();
        var descrs = doc.Descendants().Where(e => e.Name.LocalName == "cNvPr")
            .Select(e => e.Attribute("descr")?.Value?.Trim() ?? "")
            .Where(s => s.Length > 0)
            .ToList();
        bool ok = string.IsNullOrEmpty(want) ? descrs.Count > 0 : descrs.Any(d => d.Contains(want, StringComparison.OrdinalIgnoreCase));
        return new CheckResult(c, ok, ok ? $"Slide {c.Target} Alt Text found" : $"Slide {c.Target} missing Alt Text '{want}'");
    }

    /// <summary>Creates a clean minimal starter .pptx file with initial slides (no external dependencies).</summary>
    public static void WriteMinimalPptx(string outPath, IEnumerable<string> slideTitles, bool widescreen = true)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
        if (File.Exists(outPath)) File.Delete(outPath);
        var titles = slideTitles.ToList();
        if (titles.Count == 0) titles.Add("Slide 1");

        using var fs = File.Create(outPath);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
        void Put(string entry, string xml)
        {
            var e = zip.CreateEntry(entry, CompressionLevel.Optimal);
            using var sw = new StreamWriter(e.Open(), new UTF8Encoding(false));
            sw.Write(xml);
        }

        var slideOverrides = string.Concat(titles.Select((_, i) =>
            $@"<Override PartName=""/ppt/slides/slide{i + 1}.xml"" ContentType=""application/vnd.openxmlformats-officedocument.presentationml.slide+xml""/>"));
        Put("[Content_Types].xml",
            @"<?xml version=""1.0"" encoding=""UTF-8""?><Types xmlns=""http://schemas.openxmlformats.org/package/2006/content-types"">" +
            @"<Default Extension=""rels"" ContentType=""application/vnd.openxmlformats-package.relationships+xml""/>" +
            @"<Default Extension=""xml"" ContentType=""application/xml""/>" +
            @"<Override PartName=""/ppt/presentation.xml"" ContentType=""application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml""/>" +
            slideOverrides + "</Types>");

        Put("_rels/.rels",
            @"<?xml version=""1.0"" encoding=""UTF-8""?><Relationships xmlns=""http://schemas.openxmlformats.org/package/2006/relationships"">" +
            @"<Relationship Id=""rId1"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"" Target=""ppt/presentation.xml""/></Relationships>");

        var presRels = string.Concat(titles.Select((_, i) =>
            $@"<Relationship Id=""rId{i + 1}"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide"" Target=""slides/slide{i + 1}.xml""/>"));
        Put("ppt/_rels/presentation.xml.rels",
            $@"<?xml version=""1.0"" encoding=""UTF-8""?><Relationships xmlns=""http://schemas.openxmlformats.org/package/2006/relationships"">{presRels}</Relationships>");

        var sldIdLst = string.Concat(titles.Select((_, i) => $@"<p:sldId id=""{256 + i}"" r:id=""rId{i + 1}""/>"));
        long cx = widescreen ? 12192000 : 9144000;
        long cy = 6858000;
        Put("ppt/presentation.xml",
            $@"<?xml version=""1.0"" encoding=""UTF-8""?><p:presentation xmlns:p=""{P}"" xmlns:r=""{R}""><p:sldIdLst>{sldIdLst}</p:sldIdLst><p:sldSz cx=""{cx}"" cy=""{cy}""/></p:presentation>");

        for (int i = 0; i < titles.Count; i++)
        {
            var esc = System.Security.SecurityElement.Escape(titles[i]);
            Put($"ppt/slides/slide{i + 1}.xml",
                $@"<?xml version=""1.0"" encoding=""UTF-8""?><p:sld xmlns:p=""{P}"" xmlns:a=""{A}""><p:cSld><p:spTree><p:sp><p:txBody><a:bodyPr/><a:p><a:r><a:t>{esc}</a:t></a:r></a:p></p:txBody></p:sp></p:spTree></p:cSld></p:sld>");
        }
    }
}
