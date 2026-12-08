using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ExamEngine;

public enum CellKind { Blank, Number, Text, Boolean, Error }

/// <summary>Kiểu dáng ô đã phân giải từ styles.xml (không phụ thuộc thư viện bên ngoài).</summary>
public sealed class XStyle
{
    public int NumFmtId;
    public string NumberFormat = "General";
    public bool Bold, Italic, Underline, Strikethrough;
    public string FontName = "Calibri";
    public double FontSize = 11;
    public string? FontColor;            // RRGGBB hoặc null (tự động)
    public bool FillSolid;
    public string? FillColor;            // RRGGBB khi FillSolid
    public string Horizontal = "General", Vertical = "Bottom";
    public bool Wrap;
    public int Indent, Rotation;
    public string BorderTop = "None", BorderBottom = "None", BorderLeft = "None", BorderRight = "None";
    public bool Locked = true, HiddenFormula;
    public string StyleName = "Normal";
}

public sealed class XCell
{
    public XSheet Sheet = null!;
    public int Row, Col;
    public CellKind Kind;
    public double Number;
    public string Text = "";
    public bool Bool;
    public string? Formula;              // không có dấu '=' (đã bung shared formula)
    public XStyle Style = new();

    public string Address => Addr.ColName(Col) + Row;
    public bool HasFormula => Formula != null;
    public bool IsEmpty => Kind == CellKind.Blank && Formula == null;
    public bool IsNumber => Kind == CellKind.Number;
    public bool IsText => Kind == CellKind.Text;
    public bool IsBoolean => Kind == CellKind.Boolean;
    public bool IsError => Kind == CellKind.Error;
    public bool IsMerged => Sheet.IsMerged(Row, Col);
    public string FormulaA1 => Formula ?? "";

    public override string ToString() => Kind switch
    {
        CellKind.Number => Number.ToString("R", CultureInfo.InvariantCulture),
        CellKind.Boolean => Bool ? "TRUE" : "FALSE",
        CellKind.Blank => "",
        _ => Text
    };

    /// <summary>Loại dữ liệu như ClosedXML: Blank, Boolean, Number, Text, Error, DateTime, TimeSpan.</summary>
    public string DataType
    {
        get
        {
            switch (Kind)
            {
                case CellKind.Blank: return "Blank";
                case CellKind.Boolean: return "Boolean";
                case CellKind.Error: return "Error";
                case CellKind.Text: return "Text";
            }
            bool date = FormatClass.Matches(Style.NumberFormat, "@date"), time = FormatClass.Matches(Style.NumberFormat, "@time");
            return date ? "DateTime" : time ? "TimeSpan" : "Number";
        }
    }
}

public sealed class XSheet
{
    public string Name = "", State = "visible", Path = "";
    public List<string> Merged { get; } = new();
    readonly XBook _book;
    readonly Dictionary<long, XCell> _cells = new();
    readonly Dictionary<int, int> _rowStyle = new();
    readonly List<(int min, int max, int style)> _colStyle = new();
    readonly List<(int r1, int c1, int r2, int c2)> _mergedBoxes = new();

    public XSheet(XBook book) { _book = book; }
    static long Key(int r, int c) => ((long)r << 20) | (uint)c;

    internal void Add(XCell c) => _cells[Key(c.Row, c.Col)] = c;
    internal void AddRowStyle(int r, int s) => _rowStyle[r] = s;
    internal void AddColStyle(int min, int max, int s) => _colStyle.Add((min, max, s));
    internal void AddMerge(string rng)
    {
        Merged.Add(rng);
        if (Addr.TryParseRange(rng, out var c1, out var r1, out var c2, out var r2)) _mergedBoxes.Add((r1, c1, r2, c2));
    }

    public bool IsMerged(int r, int c) => _mergedBoxes.Any(m => r >= m.r1 && r <= m.r2 && c >= m.c1 && c <= m.c2);

    public XCell Cell(int row, int col)
    {
        if (_cells.TryGetValue(Key(row, col), out var c)) return c;
        int s = _rowStyle.TryGetValue(row, out var rs) ? rs : _colStyle.FirstOrDefault(x => col >= x.min && col <= x.max).style;
        return new XCell { Sheet = this, Row = row, Col = col, Kind = CellKind.Blank, Style = _book.StyleOf(s) };
    }

    public XCell Cell(string a1)
    {
        if (!Addr.TryParse(a1.Replace("$", ""), out var c, out var r)) throw new ArgumentException("Địa chỉ ô không hợp lệ: " + a1);
        return Cell(r, c);
    }

    public IEnumerable<XCell> Range(string rng)
    {
        if (!Addr.TryParseRange(rng.Replace("$", ""), out var c1, out var r1, out var c2, out var r2))
        {
            yield return Cell(rng);
            yield break;
        }
        for (int r = r1; r <= r2; r++)
            for (int c = c1; c <= c2; c++) yield return Cell(r, c);
    }

    public IEnumerable<XCell> UsedCells() => _cells.Values.OrderBy(x => x.Row).ThenBy(x => x.Col);
}

/// <summary>
/// Trình đọc workbook thuần OOXML (không dùng ClosedXML/OpenXML SDK): giá trị đã tính (cached), công thức (đã bung shared formula),
/// kiểu dáng ô, ô gộp. Dùng để chấm điểm nên không bao giờ "vỡ" vì một tính năng lạ trong file (pivot, slicer, data model...).
/// </summary>
public sealed class XBook : IDisposable
{
    static readonly XNamespace M = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    readonly Pkg _pkg;
    readonly Dictionary<string, XSheet> _sheets = new(StringComparer.OrdinalIgnoreCase);
    List<string>? _shared;
    readonly List<XStyle> _xfs = new();
    readonly Dictionary<int, string> _customFmts = new();
    string?[] _themeColors = new string?[12];
    string?[]? _indexedOverride;

    public IReadOnlyList<SheetInfo> SheetInfos => _pkg.Sheets;
    public IEnumerable<string> SheetNames => _pkg.Sheets.Select(s => s.Name);

    XBook(Pkg pkg)
    {
        _pkg = pkg;
        LoadTheme();
        LoadStyles();
    }

    public static XBook Open(string path) => new(new Pkg(path));
    public void Dispose() => _pkg.Dispose();

    public bool Contains(string name) => _pkg.Sheets.Any(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));

    public XSheet Sheet(string name)
    {
        if (_sheets.TryGetValue(name, out var cached)) return cached;
        var info = _pkg.Sheets.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))
                   ?? throw new KeyNotFoundException($"Không có worksheet '{name}'. Hiện có: {string.Join(", ", SheetNames)}");
        var sh = new XSheet(this) { Name = info.Name, State = info.State, Path = info.Path };
        if (!info.IsChartSheet) LoadSheet(sh, info);
        _sheets[name] = sh;
        return sh;
    }

    // ------------------------------------------------------------------ styles
    internal XStyle StyleOf(int xf) => xf >= 0 && xf < _xfs.Count ? _xfs[xf] : (_xfs.Count > 0 ? _xfs[0] : new XStyle());

    static readonly string[] Indexed =
    {
        "000000","FFFFFF","FF0000","00FF00","0000FF","FFFF00","FF00FF","00FFFF","000000","FFFFFF","FF0000","00FF00","0000FF","FFFF00","FF00FF","00FFFF",
        "800000","008000","000080","808000","800080","008080","C0C0C0","808080","9999FF","993366","FFFFCC","CCFFFF","660066","FF8080","0066CC","CCCCFF",
        "000080","FF00FF","FFFF00","00FFFF","800080","800000","008080","0000FF","00CCFF","CCFFFF","CCFFCC","FFFF99","99CCFF","FF99CC","CC99FF","FFCC99",
        "3366FF","33CCCC","99CC00","FFCC00","FF9900","FF6600","666699","969696","003366","339966","003300","333300","993300","993366","333399","333333"
    };

    void LoadTheme()
    {
        var names = new[] { "lt1", "dk1", "lt2", "dk2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink" };
        string?[] defaults = { "FFFFFF", "000000", "EEECE1", "1F497D", "4F81BD", "C0504D", "9BBB59", "8064A2", "4BACC6", "F79646", "0000FF", "800080" };
        for (int i = 0; i < 12; i++) _themeColors[i] = defaults[i];
        var theme = _pkg.Has("xl/theme/theme1.xml") ? _pkg.Xml("xl/theme/theme1.xml") : null;
        var scheme = theme?.First("clrScheme");
        if (scheme == null) return;
        for (int i = 0; i < names.Length; i++)
        {
            var el = scheme.Kids(names[i]).FirstOrDefault()?.Elements().FirstOrDefault();
            var v = el?.A("val") is { Length: 6 } rgb && el.Name.LocalName == "srgbClr" ? rgb : el?.A("lastClr");
            if (!string.IsNullOrEmpty(v)) _themeColors[i] = v!.ToUpperInvariant();
        }
    }

    static (double h, double l, double s) ToHls(int r, int g, int b)
    {
        double rf = r / 255.0, gf = g / 255.0, bf = b / 255.0, max = Math.Max(rf, Math.Max(gf, bf)), min = Math.Min(rf, Math.Min(gf, bf));
        double l = (max + min) / 2, h = 0, s = 0, d = max - min;
        if (d > 1e-9)
        {
            s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            if (max == rf) h = (gf - bf) / d + (gf < bf ? 6 : 0);
            else if (max == gf) h = (bf - rf) / d + 2;
            else h = (rf - gf) / d + 4;
            h /= 6;
        }
        return (h, l, s);
    }

    static string FromHls(double h, double l, double s)
    {
        double q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
        double Hue(double t) { if (t < 0) t += 1; if (t > 1) t -= 1; return t < 1.0 / 6 ? p + (q - p) * 6 * t : t < 0.5 ? q : t < 2.0 / 3 ? p + (q - p) * (2.0 / 3 - t) * 6 : p; }
        double r = s == 0 ? l : Hue(h + 1.0 / 3), g = s == 0 ? l : Hue(h), b = s == 0 ? l : Hue(h - 1.0 / 3);
        return $"{(int)Math.Round(r * 255):X2}{(int)Math.Round(g * 255):X2}{(int)Math.Round(b * 255):X2}";
    }

    static string Tint(string rgb, double tint)
    {
        if (Math.Abs(tint) < 1e-9) return rgb;
        var (h, l, s) = ToHls(Convert.ToInt32(rgb.Substring(0, 2), 16), Convert.ToInt32(rgb.Substring(2, 2), 16), Convert.ToInt32(rgb.Substring(4, 2), 16));
        l = tint < 0 ? l * (1 + tint) : l * (1 - tint) + tint;
        return FromHls(h, Math.Clamp(l, 0, 1), s);
    }

    string? ResolveColor(XElement? c)
    {
        if (c == null) return null;
        if (c.A("auto") == "1") return null;
        double tint = double.TryParse(c.A("tint"), NumberStyles.Float, CultureInfo.InvariantCulture, out var t) ? t : 0;
        if (c.A("rgb") is { Length: >= 6 } rgb) return rgb.Substring(rgb.Length - 6).ToUpperInvariant();
        if (int.TryParse(c.A("theme"), out var th) && th >= 0 && th < 12 && _themeColors[th] != null) return Tint(_themeColors[th]!, tint);
        if (int.TryParse(c.A("indexed"), out var ix))
        {
            if (_indexedOverride != null && ix < _indexedOverride.Length && _indexedOverride[ix] != null) return _indexedOverride[ix];
            if (ix == 64) return "000000";
            if (ix == 65) return "FFFFFF";
            if (ix >= 0 && ix < Indexed.Length) return Indexed[ix];
        }
        return null;
    }

    static string Cap(string? s) => string.IsNullOrEmpty(s) ? "" : char.ToUpperInvariant(s[0]) + s.Substring(1);
    static bool Flag(XElement? e) => e != null && (e.A("val") is null || e.A("val") is "1" or "true");

    void LoadStyles()
    {
        var doc = _pkg.Has("xl/styles.xml") ? _pkg.Xml("xl/styles.xml") : null;
        var root = doc?.Root;
        if (root == null) { _xfs.Add(new XStyle()); return; }

        var ic = root.Kids("colors").FirstOrDefault()?.Kids("indexedColors").FirstOrDefault();
        if (ic != null)
        {
            _indexedOverride = ic.Kids("rgbColor").Select(x => x.A("rgb") is { Length: >= 6 } v ? v.Substring(v.Length - 6).ToUpperInvariant() : null).ToArray();
        }
        foreach (var nf in root.Kids("numFmts").SelectMany(x => x.Kids("numFmt")))
            if (int.TryParse(nf.A("numFmtId"), out var id)) _customFmts[id] = nf.A("formatCode") ?? "General";

        var fonts = root.Kids("fonts").SelectMany(x => x.Kids("font")).ToList();
        var fills = root.Kids("fills").SelectMany(x => x.Kids("fill")).ToList();
        var borders = root.Kids("borders").SelectMany(x => x.Kids("border")).ToList();
        var cellStyles = root.Kids("cellStyles").SelectMany(x => x.Kids("cellStyle")).ToList();
        var xfs = root.Kids("cellXfs").SelectMany(x => x.Kids("xf")).ToList();

        string BorderOf(XElement? b, string side)
        {
            var st = b?.Kids(side).FirstOrDefault()?.A("style");
            return string.IsNullOrEmpty(st) ? "None" : Cap(st);
        }

        foreach (var xf in xfs)
        {
            var s = new XStyle();
            if (int.TryParse(xf.A("numFmtId"), out var nid)) { s.NumFmtId = nid; s.NumberFormat = _customFmts.TryGetValue(nid, out var code) ? code : Grader.BuiltInFormat(nid); }
            if (int.TryParse(xf.A("fontId"), out var fid) && fid >= 0 && fid < fonts.Count)
            {
                var f = fonts[fid];
                s.Bold = Flag(f.Kids("b").FirstOrDefault());
                s.Italic = Flag(f.Kids("i").FirstOrDefault());
                s.Strikethrough = Flag(f.Kids("strike").FirstOrDefault());
                var u = f.Kids("u").FirstOrDefault();
                s.Underline = u != null && !string.Equals(u.A("val"), "none", StringComparison.OrdinalIgnoreCase);
                s.FontName = f.Kids("name").FirstOrDefault()?.A("val") ?? "Calibri";
                if (double.TryParse(f.Kids("sz").FirstOrDefault()?.A("val"), NumberStyles.Float, CultureInfo.InvariantCulture, out var sz)) s.FontSize = sz;
                s.FontColor = ResolveColor(f.Kids("color").FirstOrDefault());
            }
            if (int.TryParse(xf.A("fillId"), out var flid) && flid >= 0 && flid < fills.Count)
            {
                var pf = fills[flid].Kids("patternFill").FirstOrDefault();
                if (string.Equals(pf?.A("patternType"), "solid", StringComparison.OrdinalIgnoreCase))
                {
                    s.FillSolid = true;
                    s.FillColor = ResolveColor(pf!.Kids("fgColor").FirstOrDefault()) ?? ResolveColor(pf.Kids("bgColor").FirstOrDefault());
                }
            }
            if (int.TryParse(xf.A("borderId"), out var bid) && bid >= 0 && bid < borders.Count)
            {
                var b = borders[bid];
                s.BorderTop = BorderOf(b, "top"); s.BorderBottom = BorderOf(b, "bottom"); s.BorderLeft = BorderOf(b, "left"); s.BorderRight = BorderOf(b, "right");
            }
            var al = xf.Kids("alignment").FirstOrDefault();
            if (al != null)
            {
                s.Horizontal = al.A("horizontal") is { Length: > 0 } h ? Cap(h) : "General";
                s.Vertical = al.A("vertical") is { Length: > 0 } v ? Cap(v) : "Bottom";
                s.Wrap = al.A("wrapText") is "1" or "true";
                if (int.TryParse(al.A("indent"), out var ind)) s.Indent = ind;
                if (int.TryParse(al.A("textRotation"), out var rot)) s.Rotation = rot;
            }
            var pr = xf.Kids("protection").FirstOrDefault();
            if (pr != null) { s.Locked = pr.A("locked") is not ("0" or "false"); s.HiddenFormula = pr.A("hidden") is "1" or "true"; }
            if (int.TryParse(xf.A("xfId"), out var xid))
            {
                var cs = cellStyles.FirstOrDefault(x => x.A("xfId") == xid.ToString());
                s.StyleName = cs?.A("name") ?? "Normal";
            }
            _xfs.Add(s);
        }
        if (_xfs.Count == 0) _xfs.Add(new XStyle());
    }

    // ------------------------------------------------------------------ shared strings
    List<string> Shared()
    {
        if (_shared != null) return _shared;
        _shared = new List<string>();
        var doc = _pkg.Has("xl/sharedStrings.xml") ? _pkg.Xml("xl/sharedStrings.xml") : null;
        if (doc?.Root == null) return _shared;
        foreach (var si in doc.Root.Elements().Where(e => e.Name.LocalName == "si"))
            _shared.Add(string.Concat(si.Descendants().Where(x => x.Name.LocalName == "t" && x.Ancestors().All(a => a.Name.LocalName != "rPh")).Select(x => x.Value)));
        return _shared;
    }

    // ------------------------------------------------------------------ sheet
    sealed record SharedF(int Row, int Col, string Text);

    void LoadSheet(XSheet sh, SheetInfo info)
    {
        var doc = _pkg.Xml(info.Path);
        var root = doc?.Root;
        if (root == null) return;

        foreach (var col in root.Kids("cols").SelectMany(x => x.Kids("col")))
            if (int.TryParse(col.A("min"), out var mn) && int.TryParse(col.A("max"), out var mx) && int.TryParse(col.A("style"), out var st)) sh.AddColStyle(mn, mx, st);

        var shared = new Dictionary<string, SharedF>();
        var sd = root.Kids("sheetData").FirstOrDefault();
        if (sd != null)
            foreach (var row in sd.Kids("row"))
            {
                if (int.TryParse(row.A("r"), out var rr) && row.A("customFormat") is "1" or "true" && int.TryParse(row.A("s"), out var rs)) sh.AddRowStyle(rr, rs);
                foreach (var c in row.Kids("c"))
                {
                    var r = c.A("r");
                    if (r == null || !Addr.TryParse(r, out var col, out var rw)) continue;
                    var cell = new XCell { Sheet = sh, Row = rw, Col = col };
                    cell.Style = StyleOf(int.TryParse(c.A("s"), out var si) ? si : 0);

                    var f = c.Kids("f").FirstOrDefault();
                    if (f != null)
                    {
                        var ft = f.Value;
                        var t = f.A("t");
                        var sid = f.A("si");
                        if (t == "shared" && sid != null)
                        {
                            if (!string.IsNullOrEmpty(ft)) { shared[sid] = new SharedF(rw, col, ft); cell.Formula = ft; }
                            else if (shared.TryGetValue(sid, out var m)) cell.Formula = ShiftFormula(m.Text, rw - m.Row, col - m.Col);
                            else cell.Formula = "";
                        }
                        else cell.Formula = ft;
                    }

                    var v = c.Kids("v").FirstOrDefault()?.Value;
                    var type = c.A("t");
                    switch (type)
                    {
                        case "s":
                            if (int.TryParse(v, out var idx) && idx >= 0 && idx < Shared().Count) { cell.Kind = CellKind.Text; cell.Text = Shared()[idx]; }
                            break;
                        case "str": cell.Kind = CellKind.Text; cell.Text = v ?? ""; break;
                        case "inlineStr": cell.Kind = CellKind.Text; cell.Text = string.Concat(c.Kids("is").SelectMany(x => x.Descendants().Where(y => y.Name.LocalName == "t")).Select(y => y.Value)); break;
                        case "b": cell.Kind = CellKind.Boolean; cell.Bool = v is "1" or "true"; break;
                        case "e": cell.Kind = CellKind.Error; cell.Text = v ?? "#VALUE!"; break;
                        case "d":
                            if (DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)) { cell.Kind = CellKind.Number; cell.Number = dt.ToOADate(); }
                            break;
                        default:
                            if (!string.IsNullOrEmpty(v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) { cell.Kind = CellKind.Number; cell.Number = d; }
                            break;
                    }
                    sh.Add(cell);
                }
            }

        foreach (var mc in root.Kids("mergeCells").SelectMany(x => x.Kids("mergeCell")))
            if (mc.A("ref") is { Length: > 0 } rf) sh.AddMerge(rf);
    }

    // ------------------------------------------------------------------ dịch công thức (shared formula)
    static readonly Regex CellRef = new(@"(?<![A-Za-z0-9_\.])(\$?)([A-Za-z]{1,3})(\$?)(\d+)(?![A-Za-z0-9_\(])", RegexOptions.Compiled);
    static readonly Regex ColRange = new(@"(?<![A-Za-z0-9_\.\$])(\$?)([A-Za-z]{1,3}):(\$?)([A-Za-z]{1,3})(?![A-Za-z0-9_\(])", RegexOptions.Compiled);
    static readonly Regex RowRange = new(@"(?<![A-Za-z0-9_\.\$])(\$?)(\d+):(\$?)(\d+)(?![A-Za-z0-9_\(\.])", RegexOptions.Compiled);

    /// <summary>Dịch các tham chiếu tương đối của công thức đi (dr, dc) - dùng để bung shared formula.</summary>
    public static string ShiftFormula(string f, int dr, int dc)
    {
        if (dr == 0 && dc == 0) return f;
        var sb = new StringBuilder();
        int i = 0;
        while (i < f.Length)
        {
            char ch = f[i];
            if (ch == '"' || ch == '\'')
            {
                int j = i + 1;
                while (j < f.Length) { if (f[j] == ch) { if (j + 1 < f.Length && f[j + 1] == ch) { j += 2; continue; } break; } j++; }
                sb.Append(f, i, Math.Min(j + 1, f.Length) - i);
                i = j + 1;
                continue;
            }
            if (ch == '[')     // tham chiếu có cấu trúc Table1[Col2], [@Col] ...: không dịch
            {
                int depth = 0, j2 = i;
                for (; j2 < f.Length; j2++) { if (f[j2] == '[') depth++; else if (f[j2] == ']' && --depth == 0) break; }
                sb.Append(f, i, Math.Min(j2 + 1, f.Length) - i);
                i = j2 + 1;
                continue;
            }
            int k = i;
            while (k < f.Length && f[k] != '"' && f[k] != '\'' && f[k] != '[') k++;
            sb.Append(ShiftSegment(f.Substring(i, k - i), dr, dc));
            i = k;
        }
        return sb.ToString();
    }

    static string ShiftSegment(string s, int dr, int dc)
    {
        string ShiftCol(string col, bool abs) { if (abs) return col; int n = Addr.ColIndex(col.ToUpperInvariant()) + dc; return n >= 1 && n <= 16384 ? Addr.ColName(n) : "#REF!"; }
        int ShiftRow(int row, bool abs) => abs ? row : row + dr;
        s = ColRange.Replace(s, m => (Addr.ColIndex(m.Groups[2].Value.ToUpperInvariant()) > 16384 ? m.Value : m.Groups[1].Value + ShiftCol(m.Groups[2].Value, m.Groups[1].Length > 0) + ":" + m.Groups[3].Value + ShiftCol(m.Groups[4].Value, m.Groups[3].Length > 0)));
        s = RowRange.Replace(s, m => m.Groups[1].Value + ShiftRow(int.Parse(m.Groups[2].Value), m.Groups[1].Length > 0) + ":" + m.Groups[3].Value + ShiftRow(int.Parse(m.Groups[4].Value), m.Groups[3].Length > 0));
        s = CellRef.Replace(s, m =>
        {
            if (Addr.ColIndex(m.Groups[2].Value.ToUpperInvariant()) > 16384) return m.Value;
            int row = ShiftRow(int.Parse(m.Groups[4].Value), m.Groups[3].Length > 0);
            return m.Groups[1].Value + ShiftCol(m.Groups[2].Value, m.Groups[1].Length > 0) + m.Groups[3].Value + (row >= 1 ? row.ToString() : "#REF!");
        });
        return s;
    }
}
