using System.Drawing;
using System.Text.Json;
using System.Windows.Forms;
using ExamEngine;

namespace ExcelPractice;

/// <summary>Danh sách các lần làm bài (đọc từ history.jsonl); bấm đúp để xem điểm từng project/task.</summary>
sealed class HistoryForm : Form
{
    readonly ListView _list = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true };
    readonly List<JsonElement> _rows = new();

    public HistoryForm()
    {
        Text = L.T("Lịch sử làm bài");
        Width = 900;
        Height = 520;
        StartPosition = FormStartPosition.CenterScreen;
        _list.Columns.Add(L.T("Thời gian"), 150);
        _list.Columns.Add(L.T("Đề"), 330);
        _list.Columns.Add(L.T("Chế độ"), 80);
        _list.Columns.Add(L.T("Điểm (/1000)"), 100);
        _list.Columns.Add(L.T("Điểm thành phần"), 130);
        _list.DoubleClick += (s, e) => ShowDetail();
        var hint = new Label { Dock = DockStyle.Bottom, Height = 28, Text = L.T("  Bấm đúp một dòng để xem chi tiết."), TextAlign = ContentAlignment.MiddleLeft };
        Controls.Add(_list);
        Controls.Add(hint);
        Load += (s, e) => LoadRows();
    }

    void LoadRows()
    {
        var path = Path.Combine(ExamLibrary.DataDir, "history.jsonl");
        if (!File.Exists(path)) { _list.Items.Add(new ListViewItem(L.T("(chưa có lần làm bài nào)"))); return; }
        foreach (var line in File.ReadAllLines(path).Reverse())
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            try
            {
                var el = JsonDocument.Parse(line).RootElement.Clone();
                _rows.Add(el);
                string S(string k) => el.TryGetProperty(k, out var v) ? v.ToString() : "";
                var when = DateTime.TryParse(S("time"), out var dt) ? dt.ToString("dd/MM/yyyy HH:mm") : S("time");
                var item = new ListViewItem(when);
                item.SubItems.Add(S("title"));
                item.SubItems.Add(S("mode"));
                item.SubItems.Add(S("score"));
                item.SubItems.Add($"{S("earned")} / {S("max")}");
                item.Tag = _rows.Count - 1;
                _list.Items.Add(item);
            }
            catch { /* bỏ qua dòng hỏng */ }
        }
    }

    void ShowDetail()
    {
        if (_list.SelectedItems.Count == 0 || _list.SelectedItems[0].Tag is not int i) return;
        var el = _rows[i];
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"{el.GetProperty("title")}  -  {el.GetProperty("score")}/1000");
        sb.AppendLine();
        if (el.TryGetProperty("projects", out var ps))
            foreach (var p in ps.EnumerateArray())
            {
                sb.AppendLine($"Project {p.GetProperty("id")}: {p.GetProperty("earned")}/{p.GetProperty("max")}" +
                              (p.TryGetProperty("graded", out var g) && !g.GetBoolean() ? L.T(" (chưa chấm)") : ""));
                if (p.TryGetProperty("tasks", out var ts))
                    foreach (var t in ts.EnumerateArray())
                        sb.AppendLine($"    {t.GetProperty("id")}: {t.GetProperty("earned")}/{t.GetProperty("max")}");
            }
        MessageBox.Show(this, sb.ToString(), L.T("Chi tiết"));
    }
}
