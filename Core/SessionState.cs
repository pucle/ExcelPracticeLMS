using System.Text.Json;

namespace ExamEngine;

public class CheckDto { public bool Passed { get; set; } public string Message { get; set; } = ""; public double? Earned { get; set; } }
public class ProjectResultDto { public bool Graded { get; set; } public List<List<CheckDto>> Tasks { get; set; } = new(); }

/// <summary>Trạng thái một bài thi đang làm dở, lưu ra đĩa để mở lại Excel vẫn làm tiếp.</summary>
public class SessionState
{
    public string Title { get; set; } = "";
    public string ExamData { get; set; } = "";            // đề đầy đủ (kể cả đề ôn tập ghép từ nhiều đề)
    public string ExamDir { get; set; } = "";
    public List<string?> BaseDirs { get; set; } = new();  // thư mục gốc của từng project
    public List<string?> SourceIds { get; set; } = new();
    public List<string?> AutoPaths { get; set; } = new();   // bản tự lưu định kỳ của từng project
    public bool TestMode { get; set; }
    public bool Assignment { get; set; }
    public StudentInfo Student { get; set; } = new();
    public LmsInfo? Lms { get; set; }
    public string ServerSessionId { get; set; } = "";
    public List<FocusWarning> FocusWarnings { get; set; } = new();
    public DateTime StartedAt { get; set; }
    public double ActiveSeconds { get; set; }
    public double RemainingSeconds { get; set; }
    public int ProjectIndex { get; set; }
    public int TaskIndex { get; set; } = -1;
    public List<string> OpenPaths { get; set; } = new();
    public List<string> Completed { get; set; } = new();
    public List<string> Flagged { get; set; } = new();
    public List<ProjectResultDto?> Results { get; set; } = new();
    public Dictionary<string, double> TaskSeconds { get; set; } = new();
    public Dictionary<string, int> HintsUsed { get; set; } = new();
    public DateTime Saved { get; set; }

    public static string FilePath => Path.Combine(ExamLibrary.DataDir, "resume.json");
    public static bool Exists => File.Exists(FilePath);

    public static SessionState? Load()
    {
        try { return JsonSerializer.Deserialize<SessionState>(File.ReadAllText(FilePath), ExamJson.Read); }
        catch { return null; }
    }

    public void Save()
    {
        Directory.CreateDirectory(ExamLibrary.DataDir);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, ExamJson.Write));
        File.Move(tmp, FilePath, true);
    }

    public static void Delete() { try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch { } }
}
