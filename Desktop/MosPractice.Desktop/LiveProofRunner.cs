using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using ExamEngine;

namespace MosPractice.Desktop;

/// <summary>
/// Captures real DrawToBitmap UI proofs (works even when screen is locked) and executes
/// real Office 16 No-Ctrl+S snapshot verification across Excel, Word, and PowerPoint.
/// </summary>
public static class LiveProofRunner
{
    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll")]
    private static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);

    public static int Run(string outDir)
    {
        Directory.CreateDirectory(outDir);
        using var oleFilter = OleMessageFilter.Register();

        // 1. Capture crisp real WinForms UI screenshots via DrawToBitmap
        CaptureForm(new DesktopHomeForm("excel", false), Path.Combine(outDir, "v6_desktop_home.png"));
        CaptureForm(new LoginMyItemsDialog(new SavedAuthSession { ServerUrl = SecureAuthStore.ResolveDefaultServerUrl() }), Path.Combine(outDir, "v2_login_redesigned.png"));
        CaptureForm(new PerAppGuideDialog("word"), Path.Combine(outDir, "v5_per_app_guide.png"));
        using (var bar = new BottomExamBarForm(null, "training", "excel", false, "float", new Size(1366, 768), 100))
        {
            bar.Show();
            bar.Size = new Size(1366, 204);
            bar.PerformLayout();
            Application.DoEvents();
            using var bmp = new Bitmap(bar.Width, bar.Height);
            bar.DrawToBitmap(bmp, new Rectangle(0, 0, bar.Width, bar.Height));
            bmp.Save(Path.Combine(outDir, "v4_bottom_bar_unhidden.png"), System.Drawing.Imaging.ImageFormat.Png);
            bar.EmergencyReleaseDock();
            bar.Close();
        }
        Console.WriteLine("[PASS] Captured 4 real UI screenshots (DesktopHome, Login, PerAppGuide, BottomExamBar)");

        // 2. Real Office 16 No-Ctrl+S snapshot test (Excel, Word, PowerPoint)
        var tmp = Path.Combine(Path.GetTempPath(), "MosNoCtrlS_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tmp);
        try
        {
            TestExcelNoCtrlS(tmp);
            TestWordNoCtrlS(tmp);
            TestPptNoCtrlS(tmp);
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch { }
        }

        Console.Out.Flush();
        TerminateProcess(GetCurrentProcess(), 0);
        return 0;
    }

    private static void CaptureForm(Form f, string path)
    {
        using (f)
        {
            f.StartPosition = FormStartPosition.Manual;
            f.Location = new Point(40, 40);
            f.Show();
            f.PerformLayout();
            f.Refresh();
            Application.DoEvents();
            using var bmp = new Bitmap(f.Width, f.Height);
            f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
            bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            f.Close();
        }
    }

    private static void TestExcelNoCtrlS(string tmp)
    {
        if (!OfficeComHost.IsOfficeInstalled("excel")) { Console.WriteLine("[SKIP] Excel not installed"); return; }
        var src = Path.Combine(tmp, "ex_src.xlsx");
        var snap = Path.Combine(tmp, "ex_snap.xlsx");
        var sampleJson = Directory.GetFiles(Directory.GetCurrentDirectory(), "*.json", SearchOption.AllDirectories)
            .FirstOrDefault(f => f.Contains("mo210", StringComparison.OrdinalIgnoreCase) || f.Contains("sample", StringComparison.OrdinalIgnoreCase));
        if (sampleJson != null)
        {
            var pkg = MosPackageLoader.Load(sampleJson, "training");
            if (pkg.Exam.Projects.FirstOrDefault()?.Workbook is { } wb)
                WorkbookBuilder.Build(wb, src);
        }
        if (!File.Exists(src))
        {
            var foundXlsx = Directory.GetFiles(Directory.GetCurrentDirectory(), "*.xlsx", SearchOption.AllDirectories).FirstOrDefault();
            if (foundXlsx == null) { Console.WriteLine("[SKIP] No sample .xlsx found"); return; }
            File.WriteAllBytes(src, File.ReadAllBytes(foundXlsx));
        }
        var diskWriteBefore = File.GetLastWriteTimeUtc(src);

        using var host = new OfficeComHost();
        host.OpenDocumentBottomDocked("excel", src, null, 0, null, "test-excel-no-ctrls");
        dynamic? doc = GetPrivateDoc(host);
        if (doc == null) { Console.WriteLine("[WARN] Excel COM doc handle not attached (WPS or headless COM)"); return; }
        doc.Worksheets[1].Range["Z99"].Value = "AFTER_NO_CTRL_S";

        var sw = Stopwatch.StartNew();
        host.SaveSnapshot(snap);
        sw.Stop();

        bool snapHasEdit = ZipContainsText(snap, "AFTER_NO_CTRL_S");
        bool diskHasEdit = ZipContainsText(src, "AFTER_NO_CTRL_S");
        var diskWriteAfter = File.GetLastWriteTimeUtc(src);
        Console.WriteLine($"[EXCEL No-Ctrl+S] method={host.LastSnapshotMethod} | ms={sw.ElapsedMilliseconds} | snapHasEdit={snapHasEdit} | diskUntouched={!diskHasEdit && diskWriteBefore == diskWriteAfter}");
    }

    private static void TestWordNoCtrlS(string tmp)
    {
        if (!OfficeComHost.IsOfficeInstalled("word")) { Console.WriteLine("[SKIP] Word not installed"); return; }
        var src = Path.Combine(tmp, "wd_src.docx");
        var snap = Path.Combine(tmp, "wd_snap.docx");
        CreateMinimalDocx(src, "BEFORE_WORD");
        var diskWriteBefore = File.GetLastWriteTimeUtc(src);

        string method;
        long ms;
        using (var host = new OfficeComHost())
        {
            host.OpenDocumentBottomDocked("word", src, null, 0, null, "test-word-no-ctrls");
            dynamic? doc = GetPrivateDoc(host);
            if (doc == null) { Console.WriteLine("[WARN] Word COM doc handle not attached"); return; }
            doc.Content.Text = "AFTER_WORD_NO_CTRL_S";

            var sw = Stopwatch.StartNew();
            host.SaveSnapshot(snap);
            sw.Stop();
            method = host.LastSnapshotMethod;
            ms = sw.ElapsedMilliseconds;
        }
        Thread.Sleep(400);

        bool snapHasEdit = ZipContainsText(snap, "AFTER_WORD_NO_CTRL_S");
        bool diskStillOld = ZipContainsText(src, "BEFORE_WORD");
        var diskWriteAfter = File.GetLastWriteTimeUtc(src);
        Console.WriteLine($"[WORD No-Ctrl+S] method={method} | ms={ms} | snapHasEdit={snapHasEdit} | diskUntouched={diskStillOld && diskWriteBefore == diskWriteAfter}");
    }

    private static void TestPptNoCtrlS(string tmp)
    {
        if (!OfficeComHost.IsOfficeInstalled("powerpoint")) { Console.WriteLine("[SKIP] PowerPoint not installed"); return; }
        var src = Path.Combine(tmp, "pp_src.pptx");
        var snap = Path.Combine(tmp, "pp_snap.pptx");
        var samplePpt = Path.Combine(AppContext.BaseDirectory, "Samples");
        // Find any existing .pptx in repo to avoid building raw pptx from scratch
        var foundPptx = Directory.GetFiles(Directory.GetCurrentDirectory(), "*.pptx", SearchOption.AllDirectories).FirstOrDefault();
        if (foundPptx == null) { Console.WriteLine("[SKIP] No sample .pptx found"); return; }
        File.WriteAllBytes(src, File.ReadAllBytes(foundPptx));
        var diskWriteBefore = File.GetLastWriteTimeUtc(src);

        using var host = new OfficeComHost();
        host.OpenDocumentBottomDocked("powerpoint", src, null, 0, null, "test-ppt-no-ctrls");
        dynamic? doc = GetPrivateDoc(host);
        if (doc == null) { Console.WriteLine("[WARN] PowerPoint COM doc handle not attached"); return; }
        if (doc.Slides.Count > 0 && doc.Slides[1].Shapes.Count > 0 && doc.Slides[1].Shapes[1].HasTextFrame != 0)
            doc.Slides[1].Shapes[1].TextFrame.TextRange.Text = "AFTER_PPT_NO_CTRL_S";

        var sw = Stopwatch.StartNew();
        host.SaveSnapshot(snap);
        sw.Stop();

        bool snapHasEdit = ZipContainsText(snap, "AFTER_PPT_NO_CTRL_S");
        var diskWriteAfter = File.GetLastWriteTimeUtc(src);
        Console.WriteLine($"[PPT No-Ctrl+S] method={host.LastSnapshotMethod} | ms={sw.ElapsedMilliseconds} | snapHasEdit={snapHasEdit} | diskUntouched={diskWriteBefore == diskWriteAfter}");
    }

    private static dynamic? GetPrivateDoc(OfficeComHost host)
    {
        var f = typeof(OfficeComHost).GetField("_doc", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        return f?.GetValue(host);
    }

    private static bool ZipContainsText(string zipPath, string needle)
    {
        if (!File.Exists(zipPath)) return false;
        using var z = ZipFile.OpenRead(zipPath);
        foreach (var e in z.Entries)
        {
            if (!e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) continue;
            using var sr = new StreamReader(e.Open());
            if (sr.ReadToEnd().Contains(needle, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    private static void CreateMinimalDocx(string path, string text)
    {
        using var z = ZipFile.Open(path, ZipArchiveMode.Create);
        void Put(string name, string content)
        {
            var e = z.CreateEntry(name);
            using var sw = new StreamWriter(e.Open());
            sw.Write(content);
        }
        Put("[Content_Types].xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/></Types>");
        Put("_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/></Relationships>");
        Put("word/document.xml", $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body><w:p><w:r><w:t>{text}</w:t></w:r></w:p></w:body></w:document>");
    }
}
