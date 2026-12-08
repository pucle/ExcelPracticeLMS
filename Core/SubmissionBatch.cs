using System.Globalization;
using System.Text;

namespace ExamEngine;

public sealed class BatchRow
{
    public string File = "", ExamId = "", ExamTitle = "", StudentId = "", StudentName = "", ClassName = "", Error = "";
    public DateTime FinishedAt;
    public double ElapsedSeconds;
    public int Claimed = -1, Regraded = -1;
    public bool IntegrityOk;
    public string Integrity = "";
    public List<(string project, double earned, double max)> Projects = new();
    public List<SubmissionTask> Tasks = new();
    public bool Match => Claimed == Regraded;
}

/// <summary>Chấm lại hàng loạt các bài nộp (.zip) bằng bộ chấm thật; xuất CSV và bảng xếp hạng.</summary>
public static class SubmissionBatch
{
    public static ExamResult RegradeResult(Exam exam, SubmissionMeta meta, string dir)
    {
        var result = new ExamResult();
        foreach (var p in exam.Projects)
        {
            var f = meta.Files.FirstOrDefault(x => x.Project == p.Id);
            var path = f == null ? null : Path.Combine(dir, Path.GetFileName(f.File));
            if (path == null || !File.Exists(path)) { result.Projects.Add(Grader.Ungraded(p, "No output file submitted")); continue; }
            try { result.Projects.Add(Grader.GradeProject(path, p)); }
            catch (Exception ex) { result.Projects.Add(Grader.Ungraded(p, "Could not grade: " + ex.Message)); }
        }
        return result;
    }

    /// <summary>Chấm một gói nộp. findExam(examId) trả về đề tương ứng (null nếu không có).</summary>
    public static BatchRow GradeOne(string zipPath, Func<string, Exam?> findExam)
    {
        var row = new BatchRow { File = Path.GetFileName(zipPath) };
        var dir = Path.Combine(Path.GetTempPath(), "sub_" + Guid.NewGuid().ToString("N"));
        try
        {
            var meta = SubmissionPackage.Read(zipPath, dir, out var issues);
            row.ExamId = meta.ExamId; row.ExamTitle = meta.ExamTitle; row.StudentId = meta.Student.Id; row.StudentName = meta.Student.Name; row.ClassName = meta.Student.ClassName;
            row.FinishedAt = meta.FinishedAt; row.ElapsedSeconds = meta.ElapsedSeconds; row.Claimed = meta.Score1000;
            row.IntegrityOk = issues.Count == 0; row.Integrity = string.Join("; ", issues);
            var exam = findExam(meta.ExamId);
            if (exam == null) { row.Error = $"Không tìm thấy đề '{meta.ExamId}'"; return row; }
            var res = RegradeResult(exam, meta, dir);
            row.Regraded = res.Score1000;
            foreach (var pr in res.Projects)
            {
                row.Projects.Add((pr.Project.Id, pr.Earned, pr.Max));
                foreach (var tr in pr.Tasks)
                    row.Tasks.Add(new SubmissionTask { Project = pr.Project.Id, Task = tr.Task.Id, Earned = tr.Earned, Max = tr.Max, Correct = tr.FullyCorrect });
            }
        }
        catch (Exception ex) { row.Error = ex.Message; }
        finally { try { Directory.Delete(dir, true); } catch { } }
        return row;
    }

    public static List<BatchRow> GradeFolder(string folder, Func<string, Exam?> findExam) =>
        Directory.GetFiles(folder, "*.zip").OrderBy(x => x).Select(f => GradeOne(f, findExam)).ToList();

    /// <summary>Mỗi học viên chỉ tính bài có điểm chấm lại cao nhất (hoà thì bài làm nhanh hơn), xếp hạng giảm dần.</summary>
    public static List<BatchRow> Leaderboard(IEnumerable<BatchRow> rows) =>
        rows.Where(r => r.Error == "" && r.Regraded >= 0)
            .GroupBy(r => (r.ExamId, string.IsNullOrWhiteSpace(r.StudentId) ? r.StudentName : r.StudentId))
            .Select(g => g.OrderByDescending(r => r.Regraded).ThenBy(r => r.ElapsedSeconds).First())
            .OrderBy(r => r.ExamId).ThenByDescending(r => r.Regraded).ThenBy(r => r.ElapsedSeconds).ToList();

    static string Q(string? s)
    {
        s ??= "";
        return s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }

    /// <summary>CSV (UTF-8 có BOM để Excel mở đúng tiếng Việt).</summary>
    public static void WriteCsv(string path, IEnumerable<BatchRow> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine("StudentId,StudentName,Class,ExamId,ClaimedScore,RegradedScore,Match,IntegrityOk,FinishedAt,TimeSeconds,File,Notes");
        foreach (var r in rows)
            sb.AppendLine(string.Join(",", new[]
            {
                Q(r.StudentId), Q(r.StudentName), Q(r.ClassName), Q(r.ExamId), r.Claimed.ToString(), r.Regraded.ToString(), r.Match ? "yes" : "no", r.IntegrityOk ? "yes" : "no",
                r.FinishedAt == default ? "" : r.FinishedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), Math.Round(r.ElapsedSeconds).ToString(CultureInfo.InvariantCulture), Q(r.File), Q(string.Join(" | ", new[] { r.Error, r.Integrity }.Where(x => x != "")))
            }));
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
    }
}
