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
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--exam" && i + 1 < args.Length) examPath = args[++i];
            else if (args[i] == "--mode" && i + 1 < args.Length) mode = args[++i].ToLowerInvariant();
            else if (args[i] == "--host" && i + 1 < args.Length) lockedHost = SubjectTheme.NormalizeApp(args[++i]);
            else if (args[i] == "--theme" && i + 1 < args.Length)
            {
                var t = args[++i].ToLowerInvariant();
                if (t == "dark") forceDark = true;
                else if (t == "light") forceDark = false;
            }
        }

        Application.Run(new ExamRunnerForm(examPath, mode, lockedHost, forceDark));
    }
}
