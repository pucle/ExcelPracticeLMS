namespace MosPractice.Setup;

internal static class Program
{
    /// <summary>
    /// Exit codes (documented for school silent deployment):
    ///   0 = Success (installed / updated / uninstalled)
    ///   1 = General error or missing payload
    ///   2 = File locked / insufficient write permission
    ///   3 = Same or newer version already installed (--check-version)
    /// </summary>
    [STAThread]
    static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        ApplicationConfiguration.Initialize();

        bool demoComplete = args.Any(a => a.Equals("--demo-complete", StringComparison.OrdinalIgnoreCase));
        bool quiet = args.Any(a => a.Equals("--quiet", StringComparison.OrdinalIgnoreCase)
                                || a.Equals("--silent", StringComparison.OrdinalIgnoreCase)
                                || a.Equals("/S", StringComparison.OrdinalIgnoreCase));
        bool uninstall = args.Any(a => a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase));
        bool checkVersion = args.Any(a => a.Equals("--check-version", StringComparison.OrdinalIgnoreCase));
        bool english = args.Any(a => a.Equals("--lang=en", StringComparison.OrdinalIgnoreCase));
        string? payloadDir = null;
        int updateParentPid = 0;
        string? expectedUpdateVersion = null;
        string? captureOut = null;

        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].Equals("--payload", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                payloadDir = args[++i];
            else if (args[i].Equals("--lang", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                english = args[++i].Equals("en", StringComparison.OrdinalIgnoreCase);
            else if (args[i].Equals("--capture-proof", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                captureOut = args[++i];
            else if (args[i].Equals("--update-from", StringComparison.OrdinalIgnoreCase) && i + 2 < args.Length)
            {
                int.TryParse(args[++i], out updateParentPid);
                expectedUpdateVersion = args[++i];
            }
        }

        if (checkVersion)
            return SetupForm.CheckInstalledVersionExitCode();

        if (uninstall)
            return SetupForm.RunUninstall(quiet, english);

        if (!string.IsNullOrWhiteSpace(captureOut))
        {
            using var form = new SetupForm(demoComplete: true, english: english);
            form.CaptureProofScreenshot(captureOut);
            return 0;
        }

        using var mainForm = new SetupForm(demoComplete, payloadDir, updateParentPid, expectedUpdateVersion, quiet, english);
        Application.Run(mainForm);
        return mainForm.ExitCode;
    }
}
