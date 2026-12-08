using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace ExamEngine;

/// <summary>
/// Bổ sung vào file .xlsx đã dựng (bằng XlsxWriter) những thứ cần ghi trực tiếp XML: chart, conditional formatting,
/// data validation, hyperlink, note, ảnh, thiết lập in, defined name, bảo vệ sheet, ẩn/nhóm hàng cột, document properties.
/// Ghi trực tiếp XML theo đúng thứ tự phần tử của OOXML.
/// </summary>
public static class WorkbookDecorator
{
    static readonly XNamespace M = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    static readonly XNamespace PR = "http://schemas.openxmlformats.org/package/2006/relationships";
    static readonly XNamespace CT = "http://schemas.openxmlformats.org/package/2006/content-types";

    const string RelDrawing = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/drawing";
    const string RelChart = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/chart";
    const string RelImage = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    const string RelHyperlink = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";
    const string RelComments = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/comments";
    const string RelVml = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/vmlDrawing";

    // ============================================================ gói OOXML trong bộ nhớ
    sealed class MemPackage
    {
        readonly Dictionary<string, byte[]> _bytes = new(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, XDocument> _xml = new(StringComparer.OrdinalIgnoreCase);
        readonly List<string> _order = new();

        public MemPackage(string path)
        {
            using var z = ZipFile.OpenRead(path);
            foreach (var e in z.Entries)
            {
                if (e.FullName.EndsWith("/")) continue;
                using var s = e.Open();
                using var ms = new MemoryStream();
                s.CopyTo(ms);
                Put(e.FullName, ms.ToArray());
            }
        }

        public bool Has(string n) => _bytes.ContainsKey(n);
        public void Put(string n, byte[] data) { if (!_bytes.ContainsKey(n)) _order.Add(n); _bytes[n] = data; _xml.Remove(n); }
        public void PutText(string n, string text) => Put(n, new UTF8Encoding(false).GetBytes(text));

        public XDocument Xml(string n)
        {
            if (_xml.TryGetValue(n, out var d)) return d;
            using var ms = new MemoryStream(_bytes[n]);
            return _xml[n] = XDocument.Load(ms);
        }

        public void PutXml(string n, XDocument d)
        {
            if (!_bytes.ContainsKey(n)) { _order.Add(n); _bytes[n] = Array.Empty<byte>(); }
            _xml[n] = d;
        }

        public string NextName(string prefix, string ext)
        {
            int i = 1;
            while (Has($"{prefix}{i}{ext}")) i++;
            return $"{prefix}{i}{ext}";
        }

        static string RelsPath(string part)
        {
            var dir = part.Contains('/') ? part.Substring(0, part.LastIndexOf('/') + 1) : "";
            return dir + "_rels/" + part.Substring(part.LastIndexOf('/') + 1) + ".rels";
        }

        public string AddRel(string ownerPart, string type, string target, bool external = false)
        {
            var rp = RelsPath(ownerPart);
            XDocument doc;
            if (Has(rp)) doc = Xml(rp);
            else { doc = new XDocument(new XElement(PR + "Relationships")); PutXml(rp, doc); }
            int max = 0;
            foreach (var e in doc.Root!.Elements())
            {
                var id = (string?)e.Attribute("Id") ?? "";
                if (id.StartsWith("rId") && int.TryParse(id.Substring(3), out var n)) max = Math.Max(max, n);
            }
            var rid = "rId" + (max + 1);
            var el = new XElement(PR + "Relationship", new XAttribute("Id", rid), new XAttribute("Type", type), new XAttribute("Target", target));
            if (external) el.Add(new XAttribute("TargetMode", "External"));
            doc.Root.Add(el);
            return rid;
        }

        public void Override(string part, string contentType)
        {
            var doc = Xml("[Content_Types].xml");
            var pn = "/" + part;
            if (!doc.Root!.Elements(CT + "Override").Any(e => string.Equals((string?)e.Attribute("PartName"), pn, StringComparison.OrdinalIgnoreCase)))
                doc.Root.Add(new XElement(CT + "Override", new XAttribute("PartName", pn), new XAttribute("ContentType", contentType)));
        }

        public void Default(string ext, string contentType)
        {
            var doc = Xml("[Content_Types].xml");
            if (!doc.Root!.Elements(CT + "Default").Any(e => string.Equals((string?)e.Attribute("Extension"), ext, StringComparison.OrdinalIgnoreCase)))
                doc.Root.AddFirst(new XElement(CT + "Default", new XAttribute("Extension", ext), new XAttribute("ContentType", contentType)));
        }

        public string? SheetPart(string name)
        {
            var wb = Xml("xl/workbook.xml");
            var sh = wb.Root!.Element(M + "sheets")?.Elements(M + "sheet").FirstOrDefault(s => string.Equals((string?)s.Attribute("name"), name, StringComparison.OrdinalIgnoreCase));
            var rid = (string?)sh?.Attribute(R + "id");
            if (rid == null) return null;
            var rel = Xml("xl/_rels/workbook.xml.rels").Root!.Elements().FirstOrDefault(e => (string?)e.Attribute("Id") == rid);
            var t = (string?)rel?.Attribute("Target");
            if (t == null) return null;
            return t.StartsWith("/") ? t.TrimStart('/') : "xl/" + t;
        }

        public int SheetIndex(string name) =>
            Xml("xl/workbook.xml").Root!.Element(M + "sheets")!.Elements(M + "sheet").ToList()
                .FindIndex(s => string.Equals((string?)s.Attribute("name"), name, StringComparison.OrdinalIgnoreCase));

        public void Save(string path)
        {
            var tmp = path + ".tmp";
            using (var fs = File.Create(tmp))
            using (var z = new ZipArchive(fs, ZipArchiveMode.Create))
                foreach (var n in _order)
                {
                    byte[] data;
                    if (_xml.TryGetValue(n, out var d))
                    {
                        using var ms = new MemoryStream();
                        using (var w = XmlWriter.Create(ms, new XmlWriterSettings { Encoding = new UTF8Encoding(false) })) d.Save(w);
                        data = ms.ToArray();
                    }
                    else data = _bytes[n];
                    var entry = z.CreateEntry(n, CompressionLevel.Optimal);
                    using var es = entry.Open();
                    es.Write(data, 0, data.Length);
                }
            File.Move(tmp, path, true);
        }
    }

    // ============================================================ điểm vào
    public static bool NeedsWork(WorkbookSpec spec) =>
        spec.Names is { Count: > 0 } || spec.Properties != null || spec.Sheets.Any(s =>
            s.RowHeights is { Count: > 0 } || s.HiddenRows is { Count: > 0 } || s.HiddenColumns is { Count: > 0 } || s.OutlineRows is { Count: > 0 } || s.OutlineColumns is { Count: > 0 } ||
            s.Zoom != null || s.ShowGridlines != null || s.ShowFormulas != null || s.Protect == true || s.ProtectedRanges is { Count: > 0 } ||
            s.ConditionalFormats is { Count: > 0 } || s.Validations is { Count: > 0 } || s.Hyperlinks is { Count: > 0 } || s.Comments is { Count: > 0 } ||
            s.Page != null || s.Charts is { Count: > 0 } || s.Images is { Count: > 0 });

    public static void Apply(string path, WorkbookSpec spec, IEnumerable<FileSpec>? files)
    {
        if (!NeedsWork(spec)) return;
        var pk = new MemPackage(path);
        var defNames = new List<XElement>();          // định nghĩa name cần thêm vào workbook.xml
        var fileMap = (files ?? Enumerable.Empty<FileSpec>()).ToDictionary(f => f.Name, f => f, StringComparer.OrdinalIgnoreCase);
        int vmlSeq = 0;

        foreach (var sh in spec.Sheets)
        {
            var part = pk.SheetPart(sh.Name) ?? throw new InvalidDataException("Không tìm thấy sheet trong file: " + sh.Name);
            int sheetIdx = pk.SheetIndex(sh.Name);
            var doc = pk.Xml(part);
            var ws = doc.Root!;

            ApplyView(ws, sh);
            ApplyRowsAndCols(ws, sh);
            if (sh.Protect == true || sh.ProtectedRanges is { Count: > 0 }) ApplyProtection(ws, sh);
            if (sh.ConditionalFormats is { Count: > 0 }) ApplyConditional(pk, ws, sh);
            if (sh.Validations is { Count: > 0 }) ApplyValidations(ws, sh);
            if (sh.Hyperlinks is { Count: > 0 }) ApplyHyperlinks(pk, part, ws, sh);
            if (sh.Page != null) ApplyPage(ws, sh, sheetIdx, defNames);
            if (sh.Comments is { Count: > 0 }) ApplyComments(pk, part, ws, sh, ++vmlSeq);
            if ((sh.Charts is { Count: > 0 }) || (sh.Images is { Count: > 0 })) ApplyDrawing(pk, part, ws, sh, fileMap);
        }

        if (spec.Names is { Count: > 0 })
            foreach (var n in spec.Names)
            {
                var el = new XElement(M + "definedName", new XAttribute("name", n.Name), n.Ref.TrimStart('='));
                if (!string.IsNullOrWhiteSpace(n.Scope))
                {
                    int i = pk.SheetIndex(n.Scope!);
                    if (i >= 0) el.Add(new XAttribute("localSheetId", i));
                }
                defNames.Add(el);
            }
        if (defNames.Count > 0) AddDefinedNames(pk, defNames);
        if (spec.Properties != null) ApplyProperties(pk, spec.Properties);
        pk.Save(path);
    }

    // ============================================================ thứ tự phần tử của worksheet
    static readonly string[] SheetOrder =
    {
        "sheetPr", "dimension", "sheetViews", "sheetFormatPr", "cols", "sheetData", "sheetCalcPr", "sheetProtection", "protectedRanges", "scenarios", "autoFilter", "sortState",
        "dataConsolidate", "customSheetViews", "mergeCells", "phoneticPr", "conditionalFormatting", "dataValidations", "hyperlinks", "printOptions", "pageMargins", "pageSetup",
        "headerFooter", "rowBreaks", "colBreaks", "customProperties", "cellWatches", "ignoredErrors", "smartTags", "drawing", "legacyDrawing", "legacyDrawingHF", "picture",
        "oleObjects", "controls", "webPublishItems", "tableParts", "extLst"
    };

    static void Place(XElement ws, XElement el, bool replaceSame = true)
    {
        var name = el.Name.LocalName;
        if (replaceSame) ws.Elements(M + name).ToList().ForEach(x => x.Remove());
        int order = Array.IndexOf(SheetOrder, name);
        var after = ws.Elements().FirstOrDefault(c => Array.IndexOf(SheetOrder, c.Name.LocalName) > order);
        if (after != null) after.AddBeforeSelf(el); else ws.Add(el);
    }

    static string Rgb(string c) => "FF" + c.TrimStart('#').ToUpperInvariant();

    static (int col, int row) Cell(string a)
    {
        if (!Addr.TryParse(a.Replace("$", ""), out var c, out var r)) throw new InvalidDataException("Địa chỉ ô không hợp lệ: " + a);
        return (c, r);
    }

    // ============================================================ view
    static void ApplyView(XElement ws, SheetSpec sh)
    {
        if (sh.Zoom == null && sh.ShowGridlines == null && sh.ShowFormulas == null) return;
        var views = ws.Element(M + "sheetViews");
        if (views == null) { views = new XElement(M + "sheetViews", new XElement(M + "sheetView", new XAttribute("workbookViewId", 0))); Place(ws, views); }
        var v = views.Elements(M + "sheetView").First();
        if (sh.Zoom != null) { v.SetAttributeValue("zoomScale", sh.Zoom); v.SetAttributeValue("zoomScaleNormal", sh.Zoom); }
        if (sh.ShowGridlines != null) v.SetAttributeValue("showGridLines", sh.ShowGridlines == true ? "1" : "0");
        if (sh.ShowFormulas != null) v.SetAttributeValue("showFormulas", sh.ShowFormulas == true ? "1" : "0");
    }

    // ============================================================ hàng / cột
    static XElement GetRow(XElement sheetData, int r)
    {
        foreach (var row in sheetData.Elements(M + "row"))
        {
            int cur = (int?)row.Attribute("r") ?? 0;
            if (cur == r) return row;
            if (cur > r) { var n = new XElement(M + "row", new XAttribute("r", r)); row.AddBeforeSelf(n); return n; }
        }
        var created = new XElement(M + "row", new XAttribute("r", r));
        sheetData.Add(created);
        return created;
    }

    static (int a, int b) ParseSpan(string range, bool columns)
    {
        var parts = range.Split(':');
        int Conv(string s) => columns ? Addr.ColIndex(s.Trim()) : int.Parse(s.Trim());
        int a = Conv(parts[0]), b = parts.Length > 1 ? Conv(parts[1]) : a;
        return (Math.Min(a, b), Math.Max(a, b));
    }

    static void ApplyRowsAndCols(XElement ws, SheetSpec sh)
    {
        bool rows = sh.RowHeights is { Count: > 0 } || sh.HiddenRows is { Count: > 0 } || sh.OutlineRows is { Count: > 0 };
        bool cols = sh.HiddenColumns is { Count: > 0 } || sh.OutlineColumns is { Count: > 0 };
        if (!rows && !cols) return;
        int maxRowLevel = 0, maxColLevel = 0;

        if (rows)
        {
            var sd = ws.Element(M + "sheetData") ?? throw new InvalidDataException("Sheet không có sheetData.");
            if (sh.RowHeights != null)
                foreach (var kv in sh.RowHeights)
                {
                    var row = GetRow(sd, int.Parse(kv.Key));
                    row.SetAttributeValue("ht", kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    row.SetAttributeValue("customHeight", "1");
                }
            if (sh.HiddenRows != null) foreach (var r in sh.HiddenRows) GetRow(sd, r).SetAttributeValue("hidden", "1");
            if (sh.OutlineRows != null)
                foreach (var o in sh.OutlineRows)
                {
                    var (a, b) = ParseSpan(o.Range, false);
                    for (int r = a; r <= b; r++) GetRow(sd, r).SetAttributeValue("outlineLevel", o.Level);
                    maxRowLevel = Math.Max(maxRowLevel, o.Level);
                }
        }

        if (cols)
        {
            var map = new SortedDictionary<int, SortedDictionary<string, string>>();
            var existing = ws.Element(M + "cols");
            if (existing != null)
                foreach (var c in existing.Elements(M + "col"))
                {
                    int min = (int?)c.Attribute("min") ?? 1, max = Math.Min((int?)c.Attribute("max") ?? min, min + 300);
                    var attrs = new SortedDictionary<string, string>(c.Attributes().Where(a => a.Name.LocalName is not ("min" or "max")).ToDictionary(a => a.Name.LocalName, a => a.Value));
                    for (int i = min; i <= max; i++) map[i] = new SortedDictionary<string, string>(attrs);
                }
            SortedDictionary<string, string> Get(int i) => map.TryGetValue(i, out var d) ? d : map[i] = new SortedDictionary<string, string>();
            if (sh.HiddenColumns != null) foreach (var c in sh.HiddenColumns) Get(Addr.ColIndex(c))["hidden"] = "1";
            if (sh.OutlineColumns != null)
                foreach (var o in sh.OutlineColumns)
                {
                    var (a, b) = ParseSpan(o.Range, true);
                    for (int i = a; i <= b; i++) Get(i)["outlineLevel"] = o.Level.ToString();
                    maxColLevel = Math.Max(maxColLevel, o.Level);
                }
            var colsEl = new XElement(M + "cols");
            int? runStart = null, prev = null; string? sig = null; SortedDictionary<string, string>? runAttrs = null;
            void Flush()
            {
                if (runStart == null) return;
                var el = new XElement(M + "col", new XAttribute("min", runStart), new XAttribute("max", prev!));
                if (!runAttrs!.ContainsKey("width")) runAttrs["width"] = "9.140625";
                foreach (var kv in runAttrs) el.Add(new XAttribute(kv.Key, kv.Value));
                colsEl.Add(el);
            }
            foreach (var kv in map)
            {
                var s = string.Join(";", kv.Value.Select(x => x.Key + "=" + x.Value));
                if (runStart != null && prev == kv.Key - 1 && s == sig) { prev = kv.Key; continue; }
                Flush();
                runStart = kv.Key; prev = kv.Key; sig = s; runAttrs = kv.Value;
            }
            Flush();
            Place(ws, colsEl);
        }

        if (maxRowLevel > 0 || maxColLevel > 0)
        {
            var fp = ws.Element(M + "sheetFormatPr");
            if (fp == null) { fp = new XElement(M + "sheetFormatPr", new XAttribute("defaultRowHeight", "15")); Place(ws, fp); }
            if (maxRowLevel > 0) fp.SetAttributeValue("outlineLevelRow", maxRowLevel);
            if (maxColLevel > 0) fp.SetAttributeValue("outlineLevelCol", maxColLevel);
        }
    }

    // ============================================================ bảo vệ sheet
    static void ApplyProtection(XElement ws, SheetSpec sh)
    {
        if (sh.Protect == true)
            Place(ws, new XElement(M + "sheetProtection", new XAttribute("sheet", "1"), new XAttribute("objects", "1"), new XAttribute("scenarios", "1")));
        if (sh.ProtectedRanges is { Count: > 0 })
        {
            var pr = new XElement(M + "protectedRanges");
            foreach (var p in sh.ProtectedRanges) pr.Add(new XElement(M + "protectedRange", new XAttribute("sqref", p.Range), new XAttribute("name", p.Name)));
            Place(ws, pr);
        }
    }

    // ============================================================ conditional formatting
    static int AddDxf(MemPackage pk, ConditionalSpec c)
    {
        if (string.IsNullOrWhiteSpace(c.Fill) && string.IsNullOrWhiteSpace(c.FontColor) && c.Bold != true) return -1;
        var doc = pk.Xml("xl/styles.xml");
        var root = doc.Root!;
        var dxfs = root.Element(M + "dxfs");
        if (dxfs == null)
        {
            dxfs = new XElement(M + "dxfs", new XAttribute("count", 0));
            var anchor = root.Element(M + "tableStyles") ?? root.Element(M + "colors") ?? root.Element(M + "extLst");
            if (anchor != null) anchor.AddBeforeSelf(dxfs);
            else
            {
                var cs = root.Element(M + "cellStyles") ?? root.Element(M + "cellXfs");
                if (cs != null) cs.AddAfterSelf(dxfs); else root.Add(dxfs);
            }
        }
        var dxf = new XElement(M + "dxf");
        if (c.Bold == true || !string.IsNullOrWhiteSpace(c.FontColor))
        {
            var font = new XElement(M + "font");
            if (c.Bold == true) font.Add(new XElement(M + "b"));
            if (!string.IsNullOrWhiteSpace(c.FontColor)) font.Add(new XElement(M + "color", new XAttribute("rgb", Rgb(c.FontColor!))));
            dxf.Add(font);
        }
        if (!string.IsNullOrWhiteSpace(c.Fill))
            dxf.Add(new XElement(M + "fill", new XElement(M + "patternFill", new XElement(M + "bgColor", new XAttribute("rgb", Rgb(c.Fill!))))));
        int id = dxfs.Elements(M + "dxf").Count();
        dxfs.Add(dxf);
        dxfs.SetAttributeValue("count", id + 1);
        return id;
    }

    static XElement Cfvo(string type, string? val = null)
    {
        var e = new XElement(M + "cfvo", new XAttribute("type", type));
        if (val != null) e.Add(new XAttribute("val", val));
        return e;
    }

    static void ApplyConditional(MemPackage pk, XElement ws, SheetSpec sh)
    {
        int priority = 1;
        foreach (var c in sh.ConditionalFormats!)
        {
            var first = c.Range.Split(' ')[0].Split(':')[0];
            var rule = new XElement(M + "cfRule", new XAttribute("priority", priority++));
            var type = c.Type.Trim();
            switch (type.ToLowerInvariant())
            {
                case "cellis":
                    rule.SetAttributeValue("type", "cellIs");
                    rule.SetAttributeValue("operator", c.Operator ?? "greaterThan");
                    rule.Add(new XElement(M + "formula", (c.Formula ?? "0").TrimStart('=')));
                    if (!string.IsNullOrWhiteSpace(c.Formula2)) rule.Add(new XElement(M + "formula", c.Formula2!.TrimStart('=')));
                    break;
                case "expression":
                    rule.SetAttributeValue("type", "expression");
                    rule.Add(new XElement(M + "formula", (c.Formula ?? "TRUE").TrimStart('=')));
                    break;
                case "containstext":
                    rule.SetAttributeValue("type", "containsText");
                    rule.SetAttributeValue("operator", "containsText");
                    rule.SetAttributeValue("text", c.Text ?? "");
                    rule.Add(new XElement(M + "formula", $"NOT(ISERROR(SEARCH(\"{(c.Text ?? "").Replace("\"", "\"\"")}\",{first})))"));
                    break;
                case "duplicatevalues": rule.SetAttributeValue("type", "duplicateValues"); break;
                case "uniquevalues": rule.SetAttributeValue("type", "uniqueValues"); break;
                case "top10":
                    rule.SetAttributeValue("type", "top10");
                    rule.SetAttributeValue("rank", c.Rank ?? 10);
                    if (c.Percent == true) rule.SetAttributeValue("percent", "1");
                    if (c.Bottom == true) rule.SetAttributeValue("bottom", "1");
                    break;
                case "aboveaverage": rule.SetAttributeValue("type", "aboveAverage"); break;
                case "belowaverage": rule.SetAttributeValue("type", "aboveAverage"); rule.SetAttributeValue("aboveAverage", "0"); break;
                case "databar":
                    rule.SetAttributeValue("type", "dataBar");
                    rule.Add(new XElement(M + "dataBar", Cfvo("min"), Cfvo("max"), new XElement(M + "color", new XAttribute("rgb", Rgb(c.Colors is { Count: > 0 } ? c.Colors[0] : "638EC6")))));
                    break;
                case "colorscale":
                {
                    var cols = c.Colors is { Count: >= 2 } ? c.Colors : new List<string> { "F8696B", "FFEB84", "63BE7B" };
                    rule.SetAttributeValue("type", "colorScale");
                    var cs = new XElement(M + "colorScale");
                    if (cols.Count >= 3) { cs.Add(Cfvo("min"), Cfvo("percentile", "50"), Cfvo("max")); }
                    else { cs.Add(Cfvo("min"), Cfvo("max")); }
                    foreach (var col in cols.Take(3)) cs.Add(new XElement(M + "color", new XAttribute("rgb", Rgb(col))));
                    rule.Add(cs);
                    break;
                }
                case "iconset":
                {
                    var name = string.IsNullOrWhiteSpace(c.IconSet) ? "3TrafficLights1" : c.IconSet!;
                    int n = int.TryParse(name.Substring(0, 1), out var k) ? k : 3;
                    rule.SetAttributeValue("type", "iconSet");
                    var ic = new XElement(M + "iconSet", new XAttribute("iconSet", name));
                    for (int i = 0; i < n; i++) ic.Add(Cfvo("percent", (100 * i / n).ToString()));
                    rule.Add(ic);
                    break;
                }
                default: throw new InvalidDataException("Loại conditional format không hỗ trợ: " + c.Type);
            }
            if (type.ToLowerInvariant() is not ("databar" or "colorscale" or "iconset"))
            {
                int dxf = AddDxf(pk, c);
                if (dxf >= 0) rule.SetAttributeValue("dxfId", dxf);
            }
            // sắp xếp thuộc tính theo thứ tự thường gặp cho dễ đọc
            Place(ws, new XElement(M + "conditionalFormatting", new XAttribute("sqref", c.Range), rule), replaceSame: false);
        }
    }

    // ============================================================ data validation
    static void ApplyValidations(XElement ws, SheetSpec sh)
    {
        var dvs = new XElement(M + "dataValidations", new XAttribute("count", sh.Validations!.Count));
        foreach (var v in sh.Validations)
        {
            var type = v.Type.Trim();
            var el = new XElement(M + "dataValidation", new XAttribute("type", type), new XAttribute("sqref", v.Range));
            if (type != "list" && type != "custom") el.SetAttributeValue("operator", string.IsNullOrWhiteSpace(v.Operator) ? "between" : v.Operator);
            if (!string.IsNullOrWhiteSpace(v.ErrorStyle) && !v.ErrorStyle!.Equals("stop", StringComparison.OrdinalIgnoreCase)) el.SetAttributeValue("errorStyle", v.ErrorStyle!.ToLowerInvariant());
            if (v.AllowBlank != false) el.SetAttributeValue("allowBlank", "1");
            el.SetAttributeValue("showInputMessage", !string.IsNullOrWhiteSpace(v.Prompt) || !string.IsNullOrWhiteSpace(v.PromptTitle) ? "1" : "0");
            el.SetAttributeValue("showErrorMessage", "1");
            if (!string.IsNullOrWhiteSpace(v.ErrorTitle)) el.SetAttributeValue("errorTitle", v.ErrorTitle);
            if (!string.IsNullOrWhiteSpace(v.Error)) el.SetAttributeValue("error", v.Error);
            if (!string.IsNullOrWhiteSpace(v.PromptTitle)) el.SetAttributeValue("promptTitle", v.PromptTitle);
            if (!string.IsNullOrWhiteSpace(v.Prompt)) el.SetAttributeValue("prompt", v.Prompt);
            var f1 = v.Formula1 ?? "";
            if (type == "list" && !f1.StartsWith("=") && !f1.StartsWith("\"") && !Regex.IsMatch(f1, @"^\$?[A-Za-z]+\$?\d+(:\$?[A-Za-z]+\$?\d+)?$") && !f1.Contains('!')) f1 = "\"" + f1 + "\"";
            el.Add(new XElement(M + "formula1", f1.TrimStart('=')));
            if (!string.IsNullOrWhiteSpace(v.Formula2)) el.Add(new XElement(M + "formula2", v.Formula2!.TrimStart('=')));
            dvs.Add(el);
        }
        Place(ws, dvs);
    }

    // ============================================================ hyperlink
    static void ApplyHyperlinks(MemPackage pk, string sheetPart, XElement ws, SheetSpec sh)
    {
        var hl = new XElement(M + "hyperlinks");
        foreach (var h in sh.Hyperlinks!)
        {
            var el = new XElement(M + "hyperlink", new XAttribute("ref", h.Cell));
            if (!string.IsNullOrWhiteSpace(h.Url)) el.Add(new XAttribute(R + "id", pk.AddRel(sheetPart, RelHyperlink, h.Url!, external: true)));
            else if (!string.IsNullOrWhiteSpace(h.Location)) el.Add(new XAttribute("location", h.Location!));
            else throw new InvalidDataException($"Hyperlink {h.Cell} cần url hoặc location.");
            if (!string.IsNullOrWhiteSpace(h.Display)) el.Add(new XAttribute("display", h.Display!));
            if (!string.IsNullOrWhiteSpace(h.Tooltip)) el.Add(new XAttribute("tooltip", h.Tooltip!));
            hl.Add(el);
        }
        Place(ws, hl);
    }

    // ============================================================ thiết lập in
    static void ApplyPage(XElement ws, SheetSpec sh, int sheetIdx, List<XElement> defNames)
    {
        var p = sh.Page!;
        if (p.CenterHorizontally != null || p.CenterVertically != null || p.Gridlines != null)
        {
            var po = new XElement(M + "printOptions");
            if (p.CenterHorizontally == true) po.Add(new XAttribute("horizontalCentered", "1"));
            if (p.CenterVertically == true) po.Add(new XAttribute("verticalCentered", "1"));
            if (p.Gridlines == true) po.Add(new XAttribute("gridLines", "1"));
            if (po.HasAttributes) Place(ws, po);
        }
        if (!string.IsNullOrWhiteSpace(p.Margins))
        {
            var (l, t, h) = p.Margins!.Trim().ToLowerInvariant() switch { "wide" => (1.0, 1.0, 0.5), "narrow" => (0.25, 0.75, 0.3), _ => (0.7, 0.75, 0.3) };
            string F(double d) => d.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Place(ws, new XElement(M + "pageMargins", new XAttribute("left", F(l)), new XAttribute("right", F(l)), new XAttribute("top", F(t)), new XAttribute("bottom", F(t)), new XAttribute("header", F(h)), new XAttribute("footer", F(h))));
        }
        if (p.Orientation != null || p.PaperSize != null || p.Scale != null || p.FitToWidth != null || p.FitToHeight != null)
        {
            var ps = ws.Element(M + "pageSetup") ?? new XElement(M + "pageSetup");
            if (!string.IsNullOrWhiteSpace(p.Orientation)) ps.SetAttributeValue("orientation", p.Orientation!.ToLowerInvariant());
            if (!string.IsNullOrWhiteSpace(p.PaperSize))
            {
                var code = p.PaperSize!.Trim().ToLowerInvariant() switch { "letter" => 1, "legal" => 5, "executive" => 7, "a3" => 8, "a4" => 9, "a5" => 11, _ => 0 };
                if (code > 0) ps.SetAttributeValue("paperSize", code);
            }
            bool fit = p.FitToWidth != null || p.FitToHeight != null;
            if (fit)
            {
                ps.SetAttributeValue("fitToWidth", p.FitToWidth ?? 1);
                ps.SetAttributeValue("fitToHeight", p.FitToHeight ?? 1);
                ps.SetAttributeValue("scale", null);
                var sp = ws.Element(M + "sheetPr");
                if (sp == null) { sp = new XElement(M + "sheetPr"); Place(ws, sp); }
                var psp = sp.Element(M + "pageSetUpPr");
                if (psp == null) { psp = new XElement(M + "pageSetUpPr"); sp.Add(psp); }
                psp.SetAttributeValue("fitToPage", "1");
            }
            else if (p.Scale != null) ps.SetAttributeValue("scale", p.Scale);
            Place(ws, ps);
        }
        if (!string.IsNullOrWhiteSpace(p.Header) || !string.IsNullOrWhiteSpace(p.Footer))
        {
            static string Hf(string s) => s.Contains('&') ? s : "&C" + s;
            var hf = new XElement(M + "headerFooter");
            if (!string.IsNullOrWhiteSpace(p.Header)) hf.Add(new XElement(M + "oddHeader", Hf(p.Header!)));
            if (!string.IsNullOrWhiteSpace(p.Footer)) hf.Add(new XElement(M + "oddFooter", Hf(p.Footer!)));
            Place(ws, hf);
        }
        string Q() => "'" + sh.Name.Replace("'", "''") + "'";
        string AbsRange(string r)
        {
            var parts = r.Split(':').Select(x => Regex.Replace(x.Trim(), @"([A-Za-z]*)(\d*)", m => (m.Groups[1].Length > 0 ? "$" + m.Groups[1].Value : "") + (m.Groups[2].Length > 0 ? "$" + m.Groups[2].Value : ""))).ToArray();
            return string.Join(":", parts);
        }
        if (!string.IsNullOrWhiteSpace(p.PrintArea))
            defNames.Add(new XElement(M + "definedName", new XAttribute("name", "_xlnm.Print_Area"), new XAttribute("localSheetId", sheetIdx), $"{Q()}!{AbsRange(p.PrintArea!)}"));
        var titles = new List<string>();
        if (!string.IsNullOrWhiteSpace(p.TitleColumns)) titles.Add($"{Q()}!{AbsRange(p.TitleColumns!)}");
        if (!string.IsNullOrWhiteSpace(p.TitleRows)) titles.Add($"{Q()}!{AbsRange(p.TitleRows!)}");
        if (titles.Count > 0)
            defNames.Add(new XElement(M + "definedName", new XAttribute("name", "_xlnm.Print_Titles"), new XAttribute("localSheetId", sheetIdx), string.Join(",", titles)));
    }

    static void AddDefinedNames(MemPackage pk, List<XElement> names)
    {
        var doc = pk.Xml("xl/workbook.xml");
        var root = doc.Root!;
        var dn = root.Element(M + "definedNames");
        if (dn == null)
        {
            dn = new XElement(M + "definedNames");
            var anchor = root.Element(M + "calcPr") ?? root.Element(M + "oleSize") ?? root.Element(M + "customWorkbookViews") ?? root.Element(M + "pivotCaches") ?? root.Element(M + "extLst");
            if (anchor != null) anchor.AddBeforeSelf(dn); else root.Add(dn);
        }
        foreach (var n in names)
        {
            var key = (string?)n.Attribute("name") + "|" + (string?)n.Attribute("localSheetId");
            dn.Elements(M + "definedName").Where(e => (string?)e.Attribute("name") + "|" + (string?)e.Attribute("localSheetId") == key).ToList().ForEach(e => e.Remove());
            dn.Add(n);
        }
    }

    // ============================================================ note (comment)
    static void ApplyComments(MemPackage pk, string sheetPart, XElement ws, SheetSpec sh, int vmlSeq)
    {
        var authors = sh.Comments!.Select(c => string.IsNullOrWhiteSpace(c.Author) ? "Author" : c.Author!).Distinct().ToList();
        var commentList = new XElement(M + "commentList");
        foreach (var c in sh.Comments!)
        {
            var aid = authors.IndexOf(string.IsNullOrWhiteSpace(c.Author) ? "Author" : c.Author!);
            commentList.Add(new XElement(M + "comment", new XAttribute("ref", c.Cell), new XAttribute("authorId", aid),
                new XElement(M + "text", new XElement(M + "r", new XElement(M + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), c.Text)))));
        }
        var cdoc = new XDocument(new XElement(M + "comments", new XElement(M + "authors", authors.Select(a => new XElement(M + "author", a))), commentList));
        var cpart = pk.NextName("xl/comments", ".xml");
        pk.PutXml(cpart, cdoc);
        pk.Override(cpart, "application/vnd.openxmlformats-officedocument.spreadsheetml.comments+xml");
        pk.AddRel(sheetPart, RelComments, "/" + cpart);

        var sb = new StringBuilder();
        sb.Append("<xml xmlns:v=\"urn:schemas-microsoft-com:vml\" xmlns:o=\"urn:schemas-microsoft-com:office:office\" xmlns:x=\"urn:schemas-microsoft-com:office:excel\">");
        sb.Append("<o:shapelayout v:ext=\"edit\"><o:idmap v:ext=\"edit\" data=\"").Append(vmlSeq).Append("\"/></o:shapelayout>");
        sb.Append("<v:shapetype id=\"_x0000_t202\" coordsize=\"21600,21600\" o:spt=\"202\" path=\"m,l,21600r21600,l21600,xe\"><v:stroke joinstyle=\"miter\"/><v:path gradientshapeok=\"t\" o:connecttype=\"rect\"/></v:shapetype>");
        int n = 0;
        foreach (var c in sh.Comments!)
        {
            var (col, row) = Cell(c.Cell);
            sb.Append("<v:shape id=\"_x0000_s").Append(vmlSeq * 1024 + 1 + n++).Append("\" type=\"#_x0000_t202\" style=\"position:absolute;margin-left:80pt;margin-top:2pt;width:144pt;height:60pt;z-index:").Append(n)
              .Append(";visibility:hidden\" fillcolor=\"#ffffe1\" o:insetmode=\"auto\"><v:fill color2=\"#ffffe1\"/><v:shadow on=\"t\" color=\"black\" obscured=\"t\"/><v:path o:connecttype=\"none\"/>")
              .Append("<v:textbox style=\"mso-direction-alt:auto\"><div style=\"text-align:left\"></div></v:textbox><x:ClientData ObjectType=\"Note\"><x:MoveWithCells/><x:SizeWithCells/>")
              .Append("<x:Anchor>").Append(col).Append(", 15, ").Append(Math.Max(0, row - 2)).Append(", 10, ").Append(col + 2).Append(", 15, ").Append(row + 3).Append(", 4</x:Anchor>")
              .Append("<x:AutoFill>False</x:AutoFill><x:Row>").Append(row - 1).Append("</x:Row><x:Column>").Append(col - 1).Append("</x:Column></x:ClientData></v:shape>");
        }
        sb.Append("</xml>");
        var vpart = pk.NextName("xl/drawings/vmlDrawing", ".vml");
        pk.PutText(vpart, sb.ToString());
        pk.Default("vml", "application/vnd.openxmlformats-officedocument.vmlDrawing");
        var rid = pk.AddRel(sheetPart, RelVml, "/" + vpart);
        Place(ws, new XElement(M + "legacyDrawing", new XAttribute(R + "id", rid)));
    }

    // ============================================================ chart + ảnh (drawing)
    static XNamespace Xdr = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
    static XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    static XNamespace C = "http://schemas.openxmlformats.org/drawingml/2006/chart";

    static XElement AnchorFrom(int col, int row) => new(Xdr + "from", new XElement(Xdr + "col", col - 1), new XElement(Xdr + "colOff", 0), new XElement(Xdr + "row", row - 1), new XElement(Xdr + "rowOff", 0));

    static void ApplyDrawing(MemPackage pk, string sheetPart, XElement ws, SheetSpec sh, Dictionary<string, FileSpec> files)
    {
        var drawing = new XElement(Xdr + "wsDr", new XAttribute(XNamespace.Xmlns + "xdr", Xdr.NamespaceName), new XAttribute(XNamespace.Xmlns + "a", A.NamespaceName));
        var dpart = pk.NextName("xl/drawings/drawing", ".xml");
        pk.PutXml(dpart, new XDocument(drawing));
        pk.Override(dpart, "application/vnd.openxmlformats-officedocument.drawing+xml");
        int shapeId = 1;

        foreach (var ch in sh.Charts ?? new List<ChartSpec>())
        {
            var (col, row) = Cell(ch.Position);
            var xml = ChartXml.Build(ch, sh.Name);
            var cpart = pk.NextName("xl/charts/chart", ".xml");
            pk.PutText(cpart, xml);
            pk.Override(cpart, "application/vnd.openxmlformats-officedocument.drawingml.chart+xml");
            var rid = pk.AddRel(dpart, RelChart, "/" + cpart);
            shapeId++;
            drawing.Add(new XElement(Xdr + "twoCellAnchor", new XAttribute("editAs", "oneCell"),
                AnchorFrom(col, row),
                new XElement(Xdr + "to", new XElement(Xdr + "col", col - 1 + (ch.Cols ?? 8)), new XElement(Xdr + "colOff", 0), new XElement(Xdr + "row", row - 1 + (ch.Rows ?? 15)), new XElement(Xdr + "rowOff", 0)),
                new XElement(Xdr + "graphicFrame", new XAttribute("macro", ""),
                    new XElement(Xdr + "nvGraphicFramePr",
                        new XElement(Xdr + "cNvPr", new XAttribute("id", shapeId), new XAttribute("name", "Chart " + (shapeId - 1)), string.IsNullOrWhiteSpace(ch.AltText) ? null : new XAttribute("descr", ch.AltText)),
                        new XElement(Xdr + "cNvGraphicFramePr")),
                    new XElement(Xdr + "xfrm", new XElement(A + "off", new XAttribute("x", 0), new XAttribute("y", 0)), new XElement(A + "ext", new XAttribute("cx", 0), new XAttribute("cy", 0))),
                    new XElement(A + "graphic", new XElement(A + "graphicData", new XAttribute("uri", C.NamespaceName),
                        new XElement(C + "chart", new XAttribute(XNamespace.Xmlns + "c", C.NamespaceName), new XAttribute(XNamespace.Xmlns + "r", R.NamespaceName), new XAttribute(R + "id", rid))))),
                new XElement(Xdr + "clientData")));
        }

        foreach (var im in sh.Images ?? new List<ImageSpec>())
        {
            if (!files.TryGetValue(im.File, out var f) || string.IsNullOrEmpty(f.Base64)) throw new InvalidDataException($"Ảnh '{im.File}' chưa có trong tệp đính kèm (cần Base64).");
            var ext = Path.GetExtension(im.File).TrimStart('.').ToLowerInvariant();
            if (ext == "jpg") ext = "jpeg";
            pk.Default(ext, ext switch { "png" => "image/png", "jpeg" => "image/jpeg", "gif" => "image/gif", _ => throw new InvalidDataException("Chỉ hỗ trợ ảnh png, jpg, gif: " + im.File) });
            var mpart = pk.NextName("xl/media/image", "." + ext);
            pk.Put(mpart, Convert.FromBase64String(f.Base64!));
            var rid = pk.AddRel(dpart, RelImage, "/" + mpart);
            var (col, row) = Cell(im.Cell);
            long cx = (im.Width ?? 200) * 9525L, cy = (im.Height ?? 150) * 9525L;
            shapeId++;
            drawing.Add(new XElement(Xdr + "oneCellAnchor",
                AnchorFrom(col, row),
                new XElement(Xdr + "ext", new XAttribute("cx", cx), new XAttribute("cy", cy)),
                new XElement(Xdr + "pic",
                    new XElement(Xdr + "nvPicPr",
                        new XElement(Xdr + "cNvPr", new XAttribute("id", shapeId), new XAttribute("name", "Picture " + (shapeId - 1)), string.IsNullOrWhiteSpace(im.AltText) ? null : new XAttribute("descr", im.AltText)),
                        new XElement(Xdr + "cNvPicPr", new XElement(A + "picLocks", new XAttribute("noChangeAspect", "1")))),
                    new XElement(Xdr + "blipFill", new XElement(A + "blip", new XAttribute(XNamespace.Xmlns + "r", R.NamespaceName), new XAttribute(R + "embed", rid)), new XElement(A + "stretch", new XElement(A + "fillRect"))),
                    new XElement(Xdr + "spPr", new XElement(A + "xfrm", new XElement(A + "off", new XAttribute("x", 0), new XAttribute("y", 0)), new XElement(A + "ext", new XAttribute("cx", cx), new XAttribute("cy", cy))),
                        new XElement(A + "prstGeom", new XAttribute("prst", "rect"), new XElement(A + "avLst")))),
                new XElement(Xdr + "clientData")));
        }

        var drid = pk.AddRel(sheetPart, RelDrawing, "/" + dpart);
        Place(ws, new XElement(M + "drawing", new XAttribute(R + "id", drid)));
        if (ws.Attribute(XNamespace.Xmlns + "r") == null) ws.Add(new XAttribute(XNamespace.Xmlns + "r", R.NamespaceName));
    }

    // ============================================================ document properties
    static void ApplyProperties(MemPackage pk, PropsSpec p)
    {
        XNamespace cp = "http://schemas.openxmlformats.org/package/2006/metadata/core-properties";
        XNamespace dc = "http://purl.org/dc/elements/1.1/";
        const string core = "docProps/core.xml";
        XDocument doc;
        if (pk.Has(core)) doc = pk.Xml(core);
        else
        {
            doc = new XDocument(new XElement(cp + "coreProperties", new XAttribute(XNamespace.Xmlns + "cp", cp.NamespaceName), new XAttribute(XNamespace.Xmlns + "dc", dc.NamespaceName)));
            pk.PutXml(core, doc);
            pk.Override(core, "application/vnd.openxmlformats-package.core-properties+xml");
            pk.AddRel("", "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties", "docProps/core.xml");
        }
        void Set(XName name, string? v)
        {
            if (v == null) return;
            var e = doc.Root!.Element(name);
            if (e == null) { e = new XElement(name); doc.Root.Add(e); }
            e.Value = v;
        }
        Set(dc + "title", p.Title); Set(dc + "subject", p.Subject); Set(dc + "creator", p.Author); Set(cp + "keywords", p.Keywords);
        Set(cp + "category", p.Category); Set(dc + "description", p.Comments);
        if (p.Company != null && pk.Has("docProps/app.xml"))
        {
            var app = pk.Xml("docProps/app.xml");
            var ns = app.Root!.Name.Namespace;
            var e = app.Root.Element(ns + "Company");
            if (e == null) { e = new XElement(ns + "Company"); app.Root.Add(e); }
            e.Value = p.Company;
        }
    }

    // ============================================================ kiểm tra cú pháp spec (dùng cho ExamValidator)
    public static List<string> Validate(WorkbookSpec wb)
    {
        var errs = new List<string>();
        bool Cell(string a) => Addr.TryParse((a ?? "").Replace("$", ""), out _, out _);
        bool Rng(string a) => Addr.TryParseRange((a ?? "").Replace("$", ""), out _, out _, out _, out _) || Cell(a ?? "");
        var names = wb.Sheets.Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var sh in wb.Sheets)
        {
            var w = $"sheet '{sh.Name}'";
            foreach (var h in sh.HiddenColumns ?? new()) if (Addr.ColIndex(h) <= 0) errs.Add($"{w}: hiddenColumns '{h}' không hợp lệ.");
            foreach (var c in sh.ConditionalFormats ?? new())
            {
                if (!Rng(c.Range)) errs.Add($"{w}: conditionalFormats range '{c.Range}' không hợp lệ.");
                var ok = new[] { "cellis", "expression", "containstext", "duplicatevalues", "uniquevalues", "top10", "aboveaverage", "belowaverage", "databar", "colorscale", "iconset" };
                if (!ok.Contains(c.Type.Trim().ToLowerInvariant())) errs.Add($"{w}: conditional format type '{c.Type}' không hỗ trợ ({string.Join(", ", ok)}).");
                if (c.Type.Equals("containsText", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(c.Text)) errs.Add($"{w}: containsText cần text.");
                if (c.Type.Equals("expression", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(c.Formula)) errs.Add($"{w}: expression cần formula.");
            }
            foreach (var v in sh.Validations ?? new())
            {
                if (!Rng(v.Range)) errs.Add($"{w}: validations range '{v.Range}' không hợp lệ.");
                if (!new[] { "whole", "decimal", "list", "date", "time", "textlength", "custom" }.Contains(v.Type.Trim().ToLowerInvariant())) errs.Add($"{w}: validation type '{v.Type}' không hỗ trợ.");
                if (string.IsNullOrWhiteSpace(v.Formula1)) errs.Add($"{w}: validation {v.Range} cần formula1.");
            }
            foreach (var h in sh.Hyperlinks ?? new()) if (!Cell(h.Cell) || (string.IsNullOrWhiteSpace(h.Url) && string.IsNullOrWhiteSpace(h.Location))) errs.Add($"{w}: hyperlink '{h.Cell}' cần ô hợp lệ và url hoặc location.");
            foreach (var c in sh.Comments ?? new()) if (!Cell(c.Cell)) errs.Add($"{w}: comment ô '{c.Cell}' không hợp lệ.");
            foreach (var ch in sh.Charts ?? new())
            {
                if (!Cell(ch.Position)) errs.Add($"{w}: chart position '{ch.Position}' không hợp lệ.");
                if (!new[] { "column", "bar", "line", "pie", "doughnut", "area", "scatter" }.Contains((ch.Type ?? "").Trim().ToLowerInvariant())) errs.Add($"{w}: chart type '{ch.Type}' không hỗ trợ.");
                try { ChartXml.Build(ch, sh.Name); } catch (Exception ex) { errs.Add($"{w}: chart '{ch.Title}': {ex.Message}"); }
            }
            foreach (var im in sh.Images ?? new()) if (!Cell(im.Cell) || string.IsNullOrWhiteSpace(im.File)) errs.Add($"{w}: image cần cell hợp lệ và file.");
            if (sh.Page?.PrintArea is { } pa && !Rng(pa)) errs.Add($"{w}: page.printArea '{pa}' không hợp lệ.");
        }
        foreach (var n in wb.Names ?? new())
        {
            if (string.IsNullOrWhiteSpace(n.Name) || string.IsNullOrWhiteSpace(n.Ref)) errs.Add("names: mỗi name cần name và ref.");
            if (!string.IsNullOrWhiteSpace(n.Scope) && !names.Contains(n.Scope!)) errs.Add($"names: scope '{n.Scope}' không phải tên sheet.");
        }
        return errs;
    }
}
