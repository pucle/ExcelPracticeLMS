using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace ExamEngine;

/// <summary>
/// Direct OOXML grader & starter builder for Microsoft Word (.docx) — MO-110.
/// Reads word/document.xml, word/header*.xml, word/footer*.xml, word/footnotes.xml, word/settings.xml, docProps/core.xml.
/// </summary>
public static class WordGrader
{
    static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    public static ProjectResult GradeProject(string docxPath, ProjectDef project)
    {
        var pr = new ProjectResult { Project = project };
        foreach (var t in project.Tasks) pr.Tasks.Add(GradeTask(docxPath, t));
        return pr;
    }

    public static TaskResult GradeTask(string docxPath, TaskDef task)
    {
        var tr = new TaskResult { Task = task };
        foreach (var c in task.Checks)
        {
            try { tr.Checks.Add(Run(docxPath, c)); }
            catch (Exception ex) { tr.Checks.Add(new CheckResult(c, false, "Word check error: " + ex.Message)); }
        }
        return tr;
    }

    public static CheckResult Run(string docxPath, CheckDef c)
    {
        if (c.Type == "anyOf" || c.Type == "allOf")
        {
            var kids = (c.Checks ?? new List<CheckDef>()).Select(k => Run(docxPath, k)).ToList();
            if (c.Type == "anyOf")
            {
                var best = kids.Where(k => k.Passed).OrderByDescending(k => k.Score).FirstOrDefault();
                return best != null
                    ? new CheckResult(c, true, best.Message, best.Score)
                    : new CheckResult(c, false, "No accepted Word approach matched", 0);
            }
            bool all = kids.Count > 0 && kids.All(k => k.Passed);
            return new CheckResult(c, all, all ? "All Word checks passed" : "Some Word checks failed", all ? c.Points : 0);
        }

        using var zip = ZipFile.OpenRead(docxPath);
        return c.Type switch
        {
            "wordTextContains" => CheckTextContains(zip, c),
            "wordParagraphStyle" => CheckParagraphStyle(zip, c),
            "wordPageSetup" => CheckPageSetup(zip, c),
            "wordHeaderFooter" => CheckHeaderFooter(zip, c),
            "wordTableExists" => CheckTableExists(zip, c),
            "wordTocExists" => CheckTocExists(zip, c),
            "wordFootnoteExists" => CheckFootnoteExists(zip, c),
            "wordTrackChanges" => CheckTrackChanges(zip, c),
            "wordDocumentProperty" => CheckDocProperty(zip, c),
            "wordAccessibility" => CheckAccessibility(zip, c),
            _ => WordExtendedChecks.TryRun(zip, c) ?? new CheckResult(c, false, $"Unsupported Word check type '{c.Type}'")
        };
    }

    static XDocument? LoadPart(ZipArchive zip, string path)
    {
        var e = zip.Entries.FirstOrDefault(x => x.FullName.Replace('\\', '/').Equals(path, StringComparison.OrdinalIgnoreCase));
        if (e == null) return null;
        using var s = e.Open();
        return XDocument.Load(s);
    }

    static string ParagraphText(XElement p) => string.Concat(p.Descendants(W + "t").Select(t => t.Value));

    static CheckResult CheckTextContains(ZipArchive zip, CheckDef c)
    {
        var doc = LoadPart(zip, "word/document.xml");
        var allText = doc == null ? "" : string.Join("\n", doc.Descendants(W + "p").Select(ParagraphText));
        var want = (c.Expected ?? c.Value ?? "").Trim();
        var ok = !string.IsNullOrEmpty(want) && allText.Contains(want, StringComparison.OrdinalIgnoreCase);
        return new CheckResult(c, ok, ok ? $"Found text '{want}'" : $"Missing text '{want}' in document");
    }

    static CheckResult CheckParagraphStyle(ZipArchive zip, CheckDef c)
    {
        var doc = LoadPart(zip, "word/document.xml");
        var target = (c.Target ?? "").Trim();
        var wantStyle = (c.Expected ?? c.Value ?? "").Trim();
        if (doc == null) return new CheckResult(c, false, "Missing word/document.xml");
        foreach (var p in doc.Descendants(W + "p"))
        {
            var txt = ParagraphText(p);
            if (!string.IsNullOrEmpty(target) && !txt.Contains(target, StringComparison.OrdinalIgnoreCase)) continue;
            var style = p.Element(W + "pPr")?.Element(W + "pStyle")?.Attribute(W + "val")?.Value?.Trim() ?? "";
            if (style.Equals(wantStyle, StringComparison.OrdinalIgnoreCase))
                return new CheckResult(c, true, $"Paragraph '{target}' has style '{style}'");
        }
        return new CheckResult(c, false, $"No paragraph matching '{target}' has style '{wantStyle}'");
    }

    static CheckResult CheckPageSetup(ZipArchive zip, CheckDef c)
    {
        var doc = LoadPart(zip, "word/document.xml");
        if (doc == null) return new CheckResult(c, false, "Missing word/document.xml");
        var prop = (c.Property ?? "orientation").Trim().ToLowerInvariant();
        var want = (c.Expected ?? c.Value ?? "").Trim().ToLowerInvariant();
        var sectPrs = doc.Descendants(W + "sectPr").ToList();
        if (prop == "orientation")
        {
            var ok = sectPrs.Any(s => (s.Element(W + "pgSz")?.Attribute(W + "orient")?.Value ?? "portrait").Equals(want, StringComparison.OrdinalIgnoreCase));
            return new CheckResult(c, ok, ok ? $"Page orientation '{want}' matched" : $"Expected orientation '{want}'");
        }
        if (prop == "columns")
        {
            var ok = sectPrs.Any(s => (s.Element(W + "cols")?.Attribute(W + "num")?.Value ?? "1") == want);
            return new CheckResult(c, ok, ok ? $"Columns = {want} matched" : $"Expected {want} columns");
        }
        return new CheckResult(c, false, $"Unknown wordPageSetup property '{prop}'");
    }

    static CheckResult CheckHeaderFooter(ZipArchive zip, CheckDef c)
    {
        var prop = (c.Property ?? "header").Trim().ToLowerInvariant();
        var prefix = prop.StartsWith("footer") ? "word/footer" : "word/header";
        var want = (c.Expected ?? c.Value ?? "").Trim();
        foreach (var e in zip.Entries.Where(x => x.FullName.Replace('\\', '/').StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
        {
            using var s = e.Open();
            var doc = XDocument.Load(s);
            var txt = string.Concat(doc.Descendants(W + "t").Select(t => t.Value));
            if (string.IsNullOrEmpty(want) ? txt.Trim().Length > 0 : txt.Contains(want, StringComparison.OrdinalIgnoreCase))
                return new CheckResult(c, true, $"{prop} contains '{want}'");
        }
        return new CheckResult(c, false, $"No {prop} matched '{want}'");
    }

    static CheckResult CheckTableExists(ZipArchive zip, CheckDef c)
    {
        var doc = LoadPart(zip, "word/document.xml");
        var tables = doc?.Descendants(W + "tbl").ToList() ?? new();
        var prop = (c.Property ?? "").Trim().ToLowerInvariant();
        if (prop == "minrows")
        {
            var minRows = int.TryParse(c.Value ?? c.Expected, out var r) ? r : 1;
            var ok = tables.Any(t => t.Elements(W + "tr").Count() >= minRows);
            return new CheckResult(c, ok, ok ? $"Found table with >= {minRows} rows" : $"No table with >= {minRows} rows");
        }
        if (prop == "mincols")
        {
            var minCols = int.TryParse(c.Value ?? c.Expected, out var cols) ? cols : 1;
            var ok = tables.Any(t => t.Elements(W + "tr").Any(tr => tr.Elements(W + "tc").Count() >= minCols));
            return new CheckResult(c, ok, ok ? $"Found table with >= {minCols} columns" : $"No table with >= {minCols} columns");
        }
        if (prop == "style")
        {
            var want = (c.Value ?? c.Expected ?? "").Trim();
            var ok = tables.Any(t => string.Equals(t.Element(W + "tblPr")?.Element(W + "tblStyle")?.Attribute(W + "val")?.Value, want, StringComparison.OrdinalIgnoreCase));
            return new CheckResult(c, ok, ok ? $"Found table with style '{want}'" : $"No table with style '{want}'");
        }
        var minCount = int.TryParse(c.Value ?? c.Expected, out var n) ? n : 1;
        var found = tables.Count >= minCount;
        return new CheckResult(c, found, $"Word tables found: {tables.Count} (expected >= {minCount})");
    }

    static CheckResult CheckTocExists(ZipArchive zip, CheckDef c)
    {
        var doc = LoadPart(zip, "word/document.xml");
        if (doc == null) return new CheckResult(c, false, "Missing word/document.xml");
        bool hasTocField = doc.Descendants(W + "instrText").Any(t => t.Value.Contains("TOC", StringComparison.OrdinalIgnoreCase));
        bool hasTocSdt = doc.Descendants(W + "docPartGallery").Any(e => (e.Attribute(W + "val")?.Value ?? "").Contains("Table of Contents", StringComparison.OrdinalIgnoreCase));
        var ok = hasTocField || hasTocSdt;
        return new CheckResult(c, ok, ok ? "Table of Contents detected" : "No Table of Contents found");
    }

    static CheckResult CheckFootnoteExists(ZipArchive zip, CheckDef c)
    {
        var doc = LoadPart(zip, "word/footnotes.xml");
        if (doc == null) return new CheckResult(c, false, "No footnotes.xml found");
        var notes = doc.Descendants(W + "footnote")
            .Where(f => (f.Attribute(W + "type")?.Value ?? "") == "")
            .ToList();
        var want = (c.Expected ?? c.Value ?? "").Trim();
        bool ok = string.IsNullOrEmpty(want)
            ? notes.Count > 0
            : notes.Any(n => string.Concat(n.Descendants(W + "t").Select(t => t.Value)).Contains(want, StringComparison.OrdinalIgnoreCase));
        return new CheckResult(c, ok, ok ? $"Footnote matched ({notes.Count} footnotes)" : $"Expected footnote '{want}' not found");
    }

    static CheckResult CheckTrackChanges(ZipArchive zip, CheckDef c)
    {
        var settings = LoadPart(zip, "word/settings.xml");
        bool enabled = settings?.Descendants(W + "trackRevisions").Any() ?? false;
        var doc = LoadPart(zip, "word/document.xml");
        bool hasRevs = (doc?.Descendants(W + "ins").Any() ?? false) || (doc?.Descendants(W + "del").Any() ?? false);
        var ok = enabled || hasRevs;
        return new CheckResult(c, ok, ok ? "Track Changes active or revisions present" : "Track Changes not detected");
    }

    static CheckResult CheckDocProperty(ZipArchive zip, CheckDef c)
    {
        var core = LoadPart(zip, "docProps/core.xml");
        if (core == null) return new CheckResult(c, false, "Missing docProps/core.xml");
        var prop = (c.Property ?? "title").Trim().ToLowerInvariant();
        var want = (c.Expected ?? c.Value ?? "").Trim();
        var val = core.Descendants().FirstOrDefault(e => e.Name.LocalName.Equals(prop, StringComparison.OrdinalIgnoreCase))?.Value?.Trim() ?? "";
        var ok = !string.IsNullOrEmpty(want) && val.Equals(want, StringComparison.OrdinalIgnoreCase);
        return new CheckResult(c, ok, $"Document property '{prop}' = '{val}' (expected '{want}')");
    }

    static CheckResult CheckAccessibility(ZipArchive zip, CheckDef c)
    {
        var doc = LoadPart(zip, "word/document.xml");
        if (doc == null) return new CheckResult(c, false, "Missing word/document.xml");
        var want = (c.Expected ?? c.Value ?? "").Trim();
        var descrs = doc.Descendants().Where(e => e.Name.LocalName == "docPr")
            .Select(e => e.Attribute("descr")?.Value?.Trim() ?? "")
            .Where(s => s.Length > 0)
            .ToList();
        bool ok = string.IsNullOrEmpty(want) ? descrs.Count > 0 : descrs.Any(d => d.Contains(want, StringComparison.OrdinalIgnoreCase));
        return new CheckResult(c, ok, ok ? $"Word Alt Text found ({descrs.Count})" : $"Missing Alt Text '{want}'");
    }

    /// <summary>Creates a clean minimal starter .docx file with initial paragraphs (no external dependencies).</summary>
    public static void WriteMinimalDocx(string outPath, IEnumerable<(string text, string? style)> paragraphs, string title = "")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
        if (File.Exists(outPath)) File.Delete(outPath);
        using var fs = File.Create(outPath);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);

        void Put(string entry, string xml)
        {
            var e = zip.CreateEntry(entry, CompressionLevel.Optimal);
            using var sw = new StreamWriter(e.Open(), new UTF8Encoding(false));
            sw.Write(xml);
        }

        Put("[Content_Types].xml",
            @"<?xml version=""1.0"" encoding=""UTF-8""?><Types xmlns=""http://schemas.openxmlformats.org/package/2006/content-types"">" +
            @"<Default Extension=""rels"" ContentType=""application/vnd.openxmlformats-package.relationships+xml""/>" +
            @"<Default Extension=""xml"" ContentType=""application/xml""/>" +
            @"<Override PartName=""/word/document.xml"" ContentType=""application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml""/>" +
            @"<Override PartName=""/docProps/core.xml"" ContentType=""application/vnd.openxmlformats-package.core-properties+xml""/></Types>");

        Put("_rels/.rels",
            @"<?xml version=""1.0"" encoding=""UTF-8""?><Relationships xmlns=""http://schemas.openxmlformats.org/package/2006/relationships"">" +
            @"<Relationship Id=""rId1"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"" Target=""word/document.xml""/>" +
            @"<Relationship Id=""rId2"" Type=""http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties"" Target=""docProps/core.xml""/></Relationships>");

        var body = new XElement(W + "body");
        foreach (var (text, style) in paragraphs)
        {
            var p = new XElement(W + "p");
            if (!string.IsNullOrWhiteSpace(style))
                p.Add(new XElement(W + "pPr", new XElement(W + "pStyle", new XAttribute(W + "val", style))));
            p.Add(new XElement(W + "r", new XElement(W + "t", text)));
            body.Add(p);
        }
        body.Add(new XElement(W + "sectPr", new XElement(W + "pgSz", new XAttribute(W + "w", "12240"), new XAttribute(W + "h", "15840"))));
        var docXml = new XDocument(new XElement(W + "document", new XAttribute(XNamespace.Xmlns + "w", W.NamespaceName), body));
        Put("word/document.xml", docXml.ToString(SaveOptions.DisableFormatting));

        Put("docProps/core.xml",
            $@"<?xml version=""1.0"" encoding=""UTF-8""?><cp:coreProperties xmlns:cp=""http://schemas.openxmlformats.org/package/2006/metadata/core-properties"" xmlns:dc=""http://purl.org/dc/elements/1.1/""><dc:title>{System.Security.SecurityElement.Escape(title)}</dc:title></cp:coreProperties>");
    }
}
