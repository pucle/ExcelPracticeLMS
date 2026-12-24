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
}
