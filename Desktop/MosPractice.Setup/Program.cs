namespace MosPractice.Setup;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        bool demoComplete = args.Any(a => a.Equals("--demo-complete", StringComparison.OrdinalIgnoreCase));
        string? payloadDir = null;
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals("--payload", StringComparison.OrdinalIgnoreCase))
                payloadDir = args[i + 1];
        }
        Application.Run(new SetupForm(demoComplete, payloadDir));
    }
}
