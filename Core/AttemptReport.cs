namespace ExamEngine;

/// <summary>
/// Hợp đồng dữ liệu báo cáo kết quả dùng chung giữa MosPractice.Desktop, Backend và Web (/ket-qua/&lt;attemptId&gt;).
/// </summary>
public sealed class AttemptReportData
{
    public string AttemptId { get; set; } = "";
    public string ExamId { get; set; } = "";
    public string ExamTitle { get; set; } = "";
    public string App { get; set; } = "excel";
    public string ExamCode { get; set; } = "MO-210";
    public string Mode { get; set; } = "training";
    public DateTime SubmittedAt { get; set; } = DateTime.Now;
    public int AttemptNumber { get; set; } = 1;
    public int Score1000 { get; set; }
    public int PassingScore { get; set; } = 700;
    public bool Passed => Score1000 >= PassingScore;
    public int? PreviousScore1000 { get; set; }
    public int ElapsedSeconds { get; set; }
    public int DurationMinutes { get; set; } = 50;
    public int CorrectCount { get; set; }
    public int IncorrectCount { get; set; }
    public int SkippedCount { get; set; }
    public int FlaggedCount { get; set; }
    public int HintsUsed { get; set; }
    public bool HideSolutions { get; set; }
    public string SyncNote { get; set; } = "";
    public string WebReportUrl { get; set; } = "";
    public List<ObjectiveReportItem> Objectives { get; set; } = new();
    public List<TaskReportItem> Tasks { get; set; } = new();
    public List<ObjectiveReportItem> NextObjectives { get; set; } = new();
}

public sealed class ObjectiveReportItem
{
    public string ObjectiveId { get; set; } = "";
    public string Domain { get; set; } = "";
    public string NameVi { get; set; } = "";
    public string NameEn { get; set; } = "";
    public int CorrectTasks { get; set; }
    public int TotalTasks { get; set; }
    public double Earned { get; set; }
    public double Max { get; set; }
    public int Percent => Max > 0 ? (int)Math.Round(Earned / Max * 100.0) : 0;
    public string StatusLabel => TotalTasks == 0 ? "Chưa làm" : Percent >= 80 ? "Vững" : Percent >= 60 ? "Cần ôn" : "Yếu";
}

public sealed class TaskReportItem
{
    public int GlobalIndex { get; set; }
    public string ProjectId { get; set; } = "";
    public string ProjectTitle { get; set; } = "";
    public string TaskId { get; set; } = "";
    public string ObjectiveId { get; set; } = "";
    public string Prompt { get; set; } = "";
    public bool Passed { get; set; }
    public bool Skipped { get; set; }
    public bool Flagged { get; set; }
    public double Earned { get; set; }
    public double Max { get; set; }
    public int TimeSpentSeconds { get; set; }
    public List<CriterionReportItem> Criteria { get; set; } = new();
    public SolutionDetail Solution { get; set; } = new();
}

public sealed class CriterionReportItem
{
    public string Label { get; set; } = "";
    public bool Passed { get; set; }
    public string Detail { get; set; } = "";
    public double Earned { get; set; }
    public double Max { get; set; }
}

public static class ReportHumanizer
{
    public static string FriendlyCriterionLabel(CheckDef def, bool english = false)
    {
        if (english && !string.IsNullOrWhiteSpace(def.LabelEn)) return def.LabelEn!;
        if (!english && !string.IsNullOrWhiteSpace(def.LabelVi)) return def.LabelVi!;
        var loc = !string.IsNullOrWhiteSpace(def.Sheet) && !string.IsNullOrWhiteSpace(def.Cell)
            ? $" ({def.Sheet}!{def.Cell})"
            : !string.IsNullOrWhiteSpace(def.Range) ? $" ({def.Range})" : "";
        return (def.Type ?? "").ToLowerInvariant() switch
        {
            "cellvalue" => english ? $"Cell value{loc}" : $"Giá trị ô{loc}",
            "formulauses" => english ? $"Formula uses {def.Expected}{loc}" : $"Công thức dùng hàm {def.Expected}{loc}",
            "mergedrange" => english ? $"Merged cells{loc}" : $"Gộp ô{loc}",
            "fontbold" => english ? $"Bold font{loc}" : $"Chữ in đậm{loc}",
            "freezerows" => english ? "Freeze panes (rows)" : "Cố định dòng tiêu đề (Freeze Panes)",
            "tableexists" => english ? $"Excel Table {def.Target ?? def.Expected}" : $"Bảng dữ liệu Excel {def.Target ?? def.Expected}",
            "wordparagraphstyle" => english ? $"Paragraph style ({def.Expected})" : $"Kiểu đoạn văn ({def.Expected})",
            "wordpagesetup" => english ? $"Page setup ({def.Property})" : $"Thiết lập trang ({def.Property})",
            "wordtableexists" => english ? "Word table structure" : "Bảng biểu trong Word",
            "wordtocexists" => english ? "Table of Contents" : "Mục lục tự động (Table of Contents)",
            "wordtrackchanges" => english ? "Track Changes enabled" : "Bật theo dõi thay đổi (Track Changes)",
            "worddocumentproperty" => english ? $"Document property ({def.Property})" : $"Thuộc tính tài liệu ({def.Property})",
            "pptslidesize" => english ? $"Slide size ({def.Expected})" : $"Kích thước trang chiếu ({def.Expected})",
            "pptslidecount" => english ? "Slide count" : "Số lượng slide",
            "pptslidetext" => english ? "Slide text content" : "Nội dung văn bản trên slide",
            "pptslidehidden" => english ? "Hidden slide status" : "Trạng thái ẩn slide",
            "ppttransition" => english ? $"Slide transition ({def.Expected})" : $"Hiệu ứng chuyển cảnh ({def.Expected})",
            "pptanimation" => english ? "Object animation" : "Hiệu ứng hoạt ảnh đối tượng",
            "pptnotescontains" => english ? "Speaker notes content" : "Ghi chú thuyết trình (Speaker Notes)",
            _ => string.IsNullOrWhiteSpace(def.Hint) ? (def.Type ?? "Tiêu chí") : def.Hint!
        };
    }

    public static string FriendlyDetail(CheckResult cr, bool english = false)
    {
        if (!string.IsNullOrWhiteSpace(cr.Message)) return cr.Message;
        if (cr.Passed) return english ? "Meets requirement" : "Đạt yêu cầu";
        if (!string.IsNullOrWhiteSpace(cr.Def.Expected))
            return english ? $"Expected: {cr.Def.Expected}" : $"Yêu cầu: {cr.Def.Expected}";
        return english ? "Not met yet" : "Chưa đạt yêu cầu";
    }
}
