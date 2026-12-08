using System.Text;

namespace ExamEngine;

public sealed class AuditTask
{
    public string TaskId = "", Text = "";
    public double TemplateEarned, TemplateMax, SolvedEarned, SolvedMax;
    public List<string> Problems { get; } = new();
    public bool Ok => Problems.Count == 0;
}

/// <summary>
/// Kiểm định một project: chấm file MẪU (chưa làm) và file ĐÁP ÁN (đã làm đúng) với cùng bộ check.
/// Mong đợi: file đáp án đạt trọn điểm; file mẫu KHÔNG đạt (nếu đạt sẵn thì task vô nghĩa hoặc check quá lỏng).
/// </summary>
public static class ExamAudit
{
    static bool IsImage(CheckDef c) => c.Type == "imageMatch" || (c.Checks?.Any(IsImage) ?? false);

    public static List<AuditTask> Audit(ProjectDef project, string templatePath, string solvedPath, ISet<string>? manualTasks = null)
    {
        var list = new List<AuditTask>();
        foreach (var task in project.Tasks)
        {
            var a = new AuditTask { TaskId = task.Id, Text = task.Text.Replace("**", "") };
            // check chấm bằng ảnh cần Excel dựng ảnh lúc chấm nên không kiểm định được trên file
            var testable = new TaskDef { Id = task.Id, Text = task.Text, Checks = task.Checks.Where(c => !IsImage(c)).ToList() };
            if (task.Checks.Any(IsImage)) a.Problems.Add("(các check chấm bằng ảnh chưa được kiểm định - cần chấm trong Excel)");
            if (testable.Checks.Count == 0) { list.Add(a); continue; }

            var t = Grader.GradeTask(templatePath, testable);
            var s = Grader.GradeTask(solvedPath, testable);
            a.TemplateEarned = t.Earned; a.TemplateMax = t.Max; a.SolvedEarned = s.Earned; a.SolvedMax = s.Max;

            if (t.FullyCorrect) a.Problems.Add("File mẫu (chưa làm) đã ĐẠT trọn điểm task này: task vô nghĩa hoặc check quá lỏng.");
            else if (t.Earned > 0)
                foreach (var c in t.Checks.Where(c => c.Passed))
                    a.Problems.Add($"Check đã đạt sẵn ở file mẫu (người thi không cần làm gì): {c.Message}");
            if (manualTasks == null || !manualTasks.Contains(task.Id))
            foreach (var c in s.Checks.Where(c => !c.Passed))
                a.Problems.Add($"File đáp án KHÔNG đạt check: {c.Message}" + (c.Def.Hint != null ? $"  (hint: {c.Def.Hint})" : ""));
            list.Add(a);
        }
        return list;
    }

    public static string Report(IReadOnlyList<AuditTask> items)
    {
        var sb = new StringBuilder();
        int bad = items.Count(i => !i.Ok && i.Problems.Any(p => !p.StartsWith("(")));
        sb.AppendLine(bad == 0 ? "KẾT QUẢ: đề hợp lý - file đáp án đạt, file mẫu không tự đạt." : $"KẾT QUẢ: {bad}/{items.Count} task cần xem lại.");
        sb.AppendLine();
        foreach (var i in items)
        {
            sb.AppendLine($"{(i.Ok ? "[OK]  " : "[!]   ")}{i.TaskId}: mẫu {i.TemplateEarned}/{i.TemplateMax}, đáp án {i.SolvedEarned}/{i.SolvedMax}");
            foreach (var p in i.Problems) sb.AppendLine("        - " + p);
        }
        return sb.ToString();
    }
}
