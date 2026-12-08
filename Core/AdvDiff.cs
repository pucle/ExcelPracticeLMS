using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ExamEngine;

/// <summary>Chụp "trạng thái" của một file Excel dưới dạng các check; so hai trạng thái (file gốc và file đáp án) để sinh check tự động.</summary>
internal static partial class Adv
{
    static string K(CheckDef c) => string.Join("|", c.Type, c.Sheet, c.Property, c.Target, c.Cell, c.Range, c.Expected);

    static void Add(Dictionary<string, CheckDef> d, CheckDef c)
    {
        c.Points = 1;
        d[K(c)] = c;
    }

    /// <summary>Đoạn chữ dài nhất trong header/footer sau khi bỏ các mã (&C, &P, &"Font"...).</summary>
    static string PlainHF(string s) =>
        Regex.Split(s ?? "", "&(?:\"[^\"]*\"|\\d+|[A-Za-z&])").Select(x => x.Trim()).OrderByDescending(x => x.Length).FirstOrDefault() ?? "";

    public static List<CheckDef> DiffXml(Pkg original, Pkg solved)
    {
        var a = Snapshot(original);
        var b = Snapshot(solved);
        var result = new List<CheckDef>();
        foreach (var kv in b)
        {
            if (!a.TryGetValue(kv.Key, out var o) || !string.Equals(o.Value ?? "", kv.Value.Value ?? "", StringComparison.OrdinalIgnoreCase))
                result.Add(kv.Value);
        }
        return result;
    }

    public static Dictionary<string, CheckDef> Snapshot(Pkg p)
    {
        var d = new Dictionary<string, CheckDef>();
        SnapWorkbook(p, d);
        foreach (var sh in p.Sheets)
        {
            Add(d, new CheckDef { Type = "sheetProperty", Sheet = sh.Name, Property = "state", Value = sh.State });
            if (!sh.IsChartSheet) SnapSheet(p, sh, d);
            SnapCharts(p, sh, d);
        }
        SnapPivots(p, d);
        return d;
    }

    static void SnapWorkbook(Pkg p, Dictionary<string, CheckDef> d)
    {
        foreach (var n in p.Sheets) Add(d, new CheckDef { Type = "sheetProperty", Sheet = n.Name, Property = "index", Value = (n.Index + 1).ToString() });
        foreach (var prop in new[] { "title", "subject", "author", "keywords", "category", "comments", "company" })
        {
            var r = WorkbookProperty(p, new CheckDef { Type = "workbookProperty", Property = prop, Value = "\u0001" });
            var cur = r.Message.Substring(r.Message.IndexOf(": ", StringComparison.Ordinal) + 2);
            if (cur != "(empty)") Add(d, new CheckDef { Type = "workbookProperty", Property = prop, Value = cur });
        }
        var wb = p.Xml("xl/workbook.xml");
        var calc = wb?.First("calcPr");
        Add(d, new CheckDef { Type = "workbookProperty", Property = "calcMode", Value = calc?.A("calcMode") ?? "auto" });
        Add(d, new CheckDef { Type = "workbookProperty", Property = "iterate", Value = B(calc?.A("iterate"), false) ? "true" : "false" });
        Add(d, new CheckDef { Type = "workbookProperty", Property = "structureProtected", Value = B(wb?.First("workbookProtection")?.A("lockStructure"), false) ? "true" : "false" });
        if (wb != null)
            foreach (var n in wb.Desc("definedName"))
            {
                var name = n.A("name") ?? "";
                if (name.StartsWith("_xlnm.", StringComparison.OrdinalIgnoreCase) || n.A("hidden") == "1") continue;
                Add(d, new CheckDef { Type = "definedName", Expected = name, Range = n.Value, Value = n.Value });
            }
        if (p.Has("xl/vbaProject.bin"))
        {
            try
            {
                foreach (var proc in Vba.Procedures(Vba.Read(p.Bytes("xl/vbaProject.bin")!)))
                    Add(d, new CheckDef { Type = "macroProperty", Property = proc.Kind.Equals("Sub", StringComparison.OrdinalIgnoreCase) ? "subExists" : "functionExists", Value = proc.Name });
            }
            catch { /* bỏ qua nếu không đọc được VBA */ }
        }
        if (p.PartNames.Any(x => x.StartsWith("xl/model/", StringComparison.OrdinalIgnoreCase))) Add(d, new CheckDef { Type = "externalData", Property = "dataModel", Value = "true" });
        var conns = p.Xml("xl/connections.xml")?.Desc("connection").Select(x => x.A("name") ?? "").ToList() ?? new List<string>();
        foreach (var cn in conns.Where(x => x.StartsWith("Query - ", StringComparison.OrdinalIgnoreCase)))
            Add(d, new CheckDef { Type = "externalData", Property = "query", Value = cn.Substring(8) });
        int slicers = p.PartNames.Count(x => x.StartsWith("xl/slicers/slicer", StringComparison.OrdinalIgnoreCase));
        if (slicers > 0) Add(d, new CheckDef { Type = "pivotProperty", Property = "slicerCount", Value = slicers.ToString() });
    }

    static void SnapSheet(Pkg p, SheetInfo sh, Dictionary<string, CheckDef> d)
    {
        var sd = p.Xml(sh.Path);
        if (sd == null) return;
        var view = sd.First("sheetView");
        string S = sh.Name;
        void Sp(string prop, string? val, string? cell = null) { if (val != null) Add(d, new CheckDef { Type = "sheetProperty", Sheet = S, Property = prop, Value = val, Cell = cell }); }

        var rgb = sd.First("tabColor")?.A("rgb");
        if (rgb != null) Sp("tabColor", rgb.Length == 8 ? rgb.Substring(2) : rgb);
        Sp("zoom", Dbl(view?.A("zoomScale"), 100).ToString("0", Inv));
        Sp("view", view?.A("view") ?? "normal");
        Sp("showGridlines", B(view?.A("showGridLines"), true) ? "true" : "false");
        Sp("showFormulas", B(view?.A("showFormulas"), false) ? "true" : "false");
        var pane = view?.First("pane");
        bool frozen = pane != null && (pane.A("state") == "frozen" || pane.A("state") == "frozenSplit");
        Sp("freezeRows", frozen ? ((int)Dbl(pane!.A("ySplit"), 0)).ToString() : "0");
        Sp("freezeColumns", frozen ? ((int)Dbl(pane!.A("xSplit"), 0)).ToString() : "0");
        Sp("protected", B(sd.First("sheetProtection")?.A("sheet"), false) ? "true" : "false");
        foreach (var pr in sd.Desc("protectedRange")) Sp("protectedRange", Regex.Replace(pr.A("sqref") ?? "", @"\s.*", ""));
        var af = sd.Desc("autoFilter").FirstOrDefault(x => x.Parent?.Name.LocalName == "worksheet");
        if (af != null) Sp("autoFilter", af.A("ref"));

        foreach (var col in sd.Desc("col"))
        {
            int min = (int)Dbl(col.A("min"), 0), max = Math.Min((int)Dbl(col.A("max"), 0), min + 60);
            for (int i = min; i <= max && i > 0; i++)
            {
                var cell = Addr.ColName(i) + "1";
                if (col.A("customWidth") == "1") Sp("columnWidth", Math.Round(ColWidthChars(sd, i), 1).ToString("0.#", Inv), cell);
                if (B(col.A("hidden"), false)) Sp("columnHidden", "true", cell);
                var ol = (int)Dbl(col.A("outlineLevel"), 0);
                if (ol > 0) Sp("columnOutline", ol.ToString(), cell);
            }
        }
        foreach (var row in sd.Desc("row"))
        {
            int r = (int)Dbl(row.A("r"), 0);
            if (r <= 0) continue;
            var cell = "A" + r;
            if (row.A("customHeight") == "1" && row.A("ht") != null) Sp("rowHeight", Math.Round(Dbl(row.A("ht"), 15), 1).ToString("0.#", Inv), cell);
            if (B(row.A("hidden"), false)) Sp("rowHidden", "true", cell);
            var ol = (int)Dbl(row.A("outlineLevel"), 0);
            if (ol > 0) Sp("rowOutline", ol.ToString(), cell);
        }

        foreach (var h in sd.Desc("hyperlink"))
        {
            var rf = (h.A("ref") ?? "").Split(':')[0];
            var (ex, target) = HyperlinkAt(p, S, rf);
            if (ex) Add(d, new CheckDef { Type = "cellProperty", Sheet = S, Cell = rf, Property = "hyperlink", Value = string.IsNullOrWhiteSpace(target) ? "true" : "~" + target.Split(' ').Last() });
        }
        foreach (var part in p.Related(sh.Path, "/comments"))
            foreach (var cm in p.Xml(part)?.Desc("comment") ?? Enumerable.Empty<XElement>())
            {
                var rf = cm.A("ref") ?? "";
                var txt = cm.AllText().Trim();
                Add(d, new CheckDef { Type = "cellProperty", Sheet = S, Cell = rf, Property = "comment", Value = txt.Length > 0 ? "~" + (txt.Length > 40 ? txt.Substring(0, 40) : txt) : "true" });
            }

        var ps = sd.First("pageSetup"); var pm = sd.First("pageMargins"); var po = sd.First("printOptions"); var hf = sd.First("headerFooter");
        void Pg(string prop, string? val) { if (val != null) Add(d, new CheckDef { Type = "pageSetup", Sheet = S, Property = prop, Value = val }); }
        Pg("orientation", ps?.A("orientation") ?? "portrait");
        Pg("paperSize", PaperSizes.FirstOrDefault(x => x.Value == (int)Dbl(ps?.A("paperSize"), 1)).Key ?? ((int)Dbl(ps?.A("paperSize"), 1)).ToString());
        bool fit = B(sd.First("pageSetUpPr")?.A("fitToPage"), false);
        Pg("fitToPage", fit ? "true" : "false");
        if (fit) { Pg("fitToWidth", ((int)Dbl(ps?.A("fitToWidth"), 1)).ToString()); Pg("fitToHeight", ((int)Dbl(ps?.A("fitToHeight"), 1)).ToString()); }
        else Pg("scale", ((int)Dbl(ps?.A("scale"), 100)).ToString());
        Pg("marginPreset", PageSetup(p, new CheckDef { Type = "pageSetup", Sheet = S, Property = "marginPreset", Value = "" }).Message.Split(": ").Last());
        Pg("centerHorizontally", B(po?.A("horizontalCentered"), false) ? "true" : "false");
        Pg("centerVertically", B(po?.A("verticalCentered"), false) ? "true" : "false");
        Pg("printGridlines", B(po?.A("gridLines"), false) ? "true" : "false");
        var area = DefinedNameFor(p, "_xlnm.Print_Area", sh.Index);
        if (area != null) Pg("printArea", area.Split('!').Last().Replace("$", ""));
        var titles = DefinedNameFor(p, "_xlnm.Print_Titles", sh.Index);
        if (titles != null)
            foreach (var part in titles.Split(','))
            {
                var t = part.Split('!').Last().Replace("$", "");
                if (Regex.IsMatch(t, @"^\d+:\d+$")) Pg("printTitleRows", t);
                else if (Regex.IsMatch(t, @"^[A-Za-z]+:[A-Za-z]+$")) Pg("printTitleColumns", t.ToUpperInvariant());
            }
        if (hf != null)
        {
            var header = PlainHF(hf.First("oddHeader")?.Value ?? "");
            var footer = PlainHF(hf.First("oddFooter")?.Value ?? "");
            if (header.Length > 0) Pg("header", "~" + header);
            if (footer.Length > 0) Pg("footer", "~" + footer);
            if ((hf.First("oddHeader")?.Value + hf.First("oddFooter")?.Value).Contains("&P")) Pg("pageNumber", "true");
        }

        foreach (var blk in sd.Desc("conditionalFormatting"))
        {
            var sq = blk.A("sqref") ?? "";
            var first = sq.Split(' ')[0];
            foreach (var rule in blk.Kids("cfRule"))
            {
                var type = rule.A("type") ?? "";
                Add(d, new CheckDef { Type = "conditionalFormat", Sheet = S, Range = first, Property = "type", Value = type });
                if (rule.A("operator") != null) Add(d, new CheckDef { Type = "conditionalFormat", Sheet = S, Range = first, Property = "operator", Value = rule.A("operator") });
                var f = rule.Kids("formula").FirstOrDefault()?.Value;
                if (f != null && type is "cellIs" or "expression") Add(d, new CheckDef { Type = "conditionalFormat", Sheet = S, Range = first, Property = "formula", Value = f.TrimStart('=') });
                var fill = RgbOf(Dxf(p, rule.A("dxfId"))?.First("fill")?.First("bgColor") ?? Dxf(p, rule.A("dxfId"))?.First("fill")?.First("fgColor"));
                if (!string.IsNullOrEmpty(fill)) Add(d, new CheckDef { Type = "conditionalFormat", Sheet = S, Range = first, Property = "dxfFill", Value = fill });
                var fc = RgbOf(Dxf(p, rule.A("dxfId"))?.First("font")?.First("color"));
                if (!string.IsNullOrEmpty(fc)) Add(d, new CheckDef { Type = "conditionalFormat", Sheet = S, Range = first, Property = "dxfFontColor", Value = fc });
                var icon = rule.Kids("iconSet").FirstOrDefault();
                if (icon != null) Add(d, new CheckDef { Type = "conditionalFormat", Sheet = S, Range = first, Property = "iconSet", Value = icon.A("iconSet") ?? "3TrafficLights1" });
            }
        }

        foreach (var dv in sd.Desc("dataValidation"))
        {
            var sq = (dv.A("sqref") ?? dv.First("sqref")?.Value ?? "").Split(' ')[0];
            if (sq.Length == 0) continue;
            void V(string prop, string? val) { if (!string.IsNullOrEmpty(val)) Add(d, new CheckDef { Type = "dataValidation", Sheet = S, Range = sq, Property = prop, Value = val }); }
            V("type", dv.A("type"));
            if (dv.A("type") is "whole" or "decimal" or "date" or "time" or "textLength") V("operator", dv.A("operator") ?? "between");
            V("formula1", dv.First("formula1")?.Value?.Trim('=', '"'));
            V("formula2", dv.First("formula2")?.Value);
            V("inputTitle", dv.A("promptTitle"));
            V("errorTitle", dv.A("errorTitle"));
            if (dv.A("errorStyle") != null) V("errorStyle", dv.A("errorStyle"));
        }

        var groups = sd.Desc("sparklineGroup").ToList();
        if (groups.Count > 0)
        {
            var items = groups.SelectMany(g => g.Desc("sparkline")).ToList();
            Add(d, new CheckDef { Type = "sparkline", Sheet = S, Property = "count", Value = items.Count.ToString() });
            Add(d, new CheckDef { Type = "sparkline", Sheet = S, Property = "type", Value = groups[0].A("type") ?? "line" });
            var loc = items.Select(i => i.First("sqref")?.Value).FirstOrDefault(x => x != null);
            if (loc != null) Add(d, new CheckDef { Type = "sparkline", Sheet = S, Property = "location", Value = loc });
        }

        foreach (var tp in p.Related(sh.Path, "/table"))
        {
            var t = p.Xml(tp)?.Root;
            if (t == null) continue;
            var name = t.A("displayName") ?? t.A("name") ?? "";
            void T(string prop, string? val) { if (val != null) Add(d, new CheckDef { Type = "tableProperty", Sheet = S, Target = name, Property = prop, Value = val }); }
            var style = t.First("tableStyleInfo");
            T("ref", t.A("ref"));
            T("style", style?.A("name"));
            T("totalsRow", (int)Dbl(t.A("totalsRowCount"), 0) > 0 ? "true" : "false");
            T("bandedRows", B(style?.A("showRowStripes"), false) ? "true" : "false");
            T("bandedColumns", B(style?.A("showColumnStripes"), false) ? "true" : "false");
            T("firstColumn", B(style?.A("showFirstColumn"), false) ? "true" : "false");
            T("lastColumn", B(style?.A("showLastColumn"), false) ? "true" : "false");
            T("filterButton", t.Kids("autoFilter").Any() ? "true" : "false");
            var colNames = t.First("tableColumns")?.Kids("tableColumn").Select(x => x.A("name") ?? "").ToList() ?? new List<string>();
            foreach (var tc in t.First("tableColumns")?.Kids("tableColumn") ?? Enumerable.Empty<XElement>())
                if (tc.A("totalsRowFunction") is { } fn && fn != "none") T("totalsFunction", $"{tc.A("name")}={fn}");
            var tAf = t.Kids("autoFilter").FirstOrDefault();
            var sort = tAf?.Kids("sortState").FirstOrDefault() ?? t.Kids("sortState").FirstOrDefault();
            if (sort != null)
            {
                Addr.TryParseRange(t.A("ref") ?? "A1", out var c1, out _, out _, out _);
                var parts = sort.Kids("sortCondition").Select(sc =>
                {
                    int idx = Addr.ColOf((sc.A("ref") ?? "A").Split(':')[0]) - c1;
                    return $"{(idx >= 0 && idx < colNames.Count ? colNames[idx] : "?")}:{(B(sc.A("descending"), false) ? "desc" : "asc")}";
                });
                T("sort", string.Join(",", parts));
            }
            var fcs = tAf?.Kids("filterColumn").ToList() ?? new List<XElement>();
            if (fcs.Count > 0)
                T("filter", string.Join(";", fcs.Select(fc =>
                {
                    int idx = (int)Dbl(fc.A("colId"), -1);
                    var vals = fc.Desc("filter").Select(f => f.A("val") ?? "").Concat(fc.Desc("customFilter").Select(f => f.A("val") ?? ""));
                    return $"{(idx >= 0 && idx < colNames.Count ? colNames[idx] : "?")}={string.Join("|", vals)}";
                })));
        }
    }

    static void SnapCharts(Pkg p, SheetInfo sh, Dictionary<string, CheckDef> d)
    {
        var charts = Charts(p, sh.Name);
        for (int i = 0; i < charts.Count; i++)
        {
            var ch = charts[i];
            var target = (i + 1).ToString();
            string key = sh.Name;
            void C(string prop, string val) => Add(d, new CheckDef { Type = "chartProperty", Sheet = key, Target = target, Property = prop, Value = val });
            var types = ChartTypes(ch);
            if (types.Count > 0)
            {
                C(ch.IsEx ? "chartExType" : "type", types.Contains("combo") ? "combo" : types[0]);
                if (types.Contains("combo")) C("secondaryAxis", ChartTest(p, ch, new CheckDef { Value = "true" }, "secondaryaxis").ok ? "true" : "false");
            }
            if (ch.IsEx) continue;
            var chart = ChartEl(ch);
            var title = TitleText(chart?.Kids("title").FirstOrDefault());
            if (!string.IsNullOrEmpty(title)) C("title", title);
            var legend = chart?.Kids("legend").FirstOrDefault();
            C("legend", legend == null ? "none" : LegendPosName(legend.First("legendPos")?.A("val")));
            if (ChartTest(p, ch, new CheckDef { Value = "true" }, "datalabels").ok) C("dataLabels", "true");
            foreach (var (prop, pn) in new[] { ("axisTitleCategory", "axistitlecategory"), ("axisTitleValue", "axistitlevalue") })
            {
                var r = ChartTest(p, ch, new CheckDef { Value = "true" }, pn);
                if (r.ok) C(prop, r.msg.Substring(r.msg.IndexOf(": ", StringComparison.Ordinal) + 2));
            }
            C("seriesCount", ch.Doc.Desc("ser").Count().ToString());
            if (ch.Doc.Desc("trendline").Any()) C("trendline", "true");
            if (!string.IsNullOrEmpty(ch.Alt)) C("altText", ch.Alt!);
            if (ch.Doc.Desc("pivotSource").Any()) C("pivotChart", "true");
            if (sh.IsChartSheet) C("onChartSheet", "true");
        }
    }

    static void SnapPivots(Pkg p, Dictionary<string, CheckDef> d)
    {
        foreach (var sh in p.Sheets)
        {
            var list = new List<(XElement def, XDocument? cache)>();
            foreach (var pp in p.Related(sh.Path, "/pivotTable"))
            {
                var def = p.Xml(pp)?.Root;
                if (def == null) continue;
                var cp = p.Related(pp, "/pivotCacheDefinition").FirstOrDefault();
                list.Add((def, cp == null ? null : p.Xml(cp)));
            }
            if (list.Count == 0) continue;
            Add(d, new CheckDef { Type = "pivotProperty", Sheet = sh.Name, Property = "count", Value = list.Count.ToString() });
            foreach (var (def, cache) in list)
            {
                var fields = cache?.Desc("cacheField").ToList() ?? new List<XElement>();
                string F(int i) => i >= 0 && i < fields.Count ? fields[i].A("name") ?? "" : "";
                var name = def.A("name") ?? "";
                void P(string prop, string val) { if (!string.IsNullOrEmpty(val)) Add(d, new CheckDef { Type = "pivotProperty", Sheet = sh.Name, Target = name, Property = prop, Value = val }); }
                foreach (var f in def.Kids("rowFields").SelectMany(x => x.Kids("field"))) P("rowField", F((int)Dbl(f.A("x"), -1)));
                foreach (var f in def.Kids("colFields").SelectMany(x => x.Kids("field"))) P("columnField", F((int)Dbl(f.A("x"), -1)));
                foreach (var f in def.Kids("pageFields").SelectMany(x => x.Kids("pageField"))) P("filterField", F((int)Dbl(f.A("fld"), -1)));
                foreach (var df in def.Kids("dataFields").SelectMany(x => x.Kids("dataField")))
                    P("summary", $"{F((int)Dbl(df.A("fld"), -1))}={df.A("subtotal") ?? "sum"}");
                P("source", cache?.First("worksheetSource")?.A("name") ?? cache?.First("worksheetSource")?.A("sheet") ?? "");
                foreach (var cf in fields.Where(x => x.A("formula") != null)) P("calculatedField", cf.A("name") ?? "");
            }
        }
    }
}
