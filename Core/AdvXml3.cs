using System.Text;
using System.Xml.Linq;

namespace ExamEngine;

internal static partial class Adv
{
    // =====================================================================
    //  pivotProperty
    // =====================================================================
    static readonly Dictionary<int, string> BuiltInNumFmt = new()
    {
        [0] = "General", [1] = "0", [2] = "0.00", [3] = "#,##0", [4] = "#,##0.00", [9] = "0%", [10] = "0.00%"
    };

    static string? NumFmtCode(Pkg pkg, int id)
    {
        if (BuiltInNumFmt.TryGetValue(id, out var b)) return b;
        return pkg.Xml("xl/styles.xml")?.Desc("numFmt").FirstOrDefault(n => (int)Dbl(n.A("numFmtId"), -1) == id)?.A("formatCode");
    }

    public static CheckResult PivotProperty(Pkg pkg, CheckDef c)
    {
        var p = Prop(c);
        var sh = pkg.Sheet(c.Sheet);

        // các thuộc tính không gắn với một sheet cụ thể
        if (p == "slicercount")
        {
            int n = pkg.PartNames.Count(x => x.StartsWith("xl/slicers/slicer", StringComparison.OrdinalIgnoreCase));
            return R(c, string.IsNullOrWhiteSpace(c.Value) ? n > 0 : NumNear(n, c.Value, 0), $"Slicers: {n}");
        }
        if (p == "slicer")
        {
            var caps = pkg.PartNames.Where(x => x.StartsWith("xl/slicers/slicer", StringComparison.OrdinalIgnoreCase))
                .SelectMany(x => pkg.Xml(x)?.Desc("slicer") ?? Enumerable.Empty<XElement>())
                .Select(s => (s.A("caption") ?? "") + " " + (s.A("name") ?? "") + " " + (s.A("cache") ?? "")).ToList();
            return R(c, caps.Any(s => Contains(s, c.Value)), "Slicers: " + string.Join(" | ", caps.Select(s => s.Trim())));
        }
        if (p == "timeline")
        {
            var caps = pkg.PartNames.Where(x => x.StartsWith("xl/timelines/timeline", StringComparison.OrdinalIgnoreCase))
                .SelectMany(x => pkg.Xml(x)?.Desc("timeline") ?? Enumerable.Empty<XElement>())
                .Select(t => (t.A("caption") ?? "") + " " + (t.A("name") ?? "")).ToList();
            return R(c, caps.Any(s => Contains(s, c.Value)), "Timelines: " + string.Join(" | ", caps.Select(s => s.Trim())));
        }
        if (p == "timelinecount")
        {
            int n = pkg.PartNames.Count(x => x.StartsWith("xl/timelines/timeline", StringComparison.OrdinalIgnoreCase));
            return R(c, string.IsNullOrWhiteSpace(c.Value) ? n > 0 : NumNear(n, c.Value, 0), $"Timelines: {n}");
        }

        var sheets = sh != null ? new List<SheetInfo> { sh } : pkg.Sheets;
        var pivots = new List<(XElement def, XDocument? cache, string path)>();
        foreach (var s in sheets)
            foreach (var pp in pkg.Related(s.Path, "/pivotTable"))
            {
                var d = pkg.Xml(pp);
                if (d?.Root == null) continue;
                var cp = pkg.Related(pp, "/pivotCacheDefinition").FirstOrDefault();
                pivots.Add((d.Root, cp == null ? null : pkg.Xml(cp), pp));
            }

        if (!string.IsNullOrWhiteSpace(c.Target))
            pivots = pivots.Where(x => Same(x.def.A("name"), c.Target)).ToList();

        if (p == "count")
        {
            bool ok0 = string.IsNullOrWhiteSpace(c.Value) ? pivots.Count > 0 : NumNear(pivots.Count, c.Value, 0);
            return R(c, ok0, $"PivotTables: {pivots.Count}");
        }
        if (pivots.Count == 0) return R(c, false, "No PivotTable found");

        string last = "";
        foreach (var (def, cache, _) in pivots)
        {
            var (ok, msg) = PivotTest(pkg, def, cache, c, p);
            if (ok) return R(c, true, msg);
            last = msg;
        }
        return R(c, false, last);
    }

    static (bool ok, string msg) PivotTest(Pkg pkg, XElement def, XDocument? cache, CheckDef c, string p)
    {
        var fields = cache?.Desc("cacheField").ToList() ?? new List<XElement>();
        string FName(int i) => i >= 0 && i < fields.Count ? fields[i].A("name") ?? "" : "";
        IEnumerable<string> IdxNames(string container, string item, string attr) =>
            def.Kids(container).SelectMany(x => x.Kids(item)).Select(f => FName((int)Dbl(f.A(attr), -1))).Where(n => n.Length > 0);

        switch (p)
        {
            case "name": return (Same(def.A("name"), c.Value), $"PivotTable name: {def.A("name")}");
            case "rowfield": { var n = IdxNames("rowFields", "field", "x").ToList(); return (n.Any(x => Same(x, c.Value)), "row fields: " + string.Join(", ", n)); }
            case "columnfield": { var n = IdxNames("colFields", "field", "x").ToList(); return (n.Any(x => Same(x, c.Value)), "column fields: " + string.Join(", ", n)); }
            case "filterfield": { var n = IdxNames("pageFields", "pageField", "fld").ToList(); return (n.Any(x => Same(x, c.Value)), "filter fields: " + string.Join(", ", n)); }
            case "valuefield":
            {
                var dfs = def.Kids("dataFields").SelectMany(x => x.Kids("dataField")).ToList();
                var names = dfs.Select(d => (d.A("name") ?? "") + " [" + FName((int)Dbl(d.A("fld"), -1)) + "]").ToList();
                return (names.Any(n => Contains(n, c.Value)), "value fields: " + string.Join(", ", names));
            }
            case "summary":
            {
                // Value: "Sales=average"  hoặc chỉ "average" (bất kỳ value field nào)
                var parts = (c.Value ?? "").Split('=');
                var fn = parts.Last().Trim();
                var field = parts.Length > 1 ? parts[0].Trim() : null;
                var dfs = def.Kids("dataFields").SelectMany(x => x.Kids("dataField")).ToList();
                var got = dfs.Select(d => (FName((int)Dbl(d.A("fld"), -1)), d.A("subtotal") ?? "sum")).ToList();
                bool ok = got.Any(g => (field == null || Same(g.Item1, field)) && Same(g.Item2, fn));
                return (ok, "value field settings: " + string.Join(", ", got.Select(g => $"{g.Item1}={g.Item2}")));
            }
            case "showdataas":
            {
                var v = def.Kids("dataFields").SelectMany(x => x.Kids("dataField")).Select(d => d.A("showDataAs") ?? "normal").ToList();
                return (v.Any(x => Same(x, c.Value)), "show values as: " + string.Join(", ", v));
            }
            case "valueformat":
            {
                var codes = def.Kids("dataFields").SelectMany(x => x.Kids("dataField"))
                    .Select(d => NumFmtCode(pkg, (int)Dbl(d.A("numFmtId"), 0)) ?? "General").ToList();
                return (codes.Any(x => Same(x, c.Value)), "value number format: " + string.Join(", ", codes));
            }
            case "location":
            {
                var rf = def.First("location")?.A("ref") ?? "";
                var first = rf.Split(':')[0];
                return (NormRef(first) == NormRef(c.Value) || NormRef(rf) == NormRef(c.Value), $"PivotTable location: {rf}");
            }
            case "style": { var s = def.First("pivotTableStyleInfo")?.A("name"); return (Same(s, c.Value), $"PivotTable style: {s ?? "(none)"}"); }
            case "calculatedfield":
            {
                var calc = fields.Where(f => f.A("formula") != null).Select(f => f.A("name") ?? "").ToList();
                bool ok = string.IsNullOrWhiteSpace(c.Value) ? calc.Count > 0 : calc.Any(n => Same(n, c.Value));
                return (ok, "calculated fields: " + (calc.Count == 0 ? "(none)" : string.Join(", ", calc)));
            }
            case "grouped":
            {
                var f = fields.FirstOrDefault(x => Same(x.A("name"), c.Value));
                var v = f?.Kids("fieldGroup").Any() == true;
                return (v, $"{c.Value} grouped: {v}");
            }
            case "groupby":
            {
                var g = fields.SelectMany(f => f.Desc("rangePr")).Select(r => r.A("groupBy") ?? "").Where(x => x.Length > 0).ToList();
                return (g.Any(x => Same(x, c.Value)), "group by: " + (g.Count == 0 ? "(none)" : string.Join(", ", g)));
            }
            case "source":
            {
                var ws = cache?.First("worksheetSource");
                var txt = (ws?.A("name") ?? "") + " " + (ws?.A("sheet") ?? "") + " " + (ws?.A("ref") ?? "");
                return (Contains(txt, c.Value), $"source: {txt.Trim()}");
            }
            case "layout":
            {
                bool compact = B(def.A("compact"), true), outline = B(def.A("outline"), false);
                var l = compact ? "compact" : outline ? "outline" : "tabular";
                return (Same(l, c.Value), $"report layout: {l}");
            }
            case "rowgrandtotals": { var v = B(def.A("rowGrandTotals"), true); return (Bool(v, c), $"grand totals for rows: {v}"); }
            case "columngrandtotals": { var v = B(def.A("colGrandTotals"), true); return (Bool(v, c), $"grand totals for columns: {v}"); }
            default: return (false, $"Unknown pivotProperty '{c.Property}'");
        }
    }

    // =====================================================================
    //  sparkline
    // =====================================================================
    public static CheckResult SparklineCheck(Pkg pkg, CheckDef c)
    {
        var sd = pkg.SheetDoc(c.Sheet);
        if (sd == null) return R(c, false, $"Worksheet '{c.Sheet}' not found");
        var groups = sd.Desc("sparklineGroup").ToList();
        var items = groups.SelectMany(g => g.Desc("sparkline").Select(s => (g, s))).ToList();
        var p = Prop(c);
        if (p == "" ) p = "count";
        switch (p)
        {
            case "count":
            {
                bool ok = string.IsNullOrWhiteSpace(c.Value) ? items.Count > 0 : NumNear(items.Count, c.Value, 0);
                return R(c, ok, $"{c.Sheet}: {items.Count} sparkline(s)");
            }
            case "type":
            {
                var want = (c.Value ?? "").Trim().ToLowerInvariant() switch { "winloss" => "stacked", "win/loss" => "stacked", var x => x };
                var t = groups.Select(g => g.A("type") ?? "line").ToList();
                return R(c, t.Any(x => Same(x, want)), "sparkline types: " + string.Join(", ", t));
            }
            case "location":
            {
                var locs = items.Select(i => i.s.First("sqref")?.Value ?? "").ToList();
                return R(c, locs.Any(l => RefHas(l, c.Value)), "sparkline locations: " + string.Join(", ", locs));
            }
            case "datarange":
            {
                var data = items.Select(i => i.s.First("f")?.Value ?? "").ToList();
                return R(c, data.Any(d => NormRef(d).Contains(NormRef(c.Value))), "sparkline data: " + string.Join(", ", data.Take(5)));
            }
            case "markers": case "high": case "low": case "first": case "last": case "negative":
            {
                var attr = p == "markers" ? "markers" : p == "high" ? "high" : p == "low" ? "low" : p == "first" ? "first" : p == "last" ? "last" : "negative";
                bool v = groups.Any(g => B(g.A(attr), false));
                return R(c, Bool(v, c), $"sparkline {p}: {v}");
            }
            default:
                return R(c, false, $"Unknown sparkline property '{c.Property}'");
        }
    }

    // =====================================================================
    //  conditionalFormat (mở rộng bằng Property)
    // =====================================================================
    static XElement? Dxf(Pkg pkg, string? id) =>
        pkg.Xml("xl/styles.xml")?.First("dxfs")?.Kids("dxf").ElementAtOrDefault((int)Dbl(id, -1));

    static string? RgbOf(XElement? e)
    {
        var rgb = e?.A("rgb");
        return rgb is { Length: 8 } ? rgb.Substring(2) : rgb;
    }

    public static CheckResult ConditionalFormatEx(Pkg pkg, CheckDef c)
    {
        var sd = pkg.SheetDoc(c.Sheet);
        if (sd == null) return R(c, false, $"Worksheet '{c.Sheet}' not found");
        var p = Prop(c);
        var blocks = sd.Desc("conditionalFormatting").Where(b => RefHas(b.A("sqref"), c.Range)).ToList();
        var rules = blocks.SelectMany(b => b.Kids("cfRule")).ToList();

        switch (p)
        {
            case "":
            case "exists": { var v = rules.Count > 0; return R(c, Bool(v, c), $"{c.Sheet}: {rules.Count} conditional formatting rule(s)"); }
            case "rulecount": return R(c, NumNear(rules.Count, c.Value, 0), $"{c.Sheet}: {rules.Count} rule(s)");
            case "type": { var t = rules.Select(r => r.A("type") ?? "").ToList(); return R(c, t.Any(x => Same(x, c.Value)), "rule types: " + string.Join(", ", t)); }
            case "operator": { var t = rules.Select(r => r.A("operator") ?? "").ToList(); return R(c, t.Any(x => Same(x, c.Value)), "operators: " + string.Join(", ", t)); }
            case "formula":
            {
                var f = rules.SelectMany(r => r.Kids("formula").Select(x => x.Value)).ToList();
                return R(c, f.Any(x => NormFormula(x).Contains(NormFormula(c.Value))), "rule formulas: " + string.Join(" | ", f));
            }
            case "rank": { var t = rules.Select(r => r.A("rank") ?? "").ToList(); return R(c, t.Any(x => Same(x, c.Value)), "top/bottom rank: " + string.Join(", ", t)); }
            case "bottom": { var v = rules.Any(r => r.A("type") == "top10" && B(r.A("bottom"), false)); return R(c, Bool(v, c), $"bottom rule: {v}"); }
            case "percent": { var v = rules.Any(r => r.A("type") == "top10" && B(r.A("percent"), false)); return R(c, Bool(v, c), $"percent rule: {v}"); }
            case "text": { var t = rules.Select(r => r.A("text") ?? "").ToList(); return R(c, t.Any(x => Same(x, c.Value)), "text rules: " + string.Join(", ", t)); }
            case "iconset": { var t = rules.SelectMany(r => r.Kids("iconSet").Select(i => i.A("iconSet") ?? "3TrafficLights1")).ToList(); return R(c, t.Any(x => Same(x, c.Value)), "icon sets: " + string.Join(", ", t)); }
            case "databar": { var v = rules.Any(r => r.Kids("dataBar").Any()); return R(c, Bool(v, c), $"data bars: {v}"); }
            case "colorscale":
            {
                var n = rules.SelectMany(r => r.Kids("colorScale")).Select(cs => cs.Kids("cfvo").Count()).ToList();
                bool ok = string.IsNullOrWhiteSpace(c.Value) || c.Value.Equals("true", StringComparison.OrdinalIgnoreCase) ? n.Count > 0
                        : c.Value.Equals("false", StringComparison.OrdinalIgnoreCase) ? n.Count == 0 : n.Any(x => NumNear(x, c.Value, 0));
                return R(c, ok, "color scales: " + (n.Count == 0 ? "(none)" : string.Join(", ", n.Select(x => x + " colors"))));
            }
            case "duplicate": { var v = rules.Any(r => r.A("type") == "duplicateValues"); return R(c, Bool(v, c), $"duplicate values rule: {v}"); }
            case "unique": { var v = rules.Any(r => r.A("type") == "uniqueValues"); return R(c, Bool(v, c), $"unique values rule: {v}"); }
            case "aboveaverage": { var v = rules.Any(r => r.A("type") == "aboveAverage" && B(r.A("aboveAverage"), true)); return R(c, Bool(v, c), $"above average rule: {v}"); }
            case "stopiftrue": { var v = rules.Any(r => B(r.A("stopIfTrue"), false)); return R(c, Bool(v, c), $"stop if true: {v}"); }
            case "dxffill":
            {
                var fills = rules.Select(r => RgbOf(Dxf(pkg, r.A("dxfId"))?.First("fill")?.First("bgColor") ?? Dxf(pkg, r.A("dxfId"))?.First("fill")?.First("fgColor")) ?? "").ToList();
                return R(c, fills.Any(x => Same(x, (c.Value ?? "").TrimStart('#'))), "highlight fill colors: " + string.Join(", ", fills));
            }
            case "dxffontcolor":
            {
                var cols = rules.Select(r => RgbOf(Dxf(pkg, r.A("dxfId"))?.First("font")?.First("color")) ?? "").ToList();
                return R(c, cols.Any(x => Same(x, (c.Value ?? "").TrimStart('#'))), "highlight font colors: " + string.Join(", ", cols));
            }
            case "dxfbold":
            {
                var v = rules.Any(r => Dxf(pkg, r.A("dxfId"))?.First("font")?.First("b") != null);
                return R(c, Bool(v, c), $"rule makes text bold: {v}");
            }
            default:
                return R(c, false, $"Unknown conditionalFormat property '{c.Property}'");
        }
    }

    // =====================================================================
    //  dataValidation (mở rộng bằng Property)
    // =====================================================================
    public static CheckResult DataValidationEx(Pkg pkg, CheckDef c)
    {
        var sd = pkg.SheetDoc(c.Sheet);
        if (sd == null) return R(c, false, $"Worksheet '{c.Sheet}' not found");
        var p = Prop(c);
        string Sq(XElement d) => d.A("sqref") ?? d.First("sqref")?.Value ?? "";
        var dvs = sd.Desc("dataValidation").Where(d => RefHas(Sq(d), c.Range)).ToList();
        if (p == "count") return R(c, NumNear(dvs.Count, c.Value, 0), $"{c.Sheet}: {dvs.Count} validation rule(s)");
        if (dvs.Count == 0) return R(c, false, $"No data validation on {c.Range ?? c.Sheet}");

        bool Any(Func<XElement, bool> f) => dvs.Any(f);
        string Join(Func<XElement, string> sel) => string.Join(" | ", dvs.Select(sel));
        switch (p)
        {
            case "type": return R(c, Any(d => Same(d.A("type"), c.Value)), "type: " + Join(d => d.A("type") ?? "any"));
            case "operator": return R(c, Any(d => Same(d.A("operator") ?? "between", c.Value)), "operator: " + Join(d => d.A("operator") ?? "between"));
            case "formula1": return R(c, Any(d => NormFormula(d.First("formula1")?.Value).Contains(NormFormula(c.Value))), "formula1: " + Join(d => d.First("formula1")?.Value ?? ""));
            case "formula2": return R(c, Any(d => NormFormula(d.First("formula2")?.Value).Contains(NormFormula(c.Value))), "formula2: " + Join(d => d.First("formula2")?.Value ?? ""));
            case "allowblank": return R(c, Any(d => Bool(B(d.A("allowBlank"), false), c)), "ignore blank: " + Join(d => B(d.A("allowBlank"), false).ToString()));
            case "incelldropdown": return R(c, Any(d => Bool(!B(d.A("showDropDown"), false), c)), "in-cell dropdown: " + Join(d => (!B(d.A("showDropDown"), false)).ToString()));
            case "showinputmessage": return R(c, Any(d => Bool(B(d.A("showInputMessage"), false), c)), "show input message: " + Join(d => B(d.A("showInputMessage"), false).ToString()));
            case "inputtitle": return R(c, Any(d => TextMatch(d.A("promptTitle"), c.Value)), "input title: " + Join(d => d.A("promptTitle") ?? ""));
            case "inputmessage": return R(c, Any(d => TextMatch(d.A("prompt"), c.Value)), "input message: " + Join(d => d.A("prompt") ?? ""));
            case "showerrormessage": return R(c, Any(d => Bool(B(d.A("showErrorMessage"), false), c)), "show error alert: " + Join(d => B(d.A("showErrorMessage"), false).ToString()));
            case "errorstyle": return R(c, Any(d => Same(d.A("errorStyle") ?? "stop", c.Value)), "error style: " + Join(d => d.A("errorStyle") ?? "stop"));
            case "errortitle": return R(c, Any(d => TextMatch(d.A("errorTitle"), c.Value)), "error title: " + Join(d => d.A("errorTitle") ?? ""));
            case "errormessage": return R(c, Any(d => TextMatch(d.A("error"), c.Value)), "error message: " + Join(d => d.A("error") ?? ""));
            default: return R(c, false, $"Unknown dataValidation property '{c.Property}'");
        }
    }

    // =====================================================================
    //  externalData / packagePart / macroExists / file
    // =====================================================================
    public static CheckResult ExternalData(Pkg pkg, CheckDef c)
    {
        var p = Prop(c);
        var conns = pkg.Xml("xl/connections.xml")?.Desc("connection").ToList() ?? new List<XElement>();
        var names = conns.Select(x => x.A("name") ?? "").ToList();
        switch (p)
        {
            case "query":
            {
                bool ok = names.Any(n => Contains(n, "Query - " + c.Value) || Same(n, c.Value));
                return R(c, ok, "connections: " + (names.Count == 0 ? "(none)" : string.Join(", ", names)));
            }
            case "connection": return R(c, names.Any(n => Contains(n, c.Value)), "connections: " + (names.Count == 0 ? "(none)" : string.Join(", ", names)));
            case "connectioncount": return R(c, NumNear(names.Count, c.Value, 0), $"connections: {names.Count}");
            case "datamodel":
            {
                bool v = pkg.PartNames.Any(n => n.StartsWith("xl/model/", StringComparison.OrdinalIgnoreCase)) || names.Any(n => Same(n, "ThisWorkbookDataModel"));
                return R(c, Bool(v, c), $"data model: {v}");
            }
            case "querytable":
            {
                int n = pkg.PartNames.Count(x => x.StartsWith("xl/queryTables/", StringComparison.OrdinalIgnoreCase) && x.EndsWith(".xml", StringComparison.OrdinalIgnoreCase));
                return R(c, string.IsNullOrWhiteSpace(c.Value) ? n > 0 : NumNear(n, c.Value, 0), $"query tables: {n}");
            }
            case "sourcefile":
            {
                var f = conns.SelectMany(x => x.Desc("textPr").Select(t => t.A("sourceFile") ?? "")).ToList();
                return R(c, f.Any(x => Contains(x, c.Value)), "text sources: " + (f.Count == 0 ? "(none)" : string.Join(", ", f)));
            }
            case "online":
            {
                var f = conns.SelectMany(x => x.Desc("webPr").Select(t => t.A("url") ?? "")).ToList();
                return R(c, string.IsNullOrWhiteSpace(c.Value) ? f.Count > 0 : f.Any(x => Contains(x, c.Value)), "web sources: " + (f.Count == 0 ? "(none)" : string.Join(", ", f)));
            }
            case "externallink":
            {
                var targets = new List<string>();
                foreach (var part in pkg.PartNames.Where(x => x.StartsWith("xl/externalLinks/", StringComparison.OrdinalIgnoreCase) && x.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
                    targets.AddRange(pkg.Rels(part).Select(r => r.Target));
                bool ok = string.IsNullOrWhiteSpace(c.Value) || c.Value.Equals("true", StringComparison.OrdinalIgnoreCase) ? targets.Count > 0
                        : c.Value.Equals("false", StringComparison.OrdinalIgnoreCase) ? targets.Count == 0 : targets.Any(t => Contains(t, c.Value));
                return R(c, ok, "external links: " + (targets.Count == 0 ? "(none)" : string.Join(", ", targets)));
            }
            default: return R(c, false, $"Unknown externalData property '{c.Property}'");
        }
    }

    public static CheckResult PackagePart(Pkg pkg, CheckDef c)
    {
        var key = c.Expected ?? "";
        var parts = pkg.PartNames.Where(n => n.Contains(key, StringComparison.OrdinalIgnoreCase)).ToList();
        var p = Prop(c);
        switch (p)
        {
            case "":
            case "exists": { var v = parts.Count > 0; return R(c, Bool(v, c), $"parts matching '{key}': {parts.Count}"); }
            case "count": return R(c, NumNear(parts.Count, c.Value, 0), $"parts matching '{key}': {parts.Count}");
            case "contains":
            {
                foreach (var part in parts)
                {
                    var txt = pkg.Text(part);
                    if (txt != null && Tokens(c).All(t => txt.Contains(t, StringComparison.OrdinalIgnoreCase))) return R(c, true, $"found in {part}");
                }
                return R(c, false, parts.Count == 0 ? $"no parts match '{key}'" : $"text not found in {parts.Count} part(s)");
            }
            default: return R(c, false, $"Unknown packagePart property '{c.Property}'");
        }
    }

    public static CheckResult MacroExists(Pkg pkg, CheckDef c)
    {
        var bin = pkg.Bytes("xl/vbaProject.bin");
        if (bin == null) return R(c, false, "The workbook contains no macros (no vbaProject.bin). Save it as .xlsm.");
        if (string.IsNullOrWhiteSpace(c.Expected)) return R(c, true, "Workbook contains VBA macros");
        var name = c.Expected.Trim();
        bool ascii = IndexOf(bin, Encoding.ASCII.GetBytes(name)) >= 0;
        bool utf16 = IndexOf(bin, Encoding.Unicode.GetBytes(name)) >= 0;
        return R(c, ascii || utf16, ascii || utf16 ? $"macro/module '{name}' found" : $"macro/module '{name}' not found");
    }

    static int IndexOf(byte[] hay, byte[] needle)
    {
        if (needle.Length == 0) return 0;
        for (int i = 0; i + needle.Length <= hay.Length; i++)
        {
            int j = 0;
            while (j < needle.Length && hay[i + j] == needle[j]) j++;
            if (j == needle.Length) return i;
        }
        return -1;
    }

    public static CheckResult FileCheck(CheckDef c)
    {
        var path = ExamPaths.Resolve(c.Expected ?? "");
        var p = Prop(c);
        bool exists = File.Exists(path);
        switch (p)
        {
            case "":
            case "exists": return R(c, Bool(exists, c), exists ? $"file found: {path}" : $"file not found: {path}");
            case "minsize":
            {
                long len = exists ? new FileInfo(path).Length : -1;
                return R(c, exists && len >= (long)Dbl(c.Value, 1), exists ? $"{path}: {len} bytes" : $"file not found: {path}");
            }
            case "contains":
            {
                if (!exists) return R(c, false, $"file not found: {path}");
                string txt;
                try
                {
                    using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    using var sr = new StreamReader(fs);
                    txt = sr.ReadToEnd();
                }
                catch (Exception ex) { return R(c, false, ex.Message); }
                var missing = Tokens(c).Where(t => !txt.Contains(t, StringComparison.OrdinalIgnoreCase)).ToList();
                return R(c, missing.Count == 0, missing.Count == 0 ? $"{path}: content OK" : "missing text: " + string.Join("; ", missing));
            }
            default: return R(c, false, $"Unknown file property '{c.Property}'");
        }
    }

    // =====================================================================
    //  cell-level helpers (đọc từ XML, dùng bởi AdvCells)
    // =====================================================================
    public static (bool exists, string target) HyperlinkAt(Pkg pkg, string sheet, string addr)
    {
        var sh = pkg.Sheet(sheet);
        var sd = sh == null ? null : pkg.Xml(sh.Path);
        if (sh == null || sd == null) return (false, "");
        var rels = pkg.Rels(sh.Path);
        foreach (var h in sd.Desc("hyperlink"))
        {
            var r = h.A("ref");
            if (r == null || !Addr.Contains(r, addr)) continue;
            var target = h.A("location") ?? "";
            var rid = h.Attributes().FirstOrDefault(a => a.Name.LocalName == "id")?.Value;
            if (rid != null) target = (rels.FirstOrDefault(x => x.Id == rid)?.Target ?? "") + " " + target;
            return (true, target.Trim());
        }
        return (false, "");
    }

    public static (bool exists, string text) NoteAt(Pkg pkg, string sheet, string addr)
    {
        var sh = pkg.Sheet(sheet);
        if (sh == null) return (false, "");
        foreach (var part in pkg.Related(sh.Path, "/comments"))
        {
            var d = pkg.Xml(part);
            var cm = d?.Desc("comment").FirstOrDefault(x => string.Equals(x.A("ref"), addr, StringComparison.OrdinalIgnoreCase));
            if (cm != null) return (true, cm.AllText());
        }
        return (false, "");
    }

    public static (bool exists, string text) ThreadedCommentAt(Pkg pkg, string sheet, string addr)
    {
        var sh = pkg.Sheet(sheet);
        if (sh == null) return (false, "");
        foreach (var part in pkg.Related(sh.Path, "/threadedComment"))
        {
            var d = pkg.Xml(part);
            var cms = d?.Desc("threadedComment").Where(x => string.Equals(x.A("ref"), addr, StringComparison.OrdinalIgnoreCase)).ToList();
            if (cms is { Count: > 0 }) return (true, string.Join(" ", cms.Select(x => x.First("text")?.Value ?? "")));
        }
        return (false, "");
    }

    public static string StyleNameAt(Pkg pkg, string sheet, string addr)
    {
        var sd = pkg.SheetDoc(sheet);
        var cEl = sd?.Desc("c").FirstOrDefault(e => string.Equals(e.A("r"), addr, StringComparison.OrdinalIgnoreCase));
        int s = (int)Dbl(cEl?.A("s"), 0);
        var st = pkg.Xml("xl/styles.xml");
        var xf = st?.First("cellXfs")?.Kids("xf").ElementAtOrDefault(s);
        var xfId = (int)Dbl(xf?.A("xfId"), 0);
        var name = st?.First("cellStyles")?.Kids("cellStyle").FirstOrDefault(cs => (int)Dbl(cs.A("xfId"), -1) == xfId)?.A("name");
        return name ?? "Normal";
    }

    public static bool IsArrayFormulaAt(Pkg pkg, string sheet, string addr)
    {
        var sd = pkg.SheetDoc(sheet);
        var cEl = sd?.Desc("c").FirstOrDefault(e => string.Equals(e.A("r"), addr, StringComparison.OrdinalIgnoreCase));
        return cEl?.First("f")?.A("t") == "array";
    }

    public static HashSet<int> HiddenRows(Pkg pkg, string sheet)
    {
        var sd = pkg.SheetDoc(sheet);
        var set = new HashSet<int>();
        if (sd == null) return set;
        foreach (var r in sd.Desc("row"))
            if (B(r.A("hidden"), false) && int.TryParse(r.A("r"), out var n)) set.Add(n);
        return set;
    }
}
