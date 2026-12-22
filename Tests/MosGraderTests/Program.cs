using System.IO.Compression;
using System.Text;
using ExamEngine;

int passed = 0, failed = 0;
var tmp = Path.Combine(Path.GetTempPath(), "MosGraderTests_" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(tmp);

void Assert(string name, bool condition, string detail = "")
{
    if (condition)
    {
        passed++;
        Console.WriteLine($"  [PASS] {name}");
    }
    else
    {
        failed++;
        Console.WriteLine($"  [FAIL] {name}" + (detail.Length > 0 ? $" — {detail}" : ""));
    }
}

void WriteZip(string path, Dictionary<string, string> entries)
{
    if (File.Exists(path)) File.Delete(path);
    using var fs = File.Create(path);
    using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
    foreach (var kv in entries)
    {
        var e = zip.CreateEntry(kv.Key, CompressionLevel.Optimal);
        using var sw = new StreamWriter(e.Open(), new UTF8Encoding(false));
        sw.Write(kv.Value);
    }
}

try
{
    Console.WriteLine("=== 1. MO-210 Excel Extended Checkers ===");
    var xlBase = Path.Combine(tmp, "xl_base.xlsx");
    WorkbookBuilder.Build(new WorkbookSpec
    {
        Sheets = new() { new SheetSpec { Name = "Sales", Blocks = new() { new BlockSpec { At = "A1", Rows = new() } } } }
    }, xlBase);

    // Inject chart + style + drawing alt text into a copy for pass case
    var xlPass = Path.Combine(tmp, "xl_pass.xlsx");
    File.Copy(xlBase, xlPass, true);
    using (var zip = ZipFile.Open(xlPass, ZipArchiveMode.Update))
    {
        void Add(string name, string xml)
        {
            var e = zip.CreateEntry(name);
            using var sw = new StreamWriter(e.Open(), new UTF8Encoding(false));
            sw.Write(xml);
        }
        Add("xl/charts/chart1.xml",
            "<c:chartSpace xmlns:c='http://schemas.openxmlformats.org/drawingml/2006/chart'><c:style val='10'/><c:chart><c:title/><c:legend/><c:plotArea><c:barChart><c:dLbls/></c:barChart><c:valAx><c:majorGridlines/></c:valAx></c:plotArea></c:chart></c:chartSpace>");
        Add("xl/charts/style1.xml",
            "<cs:chartStyle xmlns:cs='http://schemas.microsoft.com/office/drawing/2012/chartStyle' id='251'/>");
        Add("xl/drawings/drawing1.xml",
            "<xdr:wsDr xmlns:xdr='http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing'><xdr:twoCellAnchor><xdr:graphicFrame><xdr:nvGraphicFramePr><xdr:cNvPr id='2' name='Chart 1' descr='Doanh thu theo quý'/></xdr:nvGraphicFramePr></xdr:graphicFrame></xdr:twoCellAnchor></xdr:wsDr>");
    }

    Assert("chartStyle pass (style*.xml id=251)", Grader.GradeCheck(xlPass, new CheckDef { Type = "chartStyle", Expected = "251" }).Passed);
    Assert("chartStyle pass (<c:style val=10>)", Grader.GradeCheck(xlPass, new CheckDef { Type = "chartStyle", Expected = "10" }).Passed);
    Assert("chartStyle fail on base workbook", !Grader.GradeCheck(xlBase, new CheckDef { Type = "chartStyle", Expected = "251" }).Passed);
    Assert("quickLayout pass (title,legend,dataLabels)", Grader.GradeCheck(xlPass, new CheckDef { Type = "quickLayout", Expected = "title,legend,dataLabels" }).Passed);
    Assert("quickLayout fail on base workbook", !Grader.GradeCheck(xlBase, new CheckDef { Type = "quickLayout", Expected = "title,legend,dataLabels" }).Passed);
    Assert("accessibility chartAltText pass", Grader.GradeCheck(xlPass, new CheckDef { Type = "accessibility", Property = "chartAltText" }).Passed);
    Assert("accessibility sheetNames pass (Sales)", Grader.GradeCheck(xlPass, new CheckDef { Type = "accessibility", Property = "sheetNames" }).Passed);

    // Additional Excel MO-210 checks: sheetOrder, chartSheet, printTitles, pageBreaks, workbookInspect
    var xlAdv = Path.Combine(tmp, "xl_adv.xlsx");
    WorkbookBuilder.Build(new WorkbookSpec
    {
        Sheets = new()
        {
            new SheetSpec { Name = "Summary", Blocks = new() },
            new SheetSpec { Name = "Details", Blocks = new() }
        }
    }, xlAdv);
    using (var zip = ZipFile.Open(xlAdv, ZipArchiveMode.Update))
    {
        void ReplaceOrAdd(string name, string xml)
        {
            zip.GetEntry(name)?.Delete();
            var e = zip.CreateEntry(name);
            using var sw = new StreamWriter(e.Open(), new UTF8Encoding(false));
            sw.Write(xml);
        }
        ReplaceOrAdd("xl/chartsheets/sheet1.xml", "<chartsheet/>");
        ReplaceOrAdd("xl/workbook.xml",
            "<workbook xmlns='http://schemas.openxmlformats.org/spreadsheetml/2006/main'><sheets><sheet name='Summary' sheetId='1' r:id='rId1' xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships'/><sheet name='Details' sheetId='2' r:id='rId2' xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships'/><sheet name='SalesChart' sheetId='3' r:id='rId3' xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships'/></sheets><definedNames><definedName name='_xlnm.Print_Titles' localSheetId='0'>Summary!$1:$2</definedName></definedNames></workbook>");
        ReplaceOrAdd("xl/worksheets/sheet1.xml",
            "<worksheet xmlns='http://schemas.openxmlformats.org/spreadsheetml/2006/main'><sheetData/><printOptions gridLines='1' headings='1'/><pageSetup fitToWidth='1' fitToHeight='0'/><rowBreaks count='1'><brk id='25' man='1'/></rowBreaks></worksheet>");
        ReplaceOrAdd("docProps/core.xml",
            "<cp:coreProperties xmlns:cp='http://schemas.openxmlformats.org/package/2006/metadata/core-properties' xmlns:dc='http://purl.org/dc/elements/1.1/'><dc:creator></dc:creator></cp:coreProperties>");
    }
    Assert("sheetOrder before pass", Grader.GradeCheck(xlAdv, new CheckDef { Type = "sheetOrder", Sheet = "Summary", Property = "before", Expected = "Details" }).Passed);
    Assert("sheetOrder fail wrong order", !Grader.GradeCheck(xlAdv, new CheckDef { Type = "sheetOrder", Sheet = "Details", Property = "before", Expected = "Summary" }).Passed);
    Assert("chartSheet pass (SalesChart)", Grader.GradeCheck(xlAdv, new CheckDef { Type = "chartSheet", Expected = "SalesChart" }).Passed);
    Assert("printTitles rows pass", Grader.GradeCheck(xlAdv, new CheckDef { Type = "printTitles", Property = "rows", Expected = "1:2" }).Passed);
    Assert("printTitles gridlines pass", Grader.GradeCheck(xlAdv, new CheckDef { Type = "printTitles", Property = "gridlines" }).Passed);
    Assert("printTitles fitToWidth pass", Grader.GradeCheck(xlAdv, new CheckDef { Type = "printTitles", Property = "fitToWidth", Expected = "1" }).Passed);
    Assert("pageBreaks row 25 pass", Grader.GradeCheck(xlAdv, new CheckDef { Type = "pageBreaks", Property = "row", Expected = "25" }).Passed);
    Assert("workbookInspect noPersonalInfo pass", Grader.GradeCheck(xlAdv, new CheckDef { Type = "workbookInspect", Property = "noPersonalInfo" }).Passed);
    Assert("workbookInspect noComments pass", Grader.GradeCheck(xlAdv, new CheckDef { Type = "workbookInspect", Property = "noComments" }).Passed);
    Assert("workbookInspect noHiddenSheets pass", Grader.GradeCheck(xlAdv, new CheckDef { Type = "workbookInspect", Property = "noHiddenSheets" }).Passed);

    Console.WriteLine("\n=== 2. MO-110 Word OOXML Checkers ===");
    var docxFail = Path.Combine(tmp, "word_fail.docx");
    WordGrader.WriteMinimalDocx(docxFail, new (string, string?)[] { ("Báo cáo mẫu", null), ("Nội dung cơ bản", null) });

    var docxPass = Path.Combine(tmp, "word_pass.docx");
    WriteZip(docxPass, new Dictionary<string, string>
    {
        ["word/document.xml"] =
            "<w:document xmlns:w='http://schemas.openxmlformats.org/wordprocessingml/2006/main' xmlns:wp='http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing'>" +
            "<w:body>" +
            "<w:p><w:pPr><w:pStyle w:val='Heading1'/></w:pPr><w:r><w:t>Tổng quan dự án</w:t></w:r></w:p>" +
            "<w:p><w:r><w:instrText> TOC \\o \"1-3\" </w:instrText></w:r></w:p>" +
            "<w:p><w:r><w:drawing><wp:inline><wp:docPr id='1' name='Pic1' descr='Biểu đồ tiến độ'/></wp:inline></w:drawing></w:r></w:p>" +
            "<w:tbl><w:tblPr><w:tblStyle w:val='GridTable4-Accent1'/></w:tblPr>" +
            "<w:tr><w:tc><w:p><w:r><w:t>H1</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>H2</w:t></w:r></w:p></w:tc></w:tr>" +
            "<w:tr><w:tc><w:p><w:r><w:t>A</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>B</w:t></w:r></w:p></w:tc></w:tr>" +
            "</w:tbl>" +
            "<w:sectPr><w:pgSz w:w='15840' w:h='12240' w:orient='landscape'/><w:cols w:num='2'/></w:sectPr>" +
            "</w:body></w:document>",
        ["word/header1.xml"] = "<w:hdr xmlns:w='http://schemas.openxmlformats.org/wordprocessingml/2006/main'><w:p><w:r><w:t>MosPractice Header</w:t></w:r></w:p></w:hdr>",
        ["word/footnotes.xml"] = "<w:footnotes xmlns:w='http://schemas.openxmlformats.org/wordprocessingml/2006/main'><w:footnote w:id='1'><w:p><w:r><w:t>Nguồn tham khảo MOS</w:t></w:r></w:p></w:footnote></w:footnotes>",
        ["word/settings.xml"] = "<w:settings xmlns:w='http://schemas.openxmlformats.org/wordprocessingml/2006/main'><w:trackRevisions/></w:settings>",
        ["docProps/core.xml"] = "<cp:coreProperties xmlns:cp='http://schemas.openxmlformats.org/package/2006/metadata/core-properties' xmlns:dc='http://purl.org/dc/elements/1.1/'><dc:subject>MOS-Word</dc:subject></cp:coreProperties>"
    });

    Assert("wordTextContains pass", WordGrader.Run(docxPass, new CheckDef { Type = "wordTextContains", Expected = "Tổng quan dự án" }).Passed);
    Assert("wordTextContains fail", !WordGrader.Run(docxFail, new CheckDef { Type = "wordTextContains", Expected = "Không tồn tại" }).Passed);
    Assert("wordParagraphStyle pass", WordGrader.Run(docxPass, new CheckDef { Type = "wordParagraphStyle", Target = "Tổng quan", Expected = "Heading1" }).Passed);
    Assert("wordParagraphStyle fail", !WordGrader.Run(docxFail, new CheckDef { Type = "wordParagraphStyle", Target = "Báo cáo", Expected = "Heading1" }).Passed);
    Assert("wordPageSetup landscape pass", WordGrader.Run(docxPass, new CheckDef { Type = "wordPageSetup", Property = "orientation", Value = "landscape" }).Passed);
    Assert("wordPageSetup landscape fail", !WordGrader.Run(docxFail, new CheckDef { Type = "wordPageSetup", Property = "orientation", Value = "landscape" }).Passed);
    Assert("wordHeaderFooter pass", WordGrader.Run(docxPass, new CheckDef { Type = "wordHeaderFooter", Property = "header", Expected = "MosPractice Header" }).Passed);
    Assert("wordHeaderFooter fail", !WordGrader.Run(docxFail, new CheckDef { Type = "wordHeaderFooter", Property = "header", Expected = "MosPractice Header" }).Passed);
    Assert("wordTableExists pass", WordGrader.Run(docxPass, new CheckDef { Type = "wordTableExists", Property = "minRows", Value = "2" }).Passed);
    Assert("wordTableExists fail", !WordGrader.Run(docxFail, new CheckDef { Type = "wordTableExists", Property = "minRows", Value = "2" }).Passed);
    Assert("wordTocExists pass", WordGrader.Run(docxPass, new CheckDef { Type = "wordTocExists" }).Passed);
    Assert("wordTocExists fail", !WordGrader.Run(docxFail, new CheckDef { Type = "wordTocExists" }).Passed);
    Assert("wordFootnoteExists pass", WordGrader.Run(docxPass, new CheckDef { Type = "wordFootnoteExists", Expected = "Nguồn tham khảo" }).Passed);
    Assert("wordFootnoteExists fail", !WordGrader.Run(docxFail, new CheckDef { Type = "wordFootnoteExists" }).Passed);
    Assert("wordTrackChanges pass", WordGrader.Run(docxPass, new CheckDef { Type = "wordTrackChanges", Value = "true" }).Passed);
    Assert("wordTrackChanges fail", !WordGrader.Run(docxFail, new CheckDef { Type = "wordTrackChanges", Value = "true" }).Passed);
    Assert("wordDocumentProperty pass", WordGrader.Run(docxPass, new CheckDef { Type = "wordDocumentProperty", Property = "subject", Expected = "MOS-Word" }).Passed);
    Assert("wordAccessibility pass", WordGrader.Run(docxPass, new CheckDef { Type = "wordAccessibility" }).Passed);

    // Full MO-110 Word Extended Checkers
    var docxFull = Path.Combine(tmp, "word_full.docx");
    WriteZip(docxFull, new Dictionary<string, string>
    {
        ["word/document.xml"] =
            "<w:document xmlns:w='http://schemas.openxmlformats.org/wordprocessingml/2006/main' xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships' xmlns:wp='http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing' xmlns:pic='http://schemas.openxmlformats.org/drawingml/2006/picture' xmlns:dgm='http://schemas.openxmlformats.org/drawingml/2006/diagram'>" +
            "<w:background w:color='EEF4FA'/>" +
            "<w:body>" +
            "<w:p><w:pPr><w:jc w:val='center'/><w:spacing w:line='360' w:after='240'/><w:shd w:fill='D9E1F2'/><w:pBdr><w:bottom w:val='single'/></w:pBdr><w:framePr w:dropCap='drop'/></w:pPr>" +
            "<w:bookmarkStart w:id='0' w:name='IntroSection'/><w:r><w:rPr><w:rFonts w:ascii='Calibri'/><w:b/><w:i/><w:sz w:val='28'/><w:color w:val='185ABD'/><w:highlight w:val='yellow'/></w:rPr><w:t>Tiêu đề chính</w:t></w:r><w:bookmarkEnd w:id='0'/></w:p>" +
            "<w:p><w:pPr><w:numPr><w:ilvl w:val='0'/><w:numId w:val='1'/></w:numPr></w:pPr><w:r><w:t>Mục danh sách 1</w:t></w:r></w:p>" +
            "<w:p><w:hyperlink r:id='rIdLink1'><w:r><w:t>MosPractice</w:t></w:r></w:hyperlink><w:r><w:br w:type='page'/></w:r></w:p>" +
            "<w:p><w:r><w:instrText> SEQ Figure </w:instrText></w:r><w:r><w:drawing><wp:anchor><wp:wrapSquare/><pic:pic/></wp:anchor></w:drawing></w:r><w:r><w:txbxContent><w:p><w:r><w:t>Box</w:t></w:r></w:p></w:txbxContent></w:r><dgm:relIds/></w:p>" +
            "<w:tbl><w:tblPr><w:tblLayout w:type='autofit'/></w:tblPr>" +
            "<w:tr><w:trPr><w:tblHeader/></w:trPr><w:tc><w:tcPr><w:gridSpan w:val='2'/><w:vAlign w:val='center'/></w:tcPr><w:p><w:r><w:t>Tiêu đề bảng</w:t></w:r></w:p></w:tc></w:tr>" +
            "<w:tr><w:tc><w:p><w:r><w:t>An</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>10</w:t></w:r></w:p></w:tc></w:tr>" +
            "<w:tr><w:tc><w:p><w:r><w:t>Bình</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>20</w:t></w:r></w:p></w:tc></w:tr>" +
            "</w:tbl>" +
            "<w:p><w:pPr><w:sectPr><w:type w:val='continuous'/></w:sectPr></w:pPr></w:p>" +
            "<w:sectPr><w:pgMar w:top='1440' w:bottom='1440' w:left='1440' w:right='1440'/><w:pgBorders><w:top w:val='single'/></w:pgBorders><w:lnNumType w:countBy='1'/></w:sectPr>" +
            "</w:body></w:document>",
        ["word/_rels/document.xml.rels"] = "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='rIdLink1' Type='http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink' Target='https://mospractice.app'/></Relationships>",
        ["word/numbering.xml"] = "<w:numbering xmlns:w='http://schemas.openxmlformats.org/wordprocessingml/2006/main'><w:abstractNum w:abstractNumId='0'><w:lvl w:ilvl='0'><w:numFmt w:val='bullet'/></w:lvl></w:abstractNum></w:numbering>",
        ["word/header1.xml"] = "<w:hdr xmlns:w='http://schemas.openxmlformats.org/wordprocessingml/2006/main'><w:p><w:r><w:pict id='PowerPlusWaterMarkObject123'/></w:r></w:p></w:hdr>",
        ["word/endnotes.xml"] = "<w:endnotes xmlns:w='http://schemas.openxmlformats.org/wordprocessingml/2006/main'><w:endnote w:id='1'><w:p><w:r><w:t>Ghi chú cuối tài liệu</w:t></w:r></w:p></w:endnote></w:endnotes>",
        ["word/comments.xml"] = "<w:comments xmlns:w='http://schemas.openxmlformats.org/wordprocessingml/2006/main'><w:comment w:id='0'><w:p><w:r><w:t>Cần duyệt lại</w:t></w:r></w:p></w:comment></w:comments>",
        ["word/commentsExtended.xml"] = "<w15:commentsEx xmlns:w15='http://schemas.microsoft.com/office/word/2012/wordml'><w15:commentEx w15:paraId='1' w15:done='1'/></w15:commentsEx>"
    });
    Assert("wordFontFormat bold+size+color+highlight pass",
        WordGrader.Run(docxFull, new CheckDef { Type = "wordFontFormat", Target = "Tiêu đề chính", Property = "fontSize", Expected = "14" }).Passed &&
        WordGrader.Run(docxFull, new CheckDef { Type = "wordFontFormat", Target = "Tiêu đề chính", Property = "fontColor", Expected = "185ABD" }).Passed &&
        WordGrader.Run(docxFull, new CheckDef { Type = "wordFontFormat", Target = "Tiêu đề chính", Property = "highlight", Expected = "yellow" }).Passed);
    Assert("wordParagraphFormat alignment+lineSpacing+dropCap pass",
        WordGrader.Run(docxFull, new CheckDef { Type = "wordParagraphFormat", Target = "Tiêu đề chính", Property = "alignment", Expected = "center" }).Passed &&
        WordGrader.Run(docxFull, new CheckDef { Type = "wordParagraphFormat", Target = "Tiêu đề chính", Property = "lineSpacing", Expected = "1.5" }).Passed &&
        WordGrader.Run(docxFull, new CheckDef { Type = "wordParagraphFormat", Target = "Tiêu đề chính", Property = "dropCap" }).Passed);
    Assert("wordList bullet pass & fail on starter",
        WordGrader.Run(docxFull, new CheckDef { Type = "wordList", Property = "bullet" }).Passed &&
        !WordGrader.Run(docxFail, new CheckDef { Type = "wordList", Property = "bullet" }).Passed);
    Assert("wordBreak page + sectionContinuous pass",
        WordGrader.Run(docxFull, new CheckDef { Type = "wordBreak", Expected = "page" }).Passed &&
        WordGrader.Run(docxFull, new CheckDef { Type = "wordBreak", Expected = "sectionContinuous" }).Passed);
    Assert("wordBookmark pass", WordGrader.Run(docxFull, new CheckDef { Type = "wordBookmark", Expected = "IntroSection" }).Passed);
    Assert("wordHyperlink pass", WordGrader.Run(docxFull, new CheckDef { Type = "wordHyperlink", Expected = "mospractice.app" }).Passed);
    Assert("wordPageDesign pageColor+border+margin+watermark+lineNumbers pass",
        WordGrader.Run(docxFull, new CheckDef { Type = "wordPageDesign", Property = "pageColor", Expected = "EEF4FA" }).Passed &&
        WordGrader.Run(docxFull, new CheckDef { Type = "wordPageDesign", Property = "pageBorder" }).Passed &&
        WordGrader.Run(docxFull, new CheckDef { Type = "wordPageDesign", Property = "marginTop", Expected = "1" }).Passed &&
        WordGrader.Run(docxFull, new CheckDef { Type = "wordPageDesign", Property = "watermark" }).Passed &&
        WordGrader.Run(docxFull, new CheckDef { Type = "wordPageDesign", Property = "lineNumbers" }).Passed);
    Assert("wordTableAdvanced headerRepeat+merged+sorted pass",
        WordGrader.Run(docxFull, new CheckDef { Type = "wordTableAdvanced", Property = "headerRowRepeat" }).Passed &&
        WordGrader.Run(docxFull, new CheckDef { Type = "wordTableAdvanced", Property = "mergedCells" }).Passed &&
        WordGrader.Run(docxFull, new CheckDef { Type = "wordTableAdvanced", Property = "sorted", Expected = "asc" }).Passed);
    Assert("wordReference endnote+caption pass",
        WordGrader.Run(docxFull, new CheckDef { Type = "wordReference", Property = "endnote", Expected = "cuối tài liệu" }).Passed &&
        WordGrader.Run(docxFull, new CheckDef { Type = "wordReference", Property = "caption" }).Passed);
    Assert("wordGraphic picture+textBox+smartArt+wrapText pass",
        WordGrader.Run(docxFull, new CheckDef { Type = "wordGraphic", Property = "pictureCount", Expected = "1" }).Passed &&
        WordGrader.Run(docxFull, new CheckDef { Type = "wordGraphic", Property = "textBoxCount", Expected = "1" }).Passed &&
        WordGrader.Run(docxFull, new CheckDef { Type = "wordGraphic", Property = "smartArtExists" }).Passed &&
        WordGrader.Run(docxFull, new CheckDef { Type = "wordGraphic", Property = "wrapText", Expected = "square" }).Passed);
    Assert("wordComment contains+resolved pass",
        WordGrader.Run(docxFull, new CheckDef { Type = "wordComment", Property = "contains", Expected = "Cần duyệt lại" }).Passed &&
        WordGrader.Run(docxFull, new CheckDef { Type = "wordComment", Property = "resolved" }).Passed);

    Console.WriteLine("\n=== 3. MO-310 PowerPoint OOXML Checkers ===");
    var pptFail = Path.Combine(tmp, "ppt_fail.pptx");
    PptGrader.WriteMinimalPptx(pptFail, new[] { "Slide 1", "Slide 2" }, widescreen: false);

    var pptPass = Path.Combine(tmp, "ppt_pass.pptx");
    WriteZip(pptPass, new Dictionary<string, string>
    {
        ["ppt/presentation.xml"] =
            "<p:presentation xmlns:p='http://schemas.openxmlformats.org/presentationml/2006/main' xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships' xmlns:p14='http://schemas.microsoft.com/office/powerpoint/2010/main'>" +
            "<p:sldIdLst><p:sldId id='256' r:id='rId1'/><p:sldId id='257' r:id='rId2'/><p:sldId id='258' r:id='rId3'/></p:sldIdLst>" +
            "<p:sldSz cx='12192000' cy='6858000'/>" +
            "<p:extLst><p:ext><p14:sectionLst><p14:section name='Mở đầu'/></p14:sectionLst></p:ext></p:extLst>" +
            "</p:presentation>",
        ["ppt/slides/slide1.xml"] =
            "<p:sld xmlns:p='http://schemas.openxmlformats.org/presentationml/2006/main' xmlns:a='http://schemas.openxmlformats.org/drawingml/2006/main'>" +
            "<p:cSld><p:spTree><p:sp><p:nvSpPr><p:cNvPr id='2' name='Title' descr='Logo công ty'/></p:nvSpPr><p:txBody><a:p><a:r><a:t>Chào mừng MOS</a:t></a:r></a:p></p:txBody></p:sp></p:spTree></p:cSld>" +
            "<p:transition><p:fade/></p:transition><p:timing><p:tnLst><p:par/></p:tnLst></p:timing></p:sld>",
        ["ppt/slides/slide2.xml"] =
            "<p:sld xmlns:p='http://schemas.openxmlformats.org/presentationml/2006/main' xmlns:dgm='http://schemas.openxmlformats.org/drawingml/2006/diagram'>" +
            "<p:cSld><p:spTree><dgm:relIds/></p:spTree></p:cSld></p:sld>",
        ["ppt/slides/slide3.xml"] =
            "<p:sld show='0' xmlns:p='http://schemas.openxmlformats.org/presentationml/2006/main'><p:cSld><p:spTree/></p:cSld></p:sld>",
        ["ppt/notesSlides/notesSlide1.xml"] =
            "<p:notes xmlns:p='http://schemas.openxmlformats.org/presentationml/2006/main' xmlns:a='http://schemas.openxmlformats.org/drawingml/2006/main'><p:cSld><p:spTree><p:sp><p:txBody><a:p><a:r><a:t>Ghi chú mở màn</a:t></a:r></a:p></p:txBody></p:sp></p:spTree></p:cSld></p:notes>"
    });

    Assert("pptSlideCount pass (3)", PptGrader.Run(pptPass, new CheckDef { Type = "pptSlideCount", Expected = "3" }).Passed);
    Assert("pptSlideCount fail (3 vs 2)", !PptGrader.Run(pptFail, new CheckDef { Type = "pptSlideCount", Expected = "3" }).Passed);
    Assert("pptSlideText pass", PptGrader.Run(pptPass, new CheckDef { Type = "pptSlideText", Target = "1", Expected = "Chào mừng MOS" }).Passed);
    Assert("pptSlideHidden pass (slide 3)", PptGrader.Run(pptPass, new CheckDef { Type = "pptSlideHidden", Target = "3", Value = "true" }).Passed);
    Assert("pptSlideHidden fail (slide 1)", !PptGrader.Run(pptPass, new CheckDef { Type = "pptSlideHidden", Target = "1", Value = "true" }).Passed);
    Assert("pptTransition fade pass", PptGrader.Run(pptPass, new CheckDef { Type = "pptTransition", Target = "1", Expected = "fade" }).Passed);
    Assert("pptTransition fail on starter", !PptGrader.Run(pptFail, new CheckDef { Type = "pptTransition", Target = "1", Expected = "fade" }).Passed);
    Assert("pptAnimation pass", PptGrader.Run(pptPass, new CheckDef { Type = "pptAnimation", Target = "1" }).Passed);
    Assert("pptNotesContains pass", PptGrader.Run(pptPass, new CheckDef { Type = "pptNotesContains", Target = "1", Expected = "Ghi chú mở màn" }).Passed);
    Assert("pptSectionExists pass", PptGrader.Run(pptPass, new CheckDef { Type = "pptSectionExists", Expected = "Mở đầu" }).Passed);
    Assert("pptSmartArtExists pass", PptGrader.Run(pptPass, new CheckDef { Type = "pptSmartArtExists", Target = "2" }).Passed);
    Assert("pptSlideSize widescreen pass", PptGrader.Run(pptPass, new CheckDef { Type = "pptSlideSize", Expected = "widescreen" }).Passed);
    Assert("pptSlideSize widescreen fail on 4:3", !PptGrader.Run(pptFail, new CheckDef { Type = "pptSlideSize", Expected = "widescreen" }).Passed);
    Assert("pptAccessibility pass", PptGrader.Run(pptPass, new CheckDef { Type = "pptAccessibility", Target = "1", Expected = "Logo" }).Passed);

    // Full MO-310 PowerPoint Extended Checkers
    var pptFull = Path.Combine(tmp, "ppt_full.pptx");
    WriteZip(pptFull, new Dictionary<string, string>
    {
        ["ppt/presentation.xml"] =
            "<p:presentation xmlns:p='http://schemas.openxmlformats.org/presentationml/2006/main' xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships'>" +
            "<p:sldIdLst><p:sldId id='256' r:id='rId1'/></p:sldIdLst>" +
            "<p:sldSz cx='12192000' cy='6858000'/>" +
            "<p:custShowLst><p:custShow name='ExecutiveSummary' id='0'/></p:custShowLst></p:presentation>",
        ["ppt/theme/theme1.xml"] =
            "<a:theme xmlns:a='http://schemas.openxmlformats.org/drawingml/2006/main' name='Facet'><a:themeElements><a:fontScheme name='Office'><a:majorFont><a:latin typeface='Segoe UI'/></a:majorFont><a:minorFont><a:latin typeface='Calibri'/></a:minorFont></a:fontScheme></a:themeElements></a:theme>",
        ["ppt/slideLayouts/slideLayout2.xml"] =
            "<p:sldLayout xmlns:p='http://schemas.openxmlformats.org/presentationml/2006/main'><p:cSld name='Two Content'/></p:sldLayout>",
        ["ppt/slides/_rels/slide1.xml.rels"] =
            "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='rId1' Type='http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout' Target='../slideLayouts/slideLayout2.xml'/></Relationships>",
        ["ppt/slides/slide1.xml"] =
            "<p:sld xmlns:p='http://schemas.openxmlformats.org/presentationml/2006/main' xmlns:a='http://schemas.openxmlformats.org/drawingml/2006/main' xmlns:p14='http://schemas.microsoft.com/office/powerpoint/2010/main' xmlns:am3d='http://schemas.microsoft.com/office/drawing/2017/model3d'>" +
            "<p:cSld><p:bg><p:bgPr><a:solidFill><a:srgbClr val='FFF4F0'/></a:solidFill></p:bgPr></p:bg>" +
            "<p:spTree>" +
            "<p:sp><p:nvSpPr><p:cNvPr id='2' name='SlideNum'/><p:nvPr><p:ph type='sldNum'/></p:nvPr></p:nvSpPr><p:spPr><a:xfrm rot='5400000'/><a:prstGeom prst='rightArrow'/></p:spPr>" +
            "<p:txBody><a:bodyPr numCol='2'/><a:p><a:pPr><a:buChar char='•'/></a:pPr><a:r><a:rPr b='1' sz='2400'><a:solidFill><a:srgbClr val='C43E1C'/></a:solidFill><a:latin typeface='Segoe UI'/><a:hlinkClick/></a:rPr><a:t>MOS Slide</a:t></a:r></a:p></p:txBody></p:sp>" +
            "<p:pic><p:blipFill><a:srcRect l='10000'/></p:blipFill></p:pic>" +
            "<p:grpSp><p:grpSp/></p:grpSp>" +
            "<am3d:model3d/>" +
            "<a:tbl><a:tblPr firstRow='1' bandRow='1'><a:tableStyleId>{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}</a:tableStyleId></a:tblPr><a:tr><a:tc><a:txBody><a:p><a:r><a:t>Doanh thu</a:t></a:r></a:p></a:txBody></a:tc><a:tc/></a:tr><a:tr><a:tc/><a:tc/></a:tr></a:tbl>" +
            "<p:nvPr><a:videoFile/></p:nvPr><p14:media><p14:trim st='1000' end='5000'/></p14:media>" +
            "</p:spTree></p:cSld>" +
            "<p:transition p14:dur='1500' advTm='3000' advClick='0'><p:push dir='l'/><p:sndAc/></p:transition>" +
            "<p:timing><p:tnLst><p:par><p:cTn presetClass='entr' nodeType='withEffect' repeatCount='indefinite'><p:stCondLst><p:cond delay='1000'/></p:stCondLst></p:cTn><p:cMediaNode showWhenStopped='0'/></p:par></p:tnLst></p:timing>" +
            "</p:sld>",
        ["ppt/charts/chart1.xml"] =
            "<c:chartSpace xmlns:c='http://schemas.openxmlformats.org/drawingml/2006/chart'><c:style val='12'/><c:chart><c:title><c:tx><c:rich><a:p xmlns:a='http://schemas.openxmlformats.org/drawingml/2006/main'><a:r><a:t>Biểu đồ Q1</a:t></a:r></a:p></c:rich></c:tx></c:title><c:plotArea><c:barChart><c:dLbls/></c:barChart></c:plotArea><c:legend/></c:chart></c:chartSpace>",
        ["ppt/diagrams/data1.xml"] =
            "<dgm:dataModel xmlns:dgm='http://schemas.openxmlformats.org/drawingml/2006/diagram' xmlns:a='http://schemas.openxmlformats.org/drawingml/2006/main'><a:t>Bước 1 Khởi động</a:t></dgm:dataModel>",
        ["ppt/comments/comment1.xml"] =
            "<p:cmLst xmlns:p='http://schemas.openxmlformats.org/presentationml/2006/main'><p:cm><p:text>Bổ sung biểu đồ</p:text></p:cm></p:cmLst>",
        ["docProps/core.xml"] =
            "<cp:coreProperties xmlns:cp='http://schemas.openxmlformats.org/package/2006/metadata/core-properties' xmlns:dc='http://purl.org/dc/elements/1.1/'><dc:title>MOS Deck 2026</dc:title></cp:coreProperties>"
    });
    Assert("pptSlideLayout pass (Two Content)", PptGrader.Run(pptFull, new CheckDef { Type = "pptSlideLayout", Target = "1", Expected = "Two Content" }).Passed);
    Assert("pptMasterTheme theme+font+slideNumber pass",
        PptGrader.Run(pptFull, new CheckDef { Type = "pptMasterTheme", Property = "themeName", Expected = "Facet" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptMasterTheme", Property = "majorFont", Expected = "Segoe UI" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptMasterTheme", Target = "1", Property = "slideNumber" }).Passed);
    Assert("pptSlideBackground solid pass", PptGrader.Run(pptFull, new CheckDef { Type = "pptSlideBackground", Target = "1", Property = "solid", Expected = "FFF4F0" }).Passed);
    Assert("pptTextFormat bold+size+color+columns+bullet+hyperlink pass",
        PptGrader.Run(pptFull, new CheckDef { Type = "pptTextFormat", Target = "1", Property = "bold" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptTextFormat", Target = "1", Property = "fontSize", Expected = "24" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptTextFormat", Target = "1", Property = "fontColor", Expected = "C43E1C" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptTextFormat", Target = "1", Property = "columns", Expected = "2" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptTextFormat", Target = "1", Property = "bullet" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptTextFormat", Target = "1", Property = "hyperlink" }).Passed);
    Assert("pptTable minRows+cellText+headerRow+bandedRows pass",
        PptGrader.Run(pptFull, new CheckDef { Type = "pptTable", Target = "1", Property = "minRows", Expected = "2" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptTable", Target = "1", Property = "cellText", Expected = "Doanh thu" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptTable", Target = "1", Property = "headerRow" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptTable", Target = "1", Property = "bandedRows" }).Passed);
    Assert("pptChart type+title+legend+dataLabels+style pass",
        PptGrader.Run(pptFull, new CheckDef { Type = "pptChart", Property = "type", Expected = "bar" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptChart", Property = "title", Expected = "Biểu đồ Q1" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptChart", Property = "legend" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptChart", Property = "dataLabels" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptChart", Property = "chartStyle", Expected = "12" }).Passed);
    Assert("pptShape shapeType+pic+grouped+rot+crop+3D+smartArtText pass",
        PptGrader.Run(pptFull, new CheckDef { Type = "pptShape", Target = "1", Property = "shapeType", Expected = "rightArrow" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptShape", Target = "1", Property = "pictureCount", Expected = "1" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptShape", Target = "1", Property = "grouped" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptShape", Target = "1", Property = "rotation" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptShape", Target = "1", Property = "crop" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptShape", Target = "1", Property = "model3D" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptShape", Property = "smartArtText", Expected = "Khởi động" }).Passed);
    Assert("pptTransitionAdvanced dur+dir+advAfter+applyToAll+sound pass",
        PptGrader.Run(pptFull, new CheckDef { Type = "pptTransitionAdvanced", Target = "1", Property = "duration", Expected = "1.5" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptTransitionAdvanced", Target = "1", Property = "direction", Expected = "l" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptTransitionAdvanced", Target = "1", Property = "advanceAfter", Expected = "3" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptTransitionAdvanced", Property = "applyToAll" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptTransitionAdvanced", Target = "1", Property = "sound" }).Passed);
    Assert("pptAnimationAdvanced effectType+trigger+delay pass",
        PptGrader.Run(pptFull, new CheckDef { Type = "pptAnimationAdvanced", Target = "1", Property = "effectType", Expected = "entrance" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptAnimationAdvanced", Target = "1", Property = "trigger", Expected = "withPrevious" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptAnimationAdvanced", Target = "1", Property = "delay", Expected = "1" }).Passed);
    Assert("pptMedia exists+autoPlay+loop+hide+trimmed pass",
        PptGrader.Run(pptFull, new CheckDef { Type = "pptMedia", Target = "1", Property = "exists" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptMedia", Target = "1", Property = "autoPlay" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptMedia", Target = "1", Property = "loop" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptMedia", Target = "1", Property = "hideWhileNotPlaying" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptMedia", Target = "1", Property = "trimmed" }).Passed);
    Assert("pptPresentationProperty title+customShow+comments pass",
        PptGrader.Run(pptFull, new CheckDef { Type = "pptPresentationProperty", Property = "title", Expected = "MOS Deck 2026" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptPresentationProperty", Property = "customShow", Expected = "ExecutiveSummary" }).Passed &&
        PptGrader.Run(pptFull, new CheckDef { Type = "pptPresentationProperty", Property = "comments", Expected = "Bổ sung biểu đồ" }).Passed);

    Console.WriteLine("\n=== 4. Zero-Point Untouched Starter Verification (All 6 Sample Exams) ===");
    var samplesDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "AddIn", "Exams", "Samples"));
    var sampleFiles = Directory.GetFiles(samplesDir, "*.json").OrderBy(x => x).ToList();
    Assert("Found 6 sample exams", sampleFiles.Count == 6, $"Found {sampleFiles.Count} in {samplesDir}");
    foreach (var sf in sampleFiles)
    {
        var ex = Exam.Load(sf);
        var errs = ExamValidator.Validate(ex, samplesDir);
        var zeroErrs = ExamValidator.ValidateStarterZeroScore(ex, samplesDir);
        Assert($"Sample {ex.Id} ({ex.App}, {ex.Projects.Sum(p => p.Tasks.Count)} tasks) valid & 0 pts untouched",
            errs.Count == 0 && zeroErrs.Count == 0,
            string.Join(" | ", errs.Concat(zeroErrs)));
    }

    Console.WriteLine("\n=== 5. Phase 9: SolutionRecorder (OOXML Diff) & SeedVariant ===");
    var wordDiff = SolutionRecorder.SuggestChecks(docxFail, docxPass, "word");
    Assert("SolutionRecorder Word detects landscape + Heading1 + table + TOC + TrackChanges",
        wordDiff.Any(c => c.Type == "wordPageSetup") &&
        wordDiff.Any(c => c.Type == "wordParagraphStyle") &&
        wordDiff.Any(c => c.Type == "wordTableExists") &&
        wordDiff.Any(c => c.Type == "wordTocExists") &&
        wordDiff.Any(c => c.Type == "wordTrackChanges"));

    var pptDiff = SolutionRecorder.SuggestChecks(pptFail, pptPass, "powerpoint");
    Assert("SolutionRecorder PowerPoint detects slideCount + widescreen + hidden + transition + animation",
        pptDiff.Any(c => c.Type == "pptSlideCount") &&
        pptDiff.Any(c => c.Type == "pptSlideSize") &&
        pptDiff.Any(c => c.Type == "pptSlideHidden") &&
        pptDiff.Any(c => c.Type == "pptTransition") &&
        pptDiff.Any(c => c.Type == "pptAnimation"));

    var anyOfCheck = SolutionRecorder.WrapAnyOf(wordDiff.Take(2), 2);
    Assert("SolutionRecorder WrapAnyOf builds valid anyOf check", anyOfCheck.Type == "anyOf" && anyOfCheck.Checks?.Count == 2);

    var baseExcel = Exam.Load(Path.Combine(samplesDir, "mo210-sample-1.json"));
    var v1 = SeedVariant.ApplyToExam(baseExcel, "SV2026001");
    var v2 = SeedVariant.ApplyToExam(baseExcel, "SV2026001");
    Assert("SeedVariant is deterministic for same student seed",
        v1.Id == v2.Id && v1.Projects[0].Tasks[0].Checks[1].Expected == v2.Projects[0].Tasks[0].Checks[1].Expected);
    Assert("SeedVariant scales expected numeric value cleanly",
        v1.Projects[0].Tasks[0].Checks[1].Expected != baseExcel.Projects[0].Tasks[0].Checks[1].Expected);
}
finally
{
    try { Directory.Delete(tmp, true); } catch { }
}

Console.WriteLine($"\nRESULT: {passed} passed, {failed} failed.");
return failed == 0 ? 0 : 1;
