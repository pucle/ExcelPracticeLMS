using System.Diagnostics;
using System.Text.Json;
using ExamEngine;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace MosPractice.Desktop;

/// <summary>
/// Cửa sổ Báo cáo kết quả CertiLab chạy trên WebView2 (ui/report.html).
/// Hiển thị điểm lớn + thanh ngang mốc 700, bảng mục tiêu đầy đủ, và danh sách câu N/N bấm mở lời giải.
/// </summary>
public sealed class CertiLabWebReportForm : Form
{
    public string? RequestedAction { get; private set; }

    private readonly AttemptReportData _data;
    private readonly bool _isDark;
    private readonly WebView2 _web = new() { Dock = DockStyle.Fill };

    public CertiLabWebReportForm(AttemptReportData data, bool isDark = false)
    {
        _data = data;
        _isDark = isDark;
        Text = $"{AppBrand.Name} — Báo cáo kết quả: {data.ExamTitle} ({data.Score1000}/1000)";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(920, 620);
        Size = new Size(1080, 740);
        Controls.Add(_web);
        Shown += async (_, _) => await InitAsync();
    }

    private async Task InitAsync()
    {
        var userDataDir = Path.Combine(AppBrand.DataDir, "WebView2Cache");
        Directory.CreateDirectory(userDataDir);
        var env = await CoreWebView2Environment.CreateAsync(null, userDataDir);
        await _web.EnsureCoreWebView2Async(env);
        _web.CoreWebView2.Settings.AreDevToolsEnabled = false;
        _web.CoreWebView2.WebMessageReceived += (_, e) =>
        {
            try
            {
                using var doc = JsonDocument.Parse(e.TryGetWebMessageAsString());
                var act = doc.RootElement.TryGetProperty("action", out var a) ? a.GetString() : "";
                switch (act)
                {
                    case "ready":
                        PushData();
                        break;
                    case "retry-missed":
                    case "retry-all":
                        RequestedAction = act;
                        DialogResult = DialogResult.OK;
                        Close();
                        break;
                    case "open-web":
                        if (!string.IsNullOrWhiteSpace(_data.WebReportUrl))
                        {
                            try { Process.Start(new ProcessStartInfo(_data.WebReportUrl) { UseShellExecute = true }); }
                            catch (Exception ex) { MessageBox.Show(this, ex.Message, AppBrand.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                        }
                        break;
                    case "close":
                        Close();
                        break;
                }
            }
            catch { }
        };

        var htmlPath = Path.Combine(AppContext.BaseDirectory, "ui", "report.html");
        _web.CoreWebView2.Navigate(new Uri(htmlPath).AbsoluteUri);
    }

    private void PushData()
    {
        var payload = new
        {
            dark = _isDark,
            title = _data.ExamTitle,
            app = _data.App,
            mode = _data.Mode,
            finishedAt = _data.SubmittedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm"),
            score1000 = _data.Score1000,
            passMark = _data.PassingScore,
            correctCount = _data.CorrectCount,
            incorrectCount = _data.IncorrectCount,
            skippedCount = _data.SkippedCount,
            flaggedCount = _data.FlaggedCount,
            webReportUrl = _data.WebReportUrl,
            objectives = _data.Objectives.Select(o => new
            {
                objectiveId = o.ObjectiveId,
                nameVi = o.NameVi,
                totalTasks = o.TotalTasks,
                correctTasks = o.CorrectTasks
            }),
            tasks = _data.Tasks.Select(t => new
            {
                globalIndex = t.GlobalIndex,
                projectTitle = t.ProjectTitle,
                objectiveId = t.ObjectiveId,
                prompt = t.Prompt,
                passed = t.Passed,
                skipped = t.Skipped,
                flagged = t.Flagged,
                earned = t.Earned,
                max = t.Max,
                solution = new { steps = t.Solution.Steps }
            })
        };
        var json = JsonSerializer.Serialize(payload);
        _web.CoreWebView2.ExecuteScriptAsync($"window.certilabReport && window.certilabReport({json});");
    }
}
