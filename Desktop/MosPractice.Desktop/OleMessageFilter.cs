using System.Runtime.InteropServices;

namespace MosPractice.Desktop;

/// <summary>
/// Win32 STA COM IOleMessageFilter: automatically retries transient RPC_E_SERVERCALL_RETRYLATER /
/// RPC_E_CALL_REJECTED responses from busy Office applications without freezing the UI thread.
/// </summary>
public sealed class OleMessageFilter : IOleMessageFilter, IDisposable
{
    private IOleMessageFilter? _oldFilter;

    public static OleMessageFilter Register()
    {
        var f = new OleMessageFilter();
        try { CoRegisterMessageFilter(f, out f._oldFilter); } catch { }
        return f;
    }

    public void Dispose()
    {
        try { CoRegisterMessageFilter(_oldFilter, out _); } catch { }
        _oldFilter = null;
    }

    int IOleMessageFilter.HandleInComingCall(int dwCallType, IntPtr hTaskCaller, int dwTickCount, IntPtr lpInterfaceInfo) => 0;

    int IOleMessageFilter.RetryRejectedCall(IntPtr hTaskCallee, int dwTickCount, int dwRejectType)
    {
        // SERVERCALL_RETRYLATER = 2: retry after 120ms up to 2000ms total
        if (dwRejectType == 2 && dwTickCount < 2000)
            return 120;
        return -1; // cancel and let FriendlyComErrorMapper show Vietnamese guidance
    }

    int IOleMessageFilter.MessagePending(IntPtr hTaskCallee, int dwTickCount, int dwPendingType) => 2; // PENDINGMSG_WAITDEFPROCESS

    [DllImport("ole32.dll")]
    private static extern int CoRegisterMessageFilter(IOleMessageFilter? newFilter, out IOleMessageFilter? oldFilter);
}

[ComImport, Guid("00000016-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IOleMessageFilter
{
    [PreserveSig] int HandleInComingCall(int dwCallType, IntPtr hTaskCaller, int dwTickCount, IntPtr lpInterfaceInfo);
    [PreserveSig] int RetryRejectedCall(IntPtr hTaskCallee, int dwTickCount, int dwRejectType);
    [PreserveSig] int MessagePending(IntPtr hTaskCallee, int dwTickCount, int dwPendingType);
}
