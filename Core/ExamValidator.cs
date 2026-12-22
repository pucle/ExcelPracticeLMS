using System.Text.RegularExpressions;

namespace ExamEngine;

public static class ExamValidator
{
    static readonly HashSet<string> AlignNames = new(StringComparer.OrdinalIgnoreCase) { "General", "Left", "Center", "Right", "Fill", "Justify", "CenterContinuous", "Distributed" };
    static bool ValidAlign(string? v) => v != null && AlignNames.Contains(v.Trim());

    /// <summary>Kiểm tra đề. baseDir != null thì kiểm tra thêm file mẫu có tồn tại không. Trả về danh sách lỗi (rỗng = hợp lệ).</summary>
    public static List<string> Validate(Exam exam, string? baseDir)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(exam.Id)) errors.Add("Exam: thiếu Id.");
        else if (exam.Id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) errors.Add("Exam: Id chứa ký tự không hợp lệ cho tên file.");
        if (string.IsNullOrWhiteSpace(exam.Title)) errors.Add("Exam: thiếu tiêu đề.");
        if (exam.DurationMinutes <= 0) errors.Add("Exam: thời gian phải > 0 phút.");
        if (exam.Projects.Count == 0) errors.Add("Exam: chưa có project nào.");

        var projectIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var taskIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < exam.Projects.Count; i++)
        {
            var p = exam.Projects[i];
            var pn = $"Project {i + 1}";
            if (string.IsNullOrWhiteSpace(p.Id)) errors.Add($"{pn}: thiếu Id.");
            else if (!projectIds.Add(p.Id)) errors.Add($"{pn}: Id '{p.Id}' bị trùng.");
            if (string.IsNullOrWhiteSpace(p.Title)) errors.Add($"{pn}: thiếu tiêu đề.");
            var app = Grader.NormalizeApp(exam.App, p.Template);
            if (p.Workbook != null) ValidateWorkbook(p.Workbook, pn, errors);
            else if (string.IsNullOrWhiteSpace(p.Template)) errors.Add($"{pn}: chưa có file mẫu ({(app == "word" ? ".docx" : app == "powerpoint" ? ".pptx" : ".xlsx")}) hoặc dữ liệu workbook.");
            else if (baseDir != null && !File.Exists(Path.Combine(baseDir, p.Template)))
                errors.Add($"{pn}: không thấy file mẫu '{p.Template}' trong thư mục đề.");
            if (p.Tasks.Count == 0) errors.Add($"{pn}: chưa có task nào.");
            if (p.Files != null)
                foreach (var f in p.Files)
                {
                    if (string.IsNullOrWhiteSpace(f.Name)) errors.Add($"{pn}: có tệp đính kèm chưa đặt tên.");
                    else if (f.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) errors.Add($"{pn}: tên tệp đính kèm '{f.Name}' không hợp lệ.");
                    if (f.Text == null && f.Base64 == null) errors.Add($"{pn}: tệp đính kèm '{f.Name}' không có nội dung.");
                }

            for (int j = 0; j < p.Tasks.Count; j++)
            {
                var t = p.Tasks[j];
                var tn = $"{pn} / Task {j + 1}";
                if (string.IsNullOrWhiteSpace(t.Id)) errors.Add($"{tn}: thiếu Id.");
                else if (!taskIds.Add(t.Id)) errors.Add($"{tn}: Id '{t.Id}' bị trùng trong đề.");
                if (string.IsNullOrWhiteSpace(t.Text)) errors.Add($"{tn}: thiếu nội dung đề bài.");
                if (t.Checks.Count == 0) errors.Add($"{tn}: chưa có check nào (không có gì để chấm).");
                for (int k = 0; k < t.Checks.Count; k++) ValidateCheck(t.Checks[k], $"{tn} / Check {k + 1}", errors);
            }
        }
        return errors;
    }

    /// <summary>
    /// Chấm thử trên file ban đầu (chưa làm gì) của từng project để phát hiện câu "tự đạt điểm khi chưa làm".
    /// Trả về danh sách lỗi (rỗng = mọi task đều 0 điểm trên file gốc).
    /// </summary>
    public static List<string> ValidateStarterZeroScore(Exam exam, string? baseDir)
    {
        var issues = new List<string>();
        var tmpDir = Path.Combine(Path.GetTempPath(), "mos_val_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        try
        {
            foreach (var p in exam.Projects)
            {
                var app = Grader.NormalizeApp(exam.App, p.Template);
                string? starterPath = null;
                if (p.Workbook != null && app == "excel")
                {
                    starterPath = Path.Combine(tmpDir, $"{p.Id}.xlsx");
                    WorkbookBuilder.Build(p.Workbook, starterPath, p.Files);
                }
                else if (!string.IsNullOrWhiteSpace(p.Template) && baseDir != null)
                {
                    var candidate = Path.Combine(baseDir, p.Template);
                    if (File.Exists(candidate)) starterPath = candidate;
                }

                if (starterPath == null)
                {
                    issues.Add($"Project '{p.Id}': không tìm thấy file gốc để kiểm tra 0 điểm.");
                    continue;
                }

                var pr = Grader.GradeProjectAuto(app, starterPath, p);
                foreach (var tr in pr.Tasks)
                {
                    if (tr.Earned > 0)
                    {
                        var passedMsgs = string.Join("; ", tr.Checks.Where(c => c.Passed).Select(c => $"{c.Def.Type}: {c.Message}"));
                        issues.Add($"Project '{p.Id}' / Task '{tr.Task.Id}' tự đạt {tr.Earned}/{tr.Max} điểm trên file gốc ({passedMsgs})");
                    }
                }
            }
        }
        finally
        {
            try { Directory.Delete(tmpDir, true); } catch { }
        }
        return issues;
    }

    static void ValidateWorkbook(WorkbookSpec wb, string pn, List<string> errors)
    {
        foreach (var m in WorkbookDecorator.Validate(wb)) errors.Add($"{pn}: {m}");
        var cellRe = new Regex(@"^[A-Za-z]{1,3}\d+$");
        var rangeRe = new Regex(@"^[A-Za-z]{1,3}\d+(:[A-Za-z]{1,3}\d+)?$");
        var hexRe = new Regex("^#?[0-9A-Fa-f]{6}$");
        if (wb.Sheets.Count == 0) { errors.Add($"{pn}: workbook chưa có sheet nào."); return; }
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sh in wb.Sheets)
        {
            var sn = $"{pn} / sheet '{sh.Name}'";
            if (string.IsNullOrWhiteSpace(sh.Name) || sh.Name.Length > 31 || sh.Name.IndexOfAny(new[] { '[', ']', ':', '*', '?', '/', '\\' }) >= 0)
                errors.Add($"{sn}: tên sheet không hợp lệ (tối đa 31 ký tự, không chứa [ ] : * ? / \\).");
            else if (!names.Add(sh.Name)) errors.Add($"{sn}: tên sheet bị trùng.");
            foreach (var b in sh.Blocks)
                if (!cellRe.IsMatch(b.At ?? "")) errors.Add($"{sn}: ô bắt đầu '{b.At}' không hợp lệ (vd A1).");
            if (sh.Styles != null)
                foreach (var st in sh.Styles)
                {
                    if (!rangeRe.IsMatch(st.Range ?? "")) errors.Add($"{sn}: vùng style '{st.Range}' không hợp lệ.");
                    if (!string.IsNullOrWhiteSpace(st.Fill) && !hexRe.IsMatch(st.Fill)) errors.Add($"{sn}: màu nền '{st.Fill}' phải là RRGGBB.");
                    if (!string.IsNullOrWhiteSpace(st.FontColor) && !hexRe.IsMatch(st.FontColor)) errors.Add($"{sn}: màu chữ '{st.FontColor}' phải là RRGGBB.");
                    if (!string.IsNullOrWhiteSpace(st.Align) && !ValidAlign(st.Align))
                        errors.Add($"{sn}: căn lề '{st.Align}' không hợp lệ.");
                }
        }
    }

    static void ValidateCheck(CheckDef c, string name, List<string> errors)
    {
        var spec = CheckSpecs.Find(c.Type);
        if (spec == null) { errors.Add($"{name}: loại check '{c.Type}' không được hỗ trợ."); return; }
        if (c.Type == "anyOf" || c.Type == "allOf")
        {
            if (c.Checks == null || c.Checks.Count == 0) errors.Add($"{name}: {c.Type} cần ít nhất một check con (trường \"checks\").");
            else for (int i = 0; i < c.Checks.Count; i++) ValidateCheck(c.Checks[i], $"{name} / {(c.Type == "anyOf" ? "cách" : "điều kiện")} {i + 1}", errors);
            if (c.Type == "allOf" && c.Points <= 0) errors.Add($"{name}: Points phải > 0.");
            return;
        }
        if (c.Points <= 0) errors.Add($"{name}: Points phải > 0.");

        foreach (var req in spec.Required)
            if (!req.Split('|').Any(f => !string.IsNullOrWhiteSpace(Get(c, f))))
                errors.Add($"{name} ({spec.Label}): thiếu {req.Replace("|", " hoặc ")}.");

        if (spec.Properties is { Length: > 0 } && !string.IsNullOrWhiteSpace(c.Property) &&
            !spec.Properties.Any(x => string.Equals(x, c.Property.Trim(), StringComparison.OrdinalIgnoreCase)))
            errors.Add($"{name}: Property '{c.Property}' không hợp lệ cho '{spec.Type}'. Hợp lệ: {string.Join(", ", spec.Properties)}.");
        if (spec.Type == "cellProperty" && !string.IsNullOrWhiteSpace(c.Cell) && !string.IsNullOrWhiteSpace(c.Range))
            errors.Add($"{name}: chỉ dùng Cell hoặc Range, không dùng cả hai.");
        if (spec.Type == "imageMatch" && string.Equals(c.Property?.Trim(), "range", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(c.Range))
            errors.Add($"{name}: imageMatch/range cần Range.");
        if (spec.Type == "cellFill" && !string.IsNullOrWhiteSpace(c.Color) && !Regex.IsMatch(c.Color, "^[0-9A-Fa-f]{6}$"))
            errors.Add($"{name}: Color phải là mã RRGGBB (vd FFFF00).");
        if (spec.Type == "freezeRows" && !string.IsNullOrWhiteSpace(c.Expected) && !int.TryParse(c.Expected, out _))
            errors.Add($"{name}: Expected phải là số hàng (vd 3).");
        if (spec.Type == "horizontalAlignment" && !string.IsNullOrWhiteSpace(c.Expected) &&
            !ValidAlign(c.Expected))
            errors.Add($"{name}: Expected không phải kiểu căn lề hợp lệ (Left, Center, Right...).");
        if ((spec.Type == "conditionalFormat" || spec.Type == "dataValidation") && !string.IsNullOrWhiteSpace(c.Range) &&
            !Regex.IsMatch(c.Range, @"^[A-Za-z]{1,3}\d+(:[A-Za-z]{1,3}\d+)?$"))
            errors.Add($"{name}: Range phải có dạng E4:E12.");
        if (spec.Type == "mergedRange" && !string.IsNullOrWhiteSpace(c.Range) && !Regex.IsMatch(c.Range, @"^[A-Za-z]{1,3}\d+:[A-Za-z]{1,3}\d+$"))
            errors.Add($"{name}: Range phải có dạng A1:F1.");
    }

    static string? Get(CheckDef c, string field) => field switch
    {
        "Sheet" => c.Sheet,
        "Cell" => c.Cell,
        "Range" => c.Range,
        "Expected" => c.Expected,
        "Color" => c.Color,
        "Format" => c.Format,
        "ChartType" => c.ChartType,
        "Accept" => c.Accept is { Count: > 0 } ? "x" : null,
        "Property" => c.Property,
        "Value" => c.Value,
        "Target" => c.Target,
        _ => null
    };
}
