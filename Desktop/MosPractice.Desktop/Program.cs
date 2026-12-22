namespace MosPractice.Desktop;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        string? examPath = null;
        string mode = "training";
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--exam" && i + 1 < args.Length) examPath = args[++i];
            else if (args[i] == "--mode" && i + 1 < args.Length) mode = args[++i].ToLowerInvariant();
        }

        Application.Run(new ExamRunnerForm(examPath, mode));
    }
}
