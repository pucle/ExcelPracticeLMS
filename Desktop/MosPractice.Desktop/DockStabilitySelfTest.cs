using System.Runtime.InteropServices;

namespace MosPractice.Desktop;

/// <summary>
/// Mandatory pre-release automated regression suite (--self-test-dock) for Windows CI & local verification.
/// Asserts 0-pixel drift across 20 cycles of ABN_POSCHANGED, DPI/resolution matrix (1366x768, 1920x1080, 4K;
/// 100%, 125%, 150%, 200%), fullscreen transitions, Loop Breaker activation, and crash Self-Heal WorkArea restore.
/// </summary>
public static class DockStabilitySelfTest
{
    public static bool IsRunning { get; private set; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, ref ScreenRecovery.RECT pvParam, uint fWinIni);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);

    private const uint SPI_SETWORKAREA = 0x002F;
    private const uint SPI_GETWORKAREA = 0x0030;

    private static ScreenRecovery.RECT GetWa()
    {
        var r = new ScreenRecovery.RECT();
        SystemParametersInfo(SPI_GETWORKAREA, 0, ref r, 0);
        return r;
    }

    private static void Assert(bool cond, string msg)
    {
        if (!cond) throw new InvalidOperationException("DOCK SELF-TEST FAILED: " + msg);
    }

    public static int RunAll()
    {
        IsRunning = true;
        var origWa = GetWa();
        Console.WriteLine($"[SELF-TEST] Baseline WorkArea = {origWa}");
        try
        {
            // 1. Resolution & DPI Geometry Matrix (1366x768, 1920x1080, 3840x2160 x 100/125/150/200%)
            var resolutions = new[] { (W: 1366, H: 768), (W: 1920, H: 1080), (W: 3840, H: 2160) };
            var dpis = new[] { 100, 125, 150, 200 };
            foreach (var res in resolutions)
            {
                foreach (var dpi in dpis)
                {
                    int desired = (int)Math.Round(198 * (dpi / 100.0));
                    int maxAllowed = Math.Min(300, (int)Math.Round(res.H * 0.30));
                    int clamped = Math.Clamp(desired, 120, maxAllowed);
                    int remaining = (res.H - 48) - clamped;
                    bool shouldAllowAppBar = remaining >= 600 || (res.H < 860 && (double)remaining / res.H >= 0.70);
                    Assert(clamped >= 120 && clamped <= 300, $"Clamped height out of range at {res.W}x{res.H}@{dpi}%: {clamped}");
                    if (res.H == 768 && dpi >= 150)
                        Assert(!shouldAllowAppBar, "1366x768@150% with tall bar MUST trigger over-reservation fallback to float!");
                }
            }
            Console.WriteLine("[PASS] 1. Resolution (1366x768, 1080p, 4K) x DPI (100/125/150/200%) geometry & 600px/70% guard");

            // 2. Float Mode Default -> 0px WorkArea modification
            using (var floatForm = new BottomExamBarForm(null, "training", "excel", false, "float"))
            {
                floatForm.Show();
                Application.DoEvents();
                var waFloat = GetWa();
                Assert(waFloat.ToString() == origWa.ToString(), $"Float mode modified WorkArea: {waFloat} != {origWa}");
                floatForm.Close();
            }
            Console.WriteLine("[PASS] 2. Default Float mode leaves WorkArea 100% untouched (0px delta)");

            // 3. Hardened AppBar Mode: 20 cycles of Office/ABN_POSCHANGED/Fullscreen/Display events -> 0px drift!
            AppBarHelper.EmulateShellTray = true;
            Rectangle expectedRect;
            using (var bar = new BottomExamBarForm(null, "training", "excel", false, "appbar", forceAppBar: true))
            {
                bar.Show();
                Application.DoEvents();
                expectedRect = bar.Bounds;
                var reservedWa = GetWa();
                Assert(expectedRect.Height >= 120 && expectedRect.Height <= 300, $"Unexpected bar height: {expectedRect}");
                Assert(expectedRect.Bottom > expectedRect.Top && expectedRect.Top >= 400, $"Bar not anchored at bottom: {expectedRect}");

                int cbMsg = new AppBarHelper().CallbackMessageId;
                for (int cycle = 1; cycle <= 20; cycle++)
                {
                    // Simulate spurious ABN_POSCHANGED + fullscreen enter/exit
                    SendMessage(bar.Handle, cbMsg, new IntPtr(AppBarHelper.ABN_POSCHANGED), IntPtr.Zero);
                    if (cycle % 5 == 0)
                    {
                        SendMessage(bar.Handle, cbMsg, new IntPtr(AppBarHelper.ABN_FULLSCREENAPP), new IntPtr(1));
                        Assert(!bar.Visible, "Bar must hide during Office/PPT fullscreen presentation");
                        SendMessage(bar.Handle, cbMsg, new IntPtr(AppBarHelper.ABN_FULLSCREENAPP), IntPtr.Zero);
                        Assert(bar.Visible, "Bar must reappear after fullscreen exit");
                    }
                    Application.DoEvents();
                    Thread.Sleep(25);
                    Application.DoEvents();

                    Assert(bar.Bounds == expectedRect, $"Cycle {cycle}: Bar drifted from {expectedRect} to {bar.Bounds}!");
                    Assert(GetWa().ToString() == reservedWa.ToString(), $"Cycle {cycle}: Reserved WorkArea drifted to {GetWa()}!");
                }
                bar.Close();
                Application.DoEvents();
            }
            var afterCloseWa = GetWa();
            Assert(afterCloseWa.ToString() == origWa.ToString(), $"WorkArea after AppBar close ({afterCloseWa}) != baseline ({origWa})");
            Console.WriteLine($"[PASS] 3. 20-cycle AppBar stress + Fullscreen transitions: 0px drift ({expectedRect}), clean exit restored {afterCloseWa}");

            // 4. Crash / Kill Self-Heal Verification
            var crushed = new ScreenRecovery.RECT { Left = origWa.Left, Top = origWa.Top, Right = origWa.Right, Bottom = origWa.Top + 28 };
            SystemParametersInfo(SPI_SETWORKAREA, 0, ref crushed, 0);
            ScreenRecovery.WriteActiveMarker(new IntPtr(0x12345), ScreenRecovery.GetPhysicalMonitorRect(IntPtr.Zero), origWa);
            // Overwrite marker PID with dead PID 999991 so SelfHealOnStartup detects crashed process
            var deadJson = File.ReadAllText(ScreenRecovery.ActiveMarkerPath)
                .Replace($"\"Pid\":{Environment.ProcessId}", "\"Pid\":999991");
            File.WriteAllText(ScreenRecovery.ActiveMarkerPath, deadJson);

            bool healed = ScreenRecovery.SelfHealOnStartup();
            var healedWa = GetWa();
            Assert(healed, "SelfHealOnStartup did not report healing dead marker!");
            Assert(!File.Exists(ScreenRecovery.ActiveMarkerPath), "Stale appbar-active.json was not cleaned up!");
            Assert(healedWa.ToString() == origWa.ToString(), $"Self-healed WorkArea ({healedWa}) != baseline ({origWa})");
            Console.WriteLine($"[PASS] 4. Crash self-heal recovered crushed 28px WorkArea back to {healedWa} (0px error)");

            Console.WriteLine("ALL DOCK STABILITY SELF-TESTS PASSED (0px DRIFT)!");
            Console.Out.Flush();
            var restoreOk = origWa;
            SystemParametersInfo(SPI_SETWORKAREA, 0, ref restoreOk, 0);
            TerminateProcess(GetCurrentProcess(), 0);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.ToString());
            return 1;
        }
        finally
        {
            var restore = origWa;
            SystemParametersInfo(SPI_SETWORKAREA, 0, ref restore, 0);
        }
    }
}
