using System.Security.Cryptography;
using System.Text;

namespace ExamEngine;

/// <summary>
/// Shared live-grading utilities used by both MosPractice.Desktop and AddIn (Excel-DNA):
/// - SHA-256 snapshot hash cache (skips redundant grading when document content has not changed)
/// - Grading latency telemetry (median & p95 per subject, persisted to %LOCALAPPDATA%\MosPractice\logs\grading-perf.log)
/// - Friendly Vietnamese COM/Office error mapper (Edit Mode 0x800AC472, Busy 0x80010001/0x8001010A, file lock)
/// </summary>
public sealed class SnapshotHashCache
{
    private readonly Dictionary<string, (string Hash, TaskResult Result)> _taskCache = new();
    private readonly Dictionary<string, (string Hash, ProjectResult Result)> _projCache = new();

    public static string ComputeFileSha256(string filePath)
    {
        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
    }

    public bool TryGetTask(string key, string hash, out TaskResult result)
    {
        if (_taskCache.TryGetValue(key, out var entry) && entry.Hash == hash)
        {
            result = entry.Result;
            return true;
        }
        result = null!;
        return false;
    }

    public void SetTask(string key, string hash, TaskResult result) => _taskCache[key] = (hash, result);

    public bool TryGetProject(string key, string hash, out ProjectResult result)
    {
        if (_projCache.TryGetValue(key, out var entry) && entry.Hash == hash)
        {
            result = entry.Result;
            return true;
        }
        result = null!;
        return false;
    }

    public void SetProject(string key, string hash, ProjectResult result) => _projCache[key] = (hash, result);
    public void Clear() { _taskCache.Clear(); _projCache.Clear(); }
}

public static class GradingTelemetry
{
    private static readonly object Sync = new();
    private static readonly Dictionary<string, List<double>> LatenciesMs = new(StringComparer.OrdinalIgnoreCase);

    public static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MosPractice", "logs", "grading-perf.log");

    public static void Record(string appKind, string scope, double elapsedMs, bool cacheHit, string note = "")
    {
        try
        {
            lock (Sync)
            {
                if (!LatenciesMs.TryGetValue(appKind, out var list))
                    LatenciesMs[appKind] = list = new List<double>();
                list.Add(elapsedMs);
            }
            var dir = Path.GetDirectoryName(LogPath)!;
            Directory.CreateDirectory(dir);
            var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] app={appKind,-10} scope={scope,-8} ms={elapsedMs,6:0.0} cacheHit={cacheHit,-5} {note}{Environment.NewLine}";
            File.AppendAllText(LogPath, line, Encoding.UTF8);
        }
        catch { }
    }

    public static (int Count, double MedianMs, double P95Ms) GetStats(string appKind)
    {
        lock (Sync)
        {
            if (!LatenciesMs.TryGetValue(appKind, out var list) || list.Count == 0)
                return (0, 0, 0);
            var sorted = list.OrderBy(x => x).ToArray();
            double med = sorted[sorted.Length / 2];
            double p95 = sorted[Math.Min(sorted.Length - 1, (int)Math.Ceiling(sorted.Length * 0.95) - 1)];
            return (sorted.Length, med, p95);
        }
    }
}

public static class FriendlyComErrorMapper
{
    public static string ToVietnamese(Exception ex, string appKind = "office")
    {
        var hresult = ex.HResult;
        var msg = ex.Message ?? "";
        var inner = ex.InnerException;
        if (inner != null && (hresult == 0 || hresult == unchecked((int)0x80131509)))
        {
            hresult = inner.HResult;
            msg = inner.Message ?? msg;
        }

        // VBA_E_IGNORE / Excel Edit Mode or modal dialog open
        if (hresult == unchecked((int)0x800AC472) || msg.Contains("800AC472", StringComparison.OrdinalIgnoreCase))
            return "Bạn đang gõ dở trong ô hoặc đang mở hộp thoại trên Office. Hãy nhấn Enter hoặc Esc rồi bấm Chấm lại.";

        // RPC_E_CALL_REJECTED / RPC_E_SERVERCALL_RETRYLATER
        if (hresult == unchecked((int)0x80010001) || hresult == unchecked((int)0x8001010A) ||
            msg.Contains("80010001", StringComparison.OrdinalIgnoreCase) || msg.Contains("8001010A", StringComparison.OrdinalIgnoreCase))
            return "Ứng dụng Office đang bận (đang mở hộp thoại hoặc đang xử lý lệnh). Hãy đóng hộp thoại trên Office rồi thử chấm lại.";

        // File locked / sharing violation
        if (ex is IOException || hresult == unchecked((int)0x80070020))
            return "Tệp bài làm đang bị khóa tạm thời (Antivirus hoặc Office đang ghi). Vui lòng đợi 1 giây rồi bấm Chấm lại.";

        if (msg.Contains("Protected View", StringComparison.OrdinalIgnoreCase))
            return "Tài liệu đang mở ở chế độ Protected View. Hãy bấm 'Enable Editing' trên thanh vàng của Office rồi chấm lại.";

        return $"Chưa thể chấm lúc này ({appKind.ToUpperInvariant()}): {msg}";
    }
}
