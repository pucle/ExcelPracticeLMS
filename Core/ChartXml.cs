using System.Security;
using System.Text;
using System.Text.RegularExpressions;

namespace ExamEngine;

/// <summary>Sinh XML chart (DrawingML Chart) cho một <see cref="ChartSpec"/>, đúng thứ tự phần tử của schema để Excel mở không báo lỗi.</summary>
internal static class ChartXml
{
    const int CatAx = 500001, ValAx = 500002, CatAx2 = 500003, ValAx2 = 500004;

    sealed record Ser(string? NameRef, string? NameLit, string Val, string? Cat, string Kind, bool Secondary, string? Color);

    static string E(string? s) => SecurityElement.Escape(s ?? "") ?? "";

    // ---------- tham chiếu ô ----------
    static readonly Regex SheetRef = new(@"^(?:'(?<q>(?:[^']|'')+)'|(?<p>[^!']+))!(?<r>.+)$");

    public static (string sheet, string range) SplitRef(string reference, string defaultSheet)
    {
        var m = SheetRef.Match(reference.Trim());
        if (!m.Success) return (defaultSheet, reference.Trim().Replace("$", ""));
        var sh = m.Groups["q"].Success ? m.Groups["q"].Value.Replace("''", "'") : m.Groups["p"].Value;
        return (sh, m.Groups["r"].Value.Replace("$", ""));
    }

    static string Q(string sheet) => "'" + sheet.Replace("'", "''") + "'";
    static string Abs(int c, int r) => "$" + Addr.ColName(c) + "$" + r;
    static string RangeRef(string sheet, int c1, int r1, int c2, int r2) =>
        Q(sheet) + "!" + Abs(c1, r1) + (c1 == c2 && r1 == r2 ? "" : ":" + Abs(c2, r2));

    static string AbsRef(string reference, string defaultSheet)
    {
        var (sh, r) = SplitRef(reference, defaultSheet);
        if (!Addr.TryParseRange(r, out var c1, out var r1, out var c2, out var r2))
        {
            if (!Addr.TryParse(r, out c1, out r1)) return Q(sh) + "!" + r;
            c2 = c1; r2 = r1;
        }
        return RangeRef(sh, c1, r1, c2, r2);
    }

    // ---------- series ----------
    static string KindOf(string? type) => (type ?? "column").Trim().ToLowerInvariant() switch
    {
        "line" => "line", "pie" => "pie", "doughnut" => "doughnut", "area" => "area", "scatter" => "scatter", _ => "bar"
    };

    static List<Ser> Resolve(ChartSpec s, string defaultSheet)
    {
        var list = new List<Ser>();
        string baseKind = KindOf(s.Type);
        if (s.Series is { Count: > 0 })
        {
            foreach (var x in s.Series)
            {
                var kind = string.IsNullOrWhiteSpace(x.Type) ? baseKind : KindOf(x.Type);
                string? nameRef = null, nameLit = null;
                if (!string.IsNullOrWhiteSpace(x.Name))
                {
                    var n = x.Name!;
                    if (n.Contains('!') || Regex.IsMatch(n, @"^\$?[A-Za-z]{1,3}\$?\d+$")) nameRef = AbsRef(n, defaultSheet); else nameLit = n;
                }
                list.Add(new Ser(nameRef, nameLit, AbsRef(x.Values, defaultSheet), string.IsNullOrWhiteSpace(x.Categories) ? null : AbsRef(x.Categories!, defaultSheet), kind, x.Secondary == true, x.Color));
            }
            return list;
        }
        if (string.IsNullOrWhiteSpace(s.Range)) throw new InvalidDataException("Chart cần Range hoặc Series.");
        var (sheet, range) = SplitRef(s.Range!, defaultSheet);
        if (!Addr.TryParseRange(range, out var c1, out var r1, out var c2, out var r2)) throw new InvalidDataException("Range của chart không hợp lệ: " + s.Range);
        bool header = s.Header != false, catFirst = s.FirstColumnAsCategories != false;
        int k = 0;
        if (s.SeriesInRows == true)
        {
            int firstCol = c1 + (header ? 1 : 0);                       // cột đầu chứa tên series
            int catRow = r1 + (catFirst ? 0 : -1);
            for (int r = r1 + (catFirst ? 1 : 0); r <= r2; r++)
                list.Add(new Ser(header ? RangeRef(sheet, c1, r, c1, r) : null, null, RangeRef(sheet, firstCol, r, c2, r),
                                 catFirst ? RangeRef(sheet, firstCol, r1, c2, r1) : null, baseKind, false, ColorAt(s, k++)));
        }
        else
        {
            int firstRow = r1 + (header ? 1 : 0);
            for (int c = c1 + (catFirst ? 1 : 0); c <= c2; c++)
                list.Add(new Ser(header ? RangeRef(sheet, c, r1, c, r1) : null, null, RangeRef(sheet, c, firstRow, c, r2),
                                 catFirst ? RangeRef(sheet, c1, firstRow, c1, r2) : null, baseKind, false, ColorAt(s, k++)));
        }
        if ((baseKind is "pie" or "doughnut") && list.Count > 1) list = list.Take(1).ToList();
        return list;
    }

    static string? ColorAt(ChartSpec s, int i) => s.Colors != null && i < s.Colors.Count ? s.Colors[i] : null;

    // ---------- các khối XML ----------
    static string Title(string text) =>
        "<c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>" + E(text) + "</a:t></a:r></a:p></c:rich></c:tx><c:overlay val=\"0\"/></c:title>";

    static string Fill(string? color) =>
        string.IsNullOrWhiteSpace(color) ? "" : "<a:solidFill><a:srgbClr val=\"" + color.TrimStart('#').ToUpperInvariant() + "\"/></a:solidFill>";

    static string SerXml(int idx, Ser s, ChartSpec spec)
    {
        var sb = new StringBuilder();
        sb.Append("<c:ser><c:idx val=\"").Append(idx).Append("\"/><c:order val=\"").Append(idx).Append("\"/>");
        if (s.NameRef != null) sb.Append("<c:tx><c:strRef><c:f>").Append(E(s.NameRef)).Append("</c:f></c:strRef></c:tx>");
        else if (s.NameLit != null) sb.Append("<c:tx><c:v>").Append(E(s.NameLit)).Append("</c:v></c:tx>");
        var fill = Fill(s.Color);
        switch (s.Kind)
        {
            case "line":
                sb.Append("<c:spPr><a:ln w=\"28575\" cap=\"rnd\">").Append(fill.Length > 0 ? fill : "").Append("<a:round/></a:ln></c:spPr>");
                sb.Append("<c:marker><c:symbol val=\"circle\"/><c:size val=\"5\"/></c:marker>");
                break;
            case "scatter":
                sb.Append("<c:spPr><a:ln w=\"19050\">").Append(fill).Append("</a:ln></c:spPr><c:marker><c:symbol val=\"circle\"/><c:size val=\"6\"/></c:marker>");
                break;
            default:
                if (fill.Length > 0) sb.Append("<c:spPr>").Append(fill).Append("</c:spPr>");
                if (s.Kind == "bar") sb.Append("<c:invertIfNegative val=\"0\"/>");
                break;
        }
        if (spec.Trendline == true && s.Kind is "line" or "bar" or "scatter")
            sb.Append("<c:trendline><c:trendlineType val=\"linear\"/><c:dispRSqr val=\"0\"/><c:dispEq val=\"0\"/></c:trendline>");
        if (s.Kind == "scatter")
        {
            if (s.Cat != null) sb.Append("<c:xVal><c:numRef><c:f>").Append(E(s.Cat)).Append("</c:f></c:numRef></c:xVal>");
            sb.Append("<c:yVal><c:numRef><c:f>").Append(E(s.Val)).Append("</c:f></c:numRef></c:yVal><c:smooth val=\"0\"/>");
        }
        else
        {
            if (s.Cat != null) sb.Append("<c:cat><c:strRef><c:f>").Append(E(s.Cat)).Append("</c:f></c:strRef></c:cat>");
            sb.Append("<c:val><c:numRef><c:f>").Append(E(s.Val)).Append("</c:f></c:numRef></c:val>");
            if (s.Kind == "line") sb.Append("<c:smooth val=\"0\"/>");
        }
        sb.Append("</c:ser>");
        return sb.ToString();
    }

    static string DLbls(ChartSpec spec, string kind) =>
        spec.DataLabels != true ? "" :
        "<c:dLbls><c:showLegendKey val=\"0\"/><c:showVal val=\"" + (kind is "pie" or "doughnut" ? "0" : "1") + "\"/><c:showCatName val=\"0\"/><c:showSerName val=\"0\"/><c:showPercent val=\"" +
        (kind is "pie" or "doughnut" ? "1" : "0") + "\"/><c:showBubbleSize val=\"0\"/></c:dLbls>";

    static string Group(string? g, bool bar) => (g ?? "clustered").Trim().ToLowerInvariant() switch
    {
        "stacked" => "stacked",
        "percentstacked" => "percentStacked",
        _ => bar ? "clustered" : "standard"
    };

    static string TypeBlock(string kind, List<(int idx, Ser s)> sers, ChartSpec spec, int catId, int valId)
    {
        var sx = string.Concat(sers.Select(t => SerXml(t.idx, t.s, spec)));
        var lbl = DLbls(spec, kind);
        var axes = "<c:axId val=\"" + catId + "\"/><c:axId val=\"" + valId + "\"/>";
        var t = (spec.Type ?? "column").Trim().ToLowerInvariant();
        switch (kind)
        {
            case "bar":
            {
                var grp = Group(spec.Grouping, true);
                return "<c:barChart><c:barDir val=\"" + (t == "bar" ? "bar" : "col") + "\"/><c:grouping val=\"" + grp + "\"/><c:varyColors val=\"0\"/>" + sx + lbl +
                       "<c:gapWidth val=\"150\"/>" + (grp != "clustered" ? "<c:overlap val=\"100\"/>" : "") + axes + "</c:barChart>";
            }
            case "line":
                return "<c:lineChart><c:grouping val=\"" + Group(spec.Grouping, false) + "\"/><c:varyColors val=\"0\"/>" + sx + lbl + "<c:marker val=\"1\"/>" + axes + "</c:lineChart>";
            case "area":
                return "<c:areaChart><c:grouping val=\"" + Group(spec.Grouping, false) + "\"/><c:varyColors val=\"0\"/>" + sx + lbl + axes + "</c:areaChart>";
            case "pie":
                return "<c:pieChart><c:varyColors val=\"1\"/>" + sx + lbl + "<c:firstSliceAng val=\"0\"/></c:pieChart>";
            case "doughnut":
                return "<c:doughnutChart><c:varyColors val=\"1\"/>" + sx + lbl + "<c:firstSliceAng val=\"0\"/><c:holeSize val=\"50\"/></c:doughnutChart>";
            default:
                return "<c:scatterChart><c:scatterStyle val=\"lineMarker\"/><c:varyColors val=\"0\"/>" + sx + lbl + axes + "</c:scatterChart>";
        }
    }

    static string CatAxisXml(int id, int cross, string pos, string? title, bool deleted) =>
        "<c:catAx><c:axId val=\"" + id + "\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"" + (deleted ? 1 : 0) + "\"/><c:axPos val=\"" + pos + "\"/>" +
        (string.IsNullOrWhiteSpace(title) ? "" : Title(title!)) +
        "<c:numFmt formatCode=\"General\" sourceLinked=\"1\"/><c:majorTickMark val=\"out\"/><c:minorTickMark val=\"none\"/><c:tickLblPos val=\"nextTo\"/>" +
        "<c:crossAx val=\"" + cross + "\"/><c:crosses val=\"autoZero\"/><c:auto val=\"1\"/><c:lblAlgn val=\"ctr\"/><c:lblOffset val=\"100\"/><c:noMultiLvlLbl val=\"0\"/></c:catAx>";

    static string ValAxisXml(int id, int cross, string pos, string? title, string? numFmt, bool grid, bool secondary, bool between) =>
        "<c:valAx><c:axId val=\"" + id + "\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"" + pos + "\"/>" +
        (grid ? "<c:majorGridlines/>" : "") + (string.IsNullOrWhiteSpace(title) ? "" : Title(title!)) +
        "<c:numFmt formatCode=\"" + E(string.IsNullOrWhiteSpace(numFmt) ? "General" : numFmt) + "\" sourceLinked=\"" + (string.IsNullOrWhiteSpace(numFmt) ? 1 : 0) + "\"/>" +
        "<c:majorTickMark val=\"out\"/><c:minorTickMark val=\"none\"/><c:tickLblPos val=\"nextTo\"/><c:crossAx val=\"" + cross + "\"/><c:crosses val=\"" + (secondary ? "max" : "autoZero") + "\"/>" +
        (between ? "<c:crossBetween val=\"between\"/>" : "<c:crossBetween val=\"midCat\"/>") + "</c:valAx>";

    public static string Build(ChartSpec spec, string defaultSheet)
    {
        var sers = Resolve(spec, defaultSheet);
        if (sers.Count == 0) throw new InvalidDataException("Chart không có series nào.");
        bool pie = sers[0].Kind is "pie" or "doughnut";
        bool horizontal = (spec.Type ?? "").Trim().ToLowerInvariant() == "bar";
        bool scatter = sers.All(s => s.Kind == "scatter");

        var plot = new StringBuilder("<c:plotArea><c:layout/>");
        bool hasSecondary = sers.Any(s => s.Secondary) && !pie;
        // mỗi (kiểu, trục chính/phụ) là một khối trong plotArea
        int idx = 0;
        var indexed = sers.Select(s => (idx: idx++, s)).ToList();
        foreach (var grp in indexed.GroupBy(t => (t.s.Kind, t.s.Secondary)).OrderBy(g => g.Key.Secondary).ThenBy(g => g.Key.Kind == "bar" ? 0 : 1))
        {
            int cat = grp.Key.Secondary ? CatAx2 : CatAx, val = grp.Key.Secondary ? ValAx2 : ValAx;
            plot.Append(TypeBlock(grp.Key.Kind, grp.ToList(), spec, cat, val));
        }
        if (!pie)
        {
            if (scatter)
                plot.Append(ValAxisXml(CatAx, ValAx, "b", spec.XTitle, null, false, false, false)).Append(ValAxisXml(ValAx, CatAx, "l", spec.YTitle, spec.NumberFormat, true, false, false));
            else
            {
                plot.Append(CatAxisXml(CatAx, ValAx, horizontal ? "l" : "b", spec.XTitle, false));
                plot.Append(ValAxisXml(ValAx, CatAx, horizontal ? "b" : "l", spec.YTitle, spec.NumberFormat, true, false, true));
                if (hasSecondary)
                {
                    plot.Append(CatAxisXml(CatAx2, ValAx2, "b", null, true));
                    plot.Append(ValAxisXml(ValAx2, CatAx2, "r", null, null, false, true, true));
                }
            }
        }
        plot.Append("</c:plotArea>");

        var legendPos = (spec.Legend ?? "bottom").Trim().ToLowerInvariant();
        var legend = legendPos == "none" ? "" :
            "<c:legend><c:legendPos val=\"" + (legendPos switch { "right" => "r", "top" => "t", "left" => "l", _ => "b" }) + "\"/><c:overlay val=\"0\"/></c:legend>";

        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        sb.Append("<c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");
        sb.Append("<c:roundedCorners val=\"0\"/><c:chart>");
        sb.Append(string.IsNullOrWhiteSpace(spec.Title) ? "<c:autoTitleDeleted val=\"1\"/>" : Title(spec.Title!) + "<c:autoTitleDeleted val=\"0\"/>");
        sb.Append(plot).Append(legend).Append("<c:plotVisOnly val=\"1\"/><c:dispBlanksAs val=\"gap\"/></c:chart></c:chartSpace>");
        return sb.ToString();
    }
}
