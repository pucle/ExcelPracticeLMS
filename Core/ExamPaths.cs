namespace ExamEngine;

/// <summary>Đường dẫn dùng chung giữa đề, session và checker.</summary>
public static class ExamPaths
{
    static bool _migratedLegacyFilesDir;

    /// <summary>Thư mục cũ trước khi đổi tên (Documents\ExcelPracticeFiles).</summary>
    public static string LegacyDefaultFilesDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ExcelPracticeFiles");

    /// <summary>Thư mục mặc định (Documents\MosPracticeFiles) nếu người dùng không chọn thư mục khác; tự chép từ ExcelPracticeFiles cũ nếu có.</summary>
    public static string DefaultFilesDir
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MosPracticeFiles");
            if (!_migratedLegacyFilesDir)
            {
                _migratedLegacyFilesDir = true;
                try
                {
                    if (!Directory.Exists(dir) && Directory.Exists(LegacyDefaultFilesDir))
                    {
                        Directory.CreateDirectory(dir);
                        foreach (var f in Directory.GetFiles(LegacyDefaultFilesDir, "*", SearchOption.TopDirectoryOnly))
                        {
                            var dst = Path.Combine(dir, Path.GetFileName(f));
                            if (!File.Exists(dst)) File.Copy(f, dst, overwrite: false);
                        }
                    }
                }
                catch { }
            }
            return dir;
        }
    }

    /// <summary>Thư mục do người dùng chọn để lưu file CSV/dữ liệu đính kèm (null = dùng mặc định).</summary>
    public static string? CustomFilesDir { get; set; }

    /// <summary>Thư mục chứa tệp đính kèm của đề (vd Accessories.csv) và nơi người thi lưu file xuất ra.</summary>
    public static string FilesDir =>
        string.IsNullOrWhiteSpace(CustomFilesDir) ? DefaultFilesDir : CustomFilesDir!;

    /// <summary>Đổi đường dẫn trong đề thành đường dẫn thật: hỗ trợ {files}, biến môi trường; đường dẫn tương đối tính từ FilesDir.</summary>
    public static string Resolve(string path)
    {
        var p = path.Replace("{files}", FilesDir, StringComparison.OrdinalIgnoreCase);
        p = Environment.ExpandEnvironmentVariables(p);
        return Path.IsPathRooted(p) ? p : Path.Combine(FilesDir, p);
    }

    /// <summary>Ghi các tệp đính kèm của project vào FilesDir.</summary>
    public static void WriteFiles(IEnumerable<FileSpec>? files)
    {
        if (files == null) return;
        Directory.CreateDirectory(FilesDir);
        foreach (var f in files)
        {
            if (string.IsNullOrWhiteSpace(f.Name)) continue;
            var target = Path.Combine(FilesDir, Path.GetFileName(f.Name));
            if (f.Base64 != null) File.WriteAllBytes(target, Convert.FromBase64String(f.Base64));
            else File.WriteAllText(target, f.Text ?? "", new System.Text.UTF8Encoding(false));
        }
    }
}
