using System.IO.Compression;
using System.Text.Json;
using ExamEngine;

namespace MosPractice.Desktop;

public sealed record LoadedExamPackage(
    Exam Exam,
    string BaseDir,
    string AppKind,
    string Mode,
    string AttemptId,
    string ServerUrl);

/// <summary>
/// Unified package loader for .mospractice (v2 ZIP), .expractice (legacy ZIP), and .json exams.
/// Enforces ZIP integrity, max uncompressed size (50 MB), Zip-Slip traversal blocking, and helpful error messages for raw Office files.
/// </summary>
public static class MosPackageLoader
{
    private const long MaxTotalUncompressedBytes = 50L * 1024 * 1024;

    public static LoadedExamPackage Load(string filePath, string fallbackMode = "training")
    {
        var full = Path.GetFullPath(filePath);
        if (!File.Exists(full))
            throw new FileNotFoundException($"Không tìm thấy tệp đề: {full}");

        var ext = Path.GetExtension(full).ToLowerInvariant();
        if (ext is ".xlsx" or ".xls" or ".xlsm" or ".docx" or ".doc" or ".pptx" or ".ppt")
        {
            throw new InvalidOperationException(
                $"Tệp \"{Path.GetFileName(full)}\" là tài liệu Office thô ({ext}), không phải gói đề MosPractice.\n\n" +
                "Hãy tải gói bài có đuôi .mospractice (hoặc .json) từ trang web MosPractice, hoặc đăng nhập để mở trực tiếp từ mục 'Bài của tôi'.");
        }

        if (ext == ".json")
        {
            var exam = Exam.Load(full);
            var app = Grader.NormalizeApp(exam.App, exam.Projects.FirstOrDefault()?.Template);
            return new LoadedExamPackage(exam, Path.GetDirectoryName(full) ?? "", app, fallbackMode, "", "");
        }

        if (ext is ".mospractice" or ".expractice" or ".zip")
        {
            var extractRoot = Path.Combine(Path.GetTempPath(), "MosPracticePkg", Guid.NewGuid().ToString("N")[..10]);
            Directory.CreateDirectory(extractRoot);
            var rootWithSep = extractRoot.EndsWith(Path.DirectorySeparatorChar) ? extractRoot : extractRoot + Path.DirectorySeparatorChar;

            long totalBytes = 0;
            using (var zip = ZipFile.OpenRead(full))
            {
                foreach (var entry in zip.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name)) continue; // directory entry
                    totalBytes += entry.Length;
                    if (totalBytes > MaxTotalUncompressedBytes)
                        throw new InvalidDataException("Gói đề vượt quá giới hạn dung lượng an toàn (50 MB).");

                    var destPath = Path.GetFullPath(Path.Combine(extractRoot, entry.FullName));
                    if (!destPath.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Gói đề không hợp lệ (phát hiện đường dẫn thoát thư mục làm việc).");

                    Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
                    entry.ExtractToFile(destPath, overwrite: true);
                }
            }

            var examJsonPath = Path.Combine(extractRoot, "exam.json");
            if (!File.Exists(examJsonPath))
                examJsonPath = Directory.GetFiles(extractRoot, "*.json", SearchOption.AllDirectories)
                    .FirstOrDefault(f => !Path.GetFileName(f).Equals("manifest.json", StringComparison.OrdinalIgnoreCase)
                                      && !Path.GetFileName(f).Equals("metadata.json", StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidDataException("Gói .mospractice không chứa tệp exam.json hợp lệ.");

            string mode = fallbackMode;
            string attemptId = "";
            string serverUrl = "";
            string manifestApp = "";
            var manifestPath = Path.Combine(extractRoot, "manifest.json");
            if (File.Exists(manifestPath))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
                    var r = doc.RootElement;
                    if (r.TryGetProperty("mode", out var mp) && !string.IsNullOrWhiteSpace(mp.GetString())) mode = mp.GetString()!;
                    if (r.TryGetProperty("attemptId", out var ap)) attemptId = ap.GetString() ?? "";
                    if (r.TryGetProperty("serverUrl", out var sp)) serverUrl = sp.GetString() ?? "";
                    if (r.TryGetProperty("app", out var appProp)) manifestApp = appProp.GetString() ?? "";
                }
                catch { }
            }

            var exam = Exam.Load(examJsonPath);
            var app = Grader.NormalizeApp(string.IsNullOrWhiteSpace(manifestApp) ? exam.App : manifestApp, exam.Projects.FirstOrDefault()?.Template);
            return new LoadedExamPackage(exam, extractRoot, app, mode, attemptId, serverUrl);
        }

        throw new InvalidOperationException($"Định dạng tệp '{ext}' không được hỗ trợ. Vui lòng chọn tệp .mospractice, .expractice hoặc .json.");
    }
}
