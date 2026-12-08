namespace ExamEngine;

/// <summary>Đường dẫn dùng chung giữa đề, session và checker.</summary>
public static class ExamPaths
{
    /// <summary>Thư mục chứa tệp đính kèm của đề (vd Accessories.csv) và nơi người thi lưu file xuất ra.</summary>
    public static string FilesDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ExcelPracticeFiles");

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
