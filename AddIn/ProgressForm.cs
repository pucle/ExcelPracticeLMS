using System.Drawing;
using System.Windows.Forms;
using ExamEngine;

namespace ExcelPractice;

/// <summary>Bảng tiến bộ: điểm theo thời gian, độ thành thạo theo nhóm kỹ năng, thời gian mỗi task, so sánh Practice và Test.</summary>
sealed class ProgressForm : Form
{
    sealed class ChartPanel : Panel
    {
        public Action<Graphics, Rectangle>? Draw;
        public ChartPanel() { DoubleBuffered = true; BackColor = Color.White; Dock = DockStyle.Fill; }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            Draw?.Invoke(e.Graphics, ClientRectangle);
        }
    }

    static readonly Color Green = Color.FromArgb(0x21, 0x73, 0x46);
    static readonly Color Orange = Color.FromArgb(0xE0, 0x8A, 0x1E);
    static readonly Color Blue = Color.FromArgb(0x2B, 0x6C, 0xB0);
    static readonly Color Grid = Color.FromArgb(0xDD, 0xDD, 0xDD);

    public ProgressForm()
    {
        Text = L.P("Tiến bộ của bạn", "Your progress");
        Width = 980;
        Height = 640;
        StartPosition = FormStartPosition.CenterScreen;

        var history = Reporting.LoadHistory(40);
        var stats = StatsStore.Load();
        var tabs = new TabControl { Dock = DockStyle.Fill };

        var t1 = new TabPage(L.P("Điểm theo thời gian", "Score over time"));
        var summary = new Label { Dock = DockStyle.Top, Height = 74, Padding = new Padding(10, 8, 0, 0), Font = new Font("Segoe UI", 10) };
        string Avg(string mode) { var l = history.Where(h => h.Mode == mode).ToList(); return l.Count == 0 ? "-" : $"{l.Average(h => h.Score):0} ({l.Count})"; }
        summary.Text = history.Count == 0
            ? L.P("Chưa có lần làm bài nào. Hãy hoàn thành một bài thi để xem biểu đồ.", "No attempts yet. Finish an exam to see the chart.")
            : $"{L.P("Số lần làm", "Attempts")}: {history.Count}     {L.P("Điểm cao nhất", "Best")}: {history.Max(h => h.Score)}     {L.P("Lần gần nhất", "Latest")}: {history[^1].Score}\n" +
              $"{L.P("Điểm trung bình Practice", "Average Practice")}: {Avg("practice")}     {L.P("Điểm trung bình Test", "Average Test")}: {Avg("test")}";
        var c1 = new ChartPanel { Draw = (g, r) => DrawLine(g, r, history) };
        t1.Controls.Add(c1);
        t1.Controls.Add(summary);
        tabs.TabPages.Add(t1);

        var byObj = stats.Values.GroupBy(s => string.IsNullOrWhiteSpace(s.Objective) ? Reporting.NoObjective : s.Objective!)
            .Select(g => (Name: g.Key, Value: g.Sum(s => s.Attempts) == 0 ? 0 : 100.0 * g.Sum(s => s.Correct) / g.Sum(s => s.Attempts), Note: $"{g.Sum(s => s.Correct)}/{g.Sum(s => s.Attempts)}"))
            .OrderBy(x => x.Value).ToList();
        var t2 = new TabPage(L.P("Theo nhóm kỹ năng", "By topic"));
        t2.Controls.Add(new ChartPanel { Draw = (g, r) => DrawBars(g, r, byObj, 100, "%", L.P("Tỉ lệ làm đúng theo nhóm kỹ năng (thấp nhất ở trên - ôn trước)", "Success rate by topic (lowest first - practice these)")) });
        tabs.TabPages.Add(t2);

        var slow = stats.Where(kv => kv.Value.Attempts > 0 && kv.Value.Seconds > 0)
            .Select(kv => (Name: kv.Value.Title ?? kv.Key, Value: kv.Value.Seconds / kv.Value.Attempts, Note: $"{kv.Value.Seconds / kv.Value.Attempts:0}s"))
            .OrderByDescending(x => x.Value).Take(14).ToList();
        var t3 = new TabPage(L.P("Thời gian mỗi task", "Time per task"));
        t3.Controls.Add(new ChartPanel { Draw = (g, r) => DrawBars(g, r, slow, Math.Max(10, slow.Count == 0 ? 10 : slow.Max(x => x.Value)), "s", L.P("Các task tốn nhiều thời gian nhất (giây, trung bình mỗi lần)", "Slowest tasks (average seconds per attempt)")) });
        tabs.TabPages.Add(t3);

        var due = stats.Where(kv => StatsStore.IsDue(kv.Value)).OrderBy(kv => kv.Value.Box).Take(200).ToList();
        var list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true };
        list.Columns.Add(L.P("Task", "Task"), 420); list.Columns.Add(L.P("Nhóm kỹ năng", "Topic"), 260); list.Columns.Add(L.P("Đúng/Lần", "Correct/Tries"), 90); list.Columns.Add(L.P("Hộp ôn", "Box"), 60);
        foreach (var kv in due) list.Items.Add(new ListViewItem(new[] { kv.Value.Title ?? kv.Key, kv.Value.Objective ?? "", $"{kv.Value.Correct}/{kv.Value.Attempts}", kv.Value.Box.ToString() }));
        var t4 = new TabPage(L.P("Cần ôn lại", "To review"));
        t4.Controls.Add(list);
        tabs.TabPages.Add(t4);

        Controls.Add(tabs);
    }

    static void DrawLine(Graphics g, Rectangle r, List<HistoryPoint> pts)
    {
        var area = new Rectangle(r.Left + 50, r.Top + 30, r.Width - 80, r.Height - 80);
        using var font = new Font("Segoe UI", 9);
        using var gridPen = new Pen(Grid);
        for (int v = 0; v <= 1000; v += 200)
        {
            int y = area.Bottom - (int)(area.Height * v / 1000.0);
            g.DrawLine(gridPen, area.Left, y, area.Right, y);
            g.DrawString(v.ToString(), font, Brushes.Gray, r.Left + 10, y - 8);
        }
        if (pts.Count == 0) return;
        var xy = pts.Select((p, i) => new PointF(area.Left + (pts.Count == 1 ? area.Width / 2f : area.Width * i / (pts.Count - 1f)), area.Bottom - area.Height * p.Score / 1000f)).ToList();
        if (xy.Count > 1) { using var pen = new Pen(Color.Gray, 1.5f); g.DrawLines(pen, xy.ToArray()); }
        for (int i = 0; i < pts.Count; i++)
        {
            using var b = new SolidBrush(pts[i].Mode == "test" ? Orange : pts[i].Mode == "assignment" ? Blue : Green);
            g.FillEllipse(b, xy[i].X - 5, xy[i].Y - 5, 10, 10);
            g.DrawString(pts[i].Score.ToString(), font, Brushes.Black, xy[i].X - 12, xy[i].Y - 22);
            if (i % Math.Max(1, pts.Count / 8) == 0) g.DrawString(pts[i].Time.ToString("dd/MM"), font, Brushes.Gray, xy[i].X - 16, area.Bottom + 6);
        }
        g.FillEllipse(new SolidBrush(Green), area.Left, r.Bottom - 30, 10, 10); g.DrawString("Practice", font, Brushes.Black, area.Left + 14, r.Bottom - 34);
        g.FillEllipse(new SolidBrush(Orange), area.Left + 100, r.Bottom - 30, 10, 10); g.DrawString("Test", font, Brushes.Black, area.Left + 114, r.Bottom - 34);
        g.FillEllipse(new SolidBrush(Blue), area.Left + 170, r.Bottom - 30, 10, 10); g.DrawString("Assignment", font, Brushes.Black, area.Left + 184, r.Bottom - 34);
    }

    static void DrawBars(Graphics g, Rectangle r, List<(string Name, double Value, string Note)> rows, double max, string unit, string title)
    {
        using var font = new Font("Segoe UI", 9);
        using var bold = new Font("Segoe UI", 10, FontStyle.Bold);
        g.DrawString(title, bold, Brushes.Black, r.Left + 10, r.Top + 8);
        if (rows.Count == 0) { g.DrawString(L.P("Chưa có dữ liệu.", "No data yet."), font, Brushes.Gray, r.Left + 10, r.Top + 40); return; }
        int top = r.Top + 40, rowH = Math.Min(34, Math.Max(20, (r.Height - 60) / rows.Count)), left = r.Left + 330, w = r.Width - 420;
        for (int i = 0; i < rows.Count; i++)
        {
            var (name, value, note) = rows[i];
            int y = top + i * rowH;
            var label = name.Length > 52 ? name.Substring(0, 52) + "…" : name;
            g.DrawString(label, font, Brushes.Black, r.Left + 10, y + 4);
            int bw = (int)(w * Math.Min(1.0, value / Math.Max(1e-9, max)));
            var color = unit == "%" ? (value >= 80 ? Green : value >= 60 ? Orange : Color.FromArgb(0xC0, 0x39, 0x2B)) : Orange;
            using var b = new SolidBrush(color);
            g.FillRectangle(b, left, y + 4, Math.Max(2, bw), rowH - 10);
            g.DrawString(unit == "%" ? $"{value:0}%  ({note})" : note, font, Brushes.Black, left + bw + 6, y + 4);
        }
    }
}
