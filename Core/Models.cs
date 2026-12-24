using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ExamEngine;

public class Exam
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    /// <summary>excel | word | powerpoint (mặc định excel để tương thích đề cũ).</summary>
    public string App { get; set; } = "excel";
    public int DurationMinutes { get; set; } = 50;
    /// <summary>Mức đạt trên thang 1000 (mặc định 700 chuẩn MOS/GMetrix).</summary>
    public int PassingScore { get; set; } = 700;
    public List<ProjectDef> Projects { get; set; } = new();
    /// <summary>Bản dịch tiêu đề theo ngôn ngữ ("en", "vi"...).</summary>
    public Dictionary<string, ExamText>? I18n { get; set; }

    public static Exam Load(string path) => JsonSerializer.Deserialize<Exam>(File.ReadAllText(path), ExamJson.Read)!;

    /// <summary>Ghi đề ra file .json (UTF-8, có thụt lề).</summary>
    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, ExamJson.Write), new UTF8Encoding(false));
}

/// <summary>Tuỳ chọn JSON dùng chung cho đề và dữ liệu workbook.</summary>
public static class ExamJson
{
    public static readonly JsonSerializerOptions Read = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    public static readonly JsonSerializerOptions Write = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
}

/// <summary>Mô tả nội dung file Excel mẫu ngay trong JSON để hệ thống tự dựng file .xlsx (không cần file đính kèm).</summary>
public class ExamText { public string? Title { get; set; } }
public class ProjectText { public string? Title { get; set; } public string? Overview { get; set; } }
public class TaskText
{
    public string? Text { get; set; }
    public string? Solution { get; set; }
    public SolutionDetail? SolutionDetail { get; set; }
    public List<string>? Hints { get; set; }
}

/// <summary>Lời giải chi tiết có cấu trúc (Vấn đề 10.2): từng bước đánh số, phím tắt, lưu ý, lỗi thường gặp, trạng thái kiểm chứng.</summary>
public class SolutionDetail
{
    public List<string> Steps { get; set; } = new();
    public string? Notes { get; set; }
    public List<string>? CommonMistakes { get; set; }
    public List<string>? Shortcuts { get; set; }
    public List<string>? MediaRefs { get; set; }
    public bool? Verified { get; set; }
}

public class WorkbookSpec
{
    public List<SheetSpec> Sheets { get; set; } = new();
    /// <summary>Defined names của workbook (hoặc của một sheet nếu có Scope).</summary>
    public List<NameSpec>? Names { get; set; }
    /// <summary>Document properties (File > Info): title, author...</summary>
    public PropsSpec? Properties { get; set; }
    public string ToJson() => JsonSerializer.Serialize(this, ExamJson.Write);
    public static WorkbookSpec FromJson(string json) => JsonSerializer.Deserialize<WorkbookSpec>(json, ExamJson.Read) ?? new WorkbookSpec();
}

public class SheetSpec
{
    public string Name { get; set; } = "Sheet1";
    /// <summary>Các khối dữ liệu: mỗi khối bắt đầu ở ô "At", mỗi phần tử Rows là một hàng. Chuỗi bắt đầu bằng "=" là công thức.</summary>
    public List<BlockSpec> Blocks { get; set; } = new();
    public Dictionary<string, double>? ColumnWidths { get; set; }
    public List<StyleSpec>? Styles { get; set; }
    public string? TabColor { get; set; }              // RRGGBB
    public bool? Hidden { get; set; }                  // ẩn sheet
    public int? FreezeRows { get; set; }
    public int? FreezeColumns { get; set; }
    public List<TableSpec>? Tables { get; set; }       // Excel Table có sẵn trong file mẫu

    // ---- đối tượng và thiết lập nâng cao (do WorkbookDecorator ghi trực tiếp vào XML của file) ----
    public Dictionary<string, double>? RowHeights { get; set; }   // {"3": 24}
    public List<int>? HiddenRows { get; set; }
    public List<string>? HiddenColumns { get; set; }              // ["E"]
    public List<OutlineSpec>? OutlineRows { get; set; }           // [{"range":"5:7","level":1}]
    public List<OutlineSpec>? OutlineColumns { get; set; }        // [{"range":"C:E"}]
    public int? Zoom { get; set; }
    public bool? ShowGridlines { get; set; }
    public bool? ShowFormulas { get; set; }
    public bool? Protect { get; set; }                            // bảo vệ sheet (không mật khẩu)
    public List<ProtectedRangeSpec>? ProtectedRanges { get; set; }
    public List<ConditionalSpec>? ConditionalFormats { get; set; }
    public List<ValidationSpec>? Validations { get; set; }
    public List<HyperlinkSpec>? Hyperlinks { get; set; }
    public List<CommentSpec>? Comments { get; set; }              // Note (ghi chú)
    public PageSpec? Page { get; set; }
    public List<ChartSpec>? Charts { get; set; }
    public List<ImageSpec>? Images { get; set; }
}

public class NameSpec { public string Name { get; set; } = ""; public string Ref { get; set; } = ""; public string? Scope { get; set; } }
public class PropsSpec { public string? Title { get; set; } public string? Subject { get; set; } public string? Author { get; set; } public string? Keywords { get; set; } public string? Category { get; set; } public string? Comments { get; set; } public string? Company { get; set; } }
public class OutlineSpec { public string Range { get; set; } = ""; public int Level { get; set; } = 1; }
public class ProtectedRangeSpec { public string Name { get; set; } = "Range1"; public string Range { get; set; } = "A1"; }

public class ConditionalSpec
{
    public string Range { get; set; } = "A1";
    /// <summary>cellIs | expression | containsText | duplicateValues | uniqueValues | top10 | aboveAverage | belowAverage | dataBar | colorScale | iconSet</summary>
    public string Type { get; set; } = "cellIs";
    public string? Operator { get; set; }              // cellIs: greaterThan, lessThan, equal, notEqual, greaterThanOrEqual, lessThanOrEqual, between, notBetween
    public string? Formula { get; set; }               // cellIs / expression (không có dấu =)
    public string? Formula2 { get; set; }              // between
    public string? Text { get; set; }                  // containsText
    public int? Rank { get; set; }                     // top10
    public bool? Bottom { get; set; }
    public bool? Percent { get; set; }
    public string? Fill { get; set; }                  // RRGGBB
    public string? FontColor { get; set; }
    public bool? Bold { get; set; }
    public string? IconSet { get; set; }               // vd 3TrafficLights1
    public List<string>? Colors { get; set; }          // colorScale (2 hoặc 3 màu) / dataBar (1 màu)
}

public class ValidationSpec
{
    public string Range { get; set; } = "A1";
    /// <summary>whole | decimal | list | date | time | textLength | custom</summary>
    public string Type { get; set; } = "whole";
    public string? Operator { get; set; }              // between (mặc định), notBetween, equal, ... 
    public string? Formula1 { get; set; }              // list: "Yes,No" hoặc tham chiếu =$F$4:$F$6
    public string? Formula2 { get; set; }
    public bool? AllowBlank { get; set; }
    public string? PromptTitle { get; set; }
    public string? Prompt { get; set; }
    public string? ErrorTitle { get; set; }
    public string? Error { get; set; }
    public string? ErrorStyle { get; set; }            // stop | warning | information
}

public class HyperlinkSpec { public string Cell { get; set; } = "A1"; public string? Url { get; set; } public string? Location { get; set; } public string? Display { get; set; } public string? Tooltip { get; set; } }
public class CommentSpec { public string Cell { get; set; } = "A1"; public string Text { get; set; } = ""; public string? Author { get; set; }}

public class PageSpec
{
    public string? Orientation { get; set; }           // portrait | landscape
    public string? PaperSize { get; set; }             // letter | a4 | legal | a3 | executive
    public int? Scale { get; set; }
    public int? FitToWidth { get; set; }
    public int? FitToHeight { get; set; }              // 0 = tự động
    public string? Margins { get; set; }               // normal | wide | narrow
    public string? PrintArea { get; set; }             // vd A1:F20
    public string? TitleRows { get; set; }             // vd 1:2
    public string? TitleColumns { get; set; }          // vd A:B
    public string? Header { get; set; }                // chữ giữa (hoặc chuỗi có mã &L &C &R)
    public string? Footer { get; set; }                // vd "Page &P of &N"
    public bool? CenterHorizontally { get; set; }
    public bool? CenterVertically { get; set; }
    public bool? Gridlines { get; set; }
}

public class SeriesSpec
{
    public string? Name { get; set; }                  // ô tham chiếu (vd B3) hoặc chữ
    public string Values { get; set; } = "";           // vd Data!B4:B13
    public string? Categories { get; set; }
    public string? Type { get; set; }                  // combo: column | line
    public bool? Secondary { get; set; }               // trục phụ
    public string? Color { get; set; }
}

public class ChartSpec
{
    /// <summary>column | bar | line | pie | doughnut | area | scatter</summary>
    public string Type { get; set; } = "column";
    public string? Grouping { get; set; }              // clustered (mặc định) | stacked | percentStacked
    public string? Title { get; set; }
    public string? Range { get; set; }                 // vd A3:D13 hoặc Data!A3:D13 (hàng đầu = tên series, cột đầu = nhãn)
    public bool? SeriesInRows { get; set; }
    public bool? Header { get; set; }                  // mặc định true
    public bool? FirstColumnAsCategories { get; set; } // mặc định true
    public List<SeriesSpec>? Series { get; set; }      // tự khai báo series (thay cho Range), dùng cho combo / trục phụ
    public string Position { get; set; } = "H2";       // ô góc trên trái
    public int? Cols { get; set; }                     // rộng (số cột, mặc định 8)
    public int? Rows { get; set; }                     // cao (số hàng, mặc định 15)
    public string? Legend { get; set; }                // bottom (mặc định) | right | top | left | none
    public bool? DataLabels { get; set; }
    public string? XTitle { get; set; }
    public string? YTitle { get; set; }
    public string? NumberFormat { get; set; }          // trục giá trị
    public bool? Trendline { get; set; }
    public string? AltText { get; set; }
    public List<string>? Colors { get; set; }
}

public class ImageSpec { public string Cell { get; set; } = "A1"; public string File { get; set; } = ""; public int? Width { get; set; } public int? Height { get; set; } public string? AltText { get; set; } }

public class TableSpec
{
    public string Name { get; set; } = "Table1";
    public string Range { get; set; } = "A1:B2";       // gồm cả hàng tiêu đề
    public string? Style { get; set; }                 // vd TableStyleMedium2
}

public class FileSpec
{
    /// <summary>Tệp đính kèm của project (vd Accessories.csv) - được ghi vào thư mục ExcelPracticeFiles khi bắt đầu bài thi.</summary>
    public string Name { get; set; } = "";
    public string? Text { get; set; }                  // nội dung văn bản (csv, txt...)
    public string? Base64 { get; set; }                // nội dung nhị phân
}

public class BlockSpec
{
    public string At { get; set; } = "A1";
    public List<List<JsonElement>> Rows { get; set; } = new();
}

public class StyleSpec
{
    public string Range { get; set; } = "A1";
    public bool? Bold { get; set; }
    public bool? Italic { get; set; }
    public double? FontSize { get; set; }
    public string? FontColor { get; set; }     // RRGGBB
    public string? Fill { get; set; }          // RRGGBB
    public string? NumberFormat { get; set; }
    public string? Align { get; set; }         // Left | Center | Right
    public bool? Wrap { get; set; }
    public bool? Border { get; set; }
    public bool? Merge { get; set; }
    public bool? Underline { get; set; }
    public string? FontName { get; set; }
    public string? VAlign { get; set; }        // Top | Center | Bottom
    public int? Indent { get; set; }
    public int? Rotation { get; set; }
    public bool? Locked { get; set; }          // false = mở khóa ô (dùng cùng bảo vệ sheet)
}

/// <summary>Một project = một workbook mẫu + nhiều task (như "Project 1/7" của GMetrix).</summary>
public class ProjectDef
{
    /// <summary>Nếu có, hệ thống tự dựng file .xlsx mẫu từ đây (không cần Template).</summary>
    public WorkbookSpec? Workbook { get; set; }
    /// <summary>Tệp đính kèm (csv/txt/...) để các task như "import file" có dữ liệu thật.</summary>
    public List<FileSpec>? Files { get; set; }
    public Dictionary<string, ProjectText>? I18n { get; set; }
    /// <summary>(chạy) thư mục chứa file đề gốc - dùng khi project được ghép vào đề ôn tập.</summary>
    [JsonIgnore] public string? BaseDir { get; set; }
    /// <summary>(chạy) Id của đề gốc - dùng để ghi thống kê.</summary>
    [JsonIgnore] public string? SourceExamId { get; set; }
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Template { get; set; } = "";          // tên file .xlsx mẫu, nằm cạnh file đề
    public string Overview { get; set; } = "";
    public List<TaskDef> Tasks { get; set; } = new();
}

/// <summary>Mã mục tiêu chuẩn hóa theo Microsoft Skills Measured (MO-210 / MO-110 / MO-310).</summary>
public class ObjectiveSpec
{
    public string App { get; set; } = "excel";
    public string ExamCode { get; set; } = "MO-210";
    public string Domain { get; set; } = "";
    public string ObjectiveId { get; set; } = "";
    public string Name { get; set; } = "";
}

/// <summary>Đọc được cả "objective" dạng chuỗi cũ lẫn object chuẩn hóa mới mà không làm hỏng đề cũ.</summary>
public sealed class FlexibleObjectiveConverter : JsonConverter<string?>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        if (reader.TokenType == JsonTokenType.String) return reader.GetString();
        if (reader.TokenType == JsonTokenType.StartObject)
        {
            using var doc = JsonDocument.ParseValue(ref reader);
            var root = doc.RootElement;
            var id = root.TryGetProperty("objectiveId", out var pId) ? pId.GetString() : null;
            var name = root.TryGetProperty("name", out var pName) ? pName.GetString() : null;
            var domain = root.TryGetProperty("domain", out var pDom) ? pDom.GetString() : null;
            if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(name)) return $"{id} | {name}";
            return id ?? name ?? domain;
        }
        return null;
    }

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
    {
        if (value == null) writer.WriteNullValue();
        else writer.WriteStringValue(value);
    }
}

public class TaskDef
{
    public string Id { get; set; } = "";
    public string Text { get; set; } = "";
    public string? Solution { get; set; }               // lời giải từng bước dạng chuỗi (tương thích đề cũ)
    public SolutionDetail? SolutionDetail { get; set; } // lời giải có cấu trúc mới (steps, shortcuts, commonMistakes...)
    /// <summary>Trả về lời giải có cấu trúc; nếu đề cũ chỉ có chuỗi Solution thì bọc thành 1 bước.</summary>
    public SolutionDetail GetStructuredSolution(bool english = false)
    {
        if (english && I18n != null && I18n.TryGetValue("en", out var en))
        {
            if (en.SolutionDetail is { Steps.Count: > 0 }) return en.SolutionDetail;
            if (!string.IsNullOrWhiteSpace(en.Solution))
                return new SolutionDetail { Steps = SplitSteps(en.Solution) };
        }
        if (SolutionDetail is { Steps.Count: > 0 }) return SolutionDetail;
        if (!string.IsNullOrWhiteSpace(Solution))
            return new SolutionDetail { Steps = SplitSteps(Solution) };
        return new SolutionDetail();
    }

    private static List<string> SplitSteps(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)
            .ToList();
        return lines.Count > 0 ? lines : new List<string> { text.Trim() };
    }
    /// <summary>Nhóm kỹ năng: đọc được cả chuỗi cũ ("MO-210 | ...") lẫn object chuẩn hóa {app, domain, objectiveId, name}.</summary>
    [JsonConverter(typeof(FlexibleObjectiveConverter))]
    public string? Objective { get; set; }
    /// <summary>Thông tin mục tiêu chuẩn hóa tùy chọn (nếu đề ghi tách trường).</summary>
    public ObjectiveSpec? ObjectiveSpec { get; set; }
    /// <summary>Gợi ý nhiều mức: [0] nhắc nhẹ, [1] chỉ đường (mức 3 là lời giải).</summary>
    public List<string>? Hints { get; set; }
    /// <summary>Tên các tệp ảnh/GIF (trong tệp đính kèm của project) cho nút "Show me how".</summary>
    public List<string>? Media { get; set; }
    public Dictionary<string, TaskText>? I18n { get; set; }
    public List<CheckDef> Checks { get; set; } = new();
}

/// <summary>Một điều kiện chấm. Các trường tuỳ theo Type.</summary>
public class CheckDef
{
    public string Type { get; set; } = "";
    public string? Sheet { get; set; }
    public string? Cell { get; set; }
    public string? Range { get; set; }
    public string? Expected { get; set; }               // giá trị / công thức / tên style mong đợi
    public List<string>? Accept { get; set; }           // nhiều đáp án chấp nhận
    public string? Color { get; set; }                  // RRGGBB
    public string? Format { get; set; }                 // number format
    public string? ChartType { get; set; }              // column | bar | line | pie | scatter
    public string? Property { get; set; }               // tên thuộc tính cần kiểm tra (cho các checker dạng *Property)
    public string? Value { get; set; }                  // giá trị mong đợi của Property ("false" = phải KHÔNG có)
    public string? Target { get; set; }                 // chọn đối tượng: tên table / PivotTable / tiêu đề hoặc số thứ tự chart...
    public double Tolerance { get; set; } = 1e-6;
    public double Points { get; set; } = 1;
    public string? Hint { get; set; }
    /// <summary>Tên hiển thị dễ hiểu tách khỏi mã kỹ thuật Type (VI / EN).</summary>
    public string? LabelVi { get; set; }
    public string? LabelEn { get; set; }
    /// <summary>Check con của anyOf (đúng một trong nhiều cách) / allOf (phải đúng tất cả).</summary>
    public List<CheckDef>? Checks { get; set; }

    /// <summary>Điểm tối đa của check: anyOf = điểm cao nhất trong các cách; còn lại = Points.</summary>
    [JsonIgnore]
    public double MaxPoints =>
        Type == "anyOf" && Checks is { Count: > 0 } ? Checks.Max(k => k.MaxPoints) : Points;
}

public record CheckResult(CheckDef Def, bool Passed, string Message, double? Earned = null)
{
    /// <summary>Điểm nhận được (anyOf có thể nhận điểm của cách đúng; mặc định là điểm của check nếu đúng).</summary>
    public double Score => Earned ?? (Passed ? Def.MaxPoints : 0);
}

public class TaskResult
{
    public TaskDef Task { get; init; } = null!;
    public List<CheckResult> Checks { get; init; } = new();
    public double Earned => Checks.Sum(c => c.Score);
    public double Max => Checks.Sum(c => c.Def.MaxPoints);
    public bool FullyCorrect => Checks.Count > 0 && Checks.All(c => c.Passed);
}

public class ProjectResult
{
    public ProjectDef Project { get; init; } = null!;
    public List<TaskResult> Tasks { get; init; } = new();
    public bool Graded { get; init; } = true;
    public double Earned => Tasks.Sum(t => t.Earned);
    public double Max => Tasks.Sum(t => t.Max);
}

public class ExamResult
{
    public List<ProjectResult> Projects { get; init; } = new();
    public double Earned => Projects.Sum(p => p.Earned);
    public double Max => Projects.Sum(p => p.Max);
    public int Score1000 => Max == 0 ? 0 : (int)Math.Round(Earned / Max * 1000);   // thang 1000 kiểu MOS/GMetrix
}
