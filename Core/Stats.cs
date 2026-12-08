using System.Text.Json;

namespace ExamEngine;

public class TaskStat
{
    public int Attempts { get; set; }
    public int Correct { get; set; }
    public bool LastCorrect { get; set; }
    public DateTime LastDate { get; set; }
    /// <summary>Hộp Leitner 1..6: càng cao càng thuộc; sai thì về hộp 1.</summary>
    public int Box { get; set; } = 1;
    public DateTime NextDue { get; set; }
    public int HintsUsed { get; set; }
    public double Seconds { get; set; }
    public string? Objective { get; set; }
    public string? Title { get; set; }
}

/// <summary>Thống kê theo từng task (đúng/sai, thời gian, gợi ý đã dùng, lịch ôn lại kiểu Leitner).</summary>
public static class StatsStore
{
    static string FilePath => Path.Combine(ExamLibrary.DataDir, "stats.json");
    static readonly int[] IntervalDays = { 0, 0, 1, 3, 7, 14, 30 };   // theo Box

    public static string Key(string examId, string taskId) => examId + "|" + taskId;

    public static Dictionary<string, TaskStat> Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Dictionary<string, TaskStat>>(File.ReadAllText(FilePath), ExamJson.Read) ?? new();
        }
        catch { }
        return new();
    }

    static void Save(Dictionary<string, TaskStat> d)
    {
        Directory.CreateDirectory(ExamLibrary.DataDir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(d, ExamJson.Write));
    }

    public static void Record(string examId, TaskDef task, bool correct, double seconds, int hints)
    {
        var all = Load();
        var key = Key(examId, task.Id);
        if (!all.TryGetValue(key, out var s)) all[key] = s = new TaskStat();
        s.Attempts++;
        if (correct) s.Correct++;
        s.LastCorrect = correct;
        s.LastDate = DateTime.Now;
        s.Box = correct ? Math.Min(6, s.Box + 1) : 1;
        s.NextDue = DateTime.Now.AddDays(IntervalDays[Math.Clamp(s.Box, 0, 6)]);
        s.HintsUsed += hints;
        s.Seconds += seconds;
        s.Objective = task.Objective;
        s.Title = task.Text.Length > 80 ? task.Text.Substring(0, 80) : task.Text;
        Save(all);
    }

    /// <summary>Task đến hạn ôn: chưa từng làm, hoặc sai lần gần nhất, hoặc đã tới ngày ôn lại.</summary>
    public static bool IsDue(TaskStat? s) => s == null || !s.LastCorrect || s.NextDue <= DateTime.Now;
}
