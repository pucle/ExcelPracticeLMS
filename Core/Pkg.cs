using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ExamEngine;

public sealed record SheetInfo(string Name, string Path, bool IsChartSheet, string State, int Index);
public sealed record Rel(string Id, string Type, string Target, bool External);

/// <summary>Đọc trực tiếp gói OOXML (.xlsx/.xlsm) bằng zip + XML, không phụ thuộc thư viện Excel nào.</summary>
public sealed class Pkg : IDisposable
{
    readonly FileStream _fs;
    readonly ZipArchive _zip;
    readonly Dictionary<string, ZipArchiveEntry> _entries = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, XDocument?> _cache = new(StringComparer.OrdinalIgnoreCase);
    List<string>? _sst;

    public List<SheetInfo> Sheets { get; }

    public Pkg(string path)
    {
        _fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        _zip = new ZipArchive(_fs, ZipArchiveMode.Read);
        foreach (var e in _zip.Entries) _entries[e.FullName.Replace('\\', '/')] = e;
        Sheets = LoadSheets();
    }

    public void Dispose()
    {
        _zip.Dispose();
        _fs.Dispose();
    }

    public IEnumerable<string> PartNames => _entries.Keys;
    public bool Has(string part) => _entries.ContainsKey(part);

    public XDocument? Xml(string part)
    {
        if (_cache.TryGetValue(part, out var cached)) return cached;
        XDocument? doc = null;
        if (_entries.TryGetValue(part, out var e))
        {
            try { using var s = e.Open(); doc = XDocument.Load(s); }
            catch { doc = null; }
        }
        _cache[part] = doc;
        return doc;
    }

    public string? Text(string part, int maxBytes = 5_000_000)
    {
        if (!_entries.TryGetValue(part, out var e)) return null;
        using var s = e.Open();
        using var r = new StreamReader(s);
        var buf = new char[maxBytes];
        int n = r.ReadBlock(buf, 0, buf.Length);
        return new string(buf, 0, n);
    }

    public byte[]? Bytes(string part)
    {
        if (!_entries.TryGetValue(part, out var e)) return null;
        using var s = e.Open();
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    // ---------- quan hệ giữa các part ----------
    public List<Rel> Rels(string part)
    {
        var i = part.LastIndexOf('/');
        var dir = i >= 0 ? part.Substring(0, i + 1) : "";
        var file = i >= 0 ? part.Substring(i + 1) : part;
        var d = Xml(dir + "_rels/" + file + ".rels");
        var list = new List<Rel>();
        if (d == null) return list;
        foreach (var r in d.Desc("Relationship"))
            list.Add(new Rel(r.A("Id") ?? "", r.A("Type") ?? "", r.A("Target") ?? "",
                string.Equals(r.A("TargetMode"), "External", StringComparison.OrdinalIgnoreCase)));
        return list;
    }

    public static string Resolve(string basePart, string target)
    {
        if (target.StartsWith("/")) return target.TrimStart('/');
        var i = basePart.LastIndexOf('/');
        var segs = new List<string>((i >= 0 ? basePart.Substring(0, i) : "").Split('/', StringSplitOptions.RemoveEmptyEntries));
        foreach (var s in target.Split('/'))
        {
            if (s == "..") { if (segs.Count > 0) segs.RemoveAt(segs.Count - 1); }
            else if (s != "." && s.Length > 0) segs.Add(s);
        }
        return string.Join("/", segs);
    }

    /// <summary>Các part liên kết với part này có Type kết thúc bằng typeSuffix (vd "/table", "/drawing").</summary>
    public List<string> Related(string part, string typeSuffix) =>
        Rels(part).Where(r => !r.External && r.Type.EndsWith(typeSuffix, StringComparison.OrdinalIgnoreCase))
                  .Select(r => Resolve(part, r.Target)).ToList();

    // ---------- sheet ----------
    List<SheetInfo> LoadSheets()
    {
        var list = new List<SheetInfo>();
        var wb = Xml("xl/workbook.xml");
        if (wb == null) return list;
        var rels = Rels("xl/workbook.xml");
        int idx = 0;
        foreach (var s in wb.Desc("sheets").SelectMany(x => x.Kids("sheet")))
        {
            var rid = s.Attributes().FirstOrDefault(a => a.Name.LocalName == "id")?.Value ?? "";
            var rel = rels.FirstOrDefault(r => r.Id == rid);
            var path = rel == null ? "" : Resolve("xl/workbook.xml", rel.Target);
            list.Add(new SheetInfo(s.A("name") ?? "", path, path.Contains("chartsheets/", StringComparison.OrdinalIgnoreCase), s.A("state") ?? "visible", idx++));
        }
        return list;
    }

    public SheetInfo? Sheet(string? name) =>
        Sheets.FirstOrDefault(s => string.Equals(s.Name, name ?? "", StringComparison.OrdinalIgnoreCase));

    public XDocument? SheetDoc(string? name)
    {
        var s = Sheet(name);
        return s == null ? null : Xml(s.Path);
    }

    // ---------- giá trị ô (đọc thẳng từ XML) ----------
    string Sst(int i)
    {
        if (_sst == null)
        {
            _sst = new List<string>();
            var d = Xml("xl/sharedStrings.xml");
            if (d != null)
                foreach (var si in d.Desc("si")) _sst.Add(string.Concat(si.Desc("t").Select(t => t.Value)));
        }
        return i >= 0 && i < _sst.Count ? _sst[i] : "";
    }

    public string? CellText(string? sheet, string addr)
    {
        var sd = SheetDoc(sheet);
        var c = sd?.Desc("c").FirstOrDefault(e => string.Equals(e.A("r"), addr, StringComparison.OrdinalIgnoreCase));
        if (c == null) return null;
        var t = c.A("t");
        var v = c.First("v")?.Value;
        if (t == "s") return int.TryParse(v, out var i) ? Sst(i) : null;
        if (t == "inlineStr") return string.Concat(c.Desc("t").Select(x => x.Value));
        return v;
    }
}

public static class XmlX
{
    public static IEnumerable<XElement> Desc(this XContainer c, string local) => c.Descendants().Where(e => e.Name.LocalName == local);
    public static XElement? First(this XContainer c, string local) => c.Desc(local).FirstOrDefault();
    public static IEnumerable<XElement> Kids(this XContainer c, string local) => c.Elements().Where(e => e.Name.LocalName == local);
    public static string? A(this XElement e, string name) => e.Attributes().FirstOrDefault(a => a.Name.LocalName == name)?.Value;
    public static string AllText(this XElement e) => string.Concat(e.Descendants().Where(x => x.Name.LocalName == "t").Select(x => x.Value));
}

public static class Addr
{
    static readonly Regex CellRe = new(@"^\$?([A-Za-z]{1,3})\$?(\d+)$");

    public static int ColIndex(string col)
    {
        int n = 0;
        foreach (var ch in col.ToUpperInvariant()) n = n * 26 + (ch - 'A' + 1);
        return n;
    }

    public static string ColName(int idx)
    {
        var s = "";
        while (idx > 0) { idx--; s = (char)('A' + idx % 26) + s; idx /= 26; }
        return s;
    }

    public static bool TryParse(string a, out int col, out int row)
    {
        var m = CellRe.Match(a.Trim());
        col = row = 0;
        if (!m.Success) return false;
        col = ColIndex(m.Groups[1].Value);
        row = int.Parse(m.Groups[2].Value);
        return true;
    }

    /// <summary>Lấy chỉ số cột từ "C", "C5" hoặc "$C$5".</summary>
    public static int ColOf(string a) => ColIndex(new string(a.Where(char.IsLetter).ToArray()));

    /// <summary>Lấy số hàng từ "5" hoặc "C5".</summary>
    public static int RowOf(string a) => int.TryParse(new string(a.Where(char.IsDigit).ToArray()), out var r) ? r : 0;

    public static bool TryParseRange(string r, out int c1, out int r1, out int c2, out int r2)
    {
        c1 = r1 = c2 = r2 = 0;
        var parts = r.Replace("$", "").Split(':');
        if (!TryParse(parts[0], out c1, out r1)) return false;
        if (parts.Length == 1) { c2 = c1; r2 = r1; return true; }
        return TryParse(parts[1], out c2, out r2);
    }

    public static bool Contains(string range, string cell)
    {
        if (!TryParseRange(range, out var c1, out var r1, out var c2, out var r2)) return false;
        if (!TryParse(cell, out var c, out var r)) return false;
        return c >= Math.Min(c1, c2) && c <= Math.Max(c1, c2) && r >= Math.Min(r1, r2) && r <= Math.Max(r1, r2);
    }
}
