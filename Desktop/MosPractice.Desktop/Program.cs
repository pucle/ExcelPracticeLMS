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

        if (args.Any(a => a.Equals("--self-test-api-wake", StringComparison.OrdinalIgnoreCase)))
        {
            Environment.ExitCode = RunApiWakeSelfTest(simulateSlowSeconds: 0);
            return;
        }
        if (args.Any(a => a.Equals("--self-test-api-wake-60s", StringComparison.OrdinalIgnoreCase)))
        {
            Environment.ExitCode = RunApiWakeSelfTest(simulateSlowSeconds: 60);
            return;
        }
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
            if (args[i].Equals("--self-test-v15", StringComparison.OrdinalIgnoreCase))
            {
                Environment.ExitCode = RunV15SelfTest(args[i + 1]);
                return;
            }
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
        AppBrand.EnsureDataMigrated();
        ScreenRecovery.SelfHealOnStartup();
        ScreenRecovery.EnsureStartMenuResetShortcut();
        // Gọi ngầm /health để đánh thức máy chủ Render ngay khi mở app (không chặn giao diện)
        ExamEngine.ApiClient.Shared.WarmUpInBackground(SecureAuthStore.ResolveDefaultServerUrl());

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
            if (AppBrand.IsDeepLink(a)) launchUri = a;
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

            bool standaloneNoArgs = openHomeOnStart || (string.IsNullOrWhiteSpace(examPath) && string.IsNullOrWhiteSpace(launchUri) && string.IsNullOrWhiteSpace(lockedHost) && !simViewport.HasValue && !pickOffice);
            // Mở app luôn vào thẳng Trang chủ 3 môn (không bắt chọn môn / chạy wizard trước)

            if (layout != "bottom")
            {
                Application.Run(new ExamRunnerForm(examPath, mode, lockedHost, forceDark));
                return;
            }

            bool useLegacyUi = args.Any(a => a.Equals("--legacy-ui", StringComparison.OrdinalIgnoreCase));
            LoadedExamPackage? launchPackage = null;
            while (true)
            {
                if (standaloneNoArgs)
                {
                    if (!useLegacyUi)
                    {
                        try
                        {
                            using var webHome = new CertiLabWebHomeForm(forceDark ?? false);
                            if (webHome.ShowDialog() != DialogResult.OK)
                                return;
                            examPath = webHome.LaunchExamPath;
                            lockedHost = webHome.LaunchApp;
                            mode = webHome.LaunchMode;
                            launchUri = webHome.LaunchUri;
                            launchPackage = webHome.LaunchPackage;
                            forceDark = webHome.LaunchDark;
                            standaloneNoArgs = false;
                        }
                        catch
                        {
                            useLegacyUi = true;
                        }
                    }
                    if (standaloneNoArgs && useLegacyUi)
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

    private static int RunApiWakeSelfTest(int simulateSlowSeconds)
    {
        return RunApiWakeSelfTestAsync(simulateSlowSeconds).GetAwaiter().GetResult();
    }

    private static async Task<int> RunApiWakeSelfTestAsync(int simulateSlowSeconds)
    {
        int fail = 0;
        void Check(bool ok, string msg)
        {
            Console.WriteLine((ok ? "[PASS] " : "[FAIL] ") + msg);
            if (!ok) fail++;
        }

        // 1. Strict JSON health check validation
        Check(!ExamEngine.ApiClient.IsValidHealthOkJson(""), "Rejects empty body");
        Check(!ExamEngine.ApiClient.IsValidHealthOkJson("<html>warming</html>"), "Rejects HTML 200");
        Check(!ExamEngine.ApiClient.IsValidHealthOkJson("{\"ok\":true}"), "Rejects HTTP 200 missing status=ok");
        Check(ExamEngine.ApiClient.IsValidHealthOkJson("{\"status\":\"ok\"}"), "Accepts {\"status\":\"ok\"}");

        // 2. Fake local HTTP server using HttpClient test handler (100% deterministic, zero Windows URLACL/firewall issues)
        var sw = System.Diagnostics.Stopwatch.StartNew();
        int healthHits = 0, postHits = 0;
        string? seenIdemKey = null;
        int wakeAfterSec = simulateSlowSeconds > 0 ? simulateSlowSeconds : 2;
        var baseUrl = "https://mock-certilab.local";

        using var fakeHandler = new FakeWakeHttpHandler(req =>
        {
            var path = req.RequestUri?.AbsolutePath ?? "";
            if (path == "/health")
            {
                int hit = Interlocked.Increment(ref healthHits);
                if (hit == 1)
                    return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                    { Content = new StringContent("{\"warming\":true}", System.Text.Encoding.UTF8, "application/json") };
                if (sw.Elapsed.TotalSeconds < wakeAfterSec)
                    return new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable)
                    { Content = new StringContent("{\"status\":\"starting\"}", System.Text.Encoding.UTF8, "application/json") };
                return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                { Content = new StringContent("{\"status\":\"ok\"}", System.Text.Encoding.UTF8, "application/json") };
            }
            if (path == "/submit" && req.Method == HttpMethod.Post)
            {
                Interlocked.Increment(ref postHits);
                seenIdemKey = req.Headers.TryGetValues("Idempotency-Key", out var vals) ? vals.FirstOrDefault() : null;
                return new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError)
                { Content = new StringContent("{\"error\":\"simulated\"}", System.Text.Encoding.UTF8, "application/json") };
            }
            return new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
        });

        using (var client = new ExamEngine.ApiClient(fakeHandler)
        {
            PerAttemptTimeout = TimeSpan.FromSeconds(5),
            RetryDelay = TimeSpan.FromSeconds(simulateSlowSeconds > 0 ? 3 : 1),
            MaxWakeDuration = TimeSpan.FromSeconds(120)
        })
        {
            // Concurrent callers MUST coalesce onto 1 shared wake task (no duplicate pings!)
            var t1 = client.EnsureBackendAwakeAsync(baseUrl);
            var t2 = client.EnsureBackendAwakeAsync(baseUrl);
            var t3 = client.EnsureBackendAwakeAsync(baseUrl);
            var results = await Task.WhenAll(t1, t2, t3);
            Check(results.All(r => r), $"All 3 coalesced callers woke after {sw.Elapsed.TotalSeconds:0.0}s (healthHits={healthHits})");

            // POST MUST send Idempotency-Key and MUST NOT blindly retry on HTTP 500
            var pr = await client.PostJsonAsync(baseUrl, "/submit", new { score = 750 });
            Check(!string.IsNullOrWhiteSpace(seenIdemKey), $"POST included Idempotency-Key: {seenIdemKey}");
            Check(postHits == 1, $"POST did NOT blindly retry on 500 (postHits={postHits})");
            Check(!pr.Ok && pr.StatusCode == 500, "POST returned real HTTP 500 status");
        }

        // 3. Network down / unreachable server test (fast max duration)
        using var deadClient = new ExamEngine.ApiClient
        {
            PerAttemptTimeout = TimeSpan.FromSeconds(1),
            RetryDelay = TimeSpan.FromSeconds(1),
            MaxWakeDuration = TimeSpan.FromSeconds(3)
        };
        bool deadOk = await deadClient.EnsureBackendAwakeAsync("http://127.0.0.1:1");
        Check(!deadOk, "Unreachable server cleanly returned false after MaxWakeDuration without throwing");

        Console.WriteLine(fail == 0 ? "ALL API WAKE SELF TESTS PASSED!" : $"API WAKE SELF TESTS FAILED: {fail}");
        return fail == 0 ? 0 : 1;
    }

    private sealed class FakeWakeHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }

    private static int RunV15SelfTest(string outDir)
    {
        Directory.CreateDirectory(outDir);
        int fail = 0;
        void Check(bool ok, string msg)
        {
            Console.WriteLine((ok ? "[PASS] " : "[FAIL] ") + msg);
            if (!ok) fail++;
        }

        // 1. Markdown renderer must strip raw ** and ` tokens while rendering rich fonts
        using var rtb = new RichTextBox { Width = 920, Height = 56, ReadOnly = true, BorderStyle = BorderStyle.None };
        var sampleMd = "Câu 1: Trên trang tính **Operators**, điền vùng **B4:B7** bằng công thức `=SUM(A4:A7)` theo đúng thứ tự phép tính.";
        MarkdownTextRenderer.ApplyToRichTextBox(rtb, sampleMd, 10.5f, Color.FromArgb(0x1B, 0x1F, 0x24), Color.White, Color.FromArgb(0xEE, 0xF2, 0xF7), Color.FromArgb(0x0F, 0x4C, 0x81));
        Check(!MarkdownTextRenderer.ContainsRawMarkdownTokens(rtb.Text), $"Zero raw Markdown tokens: \"{rtb.Text}\"");

        // 2. Legacy MO-200 normalized to MO-210 + Vietnamese label
        var (chip, tip) = ObjectiveBadgeHelper.FormatChip("MO-200 | Perform operations by using formulas and functions", "excel", false);
        Check(chip.StartsWith("MO-210") && chip.Contains("công thức và hàm"), $"Objective normalized: \"{chip}\" (tip: \"{tip}\")");

        // 3. Partial score badge (Vietnamese comma decimal + NO ms in normal mode)
        DockDiagLogger.Init(false, null);
        var partialVi = ObjectiveBadgeHelper.FormatTaskResultBadge(1.5, 5, false, false, 218);
        Check(partialVi == "◐ Đạt một phần (1,5/5 điểm)", $"Partial VI badge (no ms): \"{partialVi}\"");
        var passVi = ObjectiveBadgeHelper.FormatTaskResultBadge(5, 5, true, false, 180);
        Check(passVi == "✓ Đạt (5/5 điểm)", $"Pass VI badge (no ms): \"{passVi}\"");
        var zeroVi = ObjectiveBadgeHelper.FormatTaskResultBadge(0, 5, false, false, 150);
        Check(zeroVi == "✗ Chưa đạt (0/5 điểm)", $"Zero VI badge (no ms): \"{zeroVi}\"");

        // 4. Capture real visual proof card showing rendered Markdown + normalized chip + partial badge
        using var frm = new Form { Text = "MosPractice — Vấn đề 15 Proof", ClientSize = new Size(980, 150), BackColor = Color.White, StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };
        var top = new Panel { Dock = DockStyle.Top, Height = 34, BackColor = Color.FromArgb(0x10, 0x7C, 0x41) };
        top.Controls.Add(new Label { Text = "EXCEL · MO-210   Dự án 1/9   Training   02:25", ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 9.5f), Location = new Point(14, 8), AutoSize = true });
        var chipLbl = new Label { Text = chip, ForeColor = Color.FromArgb(0x10, 0x7C, 0x41), Font = new Font("Segoe UI Semibold", 8.8f), Dock = DockStyle.Top, Height = 24, TextAlign = ContentAlignment.MiddleRight, Padding = new Padding(0, 4, 14, 0) };
        rtb.Dock = DockStyle.Top;
        rtb.Margin = new Padding(14, 4, 14, 4);
        var rtbWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 4, 14, 4), BackColor = Color.White };
        rtb.Dock = DockStyle.Fill;
        rtbWrap.Controls.Add(rtb);
        var bot = new Panel { Dock = DockStyle.Bottom, Height = 36, BackColor = Color.FromArgb(0xF3, 0xF5, 0xF8) };
        bot.Controls.Add(new Label { Text = partialVi, ForeColor = Color.FromArgb(0xB4, 0x53, 0x09), Font = new Font("Segoe UI Semibold", 9.2f), Location = new Point(14, 9), AutoSize = true });
        frm.Controls.Add(rtbWrap);
        frm.Controls.Add(chipLbl);
        frm.Controls.Add(top);
        frm.Controls.Add(bot);
        frm.Show();
        frm.PerformLayout();
        frm.Refresh();
        Application.DoEvents();
        using var bmp = new Bitmap(frm.Width, frm.Height);
        frm.DrawToBitmap(bmp, new Rectangle(0, 0, frm.Width, frm.Height));
        bmp.Save(Path.Combine(outDir, "v15_markdown_and_partial_badge.png"), System.Drawing.Imaging.ImageFormat.Png);
        frm.Close();
        return fail == 0 ? 0 : 1;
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
