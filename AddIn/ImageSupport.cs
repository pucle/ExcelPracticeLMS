using System.Drawing;
using System.Drawing.Drawing2D;
using ExamEngine;
using ExcelDna.Integration;

namespace ExcelPractice;

/// <summary>Excel-DNA gọi khi nạp add-in: gắn bộ so sánh ảnh vào Core.</summary>
public class PracticeAddIn : IExcelAddIn
{
    public void AutoOpen() { ImageHooks.Similarity = ImageCompare.Similarity; PackageInbox.Start(); }
    public void AutoClose() { }
}

/// <summary>So sánh hai ảnh: thu nhỏ về 48x48 rồi tính độ khác biệt trung bình theo từng kênh màu (1 = giống hệt).</summary>
static class ImageCompare
{
    const int N = 48;

    public static double Similarity(string referencePath, string actualPath)
    {
        using var a = new Bitmap(referencePath);
        using var b = new Bitmap(actualPath);
        var fa = Feature(a);
        var fb = Feature(b);
        double diff = 0;
        for (int i = 0; i < fa.Length; i++) diff += Math.Abs(fa[i] - fb[i]);
        return Math.Max(0, 1.0 - diff / fa.Length / 255.0);
    }

    static byte[] Feature(Bitmap src)
    {
        using var small = new Bitmap(N, N);
        using (var g = Graphics.FromImage(small))
        {
            g.Clear(Color.White);                                   // nền trong suốt coi như trắng
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(src, 0, 0, N, N);
        }
        var f = new byte[N * N * 3];
        int k = 0;
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                var c = small.GetPixel(x, y);
                f[k++] = c.R; f[k++] = c.G; f[k++] = c.B;
            }
        return f;
    }
}

/// <summary>Dựng ảnh chart / vùng ô từ workbook đang mở trong Excel (COM) để chấm bằng ảnh.</summary>
static class ImageExporter
{
    static void Collect(IEnumerable<CheckDef>? list, List<CheckDef> into)
    {
        if (list == null) return;
        foreach (var c in list)
        {
            if (c.Type == "imageMatch") into.Add(c);
            Collect(c.Checks, into);
        }
    }

    static List<CheckDef> ImageChecks(ProjectDef p)
    {
        var l = new List<CheckDef>();
        foreach (var t in p.Tasks) Collect(t.Checks, l);
        return l;
    }

    public static bool HasImageChecks(ProjectDef p) => ImageChecks(p).Count > 0;

    public static string KindOf(CheckDef c) => (c.Property ?? "").Trim().ToLowerInvariant();
    public static string KeyOf(CheckDef c) => KindOf(c) == "range" ? (c.Range ?? "") : (string.IsNullOrWhiteSpace(c.Target) ? "1" : c.Target!);

    /// <summary>Xuất ảnh cho mọi check imageMatch của project vào "{xlsxCopyPath}.images".</summary>
    public static void ExportFor(dynamic wb, ProjectDef project, string xlsxCopyPath)
    {
        var checks = ImageChecks(project);
        if (checks.Count == 0) return;
        var dir = ImageHooks.ImagesDirFor(xlsxCopyPath);
        Directory.CreateDirectory(dir);
        foreach (var c in checks.GroupBy(c => (c.Sheet, KindOf(c), KeyOf(c))).Select(g => g.First()))
        {
            try { ExportOne(wb, c.Sheet, KindOf(c), KeyOf(c), Path.Combine(dir, ImageHooks.ImageFileName(c.Sheet, KindOf(c), KeyOf(c)))); }
            catch { /* không dựng được thì check sẽ báo thiếu ảnh */ }
        }
    }

    public static bool ExportOne(dynamic wb, string? sheet, string kind, string key, string outPng)
    {
        if (kind == "chart")
        {
            int idx = int.TryParse(key, out var i) ? i : 1;
            try
            {
                dynamic ws = string.IsNullOrWhiteSpace(sheet) ? wb.ActiveSheet : wb.Worksheets[sheet];
                dynamic cos = ws.ChartObjects();
                if ((int)cos.Count >= idx)
                {
                    cos.Item(idx).Chart.Export(outPng, "PNG");
                    return File.Exists(outPng);
                }
            }
            catch { /* có thể là chart sheet */ }
            dynamic cs = wb.Sheets[sheet];
            cs.Export(outPng, "PNG");                       // chart sheet
            return File.Exists(outPng);
        }

        dynamic sh = string.IsNullOrWhiteSpace(sheet) ? wb.ActiveSheet : wb.Worksheets[sheet];
        dynamic rng = sh.Range[key];
        rng.CopyPicture(1, 2);                              // xlScreen, xlBitmap
        dynamic co = sh.ChartObjects().Add(0, 0, rng.Width, rng.Height);
        try
        {
            co.Chart.Paste();
            co.Chart.Export(outPng, "PNG");
        }
        finally { try { co.Delete(); } catch { } }
        return File.Exists(outPng);
    }

    public static void Cleanup(string xlsxCopyPath)
    {
        try { File.Delete(xlsxCopyPath); } catch { }
        try { var d = ImageHooks.ImagesDirFor(xlsxCopyPath); if (Directory.Exists(d)) Directory.Delete(d, true); } catch { }
    }
}
