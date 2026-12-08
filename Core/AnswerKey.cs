using System.Text.Json;

namespace ExamEngine;

/// <summary>
/// Đáp án của một đề (tuỳ chọn): với mỗi project, trạng thái workbook SAU KHI làm đúng mọi task, mô tả bằng WorkbookSpec.
/// File nằm ở thư mục "answers" cạnh file đề: answers/&lt;tên-đề&gt;.answer.json. Dùng để tự kiểm định đề (file mẫu phải không đạt, đáp án phải đạt trọn điểm).
/// </summary>
public sealed class AnswerKey
{
    public string ExamId { get; set; } = "";
    public Dictionary<string, WorkbookSpec> Projects { get; set; } = new();
    /// <summary>Task không có đáp án tự động (vd tạo PivotTable): chỉ kiểm tra file mẫu chưa đạt, không đòi đáp án đạt.</summary>
    public Dictionary<string, List<string>> Manual { get; set; } = new();

    public static string PathFor(string examJsonPath)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(examJsonPath))!;
        return Path.Combine(dir, "answers", Path.GetFileNameWithoutExtension(examJsonPath) + ".answer.json");
    }

    public static AnswerKey? LoadFor(string examJsonPath)
    {
        var p = PathFor(examJsonPath);
        return File.Exists(p) ? JsonSerializer.Deserialize<AnswerKey>(File.ReadAllText(p), ExamJson.Read) : null;
    }
}
