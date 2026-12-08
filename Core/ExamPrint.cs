using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace ExamEngine;

/// <summary>Xuất đề cứng (HTML) để in: tiêu đề, họ tên/MSSV, từng project và task có điểm, ô tick; tuỳ chọn kèm lời giải (bản cho giáo viên).</summary>
public static class ExamPrint
{
    static string Md(string s) => Regex.Replace(WebUtility.HtmlEncode(s ?? "").Replace("\n", "<br>"), @"\*\*(.+?)\*\*", "<b>$1</b>");

    public static string ToHtml(Exam exam, bool withSolutions = false, string lang = "en")
    {
        string T(string en, string vi) => lang == "vi" ? vi : en;
        var sb = new StringBuilder("<!doctype html><html><head><meta charset='utf-8'><title>").Append(WebUtility.HtmlEncode(exam.Title)).Append("</title><style>")
          .Append("body{font-family:Segoe UI,Arial,sans-serif;max-width:820px;margin:24px auto;color:#111}h1{margin-bottom:2px}h2{margin-top:28px;border-bottom:2px solid #217346}")
          .Append(".id{display:flex;gap:24px;margin:12px 0}.id div{flex:1;border-bottom:1px solid #999;padding-bottom:2px}.task{margin:12px 0;padding:8px 10px;border:1px solid #ddd;border-radius:6px;page-break-inside:avoid}")
          .Append(".pts{float:right;color:#555}.sol{background:#f4fbf6;border-left:4px solid #217346;padding:6px 10px;margin-top:6px;font-size:90%}.box{display:inline-block;width:14px;height:14px;border:1.5px solid #333;margin-right:6px;vertical-align:middle}")
          .Append("</style></head><body>");
        sb.Append("<h1>").Append(WebUtility.HtmlEncode(exam.TitleL())).Append("</h1><div>")
          .Append(T("Time", "Thời gian")).Append(": ").Append(exam.DurationMinutes).Append(" min. ").Append(withSolutions ? T("TEACHER COPY (with solutions)", "BẢN GIÁO VIÊN (có lời giải)") : "").Append("</div>");
        if (!withSolutions)
            sb.Append("<div class='id'><div>").Append(T("Name", "Họ tên")).Append(":</div><div>").Append(T("Student ID", "MSSV")).Append(":</div><div>").Append(T("Class", "Lớp")).Append(":</div></div>");
        int pi = 0;
        foreach (var p in exam.Projects)
        {
            pi++;
            sb.Append("<h2>Project ").Append(pi).Append(": ").Append(WebUtility.HtmlEncode(p.Title)).Append("</h2>");
            if (!string.IsNullOrWhiteSpace(p.Overview)) sb.Append("<p>").Append(Md(p.Overview)).Append("</p>");
            int ti = 0;
            foreach (var t in p.Tasks)
            {
                ti++;
                double pts = t.Checks.Sum(c => c.MaxPoints);
                sb.Append("<div class='task'><span class='pts'>").Append(pts.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)).Append(' ').Append(T("pts", "điểm")).Append("</span><span class='box'></span><b>")
                  .Append(T("Task", "Task")).Append(' ').Append(ti).Append(".</b> ").Append(Md(t.Text));
                if (withSolutions && !string.IsNullOrWhiteSpace(t.Solution)) sb.Append("<div class='sol'>").Append(Md(t.Solution!)).Append("</div>");
                sb.Append("</div>");
            }
        }
        sb.Append("</body></html>");
        return sb.ToString();
    }
}
