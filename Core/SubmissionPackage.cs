using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ExamEngine;

public sealed class StudentInfo
{
    public string Name { get; set; } = "";
    public string Id { get; set; } = "";
    public string ClassName { get; set; } = "";
    public bool IsEmpty => string.IsNullOrWhiteSpace(Name) && string.IsNullOrWhiteSpace(Id);
}

public sealed class SubmissionTask
{
    public string Project { get; set; } = "";
    public string Task { get; set; } = "";
    public double Earned { get; set; }
    public double Max { get; set; }
    public bool Correct { get; set; }
    public double Seconds { get; set; }
}

public sealed class SubmissionFile
{
    public string Project { get; set; } = "";
    public string Title { get; set; } = "";
    public string File { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public double Earned { get; set; }
    public double Max { get; set; }
    public bool Graded { get; set; }
}

/// <summary>Nội dung "submission.json" trong gói nộp bài: thông tin người làm, điểm, các file output và mã băm.</summary>
public sealed class SubmissionMeta
{
    public int Schema { get; set; } = 1;
    public string ExamId { get; set; } = "";
    public string ExamTitle { get; set; } = "";
    public StudentInfo Student { get; set; } = new();
    public DateTime StartedAt { get; set; }
    public DateTime FinishedAt { get; set; }
    public double ElapsedSeconds { get; set; }
    public int Score1000 { get; set; }
    public double Earned { get; set; }
    public double Max { get; set; }
    public List<SubmissionFile> Files { get; set; } = new();
    public List<SubmissionTask> Tasks { get; set; } = new();
    /// <summary>Mã băm kiểm tra gói không bị sửa tình cờ. KHÔNG phải chống gian lận: muốn chắc chắn hãy dùng "Chấm bài nộp" để chấm lại từ file output.</summary>
    public string Signature { get; set; } = "";
}

/// <summary>Đóng gói / đọc / kiểm tra / chấm lại bài nộp (bài tập).</summary>
public static class SubmissionPackage
{
    const string Salt = "ExcelPractice-submission-v1";
    public const string MetaName = "submission.json";

    static string Hex(byte[] b) => Convert.ToHexString(b).ToLowerInvariant();
    public static string FileHash(string path) { using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); return Hex(SHA256.HashData(fs)); }

    public static string Sign(SubmissionMeta m)
    {
        var parts = new List<string> { m.Schema.ToString(), m.ExamId, m.Student.Id, m.Student.Name, m.Score1000.ToString(), m.Earned.ToString("R"), m.Max.ToString("R") };
        parts.AddRange(m.Files.Select(f => f.Project + ":" + f.Sha256));
        return Hex(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("|", parts) + Salt)));
    }

    /// <summary>Ghi gói .zip: submission.json, report.html và các file output (sourcePaths song song với meta.Files).</summary>
    public static void Write(string zipPath, SubmissionMeta meta, IReadOnlyList<string> sourcePaths, string reportHtml)
    {
        if (sourcePaths.Count != meta.Files.Count) throw new ArgumentException("sourcePaths phải song song với meta.Files");
        for (int i = 0; i < meta.Files.Count; i++) meta.Files[i].Sha256 = FileHash(sourcePaths[i]);
        meta.Signature = Sign(meta);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(zipPath))!);
        if (File.Exists(zipPath)) File.Delete(zipPath);
        using var fs = File.Create(zipPath);
        using var z = new ZipArchive(fs, ZipArchiveMode.Create);
        for (int i = 0; i < meta.Files.Count; i++)
        {
            var e = z.CreateEntry(meta.Files[i].File, CompressionLevel.Optimal);
            using var es = e.Open();
            using var src = new FileStream(sourcePaths[i], FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            src.CopyTo(es);
        }
        void Text(string name, string content)
        {
            var e = z.CreateEntry(name, CompressionLevel.Optimal);
            using var w = new StreamWriter(e.Open(), new UTF8Encoding(false));
            w.Write(content);
        }
        Text(MetaName, JsonSerializer.Serialize(meta, ExamJson.Write));
        Text("report.html", reportHtml);
    }

    /// <summary>Giải nén gói vào extractDir, đọc submission.json và liệt kê các vấn đề toàn vẹn (chữ ký, mã băm, thiếu file).</summary>
    public static SubmissionMeta Read(string zipPath, string extractDir, out List<string> issues)
    {
        issues = new List<string>();
        Directory.CreateDirectory(extractDir);
        using (var z = ZipFile.OpenRead(zipPath))
            foreach (var e in z.Entries)
            {
                if (string.IsNullOrEmpty(e.Name)) continue;
                var name = Path.GetFileName(e.FullName);                      // chặn đường dẫn lạ (zip-slip)
                e.ExtractToFile(Path.Combine(extractDir, name), true);
            }
        var metaPath = Path.Combine(extractDir, MetaName);
        if (!File.Exists(metaPath)) throw new InvalidDataException("Không phải gói nộp bài (thiếu submission.json).");
        var meta = JsonSerializer.Deserialize<SubmissionMeta>(File.ReadAllText(metaPath), ExamJson.Read) ?? throw new InvalidDataException("submission.json không đọc được.");
        if (!string.Equals(Sign(meta), meta.Signature, StringComparison.OrdinalIgnoreCase)) issues.Add("Chữ ký không khớp: submission.json (điểm/thông tin) hoặc mã băm file đã bị sửa.");
        foreach (var f in meta.Files)
        {
            var p = Path.Combine(extractDir, Path.GetFileName(f.File));
            if (!File.Exists(p)) { issues.Add($"Thiếu file output của project '{f.Project}': {f.File}"); continue; }
            if (!string.Equals(FileHash(p), f.Sha256, StringComparison.OrdinalIgnoreCase)) issues.Add($"File output đã bị thay đổi sau khi nộp: {f.File}");
        }
        return meta;
    }

    /// <summary>Chấm lại các file output bằng đúng bộ check của đề rồi so với điểm đã nộp.</summary>
    public static string Regrade(Exam exam, SubmissionMeta meta, string extractDir, IReadOnlyList<string> integrityIssues)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"BÀI NỘP: {meta.ExamTitle}  ({meta.ExamId})");
        sb.AppendLine($"Người làm: {meta.Student.Name}   MSSV/ID: {meta.Student.Id}   Lớp: {meta.Student.ClassName}");
        sb.AppendLine($"Nộp lúc: {meta.FinishedAt:dd/MM/yyyy HH:mm}   Thời gian làm: {TimeSpan.FromSeconds(meta.ElapsedSeconds):hh\\:mm\\:ss}");
        sb.AppendLine();
        sb.AppendLine(integrityIssues.Count == 0 ? "Toàn vẹn: OK (chữ ký và mã băm file khớp)." : "TOÀN VẸN: CÓ VẤN ĐỀ");
        foreach (var i in integrityIssues) sb.AppendLine("  - " + i);
        sb.AppendLine();

        var result = new ExamResult();
        foreach (var p in exam.Projects)
        {
            var f = meta.Files.FirstOrDefault(x => x.Project == p.Id);
            ProjectResult pr;
            if (f == null || !File.Exists(Path.Combine(extractDir, Path.GetFileName(f.File))))
            {
                pr = Grader.Ungraded(p);
                sb.AppendLine($"Project '{p.Title}': không có file output -> 0 điểm");
            }
            else
            {
                pr = Grader.GradeProject(Path.Combine(extractDir, Path.GetFileName(f.File)), p);
                sb.AppendLine($"Project '{p.Title}': chấm lại {pr.Earned}/{pr.Max}   (người nộp báo {f.Earned}/{f.Max})");
                foreach (var t in pr.Tasks)
                {
                    var claimed = meta.Tasks.FirstOrDefault(x => x.Project == p.Id && x.Task == t.Task.Id);
                    var diff = claimed != null && Math.Abs(claimed.Earned - t.Earned) > 1e-6 ? $"   <- LỆCH (báo {claimed.Earned})" : "";
                    sb.AppendLine($"    {(t.FullyCorrect ? "đúng " : "sai  ")} {t.Task.Id}: {t.Earned}/{t.Max}{diff}");
                }
            }
            result.Projects.Add(pr);
        }
        sb.AppendLine();
        sb.AppendLine($"ĐIỂM CHẤM LẠI: {result.Score1000} / 1000   ({result.Earned}/{result.Max} điểm thành phần)");
        sb.AppendLine($"ĐIỂM NGƯỜI NỘP BÁO: {meta.Score1000} / 1000");
        sb.AppendLine(result.Score1000 == meta.Score1000 ? "=> KHỚP." : "=> KHÔNG KHỚP: hãy dùng điểm chấm lại.");
        sb.AppendLine();
        sb.AppendLine("Lưu ý: check chấm bằng ảnh (imageMatch) cần Excel dựng ảnh nên không chấm lại được ở đây và được tính là chưa đạt.");
        return sb.ToString();
    }
}
