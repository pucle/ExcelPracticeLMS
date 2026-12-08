using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;
using System.Text.Json;

namespace ExamEngine;

/// <summary>
/// Ghi file .xlsx từ WorkbookSpec bằng XML thuần (không dùng ClosedXML): dữ liệu, công thức, định dạng ô, ô gộp, độ rộng cột,
/// freeze, màu tab, ẩn sheet và Excel Table. Các đối tượng nâng cao (chart, conditional formatting...) do WorkbookDecorator ghi tiếp.
/// Công thức được ghi không kèm giá trị; workbook đặt fullCalcOnLoad nên Excel tự tính khi mở.
/// </summary>
internal static class XlsxWriter
{
    sealed class Fmt
    {
        public bool Bold, Italic, Underline, Wrap, Border, Unlocked;
        public string? FontName, FontColor, Fill, NumFmt, Align, VAlign;
        public double? FontSize;
        public int Indent, Rotation;
        public Fmt Clone() => (Fmt)MemberwiseClone();
        public string Key() => string.Join("|", Bold, Italic, Underline, Wrap, Border, Unlocked, FontName, FontColor, Fill, NumFmt, Align, VAlign, FontSize, Indent, Rotation);
    }

    sealed class WCell { public int Row, Col; public string? Text, Formula; public double? Num; public bool? Bool; public Fmt? Format; }

    static string E(string? s) => SecurityElement.Escape(s ?? "") ?? "";
    static string Inv(double d) => d.ToString("R", CultureInfo.InvariantCulture);
    static string Rgb(string c) => "FF" + c.TrimStart('#').ToUpperInvariant();
    static string LowerFirst(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s.Substring(1);

    static readonly Dictionary<string, int> BuiltInNumFmt = new(StringComparer.Ordinal)
    {
        ["General"] = 0, ["0"] = 1, ["0.00"] = 2, ["#,##0"] = 3, ["#,##0.00"] = 4, ["0%"] = 9, ["0.00%"] = 10, ["0.00E+00"] = 11, ["@"] = 49
    };

    public static void Write(WorkbookSpec spec, string path)
    {
        if (spec.Sheets.Count == 0) throw new InvalidDataException("Workbook chưa có sheet nào.");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sh in spec.Sheets)
        {
            if (string.IsNullOrWhiteSpace(sh.Name) || sh.Name.Length > 31 || sh.Name.IndexOfAny(new[] { '[', ']', ':', '*', '?', '/', '\\' }) >= 0)
                throw new InvalidDataException($"Tên sheet không hợp lệ: '{sh.Name}' (tối đa 31 ký tự, không chứa [ ] : * ? / \\).");
            if (!seen.Add(sh.Name)) throw new InvalidDataException($"Tên sheet bị trùng: '{sh.Name}'.");
        }
        if (spec.Sheets.All(s => s.Hidden == true)) spec.Sheets[0].Hidden = false;
        int firstVisible = spec.Sheets.FindIndex(s => s.Hidden != true);     // sheet hiển thị đầu tiên là sheet đang chọn khi mở file

        // ---- bảng kiểu dáng dùng chung ----
        var fonts = new List<string> { "<font><sz val=\"11\"/><color rgb=\"FF000000\"/><name val=\"Calibri\"/><family val=\"2\"/></font>" };
        var fills = new List<string> { "<fill><patternFill patternType=\"none\"/></fill>", "<fill><patternFill patternType=\"gray125\"/></fill>" };
        var borders = new List<string> { "<border><left/><right/><top/><bottom/><diagonal/></border>" };
        var numFmts = new Dictionary<string, int>(StringComparer.Ordinal);
        var xfs = new List<string> { "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>" };
        var xfIndex = new Dictionary<string, int> { [new Fmt().Key()] = 0 };

        int Intern(List<string> list, string xml) { int i = list.IndexOf(xml); if (i >= 0) return i; list.Add(xml); return list.Count - 1; }

        int XfOf(Fmt f)
        {
            var key = f.Key();
            if (xfIndex.TryGetValue(key, out var idx)) return idx;
            int fontId = 0, fillId = 0, borderId = 0, nfId = 0;
            if (f.Bold || f.Italic || f.Underline || f.FontName != null || f.FontSize != null || f.FontColor != null)
            {
                var sb = new StringBuilder("<font>");
                if (f.Bold) sb.Append("<b/>");
                if (f.Italic) sb.Append("<i/>");
                if (f.Underline) sb.Append("<u/>");
                sb.Append("<sz val=\"").Append(Inv(f.FontSize ?? 11)).Append("\"/>");
                sb.Append("<color rgb=\"").Append(f.FontColor != null ? Rgb(f.FontColor) : "FF000000").Append("\"/>");
                sb.Append("<name val=\"").Append(E(f.FontName ?? "Calibri")).Append("\"/><family val=\"2\"/></font>");
                fontId = Intern(fonts, sb.ToString());
            }
            if (f.Fill != null) fillId = Intern(fills, $"<fill><patternFill patternType=\"solid\"><fgColor rgb=\"{Rgb(f.Fill)}\"/><bgColor indexed=\"64\"/></patternFill></fill>");
            if (f.Border) borderId = Intern(borders, "<border><left style=\"thin\"><color auto=\"1\"/></left><right style=\"thin\"><color auto=\"1\"/></right><top style=\"thin\"><color auto=\"1\"/></top><bottom style=\"thin\"><color auto=\"1\"/></bottom><diagonal/></border>");
            if (!string.IsNullOrEmpty(f.NumFmt))
            {
                if (BuiltInNumFmt.TryGetValue(f.NumFmt, out var bid)) nfId = bid;
                else { if (!numFmts.TryGetValue(f.NumFmt, out nfId)) { nfId = 164 + numFmts.Count; numFmts[f.NumFmt] = nfId; } }
            }
            var xf = new StringBuilder($"<xf numFmtId=\"{nfId}\" fontId=\"{fontId}\" fillId=\"{fillId}\" borderId=\"{borderId}\" xfId=\"0\"");
            if (nfId != 0) xf.Append(" applyNumberFormat=\"1\"");
            if (fontId != 0) xf.Append(" applyFont=\"1\"");
            if (fillId != 0) xf.Append(" applyFill=\"1\"");
            if (borderId != 0) xf.Append(" applyBorder=\"1\"");
            bool al = f.Align != null || f.VAlign != null || f.Wrap || f.Indent != 0 || f.Rotation != 0;
            if (al) xf.Append(" applyAlignment=\"1\"");
            if (f.Unlocked) xf.Append(" applyProtection=\"1\"");
            xf.Append('>');
            if (al)
            {
                xf.Append("<alignment");
                if (f.Align != null) xf.Append(" horizontal=\"").Append(LowerFirst(f.Align)).Append('"');
                if (f.VAlign != null) xf.Append(" vertical=\"").Append(LowerFirst(f.VAlign)).Append('"');
                if (f.Wrap) xf.Append(" wrapText=\"1\"");
                if (f.Indent != 0) xf.Append(" indent=\"").Append(f.Indent).Append('"');
                if (f.Rotation != 0) xf.Append(" textRotation=\"").Append(f.Rotation).Append('"');
                xf.Append("/>");
            }
            if (f.Unlocked) xf.Append("<protection locked=\"0\"/>");
            xf.Append("</xf>");
            xfs.Add(xf.ToString());
            return xfIndex[key] = xfs.Count - 1;
        }

        // ---- dựng từng sheet ----
        var sheetXml = new List<string>();
        var tableXml = new List<(int sheet, string xml)>();      // xml của các table
        var sheetTables = new Dictionary<int, List<int>>();       // sheet index -> chỉ số table (0-based)
        int tableCounter = 0;

        for (int si = 0; si < spec.Sheets.Count; si++)
        {
            var sh = spec.Sheets[si];
            var cells = new Dictionary<(int r, int c), WCell>();
            WCell Cell(int r, int c) { if (!cells.TryGetValue((r, c), out var x)) cells[(r, c)] = x = new WCell { Row = r, Col = c }; return x; }

            foreach (var b in sh.Blocks)
            {
                if (!Addr.TryParse(b.At.Replace("$", ""), out var c0, out var r0)) throw new InvalidDataException($"Ô bắt đầu của khối dữ liệu không hợp lệ: {b.At} (sheet {sh.Name})");
                for (int r = 0; r < b.Rows.Count; r++)
                    for (int c = 0; c < b.Rows[r].Count; c++)
                    {
                        var v = b.Rows[r][c];
                        switch (v.ValueKind)
                        {
                            case JsonValueKind.String:
                            {
                                var s = v.GetString() ?? "";
                                var cell = Cell(r0 + r, c0 + c);
                                if (s.Length > 1 && s[0] == '=') cell.Formula = s.Substring(1); else cell.Text = s;
                                break;
                            }
                            case JsonValueKind.Number: Cell(r0 + r, c0 + c).Num = v.GetDouble(); break;
                            case JsonValueKind.True: Cell(r0 + r, c0 + c).Bool = true; break;
                            case JsonValueKind.False: Cell(r0 + r, c0 + c).Bool = false; break;
                        }
                    }
            }

            var merges = new List<string>();
            foreach (var st in sh.Styles ?? new List<StyleSpec>())
            {
                var rng = st.Range.Replace("$", "");
                if (!Addr.TryParseRange(rng, out var c1, out var r1, out var c2, out var r2))
                {
                    if (!Addr.TryParse(rng, out c1, out r1)) throw new InvalidDataException($"Vùng định dạng không hợp lệ: {st.Range} (sheet {sh.Name})");
                    c2 = c1; r2 = r1;
                }
                if ((long)(r2 - r1 + 1) * (c2 - c1 + 1) > 50000) throw new InvalidDataException($"Vùng định dạng quá lớn: {st.Range}");
                for (int r = r1; r <= r2; r++)
                    for (int c = c1; c <= c2; c++)
                    {
                        var cell = Cell(r, c);
                        var f = cell.Format?.Clone() ?? new Fmt();
                        if (st.Bold == true) f.Bold = true;
                        if (st.Italic == true) f.Italic = true;
                        if (st.Underline == true) f.Underline = true;
                        if (st.FontSize != null) f.FontSize = st.FontSize;
                        if (!string.IsNullOrWhiteSpace(st.FontName)) f.FontName = st.FontName;
                        if (!string.IsNullOrWhiteSpace(st.FontColor)) f.FontColor = st.FontColor.TrimStart('#');
                        if (!string.IsNullOrWhiteSpace(st.Fill)) f.Fill = st.Fill.TrimStart('#');
                        if (!string.IsNullOrWhiteSpace(st.NumberFormat)) f.NumFmt = st.NumberFormat;
                        if (!string.IsNullOrWhiteSpace(st.Align)) f.Align = st.Align;
                        if (!string.IsNullOrWhiteSpace(st.VAlign)) f.VAlign = st.VAlign;
                        if (st.Wrap == true) f.Wrap = true;
                        if (st.Border == true) f.Border = true;
                        if (st.Indent != null) f.Indent = st.Indent.Value;
                        if (st.Rotation != null) f.Rotation = st.Rotation.Value;
                        if (st.Locked == false) f.Unlocked = true;
                        cell.Format = f;
                    }
                if (st.Merge == true) merges.Add(rng.Contains(':') ? rng : rng + ":" + rng);
            }

            // ---- XML của sheet ----
            var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");
            if (!string.IsNullOrWhiteSpace(sh.TabColor)) sb.Append("<sheetPr><tabColor rgb=\"").Append(Rgb(sh.TabColor)).Append("\"/></sheetPr>");
            int maxR = cells.Count == 0 ? 1 : cells.Keys.Max(k => k.r), maxC = cells.Count == 0 ? 1 : cells.Keys.Max(k => k.c);
            sb.Append("<dimension ref=\"A1:").Append(Addr.ColName(maxC)).Append(maxR).Append("\"/>");
            sb.Append("<sheetViews><sheetView workbookViewId=\"0\"").Append(si == firstVisible ? " tabSelected=\"1\"" : "").Append('>');
            int fr = sh.FreezeRows ?? 0, fc = sh.FreezeColumns ?? 0;
            if (fr > 0 || fc > 0)
            {
                var pane = fr > 0 && fc > 0 ? "bottomRight" : fr > 0 ? "bottomLeft" : "topRight";
                sb.Append("<pane");
                if (fc > 0) sb.Append(" xSplit=\"").Append(fc).Append('"');
                if (fr > 0) sb.Append(" ySplit=\"").Append(fr).Append('"');
                sb.Append(" topLeftCell=\"").Append(Addr.ColName(fc + 1)).Append(fr + 1).Append("\" activePane=\"").Append(pane).Append("\" state=\"frozen\"/>");
                sb.Append("<selection pane=\"").Append(pane).Append("\"/>");
            }
            sb.Append("</sheetView></sheetViews><sheetFormatPr defaultRowHeight=\"15\"/>");
            if (sh.ColumnWidths is { Count: > 0 })
            {
                sb.Append("<cols>");
                foreach (var kv in sh.ColumnWidths.OrderBy(k => Addr.ColIndex(k.Key.ToUpperInvariant())))
                {
                    int ci = Addr.ColIndex(kv.Key.ToUpperInvariant());
                    if (ci <= 0) throw new InvalidDataException($"Tên cột không hợp lệ trong columnWidths: {kv.Key}");
                    sb.Append("<col min=\"").Append(ci).Append("\" max=\"").Append(ci).Append("\" width=\"").Append(Inv(kv.Value)).Append("\" customWidth=\"1\"/>");
                }
                sb.Append("</cols>");
            }
            sb.Append("<sheetData>");
            foreach (var row in cells.Values.GroupBy(x => x.Row).OrderBy(g => g.Key))
            {
                sb.Append("<row r=\"").Append(row.Key).Append("\">");
                foreach (var cell in row.OrderBy(x => x.Col))
                {
                    int xf = cell.Format == null ? 0 : XfOf(cell.Format);
                    sb.Append("<c r=\"").Append(Addr.ColName(cell.Col)).Append(cell.Row).Append('"');
                    if (xf != 0) sb.Append(" s=\"").Append(xf).Append('"');
                    if (cell.Formula != null) sb.Append("><f>").Append(E(cell.Formula)).Append("</f></c>");
                    else if (cell.Text != null) sb.Append(" t=\"inlineStr\"><is><t xml:space=\"preserve\">").Append(E(cell.Text)).Append("</t></is></c>");
                    else if (cell.Num != null) sb.Append("><v>").Append(Inv(cell.Num.Value)).Append("</v></c>");
                    else if (cell.Bool != null) sb.Append(" t=\"b\"><v>").Append(cell.Bool.Value ? 1 : 0).Append("</v></c>");
                    else sb.Append("/>");
                }
                sb.Append("</row>");
            }
            sb.Append("</sheetData>");
            if (merges.Count > 0)
            {
                sb.Append("<mergeCells count=\"").Append(merges.Count).Append("\">");
                foreach (var m in merges) sb.Append("<mergeCell ref=\"").Append(m).Append("\"/>");
                sb.Append("</mergeCells>");
            }
            sb.Append("<pageMargins left=\"0.7\" right=\"0.7\" top=\"0.75\" bottom=\"0.75\" header=\"0.3\" footer=\"0.3\"/>");

            // ---- Excel Table ----
            var tabs = sh.Tables ?? new List<TableSpec>();
            if (tabs.Count > 0)
            {
                sheetTables[si] = new List<int>();
                sb.Append("<tableParts count=\"").Append(tabs.Count).Append("\">");
                int k = 1;
                foreach (var t in tabs)
                {
                    var rng = t.Range.Replace("$", "");
                    if (!Addr.TryParseRange(rng, out var tc1, out var tr1, out var tc2, out var tr2)) throw new InvalidDataException($"Vùng Table không hợp lệ: {t.Range} (sheet {sh.Name})");
                    var names = new List<string>();
                    for (int c = tc1; c <= tc2; c++)
                    {
                        cells.TryGetValue((tr1, c), out var hc);
                        var nm = hc?.Text ?? (hc?.Num != null ? Inv(hc.Num.Value) : "") ;
                        if (string.IsNullOrWhiteSpace(nm)) nm = "Column" + (c - tc1 + 1);
                        var baseName = nm; int dup = 2;
                        while (names.Contains(nm, StringComparer.OrdinalIgnoreCase)) nm = baseName + dup++;
                        names.Add(nm);
                    }
                    tableCounter++;
                    var tsb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
                    tsb.Append("<table xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" id=\"").Append(tableCounter).Append("\" name=\"").Append(E(t.Name)).Append("\" displayName=\"").Append(E(t.Name))
                       .Append("\" ref=\"").Append(rng).Append("\" totalsRowShown=\"0\"><autoFilter ref=\"").Append(rng).Append("\"/><tableColumns count=\"").Append(names.Count).Append("\">");
                    for (int i = 0; i < names.Count; i++) tsb.Append("<tableColumn id=\"").Append(i + 1).Append("\" name=\"").Append(E(names[i])).Append("\"/>");
                    tsb.Append("</tableColumns><tableStyleInfo name=\"").Append(E(string.IsNullOrWhiteSpace(t.Style) ? "TableStyleMedium2" : t.Style)).Append("\" showFirstColumn=\"0\" showLastColumn=\"0\" showRowStripes=\"1\" showColumnStripes=\"0\"/></table>");
                    tableXml.Add((si, tsb.ToString()));
                    sheetTables[si].Add(tableXml.Count - 1);
                    sb.Append("<tablePart r:id=\"rId").Append(k++).Append("\"/>");
                }
                sb.Append("</tableParts>");
            }
            sb.Append("</worksheet>");
            sheetXml.Add(sb.ToString());
        }

        // ---- styles.xml ----
        var st2 = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");
        if (numFmts.Count > 0)
        {
            st2.Append("<numFmts count=\"").Append(numFmts.Count).Append("\">");
            foreach (var kv in numFmts.OrderBy(k => k.Value)) st2.Append("<numFmt numFmtId=\"").Append(kv.Value).Append("\" formatCode=\"").Append(E(kv.Key)).Append("\"/>");
            st2.Append("</numFmts>");
        }
        st2.Append("<fonts count=\"").Append(fonts.Count).Append("\">").Append(string.Concat(fonts)).Append("</fonts>");
        st2.Append("<fills count=\"").Append(fills.Count).Append("\">").Append(string.Concat(fills)).Append("</fills>");
        st2.Append("<borders count=\"").Append(borders.Count).Append("\">").Append(string.Concat(borders)).Append("</borders>");
        st2.Append("<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>");
        st2.Append("<cellXfs count=\"").Append(xfs.Count).Append("\">").Append(string.Concat(xfs)).Append("</cellXfs>");
        st2.Append("<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles><dxfs count=\"0\"/><tableStyles count=\"0\" defaultTableStyle=\"TableStyleMedium2\" defaultPivotStyle=\"PivotStyleLight16\"/></styleSheet>");

        // ---- workbook, rels, content types, props ----
        const string RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        var wb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"" + RelNs + "\">");
        wb.Append("<workbookPr/><bookViews><workbookView xWindow=\"0\" yWindow=\"0\" windowWidth=\"24000\" windowHeight=\"12000\" activeTab=\"" + firstVisible + "\"/></bookViews><sheets>");
        for (int i = 0; i < spec.Sheets.Count; i++)
            wb.Append("<sheet name=\"").Append(E(spec.Sheets[i].Name)).Append("\" sheetId=\"").Append(i + 1).Append('"').Append(spec.Sheets[i].Hidden == true ? " state=\"hidden\"" : "").Append(" r:id=\"rId").Append(i + 1).Append("\"/>");
        wb.Append("</sheets><calcPr calcId=\"191029\" fullCalcOnLoad=\"1\"/></workbook>");

        var wrel = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
        for (int i = 0; i < spec.Sheets.Count; i++)
            wrel.Append("<Relationship Id=\"rId").Append(i + 1).Append("\" Type=\"").Append(RelNs).Append("/worksheet\" Target=\"worksheets/sheet").Append(i + 1).Append(".xml\"/>");
        wrel.Append("<Relationship Id=\"rId").Append(spec.Sheets.Count + 1).Append("\" Type=\"").Append(RelNs).Append("/styles\" Target=\"styles.xml\"/></Relationships>");

        var ct = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
        ct.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/>");
        ct.Append("<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>");
        for (int i = 0; i < spec.Sheets.Count; i++) ct.Append("<Override PartName=\"/xl/worksheets/sheet").Append(i + 1).Append(".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
        for (int i = 0; i < tableXml.Count; i++) ct.Append("<Override PartName=\"/xl/tables/table").Append(i + 1).Append(".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.table+xml\"/>");
        ct.Append("<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>");
        ct.Append("<Override PartName=\"/docProps/core.xml\" ContentType=\"application/vnd.openxmlformats-package.core-properties+xml\"/>");
        ct.Append("<Override PartName=\"/docProps/app.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.extended-properties+xml\"/></Types>");

        var root = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                   "<Relationship Id=\"rId1\" Type=\"" + RelNs + "/officeDocument\" Target=\"xl/workbook.xml\"/>" +
                   "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties\" Target=\"docProps/core.xml\"/>" +
                   "<Relationship Id=\"rId3\" Type=\"" + RelNs + "/extended-properties\" Target=\"docProps/app.xml\"/></Relationships>";
        var now = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
        var core = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:dcterms=\"http://purl.org/dc/terms/\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">" +
                   "<dc:creator>Excel Practice</dc:creator><dcterms:created xsi:type=\"dcterms:W3CDTF\">" + now + "</dcterms:created><dcterms:modified xsi:type=\"dcterms:W3CDTF\">" + now + "</dcterms:modified></cp:coreProperties>";
        var app = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\"><Application>Microsoft Excel</Application></Properties>";

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        if (File.Exists(path)) File.Delete(path);
        using var fs = File.Create(path);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
        void Put(string name, string content)
        {
            var e = zip.CreateEntry(name, CompressionLevel.Optimal);
            using var w = new StreamWriter(e.Open(), new UTF8Encoding(false));
            w.Write(content);
        }
        Put("[Content_Types].xml", ct.ToString());
        Put("_rels/.rels", root);
        Put("docProps/core.xml", core);
        Put("docProps/app.xml", app);
        Put("xl/workbook.xml", wb.ToString());
        Put("xl/_rels/workbook.xml.rels", wrel.ToString());
        Put("xl/styles.xml", st2.ToString());
        for (int i = 0; i < sheetXml.Count; i++) Put($"xl/worksheets/sheet{i + 1}.xml", sheetXml[i]);
        foreach (var (idxSheet, list) in sheetTables)
        {
            var rel = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
            int k = 1;
            foreach (var ti in list) rel.Append("<Relationship Id=\"rId").Append(k++).Append("\" Type=\"").Append(RelNs).Append("/table\" Target=\"../tables/table").Append(ti + 1).Append(".xml\"/>");
            rel.Append("</Relationships>");
            Put($"xl/worksheets/_rels/sheet{idxSheet + 1}.xml.rels", rel.ToString());
        }
        for (int i = 0; i < tableXml.Count; i++) Put($"xl/tables/table{i + 1}.xml", tableXml[i].xml);
    }
}
