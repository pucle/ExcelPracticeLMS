using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace MosPractice.ComSpike;

/// <summary>
/// Late-bound COM automation spike for Excel, Word, and PowerPoint on Windows.
/// Proves Open -> SaveCopy -> Close lifecycle without requiring Office PIA DLLs or M365 Admin.
/// </summary>
[SupportedOSPlatform("windows")]
public static class OfficeComHost
{
    public static bool IsInstalled(string app)
    {
        var progId = ProgIdFor(app);
        return Type.GetTypeFromProgID(progId) != null;
    }

    public static string ProgIdFor(string app) => app.ToLowerInvariant() switch
    {
        "excel" => "Excel.Application",
        "word" => "Word.Application",
        "powerpoint" => "PowerPoint.Application",
        _ => throw new ArgumentException($"Unsupported app: {app}")
    };

    /// <summary>Opens a file in the real Office app, saves a snapshot copy for OOXML grading, and closes cleanly.</summary>
    public static (bool ok, string message) RunSpike(string app, string sourceFile, string copyOutFile)
    {
        var progId = ProgIdFor(app);
        var comType = Type.GetTypeFromProgID(progId);
        if (comType == null) return (false, $"{progId} is not registered on this machine.");

        object? appObj = null;
        object? docObj = null;
        try
        {
            appObj = Activator.CreateInstance(comType);
            if (appObj == null) return (false, $"Failed to instantiate {progId}.");
            dynamic office = appObj;

            var fullSrc = Path.GetFullPath(sourceFile);
            var fullOut = Path.GetFullPath(copyOutFile);
            Directory.CreateDirectory(Path.GetDirectoryName(fullOut)!);
            if (File.Exists(fullOut)) File.Delete(fullOut);

            switch (app.ToLowerInvariant())
            {
                case "excel":
                    office.Visible = false;
                    office.DisplayAlerts = false;
                    docObj = office.Workbooks.Open(fullSrc);
                    ((dynamic)docObj).SaveCopyAs(fullOut);
                    ((dynamic)docObj).Close(false);
                    office.Quit();
                    break;

                case "word":
                    office.Visible = false;
                    office.DisplayAlerts = 0; // wdAlertsNone
                    docObj = office.Documents.Open(fullSrc, ReadOnly: false, Visible: false);
                    // Save current state then copy file cleanly (Word doesn't have SaveCopyAs; SaveAs2 with AddToRecentFiles=false works)
                    ((dynamic)docObj).SaveAs2(fullOut, 16); // wdFormatXMLDocument (.docx)
                    ((dynamic)docObj).Close(false);
                    office.Quit(false);
                    break;

                case "powerpoint":
                    // PowerPoint requires WithWindow=msoFalse (0) for headless open
                    docObj = office.Presentations.Open(fullSrc, 0, 0, 0);
                    ((dynamic)docObj).SaveCopyAs(fullOut);
                    ((dynamic)docObj).Close();
                    office.Quit();
                    break;
            }

            var ok = File.Exists(fullOut) && new FileInfo(fullOut).Length > 0;
            return (ok, ok ? $"COM Spike OK ({progId}) -> {fullOut} ({new FileInfo(fullOut).Length} bytes)" : "Output copy missing.");
        }
        catch (Exception ex)
        {
            return (false, $"COM Spike failed ({progId}): {ex.Message}");
        }
        finally
        {
            if (docObj != null && Marshal.IsComObject(docObj)) Marshal.FinalReleaseComObject(docObj);
            if (appObj != null && Marshal.IsComObject(appObj)) Marshal.FinalReleaseComObject(appObj);
        }
    }

    public static int Main(string[] args)
    {
        Console.WriteLine("=== MosPractice .NET 8 Office COM Spike ===");
        foreach (var app in new[] { "excel", "word", "powerpoint" })
        {
            Console.WriteLine($"  {app,-11}: {(IsInstalled(app) ? "INSTALLED (ProgID found)" : "NOT FOUND")}");
        }
        if (args.Length >= 3)
        {
            var (ok, msg) = RunSpike(args[0], args[1], args[2]);
            Console.WriteLine(msg);
            return ok ? 0 : 1;
        }
        return 0;
    }
}
