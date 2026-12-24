namespace MosPractice.Desktop;

/// <summary>
/// Centralized VI/EN i18n strings for MosPractice.Desktop (Vấn đề 2 & 6):
/// Enforces consistent Vietnamese terminology ("Học viên", "Training", "Testing", "Bài tập",
/// "Bài đang làm", "Bài của tôi", "Đăng nhập bằng Google", "ứng dụng Office (Excel, Word, PowerPoint)").
/// </summary>
public static class DesktopStrings
{
    public static bool IsEnglish { get; set; }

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
}
