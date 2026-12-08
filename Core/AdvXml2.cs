using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ExamEngine;

internal static partial class Adv
{
    // =====================================================================
    //  tableProperty  (Excel Table + AutoFilter của trang tính)
    // =====================================================================
    sealed record FilterTarget(XElement? AutoFilter, XElement? Sort, List<string> Cols, string Ref);

    static (bool ok, string msg) SortTest(FilterTarget ft, CheckDef c, string p)
    {
        var conds = ft.Sort?.Kids("sortCondition").ToList() ?? new List<XElement>();
        if (p == "sortcount") return (NumNear(conds.Count, c.Value, 0), $"sort levels: {conds.Count}");

        Addr.TryParseRange(ft.Ref, out var c1, out _, out _, out _);
        var actual = conds.Select(sc =>
        {
            var first = (sc.A("ref") ?? "").Split(':')[0];
            int idx = Addr.ColOf(first) - c1;
            var name = idx >= 0 && idx < ft.Cols.Count ? ft.Cols[idx] : Addr.ColName(Addr.ColOf(first));
            return $"{name}:{(B(sc.A("descending"), false) ? "desc" : "asc")}";
        }).ToList();
        var want = (c.Value ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).ToList();
        bool ok = actual.Count == want.Count && want.Select((w, i) => Same(w.Replace(" ", ""), actual[i].Replace(" ", ""))).All(x => x);
        return (ok, actual.Count == 0 ? "no sort applied" : "sort: " + string.Join(", ", actual));
    }

    static (bool ok, string msg) FilterTest(FilterTarget ft, CheckDef c, string p)
    {
        var cols = ft.AutoFilter?.Kids("filterColumn").ToList() ?? new List<XElement>();
        if (p == "filteractive") return (Bool(cols.Count > 0, c), cols.Count > 0 ? $"{cols.Count} filtered column(s)" : "no filter applied");

        string ColName(XElement fc) { int i = (int)Dbl(fc.A("colId"), -1); return i >= 0 && i < ft.Cols.Count ? ft.Cols[i] : $"#{i}"; }
        var wants = (c.Value ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).ToList();
        var msg = new List<string>();
        bool all = wants.Count > 0;
        foreach (var w in wants)
        {
            var eq = w.IndexOf('=');
            if (eq < 0) { all = false; continue; }
            var colName = w.Substring(0, eq).Trim();
            var vals = w.Substring(eq + 1).Split('|', StringSplitOptions.RemoveEmptyEntries).Select(v => v.Trim()).ToList();
            var fc = cols.FirstOrDefault(x => Same(ColName(x), colName));
            var got = fc == null ? new List<string>()
                : fc.Desc("filter").Select(f => f.A("val") ?? "").Concat(fc.Desc("customFilter").Select(f => f.A("val") ?? "")).ToList();
            bool ok = fc != null && vals.Count == got.Count && vals.All(v => got.Any(g => Same(g, v)));
            msg.Add($"{colName}: {(fc == null ? "not filtered" : string.Join("|", got))}");
            all &= ok;
        }
        return (all, string.Join("; ", msg));
    }

    static (bool ok, string msg) TableTest(XElement t, CheckDef c, string p)
    {
        var cols = (t.First("tableColumns")?.Kids("tableColumn").ToList()) ?? new List<XElement>();
        var colNames = cols.Select(x => x.A("name") ?? "").ToList();
        var style = t.First("tableStyleInfo");
        var af = t.Kids("autoFilter").FirstOrDefault();
        var tref = t.A("ref") ?? "";
        switch (p)
        {
            case "name": { var n = t.A("displayName") ?? t.A("name"); return (Same(n, c.Value), $"table name: {n}"); }
            case "ref": return (NormRef(tref) == NormRef(c.Value), $"table range: {tref}");
            case "style": { var s = style?.A("name"); return (Same(s, c.Value), $"table style: {s ?? "(none)"}"); }
            case "headerrow": { var v = (int)Dbl(t.A("headerRowCount"), 1) != 0; return (Bool(v, c), $"header row: {v}"); }
            case "totalsrow": { var v = (int)Dbl(t.A("totalsRowCount"), 0) > 0 || B(t.A("totalsRowShown"), false) && (int)Dbl(t.A("totalsRowCount"), 0) > 0; return (Bool(v, c), $"total row: {v}"); }
            case "bandedrows": { var v = B(style?.A("showRowStripes"), false); return (Bool(v, c), $"banded rows: {v}"); }
            case "bandedcolumns": { var v = B(style?.A("showColumnStripes"), false); return (Bool(v, c), $"banded columns: {v}"); }
            case "firstcolumn": { var v = B(style?.A("showFirstColumn"), false); return (Bool(v, c), $"first column: {v}"); }
            case "lastcolumn": { var v = B(style?.A("showLastColumn"), false); return (Bool(v, c), $"last column: {v}"); }
            case "filterbutton": { var v = af != null; return (Bool(v, c), $"filter buttons: {v}"); }
            case "columncount": return (NumNear(cols.Count, c.Value, 0), $"columns: {cols.Count}");
            case "hascolumn": { var v = colNames.Any(n => Same(n, c.Value)); return (v, "columns: " + string.Join(", ", colNames)); }
            case "totalsfunction":
            {
                var parts = (c.Value ?? "").Split('=');
                var col = cols.FirstOrDefault(x => Same(x.A("name"), parts[0]));
                var fn = col?.A("totalsRowFunction");
                return (parts.Length == 2 && Same(fn, parts[1]), $"{parts[0]} total: {fn ?? "(none)"}");
            }
            case "calculatedcolumn":
            {
                var col = cols.FirstOrDefault(x => Same(x.A("name"), c.Value));
                var v = col?.Kids("calculatedColumnFormula").Any() == true;
                return (v, $"{c.Value} calculated column: {v}");
            }
            case "sort":
            case "sortcount":
            {
                var sort = af?.Kids("sortState").FirstOrDefault() ?? t.Kids("sortState").FirstOrDefault();
                return SortTest(new FilterTarget(af, sort, colNames, tref), c, p);
            }
            case "filter":
            case "filteractive":
                return FilterTest(new FilterTarget(af, null, colNames, tref), c, p);
            default:
                return (false, $"Unknown tableProperty '{c.Property}'");
        }
    }

    public static CheckResult TableProperty(Pkg pkg, CheckDef c)
    {
        var sh = pkg.Sheet(c.Sheet);
        if (sh == null) return R(c, false, $"Worksheet '{c.Sheet}' not found");
        var p = Prop(c);

        // AutoFilter của trang tính (không phải Table)
        if (string.Equals(c.Target, "autofilter", StringComparison.OrdinalIgnoreCase))
        {
            var sd = pkg.Xml(sh.Path);
            var af = sd?.Desc("autoFilter").FirstOrDefault(a => a.Parent?.Name.LocalName == "worksheet");
            if (af == null) return R(c, false, $"{c.Sheet}: no AutoFilter");
            var aref = af.A("ref") ?? "";
            Addr.TryParseRange(aref, out var c1, out var r1, out var c2, out _);
            var names = new List<string>();
            for (int ci = c1; ci <= c2; ci++) names.Add(pkg.CellText(c.Sheet, Addr.ColName(ci) + r1) ?? "");
            var sort = af.Kids("sortState").FirstOrDefault() ?? sd?.Desc("sortState").FirstOrDefault(s => s.Parent?.Name.LocalName == "worksheet");
            var ft = new FilterTarget(af, sort, names, aref);
            var (ok0, msg0) = p.StartsWith("sort") ? SortTest(ft, c, p) : FilterTest(ft, c, p);
            return R(c, ok0, $"{c.Sheet} AutoFilter {msg0}");
        }

        var tables = new List<XElement>();
        foreach (var tp in pkg.Related(sh.Path, "/table"))
        {
            var d = pkg.Xml(tp);
            if (d?.Root != null) tables.Add(d.Root);
        }
        IEnumerable<XElement> sel = tables;
        if (!string.IsNullOrWhiteSpace(c.Target)) sel = tables.Where(t => Same(t.A("displayName"), c.Target) || Same(t.A("name"), c.Target));
        else if (!string.IsNullOrWhiteSpace(c.Range)) sel = tables.Where(t => NormRef(t.A("ref")) == NormRef(c.Range));
        var list = sel.ToList();

        if (p == "count")
        {
            bool ok = string.IsNullOrWhiteSpace(c.Value) ? list.Count > 0 : NumNear(list.Count, c.Value, 0);
            return R(c, ok, $"{c.Sheet}: {list.Count} table(s)");
        }
        if (list.Count == 0) return R(c, false, $"{c.Sheet}: no matching table");

        string last = "";
        foreach (var t in list)
        {
            var (ok, msg) = TableTest(t, c, p);
            if (ok) return R(c, true, $"{t.A("displayName")}: {msg}");
            last = $"{t.A("displayName")}: {msg}";
        }
        return R(c, false, last);
    }

    // =====================================================================
    //  chartProperty
    // =====================================================================
    sealed record ChartInfo(string Path, XDocument Doc, string? Alt, int FromCol, int FromRow, bool OnChartSheet, bool IsEx, string SheetName);

    static List<ChartInfo> Charts(Pkg pkg, string? sheetName)
    {
        var list = new List<ChartInfo>();
        var sheets = string.IsNullOrWhiteSpace(sheetName) ? pkg.Sheets : pkg.Sheets.Where(s => Same(s.Name, sheetName)).ToList();
        foreach (var sh in sheets)
        {
            foreach (var drawing in pkg.Related(sh.Path, "/drawing"))
            {
                var dd = pkg.Xml(drawing);
                if (dd?.Root == null) continue;
                var rels = pkg.Rels(drawing);
                foreach (var anchor in dd.Root.Elements())
                {
                    foreach (var gf in anchor.Desc("graphicFrame"))
                    {
                        var rid = gf.Desc("chart").FirstOrDefault()?.A("id");
                        if (rid == null) continue;
                        var rel = rels.FirstOrDefault(r => r.Id == rid);
                        if (rel == null) continue;
                        var cpath = Pkg.Resolve(drawing, rel.Target);
                        var doc = pkg.Xml(cpath);
                        if (doc == null) continue;
                        var from = anchor.Desc("from").FirstOrDefault();
                        int col = (int)Dbl(from?.Kids("col").FirstOrDefault()?.Value, -1);
                        int row = (int)Dbl(from?.Kids("row").FirstOrDefault()?.Value, -1);
                        list.Add(new ChartInfo(cpath, doc, gf.Desc("cNvPr").FirstOrDefault()?.A("descr"), col, row,
                            sh.IsChartSheet, cpath.Contains("chartEx", StringComparison.OrdinalIgnoreCase), sh.Name));
                    }
                }
            }
        }
        return list;
    }

    static List<string> ChartTypes(ChartInfo ch)
    {
        var types = new List<string>();
        if (ch.IsEx)
        {
            foreach (var s in ch.Doc.Desc("series"))
            {
                var lid = s.A("layoutId") ?? "";
                types.Add(lid switch { "clusteredColumn" => "histogram", "paretoLine" => "pareto", _ => lid });
            }
            return types;
        }
        var plot = ch.Doc.First("plotArea");
        if (plot == null) return types;
        var families = new List<string>();
        foreach (var el in plot.Elements())
        {
            var n = el.Name.LocalName;
            if (!n.EndsWith("Chart", StringComparison.Ordinal)) continue;
            var grouping = el.Kids("grouping").FirstOrDefault()?.A("val") ?? "";
            var dir = el.Kids("barDir").FirstOrDefault()?.A("val");
            switch (n)
            {
                case "barChart":
                case "bar3DChart":
                {
                    var pre = dir == "bar" ? "bar" : "column";
                    types.Add(grouping == "stacked" ? pre + "Stacked" : grouping == "percentStacked" ? pre + "100" : pre);
                    families.Add("bar");
                    break;
                }
                case "lineChart":
                case "line3DChart":
                {
                    bool markers = el.Kids("ser").Any(s => s.Kids("marker").FirstOrDefault()?.Kids("symbol").FirstOrDefault()?.A("val") != "none");
                    var b = grouping == "stacked" ? "lineStacked" : grouping == "percentStacked" ? "line100" : "line";
                    types.Add(b);
                    if (markers) types.Add(b == "line" ? "lineMarkers" : b + "Markers");
                    families.Add("line");
                    break;
                }
                case "pieChart": case "pie3DChart": types.Add("pie"); families.Add("pie"); break;
                case "ofPieChart": types.Add(el.Kids("ofPieType").FirstOrDefault()?.A("val") == "bar" ? "barOfPie" : "pieOfPie"); families.Add("ofPie"); break;
                case "doughnutChart": types.Add("doughnut"); families.Add("doughnut"); break;
                case "areaChart":
                case "area3DChart":
                    types.Add(grouping == "stacked" ? "areaStacked" : grouping == "percentStacked" ? "area100" : "area"); families.Add("area"); break;
                case "scatterChart": types.Add("scatter"); families.Add("scatter"); break;
                case "radarChart": types.Add("radar"); families.Add("radar"); break;
                case "bubbleChart": types.Add("bubble"); families.Add("bubble"); break;
                case "stockChart": types.Add("stock"); families.Add("stock"); break;
                case "surfaceChart": case "surface3DChart": types.Add("surface"); families.Add("surface"); break;
            }
        }
        if (families.Distinct().Count() >= 2) types.Add("combo");
        return types;
    }

    static string? TitleText(XElement? title)
    {
        if (title == null) return null;
        var rich = string.Concat(title.Desc("t").Select(t => t.Value));
        return rich.Length > 0 ? rich : (title.First("v")?.Value ?? "");
    }

    static XElement? ChartEl(ChartInfo ch) => ch.Doc.First("chart");

    static string LegendPosName(string? v) => (v ?? "r") switch { "r" => "right", "l" => "left", "t" => "top", "b" => "bottom", "tr" => "topRight", _ => v ?? "right" };

    /// <summary>Có chứa needle không (không phân biệt hoa thường). Tiền tố "~" được bỏ qua để Value "~abc" và "abc" cùng nghĩa.</summary>
    static bool Contains(string? hay, string? needle)
    {
        var n = (needle ?? "").Trim();
        if (n.StartsWith("~")) n = n.Substring(1);
        return n.Length == 0 || (hay ?? "").Contains(n, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Tên series: lấy từ cache; nếu file không có cache thì đọc ô được tham chiếu.</summary>
    static string SeriesName(Pkg pkg, XElement ser)
    {
        var tx = ser.Kids("tx").FirstOrDefault();
        var v = tx?.First("v")?.Value;
        if (!string.IsNullOrEmpty(v)) return v;
        var f = tx?.First("f")?.Value;
        if (string.IsNullOrWhiteSpace(f)) return "";
        var bang = f.LastIndexOf('!');
        if (bang < 0) return "";
        var sheet = f.Substring(0, bang).Trim('\'');
        return pkg.CellText(sheet, f.Substring(bang + 1).Replace("$", "")) ?? "";
    }

    static (bool ok, string msg) ChartTest(Pkg pkg, ChartInfo ch, CheckDef c, string p)
    {
        var chart = ChartEl(ch);
        var title = chart?.Kids("title").FirstOrDefault();
        var legend = chart?.Kids("legend").FirstOrDefault();
        var sers = ch.Doc.Desc("ser").ToList();
        var catAx = ch.Doc.Desc("catAx").Concat(ch.Doc.Desc("dateAx")).ToList();
        var valAx = ch.Doc.Desc("valAx").ToList();
        XElement? axCat = catAx.Count > 0 ? catAx[0] : valAx.ElementAtOrDefault(0);
        XElement? axVal = catAx.Count > 0 ? valAx.ElementAtOrDefault(0) : valAx.ElementAtOrDefault(1);
        switch (p)
        {
            case "type":
            {
                var t = ChartTypes(ch);
                return (t.Any(x => Same(x, c.Value)), "chart type: " + (t.Count == 0 ? "(unknown)" : string.Join(", ", t)));
            }
            case "chartextype":
            {
                var t = ChartTypes(ch);
                return (ch.IsEx && t.Any(x => Same(x, c.Value)), "chart type: " + (t.Count == 0 ? "(unknown)" : string.Join(", ", t)));
            }
            case "hastitle": { var v = title != null; return (Bool(v, c), $"has title: {v}"); }
            case "title":
            {
                var t = TitleText(title);
                bool ok = string.Equals(c.Value, "none", StringComparison.OrdinalIgnoreCase) ? title == null : t != null && TextMatch(t, c.Value);
                return (ok, $"chart title: {t ?? "(none)"}");
            }
            case "haslegend": { var v = legend != null; return (Bool(v, c), $"has legend: {v}"); }
            case "legend":
            {
                if (string.Equals(c.Value, "none", StringComparison.OrdinalIgnoreCase)) return (legend == null, legend == null ? "no legend" : "legend shown");
                var pos = legend == null ? "(none)" : LegendPosName(legend.First("legendPos")?.A("val"));
                return (legend != null && Same(pos, c.Value), $"legend position: {pos}");
            }
            case "datalabels":
            {
                bool v = ch.Doc.Desc("dLbls").Any(d => d.Elements().Any(e => e.Name.LocalName.StartsWith("show") && e.Name.LocalName != "showLeaderLines" && B(e.A("val"), false)));
                return (Bool(v, c), $"data labels: {v}");
            }
            case "datalabelsshow":
            {
                var key = (c.Value ?? "").ToLowerInvariant() switch { "value" => "showVal", "category" => "showCatName", "percent" => "showPercent", "series" => "showSerName", _ => "showVal" };
                bool v = ch.Doc.Desc("dLbls").Any(d => d.Kids(key).Any(e => B(e.A("val"), false)));
                return (v, $"data labels show {c.Value}: {v}");
            }
            case "axistitlecategory":
            case "axistitlevalue":
            {
                var ax = p == "axistitlecategory" ? axCat : axVal;
                var t = TitleText(ax?.Kids("title").FirstOrDefault());
                bool has = t != null;
                bool ok = string.IsNullOrWhiteSpace(c.Value) || c.Value.Equals("true", StringComparison.OrdinalIgnoreCase) ? has
                        : c.Value.Equals("false", StringComparison.OrdinalIgnoreCase) ? !has : has && TextMatch(t, c.Value);
                return (ok, $"{p}: {t ?? "(none)"}");
            }
            case "majorgridlines": { var v = valAx.Any(a => a.Kids("majorGridlines").Any()); return (Bool(v, c), $"major gridlines: {v}"); }
            case "minorgridlines": { var v = valAx.Any(a => a.Kids("minorGridlines").Any()); return (Bool(v, c), $"minor gridlines: {v}"); }
            case "categorygridlines": { var v = catAx.Any(a => a.Kids("majorGridlines").Any()); return (Bool(v, c), $"category gridlines: {v}"); }
            case "seriescount": return (NumNear(sers.Count, c.Value, 0), $"series: {sers.Count}");
            case "seriesname":
            {
                var names = sers.Select(s => SeriesName(pkg, s)).ToList();
                return (names.Any(n => Contains(n, c.Value)), "series: " + string.Join(", ", names));
            }
            case "seriesref":
            {
                var refs = sers.SelectMany(s => s.Desc("f").Select(f => f.Value)).ToList();
                var want = NormRef(c.Value);
                return (refs.Any(r => NormRef(r).Contains(want)), "series ranges: " + string.Join(" | ", refs.Take(6)));
            }
            case "seriesorientation":
            {
                var f = sers.FirstOrDefault()?.Kids("val").Concat(sers.FirstOrDefault()?.Kids("yVal") ?? Enumerable.Empty<XElement>()).FirstOrDefault()?.First("f")?.Value;
                var rng = f?.Split('!').Last() ?? "";
                if (!Addr.TryParseRange(rng, out var c1, out var r1, out var c2, out var r2)) return (false, "cannot read series range");
                var orient = (r1 == r2 && c2 > c1) ? "rows" : "columns";
                return (Same(orient, c.Value), $"series are in {orient}");
            }
            case "secondaryaxis":
            {
                bool scatter = ch.Doc.Desc("scatterChart").Any();
                bool v = valAx.Count > (scatter ? 2 : 1);
                return (Bool(v, c), $"secondary axis: {v}");
            }
            case "trendline": { var v = ch.Doc.Desc("trendline").Any(); return (Bool(v, c), $"trendline: {v}"); }
            case "trendlinetype":
            {
                var t = ch.Doc.Desc("trendlineType").Select(x => x.A("val")).ToList();
                return (t.Any(x => Same(x, c.Value)), "trendline type: " + string.Join(", ", t));
            }
            case "errorbars": { var v = ch.Doc.Desc("errBars").Any(); return (Bool(v, c), $"error bars: {v}"); }
            case "style":
            {
                var st = ch.Doc.Desc("style").Select(x => x.A("val")).Where(x => x != null).ToList();
                return (st.Any(x => Same(x, c.Value)), "chart style: " + string.Join(", ", st));
            }
            case "alttext":
            {
                var alt = ch.Alt ?? "";
                bool ok = string.IsNullOrWhiteSpace(c.Value) || c.Value.Equals("true", StringComparison.OrdinalIgnoreCase) ? alt.Length > 0
                        : c.Value.Equals("false", StringComparison.OrdinalIgnoreCase) ? alt.Length == 0 : Contains(alt, c.Value);
                return (ok, $"alt text: {(alt.Length == 0 ? "(none)" : alt)}");
            }
            case "position":
            {
                var cell = ch.FromCol >= 0 ? Addr.ColName(ch.FromCol + 1) + (ch.FromRow + 1) : "(unknown)";
                return (Same(cell, c.Value), $"chart top-left cell: {cell}");
            }
            case "onchartsheet": { var v = ch.OnChartSheet; return (Bool(v, c), $"on a chart sheet: {v}"); }
            case "pivotchart": { var v = ch.Doc.Desc("pivotSource").Any(); return (Bool(v, c), $"PivotChart: {v}"); }
            default:
                return (false, $"Unknown chartProperty '{c.Property}'");
        }
    }

    public static CheckResult ChartProperty(Pkg pkg, CheckDef c)
    {
        var p = Prop(c);
        var charts = Charts(pkg, c.Sheet);
        if (p == "count")
        {
            bool ok0 = string.IsNullOrWhiteSpace(c.Value) ? charts.Count > 0 : NumNear(charts.Count, c.Value, 0);
            return R(c, ok0, $"Charts found: {charts.Count}");
        }
        if (charts.Count == 0) return R(c, false, "No chart found");

        var sel = charts;
        if (!string.IsNullOrWhiteSpace(c.Target))
        {
            if (int.TryParse(c.Target, out var idx)) sel = charts.Skip(idx - 1).Take(1).ToList();
            else sel = charts.Where(ch => TitleText(ChartEl(ch)?.Kids("title").FirstOrDefault())?.Contains(c.Target, StringComparison.OrdinalIgnoreCase) == true).ToList();
            if (sel.Count == 0) return R(c, false, $"No chart matches '{c.Target}'");
        }
        if (!string.IsNullOrWhiteSpace(c.ChartType) && p != "type")
        {
            var filtered = sel.Where(ch => ChartTypes(ch).Any(t => Same(t, c.ChartType))).ToList();
            if (filtered.Count == 0) return R(c, false, $"No {c.ChartType} chart found");
            sel = filtered;
        }
        string last = "";
        foreach (var ch in sel)
        {
            var (ok, msg) = ChartTest(pkg, ch, c, p);
            if (ok) return R(c, true, msg);
            last = msg;
        }
        return R(c, false, last);
    }
}
