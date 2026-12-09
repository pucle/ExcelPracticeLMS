using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace ExamEngine;

public sealed class LmsAssignment
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string DueAt { get; set; } = "";
    public int Version { get; set; } = 1;
    public string PackageUrl { get; set; } = "";
    public bool Signed { get; set; }
    public int MaxAttempts { get; set; }
    public int MyAttempts { get; set; }
    public double? MyBestScore { get; set; }
}

public sealed class SubmitResult
{
    public bool Ok { get; set; }
    public string Message { get; set; } = "";
    public int? Score { get; set; }
    public int? Attempt { get; set; }
}

/// <summary>
/// Máy khách LMS (HTTP/JSON). Hợp đồng API (xem Tools/LmsServer):
///   GET  {base}/api/assignments            -> [ {id,title,description,dueAt,version,packageUrl,signed,maxAttempts,myAttempts,myBestScore} ]
///   GET  {packageUrl}                      -> file .expractice
///   POST {submitUrl}  (multipart: assignmentId, studentId, studentName, className, score, file=zip) -> {ok,message,score,attempt}
///   GET  {base}/api/leaderboard/{id}       -> [ {rank,studentName,className,score} ]
///   GET  {base}/api/publickey              -> khoá công khai PEM của giáo viên (tuỳ chọn)
/// Xác thực: Authorization: Bearer {token}.
/// </summary>
public sealed class LmsClient : IDisposable
{
    readonly HttpClient _http;
    public string BaseUrl { get; }

    public LmsClient(string baseUrl, string? token)
    {
        BaseUrl = baseUrl.TrimEnd('/');
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        if (!string.IsNullOrWhiteSpace(token)) _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    string Abs(string url) => url.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? url : BaseUrl + (url.StartsWith("/") ? "" : "/") + url;

    static T Wait<T>(Task<T> t) => t.GetAwaiter().GetResult();

    /// <summary>
    /// Đánh thức máy chủ (Render gói miễn phí ngủ khi lâu không có người dùng, cần 20–40 giây để chạy lại).
    /// Gọi /healthz tối đa <paramref name="attempts"/> lần; trả về true nếu máy chủ trả lời.
    /// </summary>
    public bool Wake(int attempts = 5, Action<int>? onAttempt = null)
    {
        for (int i = 1; i <= attempts; i++)
        {
            onAttempt?.Invoke(i);
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                var resp = Wait(_http.GetAsync(BaseUrl + "/healthz", cts.Token));
                if (resp.IsSuccessStatusCode) return true;
            }
            catch { }
            if (i < attempts) Thread.Sleep(3000);
        }
        return false;
    }

    /// <summary>
    /// Học viên chỉ cần MSSV (không cần mã lớp, không cần dán token): máy chủ tìm lớp theo danh sách lớp
    /// và trả phiên làm việc, client dùng phiên đó cho các lệnh sau. Ném HttpRequestException với lý do rõ ràng.
    /// </summary>
    public string? LoginStudent(string studentCode, string fullName = "")
    {
        var json = JsonSerializer.Serialize(new { studentCode = studentCode.Trim(), fullName = fullName.Trim() });
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var resp = Wait(_http.PostAsync(BaseUrl + "/api/lms/auth/login", content));
        var body = Wait(resp.Content.ReadAsStringAsync());
        if (resp.StatusCode == System.Net.HttpStatusCode.NotFound) return null;      // máy chủ cũ chưa có đăng nhập LMS: dùng không cần phiên
        if (!resp.IsSuccessStatusCode) throw new HttpRequestException(Detail(body, (int)resp.StatusCode));
        using var doc = JsonDocument.Parse(body);
        var tok = doc.RootElement.TryGetProperty("token", out var t) ? t.GetString() : null;
        if (!string.IsNullOrWhiteSpace(tok))
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tok);
        return tok;
    }

    /// <summary>Phiên đăng nhập theo MSSV khi chưa có token dùng chung (null nếu máy chủ không cần hoặc không cấp được).</summary>
    public static string? StudentSession(string server, string studentId)
    {
        if (string.IsNullOrWhiteSpace(server) || string.IsNullOrWhiteSpace(studentId)) return null;
        try { using var c = new LmsClient(server, null); return c.LoginStudent(studentId); }
        catch { return null; }
    }

    /// <summary>Lấy câu giải thích tiếng Việt từ {"detail": "..."} của máy chủ.</summary>
    static string Detail(string body, int status)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("detail", out var d) && d.ValueKind == JsonValueKind.String)
                return d.GetString() ?? Trim(body);
        }
        catch { }
        return $"LMS trả về {status}: {Trim(body)}";
    }

    /// <summary>Danh sách bài được giao cho MSSV này. Mã lớp không còn cần: máy chủ lọc theo lớp của học viên.</summary>
    public List<LmsAssignment> ListAssignments(string? classCode = null, string? studentId = null)
    {
        var q = new List<string>();
        if (!string.IsNullOrWhiteSpace(studentId)) q.Add("studentId=" + Uri.EscapeDataString(studentId));
        var url = BaseUrl + "/api/assignments" + (q.Count > 0 ? "?" + string.Join("&", q) : "");
        var resp = Wait(_http.GetAsync(url));
        var body = Wait(resp.Content.ReadAsStringAsync());
        if (!resp.IsSuccessStatusCode) throw new HttpRequestException(Detail(body, (int)resp.StatusCode));
        return JsonSerializer.Deserialize<List<LmsAssignment>>(body, ExamJson.Read) ?? new();
    }

    public void Download(string packageUrl, string destFile)
    {
        var resp = Wait(_http.GetAsync(Abs(packageUrl)));
        if (!resp.IsSuccessStatusCode) throw new HttpRequestException($"Không tải được gói bài tập ({(int)resp.StatusCode}).");
        File.WriteAllBytes(destFile, Wait(resp.Content.ReadAsByteArrayAsync()));
    }

    public sealed class LeaderRow { public int Rank { get; set; } public string StudentName { get; set; } = ""; public string ClassName { get; set; } = ""; public int Score { get; set; } }

    public List<LeaderRow> Leaderboard(string assignmentId)
    {
        var resp = Wait(_http.GetAsync(BaseUrl + "/api/leaderboard/" + Uri.EscapeDataString(assignmentId)));
        var body = Wait(resp.Content.ReadAsStringAsync());
        if (!resp.IsSuccessStatusCode) throw new HttpRequestException($"LMS trả về {(int)resp.StatusCode}: {Trim(body)}");
        return JsonSerializer.Deserialize<List<LeaderRow>>(body, ExamJson.Read) ?? new();
    }

    public string? PublicKey()
    {
        try
        {
            var resp = Wait(_http.GetAsync(BaseUrl + "/api/publickey"));
            return resp.IsSuccessStatusCode ? Wait(resp.Content.ReadAsStringAsync()) : null;
        }
        catch { return null; }
    }

    public SubmitResult Submit(string submitUrl, string zipPath, SubmissionMeta meta, string assignmentId)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(assignmentId), "assignmentId");
        form.Add(new StringContent(meta.Student.Id), "studentId");
        form.Add(new StringContent(meta.Student.Name), "studentName");
        form.Add(new StringContent(meta.Student.ClassName), "className");
        form.Add(new StringContent(meta.Score1000.ToString()), "score");
        var file = new ByteArrayContent(File.ReadAllBytes(zipPath));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        form.Add(file, "file", Path.GetFileName(zipPath));
        var resp = Wait(_http.PostAsync(Abs(submitUrl), form));
        var body = Wait(resp.Content.ReadAsStringAsync());
        if (!resp.IsSuccessStatusCode) return new SubmitResult { Ok = false, Message = $"LMS từ chối ({(int)resp.StatusCode}): {Trim(body)}" };
        try { return JsonSerializer.Deserialize<SubmitResult>(body, ExamJson.Read) ?? new SubmitResult { Ok = true }; }
        catch { return new SubmitResult { Ok = true, Message = Trim(body) }; }
    }

    static string Trim(string s) => s.Length > 300 ? s.Substring(0, 300) + "…" : s;
    public void Dispose() => _http.Dispose();
}
