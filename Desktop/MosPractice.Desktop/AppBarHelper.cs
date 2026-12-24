using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MosPractice.Desktop;

/// <summary>
/// Hardened Win32 AppBar & Float Positioning Engine:
/// - Computes AppBar rectangle STRICTLY from physical monitor bounds (rcMonitor) + taskbar query,
///   NEVER from current SPI_GETWORKAREA / Screen.WorkingArea (eliminating upward feedback drift).
/// - Single ABM_NEW registration, re-entrancy guard, self-echo suppression, strict idempotency
///   (zero ABM_SETPOS / MoveWindow calls when target rectangle has not changed).
/// - Over-reservation guard: refuses AppBar if remaining vertical work area < 600px or < 70% monitor height.
/// - Built-in Loop Breaker (> 6 updates in 2s or unexpected vertical jump -> ABM_REMOVE + restore WorkArea + fallback to float).
/// - Spawns out-of-process Watchdog + appbar-active.json marker for instant recovery on hard kill.
/// </summary>
public sealed class AppBarHelper : IDisposable
{
    public const int ABM_NEW = 0x00000000;
    public const int ABM_REMOVE = 0x00000001;
    public const int ABM_QUERYPOS = 0x00000002;
    public const int ABM_SETPOS = 0x00000003;
    public const int ABE_BOTTOM = 3;
    public const int ABN_POSCHANGED = 0x00000001;
    public const int ABN_FULLSCREENAPP = 0x00000002;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int left, top, right, bottom;
        public int Width => right - left;
        public int Height => bottom - top;
        public Rectangle ToRectangle() => Rectangle.FromLTRB(left, top, right, bottom);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct APPBARDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public int uCallbackMessage;
        public int uEdge;
        public RECT rc;
        public IntPtr lParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WINDOWPOS
    {
        public IntPtr hwnd;
        public IntPtr hwndInsertAfter;
        public int x, y, cx, cy;
        public uint flags;
    }

    [DllImport("shell32.dll", CallingConvention = CallingConvention.StdCall)]
    private static extern UIntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern int RegisterWindowMessage(string msg);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool MoveWindow(IntPtr hWnd, int X, int Y, int nWidth, int nHeight, bool bRepaint);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, ref RECT pvParam, uint fWinIni);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private static readonly IntPtr HWND_NOTOPMOST = new(-2);
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOSIZE = 0x0001;

    /// <summary>
    /// Optional Win32 Shell_TrayWnd emulator for isolated desktops / CI where explorer.exe Shell_TrayWnd == 0.
    /// </summary>
    public static bool EmulateShellTray { get; set; }

    private static ScreenRecovery.RECT _emulatedCleanWa = new() { Left = 0, Top = 0, Right = 1920, Bottom = 1020 };

    private static UIntPtr CallAppBar(uint dwMessage, ref APPBARDATA pData)
    {
        if (!EmulateShellTray)
            return SHAppBarMessage(dwMessage, ref pData);

        const uint SPI_SETWORKAREA = 0x002F;
        if (dwMessage == ABM_NEW)
        {
            var mon = ScreenRecovery.GetPhysicalMonitorRect(pData.hWnd);
            _emulatedCleanWa = ScreenRecovery.ComputeCleanWorkAreaForMonitor(mon);
            return new UIntPtr(1);
        }
        if (dwMessage == ABM_QUERYPOS)
        {
            if (pData.rc.left < _emulatedCleanWa.Left) pData.rc.left = _emulatedCleanWa.Left;
            if (pData.rc.right > _emulatedCleanWa.Right) pData.rc.right = _emulatedCleanWa.Right;
            if (pData.rc.bottom > _emulatedCleanWa.Bottom) pData.rc.bottom = _emulatedCleanWa.Bottom;
            if (pData.rc.top < _emulatedCleanWa.Top) pData.rc.top = _emulatedCleanWa.Top;
            return new UIntPtr(1);
        }
        if (dwMessage == ABM_SETPOS)
        {
            if (pData.rc.bottom > _emulatedCleanWa.Bottom) pData.rc.bottom = _emulatedCleanWa.Bottom;
            var newWa = new RECT
            {
                left = _emulatedCleanWa.Left,
                top = _emulatedCleanWa.Top,
                right = _emulatedCleanWa.Right,
                bottom = Math.Max(_emulatedCleanWa.Top + 100, pData.rc.top)
            };
            SystemParametersInfo(SPI_SETWORKAREA, 0, ref newWa, 0);
            if (pData.uCallbackMessage != 0 && pData.hWnd != IntPtr.Zero)
                PostMessage(pData.hWnd, (uint)pData.uCallbackMessage, new IntPtr(ABN_POSCHANGED), IntPtr.Zero);
            return new UIntPtr(1);
        }
        if (dwMessage == ABM_REMOVE)
        {
            var restoreWa = new RECT
            {
                left = _emulatedCleanWa.Left,
                top = _emulatedCleanWa.Top,
                right = _emulatedCleanWa.Right,
                bottom = _emulatedCleanWa.Bottom
            };
            SystemParametersInfo(SPI_SETWORKAREA, 0, ref restoreWa, 0);
            return new UIntPtr(1);
        }
        return UIntPtr.Zero;
    }

    private IntPtr _hwnd = IntPtr.Zero;
    private bool _inApply;
    private long _selfEchoIgnoreUntilTick;
    private ScreenRecovery.RECT _preRegisterCleanWorkArea;
    private ScreenRecovery.RECT _registeredMonitor;
    private Process? _watchdogProc;
    private readonly Queue<long> _applyTimestampsMs = new();

    public int CallbackMessageId { get; }
    public bool IsRegistered { get; private set; }
    public bool IsLoopBroken { get; private set; }
    public bool IsFullscreenSuppressed { get; private set; }
    public int TotalSetPosCount { get; private set; }
    public Rectangle LastReservedRect { get; private set; }

    public event Action<string>? FallbackToFloatRequested;

    public AppBarHelper()
    {
        CallbackMessageId = RegisterWindowMessage("MosPractice_AppBar_Callback");
    }

    /// <summary>
    /// Computes the target bar rectangle strictly from physical rcMonitor + clean taskbar edge (NEVER from SPI_GETWORKAREA).
    /// </summary>
    public static (Rectangle BarRect, ScreenRecovery.RECT MonitorRect, ScreenRecovery.RECT CleanWorkArea, bool CanReserveWorkArea, string? RejectReason)
        ComputeTargetBottomRect(IntPtr targetHwnd, int desiredHeightPx, bool isCollapsed)
    {
        var rcMon = ScreenRecovery.GetPhysicalMonitorRect(targetHwnd);
        var cleanWa = ScreenRecovery.ComputeCleanWorkAreaForMonitor(rcMon);

        int maxAllowedH = Math.Min(300, (int)Math.Round(rcMon.Height * 0.30));
        int minAllowedH = isCollapsed ? 34 : 120;
        int h = Math.Clamp(desiredHeightPx, minAllowedH, Math.Max(minAllowedH, maxAllowedH));

        var barRect = new Rectangle(cleanWa.Left, cleanWa.Bottom - h, cleanWa.Width, h);

        int remainingHeight = cleanWa.Height - h;
        double remainingRatio = rcMon.Height > 0 ? (double)remainingHeight / rcMon.Height : 0;
        bool canReserve = remainingHeight >= 600 || (rcMon.Height < 860 && remainingRatio >= 0.70) || isCollapsed;
        string? reason = canReserve
            ? null
            : $"Màn hình còn lại {remainingHeight}px (< 600px / 70%) nếu ghim cứng — đã chuyển sang chế độ Thanh nổi an toàn.";

        return (barRect, rcMon, cleanWa, canReserve, reason);
    }

    public bool ShouldIgnoreSelfPosChanged()
    {
        if (_inApply) return true;
        if (Environment.TickCount64 <= _selfEchoIgnoreUntilTick)
        {
            // Only ignore if the monitor geometry itself didn't change
            var curMon = ScreenRecovery.GetPhysicalMonitorRect(_hwnd);
            if (curMon.Left == _registeredMonitor.Left && curMon.Top == _registeredMonitor.Top &&
                curMon.Right == _registeredMonitor.Right && curMon.Bottom == _registeredMonitor.Bottom)
            {
                DockDiagLogger.Log("ABN_IGNORED_SELF_ECHO", $"lastRect={LastReservedRect}", _hwnd, "guard");
                return true;
            }
        }
        return false;
    }

    public Rectangle ApplyAppBarBottom(Form form, int desiredHeightPx, bool isCollapsed, string triggerSource)
    {
        if (_inApply) return LastReservedRect;
        if (IsLoopBroken)
            return ApplyFloatBottom(form, desiredHeightPx, isCollapsed);

        _inApply = true;
        try
        {
            _hwnd = form.Handle;
            var (candidate, rcMon, cleanWa, canReserve, rejectReason) = ComputeTargetBottomRect(_hwnd, desiredHeightPx, isCollapsed);

            if (!canReserve)
            {
                DockDiagLogger.Log("APPBAR_OVER_RESERVE_GUARD", rejectReason ?? "screen too small", _hwnd, triggerSource);
                Unregister();
                FallbackToFloatRequested?.Invoke(rejectReason ?? "Chuyển sang chế độ Thanh nổi an toàn.");
                return ApplyFloatBottom(form, desiredHeightPx, isCollapsed);
            }

            // Register ABM_NEW AT MOST ONCE
            if (!IsRegistered)
            {
                _preRegisterCleanWorkArea = cleanWa;
                _registeredMonitor = rcMon;
                var newAbd = new APPBARDATA
                {
                    cbSize = Marshal.SizeOf<APPBARDATA>(),
                    hWnd = _hwnd,
                    uCallbackMessage = CallbackMessageId
                };
                if (CallAppBar(ABM_NEW, ref newAbd) == UIntPtr.Zero)
                {
                    DockDiagLogger.Log("ABM_NEW_REJECTED", $"monitor={rcMon} -> float fallback", _hwnd, "shell");
                    return ApplyFloatBottom(form, desiredHeightPx, isCollapsed);
                }
                IsRegistered = true;
                ScreenRecovery.WriteActiveMarker(_hwnd, rcMon, cleanWa);
                if (!DockStabilitySelfTest.IsRunning)
                    _watchdogProc = ScreenRecovery.SpawnWatchdog(_hwnd, cleanWa);
                DockDiagLogger.Log("ABM_NEW_OK", $"monitor={rcMon} cleanWa={cleanWa}", _hwnd, triggerSource);
            }

            // STRICT IDEMPOTENCY: if already registered at this exact rectangle and window matches, DO NOTHING!
            if (GetWindowRect(_hwnd, out var curWin) &&
                LastReservedRect == candidate &&
                curWin.left == candidate.Left && curWin.top == candidate.Top &&
                curWin.right == candidate.Right && curWin.bottom == candidate.Bottom)
            {
                DockDiagLogger.Log("APPBAR_IDEMPOTENT_NOOP", $"rect={candidate} trigger={triggerSource}", _hwnd, "guard");
                return LastReservedRect;
            }

            // LOOP BREAKER CHECK 1: unexpected vertical drift without user/display action
            bool isUserOrDisplayTrigger = triggerSource is "init" or "user_resize" or "user_collapse" or "display_change" or "dpi_change" or "mode_switch";
            if (!isUserOrDisplayTrigger && LastReservedRect.Width > 0 && Math.Abs(candidate.Top - LastReservedRect.Top) > 4)
            {
                TripLoopBreaker($"Phát hiện dịch chuyển bất thường ({LastReservedRect.Top} -> {candidate.Top}) từ nguồn {triggerSource}");
                return ApplyFloatBottom(form, desiredHeightPx, isCollapsed);
            }

            // LOOP BREAKER CHECK 2: > 6 ABM_SETPOS calls within 2000 ms
            long nowMs = Environment.TickCount64;
            _applyTimestampsMs.Enqueue(nowMs);
            while (_applyTimestampsMs.Count > 0 && nowMs - _applyTimestampsMs.Peek() > 2000)
                _applyTimestampsMs.Dequeue();
            if (_applyTimestampsMs.Count > 6)
            {
                TripLoopBreaker($"Vượt ngưỡng > 6 lần đặt vị trí trong 2 giây ({_applyTimestampsMs.Count} lần, trigger={triggerSource})");
                return ApplyFloatBottom(form, desiredHeightPx, isCollapsed);
            }

            // Compute AppBar position STRICTLY from rcMonitor (cleanWa reflects rcMonitor minus taskbar ONLY)
            int h = candidate.Height;
            var abd = new APPBARDATA
            {
                cbSize = Marshal.SizeOf<APPBARDATA>(),
                hWnd = _hwnd,
                uCallbackMessage = CallbackMessageId,
                uEdge = ABE_BOTTOM,
                rc = new RECT
                {
                    left = rcMon.Left,
                    right = rcMon.Right,
                    bottom = rcMon.Bottom,
                    top = rcMon.Bottom - h
                }
            };

            DockDiagLogger.Log("ABM_QUERYPOS_IN", $"in=[{abd.rc.left},{abd.rc.top}..{abd.rc.right},{abd.rc.bottom}] mon={rcMon} h={h} src={triggerSource}", _hwnd, triggerSource);
            CallAppBar(ABM_QUERYPOS, ref abd);
            // Anchor strictly from accepted bottom edge (which already accounts for bottom taskbar if present)
            abd.rc.top = abd.rc.bottom - h;
            DockDiagLogger.Log("ABM_QUERYPOS_OUT", $"out=[{abd.rc.left},{abd.rc.top}..{abd.rc.right},{abd.rc.bottom}]", _hwnd, "shell");

            // Hard geometric invariant: bar top MUST ALWAYS stay in lower 35% of monitor!
            int minSafeTop = rcMon.Top + (int)(rcMon.Height * 0.65);
            if (abd.rc.top < minSafeTop || abd.rc.Width < 300)
            {
                TripLoopBreaker($"Tọa độ trả về vi phạm vùng đáy an toàn (top={abd.rc.top} < minSafeTop={minSafeTop})");
                return ApplyFloatBottom(form, desiredHeightPx, isCollapsed);
            }

            _selfEchoIgnoreUntilTick = Environment.TickCount64 + 350;
            DockDiagLogger.Log("ABM_SETPOS_IN", $"in=[{abd.rc.left},{abd.rc.top}..{abd.rc.right},{abd.rc.bottom}]", _hwnd, triggerSource);
            CallAppBar(ABM_SETPOS, ref abd);
            TotalSetPosCount++;
            abd.rc.top = abd.rc.bottom - h;

            var accepted = Rectangle.FromLTRB(abd.rc.left, abd.rc.top, abd.rc.right, abd.rc.bottom);
            LastReservedRect = accepted;
            _registeredMonitor = rcMon;

            MoveWindow(_hwnd, accepted.Left, accepted.Top, accepted.Width, accepted.Height, true);
            if (!IsFullscreenSuppressed)
                SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);

            DockDiagLogger.Log("MOVEWINDOW_APPLIED", $"accepted={accepted} totalSetPos={TotalSetPosCount}", _hwnd, triggerSource);
            return accepted;
        }
        finally
        {
            _inApply = false;
        }
    }

    private void TripLoopBreaker(string reason)
    {
        IsLoopBroken = true;
        DockDiagLogger.Log("LOOP_BREAKER_TRIPPED", reason, _hwnd, "breaker");
        var hwndCopy = _hwnd;
        var origCopy = _preRegisterCleanWorkArea;
        Unregister();
        if (origCopy.Width > 0)
            ScreenRecovery.RestoreAllMonitorsWorkArea(origCopy, hwndCopy);
        else
            ScreenRecovery.RestoreAllMonitorsWorkArea(null, hwndCopy);
        FallbackToFloatRequested?.Invoke($"Bộ ngắt vòng lặp đã kích hoạt ({reason}). Đã khôi phục màn hình và chuyển sang Thanh nổi an toàn.");
    }

    public void HandleFullscreenApp(Form form, bool enteringFullscreen)
    {
        IsFullscreenSuppressed = enteringFullscreen;
        DockDiagLogger.Log("ABN_FULLSCREENAPP", $"entering={enteringFullscreen}", form.Handle, "shell");
        if (enteringFullscreen)
        {
            SetWindowPos(form.Handle, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            form.Visible = false;
        }
        else
        {
            form.Visible = true;
            SetWindowPos(form.Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }
    }

    public void LockWindowPosIfDocked(ref Message m)
    {
        if (_inApply || LastReservedRect.Width <= 0 || m.LParam == IntPtr.Zero) return;
        var wp = Marshal.PtrToStructure<WINDOWPOS>(m.LParam);
        if (wp.x != LastReservedRect.Left || wp.y != LastReservedRect.Top ||
            wp.cx != LastReservedRect.Width || wp.cy != LastReservedRect.Height)
        {
            wp.x = LastReservedRect.Left;
            wp.y = LastReservedRect.Top;
            wp.cx = LastReservedRect.Width;
            wp.cy = LastReservedRect.Height;
            Marshal.StructureToPtr(wp, m.LParam, false);
        }
    }

    /// <summary>
    /// Safe Default Float Mode: borderless topmost bar at the bottom of the monitor above the taskbar,
    /// ZERO SHAppBarMessage calls and ZERO changes to Windows SPI_SETWORKAREA.
    /// </summary>
    public Rectangle ApplyFloatBottom(Form form, int desiredHeightPx, bool isCollapsed)
    {
        var (rect, _, cleanWa, _, _) = ComputeTargetBottomRect(form.Handle, desiredHeightPx, isCollapsed);
        LastReservedRect = ApplySetWindowPosBottom(form, cleanWa.ToRectangle(), rect.Height);
        return LastReservedRect;
    }

    public static Rectangle ApplySetWindowPosBottom(Form form, Rectangle bounds, int desiredHeightPx)
    {
        int h = Math.Clamp(desiredHeightPx, 34, Math.Max(140, Math.Min(300, (int)(bounds.Height > 320 ? bounds.Height * 0.30 : desiredHeightPx))));
        var rect = new Rectangle(bounds.Left, bounds.Bottom - h, bounds.Width, h);
        MoveWindow(form.Handle, rect.Left, rect.Top, rect.Width, rect.Height, true);
        SetWindowPos(form.Handle, HWND_TOPMOST, rect.Left, rect.Top, rect.Width, rect.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        DockDiagLogger.Log("FLOAT_SETWINDOWPOS", $"rect={rect}", form.Handle, "float");
        return rect;
    }

    public void Unregister()
    {
        var wasRegistered = IsRegistered;
        var hwnd = _hwnd;
        var preWa = _preRegisterCleanWorkArea;
        IsRegistered = false;
        _hwnd = IntPtr.Zero;
        _applyTimestampsMs.Clear();

        if (wasRegistered && hwnd != IntPtr.Zero)
        {
            try
            {
                var abd = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = hwnd };
                CallAppBar(ABM_REMOVE, ref abd);
                DockDiagLogger.Log("ABM_REMOVE_OK", $"restoring preWa={preWa}", hwnd, "self");
            }
            catch { }
            if (preWa.Width > 0)
                ScreenRecovery.RestoreAllMonitorsWorkArea(preWa, IntPtr.Zero);
        }
        ScreenRecovery.ClearActiveMarker();
        if (_watchdogProc != null)
        {
            try { if (!_watchdogProc.HasExited) _watchdogProc.Kill(); } catch { }
            try { _watchdogProc.Dispose(); } catch { }
            _watchdogProc = null;
        }
    }

    public void Dispose() => Unregister();
}
