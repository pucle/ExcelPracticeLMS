using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace MosPractice.Desktop;

/// <summary>
/// Ensures only ONE MosPractice.Desktop instance runs per Windows user session (preventing two AppBars
/// from fighting over WorkArea). Forwards deep-link URIs / .mospractice paths from secondary launches
/// to the active instance via Named Pipe, and publishes Local\MosPractice_BottomBar_Active so Excel-DNA
/// AddIn knows not to open a duplicate bottom pane.
/// </summary>
public sealed class SingleInstanceCoordinator : IDisposable
{
    public const string SingleInstanceMutexName = @"Local\MosPractice_Desktop_SingleInstance";
    public const string BottomBarActiveMutexName = @"Local\MosPractice_BottomBar_Active";
    public const string PipeName = "MosPractice_Desktop_IPC_v2";

    private Mutex? _instanceMutex;
    private Mutex? _activeBarMutex;
    private CancellationTokenSource? _cts;
    public bool IsPrimaryInstance { get; private set; }

    public bool TryAcquirePrimary()
    {
        _instanceMutex = new Mutex(true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            try
            {
                // Handle abandoned mutex if previous instance crashed
                if (_instanceMutex.WaitOne(0))
                    createdNew = true;
            }
            catch (AbandonedMutexException)
            {
                createdNew = true;
            }
        }
        IsPrimaryInstance = createdNew;
        if (IsPrimaryInstance)
        {
            try { _activeBarMutex = new Mutex(true, BottomBarActiveMutexName, out _); } catch { }
        }
        return IsPrimaryInstance;
    }

    public static bool TryForwardArgsToRunningInstance(string[] args)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(1200);
            var payload = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(args));
            client.Write(payload, 0, payload.Length);
            client.Flush();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void StartListening(Action<string[]> onForwardedArgs)
    {
        if (!IsPrimaryInstance) return;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync(token);
                    using var ms = new MemoryStream();
                    await server.CopyToAsync(ms, token);
                    var raw = Encoding.UTF8.GetString(ms.ToArray());
                    if (!string.IsNullOrWhiteSpace(raw))
                    {
                        var forwarded = JsonSerializer.Deserialize<string[]>(raw);
                        if (forwarded != null) onForwardedArgs(forwarded);
                    }
                }
                catch (OperationCanceledException) { break; }
                catch { await Task.Delay(200, token); }
            }
        }, token);
    }

    public void Dispose()
    {
        try { _cts?.Cancel(); } catch { }
        try { if (IsPrimaryInstance) _instanceMutex?.ReleaseMutex(); } catch { }
        try { _instanceMutex?.Dispose(); } catch { }
        try { if (IsPrimaryInstance) _activeBarMutex?.ReleaseMutex(); } catch { }
        try { _activeBarMutex?.Dispose(); } catch { }
    }
}
