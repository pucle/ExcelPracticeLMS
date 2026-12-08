using System.Text;
using ExamEngine;
using ExcelDna.Integration;

namespace ExcelPractice;

/// <summary>
/// Tự kiểm định MỌI đề trong thư viện bằng đáp án JSON: dựng file mẫu và file đáp án bằng bộ dựng của ứng dụng, để Excel tính công thức
/// (giống file học viên lưu), rồi chấm cả hai bằng bộ chấm thật. File đáp án phải đạt trọn điểm; file mẫu không được đạt.
/// </summary>
static class AuditAll
{
    /// <summary>Mở file trong Excel, tính lại toàn bộ, lưu bản sao có giá trị đã tính. Trả đường dẫn bản sao.</summary>
    static string Recalculate(string path)
    {
        dynamic app = ExcelDnaUtil.Application;
        dynamic wb = app.Workbooks.Open(path, 0, true);
        try
        {
            app.CalculateFull();
            var outPath = Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + ".calc.xlsx");
            if (File.Exists(outPath)) File.Delete(outPath);
            wb.SaveCopyAs(outPath);
            return outPath;
        }
        finally { try { wb.Close(false); } catch { } }
    }

    public static string Run()
    {
        var sb = new StringBuilder();
        var work = Path.Combine(Path.GetTempPath(), "audit_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        int exams = 0, withKey = 0, problems = 0, tasks = 0;
        try
        {
            foreach (var entry in ExamLibrary.List(Session.ExamsDir()))
            {
                Exam exam;
                try { exam = Exam.Load(entry.FilePath); } catch (Exception ex) { sb.AppendLine($"[LỖI] {entry.Title}: không đọc được đề: {ex.Message}"); problems++; continue; }
                exams++;
                var key = AnswerKey.LoadFor(entry.FilePath);
                if (key == null) { sb.AppendLine($"[bỏ qua] {exam.Id}: không có file đáp án JSON (answers\\{Path.GetFileNameWithoutExtension(entry.FilePath)}.answer.json)"); continue; }
                withKey++;
                var lines = new List<string>();
                foreach (var p in exam.Projects)
                {
                    tasks += p.Tasks.Count;
                    if (p.Workbook == null || !key.Projects.TryGetValue(p.Id, out var answerSpec)) { lines.Add($"    - {p.Id}: bỏ qua (project dùng file mẫu hoặc không có đáp án)"); continue; }
                    try
                    {
                        var tpl = Path.Combine(work, $"{exam.Id}_{p.Id}_template.xlsx");
                        var ans = Path.Combine(work, $"{exam.Id}_{p.Id}_answer.xlsx");
                        WorkbookBuilder.Build(p.Workbook, tpl, p.Files);
                        WorkbookBuilder.Build(answerSpec, ans, p.Files);
                        var manual = key.Manual.TryGetValue(p.Id, out var m) ? new HashSet<string>(m) : null;
                        var items = ExamAudit.Audit(p, Recalculate(tpl), Recalculate(ans), manual);
                        foreach (var i in items.Where(x => x.Problems.Any(pr => !pr.StartsWith("("))))
                        {
                            problems++;
                            lines.Add($"    ! {p.Id}/{i.TaskId}: " + string.Join(" | ", i.Problems.Where(pr => !pr.StartsWith("("))));
                        }
                    }
                    catch (Exception ex) { problems++; lines.Add($"    ! {p.Id}: không kiểm định được: {ex.Message}"); }
                }
                sb.AppendLine((lines.Any(l => l.TrimStart().StartsWith("!")) ? "[CẦN SỬA] " : "[OK] ") + $"{exam.Id}");
                foreach (var l in lines) sb.AppendLine(l);
            }
        }
        finally { try { Directory.Delete(work, true); } catch { } }
        var head = $"KIỂM ĐỊNH TẤT CẢ ĐỀ: {exams} đề, {withKey} đề có đáp án, {tasks} task. " + (problems == 0 ? "Không có vấn đề." : $"{problems} vấn đề cần xem lại.");
        return head + "\n\n" + sb;
    }
}
