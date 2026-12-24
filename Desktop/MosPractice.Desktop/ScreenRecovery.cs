using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace MosPractice.Desktop;

/// <summary>
/// Screen WorkArea recovery, stale-crash self-healing, --reset-screen CLI handler,
/// out-of-process Watchdog (--watchdog), and Start Menu emergency recovery shortcut.
/// </summary>
public static class ScreenRecovery
{
    private const uint ABM_REMOVE = 0x00000001;
    private const uint ABM_GETTASKBARPOS = 0x00000005;
    private const uint SPI_SETWORKAREA = 0x002F;
    private const uint SPI_GETWORKAREA = 0x0030;
    private const uint SPIF_SENDCHANGE = 0x0002;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
        public int Width => Right - Left;
        public int Height => Bottom - Top;
        public Rectangle ToRectangle() => Rectangle.FromLTRB(Left, Top, Right, Bottom);
        public static RECT FromRectangle(Rectangle r) => new() { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom };
        public override string ToString() => $"[{Left},{Top}..{Right},{Bottom}]";
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct APPBARDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public int uCallbackMessage;
        public int uEdge;
        public RECT rc;
        public IntPtr lParam;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    public struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData);

    [DllImport("shell32.dll", CallingConvention = CallingConvention.StdCall)]
    private static extern UIntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, ref RECT pvParam, uint fWinIni);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, UIntPtr wParam, string? lParam, uint fuFlags, uint uTimeout, out UIntPtr lpdwResult);

    private static void ApplyWorkAreaFastNonBlocking(ref RECT rect)
    {
        // Update kernel work area immediately (0 = no blocking broadcast), then notify non-hung windows with 200ms timeout
        SystemParametersInfo(SPI_SETWORKAREA, 0, ref rect, 0);
        SendMessageTimeout(new IntPtr(0xffff), 0x001A /*WM_SETTINGCHANGE*/, new UIntPtr(SPI_SETWORKAREA), null, 0x0002 /*SMTO_ABORTIFHUNG*/, 200, out _);
    }

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll")]
    public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    public const uint MONITOR_DEFAULTTONEAREST = 2;

    private static string StateDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MosPractice");

    public static string ActiveMarkerPath => Path.Combine(StateDir, "appbar-active.json");

    public sealed class ActiveAppBarMarker
    {
        public int Pid { get; set; }
        public long Hwnd { get; set; }
        public int MonitorLeft { get; set; }
        public int MonitorTop { get; set; }
        public int MonitorRight { get; set; }
        public int MonitorBottom { get; set; }
        public int OrigWorkLeft { get; set; }
        public int OrigWorkTop { get; set; }
        public int OrigWorkRight { get; set; }
        public int OrigWorkBottom { get; set; }
        public string StartedAtUtc { get; set; } = "";
    }

    public static RECT GetPhysicalMonitorRect(IntPtr hwnd)
    {
        var hMon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (hMon != IntPtr.Zero && GetMonitorInfo(hMon, ref mi))
            return mi.rcMonitor;
        var s = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        return RECT.FromRectangle(s);
    }

    /// <summary>
    /// Computes the true clean work area of a monitor (rcMonitor minus Windows Taskbar only),
    /// completely independent of any current corrupted SPI_GETWORKAREA value.
    /// </summary>
    public static RECT ComputeCleanWorkAreaForMonitor(RECT rcMonitor)
    {
        var clean = rcMonitor;
        var abd = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>() };
        bool gotTaskbar = SHAppBarMessage(ABM_GETTASKBARPOS, ref abd) != UIntPtr.Zero;
        RECT tb = abd.rc;

        if (!gotTaskbar)
        {
            var tray = FindWindow("Shell_TrayWnd", null);
            if (tray != IntPtr.Zero && GetWindowRect(tray, out var tr))
                tb = tr;
            else
            {
                // Fallback when running in isolated desktop without Shell_TrayWnd: assume standard 60px@125% (or 48px@100%) bottom taskbar if primary
                int defaultTb = rcMonitor.Height >= 1080 ? 60 : 48;
                clean.Bottom = Math.Max(rcMonitor.Top + 400, rcMonitor.Bottom - defaultTb);
                return clean;
            }
        }

        // Check if taskbar intersects this monitor
        bool intersects = tb.Right > rcMonitor.Left && tb.Left < rcMonitor.Right &&
                          tb.Bottom > rcMonitor.Top && tb.Top < rcMonitor.Bottom;
        if (!intersects) return clean;

        int tbW = tb.Width;
        int tbH = tb.Height;
        if (tbH < rcMonitor.Height / 2)
        {
            // Horizontal taskbar (top or bottom)
            if (Math.Abs(tb.Bottom - rcMonitor.Bottom) <= 8)
                clean.Bottom = Math.Max(rcMonitor.Top + 400, tb.Top);
            else if (Math.Abs(tb.Top - rcMonitor.Top) <= 8)
                clean.Top = Math.Min(rcMonitor.Bottom - 400, tb.Bottom);
        }
        else if (tbW < rcMonitor.Width / 2)
        {
            // Vertical taskbar (left or right)
            if (Math.Abs(tb.Left - rcMonitor.Left) <= 8)
                clean.Left = Math.Min(rcMonitor.Right - 400, tb.Right);
            else if (Math.Abs(tb.Right - rcMonitor.Right) <= 8)
                clean.Right = Math.Max(rcMonitor.Left + 400, tb.Left);
        }
        return clean;
    }

    public static void WriteActiveMarker(IntPtr hwnd, RECT rcMonitor, RECT origWorkArea)
    {
        try
        {
            Directory.CreateDirectory(StateDir);
            var marker = new ActiveAppBarMarker
            {
                Pid = Environment.ProcessId,
                Hwnd = hwnd.ToInt64(),
                MonitorLeft = rcMonitor.Left,
                MonitorTop = rcMonitor.Top,
                MonitorRight = rcMonitor.Right,
                MonitorBottom = rcMonitor.Bottom,
                OrigWorkLeft = origWorkArea.Left,
                OrigWorkTop = origWorkArea.Top,
                OrigWorkRight = origWorkArea.Right,
                OrigWorkBottom = origWorkArea.Bottom,
                StartedAtUtc = DateTime.UtcNow.ToString("O")
            };
            File.WriteAllText(ActiveMarkerPath, JsonSerializer.Serialize(marker));
        }
        catch { }
    }

    public static void ClearActiveMarker()
    {
        try { if (File.Exists(ActiveMarkerPath)) File.Delete(ActiveMarkerPath); } catch { }
    }

    public static void ForceRemoveAppBarHwnd(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            var abd = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = hwnd };
            SHAppBarMessage(ABM_REMOVE, ref abd);
        }
        catch { }
    }

    /// <summary>
    /// Restores clean WorkArea across all monitors (and removes stale AppBar HWND if present).
    /// Safe to call from --reset-screen, Tray menu, Ctrl+Alt+Shift+M, Loop Breaker, or Watchdog.
    /// </summary>
    public static RECT RestoreAllMonitorsWorkArea(RECT? exactPreWorkArea = null, IntPtr staleHwnd = default)
    {
        if (staleHwnd != IntPtr.Zero)
            ForceRemoveAppBarHwnd(staleHwnd);

        // Also check marker file if no explicit rect was passed
        if (exactPreWorkArea == null && File.Exists(ActiveMarkerPath))
        {
            try
            {
                var m = JsonSerializer.Deserialize<ActiveAppBarMarker>(File.ReadAllText(ActiveMarkerPath));
                if (m != null)
                {
                    if (m.Hwnd != 0) ForceRemoveAppBarHwnd(new IntPtr(m.Hwnd));
                    if (m.OrigWorkRight > m.OrigWorkLeft && m.OrigWorkBottom - m.OrigWorkTop >= 400)
                    {
                        exactPreWorkArea = new RECT
                        {
                            Left = m.OrigWorkLeft,
                            Top = m.OrigWorkTop,
                            Right = m.OrigWorkRight,
                            Bottom = m.OrigWorkBottom
                        };
                    }
                }
            }
            catch { }
        }

        ClearActiveMarker();

        if (exactPreWorkArea.HasValue)
        {
            var target = exactPreWorkArea.Value;
            ApplyWorkAreaFastNonBlocking(ref target);
            DockDiagLogger.Log("WORKAREA_RESTORED_EXACT", $"restored={target}", staleHwnd, "recovery");
            return target;
        }

        RECT primaryRestored = default;
        var monitors = new List<RECT>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMon, IntPtr _, ref RECT _, IntPtr _) =>
        {
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfo(hMon, ref mi))
                monitors.Add(mi.rcMonitor);
            return true;
        }, IntPtr.Zero);

        if (monitors.Count == 0)
        {
            var s = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
            monitors.Add(RECT.FromRectangle(s));
        }

        foreach (var mon in monitors)
        {
            var clean = ComputeCleanWorkAreaForMonitor(mon);
            ApplyWorkAreaFastNonBlocking(ref clean);
            if (mon.Left == 0 && mon.Top == 0) primaryRestored = clean;
        }
        if (primaryRestored.Width <= 0) primaryRestored = ComputeCleanWorkAreaForMonitor(monitors[0]);
        DockDiagLogger.Log("WORKAREA_RESTORED_CALC", $"restored={primaryRestored}", staleHwnd, "recovery");
        return primaryRestored;
    }

    /// <summary>
    /// Startup self-healing: if a previous process crashed or was killed while holding an AppBar,
    /// immediately cleans up its AppBar registration and restores WorkArea before opening any UI.
    /// Also heals already-corrupted WorkArea (< 500px tall).
    /// </summary>
    public static bool SelfHealOnStartup()
    {
        bool healed = false;
        try
        {
            if (File.Exists(ActiveMarkerPath))
            {
                var m = JsonSerializer.Deserialize<ActiveAppBarMarker>(File.ReadAllText(ActiveMarkerPath));
                bool alive = false;
                if (m != null && m.Pid > 0 && m.Pid != Environment.ProcessId)
                {
                    try
                    {
                        using var proc = Process.GetProcessById(m.Pid);
                        alive = !proc.HasExited && proc.ProcessName.Contains("MosPractice", StringComparison.OrdinalIgnoreCase);
                    }
                    catch { alive = false; }
                }

                if (!alive)
                {
                    RECT? orig = (m != null && m.OrigWorkBottom - m.OrigWorkTop >= 400)
                        ? new RECT { Left = m.OrigWorkLeft, Top = m.OrigWorkTop, Right = m.OrigWorkRight, Bottom = m.OrigWorkBottom }
                        : null;
                    RestoreAllMonitorsWorkArea(orig, m != null ? new IntPtr(m.Hwnd) : IntPtr.Zero);
                    DockDiagLogger.Log("SELF_HEAL_MARKER", $"Recovered from crashed PID={m?.Pid}", IntPtr.Zero, "recovery");
                    healed = true;
                }
            }

            // Extra safety: if current SPI_GETWORKAREA height was left crushed (< 450px), heal it immediately!
            var curWa = new RECT();
            if (SystemParametersInfo(SPI_GETWORKAREA, 0, ref curWa, 0) && curWa.Height > 0 && curWa.Height < 450)
            {
                RestoreAllMonitorsWorkArea();
                DockDiagLogger.Log("SELF_HEAL_CRUSHED_WA", $"Crushed workArea={curWa} healed", IntPtr.Zero, "recovery");
                healed = true;
            }
        }
        catch { }
        return healed;
    }

    /// <summary>
    /// Spawns a tiny background guardian process that waits for parentPid to exit; if parentPid
    /// is killed abruptly (End Task / TerminateProcess) while appbar-active.json still exists,
    /// the watchdog restores WorkArea within milliseconds.
    /// </summary>
    public static Process? SpawnWatchdog(IntPtr hwnd, RECT origWorkArea)
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe)) return null;
            var args = $"--watchdog {Environment.ProcessId} {hwnd.ToInt64()} {origWorkArea.Left},{origWorkArea.Top},{origWorkArea.Right},{origWorkArea.Bottom}";
            return Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = args,
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            });
        }
        catch
        {
            return null;
        }
    }

    public static int RunWatchdogMain(string[] args)
    {
        // args: --watchdog <pid> <hwnd> <L,T,R,B>
        if (args.Length < 4 || !int.TryParse(args[1], out int parentPid)) return 1;
        long.TryParse(args[2], out long hwndVal);
        RECT? orig = null;
        var parts = args[3].Split(',');
        if (parts.Length == 4 &&
            int.TryParse(parts[0], out int l) && int.TryParse(parts[1], out int t) &&
            int.TryParse(parts[2], out int r) && int.TryParse(parts[3], out int b))
        {
            orig = new RECT { Left = l, Top = t, Right = r, Bottom = b };
        }

        try
        {
            using var parent = Process.GetProcessById(parentPid);
            parent.WaitForExit();
        }
        catch { /* Parent already exited */ }

        // Give clean shutdown 150ms to delete marker; if marker still exists (or WorkArea is crushed), restore immediately!
        Thread.Sleep(150);
        var curWa = new RECT();
        SystemParametersInfo(SPI_GETWORKAREA, 0, ref curWa, 0);
        bool crushed = orig.HasValue && curWa.Bottom < orig.Value.Bottom;
        if (File.Exists(ActiveMarkerPath) || crushed)
        {
            RestoreAllMonitorsWorkArea(orig, new IntPtr(hwndVal));
        }
        return 0;
    }

    public static void EnsureStartMenuResetShortcut()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe)) return;
            var programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            var folder = Path.Combine(programs, "MosPractice");
            Directory.CreateDirectory(folder);
            var lnkPath = Path.Combine(folder, "MosPractice - Khôi phục màn hình.lnk");
            if (File.Exists(lnkPath)) return;

            var t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) return;
            dynamic? shell = Activator.CreateInstance(t);
            if (shell == null) return;
            dynamic sc = shell.CreateShortcut(lnkPath);
            sc.TargetPath = exe;
            sc.Arguments = "--reset-screen";
            sc.WorkingDirectory = Path.GetDirectoryName(exe)!;
            sc.Description = "Khôi phục vùng làm việc màn hình Windows về mặc định";
            sc.Save();
        }
        catch { }
    }
}
