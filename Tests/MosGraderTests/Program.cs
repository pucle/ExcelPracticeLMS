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
}
finally
{
    try { Directory.Delete(tmp, true); } catch { }
}

Console.WriteLine($"\nRESULT: {passed} passed, {failed} failed.");
return failed == 0 ? 0 : 1;
