using System.Text.Json;

namespace ExamEngine;

public record LibraryEntry(string FilePath, string Title, bool BuiltIn, bool Registered, bool InDefaultDir);

/// <summary>Thư viện đề: đề có sẵn (cạnh add-in), thư mục mặc định của người dùng và các file đề đã nhập từ nơi khác.</summary>
public static class ExamLibrary
{
    public class ExamSettings
    {
        public List<string> ExamFiles { get; set; } = new();
        /// <summary>auto | light | dark | green</summary>
        public string Theme { get; set; } = "auto";
        /// <summary>vi | en</summary>
        public string Language { get; set; } = "vi";
        public string StudentName { get; set; } = "";
        public string LmsUrl { get; set; } = "";
        public string LmsToken { get; set; } = "";
        public string LmsClass { get; set; } = "";
        /// <summary>Khoá công khai (PEM) của giáo viên được tin cậy để xác thực chữ ký đề.</summary>
        public List<string> TrustedKeys { get; set; } = new();
        public bool RequireSigned { get; set; }
        public string StudentId { get; set; } = "";
        public string StudentClass { get; set; } = "";
    }

    /// <summary>Địa chỉ Server LMS/Live mặc định biên dịch sẵn trong mã nguồn (có thể ghi đè qua settings/lms-server.txt/biến môi trường).</summary>
    public const string DefaultServerUrl = "http://localhost:8000";

    public static string DataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ExcelPractice");
    public static string DefaultDir => Path.Combine(DataDir, "Exams");
    static string SettingsPath => Path.Combine(DataDir, "settings.json");

    /// <summary>Tự động lấy Server URL theo thứ tự ưu tiên: settings.json -> biến môi trường -> lms-server.txt -> DefaultServerUrl.</summary>
    public static string ResolveServerUrl(string? baseDir = null)
    {
        var saved = GetLms().url;
        if (!string.IsNullOrWhiteSpace(saved)) return saved.Trim().TrimEnd('/');
        var env = Environment.GetEnvironmentVariable("EXCELPRACTICE_SERVER_URL");
        if (!string.IsNullOrWhiteSpace(env)) return env.Trim().TrimEnd('/');
        foreach (var dir in new[] { baseDir, AppContext.BaseDirectory, DataDir })
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            var txt = Path.Combine(dir, "lms-server.txt");
            if (File.Exists(txt))
            {
                var u = File.ReadAllText(txt).Trim();
                if (!string.IsNullOrWhiteSpace(u)) return u.TrimEnd('/');
            }
        }
        return DefaultServerUrl;
    }

    public static (string url, string token, string classCode) GetLms() { var s = LoadSettings(); return (s.LmsUrl ?? "", s.LmsToken ?? "", s.LmsClass ?? ""); }

    public static void SetLms(string url, string token, string classCode)
    {
        var s = LoadSettings();
        s.LmsUrl = url.Trim(); s.LmsToken = token.Trim(); s.LmsClass = classCode.Trim();
        SaveSettings(s);
    }

    public static List<string> GetTrustedKeys() => LoadSettings().TrustedKeys ?? new();
    public static bool GetRequireSigned() => LoadSettings().RequireSigned;

    public static void AddTrustedKey(string publicPem)
    {
        var s = LoadSettings();
        s.TrustedKeys ??= new();
        if (!s.TrustedKeys.Contains(publicPem.Trim())) s.TrustedKeys.Add(publicPem.Trim());
        SaveSettings(s);
    }

    public static StudentInfo GetStudent()
    {
        var s = LoadSettings();
        return new StudentInfo { Name = s.StudentName ?? "", Id = s.StudentId ?? "", ClassName = s.StudentClass ?? "" };
    }

    public static void SetStudent(StudentInfo st)
    {
        var s = LoadSettings();
        s.StudentName = st.Name; s.StudentId = st.Id; s.StudentClass = st.ClassName;
        SaveSettings(s);
    }

    public static string GetLanguage() => LoadSettings().Language is { Length: > 0 } l ? l : "vi";

    public static void SetLanguage(string lang)
    {
        var s = LoadSettings();
        s.Language = lang;
        SaveSettings(s);
    }

    public static string GetTheme() => LoadSettings().Theme is { Length: > 0 } t ? t : "auto";

    public static void SetTheme(string theme)
    {
        var s = LoadSettings();
        s.Theme = theme;
        SaveSettings(s);
    }

    public static void EnsureDefaultDir() => Directory.CreateDirectory(DefaultDir);

    static ExamSettings LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsPath))
                return JsonSerializer.Deserialize<ExamSettings>(File.ReadAllText(SettingsPath),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new ExamSettings();
        }
        catch { }
        return new ExamSettings();
    }

    static void SaveSettings(ExamSettings s)
    {
        Directory.CreateDirectory(DataDir);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
    }

    static string Full(string p) => Path.GetFullPath(p);

    static bool SameDir(string a, string? b) =>
        b != null && string.Equals(Full(a).TrimEnd('\\', '/'), Full(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>Ghi nhớ một file đề (ở bất kỳ thư mục nào) để lần sau vẫn hiện trong danh sách.</summary>
    public static void AddFile(string path)
    {
        var full = Full(path);
        var s = LoadSettings();
        if (!s.ExamFiles.Any(f => string.Equals(Full(f), full, StringComparison.OrdinalIgnoreCase)))
        {
            s.ExamFiles.Add(full);
            SaveSettings(s);
        }
    }

    public static void RemoveFile(string path)
    {
        var full = Full(path);
        var s = LoadSettings();
        s.ExamFiles.RemoveAll(f => string.Equals(Full(f), full, StringComparison.OrdinalIgnoreCase));
        SaveSettings(s);
    }

    /// <summary>Xoá file đề và các file mẫu .xlsx kèm theo (chỉ dùng cho đề nằm trong thư mục mặc định).</summary>
    public static void DeleteExamFiles(string path)
    {
        var dir = Path.GetDirectoryName(Full(path))!;
        try
        {
            var ex = Exam.Load(path);
            foreach (var p in ex.Projects)
            {
                var t = Path.Combine(dir, p.Template);
                if (File.Exists(t)) File.Delete(t);
            }
        }
        catch { }
        if (File.Exists(path)) File.Delete(path);
        RemoveFile(path);
    }

    public static List<LibraryEntry> List(string? builtInDir)
    {
        var settings = LoadSettings();
        var registered = new HashSet<string>(settings.ExamFiles.Select(Full), StringComparer.OrdinalIgnoreCase);

        var paths = new List<string>();
        void AddDir(string? d) { if (d != null && Directory.Exists(d)) paths.AddRange(Directory.GetFiles(d, "*.json")); }
        AddDir(builtInDir);
        AddDir(DefaultDir);
        paths.AddRange(settings.ExamFiles.Where(File.Exists));

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<LibraryEntry>();
        foreach (var p in paths)
        {
            var full = Full(p);
            if (!seen.Add(full)) continue;
            try
            {
                var ex = Exam.Load(full);
                if (ex.Projects.Count == 0) continue;
                var dir = Path.GetDirectoryName(full) ?? "";
                var title = string.IsNullOrWhiteSpace(ex.TitleL()) ? Path.GetFileNameWithoutExtension(full) : ex.TitleL();
                list.Add(new LibraryEntry(full, title, SameDir(dir, builtInDir), registered.Contains(full), SameDir(dir, DefaultDir)));
            }
            catch { /* không phải file đề hợp lệ */ }
        }
        return list.OrderBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Copy file kể cả khi Excel đang mở nó (cho phép đọc chung).</summary>
    public static void CopyShared(string src, string dst)
    {
        if (string.Equals(Full(src), Full(dst), StringComparison.OrdinalIgnoreCase)) return;
        using var input = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var output = new FileStream(dst, FileMode.Create, FileAccess.Write, FileShare.None);
        input.CopyTo(output);
    }

    public static bool SamePath(string a, string b) =>
        string.Equals(Full(a), Full(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>Biến chuỗi bất kỳ thành tên file an toàn.</summary>
    public static string Sanitize(string s)
    {
        var bad = Path.GetInvalidFileNameChars();
        var chars = s.Trim().Select(ch => bad.Contains(ch) || ch == ' ' ? '_' : ch).ToArray();
        var r = new string(chars);
        return r.Length == 0 ? "exam" : r;
    }
}
