using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ExamEngine;

/// <summary>
/// Nhập/xuất đề dạng bảng (CSV hoặc sheet Excel): mỗi dòng là MỘT CHECK. Dòng có 'task' mới bắt đầu task mới; dòng có 'project' mới bắt đầu project mới.
/// Cột: project, projectTitle, template, task, text, textVi, objective, solution, hints, type, sheet, cell, range, property, value, expected, accept, points, tolerance, hint, format, color, target, chartType, children.
/// accept và hints cách nhau bằng dấu |. children là JSON (cho anyOf/allOf). Workbook mẫu không nằm trong CSV: dùng cột template (tên file xlsx).
/// </summary>
public static class ExamCsv
{
    public static readonly string[] Columns =
    {
        "project", "projectTitle", "template", "task", "text", "textVi", "objective", "solution", "hints",
        "type", "sheet", "cell", "range", "property", "value", "expected", "accept", "points", "tolerance", "hint", "format", "color", "target", "chartType", "children"
    };

    public static List<string[]> ParseCsv(string text)
    {
        text = text.TrimStart('\uFEFF');
        var first = text.Split('\n')[0];
        char sep = first.Count(c => c == ';') > first.Count(c => c == ',') ? ';' : ',';
        var rows = new List<string[]>(); var row = new List<string>(); var cell = new StringBuilder(); bool q = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (q)
            {
                if (c == '"') { if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; } else q = false; }
                else cell.Append(c);
            }
            else if (c == '"') q = true;
            else if (c == sep) { row.Add(cell.ToString()); cell.Clear(); }
            else if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(cell.ToString()); cell.Clear();
                if (row.Any(x => x.Length > 0)) rows.Add(row.ToArray());
                row = new List<string>();
            }
            else cell.Append(c);
        }
        row.Add(cell.ToString());
        if (row.Any(x => x.Length > 0)) rows.Add(row.ToArray());
        return rows;
    }

    public static List<string[]> ReadXlsx(string path)
    {
        using var wb = XBook.Open(path);
        var sh = wb.Sheet(wb.SheetNames.First());
        var cells = sh.UsedCells().ToList();
        if (cells.Count == 0) return new();
        int maxR = cells.Max(c => c.Row), maxC = cells.Max(c => c.Col);
        var rows = new List<string[]>();
        for (int r = 1; r <= maxR; r++)
        {
            var row = Enumerable.Range(1, maxC).Select(c => sh.Cell(r, c)).Select(x => x.IsNumber ? x.Number.ToString("R", CultureInfo.InvariantCulture) : x.ToString()).ToArray();
            if (row.Any(x => x.Length > 0)) rows.Add(row);
        }
        return rows;
    }

    static string Q(string? s)
    {
        s ??= "";
        return s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }

    public static string Export(Exam exam)
    {
        var sb = new StringBuilder(string.Join(",", Columns)).AppendLine();
        foreach (var p in exam.Projects)
        {
            bool firstTask = true;
            foreach (var t in p.Tasks)
            {
                string vi = t.I18n != null && t.I18n.TryGetValue("vi", out var tv) ? tv.Text ?? "" : "";
                var checks = t.Checks.Count > 0 ? t.Checks : new List<CheckDef> { new() { Type = "" } };
                for (int i = 0; i < checks.Count; i++)
                {
                    var c = checks[i];
                    var f = new Dictionary<string, string>
                    {
                        ["project"] = firstTask && i == 0 ? p.Id : "", ["projectTitle"] = firstTask && i == 0 ? p.Title : "", ["template"] = firstTask && i == 0 ? p.Template ?? "" : "",
                        ["task"] = i == 0 ? t.Id : "", ["text"] = i == 0 ? t.Text : "", ["textVi"] = i == 0 ? vi : "", ["objective"] = i == 0 ? t.Objective ?? "" : "", ["solution"] = i == 0 ? t.Solution ?? "" : "",
                        ["hints"] = i == 0 && t.Hints != null ? string.Join("|", t.Hints) : "",
                        ["type"] = c.Type, ["sheet"] = c.Sheet ?? "", ["cell"] = c.Cell ?? "", ["range"] = c.Range ?? "", ["property"] = c.Property ?? "", ["value"] = c.Value ?? "", ["expected"] = c.Expected ?? "",
                        ["accept"] = c.Accept == null ? "" : string.Join("|", c.Accept), ["points"] = c.Points.ToString(CultureInfo.InvariantCulture),
                        ["tolerance"] = c.Tolerance == 0 ? "" : c.Tolerance.ToString(CultureInfo.InvariantCulture), ["hint"] = c.Hint ?? "", ["format"] = c.Format ?? "", ["color"] = c.Color ?? "", ["target"] = c.Target ?? "", ["chartType"] = c.ChartType ?? "",
                        ["children"] = c.Checks == null ? "" : JsonSerializer.Serialize(c.Checks, ExamJson.Write)
                    };
                    sb.AppendLine(string.Join(",", Columns.Select(col => Q(f[col]))));
                }
                firstTask = false;
            }
        }
        return sb.ToString();
    }

    public static Exam Import(List<string[]> table, string examId, string title, int minutes = 30)
    {
        if (table.Count < 2) throw new InvalidDataException("Bảng trống hoặc thiếu dòng dữ liệu.");
        var header = table[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
        if (!header.Contains("type")) throw new InvalidDataException($"Thiếu cột 'type'. Cột hợp lệ: {string.Join(", ", Columns)}");
        string G(string[] r, string col) { int i = header.IndexOf(col.ToLowerInvariant()); return i >= 0 && i < r.Length ? r[i].Trim() : ""; }
        string GRaw(string[] r, string col) { int i = header.IndexOf(col.ToLowerInvariant()); return i >= 0 && i < r.Length ? r[i] : ""; }

        var exam = new Exam { Id = examId, Title = title, DurationMinutes = minutes };
        ProjectDef? proj = null; TaskDef? task = null; int pn = 0, tn = 0;
        for (int ri = 1; ri < table.Count; ri++)
        {
            var r = table[ri];
            if (G(r, "project") != "" || proj == null)
            {
                pn++; tn = 0;
                proj = new ProjectDef { Id = G(r, "project") is { Length: > 0 } pid ? pid : $"p{pn}", Title = G(r, "projectTitle") is { Length: > 0 } pt ? pt : $"Project {pn}", Template = G(r, "template") };
                exam.Projects.Add(proj);
                task = null;
            }
            if (G(r, "task") != "" || task == null)
            {
                tn++;
                task = new TaskDef { Id = G(r, "task") is { Length: > 0 } tid ? tid : $"p{pn}t{tn}", Text = GRaw(r, "text"), Solution = GRaw(r, "solution") is { Length: > 0 } s ? s : null, Objective = G(r, "objective") is { Length: > 0 } o ? o : null };
                if (G(r, "hints") != "") task.Hints = G(r, "hints").Split('|').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                if (G(r, "textVi") != "") task.I18n = new Dictionary<string, TaskText> { ["vi"] = new TaskText { Text = GRaw(r, "textVi") } };
                proj.Tasks.Add(task);
            }
            if (G(r, "type") == "") continue;
            var c = new CheckDef { Type = G(r, "type"), Points = double.TryParse(G(r, "points"), NumberStyles.Float, CultureInfo.InvariantCulture, out var pts) ? pts : 1 };
            string? N(string col) => G(r, col) is { Length: > 0 } v ? v : null;
            c.Sheet = N("sheet"); c.Cell = N("cell"); c.Range = N("range"); c.Property = N("property"); c.Value = N("value"); c.Expected = N("expected");
            c.Hint = N("hint"); c.Format = N("format"); c.Color = N("color"); c.Target = N("target"); c.ChartType = N("chartType");
            if (N("accept") is { } acc) c.Accept = acc.Split('|').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            if (double.TryParse(G(r, "tolerance"), NumberStyles.Float, CultureInfo.InvariantCulture, out var tol)) c.Tolerance = tol;
            if (N("children") is { } ch) c.Checks = JsonSerializer.Deserialize<List<CheckDef>>(ch, ExamJson.Read);
            task.Checks.Add(c);
        }
        foreach (var p in exam.Projects) if (string.IsNullOrWhiteSpace(p.Template)) p.Template = "";
        return exam;
    }

    public static Exam ImportFile(string path, string? examId = null, string? title = null, int minutes = 30)
    {
        var id = examId ?? ExamLibrary.Sanitize(Path.GetFileNameWithoutExtension(path)).ToLowerInvariant();
        var table = path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".xlsm", StringComparison.OrdinalIgnoreCase)
            ? ReadXlsx(path) : ParseCsv(File.ReadAllText(path, Encoding.UTF8));
        return Import(table, id, title ?? id, minutes);
    }
}
