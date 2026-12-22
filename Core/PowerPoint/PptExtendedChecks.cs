using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace ExamEngine;

/// <summary>
/// Full MO-310 PowerPoint Associate OOXML checkers covering all remaining Skills Measured:
/// pptSlideLayout, pptMasterTheme, pptSlideBackground, pptTextFormat, pptTable, pptChart,
/// pptShape, pptTransitionAdvanced, pptAnimationAdvanced, pptMedia, pptPresentationProperty.
/// </summary>
public static class PptExtendedChecks
{
    static readonly XNamespace P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";

    public static CheckResult? TryRun(ZipArchive zip, CheckDef c) => c.Type switch
    {
        "pptSlideLayout" => CheckSlideLayout(zip, c),
        "pptMasterTheme" => CheckMasterTheme(zip, c),
        "pptSlideBackground" => CheckSlideBackground(zip, c),
        "pptTextFormat" => CheckTextFormat(zip, c),
        "pptTable" => CheckTable(zip, c),
        "pptChart" => CheckChart(zip, c),
        "pptShape" => CheckShape(zip, c),
        "pptTransitionAdvanced" => CheckTransitionAdvanced(zip, c),
        "pptAnimationAdvanced" => CheckAnimationAdvanced(zip, c),
        "pptMedia" => CheckMedia(zip, c),
        "pptPresentationProperty" => CheckPresentationProperty(zip, c),
        _ => null
    };

    static XDocument? LoadPart(ZipArchive zip, string partName)
    {
        var e = zip.Entries.FirstOrDefault(x => x.FullName.Replace('\\', '/').Equals(partName, StringComparison.OrdinalIgnoreCase));
        if (e == null) return null;
        using var s = e.Open();
        return XDocument.Load(s);
    }

    static List<(int Num, XDocument Doc)> TargetSlides(ZipArchive zip, string? target)
    {
        var list = new List<(int, XDocument)>();
        if (int.TryParse(target?.Trim(), out var n) && n > 0)
        {
            var d = LoadPart(zip, $"ppt/slides/slide{n}.xml");
            if (d != null) list.Add((n, d));
            return list;
        }
        foreach (var e in zip.Entries.Where(x => x.FullName.Replace('\\', '/').StartsWith("ppt/slides/slide", StringComparison.OrdinalIgnoreCase) && x.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            var fn = Path.GetFileNameWithoutExtension(e.Name);
            if (fn.StartsWith("slide", StringComparison.OrdinalIgnoreCase) && int.TryParse(fn[5..], out var idx))
            {
                using var s = e.Open();
                list.Add((idx, XDocument.Load(s)));
            }
        }
        return list.OrderBy(x => x.Item1).ToList();
    }

    static CheckResult CheckSlideLayout(ZipArchive zip, CheckDef c)
    {
        int slideNum = int.TryParse(c.Target?.Trim(), out var n) ? n : 1;
        var want = (c.Expected ?? c.Value ?? "").Trim();
        var rels = LoadPart(zip, $"ppt/slides/_rels/slide{slideNum}.xml.rels");
        var layoutTarget = rels?.Descendants()
            .FirstOrDefault(e => e.Name.LocalName == "Relationship" && (e.Attribute("Type")?.Value ?? "").EndsWith("/slideLayout", StringComparison.OrdinalIgnoreCase))
            ?.Attribute("Target")?.Value ?? "";
        if (string.IsNullOrEmpty(layoutTarget))
            return new CheckResult(c, false, $"Slide {slideNum} has no slideLayout relationship");

        var normPath = layoutTarget.StartsWith("../") ? "ppt/" + layoutTarget[3..] : "ppt/slides/" + layoutTarget;
        var layoutDoc = LoadPart(zip, normPath);
        var layoutName = layoutDoc?.Descendants(P + "cSld").FirstOrDefault()?.Attribute("name")?.Value?.Trim() ?? "";
        bool ok = !string.IsNullOrEmpty(want) && layoutName.Contains(want, StringComparison.OrdinalIgnoreCase);
        return new CheckResult(c, ok, $"Slide {slideNum} layout='{layoutName}' (expected '{want}')");
    }

    static CheckResult CheckMasterTheme(ZipArchive zip, CheckDef c)
    {
        var prop = (c.Property ?? "themeName").Trim().ToLowerInvariant();
        var want = (c.Expected ?? c.Value ?? "").Trim();

        if (prop is "themename" or "majorfont" or "minorfont")
        {
            var theme = LoadPart(zip, "ppt/theme/theme1.xml");
            if (theme == null) return new CheckResult(c, false, "Missing ppt/theme/theme1.xml");
            if (prop == "themename")
            {
                var name = theme.Root?.Attribute("name")?.Value?.Trim() ?? "";
                bool ok = name.Contains(want, StringComparison.OrdinalIgnoreCase);
                return new CheckResult(c, ok, $"Theme name='{name}' (expected '{want}')");
            }
            var tag = prop == "majorfont" ? "majorFont" : "minorFont";
            var latin = theme.Descendants(A + tag).FirstOrDefault()?.Element(A + "latin")?.Attribute("typeface")?.Value ?? "";
            bool fOk = latin.Equals(want, StringComparison.OrdinalIgnoreCase);
            return new CheckResult(c, fOk, $"Theme {tag}='{latin}' (expected '{want}')");
        }
        if (prop is "slidenumber" or "footer" or "date")
        {
            var slides = TargetSlides(zip, c.Target);
            var phType = prop == "slidenumber" ? "sldNum" : prop == "footer" ? "ftr" : "dt";
            bool ok = slides.Any(s => s.Doc.Descendants(P + "ph").Any(ph => string.Equals(ph.Attribute("type")?.Value, phType, StringComparison.OrdinalIgnoreCase)));
            if (!ok)
            {
                var master = LoadPart(zip, "ppt/slideMasters/slideMaster1.xml");
                ok = master?.Descendants(P + "hf").Any(hf => hf.Attribute(phType == "sldNum" ? "sldNum" : phType)?.Value != "0") ?? false;
            }
            return new CheckResult(c, ok, $"Master/Slide {prop}: {(ok ? "present" : "not found")}");
        }
        return new CheckResult(c, false, $"Unknown pptMasterTheme property '{prop}'");
    }

    static CheckResult CheckSlideBackground(ZipArchive zip, CheckDef c)
    {
        var slides = TargetSlides(zip, c.Target);
        if (slides.Count == 0) return new CheckResult(c, false, "No target slide found");
        var prop = (c.Property ?? "solid").Trim().ToLowerInvariant();
        var want = (c.Expected ?? c.Value ?? "").Trim().TrimStart('#');

        bool ok = slides.Any(s =>
        {
            var bg = s.Doc.Descendants(P + "bg").FirstOrDefault();
            if (bg == null) return false;
            return prop switch
            {
                "solid" => bg.Descendants(A + "solidFill").Any(sf =>
                    string.IsNullOrEmpty(want) || sf.Descendants(A + "srgbClr").Any(cl => string.Equals(cl.Attribute("val")?.Value, want, StringComparison.OrdinalIgnoreCase))),
                "gradient" => bg.Descendants(A + "gradFill").Any(),
                "picture" => bg.Descendants(A + "blipFill").Any(),
                _ => bg.HasElements
            };
        });
        return new CheckResult(c, ok, $"Slide background '{prop}' '{want}': {(ok ? "matched" : "not matched")}");
    }

    static CheckResult CheckTextFormat(ZipArchive zip, CheckDef c)
    {
        var slides = TargetSlides(zip, c.Target);
        if (slides.Count == 0) return new CheckResult(c, false, "No target slide found");
        var prop = (c.Property ?? "bold").Trim().ToLowerInvariant();
        var want = (c.Expected ?? c.Value ?? "true").Trim();

        bool ok = slides.Any(s => prop switch
        {
            "bold" => s.Doc.Descendants(A + "rPr").Any(r => r.Attribute("b")?.Value == "1"),
            "italic" => s.Doc.Descendants(A + "rPr").Any(r => r.Attribute("i")?.Value == "1"),
            "fontsize" => double.TryParse(want, NumberStyles.Any, CultureInfo.InvariantCulture, out var pt)
                && s.Doc.Descendants(A + "rPr").Any(r => double.TryParse(r.Attribute("sz")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var hun) && Math.Abs(hun / 100.0 - pt) < 0.5),
            "fontname" => s.Doc.Descendants(A + "latin").Any(l => string.Equals(l.Attribute("typeface")?.Value, want, StringComparison.OrdinalIgnoreCase)),
            "fontcolor" => s.Doc.Descendants(A + "rPr").Descendants(A + "srgbClr").Any(cl => string.Equals(cl.Attribute("val")?.Value, want.TrimStart('#'), StringComparison.OrdinalIgnoreCase)),
            "columns" => s.Doc.Descendants(A + "bodyPr").Any(bp => string.Equals(bp.Attribute("numCol")?.Value, want, StringComparison.OrdinalIgnoreCase)),
            "bullet" => s.Doc.Descendants(A + "buChar").Any() || s.Doc.Descendants(A + "buBlip").Any(),
            "numbered" => s.Doc.Descendants(A + "buAutoNum").Any(),
            "hyperlink" => s.Doc.Descendants(A + "hlinkClick").Any(),
            _ => false
        });
        return new CheckResult(c, ok, $"pptTextFormat {prop}='{want}' on slide '{c.Target ?? "*"}': {(ok ? "matched" : "not matched")}");
    }

    static CheckResult CheckTable(ZipArchive zip, CheckDef c)
    {
        var slides = TargetSlides(zip, c.Target);
        var tables = slides.SelectMany(s => s.Doc.Descendants(A + "tbl")).ToList();
        var prop = (c.Property ?? "exists").Trim().ToLowerInvariant();
        var want = (c.Expected ?? c.Value ?? "1").Trim();

        if (tables.Count == 0) return new CheckResult(c, false, "No PowerPoint table found");
        bool ok = prop switch
        {
            "exists" => tables.Count >= 1,
            "minrows" => int.TryParse(want, out var r) && tables.Any(t => t.Elements(A + "tr").Count() >= r),
            "mincols" => int.TryParse(want, out var col) && tables.Any(t => t.Elements(A + "tr").Any(tr => tr.Elements(A + "tc").Count() >= col)),
            "celltext" => tables.Any(t => string.Concat(t.Descendants(A + "t").Select(x => x.Value)).Contains(want, StringComparison.OrdinalIgnoreCase)),
            "headerrow" => tables.Any(t => t.Element(A + "tblPr")?.Attribute("firstRow")?.Value == "1"),
            "bandedrows" => tables.Any(t => t.Element(A + "tblPr")?.Attribute("bandRow")?.Value == "1"),
            "style" => tables.Any(t => (t.Element(A + "tblPr")?.Element(A + "tableStyleId")?.Value ?? "").Contains(want, StringComparison.OrdinalIgnoreCase)),
            _ => false
        };
        return new CheckResult(c, ok, $"pptTable {prop}='{want}': {(ok ? "matched" : "not matched")}");
    }

    static CheckResult CheckChart(ZipArchive zip, CheckDef c)
    {
        var charts = zip.Entries
            .Where(e => e.FullName.Replace('\\', '/').StartsWith("ppt/charts/chart", StringComparison.OrdinalIgnoreCase) && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (charts.Count == 0) return new CheckResult(c, false, "No embedded chart found in presentation");
        var prop = (c.Property ?? "exists").Trim().ToLowerInvariant();
        var want = (c.Expected ?? c.Value ?? "").Trim().ToLowerInvariant();
        if (prop == "exists") return new CheckResult(c, true, $"Found {charts.Count} chart(s)");

        foreach (var ch in charts)
        {
            using var s = ch.Open();
            var doc = XDocument.Load(s);
            var names = doc.Descendants().Select(e => e.Name.LocalName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            bool ok = prop switch
            {
                "type" => names.Any(n => n.EndsWith("Chart", StringComparison.OrdinalIgnoreCase) && n.Contains(want, StringComparison.OrdinalIgnoreCase)),
                "title" => names.Contains("title") && (string.IsNullOrEmpty(want) || string.Concat(doc.Descendants().Where(e => e.Name.LocalName == "t").Select(t => t.Value)).Contains(want, StringComparison.OrdinalIgnoreCase)),
                "legend" => names.Contains("legend"),
                "datalabels" => names.Contains("dLbls"),
                "chartstyle" => string.Equals(doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "style")?.Attribute("val")?.Value, want, StringComparison.OrdinalIgnoreCase),
                _ => false
            };
            if (ok) return new CheckResult(c, true, $"pptChart {prop}='{want}' matched");
        }
        return new CheckResult(c, false, $"pptChart {prop}='{want}' not matched");
    }

    static CheckResult CheckShape(ZipArchive zip, CheckDef c)
    {
        var slides = TargetSlides(zip, c.Target);
        if (slides.Count == 0) return new CheckResult(c, false, "No target slide found");
        var prop = (c.Property ?? "shapeCount").Trim().ToLowerInvariant();
        var want = (c.Expected ?? c.Value ?? "1").Trim();

        if (prop == "smartarttext")
        {
            var diags = zip.Entries.Where(e => e.FullName.Replace('\\', '/').StartsWith("ppt/diagrams/data", StringComparison.OrdinalIgnoreCase));
            foreach (var d in diags)
            {
                using var s = d.Open();
                var doc = XDocument.Load(s);
                var txt = string.Join(" ", doc.Descendants(A + "t").Select(t => t.Value));
                if (txt.Contains(want, StringComparison.OrdinalIgnoreCase))
                    return new CheckResult(c, true, $"SmartArt contains '{want}'");
            }
            return new CheckResult(c, false, $"SmartArt missing text '{want}'");
        }

        bool ok = slides.Any(s => prop switch
        {
            "shapecount" => int.TryParse(want, out var sc) && s.Doc.Descendants(P + "sp").Count() >= sc,
            "shapetype" => s.Doc.Descendants(A + "prstGeom").Any(g => string.Equals(g.Attribute("prst")?.Value, want, StringComparison.OrdinalIgnoreCase)),
            "picturecount" => int.TryParse(want, out var pc) && s.Doc.Descendants(P + "pic").Count() >= pc,
            "grouped" => s.Doc.Descendants(P + "grpSp").Count() > 1, // root spTree has 0 grpSp, nested group adds grpSp
            "rotation" => s.Doc.Descendants(A + "xfrm").Any(x => x.Attribute("rot") != null),
            "crop" => s.Doc.Descendants(A + "srcRect").Any(r => r.HasAttributes),
            "model3d" => s.Doc.Descendants().Any(e => e.Name.LocalName.Equals("model3d", StringComparison.OrdinalIgnoreCase)),
            _ => false
        });
        return new CheckResult(c, ok, $"pptShape {prop}='{want}': {(ok ? "matched" : "not matched")}");
    }

    static CheckResult CheckTransitionAdvanced(ZipArchive zip, CheckDef c)
    {
        var prop = (c.Property ?? "duration").Trim().ToLowerInvariant();
        var want = (c.Expected ?? c.Value ?? "").Trim();

        if (prop == "applytoall")
        {
            var allSlides = TargetSlides(zip, null);
            bool ok = allSlides.Count > 0 && allSlides.All(s => s.Doc.Descendants().Any(e => e.Name.LocalName == "transition"));
            return new CheckResult(c, ok, ok ? $"All {allSlides.Count} slides have transitions" : "Not all slides have transitions");
        }

        var slides = TargetSlides(zip, c.Target);
        bool matched = slides.Any(s =>
        {
            var tr = s.Doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "transition");
            if (tr == null) return false;
            return prop switch
            {
                "duration" => double.TryParse(want, NumberStyles.Any, CultureInfo.InvariantCulture, out var sec) &&
                    double.TryParse(tr.Attributes().FirstOrDefault(a => a.Name.LocalName == "dur")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var ms) &&
                    Math.Abs(ms / 1000.0 - sec) < 0.15,
                "direction" => tr.Elements().Any(k => string.Equals(k.Attribute("dir")?.Value, want, StringComparison.OrdinalIgnoreCase)),
                "advanceafter" => double.TryParse(want, NumberStyles.Any, CultureInfo.InvariantCulture, out var aSec) &&
                    double.TryParse(tr.Attribute("advTm")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var aMs) &&
                    Math.Abs(aMs / 1000.0 - aSec) < 0.25,
                "advanceonclick" => string.Equals(tr.Attribute("advClick")?.Value ?? "1", want.Equals("false", StringComparison.OrdinalIgnoreCase) ? "0" : "1", StringComparison.OrdinalIgnoreCase),
                "sound" => tr.Descendants().Any(e => e.Name.LocalName == "sndAc"),
                _ => false
            };
        });
        return new CheckResult(c, matched, $"pptTransitionAdvanced {prop}='{want}': {(matched ? "matched" : "not matched")}");
    }

    static CheckResult CheckAnimationAdvanced(ZipArchive zip, CheckDef c)
    {
        var slides = TargetSlides(zip, c.Target);
        var prop = (c.Property ?? "effectType").Trim().ToLowerInvariant();
        var want = (c.Expected ?? c.Value ?? "").Trim().ToLowerInvariant();

        bool ok = slides.Any(s =>
        {
            var cTns = s.Doc.Descendants().Where(e => e.Name.LocalName == "cTn").ToList();
            if (cTns.Count == 0) return false;
            return prop switch
            {
                "effecttype" => cTns.Any(n =>
                {
                    var cls = (n.Attribute("presetClass")?.Value ?? "").ToLowerInvariant();
                    return want switch
                    {
                        "entrance" or "entr" => cls == "entr",
                        "emphasis" or "emph" => cls == "emph",
                        "exit" => cls == "exit",
                        "path" or "motionpath" => cls == "path",
                        _ => cls == want
                    };
                }),
                "trigger" => cTns.Any(n =>
                {
                    var nt = (n.Attribute("nodeType")?.Value ?? "").ToLowerInvariant();
                    return want switch
                    {
                        "onclick" or "clickeffect" => nt == "clickeffect",
                        "withprevious" or "witheffect" => nt == "witheffect",
                        "afterprevious" or "aftereffect" => nt == "aftereffect",
                        _ => nt == want
                    };
                }),
                "count" => int.TryParse(want, out var cnt) && cTns.Count(n => n.Attribute("presetClass") != null) >= cnt,
                "delay" => double.TryParse(want, NumberStyles.Any, CultureInfo.InvariantCulture, out var sec) &&
                    s.Doc.Descendants().Where(e => e.Name.LocalName == "cond" && e.Attribute("delay") != null)
                        .Any(co => double.TryParse(co.Attribute("delay")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var ms) && Math.Abs(ms / 1000.0 - sec) < 0.25),
                _ => false
            };
        });
        return new CheckResult(c, ok, $"pptAnimationAdvanced {prop}='{want}': {(ok ? "matched" : "not matched")}");
    }

    static CheckResult CheckMedia(ZipArchive zip, CheckDef c)
    {
        var slides = TargetSlides(zip, c.Target);
        var prop = (c.Property ?? "exists").Trim().ToLowerInvariant();

        bool ok = slides.Any(s => prop switch
        {
            "exists" => s.Doc.Descendants().Any(e => e.Name.LocalName is "videoFile" or "audioFile" or "media"),
            "autoplay" => s.Doc.Descendants().Any(e => e.Name.LocalName == "cTn" && string.Equals(e.Attribute("nodeType")?.Value, "withEffect", StringComparison.OrdinalIgnoreCase))
                          && s.Doc.Descendants().Any(e => e.Name.LocalName is "videoFile" or "audioFile" or "media"),
            "loop" => s.Doc.Descendants().Any(e => e.Name.LocalName == "cTn" && string.Equals(e.Attribute("repeatCount")?.Value, "indefinite", StringComparison.OrdinalIgnoreCase)),
            "hidewhilenotplaying" => s.Doc.Descendants().Any(e => e.Name.LocalName == "cMediaNode" && e.Attribute("showWhenStopped")?.Value == "0"),
            "trimmed" => s.Doc.Descendants().Any(e => e.Name.LocalName == "trim" && (e.Attribute("st") != null || e.Attribute("end") != null)),
            _ => false
        });
        return new CheckResult(c, ok, $"pptMedia {prop}: {(ok ? "matched" : "not matched")}");
    }

    static CheckResult CheckPresentationProperty(ZipArchive zip, CheckDef c)
    {
        var prop = (c.Property ?? "title").Trim().ToLowerInvariant();
        var want = (c.Expected ?? c.Value ?? "").Trim();

        if (prop == "customshow")
        {
            var pres = LoadPart(zip, "ppt/presentation.xml");
            var shows = pres?.Descendants(P + "custShow").Select(s => s.Attribute("name")?.Value ?? "").ToList() ?? new();
            bool ok = string.IsNullOrEmpty(want) ? shows.Count > 0 : shows.Any(n => n.Equals(want, StringComparison.OrdinalIgnoreCase));
            return new CheckResult(c, ok, $"Custom shows [{string.Join(", ", shows)}] (expected '{want}')");
        }
        if (prop == "comments")
        {
            var cmEntries = zip.Entries.Where(e => e.FullName.Replace('\\', '/').StartsWith("ppt/comments/comment", StringComparison.OrdinalIgnoreCase)).ToList();
            if (cmEntries.Count == 0) return new CheckResult(c, false, "No presentation comments found");
            if (string.IsNullOrEmpty(want)) return new CheckResult(c, true, $"Found {cmEntries.Count} comment file(s)");
            foreach (var ce in cmEntries)
            {
                using var s = ce.Open();
                if (XDocument.Load(s).ToString().Contains(want, StringComparison.OrdinalIgnoreCase))
                    return new CheckResult(c, true, $"Presentation comment contains '{want}'");
            }
            return new CheckResult(c, false, $"Presentation comments missing '{want}'");
        }

        var core = LoadPart(zip, "docProps/core.xml");
        if (core == null) return new CheckResult(c, false, "Missing docProps/core.xml");
        var val = core.Descendants().FirstOrDefault(e => e.Name.LocalName.Equals(prop, StringComparison.OrdinalIgnoreCase))?.Value?.Trim() ?? "";
        bool matched = val.Contains(want, StringComparison.OrdinalIgnoreCase);
        return new CheckResult(c, matched, $"Presentation property '{prop}'='{val}' (expected '{want}')");
    }
}
