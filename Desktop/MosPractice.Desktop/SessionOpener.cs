using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace MosPractice.Desktop;

/// <summary>Một dòng trong "Bài của tôi" (đã chuẩn hóa từ /api/desktop/my-items).</summary>
public sealed record MyItem(
    string Kind,          // saved | completed | sample
    string Id,
    string Title,
    string App,
    string Mode,
    string Status,        // in_progress | completed | expired | sample
    int ElapsedSeconds,
    int Questions,
    int Done,
    DateTime? CreatedAt,
    DateTime? UpdatedAt,
    int Score1000,
    string PackageUrl,
    string[] Objectives,
    int DurationMinutes)
{
    public bool IsStudyGuide => Title.StartsWith("Study Guide", StringComparison.OrdinalIgnoreCase)
                                || Title.StartsWith("Quick Review", StringComparison.OrdinalIgnoreCase);

    public static MyItem? FromJson(string kind, JsonElement el)
    {
        string S(string p, string f = "") => el.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? f) : f;
        int I(string p, int f = 0) => el.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : f;
        DateTime? D(string p)
        {
            var s = S(p);
            return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var dt)
                ? dt.ToLocalTime() : null;
        }

        var id = S("id");
        if (string.IsNullOrWhiteSpace(id)) return null;
        var app = SubjectTheme.NormalizeApp(S("app", "excel"));
        var title = S("displayTitle");
        if (title.Length == 0) title = S("title");
        if (title.Length == 0) title = S("exam_title");
        if (title.Length == 0) title = kind == "sample" ? "Đề mẫu MOS" : "Bài luyện tập MOS";

        var objs = new List<string>();
        if (el.TryGetProperty("objectiveIds", out var oa) && oa.ValueKind == JsonValueKind.Array)
            foreach (var o in oa.EnumerateArray()) if (o.ValueKind == JsonValueKind.String) objs.Add(o.GetString() ?? "");

        var updated = D("updatedAt") ?? D("updated_at") ?? D("submitted_at");
        var status = kind == "sample" ? "sample" : kind == "completed" ? "completed" : "in_progress";
        if (status == "in_progress" && updated.HasValue && (DateTime.Now - updated.Value).TotalDays > 30) status = "expired";

        return new MyItem(kind, id, title, app, S("mode", "training"), status,
            I("elapsedSeconds", I("elapsed_seconds")), I("questionCount"), I("doneCount"),
            D("createdAt") ?? D("started_at"), updated, I("score_1000", I("score1000")),
            S("packageUrl"), objs.ToArray(), I("durationMinutes", 50));
    }
}

public enum OpenFailureKind { NoPackage, Expired, NotAllowed, Offline, Timeout, Server, Corrupt, WrongSubject, MissingOffice, NoWriteAccess, Cancelled, Unknown }

public sealed class OpenSessionException : Exception
{
    public OpenFailureKind Kind { get; }
    public string ErrorCode { get; }
    public string RequestId { get; }
    public OpenSessionException(OpenFailureKind kind, string message, Exception? inner = null, string errorCode = "", string requestId = "")
        : base(message, inner)
    {
        Kind = kind;
        ErrorCode = errorCode;
        RequestId = requestId;
    }
}

public sealed record OpenProgress(int Step, int Total, string Text);

/// <summary>
/// Luồng "mở phiên từ máy chủ": tải gói -> kiểm tra toàn vẹn -> kiểm tra Office -> nạp bài.
/// Mọi bước đều ghi log %LOCALAPPDATA%\MosPractice\logs\open-session.log (và có thể kiểm thử tự động).
/// </summary>
public static class SessionOpener
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(45) };

    public static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MosPractice", "logs", "open-session.log");

    public static void Log(string msg)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {msg}{Environment.NewLine}", Encoding.UTF8);
            DockDiagLogger.Log("OPEN_SESSION", msg);
        }
        catch { }
    }

    /// <summary>Đặt true trong kiểm thử tự động (máy CI không có Office).</summary>
    public static bool SkipOfficeCheck { get; set; }

    public static async Task<LoadedExamPackage> OpenAsync(
        SavedAuthSession session, MyItem item, string workDir, IProgress<OpenProgress>? progress, CancellationToken ct)
    {
        Log($"open begin kind={item.Kind} id={item.Id} app={item.App} mode={item.Mode} url={item.PackageUrl}");
        try
        {
            if (string.IsNullOrWhiteSpace(item.PackageUrl))
                throw new OpenSessionException(OpenFailureKind.NoPackage, "Mục này chưa có gói bài trên máy chủ.");

            try
            {
                Directory.CreateDirectory(workDir);
                var probe = Path.Combine(workDir, ".write-test");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
            }
            catch (Exception ex)
            {
                throw new OpenSessionException(OpenFailureKind.NoWriteAccess, "Không ghi được vào thư mục lưu bài: " + workDir, ex);
            }

            progress?.Report(new OpenProgress(1, 4, "Đang tải gói bài từ máy chủ..."));
            var dest = Path.Combine(workDir, $"{item.Kind}_{item.Id}.mospractice");
            await DownloadAsync(session, item.PackageUrl, dest, ct);

            progress?.Report(new OpenProgress(2, 4, "Đang kiểm tra toàn vẹn gói bài..."));
            ValidatePackage(dest, item.App);

            progress?.Report(new OpenProgress(3, 4, $"Đang kiểm tra {SubjectTheme.GetSubject(item.App).Name}..."));
            if (!SkipOfficeCheck && !OfficeComHost.IsOfficeInstalled(item.App))
                throw new OpenSessionException(OpenFailureKind.MissingOffice,
                    $"Máy chưa có {SubjectTheme.GetSubject(item.App).Name} cho bài này.");

            progress?.Report(new OpenProgress(4, 4, "Đang nạp bài vào ứng dụng Office..."));
            var pkg = MosPackageLoader.Load(dest, item.Mode);
            Log($"open ok id={item.Id} projects={pkg.Exam.Projects.Count} app={pkg.AppKind}");
            return pkg;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            Log($"open cancelled id={item.Id}");
            throw new OpenSessionException(OpenFailureKind.Cancelled, "Đã hủy.");
        }
        catch (OpenSessionException ex)
        {
            Log($"open fail kind={ex.Kind} id={item.Id} msg={ex.Message}");
            throw;
        }
        catch (Exception ex)
        {
            Log($"open fail unexpected id={item.Id} {ex}");
            throw Map(ex);
        }
    }

    private static async Task DownloadAsync(SavedAuthSession s, string path, string dest, CancellationToken ct)
    {
        var url = $"{s.ServerUrl.TrimEnd('/')}{path}";
        int[] backoffMs = { 0, 1500, 3500 };
        for (int attempt = 0; attempt < backoffMs.Length; attempt++)
        {
            if (backoffMs[attempt] > 0)
                await Task.Delay(backoffMs[attempt], ct);
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                if (!string.IsNullOrWhiteSpace(s.Token))
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", s.Token);
                using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
                var reqId = resp.Headers.TryGetValues("X-Request-Id", out var rids) ? (rids.FirstOrDefault() ?? "") : "";
                Log($"download {path} attempt={attempt + 1} -> HTTP {(int)resp.StatusCode} reqId={reqId}");

                if (resp.StatusCode is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout)
                {
                    if (attempt + 1 < backoffMs.Length) continue;
                    var body503 = await resp.Content.ReadAsStringAsync(ct);
                    if (body503.Contains("SAMPLE_MISSING", StringComparison.OrdinalIgnoreCase))
                        throw new OpenSessionException(OpenFailureKind.Server, "Máy chủ chưa được nạp bộ đề mẫu trên server (mã SAMPLE_MISSING). Hãy báo quản trị viên kiểm tra deploy.", null, "SAMPLE_MISSING", reqId);
                    throw new OpenSessionException(OpenFailureKind.Server, $"Máy chủ đang khởi động hoặc bận (HTTP {(int)resp.StatusCode}).", null, $"HTTP_{(int)resp.StatusCode}", reqId);
                }

                if (!resp.IsSuccessStatusCode)
                {
                    var errBody = await resp.Content.ReadAsStringAsync(ct);
                    string detail = ExtractDetail(errBody);
                    string errCode = ExtractCode(errBody, (int)resp.StatusCode);
                    switch (resp.StatusCode)
                    {
                        case HttpStatusCode.Unauthorized:
                            throw new OpenSessionException(OpenFailureKind.Expired, "Phiên đăng nhập đã hết hạn. Hãy đăng nhập lại.", null, errCode, reqId);
                        case HttpStatusCode.Forbidden:
                            throw new OpenSessionException(OpenFailureKind.NotAllowed, "Tài khoản này không có quyền mở bài này.", null, errCode, reqId);
                        case HttpStatusCode.NotFound:
                        case HttpStatusCode.Gone:
                            var msg404 = !string.IsNullOrWhiteSpace(detail)
                                ? detail
                                : "Không tìm thấy gói bài trên máy chủ (HTTP 404).";
                            throw new OpenSessionException(OpenFailureKind.NoPackage, msg404, null, errCode, reqId);
                        default:
                            throw new OpenSessionException(OpenFailureKind.Server, !string.IsNullOrWhiteSpace(detail) ? detail : $"Máy chủ trả lỗi HTTP {(int)resp.StatusCode}.", null, errCode, reqId);
                    }
                }

                await using var fs = File.Create(dest);
                await resp.Content.CopyToAsync(fs, ct);
                return;
            }
            catch (OpenSessionException) { throw; }
            catch (HttpRequestException ex)
            {
                if (attempt + 1 < backoffMs.Length) continue;
                throw new OpenSessionException(OpenFailureKind.Offline, "Không kết nối được máy chủ. Vui lòng kiểm tra kết nối mạng.", ex, "NETWORK_ERROR");
            }
            catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
            {
                if (attempt + 1 < backoffMs.Length) continue;
                throw new OpenSessionException(OpenFailureKind.Timeout, "Máy chủ phản hồi quá chậm (có thể đang thức dậy sau khi ngủ).", ex, "TIMEOUT");
            }
        }
    }

    private static string ExtractDetail(string raw)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.TryGetProperty("detail", out var d) && d.ValueKind == JsonValueKind.String)
                return d.GetString() ?? "";
        }
        catch { }
        return "";
    }

    private static string ExtractCode(string raw, int status)
    {
        if (raw.Contains("SAMPLE_MISSING", StringComparison.OrdinalIgnoreCase)) return "SAMPLE_MISSING";
        if (raw.Contains("SESSION_NOT_FOUND", StringComparison.OrdinalIgnoreCase)) return "SESSION_NOT_FOUND";
        if (raw.Contains("FORBIDDEN", StringComparison.OrdinalIgnoreCase)) return "FORBIDDEN";
        return $"HTTP_{status}";
    }

    /// <summary>Giải nén an toàn (không ghi ra đĩa): đủ exam.json, starter files có thật, đúng môn, có câu hỏi.</summary>
    public static void ValidatePackage(string file, string expectedApp)
    {
        try
        {
            using var zip = ZipFile.OpenRead(file);
            foreach (var e in zip.Entries)
                if (e.FullName.Contains("..") || Path.IsPathRooted(e.FullName))
                    throw new OpenSessionException(OpenFailureKind.Corrupt, "Gói bài chứa đường dẫn không hợp lệ.");

            var examEntry = zip.GetEntry("exam.json") ?? throw new OpenSessionException(OpenFailureKind.Corrupt, "Gói bài thiếu exam.json.");
            using var examDoc = JsonDocument.Parse(new StreamReader(examEntry.Open()).ReadToEnd());
            var root = examDoc.RootElement;
            if (!root.TryGetProperty("projects", out var projects) || projects.ValueKind != JsonValueKind.Array || projects.GetArrayLength() == 0)
                throw new OpenSessionException(OpenFailureKind.Corrupt, "Gói bài không có project nào.");
            int tasks = 0;
            foreach (var p in projects.EnumerateArray())
            {
                if (p.TryGetProperty("tasks", out var ts) && ts.ValueKind == JsonValueKind.Array) tasks += ts.GetArrayLength();
                if (p.TryGetProperty("template", out var tpl) && tpl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(tpl.GetString())
                    && zip.GetEntry(tpl.GetString()!) == null)
                    throw new OpenSessionException(OpenFailureKind.Corrupt, $"Gói bài thiếu tệp project: {tpl.GetString()}");
            }
            if (tasks == 0) throw new OpenSessionException(OpenFailureKind.Corrupt, "Gói bài không có câu hỏi nào.");

            var app = root.TryGetProperty("app", out var a) ? SubjectTheme.NormalizeApp(a.GetString()) : expectedApp;
            if (!string.Equals(app, SubjectTheme.NormalizeApp(expectedApp), StringComparison.OrdinalIgnoreCase))
                throw new OpenSessionException(OpenFailureKind.WrongSubject, $"Gói bài thuộc môn {app} nhưng mục này là {expectedApp}.");
        }
        catch (InvalidDataException ex) { throw new OpenSessionException(OpenFailureKind.Corrupt, "Tệp gói bài bị hỏng.", ex); }
        catch (JsonException ex) { throw new OpenSessionException(OpenFailureKind.Corrupt, "Nội dung đề trong gói bài bị hỏng.", ex); }
    }

    /// <summary>Yêu cầu máy chủ dựng lại phiên Study Guide (archive bản cũ, không xóa điểm).</summary>
    public static async Task<MyItem> RegenerateStudyGuideAsync(SavedAuthSession s, MyItem item, CancellationToken ct)
    {
        Log($"regenerate id={item.Id} app={item.App} obj={string.Join(",", item.Objectives)}");
        var body = JsonSerializer.Serialize(new
        {
            app = item.App,
            mode = item.Mode,
            objectiveId = item.Objectives.FirstOrDefault() ?? "",
            questionCount = item.Questions >= 3 ? Math.Min(item.Questions, 35) : 5,
            restart = true
        });
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{s.ServerUrl.TrimEnd('/')}/api/student/analytics/study-guide/start")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", s.Token);
        try
        {
            using var resp = await Http.SendAsync(req, ct);
            var raw = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
                throw new OpenSessionException(OpenFailureKind.Server, $"Máy chủ không dựng lại được phiên ({(int)resp.StatusCode}).");
            using var doc = JsonDocument.Parse(raw);
            var newId = doc.RootElement.GetProperty("attemptId").GetString() ?? "";
            return item with { Id = newId, PackageUrl = $"/api/sessions/{newId}/package.mospractice", ElapsedSeconds = 0, Done = 0, Status = "in_progress" };
        }
        catch (OpenSessionException) { throw; }
        catch (HttpRequestException ex) { throw new OpenSessionException(OpenFailureKind.Offline, "Không kết nối được máy chủ.", ex); }
    }

    private static OpenSessionException Map(Exception ex) => ex switch
    {
        HttpRequestException => new(OpenFailureKind.Offline, "Không kết nối được máy chủ. Kiểm tra mạng.", ex),
        InvalidDataException or JsonException => new(OpenFailureKind.Corrupt, "Tệp gói bài bị hỏng.", ex),
        IOException or UnauthorizedAccessException => new(OpenFailureKind.NoWriteAccess, "Không ghi được tệp bài vào máy: " + ex.Message, ex),
        _ => new(OpenFailureKind.Unknown, FriendlyComErrorMapperFallback(ex), ex)
    };

    private static string FriendlyComErrorMapperFallback(Exception ex) => "Không thể mở bài: " + ex.Message;

    public static string NextActionHint(OpenFailureKind k) => k switch
    {
        OpenFailureKind.Expired => "Đăng nhập lại rồi thử lại.",
        OpenFailureKind.NoPackage => "Bấm \"Tạo lại phiên\" để máy chủ dựng lại bài.",
        OpenFailureKind.Offline or OpenFailureKind.Timeout or OpenFailureKind.Server => "Bấm \"Thử lại\" sau vài giây.",
        OpenFailureKind.Corrupt => "Bấm \"Tạo lại phiên\" hoặc tải gói .mospractice thủ công.",
        OpenFailureKind.MissingOffice => "Cài đúng ứng dụng Office cho môn này, hoặc chọn bài thuộc môn khác.",
        OpenFailureKind.NoWriteAccess => "Giải phóng dung lượng hoặc đổi quyền thư mục, rồi thử lại.",
        _ => "Bấm \"Thử lại\" hoặc gửi báo cáo lỗi."
    };
}
