using System.Text.Json;

namespace ExamEngine;

public sealed class ObjectiveScore
{
    public string Objective { get; set; } = "";
    public double Earned { get; set; }
    public double Max { get; set; }
    public int Tasks { get; set; }
    public int Correct { get; set; }
    public double Percent => Max <= 0 ? 0 : Earned / Max * 100;
}

public sealed class HistoryPoint { public DateTime Time { get; set; } public int Score { get; set; } public string Mode { get; set; } = ""; public string Title { get; set; } = ""; }

/// <summary>Số liệu cho báo cáo và bảng tiến bộ.</summary>
public static class Reporting
{
    public const string NoObjective = "(chưa phân loại)";

    public static List<ObjectiveScore> ByObjective(ExamResult r)
    {
        var map = new Dictionary<string, ObjectiveScore>();
        foreach (var p in r.Projects)
            foreach (var t in p.Tasks)
            {
                var key = string.IsNullOrWhiteSpace(t.Task.Objective) ? NoObjective : t.Task.Objective!;
                if (!map.TryGetValue(key, out var s)) map[key] = s = new ObjectiveScore { Objective = key };
                s.Earned += t.Earned; s.Max += t.Max; s.Tasks++;
                if (t.FullyCorrect) s.Correct++;
            }
        return map.Values.OrderBy(x => x.Percent).ToList();
    }

    public static List<HistoryPoint> LoadHistory(int max = 50)
    {
        var list = new List<HistoryPoint>();
        var path = Path.Combine(ExamLibrary.DataDir, "history.jsonl");
        if (!File.Exists(path)) return list;
        foreach (var line in File.ReadAllLines(path))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            try
            {
                using var doc = JsonDocument.Parse(line);
                var e = doc.RootElement;
                list.Add(new HistoryPoint
                {
                    Time = e.TryGetProperty("time", out var t) && DateTime.TryParse(t.ToString(), out var dt) ? dt : DateTime.MinValue,
                    Score = e.TryGetProperty("score", out var s) && s.TryGetInt32(out var sc) ? sc : 0,
                    Mode = e.TryGetProperty("mode", out var m) ? m.ToString() : "",
                    Title = e.TryGetProperty("title", out var ti) ? ti.ToString() : ""
                });
            }
            catch { }
        }
        return list.OrderBy(x => x.Time).TakeLast(max).ToList();
    }

    /// <summary>Gợi ý ôn tập: các nhóm kỹ năng dưới ngưỡng.</summary>
    public static List<ObjectiveScore> WeakAreas(IEnumerable<ObjectiveScore> all, double threshold = 70) =>
        all.Where(o => o.Max > 0 && o.Percent < threshold && o.Objective != NoObjective).OrderBy(o => o.Percent).ToList();
}
