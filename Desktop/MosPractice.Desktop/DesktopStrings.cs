using System.Globalization;
using System.Text.Json;

namespace MosPractice.Desktop;

/// <summary>
/// Centralized VI/EN i18n strings for MosPractice.Desktop (Vấn đề 2, 6, 12):
/// - Defaults from saved preference in desktop-prefs.json, falling back to system UI culture.
/// - Persists live language toggles without requiring restart.
/// - Enforces consistent Vietnamese terminology ("Học viên", "Training", "Testing", "Bài tập",
///   "Bài đang làm", "Bài của tôi", "Đăng nhập bằng Google", "ứng dụng Office (Excel, Word, PowerPoint)").
/// </summary>
public static class DesktopStrings
{
    private static bool? _isEnglish;

    private static string PrefsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MosPractice", "desktop-prefs.json");

    public static bool IsEnglish
    {
        get
        {
            if (_isEnglish.HasValue) return _isEnglish.Value;
            _isEnglish = LoadSavedLanguage();
            return _isEnglish.Value;
        }
        set
        {
            _isEnglish = value;
            SaveLanguagePreference(value);
        }
    }

    private static bool LoadSavedLanguage()
    {
        try
        {
            if (File.Exists(PrefsPath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(PrefsPath));
                if (doc.RootElement.TryGetProperty("uiLang", out var p) && p.ValueKind == JsonValueKind.String)
                {
                    var s = (p.GetString() ?? "").Trim().ToLowerInvariant();
                    if (s == "en") return true;
                    if (s == "vi") return false;
                }
            }
        }
        catch { }
        return !CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("vi", StringComparison.OrdinalIgnoreCase);
    }

    private static void SaveLanguagePreference(bool en)
    {
        try
        {
            var dict = new Dictionary<string, object?>();
            if (File.Exists(PrefsPath))
            {
                var existing = JsonSerializer.Deserialize<Dictionary<string, object?>>(File.ReadAllText(PrefsPath));
                if (existing != null) foreach (var kv in existing) dict[kv.Key] = kv.Value;
            }
            dict["uiLang"] = en ? "en" : "vi";
            Directory.CreateDirectory(Path.GetDirectoryName(PrefsPath)!);
            File.WriteAllText(PrefsPath, JsonSerializer.Serialize(dict, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    public static string T(string vi, string en) => IsEnglish ? en : vi;

    public static string AppTitle => "MosPractice";
    public static string SignInWithGoogle => T("Đăng nhập bằng Google", "Sign in with Google");
    public static string SignInWithAccount => T("Đăng nhập bằng MSSV hoặc tài khoản lớp", "Sign in with Student ID or Class Account");
    public static string UseOffline => T("Dùng offline", "Continue offline");
    public static string UseDeviceCode => T("Đăng nhập bằng mã thiết bị (8 ký tự)", "Sign in with 8-char device code");
    public static string Advanced => T("Nâng cao ▾", "Advanced ▾");
    public static string MyItems => T("Bài của tôi", "My Items");
    public static string HomeTitle => T("Trang chủ MosPractice", "MosPractice Home");
    public static string StartExam => T("Bắt đầu bài thi", "Start Exam");
    public static string ModePractice => T("Practice (Training) — có gợi ý, xem cách làm, chấm lại được", "Practice (Training) — hints, solution, re-gradable");
    public static string ModeTest => T("Test (Testing) — giới hạn thời gian, không gợi ý, khóa sau khi nộp project", "Test (Testing) — timed, no hints, locked after submit");
    public static string ModeAssignment => T("Bài tập (Assignment) — không giới hạn thời gian, chấm lại được, xuất .zip nộp bài", "Assignment — untimed, re-gradable, export .zip submission");
    public static string OfficeSuiteName => T("ứng dụng Office (Excel, Word, PowerPoint)", "Office apps (Excel, Word, PowerPoint)");
    public static string StudentRoleLabel => T("Học viên", "Student");
    public static string TeacherRoleLabel => T("Giáo viên", "Teacher");
    public static string OverviewTab => T("Tổng quan", "Overview");
    public static string CheckTask => T("Kiểm tra câu này", "Check task");
    public static string Hint => T("Gợi ý", "Hint");
    public static string ViewSolution => T("Xem cách làm", "Solution");
    public static string SubmitProject => T("Nộp bài", "Submit");
    public static string ResetProject => T("Làm lại", "Reset");
    public static string PrevTask => T("← Câu trước", "← Previous");
    public static string NextTask => T("Câu sau →", "Next →");
}
