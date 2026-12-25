using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Text;
using ExamEngine;

namespace MosPractice.Desktop;

/// <summary>
/// Vấn đề 10: Đồng hồ điểm 0–1000 kiểu đồng hồ tốc độ xe (GMetrix) với vùng màu đỏ/hổ phách/xanh,
/// vạch mốc đạt 700 rõ ràng, kim hoạt hình (tôn trọng UIEffectsEnabled), nhãn ĐẠT/CHƯA ĐẠT bằng chữ + biểu tượng,
/// và AccessibleName cho trình đọc màn hình.
/// </summary>
public sealed class ScoreGaugeControl : Control
{
    private readonly int _targetScore;
    private readonly int _passMark;
    private readonly int? _delta;
    private readonly bool _isDark;
    private int _displayScore;
    private readonly System.Windows.Forms.Timer _animTimer = new() { Interval = 16 };
    private int _frame;

    public ScoreGaugeControl(int score1000, int passMark = 700, int? previousScore = null, bool isDark = false, bool animate = true)
    {
        _targetScore = Math.Clamp(score1000, 0, 1000);
        _passMark = Math.Clamp(passMark, 100, 950);
        _delta = previousScore.HasValue ? _targetScore - previousScore.Value : null;
        _isDark = isDark;
        DoubleBuffered = true;
        Size = new Size(300, 200);
        AccessibleRole = AccessibleRole.Indicator;
        AccessibleName = $"Điểm tổng {_targetScore} trên 1000, mức đạt {_passMark}, kết quả {(_targetScore >= _passMark ? "Đạt" : "Chưa đạt")}";

        bool allowAnim = animate && SystemInformation.UIEffectsEnabled;
        if (!allowAnim)
        {
            _displayScore = _targetScore;
        }
        else
        {
            _displayScore = 0;
            _animTimer.Tick += (_, _) =>
            {
                _frame++;
                double t = Math.Min(1.0, _frame / 28.0);
                double ease = 1.0 - Math.Pow(1.0 - t, 3);
                _displayScore = (int)Math.Round(_targetScore * ease);
                Invalidate();
                if (t >= 1.0) _animTimer.Stop();
            };
            _animTimer.Start();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _animTimer.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        var bg = _isDark ? Color.FromArgb(0x1E, 0x23, 0x2B) : Color.White;
        var fg = _isDark ? Color.FromArgb(0xF3, 0xF5, 0xF8) : Color.FromArgb(0x11, 0x18, 0x27);
        var muted = _isDark ? Color.FromArgb(0xA7, 0xB1, 0xC2) : Color.FromArgb(0x6B, 0x72, 0x80);
        g.Clear(bg);

        int cx = Width / 2;
        int cy = 136;
        int r = 104;
        var rect = new Rectangle(cx - r, cy - r, r * 2, r * 2);

        float passSweep = (_passMark - 500) / 1000f * 180f;
        float okSweep = (1000 - _passMark) / 1000f * 180f;
        using (var pRed = new Pen(Color.FromArgb(0xDC, 0x26, 0x26), 18)) g.DrawArc(pRed, rect, 180f, 90f);
        using (var pAmb = new Pen(Color.FromArgb(0xD9, 0x77, 0x06), 18)) g.DrawArc(pAmb, rect, 270f, passSweep);
        using (var pGrn = new Pen(Color.FromArgb(0x10, 0x7C, 0x41), 18)) g.DrawArc(pGrn, rect, 270f + passSweep, okSweep);

        // 700 Pass tick mark
        double passAng = Math.PI * (1.0 - _passMark / 1000.0);
        float px1 = cx + (float)((r - 14) * Math.Cos(passAng));
        float py1 = cy - (float)((r - 14) * Math.Sin(passAng));
        float px2 = cx + (float)((r + 13) * Math.Cos(passAng));
        float py2 = cy - (float)((r + 13) * Math.Sin(passAng));
        using (var pTick = new Pen(fg, 3f)) g.DrawLine(pTick, px1, py1, px2, py2);
        using (var fTick = new Font("Segoe UI", 8.2f, FontStyle.Bold))
            TextRenderer.DrawText(g, $"{_passMark} Đạt", fTick, new Point((int)px2 + 2, (int)py2 - 12), fg);

        // 0 and 1000 labels
        using (var fScale = new Font("Segoe UI", 8.2f))
        {
            TextRenderer.DrawText(g, "0", fScale, new Point(cx - r - 8, cy + 4), muted);
            TextRenderer.DrawText(g, "1000", fScale, new Point(cx + r - 18, cy + 4), muted);
        }

        // Animated needle
        double ang = Math.PI * (1.0 - _displayScore / 1000.0);
        float nx = cx + (float)((r - 22) * Math.Cos(ang));
        float ny = cy - (float)((r - 22) * Math.Sin(ang));
        using (var pNeedle = new Pen(fg, 3.8f) { EndCap = LineCap.Round }) g.DrawLine(pNeedle, cx, cy, nx, ny);
        using (var bHub = new SolidBrush(fg)) g.FillEllipse(bHub, cx - 7, cy - 7, 14, 14);

        // Big score number in center
        bool passed = _targetScore >= _passMark;
        var scoreColor = passed ? Color.FromArgb(0x10, 0x7C, 0x41) : Color.FromArgb(0xC5, 0x0F, 0x1F);
        using (var fBig = new Font("Segoe UI", 24f, FontStyle.Bold))
            TextRenderer.DrawText(g, _displayScore.ToString(), fBig, new Rectangle(cx - 72, cy - 70, 144, 40), scoreColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        using (var fSub = new Font("Segoe UI", 8.5f))
            TextRenderer.DrawText(g, "/ 1000 điểm", fSub, new Rectangle(cx - 72, cy - 22, 144, 18), muted, TextFormatFlags.HorizontalCenter);

        // Pass/Fail badge (text + icon, never color-only) + delta
        var badgeText = passed ? "✓ ĐẠT CHUẨN MOS" : "✗ CHƯA ĐẠT";
        var badgeRect = new Rectangle(cx - 88, cy + 16, 176, 26);
        using (var bBg = new SolidBrush(Color.FromArgb(28, scoreColor))) g.FillRectangle(bBg, badgeRect);
        using (var fBadge = new Font("Segoe UI", 9f, FontStyle.Bold))
            TextRenderer.DrawText(g, badgeText, fBadge, badgeRect, scoreColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

        if (_delta.HasValue)
        {
            var dCol = _delta.Value >= 0 ? Color.FromArgb(0x10, 0x7C, 0x41) : Color.FromArgb(0xC5, 0x0F, 0x1F);
            var dTxt = _delta.Value >= 0 ? $"▲ +{_delta.Value} điểm so với lần trước" : $"▼ {_delta.Value} điểm so với lần trước";
            using var fD = new Font("Segoe UI Semibold", 8.3f);
            TextRenderer.DrawText(g, dTxt, fD, new Rectangle(0, cy + 44, Width, 18), dCol, TextFormatFlags.HorizontalCenter);
        }
    }
}

/// <summary>
/// Vấn đề 10: Cửa sổ Báo cáo Kết quả đầy đủ kiểu GMetrix (thay thế hoàn toàn MessageBox dạng chữ).
/// Có cùng cấu trúc & dữ liệu với trang Web /ket-qua/&lt;attemptId&gt;.
/// </summary>
public sealed class AttemptReportForm : Form
{
    public string? RequestedAction { get; private set; } // "retry-missed" | "retry-all" | "study-objective:<id>" | "retry-task:<id>"

    private readonly AttemptReportData _data;
    private readonly bool _isDark;
    private readonly SurfaceTokens _t;
    private readonly SubjectPalette _subj;
    private string _taskFilter = "all";
    private string _objFilter = "";
    private FlowLayoutPanel _tasksFlow = null!;
    private Label _lblTaskHeader = null!;
    private readonly HashSet<string> _expandedKeys = new();

    public AttemptReportForm(AttemptReportData data, bool isDark = false, bool animateGauge = true)
    {
        _data = data;
        _isDark = isDark;
        _t = SubjectTheme.GetTokens(data.App, isDark);
        _subj = SubjectTheme.GetSubject(data.App);

        Text = $"Báo cáo kết quả — {data.ExamTitle} ({data.Score1000}/1000)";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(980, 660);
        Size = new Size(1120, 740);
        AutoScaleMode = AutoScaleMode.None;
        BackColor = _t.Bg;
        ForeColor = _t.Text;
        Font = new Font("Segoe UI", 9.5f);

        BuildUi(animateGauge);
    }

    private void BuildUi(bool animateGauge)
    {
        // 1. Top Header
        var header = new Panel { Dock = DockStyle.Top, Height = 76, BackColor = _t.HeaderBg, Padding = new Padding(18, 10, 18, 10) };
        var lblTitle = new Label
        {
            Text = _data.ExamTitle,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 12.5f, FontStyle.Bold),
            Location = new Point(18, 10),
            Size = new Size(640, 26)
        };
        var modeTxt = _data.Mode == "testing" ? "Testing" : _data.Mode == "assignment" ? "Bài tập" : "Training";
        var lblMeta = new Label
        {
            Text = $"{_subj.Name} ({_data.ExamCode})  ·  Chế độ: {modeTxt}  ·  Lần làm #{_data.AttemptNumber}  ·  {_data.SubmittedAt:dd/MM/yyyy HH:mm}",
            ForeColor = Color.FromArgb(230, 242, 255),
            Font = new Font("Segoe UI", 8.8f),
            Location = new Point(18, 40),
            Size = new Size(640, 22)
        };

        var headerBtns = new FlowLayoutPanel
        {
            Dock = DockStyle.Right, AutoSize = true, WrapContents = false,
            BackColor = Color.Transparent, Padding = new Padding(0, 12, 0, 0)
        };
        if (_data.IncorrectCount > 0)
            headerBtns.Controls.Add(MakeTopBtn($"Ôn lại câu sai ({_data.IncorrectCount})", Color.FromArgb(0xD9, 0x77, 0x06), () => { RequestedAction = "retry-missed"; DialogResult = DialogResult.OK; Close(); }));
        headerBtns.Controls.Add(MakeTopBtn("Làm lại bài", Color.FromArgb(55, 255, 255, 255), () => { RequestedAction = "retry-all"; DialogResult = DialogResult.OK; Close(); }));
        headerBtns.Controls.Add(MakeTopBtn("In / PDF", Color.FromArgb(55, 255, 255, 255), () => ExportPrintableHtml()));
        if (!string.IsNullOrWhiteSpace(_data.WebReportUrl))
            headerBtns.Controls.Add(MakeTopBtn("Mở trên Web ↗", Color.FromArgb(55, 255, 255, 255), () => OpenUrl(_data.WebReportUrl)));

        header.Controls.AddRange(new Control[] { lblTitle, lblMeta, headerBtns });

        // 2. Scrollable Main Body
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(18, 14, 18, 18) };
        var stack = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, Width = 1040
        };
        scroll.Resize += (_, _) =>
        {
            int w = Math.Max(880, scroll.ClientSize.Width - 44);
            stack.Width = w;
            foreach (Control c in stack.Controls) c.Width = w;
        };

        // 2a. Gauge + KPI Strip
        var topCard = new TableLayoutPanel
        {
            Width = 1040, Height = 216, ColumnCount = 2, RowCount = 1,
            BackColor = _t.Surface, Padding = new Padding(12), Margin = new Padding(0, 0, 0, 12)
        };
        topCard.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 316));
        topCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var gauge = new ScoreGaugeControl(_data.Score1000, _data.PassingScore, _data.PreviousScore1000, _isDark, animateGauge) { Dock = DockStyle.Fill };
        topCard.Controls.Add(gauge, 0, 0);

        var kpiGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2, Padding = new Padding(12, 6, 6, 6) };
        for (int i = 0; i < 3; i++) kpiGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f));
        for (int i = 0; i < 2; i++) kpiGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));

        int total = Math.Max(1, Math.Max(_data.Tasks.Count, _data.CorrectCount + _data.IncorrectCount + _data.SkippedCount));
        int acc = (int)Math.Round(_data.CorrectCount * 100.0 / total);
        int avgSec = total > 0 ? _data.ElapsedSeconds / total : 0;
        kpiGrid.Controls.Add(MakeKpiTile("Đúng / Sai", $"{_data.CorrectCount} / {_data.IncorrectCount}", _t.StatusOk), 0, 0);
        kpiGrid.Controls.Add(MakeKpiTile("Bỏ trống / Đánh dấu", $"{_data.SkippedCount} / {_data.FlaggedCount}", _t.Text), 1, 0);
        kpiGrid.Controls.Add(MakeKpiTile("Độ chính xác", $"{acc}%", _t.Accent), 2, 0);
        kpiGrid.Controls.Add(MakeKpiTile("Thời gian dùng", $"{FmtTime(_data.ElapsedSeconds)} / {_data.DurationMinutes}p", _t.Text), 0, 1);
        kpiGrid.Controls.Add(MakeKpiTile("Trung bình / câu", FmtTime(avgSec), _t.Text), 1, 1);
        kpiGrid.Controls.Add(MakeKpiTile("Gợi ý đã dùng", _data.HintsUsed.ToString(), _t.Muted), 2, 1);
        topCard.Controls.Add(kpiGrid, 1, 0);
        stack.Controls.Add(topCard);

        // 2b. Skills / Objectives Breakdown
        if (_data.Objectives.Count > 0)
        {
            var objPanel = new Panel { Width = 1040, MinimumSize = new Size(1040, 60), AutoSize = true, BackColor = _t.Surface, Padding = new Padding(14), Margin = new Padding(0, 0, 0, 12) };
            var objFlow = new FlowLayoutPanel { Location = new Point(14, 14), Width = 1012, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            objFlow.Controls.Add(new Label
            {
                Text = "KỸ NĂNG && MỤC TIÊU MOS (xếp từ yếu nhất — bấm dòng để lọc câu)",
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                ForeColor = _t.Text, AutoSize = true, Margin = new Padding(0, 0, 0, 8)
            });

            foreach (var o in _data.Objectives)
            {
                var row = new Panel { Width = 1000, Height = 46, BackColor = _t.SurfaceAlt, Margin = new Padding(0, 0, 0, 6), Cursor = Cursors.Hand };
                var col = o.Percent >= 80 ? _t.StatusOk : o.Percent >= 60 ? _t.StatusWarn : _t.StatusErr;
                var icon = o.Percent >= 80 ? "✓" : o.Percent >= 60 ? "⚠" : "✗";
                var lblName = new Label
                {
                    Text = $"{o.ObjectiveId} · {(string.IsNullOrWhiteSpace(o.NameVi) ? o.ObjectiveId : o.NameVi)}",
                    Font = new Font("Segoe UI Semibold", 9.2f), ForeColor = _t.Text,
                    Location = new Point(10, 5), Size = new Size(540, 20)
                };
                var lblSub = new Label
                {
                    Text = $"{o.Domain}{(string.IsNullOrWhiteSpace(o.NameEn) ? "" : " · " + o.NameEn)}",
                    Font = new Font("Segoe UI", 8f), ForeColor = _t.Muted,
                    Location = new Point(10, 25), Size = new Size(540, 16)
                };
                var lblPct = new Label
                {
                    Text = $"{icon} {o.StatusLabel} · {o.Percent}% (đúng {o.CorrectTasks}/{o.TotalTasks})",
                    Font = new Font("Segoe UI Semibold", 8.8f), ForeColor = col,
                    Location = new Point(560, 13), Size = new Size(260, 20), TextAlign = ContentAlignment.MiddleRight
                };
                var btnDrill = new Button
                {
                    Text = "Luyện mục tiêu này",
                    Location = new Point(834, 9), Size = new Size(152, 28),
                    FlatStyle = FlatStyle.Flat, BackColor = _t.Surface, ForeColor = _t.Accent,
                    Font = new Font("Segoe UI Semibold", 8.5f), Cursor = Cursors.Hand
                };
                btnDrill.FlatAppearance.BorderColor = _t.Accent;
                var capturedId = o.ObjectiveId;
                btnDrill.Click += (_, _) => { RequestedAction = $"study-objective:{capturedId}"; DialogResult = DialogResult.OK; Close(); };
                void FilterObj() { _objFilter = _objFilter == capturedId ? "" : capturedId; RenderTasks(); }
                row.Click += (_, _) => FilterObj();
                lblName.Click += (_, _) => FilterObj();
                row.Controls.AddRange(new Control[] { lblName, lblSub, lblPct, btnDrill });
                objFlow.Controls.Add(row);
            }
            objPanel.Controls.Add(objFlow);
            stack.Controls.Add(objPanel);
        }

        // 2c. Full Task List (no truncation) + Filters
        var taskSection = new Panel { Width = 1040, MinimumSize = new Size(1040, 120), AutoSize = true, BackColor = _t.Surface, Padding = new Padding(14), Margin = new Padding(0, 0, 0, 12) };
        var taskTop = new FlowLayoutPanel { Location = new Point(14, 12), Size = new Size(1012, 34), WrapContents = false };
        _lblTaskHeader = new Label
        {
            Text = $"DANH SÁCH CÂU ({_data.Tasks.Count}/{_data.Tasks.Count})",
            Font = new Font("Segoe UI", 10f, FontStyle.Bold), ForeColor = _t.Text,
            AutoSize = true, Margin = new Padding(0, 6, 16, 0)
        };
        taskTop.Controls.Add(_lblTaskHeader);
        foreach (var (key, label) in new[]
        {
            ("all", $"Tất cả ({_data.Tasks.Count})"),
            ("wrong", $"Sai ({_data.IncorrectCount})"),
            ("skipped", $"Bỏ trống ({_data.SkippedCount})"),
            ("flagged", $"Đánh dấu ({_data.FlaggedCount})"),
            ("correct", $"Đúng ({_data.CorrectCount})")
        })
        {
            var b = new Button
            {
                Text = label, AutoSize = true, Height = 28, FlatStyle = FlatStyle.Flat,
                BackColor = _t.SurfaceAlt, ForeColor = _t.Text, Margin = new Padding(0, 2, 6, 0), Cursor = Cursors.Hand
            };
            var k = key;
            b.Click += (_, _) => { _taskFilter = k; RenderTasks(); };
            taskTop.Controls.Add(b);
        }

        _tasksFlow = new FlowLayoutPanel { Location = new Point(14, 52), Width = 1012, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(0, 4, 0, 8) };
        taskSection.Controls.Add(taskTop);
        taskSection.Controls.Add(_tasksFlow);
        stack.Controls.Add(taskSection);

        // 2d. Footer: 3 recommended next objectives
        if (_data.NextObjectives.Count > 0)
        {
            var foot = new Panel { Width = 1040, Height = 64, BackColor = _t.Surface, Padding = new Padding(14) };
            var lblNext = new Label
            {
                Text = "3 mục tiêu nên ôn tiếp theo:  " + string.Join("  ·  ", _data.NextObjectives.Select(o => $"{o.ObjectiveId} ({o.Percent}%)")),
                Font = new Font("Segoe UI Semibold", 9.5f), ForeColor = _t.Text,
                Location = new Point(14, 20), Size = new Size(760, 24)
            };
            var btnSg = new Button
            {
                Text = "Tạo Study Guide ngay",
                Location = new Point(820, 14), Size = new Size(196, 36),
                FlatStyle = FlatStyle.Flat, BackColor = _t.Accent, ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 9.2f), Cursor = Cursors.Hand
            };
            btnSg.FlatAppearance.BorderSize = 0;
            btnSg.Click += (_, _) => { RequestedAction = $"study-objective:{_data.NextObjectives[0].ObjectiveId}"; DialogResult = DialogResult.OK; Close(); };
            foot.Controls.AddRange(new Control[] { lblNext, btnSg });
            stack.Controls.Add(foot);
        }

        scroll.Controls.Add(stack);
        Controls.Add(scroll);
        Controls.Add(header);

        // Auto-expand first wrong task so user immediately sees criteria + solution
        var firstWrong = _data.Tasks.FirstOrDefault(t => !t.Passed);
        if (firstWrong != null) _expandedKeys.Add($"{firstWrong.ProjectId}:{firstWrong.TaskId}:{firstWrong.GlobalIndex}");
        RenderTasks();
    }

    private void RenderTasks()
    {
        _tasksFlow.SuspendLayout();
        _tasksFlow.Controls.Clear();
        var list = _data.Tasks.Where(t =>
        {
            if (!string.IsNullOrEmpty(_objFilter) && !t.ObjectiveId.Equals(_objFilter, StringComparison.OrdinalIgnoreCase)) return false;
            return _taskFilter switch
            {
                "wrong" => !t.Passed && !t.Skipped,
                "skipped" => t.Skipped,
                "flagged" => t.Flagged,
                "correct" => t.Passed,
                _ => true
            };
        }).ToList();

        _lblTaskHeader.Text = $"DANH SÁCH CÂU ({list.Count}/{_data.Tasks.Count})" + (string.IsNullOrEmpty(_objFilter) ? "" : $" · Lọc: {_objFilter}");

        foreach (var t in list)
        {
            var key = $"{t.ProjectId}:{t.TaskId}:{t.GlobalIndex}";
            bool isOpen = _expandedKeys.Contains(key);
            var card = new Panel
            {
                Width = 1000, MinimumSize = new Size(1000, 56), AutoSize = true, BackColor = _t.SurfaceAlt,
                Padding = new Padding(12, 8, 12, 10), Margin = new Padding(0, 0, 0, 8)
            };
            var inner = new FlowLayoutPanel { Location = new Point(12, 8), Width = 976, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };

            var statusCol = t.Passed ? _t.StatusOk : t.Skipped ? _t.Muted : _t.StatusErr;
            var statusTxt = t.Passed ? "✓ Đạt" : t.Skipped ? "○ Bỏ trống" : "✗ Sai";
            var head = new Label
            {
                Text = $"{statusTxt}   Câu {t.GlobalIndex}  [{t.ProjectTitle} · {t.ObjectiveId}]   ({t.Earned:0.##}/{t.Max:0.##} đ)   {(isOpen ? "▲ Thu gọn" : "▼ Xem tiêu chí & lời giải")}",
                Font = new Font("Segoe UI Semibold", 9.3f), ForeColor = statusCol,
                AutoSize = true, MaximumSize = new Size(960, 0), Cursor = Cursors.Hand, UseMnemonic = false
            };
            head.Click += (_, _) => { if (!_expandedKeys.Add(key)) _expandedKeys.Remove(key); RenderTasks(); };

            var prompt = new Label
            {
                Text = t.Prompt, Font = new Font("Segoe UI", 9.2f), ForeColor = _t.Text,
                AutoSize = true, MaximumSize = new Size(960, 0), Margin = new Padding(0, 3, 0, 4)
            };
            inner.Controls.AddRange(new Control[] { head, prompt });

            if (isOpen)
            {
                if (t.Criteria.Count > 0)
                {
                    var sb = new StringBuilder("Bạn đã làm (Tiêu chí chấm):\n");
                    foreach (var c in t.Criteria)
                        sb.AppendLine($"  {(c.Passed ? "✓" : "✗")} {c.Label}: {c.Detail}");
                    inner.Controls.Add(new Label
                    {
                        Text = sb.ToString().TrimEnd(), Font = new Font("Segoe UI", 8.8f), ForeColor = _t.Text,
                        AutoSize = true, MaximumSize = new Size(950, 0), Margin = new Padding(6, 4, 0, 6)
                    });
                }
                if (!_data.HideSolutions && t.Solution.Steps.Count > 0)
                {
                    var sb = new StringBuilder("Lời giải chi tiết (Solution):\n");
                    for (int i = 0; i < t.Solution.Steps.Count; i++)
                        sb.AppendLine($"  {i + 1}. {t.Solution.Steps[i]}");
                    if (t.Solution.Shortcuts is { Count: > 0 })
                        sb.AppendLine("  Phím tắt: " + string.Join(" · ", t.Solution.Shortcuts));
                    if (!string.IsNullOrWhiteSpace(t.Solution.Notes))
                        sb.AppendLine("  Lưu ý: " + t.Solution.Notes);
                    if (t.Solution.CommonMistakes is { Count: > 0 })
                        sb.AppendLine("  Lỗi thường gặp: " + string.Join("; ", t.Solution.CommonMistakes));
                    var solLbl = new Label
                    {
                        Text = sb.ToString().TrimEnd(), Font = new Font("Segoe UI", 8.9f),
                        BackColor = _isDark ? Color.FromArgb(0x18, 0x26, 0x38) : Color.FromArgb(0xEE, 0xF5, 0xFC),
                        ForeColor = _t.Text, Padding = new Padding(8, 6, 8, 6),
                        AutoSize = true, MaximumSize = new Size(950, 0), Margin = new Padding(4, 2, 0, 6)
                    };
                    inner.Controls.Add(solLbl);
                }
            }

            card.Controls.Add(inner);
            _tasksFlow.Controls.Add(card);
        }
        _tasksFlow.ResumeLayout();
    }

    private Panel MakeKpiTile(string label, string value, Color valColor)
    {
        var p = new Panel { Dock = DockStyle.Fill, BackColor = _t.SurfaceAlt, Margin = new Padding(4), Padding = new Padding(10, 8, 10, 8) };
        p.Controls.Add(new Label { Text = label, ForeColor = _t.Muted, Font = new Font("Segoe UI", 8.4f), Location = new Point(10, 8), AutoSize = true });
        p.Controls.Add(new Label { Text = value, ForeColor = valColor, Font = new Font("Segoe UI", 13.5f, FontStyle.Bold), Location = new Point(10, 28), AutoSize = true });
        return p;
    }

    private static Button MakeTopBtn(string text, Color back, Action onClick)
    {
        var b = new Button
        {
            Text = text, AutoSize = true, Height = 32, FlatStyle = FlatStyle.Flat,
            BackColor = back, ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 8.8f),
            Margin = new Padding(8, 0, 0, 0), Padding = new Padding(8, 0, 8, 0), Cursor = Cursors.Hand
        };
        b.FlatAppearance.BorderSize = 0;
        b.Click += (_, _) => onClick();
        return b;
    }

    private static string FmtTime(int sec) => sec <= 0 ? "0 giây" : sec < 60 ? $"{sec} giây" : $"{sec / 60}p {sec % 60:00}s";

    private static void OpenUrl(string url) { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { } }

    private void ExportPrintableHtml()
    {
        try
        {
            var path = Path.Combine(Path.GetTempPath(), $"CertiLab-Report-{_data.App}-{DateTime.Now:yyyyMMdd-HHmmss}.html");
            var sb = new StringBuilder();
            sb.AppendLine("<!doctype html><html lang='vi'><head><meta charset='utf-8'><title>Báo cáo CertiLab</title>");
            sb.AppendLine("<style>body{font-family:Segoe UI,sans-serif;max-width:900px;margin:24px auto;color:#111}h1,h2{margin:8px 0}.box{border:1px solid #999;padding:12px;margin:10px 0;border-radius:6px}.ok{font-weight:700}.bad{font-weight:700}@media print{.noprint{display:none}}</style></head><body>");
            sb.AppendLine($"<button class='noprint' onclick='window.print()'>In / Lưu PDF</button>");
            sb.AppendLine($"<h1>{_data.ExamTitle}</h1><p>Môn: {_subj.Name} ({_data.ExamCode}) · Điểm: <b>{_data.Score1000}/1000</b> ({(_data.Passed ? "ĐẠT" : "CHƯA ĐẠT")}) · Thời gian: {FmtTime(_data.ElapsedSeconds)}</p>");
            sb.AppendLine("<h2>Kỹ năng / Mục tiêu</h2><div class='box'>");
            foreach (var o in _data.Objectives) sb.AppendLine($"<div>• <b>{o.ObjectiveId}</b> {o.NameVi}: {o.Percent}% ({o.CorrectTasks}/{o.TotalTasks}) — {o.StatusLabel}</div>");
            sb.AppendLine("</div><h2>Chi tiết từng câu</h2>");
            foreach (var t in _data.Tasks)
            {
                sb.AppendLine($"<div class='box'><div><b>Câu {t.GlobalIndex} [{t.ObjectiveId}]</b> — {(t.Passed ? "✓ ĐẠT" : "✗ CHƯA ĐẠT")} ({t.Earned:0.##}/{t.Max:0.##})</div><div>{t.Prompt}</div>");
                if (!_data.HideSolutions && t.Solution.Steps.Count > 0)
                {
                    sb.AppendLine("<ol>");
                    foreach (var s in t.Solution.Steps) sb.AppendLine($"<li>{s}</li>");
                    sb.AppendLine("</ol>");
                }
                sb.AppendLine("</div>");
            }
            sb.AppendLine("</body></html>");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
            OpenUrl(path);
        }
        catch { }
    }
}
