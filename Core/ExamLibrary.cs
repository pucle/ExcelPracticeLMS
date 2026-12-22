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

    static bool _migratedLegacyDataDir;

    public static string LegacyDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ExcelPractice");

    public static string DataDir
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MosPractice");
            if (!_migratedLegacyDataDir)
            {
                _migratedLegacyDataDir = true;
                try
                {
                    if (Directory.Exists(LegacyDataDir))
                    {
                        Directory.CreateDirectory(dir);
                        foreach (var name in new[] { "settings.json", "lms-server.txt", "history.json" })
                        {
                            var src = Path.Combine(LegacyDataDir, name);
                            var dst = Path.Combine(dir, name);
                            if (File.Exists(src) && !File.Exists(dst)) File.Copy(src, dst, overwrite: false);
                        }
                        foreach (var sub in new[] { "Exams", "Inbox", "History" })
                        {
                            var srcSub = Path.Combine(LegacyDataDir, sub);
                            var dstSub = Path.Combine(dir, sub);
                            if (Directory.Exists(srcSub))
                            {
                                Directory.CreateDirectory(dstSub);
                                foreach (var f in Directory.GetFiles(srcSub, "*", SearchOption.TopDirectoryOnly))
                                {
                                    var dst = Path.Combine(dstSub, Path.GetFileName(f));
                                    if (!File.Exists(dst)) File.Copy(f, dst, overwrite: false);
                                }
                            }
                        }
                    }
                }
                catch { }
            }
            return dir;
        }
    }
    public static string DefaultDir => Path.Combine(DataDir, "Exams");
    static string SettingsPath => Path.Combine(DataDir, "settings.json");

    /// <summary>
    /// Chuẩn hoá địa chỉ máy chủ: bỏ khoảng trắng, dấu "/" cuối và đuôi "/api" (hay bị dán thừa), thêm https:// nếu thiếu.
    /// Ví dụ "excel-api.onrender.com/api/" thành "https://excel-api.onrender.com".
    /// </summary>
    public static string NormalizeServerUrl(string? url)
    {
        var u = (url ?? "").Trim().Trim('"');
        if (u.Length == 0) return "";
        if (!u.Contains("://")) u = (u.StartsWith("localhost", StringComparison.OrdinalIgnoreCase) || u.StartsWith("127.") ? "http://" : "https://") + u;
        u = u.TrimEnd('/');
        if (u.EndsWith("/api", StringComparison.OrdinalIgnoreCase)) u = u[..^4].TrimEnd('/');
        return u;
    }

    static bool IsLocalAddress(string url) =>
        url.Contains("://localhost", StringComparison.OrdinalIgnoreCase) || url.Contains("://127.", StringComparison.OrdinalIgnoreCase);

    static string? ReadServerFile(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return null;
        try
        {
            var txt = Path.Combine(dir, "lms-server.txt");
            if (!File.Exists(txt)) return null;
            var u = NormalizeServerUrl(File.ReadAllText(txt));
            return u.Length > 0 ? u : null;
        }
        catch { return null; }
    }

    /// <summary>
    /// Mọi địa chỉ máy chủ có thể dùng, theo thứ tự ưu tiên: đã lưu (settings.json), biến môi trường EXCELPRACTICE_SERVER_URL,
    /// file lms-server.txt (cạnh add-in, trong gói cài), mặc định biên dịch sẵn. Đã chuẩn hoá và loại trùng.
    /// </summary>
    public static List<string> ServerCandidates(string? baseDir = null)
    {
        var list = new List<string>();
        void Add(string? u) { var n = NormalizeServerUrl(u); if (n.Length > 0 && !list.Contains(n, StringComparer.OrdinalIgnoreCase)) list.Add(n); }
        Add(GetLms().url);
        Add(Environment.GetEnvironmentVariable("MOSPRACTICE_SERVER_URL"));
        Add(Environment.GetEnvironmentVariable("EXCELPRACTICE_SERVER_URL"));
        foreach (var dir in new[] { baseDir, AppContext.BaseDirectory, DataDir, LegacyDataDir }) Add(ReadServerFile(dir));
        Add(DefaultServerUrl);
        return list;
    }

    /// <summary>True nếu máy này chưa có địa chỉ máy chủ thật (chỉ có localhost hoặc không có gì) và cần hỏi người dùng.</summary>
    public static bool NeedsServerSetup(string? baseDir = null) => ServerCandidates(baseDir).All(IsLocalAddress);

    /// <summary>Địa chỉ ưu tiên cao nhất (không kiểm tra kết nối). Dùng khi chỉ cần điền sẵn vào ô nhập.</summary>
    public static string ResolveServerUrl(string? baseDir = null) => ServerCandidates(baseDir).First();

    /// <summary>
    /// Tìm địa chỉ máy chủ ĐANG HOẠT ĐỘNG: thử địa chỉ người dùng vừa nhập (nếu có), rồi lần lượt các địa chỉ ứng viên.
    /// Địa chỉ cũ/sai còn lưu trong settings.json (localhost, địa chỉ trang web...) sẽ bị bỏ qua và được thay bằng địa chỉ đúng
    /// lấy từ gói cài. Địa chỉ chạy được sẽ được lưu lại. Trả về (url, null) nếu thành công, ngược lại (null, lý do).
    /// </summary>
    public static async Task<(string? url, string? problem)> FindWorkingServerAsync(string? baseDir, string? preferred = null)
    {
        var tryList = new List<string>();
        var pref = NormalizeServerUrl(preferred);
        if (pref.Length > 0) tryList.Add(pref);
        foreach (var c in ServerCandidates(baseDir)) if (!tryList.Contains(c, StringComparer.OrdinalIgnoreCase)) tryList.Add(c);

        string? firstProblem = null;
        for (int i = 0; i < tryList.Count; i++)
        {
            var url = tryList[i];
            // Địa chỉ đầu tiên được thử kỹ hơn (máy chủ Render có thể đang ngủ), các địa chỉ sau thử nhanh.
            var problem = await LiveHttpClient.CheckServerAsync(url, i == 0 ? 4 : 1);
            if (problem == null)
            {
                var (_, tok, cls) = GetLms();
                if (!string.Equals(GetLms().url, url, StringComparison.OrdinalIgnoreCase)) SetLms(url, tok, cls);
                return (url, null);
            }
            firstProblem ??= problem;
        }
        var hint = tryList.All(IsLocalAddress)
            ? " Máy này chưa được cấu hình địa chỉ máy chủ của lớp: hãy cài lại bằng gói cài do giáo viên cung cấp (có file lms-server.txt) hoặc nhập địa chỉ ở mục Nâng cao."
            : "";
        return (null, (firstProblem ?? "Không kết nối được máy chủ.") + hint);
    }

    public static (string url, string token, string classCode) GetLms() { var s = LoadSettings(); return (s.LmsUrl ?? "", s.LmsToken ?? "", s.LmsClass ?? ""); }

    public static void SetLms(string url, string token, string classCode)
    {
        var s = LoadSettings();
        s.LmsUrl = NormalizeServerUrl(url); s.LmsToken = token.Trim(); s.LmsClass = classCode.Trim();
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
