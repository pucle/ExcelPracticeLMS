using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace ExamEngine;

public sealed class LiveAvatar
{
    public string Character { get; set; } = "owl";
    public string Color { get; set; } = "#46178f";
    public string Accessory { get; set; } = "none";
    public string Expression { get; set; } = "happy";
}

public sealed class LivePlayer
{
    public string Id { get; set; } = "";
    public string Nickname { get; set; } = "";
    public LiveAvatar Avatar { get; set; } = new();
    public string StudentName { get; set; } = "";
    public string StudentCode { get; set; } = "";
    public string TeamId { get; set; } = "";
    public int Score { get; set; }
    public int Streak { get; set; }
    public int MaxStreak { get; set; }
    public int CorrectCount { get; set; }
    public long TotalTimeMs { get; set; }
    public bool Eliminated { get; set; }
    public int Position { get; set; }
    public int Rank { get; set; }
}

public sealed class LiveQuestionPayload
{
    public string Prompt { get; set; } = "";
    public string PromptEn { get; set; } = "";
    public List<string> Options { get; set; } = new();
    public List<string> Items { get; set; } = new();
    public string Sheet { get; set; } = "";
    public string TaskId { get; set; } = "";
}

public sealed class LiveQuestion
{
    public int Index { get; set; }
    public int Total { get; set; }
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string QType { get; set; } = "mcq_single";
    public string TopicTag { get; set; } = "";
    public string Difficulty { get; set; } = "medium";
    public int Points { get; set; } = 1000;
    public int TimeLimitSec { get; set; } = 25;
    public LiveQuestionPayload Payload { get; set; } = new();
}

public sealed class CriteriaCheckDetail
{
    public string Type { get; set; } = "";
    public string Property { get; set; } = "";
    public bool Passed { get; set; }
    public string Message { get; set; } = "";
    public double Earned { get; set; }
    public double Max { get; set; }
}

public sealed class LiveAnswerResult
{
    public bool Ok { get; set; }
    public bool Locked { get; set; }
    public bool IsCorrect { get; set; }
    public int CriteriaPassed { get; set; }
    public int CriteriaTotal { get; set; } = 1;
    public List<CriteriaCheckDetail> CriteriaDetails { get; set; } = new();
    public int PointsAwarded { get; set; }
    public int BaseEarned { get; set; }
    public int StreakBonus { get; set; }
    public int Streak { get; set; }
    public int TotalScore { get; set; }
    public int Rank { get; set; }
    public int PrevRank { get; set; }
    public bool Overtook { get; set; }
    public long ResponseMs { get; set; }
    public LiveQuestion? NextQuestion { get; set; }
    public bool PlayerFinished { get; set; }
}

public sealed class LiveFastestPlayer
{
    public string Id { get; set; } = "";
    public string Nickname { get; set; } = "";
    public long ResponseMs { get; set; }
}

public sealed class LiveReveal
{
    public string QType { get; set; } = "";
    public string Explanation { get; set; } = "";
    public string ExpectedFormula { get; set; } = "";
    public List<string>? CriteriaLabels { get; set; }
    public int CorrectRate { get; set; }
    public LiveFastestPlayer? FastestPlayer { get; set; }
    public List<int>? CorrectIndices { get; set; }
    public List<string>? AcceptedAnswers { get; set; }
    public List<string>? CorrectOrder { get; set; }
}

public sealed class LiveRoomSettings
{
    public int BasePoints { get; set; } = 1000;
    public double MinSpeedRatio { get; set; } = 0.5;
    public double PracticalMinSpeedRatio { get; set; } = 0.8;
}

public sealed class LiveRoomState
{
    public string RoomId { get; set; } = "";
    public string Pin { get; set; } = "";
    public string Title { get; set; } = "";
    public string Mode { get; set; } = "classic";
    public string RoomType { get; set; } = "practice_live";
    public bool IsSynchronous { get; set; } = true;
    public string Status { get; set; } = "lobby";
    public bool Paused { get; set; }
    public int PausedRemainingMs { get; set; }
    public string CountdownEndsAt { get; set; } = "";
    public string IntroEndsAt { get; set; } = "";
    public bool OfficialMode { get; set; }
    public bool AllowLateJoin { get; set; }
    public bool HasWorkbook { get; set; }
    public string WorkbookHash { get; set; } = "";
    public int QuestionCount { get; set; }
    public int CurrentIndex { get; set; } = -1;
    public bool PlayerFinished { get; set; }
    public string QuestionStartedAt { get; set; } = "";
    public string QuestionEndsAt { get; set; } = "";
    public string ServerNow { get; set; } = "";
    public int AnsweredCount { get; set; }
    public int PlayerCount { get; set; }
    public List<LivePlayer> Players { get; set; } = new();
    public List<LivePlayer> Leaderboard { get; set; } = new();
    public LiveQuestion? Question { get; set; }
    public LiveReveal? Reveal { get; set; }
    public LiveAnswerResult? MyAnswer { get; set; }
    public LivePlayer? Me { get; set; }
    public LiveRoomSettings Settings { get; set; } = new();
}

public sealed class LiveJoinResponse
{
    public string RoomId { get; set; } = "";
    public string Pin { get; set; } = "";
    public string Title { get; set; } = "";
    public string Mode { get; set; } = "classic";
    public string Status { get; set; } = "lobby";
    public bool OfficialMode { get; set; }
    public bool HasWorkbook { get; set; }
    public string PlayerId { get; set; } = "";
    public string PlayerToken { get; set; } = "";
    public LivePlayer Player { get; set; } = new();
    public LiveRoomState State { get; set; } = new();
}

/// <summary>HTTP client for Live Game (PIN join, workbook download, quiz &amp; practical submission).</summary>
public sealed class LiveHttpClient : IDisposable
{
    readonly HttpClient _http;
    public string BaseUrl { get; }

    public LiveHttpClient(string baseUrl)
    {
        BaseUrl = baseUrl.TrimEnd('/');
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
    }

    /// <summary>
    /// Kiểm tra địa chỉ có đúng là máy chủ LMS (API) không. Trả về null nếu đúng, ngược lại là câu giải thích tiếng Việt.
    /// Lỗi hay gặp: dán địa chỉ trang web (Vercel) thay vì địa chỉ máy chủ API (Render), khi đó mọi lệnh /api/... đều trả 404.
    /// Máy chủ Render gói miễn phí ngủ khi lâu không dùng nên thử lại vài lần trước khi báo lỗi.
    /// </summary>
    public static async Task<string?> CheckServerAsync(string baseUrl, int attempts = 4)
    {
        var url = (baseUrl ?? "").Trim().TrimEnd('/');
        if (!Uri.TryCreate(url, UriKind.Absolute, out _))
            return "Địa chỉ máy chủ không hợp lệ. Ví dụ: https://ten-may-chu.onrender.com";
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        string last = "";
        for (int i = 1; i <= attempts; i++)
        {
            try
            {
                var resp = await http.GetAsync(url + "/healthz");
                var body = await resp.Content.ReadAsStringAsync();
                if (resp.IsSuccessStatusCode && body.Contains("\"ok\"")) return null;
                var code = (int)resp.StatusCode;
                if (code == 404 || code == 405 || body.TrimStart().StartsWith("<"))
                    return $"{url} không phải máy chủ LMS (trả về {code}). Có thể đây là địa chỉ TRANG WEB (Vercel). " +
                           "Hãy nhập địa chỉ MÁY CHỦ API (Render) mà giáo viên cung cấp vào ô \"Máy chủ\".";
                last = $"Máy chủ trả về {code}.";
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException)
            {
                last = $"Không kết nối được tới {url}.";
            }
            if (i < attempts) await Task.Delay(3000);
        }
        return last + " Nếu máy chủ vừa khởi động lại, hãy đợi khoảng 30 giây rồi bấm vào phòng lại.";
    }

    static string ExtractError(string body, int status)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("detail", out var d)) return d.GetString() ?? body;
        }
        catch { }
        return string.IsNullOrWhiteSpace(body) ? $"HTTP {status}" : body;
    }

    public async Task<LiveJoinResponse> JoinByPinAsync(string pin, string nickname, LiveAvatar avatar, string studentName = "", string studentCode = "", string expectedRoomType = "practice_live")
    {
        var json = JsonSerializer.Serialize(new { pin, nickname, avatar, studentName, studentCode, expectedRoomType }, ExamJson.Write);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        var resp = await _http.PostAsync(BaseUrl + "/api/live/rooms/join", content);
        var body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException(ExtractError(body, (int)resp.StatusCode));
        return JsonSerializer.Deserialize<LiveJoinResponse>(body, ExamJson.Read)
            ?? throw new InvalidDataException("Phản hồi join phòng không hợp lệ");
    }

    public async Task<LiveRoomState> GetStateAsync(string roomId, string playerToken)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, $"{BaseUrl}/api/live/rooms/{Uri.EscapeDataString(roomId)}/state");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", playerToken);
        var resp = await _http.SendAsync(req);
        var body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException(ExtractError(body, (int)resp.StatusCode));
        return JsonSerializer.Deserialize<LiveRoomState>(body, ExamJson.Read)!;
    }

    public async Task DownloadWorkbookAsync(string roomId, string playerToken, string destPath)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, $"{BaseUrl}/api/live/rooms/{Uri.EscapeDataString(roomId)}/workbook");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", playerToken);
        var resp = await _http.SendAsync(req);
        if (!resp.IsSuccessStatusCode)
        {
            var body = await resp.Content.ReadAsStringAsync();
            throw new HttpRequestException(ExtractError(body, (int)resp.StatusCode));
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destPath))!);
        await File.WriteAllBytesAsync(destPath, await resp.Content.ReadAsByteArrayAsync());
    }

    public async Task<LiveAnswerResult> SubmitQuizAsync(string roomId, string playerToken, int questionIndex, object answer)
    {
        var json = JsonSerializer.Serialize(new { questionIndex, answer }, ExamJson.Write);
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/api/live/rooms/{Uri.EscapeDataString(roomId)}/answer");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", playerToken);
        req.Content = new StringContent(json, Encoding.UTF8, "application/json");
        var resp = await _http.SendAsync(req);
        var body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException(ExtractError(body, (int)resp.StatusCode));
        return JsonSerializer.Deserialize<LiveAnswerResult>(body, ExamJson.Read)!;
    }

    public async Task<LiveAnswerResult> SubmitPracticalAsync(string roomId, string playerToken, int questionIndex, string workbookPath)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(questionIndex.ToString()), "questionIndex");
        var bytes = new ByteArrayContent(await File.ReadAllBytesAsync(workbookPath));
        bytes.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        form.Add(bytes, "file", Path.GetFileName(workbookPath));

        using var req = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/api/live/rooms/{Uri.EscapeDataString(roomId)}/answer-practical");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", playerToken);
        req.Content = form;
        var resp = await _http.SendAsync(req);
        var body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException(ExtractError(body, (int)resp.StatusCode));
        return JsonSerializer.Deserialize<LiveAnswerResult>(body, ExamJson.Read)!;
    }

    public void Dispose() => _http.Dispose();
}

/// <summary>WebSocket bridge with exponential backoff reconnect and server clock offset synchronization.</summary>
public sealed class LiveWsBridge : IDisposable
{
    readonly string _wsUrl;
    readonly CancellationTokenSource _cts = new();
    ClientWebSocket? _ws;
    int _started;

    public double ServerOffsetMs { get; private set; }
    public event Action<string, JsonElement>? OnEvent;
    public event Action<string>? OnStatus;

    public LiveWsBridge(string baseUrl, string roomId, string playerToken)
    {
        var b = baseUrl.TrimEnd('/');
        var wsBase = b.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            ? "wss://" + b.Substring(8)
            : b.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                ? "ws://" + b.Substring(7)
                : b;
        _wsUrl = $"{wsBase}/ws/live/{Uri.EscapeDataString(roomId)}?token={Uri.EscapeDataString(playerToken)}";
    }

    public void Start()
    {
        if (Interlocked.Exchange(ref _started, 1) == 1) return;
        _ = Task.Run(RunLoopAsync);
    }

    async Task RunLoopAsync()
    {
        int attempt = 0;
        var buf = new byte[64 * 1024];
        while (!_cts.IsCancellationRequested)
        {
            OnStatus?.Invoke(attempt == 0 ? "connecting" : "reconnecting");
            try
            {
                using var ws = new ClientWebSocket();
                _ws = ws;
                await ws.ConnectAsync(new Uri(_wsUrl), _cts.Token);
                attempt = 0;
                OnStatus?.Invoke("connected");

                using var pingCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
                var pingTask = Task.Run(() => PingLoopAsync(ws, pingCts.Token));
                try
                {
                    while (ws.State == WebSocketState.Open && !_cts.IsCancellationRequested)
                    {
                        using var ms = new MemoryStream();
                        WebSocketReceiveResult res;
                        do
                        {
                            res = await ws.ReceiveAsync(new ArraySegment<byte>(buf), _cts.Token);
                            if (res.MessageType == WebSocketMessageType.Close) break;
                            ms.Write(buf, 0, res.Count);
                        } while (!res.EndOfMessage);

                        if (res.MessageType == WebSocketMessageType.Close) break;
                        var text = Encoding.UTF8.GetString(ms.ToArray());
                        HandleMessage(text);
                    }
                }
                finally
                {
                    pingCts.Cancel();
                    try { await pingTask; } catch { }
                    _ws = null;
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                // transient disconnect; reconnect with backoff
            }

            if (_cts.IsCancellationRequested) break;
            var delayMs = Math.Min(8000, 1000 * (1 << Math.Min(attempt, 3)));
            attempt++;
            OnStatus?.Invoke("reconnecting");
            try { await Task.Delay(delayMs, _cts.Token); } catch { break; }
        }
        OnStatus?.Invoke("closed");
    }

    async Task PingLoopAsync(ClientWebSocket ws, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
        {
            await Task.Delay(10_000, ct);
            if (ws.State != WebSocketState.Open) break;
            var payload = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { type = "ping", ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }));
            await ws.SendAsync(new ArraySegment<byte>(payload), WebSocketMessageType.Text, true, ct);
        }
    }

    void HandleMessage(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("serverNow", out var sn) && sn.ValueKind == JsonValueKind.String)
            {
                if (DateTimeOffset.TryParse(sn.GetString(), out var srv))
                    ServerOffsetMs = (srv - DateTimeOffset.UtcNow).TotalMilliseconds;
            }
            var ev = root.TryGetProperty("event", out var e) ? (e.GetString() ?? "") : "";
            if (root.TryGetProperty("data", out var data))
                OnEvent?.Invoke(ev, data.Clone());
            else
                OnEvent?.Invoke(ev, root.Clone());
        }
        catch { }
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { _ws?.Dispose(); } catch { }
        _cts.Dispose();
    }
}
