using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ExamEngine;

internal static partial class Adv
{
    // =====================================================================
    //  queryProperty: Power Query (M) - đọc mã M trong DataMashup
    // =====================================================================
    /// <summary>Đọc "Formulas/Section1.m" trong khối DataMashup (customXml) của workbook.</summary>
    public static string? MashupCode(Pkg pkg)
    {
        foreach (var part in pkg.PartNames.Where(n => n.StartsWith("customXml/item", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            var root = pkg.Xml(part)?.Root;
            if (root == null || root.Name.LocalName != "DataMashup") continue;
            try
            {
                var bytes = Convert.FromBase64String(root.Value.Trim());
                int len = BitConverter.ToInt32(bytes, 4);                     // [version:4][độ dài gói zip:4][gói zip]...
                using var zip = new ZipArchive(new MemoryStream(bytes, 8, len), ZipArchiveMode.Read);
                var entry = zip.GetEntry("Formulas/Section1.m");
                if (entry == null) continue;
                using var r = new StreamReader(entry.Open());
                return r.ReadToEnd().TrimStart('\uFEFF');
            }
            catch { /* thử part khác */ }
        }
        return null;
    }

    static readonly Regex SharedRe = new(@"^\s*shared\s+(#""(?<q>(?:[^""]|"""")+)""|(?<n>[A-Za-z_][\w\.]*))\s*=", RegexOptions.Multiline);

    /// <summary>Tách mã M thành từng query: tên -> mã.</summary>
    public static Dictionary<string, string> MashupQueries(string code)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var ms = SharedRe.Matches(code).Cast<Match>().ToList();
        for (int i = 0; i < ms.Count; i++)
        {
            var name = ms[i].Groups["q"].Success ? ms[i].Groups["q"].Value.Replace("\"\"", "\"") : ms[i].Groups["n"].Value;
            int end = i + 1 < ms.Count ? ms[i + 1].Index : code.Length;
            d[name] = code.Substring(ms[i].Index, end - ms[i].Index);
        }
        return d;
    }

    public static CheckResult QueryProperty(Pkg pkg, CheckDef c)
    {
        var code = MashupCode(pkg);
        var p = Prop(c);
        if (code == null) return R(c, p == "querycount" && NumNear(0, c.Value, 0), "The workbook has no Power Query queries (no DataMashup found)");
        var queries = MashupQueries(code);
        switch (p)
        {
            case "querycount": return R(c, NumNear(queries.Count, c.Value, 0), "queries: " + string.Join(", ", queries.Keys));
            case "queryexists": return R(c, queries.Keys.Any(k => Same(k, c.Value)), "queries: " + string.Join(", ", queries.Keys));
            case "codecontains":
            {
                var tokens = Tokens(c).ToList();
                var scope = string.IsNullOrWhiteSpace(c.Target) ? queries.Values : queries.Where(kv => Same(kv.Key, c.Target)).Select(kv => kv.Value);
                bool ok = tokens.Count > 0 && scope.Any(q => tokens.All(t => q.Contains(t, StringComparison.OrdinalIgnoreCase)));
                return R(c, ok, ok ? "M code contains the required steps" : "required text not found in the M code of " + (c.Target ?? "any query"));
            }
            case "sourcefile":
            {
                var files = Regex.Matches(code, @"File\.Contents\(""(?<f>[^""]+)""\)").Cast<Match>().Select(m => m.Groups["f"].Value).ToList();
                return R(c, files.Any(f => Contains(f, c.Value)), "source files: " + (files.Count == 0 ? "(none)" : string.Join(", ", files)));
            }
            default: return R(c, false, $"Unknown queryProperty '{c.Property}'");
        }
    }

    // =====================================================================
    //  modelProperty: mô hình dữ liệu (Power Pivot) - measure, bảng, qua pivot cache
    // =====================================================================
    public static CheckResult ModelProperty(Pkg pkg, CheckDef c)
    {
        var p = Prop(c);
        var caches = pkg.PartNames.Where(n => n.StartsWith("xl/pivotCache/pivotCacheDefinition", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).ToList();
        var hierarchies = caches.SelectMany(n => pkg.Xml(n)?.Desc("cacheHierarchy") ?? Enumerable.Empty<XElement>()).ToList();
        var measures = hierarchies.Where(h => B(h.A("measure"), false)).ToList();
        bool hasModel = pkg.PartNames.Any(n => n.StartsWith("xl/model/", StringComparison.OrdinalIgnoreCase));
        switch (p)
        {
            case "hasdatamodel": return R(c, Bool(hasModel, c), $"data model: {hasModel}");
            case "measureexists":
            {
                var names = measures.Select(m => m.A("caption") ?? m.A("uniqueName") ?? "").ToList();
                bool ok = names.Any(n => Same(n, c.Value)) || measures.Any(m => Contains(m.A("uniqueName"), "[Measures].[" + c.Value + "]"));
                return R(c, ok, "measures used by PivotTables: " + (names.Count == 0 ? "(none)" : string.Join(", ", names)));
            }
            case "measurecount": return R(c, NumNear(measures.Count, c.Value, 0), $"measures used by PivotTables: {measures.Count}");
            case "tableexists":
            {
                var tables = hierarchies.Select(h => (h.A("uniqueName") ?? "").Split('.')[0].Trim('[', ']')).Where(x => x.Length > 0 && x != "Measures").Distinct().ToList();
                return R(c, tables.Any(t => Same(t, c.Value)), "tables in the PivotTable cache: " + string.Join(", ", tables));
            }
            default: return R(c, false, $"Unknown modelProperty '{c.Property}'");
        }
    }
}
