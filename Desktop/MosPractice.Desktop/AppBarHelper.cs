using System.Runtime.InteropServices;

namespace MosPractice.Desktop;

/// <summary>
/// Phase 2 Spike: Win32 Shell AppBar (SHAppBarMessage, ABE_BOTTOM) vs SetWindowPos helper.
/// Reserves the bottom strip of the target monitor's desktop working area so maximized Excel/Word/PowerPoint
/// automatically stops right above the exam bar without overlapping ribbon, formula bar, or sheet tabs.
/// </summary>
public sealed class AppBarHelper : IDisposable
{
    public const int ABM_NEW = 0x00000000;
    public const int ABM_REMOVE = 0x00000001;
    public const int ABM_QUERYPOS = 0x00000002;
    public const int ABM_SETPOS = 0x00000003;
    public const int ABE_BOTTOM = 3;
    public const int ABN_POSCHANGED = 0x00000001;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int left, top, right, bottom;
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

    [DllImport("shell32.dll", CallingConvention = CallingConvention.StdCall)]
    private static extern UIntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern int RegisterWindowMessage(string msg);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;

    private IntPtr _hwnd = IntPtr.Zero;
    public int CallbackMessageId { get; }
    public bool IsRegistered { get; private set; }
    public Rectangle LastReservedRect { get; private set; }

    public AppBarHelper()
    {
        CallbackMessageId = RegisterWindowMessage("MosPractice_AppBar_Callback");
    }

    /// <summary>
    /// Registers a Win32 AppBar docked to ABE_BOTTOM on the given screen.
    /// </summary>
    public bool RegisterBottom(Form form, Screen screen, int desiredHeightPx)
    {
        Unregister();
        _hwnd = form.Handle;
        var abd = new APPBARDATA
        {
            cbSize = Marshal.SizeOf<APPBARDATA>(),
            hWnd = _hwnd,
            uCallbackMessage = CallbackMessageId
        };
        if (SHAppBarMessage(ABM_NEW, ref abd) == UIntPtr.Zero)
        {
            // Fallback to SetWindowPos if shell rejects AppBar registration
            LastReservedRect = ApplySetWindowPosBottom(form, screen.WorkingArea, desiredHeightPx);
            return false;
        }

        IsRegistered = true;
        UpdateBottomPosition(form, screen, desiredHeightPx);
        return true;
    }

    public Rectangle UpdateBottomPosition(Form form, Screen screen, int desiredHeightPx)
    {
        if (!IsRegistered || _hwnd == IntPtr.Zero)
            return ApplySetWindowPosBottom(form, screen.WorkingArea, desiredHeightPx);

        var wa = screen.WorkingArea;
        int maxH = Math.Max(140, (int)(screen.Bounds.Height * 0.35));
        int h = Math.Clamp(desiredHeightPx, 36, maxH);

        var abd = new APPBARDATA
        {
            cbSize = Marshal.SizeOf<APPBARDATA>(),
            hWnd = _hwnd,
            uEdge = ABE_BOTTOM,
            rc = new RECT
            {
                left = screen.Bounds.Left,
                right = screen.Bounds.Right,
                bottom = wa.Bottom,
                top = wa.Bottom - h
            }
        };

        SHAppBarMessage(ABM_QUERYPOS, ref abd);
        abd.rc.top = abd.rc.bottom - h;
        SHAppBarMessage(ABM_SETPOS, ref abd);

        var rect = Rectangle.FromLTRB(abd.rc.left, abd.rc.top, abd.rc.right, abd.rc.bottom);
        if (rect.Width < 200 || rect.Height < 32)
            rect = new Rectangle(wa.Left, wa.Bottom - h, wa.Width, h);

        LastReservedRect = rect;
        form.Bounds = rect;
        SetWindowPos(_hwnd, HWND_TOPMOST, rect.Left, rect.Top, rect.Width, rect.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        return rect;
    }

    public void Unregister()
    {
        if (!IsRegistered || _hwnd == IntPtr.Zero) return;
        try
        {
            var abd = new APPBARDATA
            {
                cbSize = Marshal.SizeOf<APPBARDATA>(),
                hWnd = _hwnd
            };
            SHAppBarMessage(ABM_REMOVE, ref abd);
        }
        catch { }
        finally
        {
            IsRegistered = false;
            _hwnd = IntPtr.Zero;
        }
    }

    /// <summary>
    /// Alternative docking mode (SetWindowPos only, without reserving Windows desktop work area).
    /// </summary>
    public static Rectangle ApplySetWindowPosBottom(Form form, Rectangle bounds, int desiredHeightPx)
    {
        int h = Math.Clamp(desiredHeightPx, 36, Math.Max(140, (int)(bounds.Height * 0.35)));
        var rect = new Rectangle(bounds.Left, bounds.Bottom - h, bounds.Width, h);
        form.Bounds = rect;
        SetWindowPos(form.Handle, HWND_TOPMOST, rect.Left, rect.Top, rect.Width, rect.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        return rect;
    }

    public void Dispose() => Unregister();
}
