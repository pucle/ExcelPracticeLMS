using Microsoft.Win32;

namespace MosPractice.Desktop;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // 1. PerMonitorV2 physical pixel DPI awareness MUST come FIRST (even for --watchdog & --reset-screen!)
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);

        // 2. Out-of-process crash watchdog mode (no UI, monitors parent PID and restores WorkArea if parent is killed)
        if (args.Length >= 4 && args[0].Equals("--watchdog", StringComparison.OrdinalIgnoreCase))
        {
            Environment.ExitCode = ScreenRecovery.RunWatchdogMain(args);
            return;
        }

        ApplicationConfiguration.Initialize();

        if (args.Any(a => a.Equals("--self-test-dock", StringComparison.OrdinalIgnoreCase)))
        {
            Environment.ExitCode = DockStabilitySelfTest.RunAll();
            return;
        }

        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals("--self-test-open", StringComparison.OrdinalIgnoreCase))
            {
                using var ole = OleMessageFilter.Register();
                int rc = OpenSessionSelfTest.Run(args[i + 1], i + 2 < args.Length ? args[i + 2] : null);
                Console.Out.Flush();
                Environment.ExitCode = rc;
                return;
            }
        }

        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals("--lang", StringComparison.OrdinalIgnoreCase))
                DesktopStrings.IsEnglish = args[++i].Equals("en", StringComparison.OrdinalIgnoreCase);
            if (args[i].Equals("--capture-home-proofs", StringComparison.OrdinalIgnoreCase))
            {
                CaptureHomeProofs(args[i + 1]);
                return;
            }
            if (args[i].Equals("--capture-report-proofs", StringComparison.OrdinalIgnoreCase))
            {
                CaptureReportProofs(args[i + 1]);
                return;
            }
            if (args[i].Equals("--verify-proof", StringComparison.OrdinalIgnoreCase))
            {
                Environment.ExitCode = LiveProofRunner.Run(args[i + 1]);
                return;
            }
        }

        bool diag = args.Any(a => a.Equals("--diag", StringComparison.OrdinalIgnoreCase) || a.Equals("--diag-log", StringComparison.OrdinalIgnoreCase));
        string? diagLog = null;
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals("--diag-log", StringComparison.OrdinalIgnoreCase))
                diagLog = args[i + 1];
        }
        DockDiagLogger.Init(diag, diagLog);

        // 3. Emergency CLI screen reset (--reset-screen)
        if (args.Any(a => a.Equals("--reset-screen", StringComparison.OrdinalIgnoreCase)))
        {
            var restored = ScreenRecovery.RestoreAllMonitorsWorkArea();
            DockDiagLogger.Log("CLI_RESET_SCREEN", $"restored={restored}");
            return;
        }

        // 4. Startup self-healing (if previous session crashed / was End-Tasked) & Start Menu recovery shortcut
        ScreenRecovery.SelfHealOnStartup();
        ScreenRecovery.EnsureStartMenuResetShortcut();

        string? examPath = null;
        string? launchUri = null;
        string mode = "training";
        string? lockedHost = null;
        bool? forceDark = null;
        string layout = "bottom";
        // HOTFIX DEFAULT: "float" (topmost bottom bar WITHOUT modifying Windows SPI_SETWORKAREA)
        var envDock = Environment.GetEnvironmentVariable("MOSPRACTICE_DOCK_MODE");
        string dock = string.IsNullOrWhiteSpace(envDock) ? "float" : envDock.Trim().ToLowerInvariant();
        bool forceAppBar = false;
        Size? simViewport = null;
        int simDpi = 100;
        bool pickOffice = false;
        string? simulateUpdate = null;
        string? postUpdateVerifyVersion = null;
        bool showAboutOnStart = false;
        bool openHomeOnStart = false;
        bool allowMultiInstanceForTest = false;

        for (int i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (a.StartsWith("mospractice://", StringComparison.OrdinalIgnoreCase)) launchUri = a;
            else if (a == "--uri" && i + 1 < args.Length) launchUri = args[++i];
            else if (a == "--exam" && i + 1 < args.Length) examPath = args[++i];
            else if (a == "--mode" && i + 1 < args.Length) mode = args[++i].ToLowerInvariant();
            else if (a == "--host" && i + 1 < args.Length) lockedHost = SubjectTheme.NormalizeApp(args[++i]);
            else if (a == "--layout" && i + 1 < args.Length) layout = args[++i].ToLowerInvariant();
            else if (a == "--dock" && i + 1 < args.Length)
            {
                var d = args[++i].ToLowerInvariant();
                dock = d == "setwindowpos" ? "float" : d;
            }
            else if (a == "--force-appbar") { dock = "appbar"; forceAppBar = true; }
            else if (a == "--pick-office") pickOffice = true;
            else if (a == "--diag") { }
            else if (a == "--diag-log" && i + 1 < args.Length) { i++; }
            else if (a == "--emulate-shell-tray") AppBarHelper.EmulateShellTray = true;
            else if (a == "--allow-multi-test") allowMultiInstanceForTest = true;
            else if (a == "--simulate-update" && i + 1 < args.Length) simulateUpdate = args[++i];
            else if (a == "--post-update-verify" && i + 1 < args.Length) postUpdateVerifyVersion = args[++i];
            else if (a == "--show-about") showAboutOnStart = true;
            else if (a == "--home") openHomeOnStart = true;
            else if (a == "--sim-dpi" && i + 1 < args.Length && int.TryParse(args[++i], out int dp)) simDpi = dp;
            else if (a == "--sim-size" && i + 1 < args.Length)
            {
                var parts = args[++i].Split('x', 'X');
                if (parts.Length == 2 && int.TryParse(parts[0], out int sw) && int.TryParse(parts[1], out int sh))
                    simViewport = new Size(sw, sh);
            }
            else if (a == "--theme" && i + 1 < args.Length)
            {
                var t = args[++i].ToLowerInvariant();
                if (t == "dark") forceDark = true;
                else if (t == "light") forceDark = false;
            }
            else if (!a.StartsWith("--") && File.Exists(a))
            {
                examPath = a;
            }
        }

        // 5. Single-Instance Enforcement: prevent two Desktop processes / two AppBars fighting over WorkArea
        using var coordinator = new SingleInstanceCoordinator();
        if (!allowMultiInstanceForTest && !simViewport.HasValue && !coordinator.TryAcquirePrimary())
        {
            DockDiagLogger.Log("SECONDARY_INSTANCE_FORWARD", string.Join(" ", args));
            SingleInstanceCoordinator.TryForwardArgsToRunningInstance(args);
            return;
        }

        if (pickOffice && string.IsNullOrWhiteSpace(examPath) && string.IsNullOrWhiteSpace(launchUri))
        {
            using var picker = new OfficePickerDialog();
            if (picker.ShowDialog() == DialogResult.OK && !string.IsNullOrWhiteSpace(picker.SelectedApp))
                lockedHost = picker.SelectedApp;
            else
                return;
        }

        BottomExamBarForm? mainBar = null;
        void EmergencyCleanup()
        {
            try { mainBar?.EmergencyReleaseDock(); } catch { }
        }

        Application.ApplicationExit += (_, _) => EmergencyCleanup();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => EmergencyCleanup();
        AppDomain.CurrentDomain.UnhandledException += (_, _) => EmergencyCleanup();
        Application.ThreadException += (_, _) => EmergencyCleanup();
        SystemEvents.SessionEnding += (_, _) => EmergencyCleanup();
        try { Console.CancelKeyPress += (_, _) => EmergencyCleanup(); } catch { }

        using var oleFilter = OleMessageFilter.Register();
        {
            if (showAboutOnStart)
            {
                using var about = new AboutDiagnosticsDialog(SecureAuthStore.ResolveDefaultServerUrl(), null, () => { });
                about.ShowDialog();
                return;
            }

            bool standaloneNoArgs = openHomeOnStart || (string.IsNullOrWhiteSpace(examPath) && string.IsNullOrWhiteSpace(launchUri) && string.IsNullOrWhiteSpace(lockedHost) && !simViewport.HasValue && !pickOffice && string.IsNullOrWhiteSpace(postUpdateVerifyVersion));
            if (standaloneNoArgs && FirstRunWizardDialog.ShouldShow())
            {
                using var wiz = new FirstRunWizardDialog(SecureAuthStore.ResolveDefaultServerUrl());
                if (wiz.ShowDialog() == DialogResult.OK && wiz.StartFirstSampleImmediately)
                {
                    lockedHost = wiz.SelectedApp;
                    standaloneNoArgs = false;
                }
            }

            if (layout != "bottom")
            {
                Application.Run(new ExamRunnerForm(examPath, mode, lockedHost, forceDark));
                return;
            }

            LoadedExamPackage? launchPackage = null;
            while (true)
            {
                if (standaloneNoArgs)
                {
                    using var home = new DesktopHomeForm(lockedHost, forceDark ?? false);
                    if (home.ShowDialog() != DialogResult.OK)
                        return;
                    examPath = home.LaunchExamPath;
                    lockedHost = home.LaunchApp;
                    mode = home.LaunchMode;
                    launchUri = home.LaunchUri;
                    launchPackage = home.LaunchPackage;
                    forceDark = home.LaunchDark;
                    standaloneNoArgs = false;
                }

                mainBar = new BottomExamBarForm(examPath, mode, lockedHost, forceDark, dock, simViewport, simDpi, launchUri, simulateUpdate, forceAppBar, postUpdateVerifyVersion);
                if (launchPackage != null)
                {
                    var pkgToLoad = launchPackage;
                    mainBar.Shown += (_, _) => mainBar.BeginInvoke(() => mainBar.LoadExamPackage(pkgToLoad));
                    launchPackage = null;
                }
                coordinator.StartListening(forwarded => mainBar.ReceiveForwardedArgsFromPipe(forwarded));
                Application.Run(mainBar);
                if (!mainBar.ReturnToHomeRequested)
                    break;
                examPath = null;
                launchUri = null;
                standaloneNoArgs = true;
            }
        }
    }

    private static void CaptureHomeProofs(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        using (var home = new DesktopHomeForm("excel", false, "home"))
        {
            home.StartPosition = FormStartPosition.Manual;
            home.Location = new Point(20, 20);
            home.Show();
            home.PerformLayout();
            home.Refresh();
            Application.DoEvents();
            sw.Stop();
            Console.WriteLine($"[STARTUP] DesktopHomeForm first render: {sw.ElapsedMilliseconds} ms | RAM={System.Diagnostics.Process.GetCurrentProcess().WorkingSet64 / 1024 / 1024} MB");
            using var bmp = new Bitmap(home.Width, home.Height);
            home.DrawToBitmap(bmp, new Rectangle(0, 0, home.Width, home.Height));
            bmp.Save(Path.Combine(outDir, "v11_home_light.png"), System.Drawing.Imaging.ImageFormat.Png);
            home.Close();
        }
        using (var exams = new DesktopHomeForm("excel", false, "exams"))
        {
            exams.StartPosition = FormStartPosition.Manual;
            exams.Location = new Point(20, 20);
            exams.Show();
            exams.PerformLayout();
            exams.Refresh();
            Application.DoEvents();
            using var bmp = new Bitmap(exams.Width, exams.Height);
            exams.DrawToBitmap(bmp, new Rectangle(0, 0, exams.Width, exams.Height));
            bmp.Save(Path.Combine(outDir, "v11_exams_light.png"), System.Drawing.Imaging.ImageFormat.Png);
            exams.Close();
        }
        using (var dark = new DesktopHomeForm("powerpoint", true, "home"))
        {
            dark.StartPosition = FormStartPosition.Manual;
            dark.Location = new Point(20, 20);
            dark.Show();
            dark.PerformLayout();
            dark.Refresh();
            Application.DoEvents();
            using var bmp = new Bitmap(dark.Width, dark.Height);
            dark.DrawToBitmap(bmp, new Rectangle(0, 0, dark.Width, dark.Height));
            bmp.Save(Path.Combine(outDir, "v11_home_dark.png"), System.Drawing.Imaging.ImageFormat.Png);
            dark.Close();
        }
        bool prevEn = DesktopStrings.IsEnglish;
        DesktopStrings.IsEnglish = true;
        using (var enHome = new DesktopHomeForm("word", false, "home"))
        {
            enHome.StartPosition = FormStartPosition.Manual;
            enHome.Location = new Point(20, 20);
            enHome.Show();
            enHome.PerformLayout();
            enHome.Refresh();
            Application.DoEvents();
            using var bmp = new Bitmap(enHome.Width, enHome.Height);
            enHome.DrawToBitmap(bmp, new Rectangle(0, 0, enHome.Width, enHome.Height));
            bmp.Save(Path.Combine(outDir, "v12_home_en.png"), System.Drawing.Imaging.ImageFormat.Png);
            enHome.Close();
        }
        DesktopStrings.IsEnglish = prevEn;
    }

    private static void CaptureReportProofs(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var cases = new[]
        {
            ("v10_report_excel_750_light.png", "excel", "MO-210", "Đề thi thử MOS Excel MO-210 — Đề mẫu 1", 750, 680, false),
            ("v10_report_word_500_light.png", "word", "MO-110", "Đề thi thử MOS Word MO-110 — Đề mẫu 1", 500, 540, false),
            ("v10_report_ppt_1000_dark.png", "powerpoint", "MO-310", "Đề thi thử MOS PowerPoint MO-310 — Đề mẫu 1", 1000, 920, true),
            ("v10_report_excel_0_light.png", "excel", "MO-210", "Đề thi thử MOS Excel MO-210 — Đề mẫu 1", 0, (int?)null, false),
        };
        foreach (var (file, app, code, title, score, prev, dark) in cases)
        {
            int ok = score >= 1000 ? 35 : score >= 750 ? 26 : score >= 500 ? 18 : 0;
            int bad = 35 - ok;
            var obj1 = new ExamEngine.ObjectiveReportItem
            {
                ObjectiveId = app == "word" ? "MO110.2.2" : app == "powerpoint" ? "MO310.1.3" : "MO210.4.2",
                Domain = code,
                NameVi = app == "word" ? "Định dạng văn bản và đoạn văn (Styles)" : app == "powerpoint" ? "Thiết lập kích thước trang chiếu & Slide Master" : "Tính toán dữ liệu bằng hàm SUM / AVERAGE / COUNT",
                NameEn = app == "word" ? "Format text and paragraphs" : app == "powerpoint" ? "Configure slide size and presentation" : "Perform calculations using functions",
                CorrectTasks = ok > 0 ? Math.Min(5, ok) : 0, TotalTasks = 5,
                Earned = ok > 0 ? Math.Min(5, ok) : 0, Max = 5
            };
            var obj2 = new ExamEngine.ObjectiveReportItem
            {
                ObjectiveId = app == "word" ? "MO110.4.2" : app == "powerpoint" ? "MO310.4.1" : "MO210.3.1",
                Domain = code,
                NameVi = app == "word" ? "Chèn và cập nhật mục lục tự động (TOC)" : app == "powerpoint" ? "Áp dụng hiệu ứng chuyển cảnh (Transitions)" : "Tạo và quản lý bảng dữ liệu Excel (Tables)",
                NameEn = app == "word" ? "Insert and update table of contents" : app == "powerpoint" ? "Apply slide transitions" : "Create and manage tables",
                CorrectTasks = score >= 750 ? 4 : 1, TotalTasks = 5,
                Earned = score >= 750 ? 4 : 1, Max = 5
            };
            var task1 = new ExamEngine.TaskReportItem
            {
                GlobalIndex = 1, ProjectId = "P1", ProjectTitle = "Dự án 1/7", TaskId = "T1",
                ObjectiveId = obj1.ObjectiveId,
                Prompt = app == "powerpoint"
                    ? "Đổi kích thước slide của bài thuyết trình sang chuẩn Widescreen (16:9)."
                    : app == "word"
                        ? "Áp dụng kiểu Heading 1 cho tiêu đề đoạn văn đầu tiên."
                        : "Tại sheet SalesQ1, ô D6, viết công thức SUM tính tổng cột Thành tiền (D3:D5).",
                Passed = score >= 750, Skipped = score == 0, Flagged = score < 750,
                Earned = score >= 750 ? 1 : 0, Max = 1,
                Criteria = new List<ExamEngine.CriterionReportItem>
                {
                    new() { Label = app == "powerpoint" ? "Kích thước trang chiếu (Widescreen 16:9)" : app == "word" ? "Kiểu đoạn văn (Heading 1)" : "Công thức dùng hàm SUM (SalesQ1!D6)", Passed = score >= 750, Detail = score >= 750 ? "Đạt yêu cầu" : (app == "powerpoint" ? "Hiện là 4:3, yêu cầu Widescreen 16:9" : "Chưa đúng yêu cầu"), Earned = score >= 750 ? 1 : 0, Max = 1 }
                },
                Solution = new ExamEngine.SolutionDetail
                {
                    Steps = app == "powerpoint"
                        ? new List<string> { "Mở tab Design (Thiết kế) trên thanh Ribbon.", "Trong nhóm Customize, bấm Slide Size (Kích thước Trang chiếu).", "Chọn Widescreen (16:9)." }
                        : app == "word"
                            ? new List<string> { "Đặt con trỏ vào đoạn tiêu đề đầu tiên.", "Mở tab Home (Trang đầu) -> nhóm Styles.", "Chọn kiểu Heading 1." }
                            : new List<string> { "Chọn sheet SalesQ1 và bấm vào ô D6.", "Nhập công thức =SUM(D3:D5) rồi nhấn Enter." },
                    Shortcuts = app == "word" ? new List<string> { "Ctrl + Alt + 1" } : app == "excel" ? new List<string> { "Alt + =" } : new List<string> { "Alt, G, S" },
                    CommonMistakes = new List<string> { "Không chọn đúng đối tượng / vùng dữ liệu trước khi áp dụng lệnh." },
                    Verified = true
                }
            };
            var data = new ExamEngine.AttemptReportData
            {
                AttemptId = "att_demo", ExamId = code.ToLowerInvariant(), ExamTitle = title,
                App = app, ExamCode = code, Mode = "testing", SubmittedAt = DateTime.Now,
                AttemptNumber = prev.HasValue ? 2 : 1, Score1000 = score, PassingScore = 700,
                PreviousScore1000 = prev, ElapsedSeconds = 1845, DurationMinutes = 50,
                CorrectCount = ok, IncorrectCount = score == 0 ? 0 : bad, SkippedCount = score == 0 ? 35 : 0,
                FlaggedCount = 2, HintsUsed = 0,
                Objectives = new List<ExamEngine.ObjectiveReportItem> { obj2, obj1 },
                Tasks = new List<ExamEngine.TaskReportItem> { task1 },
                NextObjectives = new List<ExamEngine.ObjectiveReportItem> { obj2, obj1 }
            };
            using var frm = new AttemptReportForm(data, dark, animateGauge: false);
            frm.StartPosition = FormStartPosition.Manual;
            frm.Location = new Point(20, 20);
            frm.Show();
            frm.PerformLayout();
            frm.Refresh();
            Application.DoEvents();
            using var bmp = new Bitmap(frm.Width, frm.Height);
            frm.DrawToBitmap(bmp, new Rectangle(0, 0, frm.Width, frm.Height));
            bmp.Save(Path.Combine(outDir, file), System.Drawing.Imaging.ImageFormat.Png);
            frm.Close();
        }
    }
}
