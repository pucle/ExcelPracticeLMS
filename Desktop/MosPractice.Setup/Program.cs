namespace MosPractice.Setup;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        bool demoComplete = args.Any(a => a.Equals("--demo-complete", StringComparison.OrdinalIgnoreCase));
        bool quiet = args.Any(a => a.Equals("--quiet", StringComparison.OrdinalIgnoreCase) || a.Equals("--silent", StringComparison.OrdinalIgnoreCase) || a.Equals("/S", StringComparison.OrdinalIgnoreCase));
        string? payloadDir = null;
        int updateParentPid = 0;
        string? expectedUpdateVersion = null;

        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].Equals("--payload", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                payloadDir = args[++i];
            else if (args[i].Equals("--update-from", StringComparison.OrdinalIgnoreCase) && i + 2 < args.Length)
            {
                int.TryParse(args[++i], out updateParentPid);
                expectedUpdateVersion = args[++i];
            }
        }
        Application.Run(new SetupForm(demoComplete, payloadDir, updateParentPid, expectedUpdateVersion, quiet));
    }
}
