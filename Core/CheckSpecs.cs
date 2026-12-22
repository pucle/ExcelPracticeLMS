namespace ExamEngine;

/// <summary>Mô tả một loại checker: field nào dùng, field nào bắt buộc, danh sách Property hợp lệ (dùng cho Exam Builder và validator).</summary>
public record CheckSpec(string Type, string Label, string[] Fields, string[] Required, string Help, string[]? Properties = null);

public static class CheckSpecs
{
    static readonly string[] CellProps =
    {
        "bold", "italic", "underline", "strikethrough", "fontName", "fontSize", "fontColor", "fillColor",
        "horizontalAlignment", "verticalAlignment", "wrapText", "indent", "rotation", "numberFormat",
        "borderTop", "borderBottom", "borderLeft", "borderRight", "locked", "hiddenFormula", "merged",
        "hasFormula", "formulaContains", "isEmpty", "isError", "valueType", "dataType", "hyperlink", "comment",
        "threadedComment", "styleName", "arrayFormula"
    };
    static readonly string[] RangeProps =
    {
        "count", "countBlank", "countNumbers", "distinct", "sum", "average", "min", "max", "rows", "contains", "notContains",
        "duplicateRows", "visibleRows", "sorted", "sortedMulti"
    };
    static readonly string[] SheetProps =
    {
        "state", "index", "tabColor", "zoom", "view", "showGridlines", "showHeadings", "showFormulas", "freezeRows",
        "freezeColumns", "columnWidth", "columnHidden", "columnOutline", "rowHeight", "rowHidden", "rowOutline",
        "summaryBelow", "protected", "protectedRange", "autoFilter", "scenario", "hasComments"
    };
    static readonly string[] PageProps =
    {
        "orientation", "paperSize", "scale", "fitToPage", "fitToWidth", "fitToHeight", "marginLeft", "marginRight",
        "marginTop", "marginBottom", "marginHeader", "marginFooter", "marginPreset", "centerHorizontally",
        "centerVertically", "printGridlines", "printHeadings", "printArea", "printTitleRows", "printTitleColumns",
        "header", "footer", "pageNumber", "differentFirstPage", "differentOddEven", "rowBreaks", "colBreaks"
    };
    static readonly string[] WorkbookProps =
    {
        "title", "subject", "author", "keywords", "category", "comments", "lastModifiedBy", "company", "manager",
        "calcMode", "iterate", "iterateCount", "iterateDelta", "fullPrecision", "structureProtected", "windowsProtected",
        "sheetCount", "sheetOrder", "activeSheet", "hasMacros", "hasExternalLinks", "hasDataModel", "themeName",
        "themeFontMajor", "themeFontMinor"
    };
    static readonly string[] TableProps =
    {
        "count", "name", "ref", "style", "headerRow", "totalsRow", "bandedRows", "bandedColumns", "firstColumn",
        "lastColumn", "filterButton", "columnCount", "hasColumn", "totalsFunction", "calculatedColumn", "sort",
        "sortCount", "filter", "filterActive"
    };
    static readonly string[] ChartProps =
    {
        "count", "type", "chartExType", "hasTitle", "title", "hasLegend", "legend", "dataLabels", "dataLabelsShow",
        "axisTitleCategory", "axisTitleValue", "majorGridlines", "minorGridlines", "categoryGridlines", "seriesCount",
        "seriesName", "seriesRef", "seriesOrientation", "secondaryAxis", "trendline", "trendlineType", "errorBars",
        "style", "altText", "position", "onChartSheet", "pivotChart"
    };
    static readonly string[] PivotProps =
    {
        "count", "name", "rowField", "columnField", "filterField", "valueField", "summary", "showDataAs", "valueFormat",
        "location", "style", "calculatedField", "grouped", "groupBy", "source", "layout", "rowGrandTotals",
        "columnGrandTotals", "slicerCount", "slicer", "timelineCount", "timeline"
    };
    static readonly string[] SparkProps = { "count", "type", "location", "dataRange", "markers", "high", "low", "first", "last", "negative" };
    static readonly string[] CfProps =
    {
        "exists", "ruleCount", "type", "operator", "formula", "rank", "bottom", "percent", "text", "iconSet", "dataBar",
        "colorScale", "duplicate", "unique", "aboveAverage", "stopIfTrue", "dxfFill", "dxfFontColor", "dxfBold"
    };
    static readonly string[] DvProps =
    {
        "count", "type", "operator", "formula1", "formula2", "allowBlank", "inCellDropdown", "showInputMessage", "inputTitle",
        "inputMessage", "showErrorMessage", "errorStyle", "errorTitle", "errorMessage"
    };
    static readonly string[] ExtProps = { "query", "connection", "connectionCount", "dataModel", "queryTable", "sourceFile", "online", "externalLink" };
    static readonly string[] PartProps = { "exists", "count", "contains" };
    static readonly string[] FileProps = { "exists", "minSize", "contains" };
    static readonly string[] MacroProps = { "hasMacros", "moduleCount", "moduleExists", "subExists", "functionExists", "procedureCount", "codeContains", "macroAssigned" };
    static readonly string[] QueryProps = { "queryExists", "queryCount", "codeContains", "sourceFile" };
    static readonly string[] ModelProps = { "hasDataModel", "measureExists", "measureCount", "tableExists" };
    static readonly string[] ImageProps = { "chart", "range" };
    static readonly string[] DrawingProps = { "shapeCount", "textBoxCount", "pictureCount", "textContains", "shapeType", "altText", "formControlCount", "formControl", "macroAssigned" };

    // Required: mỗi phần tử là một field; "A|B" nghĩa là cần ít nhất một trong A hoặc B.
    public static readonly CheckSpec[] All =
    {
        // ---------- cơ bản ----------
        new("sheetExists", "Worksheet tồn tại", new[] { "Sheet" }, new[] { "Sheet" },
            "Sheet: tên worksheet phải có trong file (vd: Summary)."),
        new("cellValue", "Giá trị ô", new[] { "Sheet", "Cell", "Expected", "Accept", "Tolerance" }, new[] { "Sheet", "Cell", "Expected|Accept" },
            "Expected: giá trị mong đợi. Accept: nhiều giá trị chấp nhận (mỗi dòng một giá trị). Tolerance: sai số cho số thực."),
        new("cellFormula", "Công thức ô", new[] { "Sheet", "Cell", "Expected", "Accept" }, new[] { "Sheet", "Cell", "Expected|Accept" },
            "Expected/Accept: công thức chấp nhận (vd: =SUM(B4:E4)). Dòng nào khớp là đúng; không phân biệt hoa thường/khoảng trắng; bỏ qua tiền tố _xlfn."),
        new("formulaUses", "Công thức dùng hàm", new[] { "Sheet", "Cell", "Accept" }, new[] { "Sheet", "Cell", "Accept" },
            "Accept: mỗi dòng là một đoạn BẮT BUỘC có trong công thức (vd: COUNTIF( hoặc $B$2 hoặc Sheet2!). Không phân biệt hoa thường. Nên kèm một check giá trị."),
        new("numberFormat", "Định dạng số", new[] { "Sheet", "Cell", "Format", "Accept" }, new[] { "Sheet", "Cell", "Format|Accept" },
            "Format: chuỗi định dạng Excel (vd #,##0 / 0.0 / 0%). Accept: nhiều định dạng chấp nhận. Nên dùng LOẠI định dạng để không chấm sai mã Excel sinh ra: @currency, @accounting, @percent, @comma, @number, @date, @time, @text (thêm :n để buộc số chữ số thập phân, vd @currency:2, @percent:0)."),
        new("cellFill", "Màu nền ô", new[] { "Sheet", "Cell", "Color" }, new[] { "Sheet", "Cell", "Color" },
            "Color: mã RRGGBB, vd FFFF00 = Yellow, 92D050 = Light Green."),
        new("fontBold", "Chữ in đậm", new[] { "Sheet", "Cell" }, new[] { "Sheet", "Cell" }, "Ô phải được in đậm."),
        new("horizontalAlignment", "Căn lề ngang", new[] { "Sheet", "Cell", "Expected" }, new[] { "Sheet", "Cell", "Expected" },
            "Expected: Left, Center, Right, Justify, CenterContinuous..."),
        new("mergedRange", "Vùng gộp ô", new[] { "Sheet", "Range", "Value" }, new[] { "Sheet", "Range" },
            "Range: vùng phải được merge (vd A1:F1). Value = false: vùng phải KHÔNG bị merge (task Unmerge)."),
        new("freezeRows", "Freeze số hàng đầu", new[] { "Sheet", "Expected" }, new[] { "Sheet", "Expected" },
            "Expected: số hàng được freeze (vd 3). Với cột dùng sheetProperty/freezeColumns."),

        // ---------- thuộc tính ô / vùng ----------
        new("cellProperty", "Thuộc tính ô/vùng (font, viền, căn lề, link, note, style...)",
            new[] { "Sheet", "Cell", "Range", "Property", "Value", "Accept" }, new[] { "Sheet", "Cell|Range", "Property" },
            "Cell hoặc Range (vùng: mọi ô phải đạt). Property + Value, vd: bold=true, fontName=Arial, fontSize=14, fontColor=FF0000, " +
            "horizontalAlignment=Center, wrapText=true, indent=1, rotation=45, borderBottom=Thin|any, styleName=Heading 1, " +
            "hyperlink=Sheet2 (hoặc true), comment=true|<chứa chữ>, merged=false. Value=false nghĩa là phải KHÔNG có.", CellProps),
        new("rangeStat", "Thống kê vùng (đếm, tổng, sắp xếp, lọc, trùng lặp...)",
            new[] { "Sheet", "Range", "Property", "Value", "Tolerance" }, new[] { "Sheet", "Range", "Property" },
            "Property: count, countBlank, distinct, sum, average, min, max, rows, contains, notContains (Find & Replace), duplicateRows (Value 0 = đã Remove Duplicates), " +
            "visibleRows (đếm hàng không bị ẩn - dùng cho Filter), sorted (Value asc|desc, vùng 1 cột), sortedMulti (Value \"B:desc,A:asc\", Range = các hàng dữ liệu).", RangeProps),

        // ---------- trang tính / in ấn / workbook ----------
        new("sheetProperty", "Thuộc tính worksheet (ẩn/hiện, tab color, zoom, độ rộng cột...)",
            new[] { "Sheet", "Cell", "Property", "Value", "Tolerance" }, new[] { "Sheet", "Property" },
            "Cell chỉ dùng để chỉ cột/hàng (vd C1 -> cột C; A5 -> hàng 5). Property: state (visible|hidden|veryHidden), tabColor (RRGGBB), zoom, " +
            "view (normal|pageLayout|pageBreakPreview), showGridlines, showFormulas, columnWidth (số ký tự, sai số mặc định 0.5), rowHeight (pt), " +
            "columnHidden, rowHidden, columnOutline/rowOutline (cấp nhóm), protected, protectedRange, autoFilter, scenario...", SheetProps),
        new("pageSetup", "Page setup / in ấn / header-footer",
            new[] { "Sheet", "Property", "Value", "Tolerance" }, new[] { "Sheet", "Property" },
            "Property: orientation (portrait|landscape), paperSize (a4|letter|legal...), scale, fitToPage, fitToWidth/Height, marginPreset (normal|wide|narrow), " +
            "marginLeft..., centerHorizontally, printGridlines, printHeadings, printArea (vd A1:F20), printTitleRows (vd 1:3), printTitleColumns (vd A:B), " +
            "header/footer (Value = chữ có trong header/footer), pageNumber (có &P), rowBreaks...", PageProps),
        new("workbookProperty", "Thuộc tính workbook (properties, calculation, protection...)",
            new[] { "Property", "Value" }, new[] { "Property" },
            "Property: title, subject, author, keywords, category, comments, company (Value; dùng ~chữ để kiểm tra 'chứa'), calcMode (auto|manual|autoNoTable), " +
            "iterate, structureProtected, sheetCount, sheetOrder (Value \"A;B;C\"), activeSheet, hasMacros, hasExternalLinks, hasDataModel, themeName...", WorkbookProps),

        // ---------- bảng / biểu đồ / pivot ----------
        new("tableExists", "Excel Table (tồn tại + style)", new[] { "Sheet", "Range", "Expected", "Value" }, new[] { "Sheet" },
            "Range (tuỳ chọn): vùng của table (vd A3:E9). Expected (tuỳ chọn): tên style (vd TableStyleLight2, TableStyleMedium2). Value = false: phải KHÔNG có table (Convert to Range)."),
        new("tableProperty", "Thuộc tính Excel Table (total row, banded, sort, filter...)",
            new[] { "Sheet", "Range", "Target", "Property", "Value" }, new[] { "Sheet", "Property" },
            "Chọn table bằng Target (tên) hoặc Range; để trống = table đầu tiên. Target=autofilter để kiểm tra AutoFilter của trang tính. " +
            "Property: count, name, style, headerRow, totalsRow, bandedRows, bandedColumns, firstColumn, lastColumn, filterButton, columnCount, hasColumn (Value tên cột), " +
            "totalsFunction (Value \"Sales=sum\"), calculatedColumn (Value tên cột), sort (Value \"Region:asc,Sales:desc\"), sortCount, filter (Value \"Region=West|East\"), filterActive.", TableProps),
        new("chartExists", "Biểu đồ tồn tại", new[] { "Sheet", "ChartType" }, new[] { "Sheet" },
            "ChartType (tuỳ chọn): column, bar, line, pie, scatter. Để trống = bất kỳ biểu đồ nào."),
        new("chartTitle", "Tiêu đề biểu đồ", new[] { "Sheet", "Expected" }, new[] { "Sheet", "Expected" }, "Expected: tiêu đề biểu đồ."),
        new("chartProperty", "Thuộc tính biểu đồ (loại, legend, trục, nhãn, series, alt text...)",
            new[] { "Sheet", "Target", "ChartType", "Property", "Value" }, new[] { "Property" },
            "Sheet trống = tìm ở mọi sheet (kể cả chart sheet). Target: số thứ tự (1,2..) hoặc chữ trong tiêu đề. ChartType (tuỳ chọn) lọc theo loại. " +
            "Property: type (column|columnStacked|column100|bar|line|lineMarkers|pie|doughnut|area|scatter|radar|bubble|stock|surface|combo|waterfall|funnel|boxWhisker|histogram|pareto|sunburst|treemap), " +
            "title (Value chữ, ~chứa, none), legend (right|left|top|bottom|none), dataLabels, axisTitleCategory/axisTitleValue, majorGridlines, seriesCount, " +
            "seriesName, seriesRef (vd $B$4:$B$9), seriesOrientation (rows|columns), secondaryAxis, trendline, errorBars, altText, position (ô trên-trái), onChartSheet, pivotChart.", ChartProps),
        new("pivotProperty", "PivotTable / slicer / timeline",
            new[] { "Sheet", "Target", "Property", "Value" }, new[] { "Property" },
            "Sheet trống = mọi sheet. Target = tên PivotTable (tuỳ chọn). Property: count, rowField, columnField, filterField, valueField, summary (Value \"Sales=average\"), " +
            "showDataAs, valueFormat, location (ô trên-trái), style, calculatedField, grouped (Value tên field), groupBy (months|years|quarters...), source, layout, slicerCount, slicer (Value tên field), timelineCount.", PivotProps),
        new("sparkline", "Sparkline", new[] { "Sheet", "Property", "Value" }, new[] { "Sheet" },
            "Property: count (mặc định), type (line|column|winLoss), location (Value ô, vd F4), dataRange, markers, high, low, first, last, negative.", SparkProps),

        // ---------- quy tắc & dữ liệu ----------
        new("definedName", "Defined name", new[] { "Expected", "Range" }, new[] { "Expected" },
            "Expected: tên (vd Prices). Range (tuỳ chọn): vùng tham chiếu đầy đủ (vd Inventory!$B$4:$B$12), bỏ qua $ và dấu nháy."),
        new("conditionalFormat", "Conditional formatting", new[] { "Sheet", "Range", "Expected", "Property", "Value" }, new[] { "Sheet", "Range" },
            "Không có Property: Expected (tuỳ chọn) = kiểu rule (cellIs, top10, colorScale, dataBar, iconSet, containsText, expression). " +
            "Có Property: exists (Value false = không còn rule), ruleCount, type, operator (lessThan...), formula, rank, bottom, iconSet, colorScale (Value 2|3), dxfFill (RRGGBB), dxfFontColor...", CfProps),
        new("dataValidation", "Data validation", new[] { "Sheet", "Range", "Expected", "Property", "Value" }, new[] { "Sheet", "Range" },
            "Không có Property: Expected (tuỳ chọn) = kiểu (whole, decimal, list, date, time, textLength, custom). " +
            "Có Property: type, operator, formula1, formula2 (nguồn list / giới hạn), allowBlank, inCellDropdown, inputTitle, inputMessage, errorStyle (stop|warning|information), errorTitle, errorMessage, count.", DvProps),

        // ---------- dữ liệu ngoài / tệp ----------
        new("externalData", "Dữ liệu ngoài (Power Query, data model, liên kết)",
            new[] { "Property", "Value" }, new[] { "Property" },
            "Property: query (Value tên query, vd Accessories - import CSV bằng Get Data), connection, dataModel (đã Add to Data Model), queryTable, sourceFile, online (URL), externalLink (liên kết tới workbook khác).", ExtProps),
        new("packagePart", "Thành phần trong file (nâng cao)", new[] { "Expected", "Property", "Value", "Accept" }, new[] { "Expected" },
            "Expected: đoạn đường dẫn bên trong file .xlsx (vd xl/slicers/, xl/comments, xl/embeddings/). Property: exists (mặc định), count, contains (Accept = chữ phải có).", PartProps),
        new("macroProperty", "Macro VBA (đọc mã nguồn)", new[] { "Property", "Value", "Accept" }, new[] { "Property" },
            "Cần file .xlsm. Property: hasMacros, moduleExists (Value tên module), subExists/functionExists (Value tên thủ tục), procedureCount, moduleCount, " +
            "codeContains (Accept = các đoạn mã phải có, vd MsgBox), macroAssigned (Value tên macro gán cho nút/hình).", MacroProps),
        new("drawingProperty", "Hình / text box / ảnh / form control", new[] { "Sheet", "Property", "Value" }, new[] { "Property" },
            "Sheet trống = mọi sheet. Property: shapeCount, textBoxCount, pictureCount, textContains, shapeType (rect, roundRect...), altText, " +
            "formControlCount, formControl (Button, CheckBox, Drop, List, Spin...), macroAssigned.", DrawingProps),
        new("queryProperty", "Power Query (đọc mã M)", new[] { "Target", "Property", "Value", "Accept" }, new[] { "Property" },
            "Property: queryExists (Value tên query), queryCount, codeContains (Accept = các bước/hàm M phải có, vd Table.PromoteHeaders; Target = tên query, bỏ trống = mọi query), " +
            "sourceFile (Value tên tệp nguồn, vd Accessories.csv).", QueryProps),
        new("modelProperty", "Data Model / Power Pivot (qua PivotTable cache)", new[] { "Property", "Value" }, new[] { "Property" },
            "Property: hasDataModel, measureExists (Value tên measure đang được PivotTable dùng), measureCount, tableExists (Value tên bảng trong model). " +
            "Lưu ý: công thức DAX nằm trong dữ liệu nhị phân của model nên chưa đọc được; chỉ biết tên measure/bảng khi có PivotTable dùng chúng.", ModelProps),
        new("imageMatch", "So khớp ảnh chụp (chart / vùng ô)", new[] { "Sheet", "Range", "Target", "Property", "Expected", "Tolerance" }, new[] { "Sheet", "Property", "Expected" },
            "Chấm bằng hình ảnh khi không đọc được bằng cấu trúc (chart style, theme, bố cục). Property: chart (Target = số thứ tự chart trên sheet, mặc định 1) hoặc range (Range = vùng ô). " +
            "Expected = tên ảnh chuẩn (nút \"Chụp ảnh chuẩn\" trong Exam Builder). Tolerance = độ giống tối thiểu 0..1 (mặc định 0.90). Chỉ chấm được trong Excel (cần dựng ảnh).", ImageProps),
        new("anyOf", "Một trong nhiều cách (anyOf)", new[] { "Children" }, Array.Empty<string>(),
            "Đúng nếu MỘT check con đúng; điểm = điểm của cách đúng (mỗi cách có thể có điểm riêng). Sửa danh sách check con bằng JSON ở ô Children."),
        new("allOf", "Phải đúng tất cả (allOf)", new[] { "Children", "Points" }, Array.Empty<string>(),
            "Đúng khi TẤT CẢ check con đều đúng; nhận điểm Points. Sửa danh sách check con bằng JSON ở ô Children."),
        new("macroExists", "Macro (VBA) có trong workbook", new[] { "Expected" }, Array.Empty<string>(),
            "Cần file mẫu .xlsm. Expected (tuỳ chọn): tên macro/module phải xuất hiện trong dự án VBA."),
        new("fileExists", "Tệp đã được lưu/xuất ra", new[] { "Expected", "Property", "Value", "Accept" }, new[] { "Expected" },
            "Expected: đường dẫn tệp; đường dẫn tương đối tính từ thư mục MosPracticeFiles (Documents), hỗ trợ {files} và biến môi trường. " +
            "Property: exists (mặc định; Value false = không được tồn tại), minSize (Value byte), contains (Accept = chữ phải có - dùng cho .csv/.txt).", FileProps),

        // ---------- MO-210 mở rộng (Chart Style, Quick Layout, Accessibility, Print, Inspect) ----------
        new("chartStyle", "Kiểu biểu đồ (Chart Style mở rộng)", new[] { "Expected", "Value", "Accept" }, Array.Empty<string>(),
            "Đọc cả <c:style> lẫn xl/charts/style*.xml (cs:chartStyle id). Expected/Value: mã style (vd 251, 10, 42)."),
        new("quickLayout", "Bố cục biểu đồ tổ hợp (Quick Layout)", new[] { "Expected", "Value" }, new[] { "Expected|Value" },
            "Chấm tổ hợp thành phần biểu đồ ngăn cách bởi dấu phẩy: title, legend, dataLabels, dataTable, gridlines, axes."),
        new("accessibility", "Trợ năng workbook Excel (Accessibility)", new[] { "Property", "Value", "Expected" }, Array.Empty<string>(),
            "Property: chartAltText (mặc định - mọi chart có Alt Text), sheetNames (không còn tên mặc định Sheet1/Sheet2)."),
        new("sheetOrder", "Thứ tự trang tính (Sheet Order)", new[] { "Sheet", "Property", "Expected", "Value" }, new[] { "Expected|Value" },
            "Property: exact (danh sách tên sheet cách nhau dấu phẩy), index (vị trí 1-based của Sheet), before (Sheet đứng trước Expected)."),
        new("chartSheet", "Di chuyển biểu đồ sang Chart Sheet", new[] { "Sheet", "Expected", "Value" }, Array.Empty<string>(),
            "Kiểm tra tồn tại chart sheet (xl/chartsheets/sheet*.xml) và tên sheet tương ứng."),
        new("printTitles", "Tiêu đề in & Tùy chọn in (Print Titles/Options)", new[] { "Property", "Expected", "Value" }, new[] { "Property" },
            "Property: rows, columns (_xlnm.Print_Titles), gridlines, headings, fitToWidth, fitToHeight."),
        new("pageBreaks", "Ngắt trang thủ công (Manual Page Breaks)", new[] { "Property", "Expected", "Value" }, Array.Empty<string>(),
            "Property: row | col. Expected/Value: chỉ số dòng/cột ngắt trang."),
        new("workbookInspect", "Kiểm tra tài liệu (Document Inspector)", new[] { "Property" }, new[] { "Property" },
            "Property: noPersonalInfo (đã xóa Author/LastModifiedBy), noComments, noHiddenSheets."),

        // ---------- MO-110 Microsoft Word (.docx) — Full Associate Suite ----------
        new("wordTextContains", "Word: Văn bản chứa nội dung", new[] { "Expected", "Value", "Accept" }, new[] { "Expected|Value|Accept" },
            "Kiểm tra tài liệu Word chứa chuỗi Expected/Value (hoặc bất kỳ chuỗi nào trong Accept)."),
        new("wordParagraphStyle", "Word: Kiểu đoạn văn (Paragraph Style)", new[] { "Target", "Expected", "Value" }, new[] { "Expected|Value" },
            "Kiểm tra đoạn văn (chứa Target nếu có) áp đúng style Expected/Value (vd Heading1, Title, Quote)."),
        new("wordPageSetup", "Word: Thiết lập trang (Page Setup)", new[] { "Property", "Value" }, new[] { "Property", "Value" },
            "Property: orientation (landscape|portrait), columns (số cột)."),
        new("wordHeaderFooter", "Word: Đầu trang / Chân trang", new[] { "Property", "Expected", "Value" }, new[] { "Expected|Value" },
            "Property: header | footer. Expected/Value: chữ phải xuất hiện trong header/footer."),
        new("wordTableExists", "Word: Bảng biểu cơ bản (Table)", new[] { "Property", "Value", "Expected" }, Array.Empty<string>(),
            "Property: minRows, minCols, style, hoặc tổng số bảng tối thiểu."),
        new("wordTocExists", "Word: Mục lục tự động (Table of Contents)", new[] { "Value" }, Array.Empty<string>(),
            "Kiểm tra có trường TOC (w:instrText chứa TOC hoặc w:sdt gallery Table of Contents)."),
        new("wordFootnoteExists", "Word: Chú thích chân trang (Footnote)", new[] { "Expected", "Value" }, Array.Empty<string>(),
            "Kiểm tra có footnote trong word/footnotes.xml (tuỳ chọn chứa chữ Expected/Value)."),
        new("wordTrackChanges", "Word: Theo dõi thay đổi (Track Changes)", new[] { "Value" }, Array.Empty<string>(),
            "Kiểm tra bật/tắt Track Changes trong word/settings.xml (Value true|false, mặc định true)."),
        new("wordDocumentProperty", "Word: Thuộc tính tài liệu (Document Properties)", new[] { "Property", "Expected", "Value" }, new[] { "Property", "Expected|Value" },
            "Property: title, subject, creator, keywords, description, category trong docProps/core.xml."),
        new("wordAccessibility", "Word: Trợ năng (Alt Text cho ảnh/bảng)", new[] { "Property", "Value" }, Array.Empty<string>(),
            "Kiểm tra hình ảnh/drawing có mô tả Alt Text."),
        new("wordFontFormat", "Word: Định dạng ký tự (Font)", new[] { "Target", "Property", "Expected", "Value" }, new[] { "Property" },
            "Property: bold, italic, underline, strike, smallCaps, allCaps, fontName, fontSize (pt), fontColor (RRGGBB), highlight."),
        new("wordParagraphFormat", "Word: Định dạng đoạn văn (Paragraph)", new[] { "Target", "Property", "Expected", "Value" }, new[] { "Property" },
            "Property: alignment (left|center|right|justify), lineSpacing (1.0|1.5|2.0), spaceBefore, spaceAfter, indentLeft, indentFirstLine, hanging, keepNext, pageBreakBefore, shading, border, dropCap."),
        new("wordList", "Word: Danh sách Bullet / Numbered", new[] { "Target", "Property", "Expected", "Value" }, Array.Empty<string>(),
            "Property: exists, bullet, numbered, format (decimal|lowerLetter|upperRoman...), level (0..8), count."),
        new("wordBreak", "Word: Ngắt trang / Ngắt phần (Breaks)", new[] { "Property", "Expected", "Value" }, Array.Empty<string>(),
            "Expected/Value: page, column, section, sectionNextPage, sectionContinuous, sectionEven, sectionOdd."),
        new("wordBookmark", "Word: Dấu trang (Bookmark)", new[] { "Expected", "Value" }, Array.Empty<string>(),
            "Kiểm tra tồn tại Bookmark có tên Expected/Value."),
        new("wordHyperlink", "Word: Siêu liên kết (Hyperlink)", new[] { "Expected", "Value" }, Array.Empty<string>(),
            "Kiểm tra hyperlink ngoài (URL trong document.xml.rels) hoặc neo nội bộ (bookmark anchor)."),
        new("wordPageDesign", "Word: Thiết kế trang (Color, Border, Margin, Watermark)", new[] { "Property", "Expected", "Value" }, new[] { "Property" },
            "Property: pageColor (RRGGBB), pageBorder, watermark, lineNumbers, marginTop, marginBottom, marginLeft, marginRight (inch hoặc twips)."),
        new("wordTableAdvanced", "Word: Bảng nâng cao (Merge, Header Repeat, Sort, AutoFit)", new[] { "Property", "Expected", "Value" }, new[] { "Property" },
            "Property: headerRowRepeat, mergedCells, autoFit (autofit|fixed), cellText, cellAlign (top|center|bottom), sorted (asc|desc)."),
        new("wordReference", "Word: Tham chiếu (Endnote, Caption, Citation, Bibliography, Cover Page)", new[] { "Property", "Expected", "Value" }, new[] { "Property" },
            "Property: endnote, caption, citation, bibliography, coverPage."),
        new("wordGraphic", "Word: Đồ họa (Picture, Shape, TextBox, SmartArt, Wrap Text)", new[] { "Property", "Expected", "Value" }, new[] { "Property" },
            "Property: pictureCount, textBoxCount, shapeCount, smartArtExists, wrapText (square|tight|through|topAndBottom|behind|inFront)."),
        new("wordComment", "Word: Bình luận (Comments)", new[] { "Property", "Expected", "Value" }, Array.Empty<string>(),
            "Property: contains (mặc định), count, resolved."),

        // ---------- MO-310 Microsoft PowerPoint (.pptx) — Full Associate Suite ----------
        new("pptSlideCount", "PowerPoint: Số lượng slide", new[] { "Expected", "Value" }, new[] { "Expected|Value" },
            "Kiểm tra tổng số slide trong bài trình chiếu (Expected/Value = số nguyên, vd 6)."),
        new("pptSlideText", "PowerPoint: Nội dung chữ trên slide", new[] { "Target", "Expected", "Value", "Accept" }, new[] { "Expected|Value|Accept" },
            "Target: số thứ tự slide (1-based, bỏ trống = mọi slide). Expected/Value/Accept: văn bản phải xuất hiện."),
        new("pptSlideHidden", "PowerPoint: Ẩn slide (Hide Slide)", new[] { "Target", "Value" }, new[] { "Target" },
            "Target: số thứ tự slide (1-based). Value: true (đã ẩn, mặc định) hoặc false (hiện)."),
        new("pptTransition", "PowerPoint: Hiệu ứng chuyển cảnh (Transition)", new[] { "Target", "Expected", "Value" }, Array.Empty<string>(),
            "Target: số slide (bỏ trống = ít nhất 1 slide). Expected/Value: tên hiệu ứng (vd fade, push, wipe, split)."),
        new("pptAnimation", "PowerPoint: Hiệu ứng động cơ bản (Animation)", new[] { "Target", "Value" }, Array.Empty<string>(),
            "Target: số slide. Kiểm tra slide có <p:timing> chứa hiệu ứng animation."),
        new("pptNotesContains", "PowerPoint: Ghi chú diễn giả (Speaker Notes)", new[] { "Target", "Expected", "Value" }, new[] { "Expected|Value" },
            "Target: số slide. Expected/Value: chuỗi phải có trong ghi chú."),
        new("pptSectionExists", "PowerPoint: Phân mục slide (Section)", new[] { "Expected", "Value" }, new[] { "Expected|Value" },
            "Kiểm tra tên section trong presentation.xml (<p14:section name=\"...\">)."),
        new("pptSmartArtExists", "PowerPoint: Sơ đồ SmartArt", new[] { "Target", "Value" }, Array.Empty<string>(),
            "Kiểm tra có đối tượng SmartArt (dgm:relIds) trên slide."),
        new("pptSlideSize", "PowerPoint: Kích thước trang chiếu (Slide Size)", new[] { "Expected", "Value" }, new[] { "Expected|Value" },
            "Expected/Value: widescreen (16:9) | standard (4:3)."),
        new("pptAccessibility", "PowerPoint: Trợ năng (Alt Text hình ảnh)", new[] { "Target", "Expected", "Value" }, Array.Empty<string>(),
            "Kiểm tra hình ảnh/shape trên slide có mô tả Alt Text."),
        new("pptSlideLayout", "PowerPoint: Bố cục slide (Slide Layout)", new[] { "Target", "Expected", "Value" }, new[] { "Expected|Value" },
            "Target: số slide. Expected/Value: tên layout (vd Title and Content, Two Content, Section Header, Comparison, Blank)."),
        new("pptMasterTheme", "PowerPoint: Slide Master, Theme, Footer & Slide Number", new[] { "Target", "Property", "Expected", "Value" }, new[] { "Property" },
            "Property: themeName, majorFont, minorFont, slideNumber, footer, date."),
        new("pptSlideBackground", "PowerPoint: Nền slide (Background Fill)", new[] { "Target", "Property", "Expected", "Value" }, new[] { "Property" },
            "Property: solid (Expected = RRGGBB), gradient, picture."),
        new("pptTextFormat", "PowerPoint: Định dạng chữ, cột, bullet & hyperlink", new[] { "Target", "Property", "Expected", "Value" }, new[] { "Property" },
            "Property: bold, italic, fontSize (pt), fontName, fontColor (RRGGBB), columns, bullet, numbered, hyperlink."),
        new("pptTable", "PowerPoint: Bảng biểu trên slide (Table)", new[] { "Target", "Property", "Expected", "Value" }, Array.Empty<string>(),
            "Property: exists, minRows, minCols, cellText, headerRow, bandedRows, style."),
        new("pptChart", "PowerPoint: Biểu đồ nhúng trên slide (Chart)", new[] { "Property", "Expected", "Value" }, Array.Empty<string>(),
            "Property: exists, type (bar|line|pie|area|scatter), title, legend, dataLabels, chartStyle."),
        new("pptShape", "PowerPoint: Hình khối, Ảnh, Nhóm, Xoay, Crop, 3D & SmartArt Text", new[] { "Target", "Property", "Expected", "Value" }, new[] { "Property" },
            "Property: shapeCount, shapeType (rect|ellipse|rightArrow|star5...), pictureCount, grouped, rotation, crop, model3D, smartArtText."),
        new("pptTransitionAdvanced", "PowerPoint: Chuyển cảnh nâng cao (Thời lượng, Hướng, Tự chuyển, Apply to All)", new[] { "Target", "Property", "Expected", "Value" }, new[] { "Property" },
            "Property: duration (giây), direction (l|r|u|d...), advanceAfter (giây), advanceOnClick (true|false), applyToAll, sound."),
        new("pptAnimationAdvanced", "PowerPoint: Hiệu ứng động nâng cao (Loại, Trigger, Số lượng, Delay)", new[] { "Target", "Property", "Expected", "Value" }, new[] { "Property" },
            "Property: effectType (entrance|emphasis|exit|path), trigger (onClick|withPrevious|afterPrevious), count, delay (giây)."),
        new("pptMedia", "PowerPoint: Âm thanh & Video (Media Playback)", new[] { "Target", "Property" }, new[] { "Property" },
            "Property: exists, autoPlay, loop, hideWhileNotPlaying, trimmed."),
        new("pptPresentationProperty", "PowerPoint: Thuộc tính file, Custom Slide Show & Comments", new[] { "Property", "Expected", "Value" }, new[] { "Property" },
            "Property: title, subject, creator, keywords, category, customShow, comments."),
    };

    public static CheckSpec? Find(string? type) => All.FirstOrDefault(s => s.Type == type);
}
