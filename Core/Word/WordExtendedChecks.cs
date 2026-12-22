using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace ExamEngine;

/// <summary>
/// Full MO-110 Word Associate OOXML checkers covering all remaining Skills Measured:
/// wordFontFormat, wordParagraphFormat, wordList, wordBreak, wordBookmark, wordHyperlink,
/// wordPageDesign, wordTableAdvanced, wordReference, wordGraphic, wordComment.
/// </summary>
public static class WordExtendedChecks
{
    static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    public static CheckResult? TryRun(ZipArchive zip, CheckDef c) => c.Type switch
    {
        "wordFontFormat" => CheckFontFormat(zip, c),
        "wordParagraphFormat" => CheckParagraphFormat(zip, c),
        "wordList" => CheckList(zip, c),
        "wordBreak" => CheckBreak(zip, c),
        "wordBookmark" => CheckBookmark(zip, c),
        "wordHyperlink" => CheckHyperlink(zip, c),
        "wordPageDesign" => CheckPageDesign(zip, c),
        "wordTableAdvanced" => CheckTableAdvanced(zip, c),
        "wordReference" => CheckReference(zip, c),
        "wordGraphic" => CheckGraphic(zip, c),
        "wordComment" => CheckComment(zip, c),
        _ => null
    };

    static XDocument? LoadPart(ZipArchive zip, string partName)
    {
        var e = zip.Entries.FirstOrDefault(x => x.FullName.Replace('\\', '/').Equals(partName, StringComparison.OrdinalIgnoreCase));
        if (e == null) return null;
        using var s = e.Open();
        return XDocument.Load(s);
    }

    static List<XElement> TargetParagraphs(XDocument doc, string? target)
    {
        var all = doc.Descendants(W + "p").ToList();
        if (string.IsNullOrWhiteSpace(target)) return all;
        var t = target.Trim();
        return all.Where(p => string.Concat(p.Descendants(W + "t").Select(x => x.Value)).Contains(t, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    static bool IsOn(XElement? el)
    {
        if (el == null) return false;
        var v = el.Attribute(W + "val")?.Value?.Trim().ToLowerInvariant();
        return v is null or "" or "1" or "true" or "single" or "on";
    }

    static CheckResult CheckFontFormat(ZipArchive zip, CheckDef c)
    {
        var doc = LoadPart(zip, "word/document.xml");
        if (doc == null) return new CheckResult(c, false, "Missing word/document.xml");
        var prop = (c.Property ?? "bold").Trim().ToLowerInvariant();
        var want = (c.Expected ?? c.Value ?? "true").Trim();
        var paras = TargetParagraphs(doc, c.Target);
        if (paras.Count == 0) return new CheckResult(c, false, $"No paragraph matched target '{c.Target}'");

        var runs = paras.SelectMany(p => p.Descendants(W + "r")).ToList();
        bool ok = prop switch
        {
            "bold" => runs.Any(r => IsOn(r.Element(W + "rPr")?.Element(W + "b"))),
            "italic" => runs.Any(r => IsOn(r.Element(W + "rPr")?.Element(W + "i"))),
            "underline" => runs.Any(r =>
            {
                var u = r.Element(W + "rPr")?.Element(W + "u");
                if (u == null) return false;
                var val = u.Attribute(W + "val")?.Value ?? "single";
                return !val.Equals("none", StringComparison.OrdinalIgnoreCase);
            }),
            "strike" => runs.Any(r => IsOn(r.Element(W + "rPr")?.Element(W + "strike"))),
            "smallcaps" => runs.Any(r => IsOn(r.Element(W + "rPr")?.Element(W + "smallCaps"))),
            "allcaps" => runs.Any(r => IsOn(r.Element(W + "rPr")?.Element(W + "caps"))),
            "fontname" => runs.Any(r =>
            {
                var rf = r.Element(W + "rPr")?.Element(W + "rFonts");
                var name = rf?.Attribute(W + "ascii")?.Value ?? rf?.Attribute(W + "hAnsi")?.Value ?? "";
                return name.Equals(want, StringComparison.OrdinalIgnoreCase);
            }),
            "fontsize" => double.TryParse(want, NumberStyles.Any, CultureInfo.InvariantCulture, out var pt) && runs.Any(r =>
            {
                var szStr = r.Element(W + "rPr")?.Element(W + "sz")?.Attribute(W + "val")?.Value;
                return double.TryParse(szStr, NumberStyles.Any, CultureInfo.InvariantCulture, out var halfPt) && Math.Abs(halfPt / 2.0 - pt) < 0.25;
            }),
            "fontcolor" => runs.Any(r =>
            {
                var col = (r.Element(W + "rPr")?.Element(W + "color")?.Attribute(W + "val")?.Value ?? "").TrimStart('#');
                return col.Equals(want.TrimStart('#'), StringComparison.OrdinalIgnoreCase);
            }),
            "highlight" => runs.Any(r =>
            {
                var hl = r.Element(W + "rPr")?.Element(W + "highlight")?.Attribute(W + "val")?.Value ?? "";
                return string.IsNullOrEmpty(want) || want.Equals("true", StringComparison.OrdinalIgnoreCase)
                    ? hl.Length > 0 && !hl.Equals("none", StringComparison.OrdinalIgnoreCase)
                    : hl.Equals(want, StringComparison.OrdinalIgnoreCase);
            }),
            _ => false
        };
        return new CheckResult(c, ok, $"wordFontFormat {prop}='{want}' on '{c.Target ?? "*"}': {(ok ? "matched" : "not matched")}");
    }

    static CheckResult CheckParagraphFormat(ZipArchive zip, CheckDef c)
    {
        var doc = LoadPart(zip, "word/document.xml");
        if (doc == null) return new CheckResult(c, false, "Missing word/document.xml");
        var prop = (c.Property ?? "alignment").Trim().ToLowerInvariant();
        var want = (c.Expected ?? c.Value ?? "").Trim().ToLowerInvariant();
        var paras = TargetParagraphs(doc, c.Target);
        if (paras.Count == 0) return new CheckResult(c, false, $"No paragraph matched target '{c.Target}'");

        bool ok = prop switch
        {
            "alignment" => paras.Any(p =>
            {
                var jc = (p.Element(W + "pPr")?.Element(W + "jc")?.Attribute(W + "val")?.Value ?? "left").ToLowerInvariant();
                if (want == "justify") return jc is "both" or "justify";
                return jc == want;
            }),
            "linespacing" => double.TryParse(want, NumberStyles.Any, CultureInfo.InvariantCulture, out var mult) && paras.Any(p =>
            {
                var lineStr = p.Element(W + "pPr")?.Element(W + "spacing")?.Attribute(W + "line")?.Value;
                if (!double.TryParse(lineStr, NumberStyles.Any, CultureInfo.InvariantCulture, out var lineVal)) return false;
                // 240 = single spacing (1.0), 360 = 1.5, 480 = 2.0
                return Math.Abs(lineVal / 240.0 - mult) < 0.08 || Math.Abs(lineVal - mult) < 5;
            }),
            "spacebefore" => double.TryParse(want, NumberStyles.Any, CultureInfo.InvariantCulture, out var ptB) && paras.Any(p =>
            {
                var v = p.Element(W + "pPr")?.Element(W + "spacing")?.Attribute(W + "before")?.Value;
                return double.TryParse(v, NumberStyles.Any, CultureInfo.InvariantCulture, out var tw) && (Math.Abs(tw / 20.0 - ptB) < 0.5 || Math.Abs(tw - ptB) < 5);
            }),
            "spaceafter" => double.TryParse(want, NumberStyles.Any, CultureInfo.InvariantCulture, out var ptA) && paras.Any(p =>
            {
                var v = p.Element(W + "pPr")?.Element(W + "spacing")?.Attribute(W + "after")?.Value;
                return double.TryParse(v, NumberStyles.Any, CultureInfo.InvariantCulture, out var tw) && (Math.Abs(tw / 20.0 - ptA) < 0.5 || Math.Abs(tw - ptA) < 5);
            }),
            "indentleft" => paras.Any(p => p.Element(W + "pPr")?.Element(W + "ind")?.Attribute(W + "left") != null),
            "indentfirstline" => paras.Any(p => p.Element(W + "pPr")?.Element(W + "ind")?.Attribute(W + "firstLine") != null),
            "hanging" => paras.Any(p => p.Element(W + "pPr")?.Element(W + "ind")?.Attribute(W + "hanging") != null),
            "keepnext" => paras.Any(p => IsOn(p.Element(W + "pPr")?.Element(W + "keepNext"))),
            "pagebreakbefore" => paras.Any(p => IsOn(p.Element(W + "pPr")?.Element(W + "pageBreakBefore"))),
            "shading" => paras.Any(p =>
            {
                var fill = (p.Element(W + "pPr")?.Element(W + "shd")?.Attribute(W + "fill")?.Value ?? "").TrimStart('#');
                return string.IsNullOrEmpty(want) || want == "true"
                    ? fill.Length > 0 && !fill.Equals("auto", StringComparison.OrdinalIgnoreCase)
                    : fill.Equals(want.TrimStart('#'), StringComparison.OrdinalIgnoreCase);
            }),
            "border" => paras.Any(p => p.Element(W + "pPr")?.Element(W + "pBdr")?.HasElements == true),
            "dropcap" => paras.Any(p =>
            {
                var dc = p.Element(W + "pPr")?.Element(W + "framePr")?.Attribute(W + "dropCap")?.Value ?? "";
                return dc.Length > 0 && !dc.Equals("none", StringComparison.OrdinalIgnoreCase);
            }),
            _ => false
        };
        return new CheckResult(c, ok, $"wordParagraphFormat {prop}='{want}': {(ok ? "matched" : "not matched")}");
    }

    static CheckResult CheckList(ZipArchive zip, CheckDef c)
    {
        var doc = LoadPart(zip, "word/document.xml");
        if (doc == null) return new CheckResult(c, false, "Missing word/document.xml");
        var prop = (c.Property ?? "exists").Trim().ToLowerInvariant();
        var want = (c.Expected ?? c.Value ?? "").Trim().ToLowerInvariant();
        var paras = TargetParagraphs(doc, c.Target);
        var listParas = paras.Where(p => p.Element(W + "pPr")?.Element(W + "numPr") != null).ToList();

        if (prop == "count")
        {
            int min = int.TryParse(want, out var n) ? n : 1;
            return new CheckResult(c, listParas.Count >= min, $"List items found: {listParas.Count} (expected >= {min})");
        }
        if (prop == "level")
        {
            int wantLvl = int.TryParse(want, out var l) ? l : 1;
            bool ok = listParas.Any(p => int.TryParse(p.Element(W + "pPr")?.Element(W + "numPr")?.Element(W + "ilvl")?.Attribute(W + "val")?.Value, out var lv) && lv == wantLvl);
            return new CheckResult(c, ok, $"List level {wantLvl}: {(ok ? "matched" : "not matched")}");
        }
        if (listParas.Count == 0) return new CheckResult(c, false, "No bulleted/numbered list found");
        if (prop == "exists") return new CheckResult(c, true, $"Found {listParas.Count} list item(s)");

        // Inspect word/numbering.xml to distinguish bullet vs numbered
        var numDoc = LoadPart(zip, "word/numbering.xml");
        if (numDoc == null) return new CheckResult(c, false, "Missing word/numbering.xml");
        var fmts = numDoc.Descendants(W + "numFmt").Select(x => (x.Attribute(W + "val")?.Value ?? "").ToLowerInvariant()).ToHashSet();
        bool matched = prop switch
        {
            "bullet" => fmts.Contains("bullet"),
            "numbered" => fmts.Any(f => f is "decimal" or "lowerletter" or "upperletter" or "lowerroman" or "upperroman"),
            "format" => fmts.Contains(want),
            _ => fmts.Count > 0
        };
        return new CheckResult(c, matched, $"wordList {prop} (formats: {string.Join(",", fmts)})");
    }

    static CheckResult CheckBreak(ZipArchive zip, CheckDef c)
    {
        var doc = LoadPart(zip, "word/document.xml");
        if (doc == null) return new CheckResult(c, false, "Missing word/document.xml");
        var kind = (c.Expected ?? c.Value ?? c.Property ?? "page").Trim().ToLowerInvariant();
        if (kind is "page" or "column")
        {
            bool ok = doc.Descendants(W + "br").Any(b => string.Equals(b.Attribute(W + "type")?.Value, kind, StringComparison.OrdinalIgnoreCase));
            return new CheckResult(c, ok, $"{kind} break: {(ok ? "found" : "not found")}");
        }
        var sectTypes = doc.Descendants(W + "sectPr").Select(s => (s.Element(W + "type")?.Attribute(W + "val")?.Value ?? "nextPage").ToLowerInvariant()).ToList();
        bool hasMultiSect = sectTypes.Count > 1;
        bool sectOk = kind switch
        {
            "section" => hasMultiSect,
            "continuous" or "sectioncontinuous" => sectTypes.Contains("continuous"),
            "nextpage" or "sectionnextpage" => hasMultiSect && sectTypes.Contains("nextpage"),
            "evenpage" or "sectioneven" => sectTypes.Contains("evenpage"),
            "oddpage" or "sectionodd" => sectTypes.Contains("oddpage"),
            _ => hasMultiSect
        };
        return new CheckResult(c, sectOk, $"Section break '{kind}': {(sectOk ? "found" : "not found")} (sections={sectTypes.Count})");
    }

    static CheckResult CheckBookmark(ZipArchive zip, CheckDef c)
    {
        var doc = LoadPart(zip, "word/document.xml");
        if (doc == null) return new CheckResult(c, false, "Missing word/document.xml");
        var want = (c.Expected ?? c.Value ?? "").Trim();
        var names = doc.Descendants(W + "bookmarkStart")
            .Select(b => b.Attribute(W + "name")?.Value ?? "")
            .Where(n => !string.IsNullOrEmpty(n) && !n.StartsWith("_"))
            .ToList();
        bool ok = string.IsNullOrEmpty(want) ? names.Count > 0 : names.Any(n => n.Equals(want, StringComparison.OrdinalIgnoreCase));
        return new CheckResult(c, ok, $"Bookmarks [{string.Join(", ", names)}] (expected '{want}')");
    }

    static CheckResult CheckHyperlink(ZipArchive zip, CheckDef c)
    {
        var doc = LoadPart(zip, "word/document.xml");
        if (doc == null) return new CheckResult(c, false, "Missing word/document.xml");
        var want = (c.Expected ?? c.Value ?? "").Trim();
        var links = doc.Descendants(W + "hyperlink").ToList();
        if (links.Count == 0) return new CheckResult(c, false, "No hyperlink found in document");
        if (string.IsNullOrEmpty(want)) return new CheckResult(c, true, $"Found {links.Count} hyperlink(s)");

        // Check internal anchor
        if (links.Any(l => (l.Attribute(W + "anchor")?.Value ?? "").Contains(want, StringComparison.OrdinalIgnoreCase)))
            return new CheckResult(c, true, $"Internal hyperlink anchor '{want}' found");

        // Check external relationship target
        var rels = LoadPart(zip, "word/_rels/document.xml.rels");
        var rIds = links.Select(l => l.Attribute(R + "id")?.Value).Where(id => !string.IsNullOrEmpty(id)).ToHashSet();
        var targets = rels?.Descendants().Where(e => e.Name.LocalName == "Relationship" && rIds.Contains(e.Attribute("Id")?.Value))
            .Select(e => e.Attribute("Target")?.Value ?? "").ToList() ?? new();
        bool ok = targets.Any(t => t.Contains(want, StringComparison.OrdinalIgnoreCase));
        return new CheckResult(c, ok, $"Hyperlink targets [{string.Join(", ", targets)}] (expected '{want}')");
    }

    static CheckResult CheckPageDesign(ZipArchive zip, CheckDef c)
    {
        var doc = LoadPart(zip, "word/document.xml");
        if (doc == null) return new CheckResult(c, false, "Missing word/document.xml");
        var prop = (c.Property ?? "pageColor").Trim().ToLowerInvariant();
        var want = (c.Expected ?? c.Value ?? "").Trim();

        if (prop == "pagecolor")
        {
            var col = (doc.Descendants(W + "background").FirstOrDefault()?.Attribute(W + "color")?.Value ?? "").TrimStart('#');
            bool ok = string.IsNullOrEmpty(want) ? col.Length > 0 : col.Equals(want.TrimStart('#'), StringComparison.OrdinalIgnoreCase);
            return new CheckResult(c, ok, $"Page color='{col}' (expected '{want}')");
        }
        if (prop == "pageborder")
        {
            bool ok = doc.Descendants(W + "pgBorders").Any(b => b.HasElements);
            return new CheckResult(c, ok, ok ? "Page border present" : "No page border found");
        }
        if (prop == "linenumbers")
        {
            bool ok = doc.Descendants(W + "lnNumType").Any();
            return new CheckResult(c, ok, ok ? "Line numbers enabled" : "No line numbers configured");
        }
        if (prop == "watermark")
        {
            foreach (var e in zip.Entries.Where(x => x.FullName.Replace('\\', '/').StartsWith("word/header", StringComparison.OrdinalIgnoreCase)))
            {
                using var s = e.Open();
                var hdoc = XDocument.Load(s);
                var raw = hdoc.ToString();
                if (raw.Contains("PowerPlusWaterMarkObject", StringComparison.OrdinalIgnoreCase)
                    || raw.Contains("WordPictureWatermark", StringComparison.OrdinalIgnoreCase)
                    || (!string.IsNullOrEmpty(want) && raw.Contains(want, StringComparison.OrdinalIgnoreCase) && raw.Contains("textpath", StringComparison.OrdinalIgnoreCase)))
                    return new CheckResult(c, true, $"Watermark detected in {e.Name}");
            }
            return new CheckResult(c, false, "No watermark detected in headers");
        }
        if (prop is "margintop" or "marginbottom" or "marginleft" or "marginright")
        {
            var attr = prop["margin".Length..]; // top, bottom, left, right
            if (!double.TryParse(want, NumberStyles.Any, CultureInfo.InvariantCulture, out var expectedVal))
                return new CheckResult(c, false, $"Invalid margin value '{want}'");
            // Support inches (<= 10) or twips (> 10; 1 inch = 1440 twips)
            double targetTwips = expectedVal <= 10 ? expectedVal * 1440.0 : expectedVal;
            bool ok = doc.Descendants(W + "pgMar").Any(m =>
                double.TryParse(m.Attribute(W + attr)?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var tw)
                && Math.Abs(tw - targetTwips) <= 40);
            return new CheckResult(c, ok, $"Margin {attr} expected {expectedVal} ({targetTwips:0} twips): {(ok ? "matched" : "not matched")}");
        }
        return new CheckResult(c, false, $"Unknown wordPageDesign property '{prop}'");
    }

    static CheckResult CheckTableAdvanced(ZipArchive zip, CheckDef c)
    {
        var doc = LoadPart(zip, "word/document.xml");
        var tables = doc?.Descendants(W + "tbl").ToList() ?? new();
        if (tables.Count == 0) return new CheckResult(c, false, "No Word table found");
        var prop = (c.Property ?? "headerRowRepeat").Trim().ToLowerInvariant();
        var want = (c.Expected ?? c.Value ?? "").Trim();

        bool ok = prop switch
        {
            "headerrowrepeat" => tables.Any(t => t.Descendants(W + "tblHeader").Any()),
            "mergedcells" => tables.Any(t => t.Descendants(W + "gridSpan").Any(g => int.TryParse(g.Attribute(W + "val")?.Value, out var n) && n > 1) || t.Descendants(W + "vMerge").Any()),
            "autofit" => tables.Any(t =>
            {
                var lay = t.Element(W + "tblPr")?.Element(W + "tblLayout")?.Attribute(W + "type")?.Value ?? "autofit";
                return string.IsNullOrEmpty(want) || lay.Equals(want, StringComparison.OrdinalIgnoreCase);
            }),
            "celltext" => tables.Any(t => string.Concat(t.Descendants(W + "t").Select(x => x.Value)).Contains(want, StringComparison.OrdinalIgnoreCase)),
            "cellalign" => tables.Any(t => t.Descendants(W + "vAlign").Any(v => string.Equals(v.Attribute(W + "val")?.Value, want, StringComparison.OrdinalIgnoreCase))),
            "sorted" => tables.Any(t =>
            {
                var rows = t.Elements(W + "tr").Skip(1).ToList(); // skip header
                if (rows.Count < 2) return false;
                var vals = rows.Select(r => string.Concat(r.Elements(W + "tc").FirstOrDefault()?.Descendants(W + "t").Select(x => x.Value) ?? Array.Empty<string>()).Trim()).ToList();
                bool desc = want.Equals("desc", StringComparison.OrdinalIgnoreCase);
                for (int i = 1; i < vals.Count; i++)
                {
                    int cmp = string.Compare(vals[i - 1], vals[i], StringComparison.OrdinalIgnoreCase);
                    if (desc ? cmp < 0 : cmp > 0) return false;
                }
                return true;
            }),
            _ => false
        };
        return new CheckResult(c, ok, $"wordTableAdvanced {prop}='{want}': {(ok ? "matched" : "not matched")}");
    }

    static CheckResult CheckReference(ZipArchive zip, CheckDef c)
    {
        var prop = (c.Property ?? "endnote").Trim().ToLowerInvariant();
        var want = (c.Expected ?? c.Value ?? "").Trim();
        if (prop == "endnote")
        {
            var en = LoadPart(zip, "word/endnotes.xml");
            if (en == null) return new CheckResult(c, false, "No endnotes.xml found");
            var notes = en.Descendants(W + "endnote").Where(n => n.Attribute(W + "type") == null && int.TryParse(n.Attribute(W + "id")?.Value, out var id) && id > 0).ToList();
            bool ok = notes.Count > 0 && (string.IsNullOrEmpty(want) || notes.Any(n => string.Concat(n.Descendants(W + "t").Select(t => t.Value)).Contains(want, StringComparison.OrdinalIgnoreCase)));
            return new CheckResult(c, ok, $"Endnotes found: {notes.Count}");
        }
        var doc = LoadPart(zip, "word/document.xml");
        if (doc == null) return new CheckResult(c, false, "Missing word/document.xml");
        bool matched = prop switch
        {
            "caption" => doc.Descendants(W + "instrText").Any(t => t.Value.Contains("SEQ ", StringComparison.OrdinalIgnoreCase))
                         || doc.Descendants(W + "pStyle").Any(s => string.Equals(s.Attribute(W + "val")?.Value, "Caption", StringComparison.OrdinalIgnoreCase)),
            "citation" => doc.Descendants(W + "instrText").Any(t => t.Value.Contains("CITATION", StringComparison.OrdinalIgnoreCase))
                          || zip.Entries.Any(e => e.FullName.Contains("customXml/item", StringComparison.OrdinalIgnoreCase)),
            "bibliography" => doc.Descendants(W + "instrText").Any(t => t.Value.Contains("BIBLIOGRAPHY", StringComparison.OrdinalIgnoreCase))
                              || doc.Descendants(W + "docPartGallery").Any(g => (g.Attribute(W + "val")?.Value ?? "").Contains("Bibliographies", StringComparison.OrdinalIgnoreCase)),
            "coverpage" => doc.Descendants(W + "docPartGallery").Any(g => (g.Attribute(W + "val")?.Value ?? "").Contains("Cover Pages", StringComparison.OrdinalIgnoreCase)),
            _ => false
        };
        return new CheckResult(c, matched, $"wordReference {prop}: {(matched ? "found" : "not found")}");
    }

    static CheckResult CheckGraphic(ZipArchive zip, CheckDef c)
    {
        var doc = LoadPart(zip, "word/document.xml");
        if (doc == null) return new CheckResult(c, false, "Missing word/document.xml");
        var prop = (c.Property ?? "pictureCount").Trim().ToLowerInvariant();
        var want = (c.Expected ?? c.Value ?? "1").Trim().ToLowerInvariant();

        if (prop == "picturecount")
        {
            int count = doc.Descendants().Count(e => e.Name.LocalName == "pic");
            int min = int.TryParse(want, out var n) ? n : 1;
            return new CheckResult(c, count >= min, $"Pictures found: {count} (expected >= {min})");
        }
        if (prop == "textboxcount")
        {
            int count = doc.Descendants(W + "txbxContent").Count();
            int min = int.TryParse(want, out var n) ? n : 1;
            return new CheckResult(c, count >= min, $"Text boxes found: {count} (expected >= {min})");
        }
        if (prop == "shapecount")
        {
            int count = doc.Descendants().Count(e => e.Name.LocalName == "wsp");
            int min = int.TryParse(want, out var n) ? n : 1;
            return new CheckResult(c, count >= min, $"Shapes found: {count} (expected >= {min})");
        }
        if (prop == "smartartexists")
        {
            bool ok = doc.Descendants().Any(e => e.Name.LocalName == "relIds") || zip.Entries.Any(e => e.FullName.Contains("word/diagrams/data", StringComparison.OrdinalIgnoreCase));
            return new CheckResult(c, ok, ok ? "Word SmartArt detected" : "No SmartArt found");
        }
        if (prop == "wraptext")
        {
            var tag = want switch
            {
                "square" => "wrapSquare",
                "tight" => "wrapTight",
                "through" => "wrapThrough",
                "topandbottom" => "wrapTopAndBottom",
                "behind" or "infront" or "none" => "wrapNone",
                _ => want
            };
            bool ok = doc.Descendants().Any(e => e.Name.LocalName.Equals(tag, StringComparison.OrdinalIgnoreCase));
            return new CheckResult(c, ok, $"Wrap text '{want}' ({tag}): {(ok ? "matched" : "not matched")}");
        }
        return new CheckResult(c, false, $"Unknown wordGraphic property '{prop}'");
    }

    static CheckResult CheckComment(ZipArchive zip, CheckDef c)
    {
        var cdoc = LoadPart(zip, "word/comments.xml");
        var comments = cdoc?.Descendants(W + "comment").ToList() ?? new();
        var prop = (c.Property ?? "contains").Trim().ToLowerInvariant();
        var want = (c.Expected ?? c.Value ?? "").Trim();

        if (prop == "count")
        {
            int expected = int.TryParse(want, out var n) ? n : 1;
            return new CheckResult(c, comments.Count == expected, $"Word comments count: {comments.Count} (expected {expected})");
        }
        if (prop == "resolved")
        {
            var ext = LoadPart(zip, "word/commentsExtended.xml");
            bool ok = ext != null && ext.Descendants().Any(e => e.Name.LocalName == "commentEx" && e.Attribute(XName.Get("done", "http://schemas.microsoft.com/office/word/2012/wordml"))?.Value == "1");
            return new CheckResult(c, ok, ok ? "Resolved comment found" : "No resolved comment found");
        }
        bool matched = comments.Any(cm => string.Concat(cm.Descendants(W + "t").Select(t => t.Value)).Contains(want, StringComparison.OrdinalIgnoreCase));
        return new CheckResult(c, matched, $"Word comment containing '{want}': {(matched ? "found" : "not found")}");
    }
}
