using System.Xml.Linq;

namespace ExamEngine;

/// <summary>Các hàm đọc XML cho những loại check "cũ" (chartExists, chartTitle, tableExists, definedName, freezeRows, conditionalFormat/dataValidation không Property).</summary>
internal static partial class Adv
{
    /// <summary>Hai màu RRGGBB coi là giống nhau nếu mỗi kênh lệch tối đa 2 (bù sai số khi tính màu theme có tint).</summary>
    public static bool ColorEq(string? actual, string? want)
    {
        actual = (actual ?? "").TrimStart('#'); want = (want ?? "").TrimStart('#');
        if (actual.Length != 6 || want.Length != 6) return string.Equals(actual, want, StringComparison.OrdinalIgnoreCase);
        for (int i = 0; i < 6; i += 2)
            if (Math.Abs(Convert.ToInt32(actual.Substring(i, 2), 16) - Convert.ToInt32(want.Substring(i, 2), 16)) > 2) return false;
        return true;
    }

    public static (bool frozen, int rows) PaneOf(string path, string sheet)
    {
        using var pkg = new Pkg(path);
        var pane = pkg.SheetDoc(sheet)?.First("pane");
        var state = pane?.A("state");
        return (state is "frozen" or "frozenSplit", (int)Dbl(pane?.A("ySplit"), 0));
    }

    public static (int count, bool any) LegacyChartType(string path, string? sheet, string? type)
    {
        using var pkg = new Pkg(path);
        var charts = Charts(pkg, sheet);
        bool Match(ChartInfo ch)
        {
            var t = ChartTypes(ch);
            return (type ?? "").ToLowerInvariant() switch
            {
                "column" => t.Contains("column"),
                "bar" => t.Any(x => x.StartsWith("bar", StringComparison.Ordinal)),
                "line" => t.Any(x => x.StartsWith("line", StringComparison.Ordinal)),
                "pie" => t.Contains("pie"),
                "scatter" => t.Contains("scatter"),
                _ => true
            };
        }
        return (charts.Count, charts.Any(Match));
    }

    public static List<string?> LegacyChartTitles(string path, string? sheet)
    {
        using var pkg = new Pkg(path);
        return Charts(pkg, sheet).Select(ch => TitleText(ChartEl(ch)?.Kids("title").FirstOrDefault())).ToList();
    }

    public static List<(string? reference, string? style)> TablesOf(string path, string sheet)
    {
        using var pkg = new Pkg(path);
        var info = pkg.Sheet(sheet);
        var list = new List<(string?, string?)>();
        if (info == null) return list;
        foreach (var part in pkg.Related(info.Path, "/table"))
        {
            var root = pkg.Xml(part)?.Root;
            if (root != null) list.Add((root.A("ref"), root.First("tableStyleInfo")?.A("name")));
        }
        return list;
    }

    public static List<(string? name, string text)> DefinedNamesOf(string path)
    {
        using var pkg = new Pkg(path);
        var wb = pkg.Xml("xl/workbook.xml");
        return wb == null ? new() : wb.Desc("definedName").Select(n => ((string?)n.A("name"), n.Value)).ToList();
    }

    public static List<(string? sqref, List<string?> types)> LegacyCf(string path, string sheet)
    {
        using var pkg = new Pkg(path);
        var doc = pkg.SheetDoc(sheet);
        return doc == null ? new() : doc.Desc("conditionalFormatting").Select(cf => (cf.A("sqref"), cf.Kids("cfRule").Select(r => r.A("type")).ToList())).ToList();
    }

    public static List<(string? sqref, string? type)> LegacyDv(string path, string sheet)
    {
        using var pkg = new Pkg(path);
        var doc = pkg.SheetDoc(sheet);
        return doc == null ? new() : doc.Desc("dataValidation").Select(dv => (dv.A("sqref") ?? dv.First("sqref")?.Value, dv.A("type"))).ToList();
    }
}
