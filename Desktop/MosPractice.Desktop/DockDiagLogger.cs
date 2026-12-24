using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace MosPractice.Desktop;

/// <summary>
/// High-resolution diagnostic logger (--diag) for AppBar, WindowPos, DPI, DisplayChange, and WorkArea telemetry.
/// </summary>
public static class DockDiagLogger
{
    private static readonly object Sync = new();
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static string? _logPath;

    public static bool Enabled { get; private set; }
    public static string? LogPath => _logPath;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; public override string ToString() => $"[{Left},{Top}..{Right},{Bottom} ({Right - Left}x{Bottom - Top})]"; }

    private const uint SPI_GETWORKAREA = 0x0030;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, ref RECT pvParam, uint fWinIni);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    public static void Init(bool enabled, string? customLogPath = null)
    {
        Enabled = enabled;
        if (!enabled) return;
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MosPractice", "logs");
        Directory.CreateDirectory(dir);
        _logPath = string.IsNullOrWhiteSpace(customLogPath)
            ? Path.Combine(dir, $"dock-diag-{DateTime.Now:yyyyMMdd-HHmmss}-{Environment.ProcessId}.log")
            : customLogPath;
        Directory.CreateDirectory(Path.GetDirectoryName(_logPath)!);
        Log("DIAG_START", $"PID={Environment.ProcessId} OS={Environment.OSVersion}", IntPtr.Zero);
    }

    public static RECT GetRawWorkArea()
    {
        var rc = new RECT();
        SystemParametersInfo(SPI_GETWORKAREA, 0, ref rc, 0);
        return rc;
    }

    public static void Log(string evt, string detail, IntPtr hwnd = default, string source = "self")
    {
        if (!Enabled || string.IsNullOrEmpty(_logPath)) return;
        try
        {
            var wa = GetRawWorkArea();
            uint dpi = hwnd != IntPtr.Zero ? GetDpiForWindow(hwnd) : 96;
            var line = $"{Clock.ElapsedMilliseconds,7}ms | {DateTime.Now:HH:mm:ss.fff} | {evt,-22} | src={source,-8} | dpi={dpi,3} | workArea={wa} | {detail}{Environment.NewLine}";
            lock (Sync)
            {
                File.AppendAllText(_logPath, line, Encoding.UTF8);
            }
        }
        catch { }
    }
}
