namespace MosPractice.Desktop;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        string? examPath = null;
        string? launchUri = null;
        string mode = "training";
        string? lockedHost = null;
        bool? forceDark = null;
        string layout = "bottom"; // bottom (default) | side (legacy fallback)
        string dock = "appbar"; // appbar | setwindowpos
        Size? simViewport = null;
        int simDpi = 100;
        bool pickOffice = false;
        string? simulateUpdate = null;

        for (int i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (a.StartsWith("mospractice://", StringComparison.OrdinalIgnoreCase)) launchUri = a;
            else if (a == "--uri" && i + 1 < args.Length) launchUri = args[++i];
            else if (a == "--exam" && i + 1 < args.Length) examPath = args[++i];
            else if (a == "--mode" && i + 1 < args.Length) mode = args[++i].ToLowerInvariant();
            else if (a == "--host" && i + 1 < args.Length) lockedHost = SubjectTheme.NormalizeApp(args[++i]);
            else if (a == "--layout" && i + 1 < args.Length) layout = args[++i].ToLowerInvariant();
            else if (a == "--dock" && i + 1 < args.Length) dock = args[++i].ToLowerInvariant();
            else if (a == "--pick-office") pickOffice = true;
            else if (a == "--simulate-update" && i + 1 < args.Length) simulateUpdate = args[++i];
            else if (a == "--sim-dpi" && i + 1 < args.Length && int.TryParse(args[++i], out int d)) simDpi = d;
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
                // Direct file double-click (.mospractice, .expractice, .json)
                examPath = a;
            }
        }

        if (pickOffice && string.IsNullOrWhiteSpace(examPath) && string.IsNullOrWhiteSpace(launchUri))
        {
            using var picker = new OfficePickerDialog();
            if (picker.ShowDialog() == DialogResult.OK && !string.IsNullOrWhiteSpace(picker.SelectedApp))
            {
                lockedHost = picker.SelectedApp;
            }
            else
            {
                return;
            }
        }

        if (layout == "bottom")
            Application.Run(new BottomExamBarForm(examPath, mode, lockedHost, forceDark, dock, simViewport, simDpi, launchUri, simulateUpdate));
        else
            Application.Run(new ExamRunnerForm(examPath, mode, lockedHost, forceDark));
    }
}
