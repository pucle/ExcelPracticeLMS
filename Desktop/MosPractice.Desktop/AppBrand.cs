namespace MosPractice.Desktop;

/// <summary>
/// Cấu hình thương hiệu và đường dẫn tập trung duy nhất cho CertiLab.
/// Tương thích ngược: luôn mở được certilab:// + mospractice:// và .certilab + .mospractice + .expractice.
/// Tự động chuyển dữ liệu người dùng từ %LOCALAPPDATA%\MosPractice (và \ExcelPractice) sang %LOCALAPPDATA%\CertiLab.
/// </summary>
public static class AppBrand
{
    public const string Name = "CertiLab";
    public const string TaglineVi = "Nền tảng luyện thi và mô phỏng chứng chỉ MOS";
    public const string TaglineEn = "MOS Practice & Exam Simulation Platform";
    public const string FullTitleVi = "CertiLab — Nền tảng luyện thi và mô phỏng chứng chỉ MOS";
    public const string FullTitleEn = "CertiLab — MOS Practice & Exam Simulation Platform";

    public const string Protocol = "certilab";
    public const string LegacyProtocol = "mospractice";
    public const string PackageExt = ".certilab";
    public static readonly string[] LegacyPackageExts = { ".mospractice", ".expractice" };

    /// <summary>
    /// URL Web duy nhất (trỏ tới deployment Vercel đang hoạt động).
    /// Ghi đè được bằng file %LOCALAPPDATA%\CertiLab\web-url.txt hoặc biến môi trường CERTILAB_WEB_URL.
    /// </summary>
    public const string DefaultWebBaseUrl = "https://excel-practice-lms.vercel.app";

    public static string DataDir
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CertiLab");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static string LegacyMosPracticeDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MosPractice");

    public static string LegacyExcelPracticeDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ExcelPractice");

    /// <summary>
    /// Đọc HTML giao diện WebView2 từ ổ đĩa (nếu có) hoặc từ EmbeddedResource nhúng thẳng trong file .exe.
    /// Đảm bảo bản cài single-file KHÔNG BAO GIỜ bị ERR_FILE_NOT_FOUND.
    /// </summary>
    public static string LoadUiHtml(string fileName)
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "ui", fileName),
        };
        foreach (var p in candidates)
        {
            if (File.Exists(p))
            {
                try { return File.ReadAllText(p); } catch { }
            }
        }
        var probe = AppContext.BaseDirectory;
        for (int i = 0; i < 6; i++)
        {
            var parent = Directory.GetParent(probe);
            if (parent == null) break;
            probe = parent.FullName;
            var dev = Path.Combine(probe, "Desktop", "MosPractice.Desktop", "ui", fileName);
            if (File.Exists(dev))
            {
                try { return File.ReadAllText(dev); } catch { }
            }
        }
        var asm = typeof(AppBrand).Assembly;
        var resName = asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith($".ui.{fileName}", StringComparison.OrdinalIgnoreCase)
                              || n.EndsWith($".{fileName}", StringComparison.OrdinalIgnoreCase));
        if (resName != null)
        {
            using var s = asm.GetManifestResourceStream(resName);
            if (s != null)
            {
                using var sr = new StreamReader(s);
                return sr.ReadToEnd();
            }
        }
        return $"<!doctype html><meta charset='utf-8'><body style='font-family:Segoe UI,sans-serif;padding:32px'><h2>CertiLab</h2><p>Không tìm thấy tài nguyên giao diện: {System.Net.WebUtility.HtmlEncode(fileName)}</p></body>";
    }

    public static bool IsDeepLink(string? arg)
    {
        if (string.IsNullOrWhiteSpace(arg)) return false;
        return arg.StartsWith($"{Protocol}://", StringComparison.OrdinalIgnoreCase)
            || arg.StartsWith($"{LegacyProtocol}://", StringComparison.OrdinalIgnoreCase);
    }

    public static string ResolveWebBaseUrl()
    {
        var env = Environment.GetEnvironmentVariable("CERTILAB_WEB_URL");
        if (!string.IsNullOrWhiteSpace(env) && Uri.TryCreate(env.Trim(), UriKind.Absolute, out _))
            return env.Trim().TrimEnd('/');

        foreach (var root in new[] { DataDir, LegacyMosPracticeDir })
        {
            var p = Path.Combine(root, "web-url.txt");
            if (File.Exists(p))
            {
                try
                {
                    var txt = File.ReadAllText(p).Trim().TrimEnd('/');
                    if (Uri.TryCreate(txt, UriKind.Absolute, out _))
                        return txt;
                }
                catch { }
            }
        }
        return DefaultWebBaseUrl;
    }

    private static readonly string[] MigratedFiles =
    {
        "desktop-prefs.json",
        "saved-session.json",
        "history.jsonl",
        "history.json",
        "auth-session.dat",
        "auth.dat",
        "lms-server.txt",
        "web-url.txt",
        "settings.json",
        "preferred-app.txt",
    };

    private static bool _migrationDone;

    /// <summary>
    /// Chuyển dữ liệu cũ một lần duy nhất (không ghi đè file đã có ở CertiLab).
    /// </summary>
    public static void EnsureDataMigrated()
    {
        if (_migrationDone) return;
        _migrationDone = true;
        try
        {
            var target = DataDir;
            foreach (var legacyRoot in new[] { LegacyMosPracticeDir, LegacyExcelPracticeDir })
            {
                if (!Directory.Exists(legacyRoot)) continue;
                foreach (var file in MigratedFiles)
                {
                    var src = Path.Combine(legacyRoot, file);
                    var dst = Path.Combine(target, file);
                    if (File.Exists(src) && !File.Exists(dst))
                    {
                        try { File.Copy(src, dst, overwrite: false); } catch { }
                    }
                }
                var legacyExams = Path.Combine(legacyRoot, "Exams");
                if (Directory.Exists(legacyExams))
                {
                    var dstExams = Path.Combine(target, "Exams");
                    Directory.CreateDirectory(dstExams);
                    foreach (var f in Directory.EnumerateFiles(legacyExams))
                    {
                        var dstF = Path.Combine(dstExams, Path.GetFileName(f));
                        if (!File.Exists(dstF))
                        {
                            try { File.Copy(f, dstF, overwrite: false); } catch { }
                        }
                    }
                }
            }
        }
        catch { }
    }
}
