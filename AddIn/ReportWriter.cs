using System.Net;
using System.Text;
using System.Text.Json;
using ExamEngine;
using ExcelDna.Integration;

namespace ExcelPractice;

sealed class ReportTask { public int Index; public string Text = ""; public bool Correct; public double Earned, Max, Seconds; public string Objective = ""; public int Hints; }
sealed class ReportProject { public string Title = ""; public double Earned, Max; public bool Graded = true; public List<ReportTask> Tasks = new(); }

/// <summary>Số liệu một báo cáo kết quả (dùng chung cho HTML, Excel, PDF).</summary>
sealed class ReportData
{
    public string Title = "", Mode = "";
    public DateTime When = DateTime.Now;
    public int Score;
    public double Earned, Max, TotalSeconds;
    public List<ReportProject> Projects = new();
    public List<ObjectiveScore> Objectives = new();
    public List<ObjectiveScore> Weak = new();
    public List<HistoryPoint> Trend = new();

    public static ReportData Build(Session s, ExamResult r)
    {
        var d = new ReportData
        {
            Title = s.Exam.TitleL(), Mode = s.Assignment ? "Assignment" : s.TestMode ? "Test" : "Practice", Score = r.Score1000, Earned = r.Earned, Max = r.Max,
            Objectives = Reporting.ByObjective(r), Trend = Reporting.LoadHistory(12)
        };
        d.Weak = Reporting.WeakAreas(d.Objectives);
        foreach (var p in r.Projects)
        {
            var rp = new ReportProject { Title = p.Project.TitleL(), Earned = p.Earned, Max = p.Max, Graded = p.Graded };
            int i = 0;
            foreach (var t in p.Tasks)
            {
                var txt = t.Task.TextL().Replace("**", "");
                rp.Tasks.Add(new ReportTask
                {
                    Index = ++i, Text = txt.Length > 140 ? txt.Substring(0, 140) + "…" : txt, Correct = t.FullyCorrect, Earned = t.Earned, Max = t.Max,
                    Seconds = s.SecondsFor(t.Task.Id), Objective = t.Task.Objective ?? "", Hints = s.HintsUsed.GetValueOrDefault(t.Task.Id)
                });
                d.TotalSeconds += s.SecondsFor(t.Task.Id);
            }
            d.Projects.Add(rp);
        }
        return d;
    }

    public string Plain()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"{Title}  -  {Mode}  -  {When:dd/MM/yyyy HH:mm}");
        sb.AppendLine($"SCORE: {Score} / 1000   ({Earned} of {Max} points)");
        sb.AppendLine();
        foreach (var o in Objectives) sb.AppendLine($"  {o.Percent,5:0}%  {o.Objective}  ({o.Correct}/{o.Tasks} tasks)");
        if (Weak.Count > 0) { sb.AppendLine(); sb.AppendLine("Practice more: " + string.Join("; ", Weak.Select(w => $"{w.Objective} ({w.Percent:0}%)"))); }
        sb.AppendLine();
        foreach (var p in Projects)
        {
            sb.AppendLine($"{p.Title}: {p.Earned}/{p.Max}{(p.Graded ? "" : " (not graded)")}");
            foreach (var t in p.Tasks) sb.AppendLine($"   Task {t.Index}: {(t.Correct ? "correct" : "incorrect")} ({t.Earned}/{t.Max}) {t.Seconds:0}s");
        }
        return sb.ToString();
    }
}

static class ReportWriter
{
    static string E(string s) => WebUtility.HtmlEncode(s ?? "");

    public static void WriteHtml(string path, ReportData d)
    {
        var sb = new StringBuilder();
        sb.Append("<!doctype html><html><head><meta charset='utf-8'><title>").Append(E(d.Title)).Append("</title><style>")
          .Append("body{font-family:Segoe UI,Arial,sans-serif;margin:32px auto;max-width:960px;color:#1f2328}h1{margin:0}h2{margin-top:32px;border-bottom:2px solid #217346;padding-bottom:4px}")
          .Append(".score{font-size:56px;font-weight:700;color:#217346}.muted{color:#6b7280}table{border-collapse:collapse;width:100%;margin-top:8px}td,th{border-bottom:1px solid #e5e7eb;padding:6px 8px;text-align:left;font-size:14px}")
          .Append(".bar{background:#e5e7eb;border-radius:4px;height:14px;width:260px;display:inline-block;vertical-align:middle}.bar>i{display:block;height:14px;border-radius:4px}")
          .Append(".ok{color:#217346;font-weight:600}.no{color:#c0392b;font-weight:600}.weak{background:#fff4e5;border-left:4px solid #e08a1e;padding:8px 12px;margin-top:12px}")
          .Append("</style></head><body>");
        sb.Append("<h1>").Append(E(d.Title)).Append("</h1><div class='muted'>").Append(d.Mode).Append(" · ").Append(d.When.ToString("dd/MM/yyyy HH:mm"))
          .Append(" · ").Append(TimeSpan.FromSeconds(d.TotalSeconds).ToString(@"hh\:mm\:ss")).Append("</div>");
        sb.Append("<div class='score'>").Append(d.Score).Append("<span class='muted' style='font-size:22px'> / 1000</span></div>");
        sb.Append("<div class='muted'>").Append(d.Earned).Append(" / ").Append(d.Max).Append(" points</div>");

        if (d.Objectives.Count > 0)
        {
            sb.Append("<h2>Skills</h2><table>");
            foreach (var o in d.Objectives)
            {
                var color = o.Percent >= 80 ? "#217346" : o.Percent >= 60 ? "#e08a1e" : "#c0392b";
                sb.Append("<tr><td>").Append(E(o.Objective)).Append("</td><td><span class='bar'><i style='width:").Append(Math.Round(o.Percent)).Append("%;background:").Append(color)
                  .Append("'></i></span> ").Append(o.Percent.ToString("0")).Append("%</td><td class='muted'>").Append(o.Correct).Append('/').Append(o.Tasks).Append(" tasks</td></tr>");
            }
            sb.Append("</table>");
            if (d.Weak.Count > 0)
                sb.Append("<div class='weak'><b>Practice more:</b> ").Append(E(string.Join("; ", d.Weak.Select(w => $"{w.Objective} ({w.Percent:0}%)")))).Append("</div>");
        }

        if (d.Trend.Count > 1)
        {
            int W = 900, H = 220, pad = 36;
            sb.Append("<h2>Score trend</h2><svg width='").Append(W).Append("' height='").Append(H).Append("' style='background:#fafafa;border:1px solid #e5e7eb'>");
            for (int v = 0; v <= 1000; v += 250)
            {
                int y = H - pad - (int)((H - 2 * pad) * v / 1000.0);
                sb.Append("<line x1='").Append(pad).Append("' x2='").Append(W - 10).Append("' y1='").Append(y).Append("' y2='").Append(y).Append("' stroke='#ddd'/><text x='4' y='").Append(y + 4).Append("' font-size='11' fill='#888'>").Append(v).Append("</text>");
            }
            var pts = d.Trend.Select((t, i) => (x: pad + (W - pad - 20) * i / (double)(d.Trend.Count - 1), y: H - pad - (H - 2 * pad) * t.Score / 1000.0, t)).ToList();
            sb.Append("<polyline fill='none' stroke='#888' stroke-width='1.5' points='").Append(string.Join(" ", pts.Select(p => $"{p.x:0},{p.y:0}"))).Append("'/>");
            foreach (var p in pts)
                sb.Append("<circle cx='").Append($"{p.x:0}").Append("' cy='").Append($"{p.y:0}").Append("' r='5' fill='").Append(p.t.Mode == "test" ? "#e08a1e" : "#217346").Append("'/><text x='")
                  .Append($"{p.x - 10:0}").Append("' y='").Append($"{p.y - 9:0}").Append("' font-size='11'>").Append(p.t.Score).Append("</text>");
            sb.Append("</svg><div class='muted'>green = Practice, orange = Test</div>");
        }

        foreach (var p in d.Projects)
        {
            sb.Append("<h2>").Append(E(p.Title)).Append(" <span class='muted' style='font-size:16px'>").Append(p.Earned).Append('/').Append(p.Max).Append(p.Graded ? "" : " (not graded)").Append("</span></h2>");
            sb.Append("<table><tr><th>#</th><th>Task</th><th>Skill</th><th>Result</th><th>Time</th></tr>");
            foreach (var t in p.Tasks)
                sb.Append("<tr><td>").Append(t.Index).Append("</td><td>").Append(E(t.Text)).Append("</td><td class='muted'>").Append(E(t.Objective)).Append("</td><td class='")
                  .Append(t.Correct ? "ok'>✔ " : "no'>✘ ").Append(t.Earned).Append('/').Append(t.Max).Append("</td><td class='muted'>").Append(t.Seconds.ToString("0")).Append("s</td></tr>");
            sb.Append("</table>");
        }
        sb.Append("</body></html>");
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
    }

    public static void WriteXlsx(string path, ReportData d)
    {
        static JsonElement J(object? v) => JsonSerializer.SerializeToElement(v);
        static List<JsonElement> Row(params object?[] cells) => cells.Select(J).ToList();
        var spec = new WorkbookSpec();

        var s = new SheetSpec { Name = "Summary" };
        s.Blocks.Add(new BlockSpec
        {
            At = "A1",
            Rows = new List<List<JsonElement>>
            {
                Row(d.Title), Row(), Row("Mode", d.Mode), Row("Date", d.When.ToString("dd/MM/yyyy HH:mm")), Row("Score (/1000)", d.Score),
                Row("Points earned", d.Earned), Row("Points possible", d.Max), Row("Total time (s)", Math.Round(d.TotalSeconds))
            }
        });
        s.Styles = new List<StyleSpec> { new() { Range = "A1", Bold = true, FontSize = 16 }, new() { Range = "A3:A8", Bold = true } };
        s.ColumnWidths = new Dictionary<string, double> { ["A"] = 24, ["B"] = 28 };
        spec.Sheets.Add(s);

        var o = new SheetSpec { Name = "Skills" };
        var orows = new List<List<JsonElement>> { Row("Skill", "Percent", "Correct", "Tasks", "Points", "Max") };
        foreach (var x in d.Objectives) orows.Add(Row(x.Objective, Math.Round(x.Percent, 1), x.Correct, x.Tasks, x.Earned, x.Max));
        o.Blocks.Add(new BlockSpec { At = "A1", Rows = orows });
        o.Styles = new List<StyleSpec> { new() { Range = "A1:F1", Bold = true, Fill = "D9EAD3" } };
        for (int i = 0; i < d.Objectives.Count; i++)
            if (d.Objectives[i].Percent < 70) o.Styles.Add(new StyleSpec { Range = $"B{i + 2}", Fill = "FFE0B2" });
        o.ColumnWidths = new Dictionary<string, double> { ["A"] = 56 };
        spec.Sheets.Add(o);

        var t = new SheetSpec { Name = "Tasks" };
        var trows = new List<List<JsonElement>> { Row("Project", "#", "Task", "Skill", "Correct", "Points", "Max", "Seconds", "Hints") };
        int r = 2;
        var styles = new List<StyleSpec> { new() { Range = "A1:I1", Bold = true, Fill = "D9EAD3" } };
        foreach (var p in d.Projects)
            foreach (var k in p.Tasks)
            {
                trows.Add(Row(p.Title, k.Index, k.Text, k.Objective, k.Correct ? "yes" : "no", k.Earned, k.Max, Math.Round(k.Seconds), k.Hints));
                if (!k.Correct) styles.Add(new StyleSpec { Range = $"E{r}", Fill = "FFC7CE" });
                r++;
            }
        t.Blocks.Add(new BlockSpec { At = "A1", Rows = trows });
        t.Styles = styles;
        t.ColumnWidths = new Dictionary<string, double> { ["A"] = 28, ["C"] = 70, ["D"] = 40 };
        spec.Sheets.Add(t);

        WorkbookBuilder.Build(spec, path);
    }

    /// <summary>PDF: dựng workbook báo cáo tạm rồi nhờ chính Excel xuất ra PDF.</summary>
    public static void WritePdf(string path, ReportData d)
    {
        var tmp = Path.Combine(Path.GetTempPath(), "report_" + Guid.NewGuid().ToString("N") + ".xlsx");
        WriteXlsx(tmp, d);
        try
        {
            dynamic app = ExcelDnaUtil.Application;
            dynamic wb = app.Workbooks.Open(tmp);
            try
            {
                foreach (dynamic ws in wb.Worksheets)
                {
                    try { ws.PageSetup.Orientation = 2; ws.PageSetup.Zoom = false; ws.PageSetup.FitToPagesWide = 1; ws.PageSetup.FitToPagesTall = false; } catch { }
                }
                wb.ExportAsFixedFormat(0, path);   // xlTypePDF
            }
            finally { wb.Close(false); }
        }
        finally { try { File.Delete(tmp); } catch { } }
    }
}
