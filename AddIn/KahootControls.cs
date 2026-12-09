using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ExcelPractice;

/// <summary>Hàm vẽ dùng chung cho bộ giao diện kiểu Kahoot của task pane (chỉ dùng System.Drawing, không thư viện ngoài).</summary>
static class KStyle
{
    public static GraphicsPath Round(Rectangle r, int radius)
    {
        int d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static Color Mix(Color a, Color b, double t)
    {
        t = Math.Max(0, Math.Min(1, t));
        return Color.FromArgb(
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));
    }

    public static Color Darken(Color c, double amount) => Mix(c, Color.Black, amount);
    public static Color Lighten(Color c, double amount) => Mix(c, Color.White, amount);

    public static Color ParentBack(Control c)
    {
        var p = c.Parent;
        while (p != null && p.BackColor.A == 0) p = p.Parent;
        return p?.BackColor ?? SystemColors.Control;
    }

    public static void Fill(Graphics g, Rectangle r, int radius, Color color)
    {
        using var path = Round(r, radius);
        using var br = new SolidBrush(color);
        g.FillPath(br, path);
    }
}

/// <summary>Nút bo tròn, nổi 3D (có mép dưới), ấn xuống khi bấm. Dùng thay Button: giữ nguyên Text/Click/Enabled/BackColor.</summary>
class KButton : Button
{
    bool _hover, _down;
    public int Radius { get; set; } = 12;
    public int EdgeDepth { get; set; } = 4;

    /// <summary>Có vẽ kiểu "vô hiệu" (xám) không. Ô đáp án đã chốt vẫn giữ màu để thấy mình chọn gì.</summary>
    protected virtual bool ShowDisabled => !Enabled;

    public KButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        UseVisualStyleBackColor = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

    /// <summary>Vùng mặt nút (đã trừ mép 3D) theo trạng thái hiện tại.</summary>
    protected Rectangle FaceRect()
    {
        int d = Math.Min(EdgeDepth, Math.Max(0, Height / 5));
        int top = _down && !ShowDisabled ? d : 0;
        return new Rectangle(0, top, Math.Max(1, Width - 1), Math.Max(1, Height - 1 - d));
    }

    protected virtual Color FaceColor()
    {
        if (ShowDisabled) return KStyle.Mix(BackColor, Color.FromArgb(0xCB, 0xD5, 0xE1), 0.6);
        return _hover && Enabled && !_down ? KStyle.Lighten(BackColor, 0.1) : BackColor;
    }

    /// <summary>Vẽ nội dung trên mặt nút. Lớp con (ô đáp án) ghi đè để thêm biểu tượng.</summary>
    protected virtual void DrawContent(Graphics g, Rectangle face, Color textColor)
    {
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        var left = TextAlign == ContentAlignment.MiddleLeft || TextAlign == ContentAlignment.TopLeft || TextAlign == ContentAlignment.BottomLeft;
        var r = face;
        if (left) { flags |= TextFormatFlags.Left; r = new Rectangle(face.X + 12, face.Y, Math.Max(1, face.Width - 24), face.Height); }
        else flags |= TextFormatFlags.HorizontalCenter;
        TextRenderer.DrawText(g, Text, Font, r, textColor, flags);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(KStyle.ParentBack(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int d = Math.Min(EdgeDepth, Math.Max(0, Height / 5));
        var face = FaceRect();
        var baseCol = !ShowDisabled ? BackColor : KStyle.Mix(BackColor, Color.FromArgb(0xCB, 0xD5, 0xE1), 0.6);
        if (!_down || ShowDisabled)
            KStyle.Fill(g, new Rectangle(0, d, Math.Max(1, Width - 1), Math.Max(1, Height - 1 - d)), Radius, KStyle.Darken(baseCol, 0.28));
        KStyle.Fill(g, face, Radius, FaceColor());
        DrawContent(g, face, !ShowDisabled ? ForeColor : Color.FromArgb(0x64, 0x74, 0x8B));
    }
}

/// <summary>Ô đáp án to có hình + màu riêng (không chỉ phân biệt bằng màu). Có hiệu ứng nảy khi xuất hiện, và trạng thái đúng/sai sau khi chốt.</summary>
sealed class KTile : KButton
{
    /// <summary>0 = bình thường, 1 = đáp án đúng, 2 = chọn sai, 3 = mờ đi, 4 = đã chốt lựa chọn này (chờ kết quả).</summary>
    public int Mark { get; set; }
    protected override bool ShowDisabled => !Enabled && Mark == 0;
    public string Shape { get; set; } = "";
    public bool CheckOnClick { get; set; }
    public bool Checked { get; set; }

    readonly System.Windows.Forms.Timer _pop = new() { Interval = 16 };
    double _t = 1.0;
    int _delayMs;

    public KTile()
    {
        Radius = 14;
        EdgeDepth = 5;
        TextAlign = ContentAlignment.MiddleLeft;
        _pop.Tick += (s, e) =>
        {
            if (_delayMs > 0) { _delayMs -= 16; return; }
            _t = Math.Min(1.0, _t + 0.11);
            Invalidate();
            if (_t >= 1.0) _pop.Stop();
        };
        Click += (s, e) => { if (CheckOnClick) { Checked = !Checked; Invalidate(); } };
    }

    /// <summary>Nảy vào sau <paramref name="delayMs"/> ms (mỗi ô trễ hơn ô trước một chút).</summary>
    public void StartPop(int delayMs)
    {
        _t = 0; _delayMs = delayMs; _pop.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _pop.Dispose();
        base.Dispose(disposing);
    }

    protected override Color FaceColor()
    {
        var c = base.FaceColor();
        return Mark == 3 ? KStyle.Mix(c, Color.FromArgb(0x1E, 0x1B, 0x4B), 0.55) : c;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (_t < 1.0)
        {
            // nảy: phóng từ 88% lên 100% quanh tâm
            double s = 0.88 + 0.12 * (1 - Math.Pow(1 - _t, 3));
            e.Graphics.TranslateTransform((float)(Width * (1 - s) / 2), (float)(Height * (1 - s) / 2));
            e.Graphics.ScaleTransform((float)s, (float)s);
        }
        base.OnPaint(e);
    }

    protected override void DrawContent(Graphics g, Rectangle face, Color textColor)
    {
        int icon = Math.Min(34, face.Height - 12);
        var ir = new Rectangle(face.X + 10, face.Y + (face.Height - icon) / 2, icon, icon);
        KStyle.Fill(g, ir, 9, Color.FromArgb(70, 0, 0, 0));
        if (!string.IsNullOrEmpty(Shape))
        {
            using var f = new Font("Segoe UI Symbol", 12f, FontStyle.Bold);
            TextRenderer.DrawText(g, Shape, f, ir, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
        var tr = new Rectangle(ir.Right + 10, face.Y, Math.Max(1, face.Width - icon - 52), face.Height);
        TextRenderer.DrawText(g, Text.Trim(), Font, tr, Mark == 3 ? Color.FromArgb(0xC4, 0xC0, 0xE8) : textColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);

        string? mark = Mark == 1 ? "✓" : Mark == 2 ? "✕" : (CheckOnClick && Checked ? "✓" : null);
        if (mark != null)
        {
            int m = 28;
            var mr = new Rectangle(face.Right - m - 10, face.Y + (face.Height - m) / 2, m, m);
            KStyle.Fill(g, mr, m / 2, Mark == 2 ? Color.FromArgb(0xFE, 0xE2, 0xE2) : Color.White);
            using var f = new Font("Segoe UI", 11f, FontStyle.Bold);
            TextRenderer.DrawText(g, mark, f, mr, Mark == 2 ? Color.FromArgb(0xB9, 0x1C, 0x1C) : Color.FromArgb(0x15, 0x80, 0x3D),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
        if (Mark == 1 || Mark == 4)
        {
            using var pen = new Pen(Color.White, 3f);
            using var path = KStyle.Round(new Rectangle(face.X + 1, face.Y + 1, face.Width - 2, face.Height - 2), Radius);
            g.DrawPath(pen, path);
        }
    }
}

/// <summary>Tấm thẻ bo tròn có đổ bóng nhẹ. Dùng cho đề bài (nền trắng) và khung kết quả (tự lấy màu nhạt theo ForeColor + vạch màu bên trái).</summary>
sealed class KPlate : Label
{
    public bool AutoTint { get; set; }
    public Color PlateColor { get; set; } = Color.White;
    public int Radius { get; set; } = 14;

    public KPlate()
    {
        Padding = new Padding(16, 12, 16, 12);
        AutoSize = true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        if (AutoTint) Visible = !string.IsNullOrWhiteSpace(Text);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(KStyle.ParentBack(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var body = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 4));
        KStyle.Fill(g, new Rectangle(0, 3, body.Width, body.Height), Radius, Color.FromArgb(70, 0, 0, 0));
        var fill = AutoTint ? KStyle.Mix(ForeColor, Color.White, 0.9) : PlateColor;
        KStyle.Fill(g, body, Radius, fill);
        if (AutoTint)
        {
            using var path = KStyle.Round(body, Radius);
            var old = g.Clip;
            g.SetClip(new Rectangle(0, 0, 7, Height));
            g.IntersectClip(new Region(path));
            using var br = new SolidBrush(ForeColor);
            g.FillRectangle(br, 0, 0, 7, Height);
            g.Clip = old;
        }
    }
}

/// <summary>Thẻ trắng bo tròn chứa form (thay cho Panel viền vuông).</summary>
sealed class KCard : Panel
{
    public KCard()
    {
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(KStyle.ParentBack(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        KStyle.Fill(g, new Rectangle(0, 3, Math.Max(1, Width - 1), Math.Max(1, Height - 4)), 14, Color.FromArgb(70, 0, 0, 0));
        KStyle.Fill(g, new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 4)), 14, Color.White);
    }
}

/// <summary>Viên tròn đếm giờ ở thanh trên cùng.</summary>
sealed class KBadge : Label
{
    public KBadge() { SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true); }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(KStyle.ParentBack(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        KStyle.Fill(g, new Rectangle(2, 2, Math.Max(1, Width - 5), Math.Max(1, Height - 5)), Math.Max(4, Height / 2), BackColor);
    }
}

/// <summary>Bảng xếp hạng dạng hàng có huy chương, thanh điểm theo tỉ lệ so với người dẫn đầu, và tô nổi hàng của chính mình.</summary>
sealed class KLeaderboard : Control
{
    public readonly record struct Row(int Rank, string Name, int Score, int Streak, bool Me);
    List<Row> _rows = new();
    const int RowH = 42, TitleH = 34;

    public KLeaderboard()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = 0;
        Visible = false;
    }

    public void SetRows(List<Row> rows)
    {
        _rows = rows;
        Visible = rows.Count > 0;
        Height = rows.Count == 0 ? 0 : TitleH + rows.Count * RowH + 8;
        Invalidate();
    }

    static Color Medal(int rank) => rank switch
    {
        1 => Color.FromArgb(0xFA, 0xCC, 0x15),
        2 => Color.FromArgb(0xCB, 0xD5, 0xE1),
        3 => Color.FromArgb(0xF9, 0x97, 0x3C),
        _ => Color.FromArgb(0xE0, 0xE7, 0xFF),
    };

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(KStyle.ParentBack(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var tf = new Font("Segoe UI", 11f, FontStyle.Bold);
        TextRenderer.DrawText(g, "Bảng xếp hạng", tf, new Rectangle(0, 0, Width, TitleH), Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding);

        int best = Math.Max(1, _rows.Count == 0 ? 1 : _rows.Max(r => r.Score));
        using var nf = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        using var sf = new Font("Segoe UI", 10f, FontStyle.Bold);
        for (int i = 0; i < _rows.Count; i++)
        {
            var r = _rows[i];
            var rr = new Rectangle(0, TitleH + i * RowH, Math.Max(1, Width - 1), RowH - 6);
            KStyle.Fill(g, rr, 10, r.Me ? Color.FromArgb(0xFE, 0xF3, 0xC7) : Color.White);
            int barW = (int)((rr.Width - 8) * Math.Min(1.0, (double)r.Score / best));
            if (barW > 12)
            {
                var barR = new Rectangle(rr.X + 4, rr.Bottom - 7, barW, 4);
                KStyle.Fill(g, barR, 2, r.Me ? Color.FromArgb(0xF5, 0x9E, 0x0B) : Color.FromArgb(0x81, 0x8C, 0xF8));
            }
            var mr = new Rectangle(rr.X + 8, rr.Y + (rr.Height - 26) / 2 - 2, 26, 26);
            KStyle.Fill(g, mr, 13, Medal(r.Rank));
            using var rf = new Font("Segoe UI", 9f, FontStyle.Bold);
            TextRenderer.DrawText(g, r.Rank.ToString(), rf, mr, Color.FromArgb(0x1E, 0x1B, 0x4B), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            var score = r.Score.ToString("N0");
            var scoreSize = TextRenderer.MeasureText(score, sf);
            var scoreR = new Rectangle(rr.Right - scoreSize.Width - 12, rr.Y, scoreSize.Width + 4, rr.Height - 4);
            TextRenderer.DrawText(g, score, sf, scoreR, Color.FromArgb(0x43, 0x38, 0xCA), TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPadding);
            string name = r.Streak >= 2 ? $"{r.Name}  ·  chuỗi {r.Streak}" : r.Name;
            var nameR = new Rectangle(mr.Right + 8, rr.Y, Math.Max(1, scoreR.X - mr.Right - 12), rr.Height - 4);
            TextRenderer.DrawText(g, name, nf, nameR, Color.FromArgb(0x0F, 0x17, 0x2A), TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }
}
