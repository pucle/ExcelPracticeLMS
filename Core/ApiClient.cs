using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace ExamEngine;

public sealed record BackendWakeStatus(
    bool IsAwake,
    int ElapsedSeconds,
    int Attempt,
    string Message,
    bool Failed = false,
    bool IsOffline = false);

public sealed record ApiResponse(
    bool Ok,
    int StatusCode,
    string Body,
    string? Error = null,
    string IdempotencyKey = "",
    bool QueuedOffline = false);

/// <summary>
/// ApiClient dùng chung duy nhất cho cả ứng dụng Desktop và Add-in Excel-DNA.
/// - EnsureBackendAwakeAsync(): ping GET /health (timeout 10s/lần, nghỉ 3s, tổng tối đa 120s).
/// - Chỉ coi là đã dậy khi JSON hợp lệ có {"status":"ok"} (không chỉ dựa vào HTTP 200).
/// - Nhiều request cùng lúc dùng chung một Task, không ping trùng.
/// - Tự kiểm tra lại khi rảnh trên 10 phút.
/// - Request sau khi dậy dùng timeout 30s. GET được phép thử lại 1 lần; POST KHÔNG tự gửi lại mù quáng và luôn gắn Idempotency-Key.
/// - Hỗ trợ lưu hàng đợi cục bộ khi offline và tự đồng bộ lại sau.
/// </summary>
public sealed class ApiClient : IDisposable
{
    public static ApiClient Shared { get; } = new();

    public TimeSpan PerAttemptTimeout { get; set; } = TimeSpan.FromSeconds(10);
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(3);
    public TimeSpan MaxWakeDuration { get; set; } = TimeSpan.FromSeconds(120);
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(30);
    public TimeSpan IdleRecheckThreshold { get; set; } = TimeSpan.FromMinutes(10);

    public bool OfflineMode { get; set; }
    public event Action<BackendWakeStatus>? WakeStatusChanged;

    private readonly HttpClient _http;
    private readonly object _wakeLock = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _lastAwakeUtc = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Task<bool>> _inFlightWake = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, int> _pingCounts = new(StringComparer.OrdinalIgnoreCase);

    private static string PendingQueuePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CertiLab", "pending-sync.jsonl");

    public ApiClient(HttpMessageHandler? handler = null)
    {
        _http = handler != null
            ? new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan }
            : new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
    }

    public int GetPingCount(string baseUrl)
        => _pingCounts.TryGetValue(NormalizeBase(baseUrl), out var n) ? n : 0;

    public bool IsLikelyAwake(string baseUrl)
    {
        var key = NormalizeBase(baseUrl);
        return _lastAwakeUtc.TryGetValue(key, out var t) && (DateTimeOffset.UtcNow - t) < IdleRecheckThreshold;
    }

    public static string NormalizeBase(string baseUrl) => (baseUrl ?? "").Trim().TrimEnd('/');

    public void MarkSuccessfulActivity(string baseUrl)
    {
        var key = NormalizeBase(baseUrl);
        if (key.Length > 0) _lastAwakeUtc[key] = DateTimeOffset.UtcNow;
    }

    /// <summary>Gọi ngầm ngay khi mở app (không chặn UI).</summary>
    public void WarmUpInBackground(string baseUrl)
    {
        if (OfflineMode || string.IsNullOrWhiteSpace(baseUrl)) return;
        _ = Task.Run(async () =>
        {
            try { await EnsureBackendAwakeAsync(baseUrl).ConfigureAwait(false); }
            catch { }
        });
    }

    /// <summary>
    /// Đảm bảo backend đã dậy. Gọi đồng thời nhiều nơi sẽ dùng chung đúng một Task.
    /// </summary>
    public Task<bool> EnsureBackendAwakeAsync(
        string baseUrl,
        IProgress<BackendWakeStatus>? progress = null,
        CancellationToken ct = default)
    {
        var key = NormalizeBase(baseUrl);
        if (string.IsNullOrEmpty(key) || OfflineMode)
        {
            var st = new BackendWakeStatus(false, 0, 0, "Đang dùng chế độ offline.", IsOffline: true);
            Emit(st, progress);
            return Task.FromResult(false);
        }

        if (IsLikelyAwake(key))
        {
            var st = new BackendWakeStatus(true, 0, 0, "Máy chủ đã sẵn sàng.");
            Emit(st, progress);
            return Task.FromResult(true);
        }

        lock (_wakeLock)
        {
            if (_inFlightWake.TryGetValue(key, out var existing) && !existing.IsCompleted)
                return existing;

            var task = WakeLoopAsync(key, progress, ct);
            _inFlightWake[key] = task;
            return task;
        }
    }

    private async Task<bool> WakeLoopAsync(string baseUrl, IProgress<BackendWakeStatus>? progress, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        int attempt = 0;
        try
        {
            while (sw.Elapsed < MaxWakeDuration && !ct.IsCancellationRequested)
            {
                attempt++;
                _pingCounts.AddOrUpdate(baseUrl, 1, (_, v) => v + 1);
                var elapsed = (int)Math.Floor(sw.Elapsed.TotalSeconds);
                Emit(new BackendWakeStatus(
                    false, elapsed, attempt,
                    $"Đang khởi động máy chủ, có thể mất khoảng 1 phút ({elapsed}s)"), progress);

                using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                attemptCts.CancelAfter(PerAttemptTimeout);
                try
                {
                    using var req = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/health");
                    req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                    using var resp = await _http.SendAsync(req, attemptCts.Token).ConfigureAwait(false);
                    var body = await resp.Content.ReadAsStringAsync(attemptCts.Token).ConfigureAwait(false);

                    // Chỉ coi là đã dậy khi nhận đúng JSON {"status":"ok"} (không chỉ dựa vào HTTP 200)
                    if (resp.IsSuccessStatusCode && IsValidHealthOkJson(body))
                    {
                        _lastAwakeUtc[baseUrl] = DateTimeOffset.UtcNow;
                        Emit(new BackendWakeStatus(true, (int)sw.Elapsed.TotalSeconds, attempt, "Máy chủ đã sẵn sàng."), progress);
                        return true;
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch
                {
                    // Timeout 10s / 502 / 503 / mất mạng tạm thời -> tiếp tục chờ thử lại
                }

                var remaining = MaxWakeDuration - sw.Elapsed;
                if (remaining <= TimeSpan.Zero) break;
                var delay = remaining < RetryDelay ? remaining : RetryDelay;
                try { await Task.Delay(delay, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }

            Emit(new BackendWakeStatus(
                false, (int)Math.Floor(sw.Elapsed.TotalSeconds), attempt,
                "Không thể kết nối máy chủ sau khi chờ. Bạn có thể bấm Thử lại hoặc Dùng offline.",
                Failed: true), progress);
            return false;
        }
        finally
        {
            lock (_wakeLock)
            {
                _inFlightWake.TryRemove(baseUrl, out _);
            }
        }
    }

    public static bool IsValidHealthOkJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return false;
            return doc.RootElement.TryGetProperty("status", out var s)
                && s.ValueKind == JsonValueKind.String
                && string.Equals(s.GetString(), "ok", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private void Emit(BackendWakeStatus st, IProgress<BackendWakeStatus>? progress)
    {
        try { progress?.Report(st); } catch { }
        try { WakeStatusChanged?.Invoke(st); } catch { }
    }

    /// <summary>GET có chờ backend dậy + timeout 30s + tự thử lại 1 lần khi lỗi tạm thời.</summary>
    public async Task<ApiResponse> GetAsync(
        string baseUrl,
        string pathAndQuery,
        string? bearerToken = null,
        IProgress<BackendWakeStatus>? progress = null,
        CancellationToken ct = default)
    {
        var key = NormalizeBase(baseUrl);
        if (!await EnsureBackendAwakeAsync(key, progress, ct).ConfigureAwait(false))
            return new ApiResponse(false, 0, "", "Máy chủ chưa sẵn sàng.");

        var url = key + (pathAndQuery.StartsWith('/') ? pathAndQuery : "/" + pathAndQuery);
        for (int attempt = 1; attempt <= 2; attempt++)
        {
            using var reqCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            reqCts.CancelAfter(RequestTimeout);
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                if (!string.IsNullOrWhiteSpace(bearerToken))
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
                using var resp = await _http.SendAsync(req, reqCts.Token).ConfigureAwait(false);
                var body = await resp.Content.ReadAsStringAsync(reqCts.Token).ConfigureAwait(false);
                if ((int)resp.StatusCode is 502 or 503 or 504 && attempt == 1)
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), ct).ConfigureAwait(false);
                    continue;
                }
                MarkSuccessfulActivity(key);
                return new ApiResponse(resp.IsSuccessStatusCode, (int)resp.StatusCode, body,
                    resp.IsSuccessStatusCode ? null : $"HTTP {(int)resp.StatusCode}");
            }
            catch (Exception ex) when (attempt == 1 && !ct.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), ct).ConfigureAwait(false);
                _ = ex;
            }
            catch (Exception ex)
            {
                return new ApiResponse(false, 0, "", ex.Message);
            }
        }
        return new ApiResponse(false, 0, "", "Không thể tải dữ liệu từ máy chủ.");
    }

    /// <summary>
    /// POST có chờ backend dậy + timeout 30s + Idempotency-Key.
    /// KHÔNG tự gửi lại mù quáng để tránh lưu trùng trên server.
    /// </summary>
    public async Task<ApiResponse> PostJsonAsync(
        string baseUrl,
        string pathAndQuery,
        object payload,
        string? bearerToken = null,
        string? idempotencyKey = null,
        bool queueOnFailure = false,
        IProgress<BackendWakeStatus>? progress = null,
        CancellationToken ct = default)
    {
        var key = NormalizeBase(baseUrl);
        var idemKey = string.IsNullOrWhiteSpace(idempotencyKey) ? Guid.NewGuid().ToString("N") : idempotencyKey!;
        var jsonBody = JsonSerializer.Serialize(payload);

        if (!await EnsureBackendAwakeAsync(key, progress, ct).ConfigureAwait(false))
        {
            if (queueOnFailure)
            {
                EnqueuePendingPost(key, pathAndQuery, jsonBody, idemKey);
                return new ApiResponse(false, 0, "", "Đã lưu bài cục bộ, sẽ tự đồng bộ khi có mạng.", idemKey, QueuedOffline: true);
            }
            return new ApiResponse(false, 0, "", "Máy chủ chưa sẵn sàng.", idemKey);
        }

        var url = key + (pathAndQuery.StartsWith('/') ? pathAndQuery : "/" + pathAndQuery);
        using var reqCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        reqCts.CancelAfter(RequestTimeout);
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(jsonBody, Encoding.UTF8, "application/json")
            };
            req.Headers.TryAddWithoutValidation("Idempotency-Key", idemKey);
            if (!string.IsNullOrWhiteSpace(bearerToken))
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);

            using var resp = await _http.SendAsync(req, reqCts.Token).ConfigureAwait(false);
            var body = await resp.Content.ReadAsStringAsync(reqCts.Token).ConfigureAwait(false);
            MarkSuccessfulActivity(key);
            if (!resp.IsSuccessStatusCode && queueOnFailure && (int)resp.StatusCode >= 500)
            {
                EnqueuePendingPost(key, pathAndQuery, jsonBody, idemKey);
                return new ApiResponse(false, (int)resp.StatusCode, body, "Lỗi máy chủ tạm thời — đã lưu cục bộ để tự đồng bộ sau.", idemKey, QueuedOffline: true);
            }
            return new ApiResponse(resp.IsSuccessStatusCode, (int)resp.StatusCode, body,
                resp.IsSuccessStatusCode ? null : $"HTTP {(int)resp.StatusCode}", idemKey);
        }
        catch (Exception ex)
        {
            if (queueOnFailure)
            {
                EnqueuePendingPost(key, pathAndQuery, jsonBody, idemKey);
                return new ApiResponse(false, 0, "", "Đã lưu bài cục bộ, sẽ tự đồng bộ khi có mạng.", idemKey, QueuedOffline: true);
            }
            return new ApiResponse(false, 0, "", ex.Message, idemKey);
        }
    }

    public static void EnqueuePendingPost(string baseUrl, string pathAndQuery, string jsonBody, string idempotencyKey)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PendingQueuePath)!);
            var line = JsonSerializer.Serialize(new
            {
                baseUrl,
                path = pathAndQuery,
                body = jsonBody,
                idempotencyKey,
                queuedAtUtc = DateTimeOffset.UtcNow.ToString("O")
            });
            File.AppendAllText(PendingQueuePath, line + Environment.NewLine, Encoding.UTF8);
        }
        catch { }
    }

    public async Task<int> FlushPendingPostsAsync(string? bearerToken = null, CancellationToken ct = default)
    {
        if (OfflineMode || !File.Exists(PendingQueuePath)) return 0;
        var lines = File.ReadAllLines(PendingQueuePath).Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        if (lines.Count == 0) return 0;

        var keep = new List<string>();
        int sent = 0;
        foreach (var line in lines)
        {
            try
            {
                using var doc = JsonDocument.Parse(line);
                var r = doc.RootElement;
                var baseUrl = r.GetProperty("baseUrl").GetString() ?? "";
                var path = r.GetProperty("path").GetString() ?? "";
                var body = r.GetProperty("body").GetString() ?? "{}";
                var idem = r.GetProperty("idempotencyKey").GetString() ?? Guid.NewGuid().ToString("N");
                var payloadObj = JsonSerializer.Deserialize<JsonElement>(body);
                var resp = await PostJsonAsync(baseUrl, path, payloadObj, bearerToken, idem, queueOnFailure: false, ct: ct).ConfigureAwait(false);
                if (resp.Ok) sent++;
                else keep.Add(line);
            }
            catch
            {
                keep.Add(line);
            }
        }
        try
        {
            if (keep.Count == 0) File.Delete(PendingQueuePath);
            else File.WriteAllLines(PendingQueuePath, keep, Encoding.UTF8);
        }
        catch { }
        return sent;
    }

    public void Dispose() => _http.Dispose();
}
