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

    public List<LmsAssignment> ListAssignments(string? classCode = null, string? studentId = null)
    {
        var q = new List<string>();
        if (!string.IsNullOrWhiteSpace(classCode)) q.Add("code=" + Uri.EscapeDataString(classCode));
        if (!string.IsNullOrWhiteSpace(studentId)) q.Add("studentId=" + Uri.EscapeDataString(studentId));
        var url = BaseUrl + "/api/assignments" + (q.Count > 0 ? "?" + string.Join("&", q) : "");
        var resp = Wait(_http.GetAsync(url));
        var body = Wait(resp.Content.ReadAsStringAsync());
        if (!resp.IsSuccessStatusCode) throw new HttpRequestException($"LMS trả về {(int)resp.StatusCode}: {Trim(body)}");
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
