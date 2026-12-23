namespace MosPractice.Desktop;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        string? examPath = null;
        string mode = "training";
        string? lockedHost = null;
        bool? forceDark = null;
        string layout = "bottom"; // bottom (default) | side (legacy fallback)
        string dock = "appbar"; // appbar | setwindowpos
        Size? simViewport = null;
        int simDpi = 100;

        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--exam" && i + 1 < args.Length) examPath = args[++i];
            else if (args[i] == "--mode" && i + 1 < args.Length) mode = args[++i].ToLowerInvariant();
            else if (args[i] == "--host" && i + 1 < args.Length) lockedHost = SubjectTheme.NormalizeApp(args[++i]);
            else if (args[i] == "--layout" && i + 1 < args.Length) layout = args[++i].ToLowerInvariant();
            else if (args[i] == "--dock" && i + 1 < args.Length) dock = args[++i].ToLowerInvariant();
            else if (args[i] == "--sim-dpi" && i + 1 < args.Length && int.TryParse(args[++i], out int d)) simDpi = d;
            else if (args[i] == "--sim-size" && i + 1 < args.Length)
            {
                var parts = args[++i].Split('x', 'X');
                if (parts.Length == 2 && int.TryParse(parts[0], out int sw) && int.TryParse(parts[1], out int sh))
                    simViewport = new Size(sw, sh);
            }
            else if (args[i] == "--theme" && i + 1 < args.Length)
            {
                var t = args[++i].ToLowerInvariant();
                if (t == "dark") forceDark = true;
                else if (t == "light") forceDark = false;
            }
        }

        if (layout == "bottom")
            Application.Run(new BottomExamBarForm(examPath, mode, lockedHost, forceDark, dock, simViewport, simDpi));
        else
            Application.Run(new ExamRunnerForm(examPath, mode, lockedHost, forceDark));
    }
}
