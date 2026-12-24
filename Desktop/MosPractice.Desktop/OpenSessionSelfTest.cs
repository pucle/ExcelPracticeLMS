using System.IO.Compression;
using System.Text.Json;

namespace MosPractice.Desktop;

/// <summary>
/// --self-test-open &lt;dir&gt; [outDir]: dir chứa my-items.json + &lt;attemptId&gt;.mospractice do máy chủ thật xuất ra
/// (xem Tools/LmsServer/run_e2e_open.py). Kiểm tra đúng phần code app: phân tích JSON, ValidatePackage,
/// MosPackageLoader, các nhánh lỗi (gói hỏng / sai môn / thiếu tệp project), và chụp ảnh danh sách.
/// </summary>
public static class OpenSessionSelfTest
{
    public static int Run(string dir, string? outDir)
    {
        int fail = 0;
        try { Console.OutputEncoding = new System.Text.UTF8Encoding(false); } catch { }
        void Ok(string m) => Console.WriteLine("[PASS] " + m);
        void Bad(string m) { fail++; Console.WriteLine("[FAIL] " + m); }

        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "my-items.json")));
        var root = doc.RootElement;
        var items = new List<MyItem>();
        foreach (var el in root.GetProperty("savedTests").EnumerateArray())
        {
            var it = MyItem.FromJson("saved", el);
            if (it != null) items.Add(it);
        }
        if (items.Count == 6) Ok("MyItem.FromJson đọc 6 mục: " + string.Join(" | ", items.Select(i => i.Title)));
        else Bad($"đọc được {items.Count} mục (kỳ vọng 6)");

        string work = Path.Combine(Path.GetTempPath(), "MosOpenSelfTest_" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(work);
        foreach (var it in items)
        {
            var file = Path.Combine(dir, it.Id + ".mospractice");
            try
            {
                if (string.IsNullOrWhiteSpace(it.PackageUrl)) { Bad($"{it.Title}: thiếu packageUrl"); continue; }
                SessionOpener.ValidatePackage(file, it.App);
                var copy = Path.Combine(work, it.Id + ".mospractice");
                File.Copy(file, copy, true);
                var pkg = MosPackageLoader.Load(copy, it.Mode);
                int tasks = pkg.Exam.Projects.Sum(p => p.Tasks.Count);
                bool templatesExist = pkg.Exam.Projects.All(p => string.IsNullOrWhiteSpace(p.Template) || File.Exists(Path.Combine(pkg.BaseDir, p.Template)));
                bool installed = OfficeComHost.IsOfficeInstalled(it.App);
                if (pkg.AppKind == it.App && tasks > 0 && templatesExist)
                    Ok($"{it.App,-10} nạp OK: {pkg.Exam.Projects.Count} project, {tasks} câu, tệp project đã giải nén, Office {(installed ? "có" : "KHÔNG có")} trên máy này");
                else Bad($"{it.App}: app={pkg.AppKind} tasks={tasks} templates={templatesExist}");
            }
            catch (Exception ex) { Bad($"{it.App} {it.Title}: {ex.Message}"); }
        }

        // Nhánh lỗi
        var any = items[0];
        var good = Path.Combine(dir, any.Id + ".mospractice");
        var garbage = Path.Combine(work, "garbage.mospractice");
        File.WriteAllBytes(garbage, new byte[] { 1, 2, 3, 4, 5, 6, 7 });
        try { SessionOpener.ValidatePackage(garbage, any.App); Bad("gói hỏng lẽ ra phải lỗi"); }
        catch (OpenSessionException ex) when (ex.Kind == OpenFailureKind.Corrupt) { Ok("gói hỏng -> Corrupt (gợi ý 'Tạo lại phiên')"); }

        var other = items.First(i => i.App != any.App);
        try { SessionOpener.ValidatePackage(good, other.App); Bad("sai môn lẽ ra phải lỗi"); }
        catch (OpenSessionException ex) when (ex.Kind == OpenFailureKind.WrongSubject) { Ok($"gói {any.App} mở ở mục {other.App} -> WrongSubject"); }

        var noTpl = Path.Combine(work, "no-template.mospractice");
        File.Copy(good, noTpl, true);
        using (var z = ZipFile.Open(noTpl, ZipArchiveMode.Update))
        {
            var starter = z.Entries.FirstOrDefault(e => e.FullName.StartsWith("starter/", StringComparison.OrdinalIgnoreCase));
            starter?.Delete();
        }
        try { SessionOpener.ValidatePackage(noTpl, any.App); Bad("thiếu tệp project lẽ ra phải lỗi"); }
        catch (OpenSessionException ex) when (ex.Kind == OpenFailureKind.Corrupt) { Ok("thiếu tệp project trong gói -> Corrupt"); }

        // Định dạng hiển thị
        if (MyItemsPanel.FormatElapsed(0, 0) == "Chưa làm" && MyItemsPanel.FormatElapsed(720, 2) == "12 phút" && MyItemsPanel.FormatElapsed(45, 1) == "45 giây"
            && MyItemsPanel.FormatElapsed(3900, 5) == "1 giờ 5 phút")
            Ok("định dạng thời gian: 0s->'Chưa làm', 720s->'12 phút', 45s->'45 giây', 3900s->'1 giờ 5 phút'");
        else Bad("định dạng thời gian sai");

        if (!string.IsNullOrWhiteSpace(outDir))
        {
            Directory.CreateDirectory(outDir);
            using var host = new Form { Text = "MosPractice — Bài của tôi", ClientSize = new Size(1000, 640), StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };
            var panel = new MyItemsPanel();
            host.Controls.Add(panel);
            host.Show();
            panel.LoadFromJson(root);
            Application.DoEvents();
            host.Refresh();
            Application.DoEvents();
            using var bmp = new Bitmap(host.Width, host.Height);
            host.DrawToBitmap(bmp, new Rectangle(0, 0, host.Width, host.Height));
            bmp.Save(Path.Combine(outDir, "v8_my_items.png"), System.Drawing.Imaging.ImageFormat.Png);
            Ok("đã chụp ảnh v8_my_items.png từ dữ liệu máy chủ thật");
        }

        Console.WriteLine(fail == 0 ? "ALL OPEN-SESSION APP TESTS PASSED" : $"{fail} APP TEST(S) FAILED");
        return fail == 0 ? 0 : 1;
    }
}
