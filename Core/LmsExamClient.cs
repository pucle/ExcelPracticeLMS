using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace ExamEngine;

public sealed class FocusWarning
{
    public string Timestamp { get; set; } = "";
    public int DurationSeconds { get; set; }
    public string Reason { get; set; } = "lost_focus";
}

public sealed class ExamStartRequest
{
    public string ExamId { get; set; } = "";
    public string ExamTitle { get; set; } = "";
    public string StudentId { get; set; } = "";
    public string StudentName { get; set; } = "";
    public string ClassName { get; set; } = "";
    public int DurationMinutes { get; set; }
    public string? AssignmentId { get; set; }
}

public sealed class ExamStartResponse
{
    public bool Ok { get; set; }
    public string SessionId { get; set; } = "";
    public string ServerNow { get; set; } = "";
    public string DueAt { get; set; } = "";
    public int DurationSeconds { get; set; }
    public string Message { get; set; } = "";
}

public sealed class ExamSubmitResponse
{
    public bool Ok { get; set; }
    public string SessionId { get; set; } = "";
    public int Score { get; set; }
    public bool Verified { get; set; }
    public string Message { get; set; } = "";
    public List<string> Anomalies { get; set; } = new();
}

/// <summary>
/// Khách hàng HTTP cho chế độ Thi (Exam): đăng ký bắt đầu thi theo đồng hồ server và gửi kết quả + file bài làm về LMS/admin.
/// </summary>
public sealed class LmsExamClient : IDisposable
{
    readonly HttpClient _http;
    public string BaseUrl { get; }

    public LmsExamClient(string baseUrl, string? token = null)
    {
        BaseUrl = baseUrl.TrimEnd('/');
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        if (!string.IsNullOrWhiteSpace(token))
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    static T Wait<T>(Task<T> t) => t.GetAwaiter().GetResult();

    public ExamStartResponse StartExam(ExamStartRequest req)
    {
        var json = JsonSerializer.Serialize(req, ExamJson.Write);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        var resp = Wait(_http.PostAsync(BaseUrl + "/api/lms/exams/start", content));
        var body = Wait(resp.Content.ReadAsStringAsync());
        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"LMS từ chối bắt đầu thi ({(int)resp.StatusCode}): {Trim(body)}");
        return JsonSerializer.Deserialize<ExamStartResponse>(body, ExamJson.Read) ?? new ExamStartResponse { Ok = true };
    }

    public ExamSubmitResponse SubmitExam(string sessionId, SubmissionMeta meta, List<FocusWarning> focusWarnings, string? zipPath = null, string? assignmentId = null)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(sessionId ?? ""), "sessionId");
        form.Add(new StringContent(assignmentId ?? ""), "assignmentId");
        form.Add(new StringContent(meta.ExamId), "examId");
        form.Add(new StringContent(meta.ExamTitle), "examTitle");
        form.Add(new StringContent(meta.Student.Id), "studentId");
        form.Add(new StringContent(meta.Student.Name), "studentName");
        form.Add(new StringContent(meta.Student.ClassName), "className");
        form.Add(new StringContent(meta.Score1000.ToString()), "score1000");
        form.Add(new StringContent(meta.Earned.ToString(System.Globalization.CultureInfo.InvariantCulture)), "earned");
        form.Add(new StringContent(meta.Max.ToString(System.Globalization.CultureInfo.InvariantCulture)), "maxPoints");
        form.Add(new StringContent(meta.ElapsedSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)), "elapsedSeconds");
        form.Add(new StringContent(meta.StartedAt.ToUniversalTime().ToString("o")), "startedAt");
        form.Add(new StringContent(meta.FinishedAt.ToUniversalTime().ToString("o")), "submittedAt");
        form.Add(new StringContent(JsonSerializer.Serialize(meta.Tasks, ExamJson.Write)), "tasksJson");
        form.Add(new StringContent(JsonSerializer.Serialize(focusWarnings, ExamJson.Write)), "focusWarningsJson");

        if (!string.IsNullOrWhiteSpace(zipPath) && File.Exists(zipPath))
        {
            var bytes = new ByteArrayContent(File.ReadAllBytes(zipPath));
            bytes.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
            form.Add(bytes, "file", Path.GetFileName(zipPath));
        }

        var resp = Wait(_http.PostAsync(BaseUrl + "/api/lms/exams/submit", form));
        var body = Wait(resp.Content.ReadAsStringAsync());
        if (!resp.IsSuccessStatusCode)
            return new ExamSubmitResponse { Ok = false, Message = $"LMS từ chối ({(int)resp.StatusCode}): {Trim(body)}" };
        return JsonSerializer.Deserialize<ExamSubmitResponse>(body, ExamJson.Read) ?? new ExamSubmitResponse { Ok = true };
    }

    static string Trim(string s) => s.Length > 300 ? s.Substring(0, 300) + "…" : s;
    public void Dispose() => _http.Dispose();
}
