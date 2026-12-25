using System.Diagnostics;
using Microsoft.Win32;

namespace MosPractice.Desktop;

/// <summary>
/// Phase 1: Centralized subject design tokens (Excel / Word / PowerPoint),
/// Office Light/Dark theme detection, and host-vs-exam subject mismatch guard.
/// </summary>
public sealed record SubjectPalette(
    string App,
    string Name,
    string ExamCode,
    Color AccentLight,
    Color AccentDark,
    string OpenAppHint);

public sealed record SurfaceTokens(
    bool IsDark,
    Color Bg,
    Color Surface,
    Color SurfaceAlt,
    Color Text,
    Color Muted,
    Color Border,
    Color HeaderBg,
    Color Accent,
    Color StatusOk,
    Color StatusWarn,
    Color StatusErr);

public static class SubjectTheme
{
    public static readonly Dictionary<string, SubjectPalette> Subjects = new(StringComparer.OrdinalIgnoreCase)
    {
        ["excel"] = new("excel", "Microsoft Excel", "MO-210",
            Color.FromArgb(0x10, 0x7C, 0x41), Color.FromArgb(0x2E, 0xA0, 0x63),
            "Hãy mở bài thi này bằng Microsoft Excel (MO-210)."),
        ["word"] = new("word", "Microsoft Word", "MO-110",
            Color.FromArgb(0x18, 0x5A, 0xBD), Color.FromArgb(0x5B, 0x9B, 0xF3),
            "Hãy mở bài thi này bằng Microsoft Word (MO-110)."),
        ["powerpoint"] = new("powerpoint", "Microsoft PowerPoint", "MO-310",
            Color.FromArgb(0xC4, 0x3E, 0x1C), Color.FromArgb(0xF0, 0x71, 0x4F),
            "Hãy mở bài thi này bằng Microsoft PowerPoint (MO-310)."),
    };

    public static string NormalizeApp(string? raw)
    {
        var s = (raw ?? "").Trim().ToLowerInvariant();
        if (s is "word" or "docx" or "mo-110" or "mo110") return "word";
        if (s is "powerpoint" or "ppt" or "pptx" or "mo-310" or "mo310") return "powerpoint";
        return "excel";
    }

    public static SubjectPalette GetSubject(string? appKind)
        => Subjects[NormalizeApp(appKind)];

    public static SurfaceTokens GetTokens(string? appKind, bool isDark)
        => CertiLabTheme.GetSurfaceTokens(appKind, isDark);

    /// <summary>
    /// Detects whether the user's Office or Windows theme is currently Dark.
    /// Office 16 UI Theme values: 3 = Dark Gray, 4 = Black; fallback to Windows AppsUseLightTheme.
    /// </summary>
    public static bool DetectOfficeDarkTheme()
    {
        try
        {
            using var officeKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Office\16.0\Common");
            if (officeKey?.GetValue("UI Theme") is int uiTheme)
            {
                if (uiTheme == 3 || uiTheme == 4) return true;
                if (uiTheme == 0 || uiTheme == 5 || uiTheme == 7) return false;
            }
        }
        catch { }

        try
        {
            using var winKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (winKey?.GetValue("AppsUseLightTheme") is int useLight)
                return useLight == 0;
        }
        catch { }

        return false;
    }

    /// <summary>
    /// Detects an active Office process if one is running; returns null when ambiguous or none.
    /// </summary>
    public static string? DetectRunningOfficeHost()
    {
        bool xl = Process.GetProcessesByName("EXCEL").Length > 0;
        bool wd = Process.GetProcessesByName("WINWORD").Length > 0;
        bool pp = Process.GetProcessesByName("POWERPNT").Length > 0;
        int count = (xl ? 1 : 0) + (wd ? 1 : 0) + (pp ? 1 : 0);
        if (count != 1) return null;
        if (xl) return "excel";
        if (wd) return "word";
        return "powerpoint";
    }

    public static (bool Allowed, string Reason, string Hint) CheckHostExamMatch(string? lockedHostApp, string examApp)
    {
        if (string.IsNullOrWhiteSpace(lockedHostApp)) return (true, "", "");
        var h = NormalizeApp(lockedHostApp);
        var e = NormalizeApp(examApp);
        if (h == e) return (true, "", "");
        var cur = GetSubject(h);
        var req = GetSubject(e);
        return (
            false,
            $"Ứng dụng hiện tại được khóa cho {cur.Name} ({cur.ExamCode}), nhưng đề bạn chọn thuộc môn {req.Name} ({req.ExamCode}).",
            req.OpenAppHint
        );
    }
}
