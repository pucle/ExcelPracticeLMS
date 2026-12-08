using System.IO.Compression;
using System.Windows.Forms;
using ExamEngine;

namespace ExcelPractice;

/// <summary>Nhập đề từ file .json hoặc gói .zip: hỏi nơi lưu (Save As) rồi tạo file, không cần build lại.</summary>
static class ExamImporter
{
    /// <summary>Trả về đường dẫn file đề đã nhập, hoặc null nếu huỷ/lỗi.</summary>
    public static string? Run(IWin32Window owner)
    {
        using var open = new OpenFileDialog
        {
            Title = L.T("Chọn file đề (.json) hoặc gói đề (.zip)"),
            Filter = L.T("Đề thi (*.json;*.zip)|*.json;*.zip|Tất cả file|*.*"),
            CheckFileExists = true
        };
        if (open.ShowDialog(owner) != DialogResult.OK) return null;

        try
        {
            return open.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                ? ImportZip(owner, open.FileName)
                : ImportJson(owner, open.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner, ex.Message, L.T("Nhập đề - lỗi"));
            return null;
        }
    }

    static string? ImportJson(IWin32Window owner, string src)
    {
        var exam = Exam.Load(src);
        var problems = ExamValidator.Validate(exam, null);
        if (problems.Count > 0)
        {
            MessageBox.Show(owner, L.T("Đề có lỗi, không nhập được:\n\n") + string.Join("\n", problems.Take(15)), L.T("Nhập đề"));
            return null;
        }

        // 1) project có "workbook" thì hệ thống tự dựng file .xlsx; project còn lại cần file mẫu (cạnh file json, thiếu thì hỏi)
        var srcDir = Path.GetDirectoryName(src)!;
        var templateSrc = new string?[exam.Projects.Count];
        for (int i = 0; i < exam.Projects.Count; i++)
        {
            var p = exam.Projects[i];
            if (p.Workbook != null)
            {
                if (string.IsNullOrWhiteSpace(p.Template))
                    p.Template = $"{ExamLibrary.Sanitize(exam.Id)}_{ExamLibrary.Sanitize(p.Id)}.xlsx";
                continue;
            }
            var cand = Path.Combine(srcDir, p.Template);
            if (!File.Exists(cand))
            {
                using var od = new OpenFileDialog
                {
                    Title = $"Không thấy file mẫu '{p.Template}' của project \"{p.Title}\" - hãy chọn file .xlsx",
                    Filter = "Excel (*.xlsx)|*.xlsx",
                    CheckFileExists = true
                };
                if (od.ShowDialog(owner) != DialogResult.OK) return null;
                cand = od.FileName;
                p.Template = Path.GetFileName(cand);
            }
            templateSrc[i] = cand;
        }

        // 2) hỏi nơi lưu trước khi tạo file
        ExamLibrary.EnsureDefaultDir();
        using var sd = new SaveFileDialog
        {
            Title = L.T("Lưu đề thi vào đâu? (các file mẫu .xlsx sẽ được tạo/lưu cùng thư mục)"),
            Filter = L.T("Đề thi (*.json)|*.json"),
            DefaultExt = "json",
            FileName = Path.GetFileName(src),
            InitialDirectory = ExamLibrary.DefaultDir,
            OverwritePrompt = true
        };
        if (sd.ShowDialog(owner) != DialogResult.OK) return null;
        var dest = sd.FileName;
        var destDir = Path.GetDirectoryName(dest)!;

        // 3) cảnh báo nếu file mẫu (không tự dựng) cùng tên đã tồn tại ở nơi lưu
        var overwrites = new List<string>();
        for (int i = 0; i < exam.Projects.Count; i++)
        {
            if (templateSrc[i] == null) continue;
            var target = Path.Combine(destDir, exam.Projects[i].Template);
            if (File.Exists(target) && !ExamLibrary.SamePath(target, templateSrc[i]!)) overwrites.Add(exam.Projects[i].Template);
        }
        if (overwrites.Count > 0 &&
            MessageBox.Show(owner, L.T("Các file mẫu sau đã tồn tại và sẽ bị ghi đè:\n") + string.Join("\n", overwrites) + L.T("\n\nTiếp tục?"),
                L.T("Nhập đề"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return null;

        // 4) tạo file: dựng .xlsx từ workbook, hoặc copy file mẫu
        for (int i = 0; i < exam.Projects.Count; i++)
        {
            var p = exam.Projects[i];
            var target = Path.Combine(destDir, p.Template);
            if (p.Workbook != null) WorkbookBuilder.Build(p.Workbook, target, p.Files);
            else ExamLibrary.CopyShared(templateSrc[i]!, target);
        }
        exam.Save(dest);
        ExamLibrary.AddFile(dest);
        return dest;
    }

    static string? ImportZip(IWin32Window owner, string zip)
    {
        ExamLibrary.EnsureDefaultDir();
        using var fb = new FolderBrowserDialog
        {
            Description = L.T("Chọn thư mục để giải nén gói đề (đề và file mẫu sẽ nằm cùng thư mục)"),
            SelectedPath = ExamLibrary.DefaultDir,
            ShowNewFolderButton = true
        };
        if (fb.ShowDialog(owner) != DialogResult.OK) return null;
        var dir = fb.SelectedPath;

        ZipFile.ExtractToDirectory(zip, dir, true);

        string? first = null;
        var errors = new List<string>();
        foreach (var f in Directory.GetFiles(dir, "*.json"))
        {
            try
            {
                var ex = Exam.Load(f);
                if (ex.Projects.Count == 0) continue;
                var pr = ExamValidator.Validate(ex, dir);
                if (pr.Count > 0) { errors.Add(Path.GetFileName(f) + ":\n  " + string.Join("\n  ", pr.Take(5))); continue; }
                ExamLibrary.AddFile(f);
                first ??= f;
            }
            catch { /* không phải file đề */ }
        }
        if (first == null)
            MessageBox.Show(owner, L.T("Không tìm thấy đề hợp lệ trong gói.") + (errors.Count > 0 ? "\n\n" + string.Join("\n", errors) : ""), L.T("Nhập đề"));
        return first;
    }
}
