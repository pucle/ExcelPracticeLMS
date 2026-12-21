using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text.Json;
using System.Windows.Forms;
using ExamEngine;
using ExcelDna.Integration;

namespace ExcelPractice;

/// <summary>Khung Thi đấu Live Quiz phong cách Kahoot (tự động lấy Server URL, layout FlowLayoutPanel sạch, chọn nhân vật trực quan).</summary>
public sealed class LivePaneControl : UserControl
{
    static readonly (string id, string name)[] Characters =
    {
        ("owl", "Cú"),
        ("fox", "Cáo"),
        ("cat", "Mèo"),
        ("panda", "Gấu trúc"),
        ("rocket", "Tên lửa"),
        ("star", "Ngôi sao"),
    };
    static readonly (string id, string name)[] Accessories =
    {
        ("none", "Không"),
        ("glasses", "Kính"),
        ("hat", "Mũ"),
        ("headphone", "Tai nghe"),
        ("cape", "Áo choàng"),
        ("crown", "Vương miện"),
    };
    static readonly (string id, string name)[] Expressions =
    {
        ("happy", "Tươi vui"),
        ("focus", "Tập trung"),
        ("cool", "Tự tin"),
        ("star_eyes", "Mắt sao"),
    };
    static readonly string[] PaletteHex = { "#4338ca", "#1764d1", "#15803d", "#b86e00", "#d92b4b", "#0f766e" };

    static readonly string[] Shapes = { "✦", "⬡", "◈", "◎" };
    static readonly Color[] KahootColors =
    {
        Color.FromArgb(0xD9, 0x2B, 0x4B),
        Color.FromArgb(0x17, 0x64, 0xD1),
        Color.FromArgb(0xB8, 0x6E, 0x00),
        Color.FromArgb(0x15, 0x80, 0x3D),
    };

    static readonly Color KahootPurple = Color.FromArgb(0x43, 0x38, 0xCA);
    static readonly Color KahootPurpleDark = Color.FromArgb(0x1E, 0x1B, 0x4B);
    static readonly Color KahootGreen = Color.FromArgb(0x15, 0x80, 0x3D);
    static readonly Color SurfaceBg = Color.FromArgb(0xF8, 0xFA, 0xFC);
    /// <summary>Nền "sân khấu" tím đậm của trận đấu (thẻ trắng nổi lên trên nền này).</summary>
    static readonly Color StageBg = Color.FromArgb(0x2B, 0x1F, 0x78);
    static readonly Color StageSoft = Color.FromArgb(0xC4, 0xB5, 0xFD);
    static readonly Color BorderCol = Color.FromArgb(0xE2, 0xE8, 0xF0);
    static readonly Color MutedCol = Color.FromArgb(0x64, 0x74, 0x8B);
    static readonly Color InkCol = Color.FromArgb(0x0F, 0x17, 0x2A);

    sealed class AvatarCanvas : Control
    {
        public string Character { get; set; } = "owl";
        public string Accessory { get; set; } = "none";
        public string Expression { get; set; } = "happy";
        public Color BgColor { get; set; } = KahootPurple;

        public AvatarCanvas()
        {
            Size = new Size(68, 68);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int s = Math.Min(Width, Height) - 8;
            int ox = (Width - s) / 2, oy = (Height - s) / 2 + 2;

            if (Accessory == "cape")
            {
                using var capeB = new SolidBrush(Color.FromArgb(0xE2, 0x1B, 0x3C));
                g.FillPolygon(capeB, new[] { new Point(ox + 6, oy + s / 2), new Point(ox + s - 6, oy + s / 2), new Point(ox + s + 2, oy + s), new Point(ox - 2, oy + s) });
            }

            using (var bgB = new SolidBrush(BgColor)) g.FillEllipse(bgB, ox, oy, s, s);
            using (var rimP = new Pen(Color.White, 2.5f)) g.DrawEllipse(rimP, ox, oy, s, s);

            int cx = ox + s / 2, cy = oy + s / 2 + 2;
            int r = s * 32 / 100;
            Color body = Character switch
            {
                "fox" => Color.FromArgb(0xFB, 0x92, 0x3C),
                "cat" => Color.FromArgb(0xFD, 0xE6, 0x8A),
                "panda" => Color.White,
                "rocket" => Color.FromArgb(0xE0, 0xF2, 0xFE),
                "star" => Color.FromArgb(0xFA, 0xCC, 0x15),
                _ => Color.FromArgb(0xC4, 0xB5, 0xFD),
            };
            using (var bodyB = new SolidBrush(body))
            {
                if (Character is "fox" or "cat" or "owl")
                {
                    g.FillPolygon(bodyB, new[] { new Point(cx - r, cy - r / 3), new Point(cx - r + 3, cy - r - 5), new Point(cx - 4, cy - r + 2) });
                    g.FillPolygon(bodyB, new[] { new Point(cx + r, cy - r / 3), new Point(cx + r - 3, cy - r - 5), new Point(cx + 4, cy - r + 2) });
                }
                else if (Character == "panda")
                {
                    using var earB = new SolidBrush(Color.FromArgb(0x1E, 0x29, 0x3B));
                    g.FillEllipse(earB, cx - r - 2, cy - r - 2, 12, 12);
                    g.FillEllipse(earB, cx + r - 10, cy - r - 2, 12, 12);
                }
                g.FillEllipse(bodyB, cx - r, cy - r + 2, r * 2, r * 2 - 2);
            }

            using var eyeB = new SolidBrush(InkCol);
            if (Expression == "cool" || Accessory == "glasses")
            {
                using var glassB = new SolidBrush(Color.FromArgb(0x11, 0x18, 0x27));
                g.FillRectangle(glassB, cx - 14, cy - 5, 12, 7);
                g.FillRectangle(glassB, cx + 2, cy - 5, 12, 7);
                using var barP = new Pen(Color.FromArgb(0x11, 0x18, 0x27), 2f);
                g.DrawLine(barP, cx - 2, cy - 2, cx + 2, cy - 2);
            }
            else if (Expression == "star_eyes")
            {
                using var starB = new SolidBrush(Color.FromArgb(0xE1, 0x1D, 0x48));
                g.FillEllipse(starB, cx - 10, cy - 5, 6, 6);
                g.FillEllipse(starB, cx + 4, cy - 5, 6, 6);
            }
            else
            {
                g.FillEllipse(eyeB, cx - 9, cy - 4, 5, 5);
                g.FillEllipse(eyeB, cx + 4, cy - 4, 5, 5);
            }

            using var mouthP = new Pen(InkCol, 1.8f);
            if (Expression == "focus") g.DrawLine(mouthP, cx - 4, cy + 7, cx + 4, cy + 7);
            else g.DrawArc(mouthP, cx - 5, cy + 1, 10, 6, 15, 150);

            if (Accessory == "crown")
            {
                using var crB = new SolidBrush(Color.FromArgb(0xFA, 0xCC, 0x15));
                g.FillPolygon(crB, new[] { new Point(cx - 11, oy + 4), new Point(cx - 9, oy - 5), new Point(cx - 3, oy), new Point(cx, oy - 7), new Point(cx + 3, oy), new Point(cx + 9, oy - 5), new Point(cx + 11, oy + 4) });
            }
            else if (Accessory == "hat")
            {
                using var hatB = new SolidBrush(Color.FromArgb(0x1E, 0x29, 0x3B));
                g.FillPolygon(hatB, new[] { new Point(cx - 14, oy + 1), new Point(cx, oy - 5), new Point(cx + 14, oy + 1), new Point(cx, oy + 5) });
            }
            else if (Accessory == "headphone")
            {
                using var hpP = new Pen(Color.FromArgb(0x38, 0xBD, 0xF8), 3f);
                g.DrawArc(hpP, ox + 2, oy + 2, s - 4, s / 2, 180, 180);
            }
        }
    }

    readonly Action _onBack;
    readonly System.Windows.Forms.Timer _clockTimer = new() { Interval = 250 };

    // Top bar
    readonly Panel _topBar = new() { Dock = DockStyle.Top, Height = 46, BackColor = KahootPurple, Padding = new Padding(10, 6, 10, 6) };
    readonly Label _headerLabel = new() { AutoSize = false, Dock = DockStyle.Fill, ForeColor = Color.White, Font = new Font("Segoe UI", 10f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft };
    readonly KBadge _timerBadge = new() { Dock = DockStyle.Right, Width = 58, BackColor = Color.FromArgb(0x86, 0x4C, 0xBF), ForeColor = Color.White, Font = new Font("Segoe UI", 11f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleCenter, Text = "--s", Visible = false };
    readonly Button _backBtn = new() { Dock = DockStyle.Right, Width = 66, Text = "Thoát", FlatStyle = FlatStyle.Flat, ForeColor = Color.White, BackColor = KahootPurpleDark, Font = new Font("Segoe UI", 9f, FontStyle.Bold), Cursor = Cursors.Hand };

    readonly Label _wsBar = new() { Dock = DockStyle.Top, Height = 26, BackColor = Color.FromArgb(0xF3, 0xE8, 0xFF), ForeColor = KahootPurpleDark, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleCenter, Text = "Nhập mã PIN 6 số để vào phòng thi đấu" };
    readonly Panel _scroll = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(12), BackColor = StageBg };

    // Join flow (FlowLayoutPanel TopDown -> thứ tự từ trên xuống dưới luôn chính xác!)
    readonly FlowLayoutPanel _joinStack = new() { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = StageBg };
    readonly AvatarCanvas _previewAvatar = new();
    readonly Label _previewNick = new() { AutoSize = true, Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), ForeColor = InkCol };
    readonly Label _previewSub = new() { AutoSize = true, Font = new Font("Segoe UI", 8.5f), ForeColor = MutedCol };
    readonly Panel _customizerPanel = new() { AutoSize = true, BackColor = Color.White, Padding = new Padding(10), Margin = new Padding(0, 0, 0, 10), Visible = false };
    readonly Panel _officialPanel = new() { AutoSize = true, BackColor = Color.White, Margin = new Padding(0, 4, 0, 4), Visible = false };
    readonly Panel _serverPanel = new() { AutoSize = true, BackColor = StageBg, Margin = new Padding(0, 4, 0, 4), Visible = false };

    readonly TextBox _pinBox = new() { MaxLength = 6, Font = new Font("Segoe UI", 16f, FontStyle.Bold), TextAlign = HorizontalAlignment.Center, Height = 38 };
    readonly TextBox _nickBox = new() { Font = new Font("Segoe UI", 10f), MaxLength = 24 };
    readonly TextBox _fullNameBox = new() { Font = new Font("Segoe UI", 9.5f) };
    readonly TextBox _studentCodeBox = new() { Font = new Font("Segoe UI", 9.5f) };
    readonly TextBox _serverUrlBox = new() { Font = new Font("Segoe UI", 9f) };
    readonly KButton _toggleCustomBtn = new() { Text = "Tùy chỉnh nhân vật", FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0xF3, 0xE8, 0xFF), ForeColor = KahootPurpleDark, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), AutoSize = true, Cursor = Cursors.Hand };
    readonly KButton _rndBtn = new() { Text = "Ngẫu nhiên", FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0xF1, 0xF5, 0xF9), ForeColor = InkCol, Font = new Font("Segoe UI", 8.5f), AutoSize = true, Cursor = Cursors.Hand };
    readonly CheckBox _officialCheck = new() { Text = "Thi chính thức (cần Họ tên & MSSV)", AutoSize = true, Font = new Font("Segoe UI", 8.5f), ForeColor = MutedCol, Margin = new Padding(0, 4, 0, 4) };
    readonly KButton _joinBtn = new() { Height = 50, EdgeDepth = 5, Text = "Vào phòng ngay", BackColor = KahootGreen, ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), Cursor = Cursors.Hand };
    readonly KButton _resumeLiveBtn = new() { Height = 42, Text = "Tiếp tục trận đang chơi", BackColor = KahootPurple, ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Cursor = Cursors.Hand, Visible = false };
    readonly Label _joinError = new() { AutoSize = true, ForeColor = Color.FromArgb(0xDC, 0x26, 0x26), Font = new Font("Segoe UI", 9f, FontStyle.Bold), Margin = new Padding(0, 6, 0, 0), Visible = false };

    sealed class ScoreDecayBarControl : Control
    {
        public double Ratio { get; set; } = 1.0;
        public int PotentialPoints { get; set; } = 1000;
        public int SecondsLeft { get; set; } = 0;
        public bool Locked { get; set; }
        public bool Paused { get; set; }

        public ScoreDecayBarControl()
        {
            Height = 64;
            Margin = new Padding(0, 0, 0, 12);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = StageBg;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(KStyle.ParentBack(this));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var card = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            KStyle.Fill(g, card, 14, Color.FromArgb(0x1E, 0x1B, 0x4B));

            string leftTxt = Paused ? "Tạm dừng" : Locked ? "Đã khoá điểm" : $"Còn {SecondsLeft}s";
            using var lf = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            using var pf = new Font("Segoe UI", 16f, FontStyle.Bold);
            TextRenderer.DrawText(g, leftTxt, lf, new Rectangle(14, 6, Math.Max(10, Width / 2 - 14), 24), Color.White,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "+" + PotentialPoints, pf, new Rectangle(Width / 2, 2, Math.Max(10, Width / 2 - 14), 30),
                Locked ? Color.FromArgb(0xBA, 0xE6, 0xFD) : Color.FromArgb(0xFD, 0xE0, 0x47),
                TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPadding);

            var track = new Rectangle(14, Height - 24, Math.Max(20, Width - 30), 12);
            KStyle.Fill(g, track, 6, Color.FromArgb(60, 255, 255, 255));

            double r = Math.Max(0, Math.Min(1.0, Ratio));
            Color barCol = Locked
                ? Color.FromArgb(0x38, 0xBD, 0xF8)
                : (SecondsLeft <= 5 || r <= 0.18)
                    ? Color.FromArgb(0xEF, 0x44, 0x44)
                    : r <= 0.38
                        ? Color.FromArgb(0xF9, 0x73, 0x16)
                        : r <= 0.62
                            ? Color.FromArgb(0xEA, 0xB3, 0x08)
                            : Color.FromArgb(0x22, 0xC5, 0x5E);
            int fillW = Math.Max(12, (int)Math.Round(track.Width * r));
            var fr = new Rectangle(track.X, track.Y, Math.Min(fillW, track.Width), track.Height);
            using (var path = KStyle.Round(fr, 6))
            using (var br = new LinearGradientBrush(fr, KStyle.Lighten(barCol, 0.3), barCol, LinearGradientMode.Vertical))
                g.FillPath(br, path);

            // 5 giây cuối: viền đỏ nhấp nháy để học viên thấy gấp.
            if (!Locked && !Paused && SecondsLeft > 0 && SecondsLeft <= 5)
            {
                int alpha = 110 + (int)(110 * Math.Abs(Math.Sin(Environment.TickCount / 160.0)));
                using var pen = new Pen(Color.FromArgb(alpha, 0xEF, 0x44, 0x44), 2.5f);
                using var cp = KStyle.Round(card, 14);
                g.DrawPath(pen, cp);
            }
        }
    }

    // Arena controls (cũng dùng FlowLayoutPanel TopDown chuẩn xác)
    readonly FlowLayoutPanel _arenaStack = new() { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = StageBg, Visible = false };
    readonly ScoreDecayBarControl _scoreDecayBar = new() { Visible = false };
    readonly Label _statsBanner = new() { AutoSize = true, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = Color.FromArgb(0xE0, 0xE7, 0xFF), Margin = new Padding(0, 0, 0, 8) };
    readonly Label _qHeader = new() { AutoSize = true, Font = new Font("Segoe UI", 9f, FontStyle.Bold), ForeColor = StageSoft, Margin = new Padding(0, 0, 0, 4) };
    readonly KPlate _qPrompt = new() { Font = new Font("Segoe UI", 12f, FontStyle.Bold), ForeColor = InkCol, Margin = new Padding(0, 0, 0, 12) };
    readonly FlowLayoutPanel _inputsHost = new() { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = StageBg };
    readonly KPlate _feedbackLabel = new() { AutoTint = true, Visible = false, Font = new Font("Segoe UI", 10f, FontStyle.Bold), Margin = new Padding(0, 6, 0, 12) };
    readonly KLeaderboard _board = new() { Margin = new Padding(0, 4, 0, 0) };

    readonly List<Button> _charBtns = new();
    readonly List<Button> _accBtns = new();
    readonly List<Button> _expBtns = new();
    readonly List<Button> _colorBtns = new();

    LiveSession? _live;
    string? _pendingRetrySnapshot;
    int _renderedQuestionKey = -99;
    string _renderedStatus = "";
    bool _syncingPhase;
    int _myAnswerIndex = -1;          // question index that st.MyAnswer belongs to (prevents a stale answer leaking into the next question)
    bool _submitting;                 // a submission is in flight (question_ended can arrive before the HTTP response)
    bool _resyncing;
    DateTime _lastResyncUtc = DateTime.MinValue;
    string _renderedQuestionId = "";
    Action<string, JsonElement>? _wsEventHandler;
    Action<string>? _wsStatusHandler;
    string _selectedChar = "owl";
    string _selectedAcc = "none";
    string _selectedExp = "happy";
    string _selectedColorHex = PaletteHex[0];

    public LivePaneControl(Action onBack)
    {
        _onBack = onBack;
        Dock = DockStyle.Fill;
        BackColor = StageBg;

        _backBtn.FlatAppearance.BorderSize = 0;
        _backBtn.Click += (s, e) => LeaveAndBack();
        _topBar.Controls.Add(_headerLabel);
        _topBar.Controls.Add(_timerBadge);
        _topBar.Controls.Add(_backBtn);
        _headerLabel.Text = "ExcelPractice Live";

        BuildJoinUi();
        BuildArenaUi();

        _scroll.Controls.Add(_arenaStack);
        _scroll.Controls.Add(_joinStack);
        _scroll.Resize += (s, e) => SyncWidths();

        Controls.Add(_scroll);
        Controls.Add(_wsBar);
        Controls.Add(_topBar);

        _clockTimer.Tick += (s, e) => UpdateCountdown();
        _clockTimer.Start();

        SyncWidths();

        if (LiveSession.Active != null)
            AttachSession(LiveSession.Active);
        else
            _resumeLiveBtn.Visible = LiveSession.LoadSaved() != null;
    }

    int ContentWidth() => Math.Max(260, _scroll.ClientSize.Width - 28);

    void SyncWidths()
    {
        int w = ContentWidth();
        _joinStack.MaximumSize = new Size(w, 0);
        _arenaStack.MaximumSize = new Size(w, 0);
        _pinBox.Width = w - 24;
        _nickBox.Width = w - 24;
        _fullNameBox.Width = w - 24;
        _studentCodeBox.Width = w - 24;
        _serverUrlBox.Width = w - 8;
        _joinBtn.Width = w - 24;
        _resumeLiveBtn.Width = w - 24;
        _joinError.MaximumSize = new Size(w - 24, 0);
        _scoreDecayBar.Width = w;
        _qPrompt.MaximumSize = new Size(w, 0);
        _qPrompt.MinimumSize = new Size(w, 0);
        _feedbackLabel.MaximumSize = new Size(w, 0);
        _feedbackLabel.MinimumSize = new Size(w, 0);
        _board.Width = w;
        foreach (Control c in _joinStack.Controls)
        {
            if (c is Panel p && p != _serverPanel) p.MinimumSize = new Size(w, 0);
        }
    }

    bool _askedServer;

    /// <summary>Mở hộp hỏi địa chỉ máy chủ. Trả về địa chỉ đã kiểm tra và lưu, hoặc null nếu người dùng chọn "Để sau".</summary>
    string? PromptForServer(string reason)
    {
        using var f = new ServerAddressForm(_serverUrlBox.Text, reason);
        if (f.ShowDialog(this) == DialogResult.OK && f.Result != null)
        {
            _serverUrlBox.Text = f.Result;
            return f.Result;
        }
        return null;
    }

    /// <summary>Lần đầu hiện add-in: nếu máy chưa có địa chỉ máy chủ thật (chỉ localhost) thì hỏi ngay.</summary>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        BeginInvoke(new Action(() =>
        {
            if (_askedServer) return;
            _askedServer = true;
            try
            {
                if (ExamLibrary.NeedsServerSetup(ResolveXllDir()))
                    PromptForServer("Máy này chưa được cấu hình địa chỉ máy chủ của lớp.");
            }
            catch { }
        }));
    }

    static string ResolveXllDir()
    {
        try { return Path.GetDirectoryName(ExcelDnaUtil.XllPath) ?? ""; }
        catch { return ""; }
    }

    void BuildJoinUi()
    {
        var resolvedUrl = ExamLibrary.ResolveServerUrl(ResolveXllDir());
        var st = ExamLibrary.GetStudent();
        _serverUrlBox.Text = resolvedUrl;
        _nickBox.Text = string.IsNullOrWhiteSpace(st.Name) ? "" : st.Name;
        _fullNameBox.Text = st.Name;
        _studentCodeBox.Text = st.Id;

        // Card 1: Nhân vật preview + nút Tùy chỉnh / Ngẫu nhiên
        var previewCard = MakeCard();
        var previewRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight, BackColor = Color.White };
        var metaCol = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.White, Padding = new Padding(8, 2, 0, 0) };
        var btnRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = Color.White, Margin = new Padding(0, 6, 0, 0) };
        _toggleCustomBtn.FlatAppearance.BorderSize = 0;
        _rndBtn.FlatAppearance.BorderSize = 0;
        _toggleCustomBtn.Margin = new Padding(0, 0, 6, 0);
        _toggleCustomBtn.Click += (s, e) => _customizerPanel.Visible = !_customizerPanel.Visible;
        _rndBtn.Click += (s, e) => RandomizeAvatar();
        btnRow.Controls.AddRange(new Control[] { _toggleCustomBtn, _rndBtn });
        metaCol.Controls.AddRange(new Control[] { _previewNick, _previewSub, btnRow });
        previewRow.Controls.AddRange(new Control[] { _previewAvatar, metaCol });
        previewCard.Controls.Add(previewRow);

        // Panel tùy chỉnh nhân vật (ẩn gọn cho đến khi bấm "Tùy chỉnh nhân vật")
        _customizerPanel.Paint += (s, e) => DrawBorder(e.Graphics, _customizerPanel.ClientRectangle);
        var custFlow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.White };

        void AddPillGroup(string heading, (string id, string name)[] items, List<Button> store, Func<string> getCur, Action<string> setCur)
        {
            custFlow.Controls.Add(new Label { Text = heading, AutoSize = true, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = MutedCol, Margin = new Padding(0, 6, 0, 4) });
            var wrap = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = Color.White, MaximumSize = new Size(320, 0) };
            foreach (var (id, name) in items)
            {
                var captured = id;
                var b = new Button
                {
                    Text = name,
                    Tag = captured,
                    FlatStyle = FlatStyle.Flat,
                    AutoSize = true,
                    Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                    Cursor = Cursors.Hand,
                    Margin = new Padding(0, 0, 6, 6),
                    Padding = new Padding(6, 2, 6, 2)
                };
                b.FlatAppearance.BorderSize = 1;
                b.Click += (s, e) => { setCur(captured); SyncPreview(); };
                store.Add(b);
                wrap.Controls.Add(b);
            }
            custFlow.Controls.Add(wrap);
        }

        AddPillGroup("Nhân vật:", Characters, _charBtns, () => _selectedChar, v => _selectedChar = v);
        AddPillGroup("Phụ kiện:", Accessories, _accBtns, () => _selectedAcc, v => _selectedAcc = v);
        AddPillGroup("Biểu cảm:", Expressions, _expBtns, () => _selectedExp, v => _selectedExp = v);

        custFlow.Controls.Add(new Label { Text = "Màu nền:", AutoSize = true, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = MutedCol, Margin = new Padding(0, 6, 0, 4) });
        var swRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = Color.White };
        foreach (var hex in PaletteHex)
        {
            var captured = hex;
            var sw = new Button { Size = new Size(28, 28), BackColor = ColorTranslator.FromHtml(hex), Tag = captured, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Margin = new Padding(0, 0, 6, 4) };
            sw.FlatAppearance.BorderSize = 2;
            sw.Click += (s, e) => { _selectedColorHex = captured; SyncPreview(); };
            _colorBtns.Add(sw);
            swRow.Controls.Add(sw);
        }
        custFlow.Controls.Add(swRow);
        _customizerPanel.Controls.Add(custFlow);

        // Card 2: Form PIN + Nickname (gọn gàng từ trên xuống dưới)
        var formCard = MakeCard();
        var formFlow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.White };

        formFlow.Controls.Add(FieldLabel("Mã PIN phòng Excel Practice Live (6 số):"));
        _pinBox.Margin = new Padding(0, 0, 0, 6);
        formFlow.Controls.Add(_pinBox);

        // Bàn phím số gọn trong Task Pane để nhập PIN nhanh
        var keypad = new TableLayoutPanel { ColumnCount = 3, RowCount = 4, Width = 240, Height = 168, Margin = new Padding(0, 0, 0, 8), BackColor = Color.White };
        for (int c = 0; c < 3; c++) keypad.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        for (int r = 0; r < 4; r++) keypad.RowStyles.Add(new RowStyle(SizeType.Percent, 25f));
        string[] keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "Xoá", "0", "⌫" };
        for (int i = 0; i < keys.Length; i++)
        {
            var k = keys[i];
            var kb = new KButton
            {
                Text = k,
                Dock = DockStyle.Fill,
                EdgeDepth = 3,
                Radius = 9,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                BackColor = Color.FromArgb(0xF1, 0xF5, 0xF9),
                ForeColor = InkCol,
                Cursor = Cursors.Hand,
                Margin = new Padding(2),
            };
            kb.FlatAppearance.BorderColor = BorderCol;
            kb.Click += (s, e) =>
            {
                if (k == "Xoá") _pinBox.Text = "";
                else if (k == "⌫") { if (_pinBox.Text.Length > 0) _pinBox.Text = _pinBox.Text[..^1]; }
                else if (_pinBox.Text.Length < 6) _pinBox.Text += k;
            };
            keypad.Controls.Add(kb, i % 3, i / 3);
        }
        formFlow.Controls.Add(keypad);

        formFlow.Controls.Add(FieldLabel("Tên hiển thị (Nickname):"));
        _nickBox.Margin = new Padding(0, 0, 0, 6);
        formFlow.Controls.Add(_nickBox);

        _officialCheck.CheckedChanged += (s, e) => _officialPanel.Visible = _officialCheck.Checked;
        formFlow.Controls.Add(_officialCheck);

        var offFlow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.White };
        offFlow.Controls.Add(FieldLabel("Họ và tên:"));
        _fullNameBox.Margin = new Padding(0, 0, 0, 6);
        offFlow.Controls.Add(_fullNameBox);
        offFlow.Controls.Add(FieldLabel("MSSV / Mã học viên:"));
        _studentCodeBox.Margin = new Padding(0, 0, 0, 6);
        offFlow.Controls.Add(_studentCodeBox);
        _officialPanel.Controls.Add(offFlow);
        formFlow.Controls.Add(_officialPanel);

        _joinBtn.FlatAppearance.BorderSize = 0;
        _joinBtn.Margin = new Padding(0, 6, 0, 6);
        _joinBtn.Click += async (s, e) => await JoinAsync();
        formFlow.Controls.Add(_joinBtn);

        _resumeLiveBtn.FlatAppearance.BorderSize = 0;
        _resumeLiveBtn.Margin = new Padding(0, 0, 0, 6);
        _resumeLiveBtn.Click += async (s, e) => await ResumeSavedAsync();
        formFlow.Controls.Add(_resumeLiveBtn);

        formFlow.Controls.Add(_joinError);
        formCard.Controls.Add(formFlow);

        // Link ẩn chỉnh cấu hình nâng cao (không lộ địa chỉ máy chủ ra giao diện)
        var srvToggle = new LinkLabel
        {
            Text = "Cài đặt nâng cao",
            AutoSize = true,
            LinkColor = StageSoft,
            Font = new Font("Segoe UI", 8f),
            Margin = new Padding(2, 4, 0, 4)
        };
        srvToggle.LinkClicked += (s, e) => _serverPanel.Visible = !_serverPanel.Visible;
        var srvFlow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = StageBg };
        var srvLabel = FieldLabel("Địa chỉ Server LMS:");
        srvLabel.ForeColor = StageSoft;
        srvFlow.Controls.Add(srvLabel);
        srvFlow.Controls.Add(_serverUrlBox);
        _serverPanel.Controls.Add(srvFlow);

        _nickBox.TextChanged += (s, e) => SyncPreview();
        SyncPreview();

        _joinStack.Controls.AddRange(new Control[] { previewCard, _customizerPanel, formCard, srvToggle, _serverPanel });
    }

    void BuildArenaUi()
    {
        _arenaStack.Controls.AddRange(new Control[] { _scoreDecayBar, _statsBanner, _qHeader, _qPrompt, _inputsHost, _feedbackLabel, _board });
    }

    Panel MakeCard()
    {
        // Thẻ trắng bo tròn, nổi trên nền tím của sân khấu.
        return new KCard { AutoSize = true, BackColor = Color.White, Padding = new Padding(14, 14, 14, 18), Margin = new Padding(0, 0, 0, 12) };
    }

    static void DrawBorder(Graphics g, Rectangle r)
    {
        using var pen = new Pen(BorderCol, 1f);
        g.DrawRectangle(pen, 0, 0, Math.Max(0, r.Width - 1), Math.Max(0, r.Height - 1));
    }

    static Label FieldLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
        ForeColor = Color.FromArgb(0x47, 0x55, 0x69),
        Margin = new Padding(0, 2, 0, 3)
    };

    void RandomizeAvatar()
    {
        var r = new Random();
        _selectedChar = Characters[r.Next(4)].id;
        _selectedAcc = Accessories[r.Next(2)].id;
        _selectedExp = Expressions[r.Next(2)].id;
        _selectedColorHex = PaletteHex[r.Next(PaletteHex.Length)];
        SyncPreview();
    }

    void SyncPreview()
    {
        _previewAvatar.Character = _selectedChar;
        _previewAvatar.Accessory = _selectedAcc;
        _previewAvatar.Expression = _selectedExp;
        _previewAvatar.BgColor = ColorTranslator.FromHtml(_selectedColorHex);
        _previewAvatar.Invalidate();

        _previewNick.Text = string.IsNullOrWhiteSpace(_nickBox.Text) ? "Người chơi mới" : _nickBox.Text.Trim();
        var chLabel = Characters.FirstOrDefault(c => c.id == _selectedChar).name ?? "Cú";
        var accLabel = Accessories.FirstOrDefault(a => a.id == _selectedAcc).name ?? "Không";
        _previewSub.Text = $"{chLabel} · Phụ kiện: {accLabel}";

        void StyleGroup(List<Button> btns, string current)
        {
            foreach (var b in btns)
            {
                bool active = string.Equals(b.Tag as string, current, StringComparison.Ordinal);
                b.BackColor = active ? KahootPurple : Color.FromArgb(0xF8, 0xFA, 0xFC);
                b.ForeColor = active ? Color.White : InkCol;
                b.FlatAppearance.BorderColor = active ? KahootPurple : BorderCol;
            }
        }
        StyleGroup(_charBtns, _selectedChar);
        StyleGroup(_accBtns, _selectedAcc);
        StyleGroup(_expBtns, _selectedExp);
        foreach (var sw in _colorBtns)
        {
            bool active = string.Equals(sw.Tag as string, _selectedColorHex, StringComparison.OrdinalIgnoreCase);
            sw.FlatAppearance.BorderColor = active ? InkCol : Color.White;
            sw.FlatAppearance.BorderSize = active ? 3 : 1;
        }
    }

    void SetJoinError(string msg)
    {
        _joinError.Text = msg;
        _joinError.Visible = !string.IsNullOrWhiteSpace(msg);
    }

    async Task JoinAsync()
    {
        SetJoinError("");
        var srv = string.IsNullOrWhiteSpace(_serverUrlBox.Text)
            ? ExamLibrary.ResolveServerUrl(ResolveXllDir())
            : _serverUrlBox.Text.Trim().TrimEnd('/');
        var pin = _pinBox.Text.Trim();
        var nick = _nickBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(pin) || string.IsNullOrWhiteSpace(nick))
        {
            SetJoinError("Vui lòng nhập Mã PIN 6 số và Tên hiển thị.");
            return;
        }
        _joinBtn.Enabled = false;
        try
        {
            var avatar = new LiveAvatar
            {
                Character = _selectedChar,
                Accessory = _selectedAcc,
                Expression = _selectedExp,
                Color = _selectedColorHex,
            };
            SetJoinError("Đang kiểm tra máy chủ (có thể cần 20–40 giây nếu máy chủ đang ngủ)…");
            // Thử địa chỉ trong ô rồi các địa chỉ đã cấu hình; địa chỉ cũ/sai tự bị thay bằng địa chỉ đúng của gói cài.
            var (found, problem) = await ExamLibrary.FindWorkingServerAsync(ResolveXllDir(), srv);
            if (found == null)
            {
                // Chưa có địa chỉ chạy được: hỏi người dùng thay vì chỉ báo lỗi.
                found = PromptForServer(problem ?? "Không kết nối được máy chủ.");
                if (found == null) { SetJoinError(problem ?? "Không kết nối được máy chủ."); return; }
            }
            if (!string.Equals(found, srv, StringComparison.OrdinalIgnoreCase)) { srv = found; _serverUrlBox.Text = found; }
            SetJoinError("");
            using var http = new LiveHttpClient(srv);
            var resp = await http.JoinByPinAsync(pin, nick, avatar, _fullNameBox.Text.Trim(), _studentCodeBox.Text.Trim(), "practice_live");
            var sess = new LiveSession(srv, resp);
            LiveSession.Active = sess;
            AttachSession(sess);
            try
            {
                // Đã vào phòng rồi: lỗi tải workbook không được hiện như lỗi "nhập PIN".
                await sess.EnsureWorkbookOpenAsync(sess.State.Question?.Payload?.Sheet);
            }
            catch (Exception wex)
            {
                _feedbackLabel.ForeColor = Color.FromArgb(0xD9, 0x2B, 0x4B);
                _feedbackLabel.Text = "Đã vào phòng nhưng chưa mở được workbook của trận: " + wex.Message;
            }
            var (_, savedTok, savedCls) = ExamLibrary.GetLms();
            ExamLibrary.SetLms(srv, savedTok, savedCls);          // nhớ địa chỉ máy chủ đã dùng được
        }
        catch (Exception ex)
        {
            if (ex.Message.Contains("Họ tên", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("MSSV", StringComparison.OrdinalIgnoreCase))
            {
                _officialCheck.Checked = true;
                _officialPanel.Visible = true;
            }
            SetJoinError(ex.Message);
        }
        finally
        {
            _joinBtn.Enabled = true;
        }
    }

    async Task ResumeSavedAsync()
    {
        var saved = LiveSession.LoadSaved();
        if (saved == null) { _resumeLiveBtn.Visible = false; return; }
        SetJoinError("");
        _resumeLiveBtn.Enabled = false;
        try
        {
            var srv = string.IsNullOrWhiteSpace(saved.ServerUrl) ? ExamLibrary.ResolveServerUrl(ResolveXllDir()) : saved.ServerUrl;
            using var http = new LiveHttpClient(srv);
            var state = await http.GetStateAsync(saved.RoomId, saved.PlayerToken);
            if (state.Status == "finished")
            {
                LiveSession.ClearSaved();
                SetJoinError("Trận đấu trước đã kết thúc.");
                _resumeLiveBtn.Visible = false;
                return;
            }
            var sess = new LiveSession(saved, state);
            LiveSession.Active = sess;
            AttachSession(sess);
            await sess.EnsureWorkbookOpenAsync(state.Question?.Payload?.Sheet);
        }
        catch (Exception ex)
        {
            SetJoinError("Không khôi phục được: " + ex.Message);
        }
        finally
        {
            _resumeLiveBtn.Enabled = true;
        }
    }

    void AttachSession(LiveSession sess)
    {
        _live = sess;
        _renderedQuestionKey = -99;
        _renderedStatus = "";
        _renderedQuestionId = "";
        _myAnswerIndex = sess.State.MyAnswer != null ? sess.State.CurrentIndex : -1;
        _submitting = false;
        _joinStack.Visible = false;
        _arenaStack.Visible = true;
        _timerBadge.Visible = true;

        _wsStatusHandler = st => SafeUi(() =>
        {
            _wsBar.Text = st == "connected"
                ? $"PIN {sess.Pin} · Đang kết nối trực tiếp"
                : st == "reconnecting"
                    ? "Mất kết nối — đang kết nối lại..."
                    : $"Trạng thái: {st}";
            _wsBar.BackColor = st == "connected" ? Color.FromArgb(0xDC, 0xFC, 0xE7) : Color.FromArgb(0xFE, 0xF3, 0xC7);
            // Events can be missed while the socket was down: pull the authoritative state as soon as we are back.
            if (st == "connected") _ = ResyncAsync();
        });
        _wsEventHandler = (ev, data) => SafeUi(() => HandleWsEvent(ev, data));

        sess.Ws.OnStatus += _wsStatusHandler;
        sess.Ws.OnEvent += _wsEventHandler;
        sess.Ws.Start();
        RenderState();
    }

    void HandleWsEvent(string ev, JsonElement data)
    {
        if (_live == null) return;
        try
        {
            HandleWsEventCore(ev, data);
        }
        catch
        {
            // A malformed/unknown payload must never freeze the pane on an old question: re-pull the state instead.
            _ = ResyncAsync();
        }
    }

    void HandleWsEventCore(string ev, JsonElement data)
    {
        if (_live == null) return;
        var st = _live.State;
        switch (ev)
        {
            case "host_status":
                bool hostOn = data.TryGetProperty("online", out var ho) && ho.GetBoolean();
                _wsBar.Text = hostOn ? "Đã kết nối thời gian thực" : "⚠ Chủ phòng tạm mất kết nối — vui lòng chờ...";
                _wsBar.BackColor = hostOn ? Color.FromArgb(0xDC, 0xFC, 0xE7) : Color.FromArgb(0xFE, 0xF3, 0xC7);
                break;
            case "room_state":
                var full = JsonSerializer.Deserialize<LiveRoomState>(data.GetRawText(), ExamJson.Read);
                if (full != null) AdoptState(full);
                break;
            case "player_joined":
                if (data.TryGetProperty("players", out var pls))
                    st.Players = JsonSerializer.Deserialize<List<LivePlayer>>(pls.GetRawText(), ExamJson.Read) ?? st.Players;
                if (data.TryGetProperty("playerCount", out var pc)) st.PlayerCount = pc.GetInt32();
                break;
            case "countdown_started":
                st.Status = "countdown";
                st.CountdownEndsAt = data.TryGetProperty("countdownEndsAt", out var cde) ? (cde.GetString() ?? "") : "";
                st.Paused = false;
                st.Reveal = null;
                st.MyAnswer = null;
                _myAnswerIndex = -1;
                break;
            case "question_intro":
                st.Status = "intro";
                st.CurrentIndex = data.GetProperty("index").GetInt32();
                st.Question = JsonSerializer.Deserialize<LiveQuestion>(data.GetProperty("question").GetRawText(), ExamJson.Read);
                st.IntroEndsAt = data.TryGetProperty("introEndsAt", out var ie) ? (ie.GetString() ?? "") : "";
                st.MyAnswer = null;
                _myAnswerIndex = -1;
                st.Reveal = null;
                st.Paused = false;
                _pendingRetrySnapshot = null;
                if (st.Question?.QType == "excel_task")
                    _ = _live.EnsureWorkbookOpenAsync(st.Question.Payload?.Sheet);
                break;
            case "question_started":
                {
                    int newIdx = data.GetProperty("index").GetInt32();
                    // New question => forget the previous question's answer/result (this was the "stuck on question 1" bug).
                    if (newIdx != st.CurrentIndex || st.Status != "question")
                    {
                        st.MyAnswer = null;
                        _myAnswerIndex = -1;
                        _pendingRetrySnapshot = null;
                    }
                    st.Reveal = null;
                }
                st.Status = "question";
                st.CurrentIndex = data.GetProperty("index").GetInt32();
                st.Question = JsonSerializer.Deserialize<LiveQuestion>(data.GetProperty("question").GetRawText(), ExamJson.Read);
                st.QuestionStartedAt = data.GetProperty("questionStartedAt").GetString() ?? "";
                st.QuestionEndsAt = data.GetProperty("questionEndsAt").GetString() ?? "";
                st.Paused = false;
                if (st.Question?.QType == "excel_task")
                    _ = _live.EnsureWorkbookOpenAsync(st.Question.Payload?.Sheet);
                break;
            case "room_paused":
                st.Paused = true;
                if (data.TryGetProperty("remainingMs", out var rem)) st.PausedRemainingMs = rem.GetInt32();
                break;
            case "room_resumed":
                st.Paused = false;
                st.PausedRemainingMs = 0;
                if (data.TryGetProperty("questionStartedAt", out var qs2)) st.QuestionStartedAt = qs2.GetString() ?? st.QuestionStartedAt;
                if (data.TryGetProperty("questionEndsAt", out var qe2)) st.QuestionEndsAt = qe2.GetString() ?? st.QuestionEndsAt;
                break;
            case "leaderboard_toggled":
                if (data.TryGetProperty("status", out var st2)) st.Status = st2.GetString() ?? st.Status;
                if (data.TryGetProperty("leaderboard", out var lbt))
                    st.Leaderboard = JsonSerializer.Deserialize<List<LivePlayer>>(lbt.GetRawText(), ExamJson.Read) ?? st.Leaderboard;
                break;
            case "question_ended":
                st.Status = "reveal";
                if (data.TryGetProperty("reveal", out var rev))
                    st.Reveal = JsonSerializer.Deserialize<LiveReveal>(rev.GetRawText(), ExamJson.Read);
                if (data.TryGetProperty("leaderboard", out var lb))
                {
                    st.Leaderboard = JsonSerializer.Deserialize<List<LivePlayer>>(lb.GetRawText(), ExamJson.Read) ?? st.Leaderboard;
                    st.Me = st.Leaderboard.FirstOrDefault(p => p.Id == _live.PlayerId) ?? st.Me;
                }
                if (data.TryGetProperty("myAnswer", out var ma))
                {
                    st.MyAnswer = JsonSerializer.Deserialize<LiveAnswerResult>(ma.GetRawText(), ExamJson.Read);
                    _myAnswerIndex = st.CurrentIndex;
                }
                break;
            case "leaderboard_update":
                if (data.TryGetProperty("leaderboard", out var lb2))
                {
                    st.Leaderboard = JsonSerializer.Deserialize<List<LivePlayer>>(lb2.GetRawText(), ExamJson.Read) ?? st.Leaderboard;
                    st.Me = st.Leaderboard.FirstOrDefault(p => p.Id == _live.PlayerId) ?? st.Me;
                }
                break;
            case "contest_ended":
                st.Status = "finished";
                if (data.TryGetProperty("leaderboard", out var lb3))
                    st.Leaderboard = JsonSerializer.Deserialize<List<LivePlayer>>(lb3.GetRawText(), ExamJson.Read) ?? st.Leaderboard;
                LiveSession.ClearSaved();
                break;
        }
        RenderState();
    }

    void RenderState()
    {
        if (_live == null) return;
        var st = _live.State;
        var charName = Characters.FirstOrDefault(a => a.id == _live.Avatar.Character).name ?? "Player";
        _headerLabel.Text = $"{_live.Nickname} ({charName})";

        var myAns = CurrentAnswer();
        var me = st.Me ?? st.Leaderboard.FirstOrDefault(p => p.Id == _live.PlayerId);
        int score = me?.Score ?? 0;
        int streak = me?.Streak ?? 0;
        int rank = me?.Rank ?? 0;
        var teamTag = string.IsNullOrWhiteSpace(me?.TeamId) ? "" : $"   ·   {me!.TeamId}";
        var elimTag = me?.Eliminated == true ? "   ·   [ĐÃ BỊ LOẠI]" : "";
        _statsBanner.Text = $"Điểm: {score}   ·   Chuỗi đúng: {streak}   ·   Hạng: {(rank > 0 ? "#" + rank : "-")}{teamTag}{elimTag}";

        if (st.Status == "lobby")
        {
            _scoreDecayBar.Visible = false;
            _qHeader.Text = $"{st.Title}  ·  PIN {st.Pin}";
            _qPrompt.Text = $"Bạn đã vào phòng Excel Practice Live! ({st.PlayerCount} người chơi). Chờ giáo viên bấm Bắt đầu...";
            _inputsHost.Controls.Clear();
            _feedbackLabel.ForeColor = KahootPurple;
            _feedbackLabel.Text = (st.HasWorkbook ? "Workbook thực hành đã sẵn sàng tải xuống.\n" : "")
                + $"Người chơi trong phòng ({st.PlayerCount}): " + string.Join(", ", st.Players.Select(p => p.Nickname));
            _board.SetRows(new List<KLeaderboard.Row>());
            _renderedStatus = "lobby";
            return;
        }

        if (st.Status == "countdown")
        {
            _scoreDecayBar.Visible = false;
            _qHeader.Text = "CHUẨN BỊ BẮT ĐẦU";
            _qPrompt.Text = "Hãy sẵn sàng trên Excel cá nhân...";
            _inputsHost.Controls.Clear();
            _feedbackLabel.Text = "";
            _board.SetRows(new List<KLeaderboard.Row>());
            _renderedStatus = "countdown";
            return;
        }

        if (st.PlayerFinished && st.Status != "finished")
        {
            _scoreDecayBar.Visible = false;
            _qHeader.Text = "HOÀN THÀNH PHẦN THI";
            _qPrompt.Text = $"Bạn đã xong {st.QuestionCount} câu! Điểm hiện tại: {score}";
            _inputsHost.Controls.Clear();
            RenderLeaderboard(st.Leaderboard);
            _renderedStatus = "player_finished";
            return;
        }

        if (st.Status == "finished")
        {
            _scoreDecayBar.Visible = false;
            _qHeader.Text = "TRẬN ĐẤU KẾT THÚC";
            _qPrompt.Text = $"Tổng điểm: {score}  ·  Hạng #{(rank > 0 ? rank : 1)}";
            _inputsHost.Controls.Clear();
            _feedbackLabel.Text = "";
            RenderLeaderboard(st.Leaderboard);
            _renderedStatus = "finished";
            return;
        }

        if (st.Status == "leaderboard")
        {
            _scoreDecayBar.Visible = false;
            _qHeader.Text = "BẢNG XẾP HẠNG";
            _qPrompt.Text = $"Top 5 hiện tại (Bạn đang hạng #{(rank > 0 ? rank : 1)})";
            _inputsHost.Controls.Clear();
            _feedbackLabel.Text = "";
            RenderLeaderboard(st.Leaderboard);
            _renderedStatus = "leaderboard";
            return;
        }

        _scoreDecayBar.Visible = st.Status == "question";
        var q = st.Question;
        if (q != null && (_renderedQuestionKey != st.CurrentIndex || _renderedStatus != st.Status || _renderedQuestionId != q.Id))
        {
            _renderedQuestionKey = st.CurrentIndex;
            _renderedStatus = st.Status;
            _renderedQuestionId = q.Id;
            string phaseHint = st.Status == "intro" ? " (Đọc đề...)" : "";
            _qHeader.Text = $"Câu {st.CurrentIndex + 1}/{st.QuestionCount}  ·  {TypeLabel(q.QType)}{phaseHint}";
            _qPrompt.Text = string.IsNullOrWhiteSpace(q.Payload?.Prompt) ? q.Title : q.Payload.Prompt;
            RebuildInputs(q, locked: st.Status != "question" || myAns != null || _submitting || st.Paused);
            ApplyAnswerMarks(q);
        }

        if (myAns != null)
        {
            var a = myAns;
            _scoreDecayBar.Locked = true;
            if (st.Status == "question" && st.IsSynchronous)
            {
                // Chế độ đồng bộ: chỉ hiển thị trạng thái đã khóa bài, chưa công bố đúng/sai cho đến khi hết câu.
                _feedbackLabel.ForeColor = KahootPurple;
                _feedbackLabel.Text = $"✓ Đã khóa bài nộp ({st.AnsweredCount}/{Math.Max(1, st.PlayerCount)} người đã nộp).\n⏳ Đang chờ các bạn khác hoặc giáo viên công bố kết quả…";
            }
            else
            {
                _feedbackLabel.ForeColor = a.IsCorrect ? KahootGreen : Color.FromArgb(0xD9, 0x2B, 0x4B);
                var criteria = q?.QType == "excel_task" ? $" ({a.CriteriaPassed}/{a.CriteriaTotal} tiêu chí)" : "";
                var over = a.Overtook ? $" · Vượt lên #{a.Rank}!" : "";
                var lines = new List<string>
                {
                    $"{(a.IsCorrect ? "✓ Chính xác!" : a.CriteriaPassed > 0 ? "~ Đạt một phần" : "✕ Chưa đạt")}{criteria}   +{a.PointsAwarded} điểm" +
                    (a.StreakBonus > 0 ? $" (+{a.StreakBonus} streak)" : "") + over
                };
                if (a.CriteriaDetails.Count > 0)
                {
                    foreach (var chk in a.CriteriaDetails)
                        lines.Add($"  {(chk.Passed ? "✓" : "✕")} {chk.Message}");
                }
                else if (q?.QType == "excel_task" && !a.IsCorrect)
                {
                    lines.Add("  Kiểm tra lại đúng sheet và đúng ô theo yêu cầu đề bài.");
                }
                if (st.Status == "reveal" && st.Reveal != null)
                {
                    if (!string.IsNullOrWhiteSpace(st.Reveal.ExpectedFormula))
                        lines.Add($"[*] Đáp án mẫu: {st.Reveal.ExpectedFormula}");
                    if (!string.IsNullOrWhiteSpace(st.Reveal.Explanation))
                        lines.Add($"[!] Giải thích: {st.Reveal.Explanation}");
                    if (st.Reveal.FastestPlayer != null)
                        lines.Add($">> Nhanh nhất: {st.Reveal.FastestPlayer.Nickname} ({st.Reveal.FastestPlayer.ResponseMs / 1000.0:0.00}s) · Tỉ lệ đúng: {st.Reveal.CorrectRate}%");
                }
                _feedbackLabel.Text = string.Join("\n", lines);
            }
        }
        else if (_submitting)
        {
            _feedbackLabel.ForeColor = KahootPurple;
            _feedbackLabel.Text = "Đang chấm bài trên server...";
        }
        else if (st.Status == "reveal")
        {
            _feedbackLabel.ForeColor = Color.FromArgb(0xD9, 0x2B, 0x4B);
            var revLines = new List<string> { "Hết giờ! Bạn chưa nộp câu này (0 điểm)." };
            if (st.Reveal != null)
            {
                if (!string.IsNullOrWhiteSpace(st.Reveal.ExpectedFormula))
                    revLines.Add($"[*] Đáp án mẫu: {st.Reveal.ExpectedFormula}");
                if (!string.IsNullOrWhiteSpace(st.Reveal.Explanation))
                    revLines.Add($"[!] Giải thích: {st.Reveal.Explanation}");
            }
            _feedbackLabel.Text = string.Join("\n", revLines);
        }
        else if (st.Paused)
        {
            _feedbackLabel.ForeColor = KahootPurple;
            _feedbackLabel.Text = "[Tạm dừng] Trận đấu đang tạm dừng...";
        }
        else
        {
            _feedbackLabel.Text = "";
        }

        // Đảm bảo khi chuyển từ chưa nộp -> đã nộp, nút task được cập nhật trạng thái khóa ngay lập tức
        if (q != null && myAns != null && st.Status == "question")
        {
            DisableInputs();
        }
        if (st.Status == "reveal") RenderLeaderboard(st.Leaderboard);
        else _board.SetRows(new List<KLeaderboard.Row>());
    }

    /// <summary>The player's answer, but only if it belongs to the question currently on screen.</summary>
    LiveAnswerResult? CurrentAnswer()
    {
        var st = _live?.State;
        if (st?.MyAnswer == null) return null;
        return _myAnswerIndex == st.CurrentIndex ? st.MyAnswer : null;
    }

    /// <summary>Replaces local state with the server's and re-binds the answer to its question.</summary>
    void AdoptState(LiveRoomState next)
    {
        if (_live == null) return;
        var prev = _live.State;
        bool questionChanged = prev.CurrentIndex != next.CurrentIndex || prev.Status != next.Status;
        _live.UpdateState(next);
        _myAnswerIndex = next.MyAnswer != null ? next.CurrentIndex : -1;
        if (questionChanged)
        {
            _pendingRetrySnapshot = null;
            if ((next.Status == "question" || next.Status == "intro") && next.Question?.QType == "excel_task")
                _ = _live.EnsureWorkbookOpenAsync(next.Question.Payload?.Sheet);
        }
    }

    /// <summary>Pulls the authoritative room state (safety net for missed WebSocket events).</summary>
    async Task ResyncAsync()
    {
        if (_live == null || _resyncing || _submitting) return;
        _resyncing = true;
        try
        {
            using var http = new LiveHttpClient(_live.ServerUrl);
            var latest = await http.GetStateAsync(_live.RoomId, _live.PlayerToken);
            SafeUi(() =>
            {
                if (_live == null || _submitting) return;
                AdoptState(latest);
                RenderState();
            });
        }
        catch { }
        finally
        {
            _resyncing = false;
            _lastResyncUtc = DateTime.UtcNow;
        }
    }

    void RenderLeaderboard(List<LivePlayer> rows)
    {
        var myId = _live?.PlayerId ?? "";
        _board.SetRows(rows.Take(6).Select(r => new KLeaderboard.Row(r.Rank, r.Nickname, r.Score, r.Streak, r.Id == myId)).ToList());
    }

    int _chosenQuestion = -1;
    int _chosenIndex = -1;
    List<int> _chosenIndices = new();

    /// <summary>Sau khi câu kết thúc: tô đáp án đúng (✓ viền trắng), câu mình chọn sai (✕), phần còn lại mờ đi.</summary>
    void ApplyAnswerMarks(LiveQuestion q)
    {
        var st = _live?.State;
        var correct = st?.Reveal?.CorrectIndices;
        if (st == null || st.Status != "reveal" || correct == null) return;
        var tiles = _inputsHost.Controls.OfType<KTile>().ToList();
        bool mine = _chosenQuestion == q.Index;
        for (int i = 0; i < tiles.Count; i++)
        {
            bool isCorrect = correct.Contains(i);
            bool picked = mine && (q.QType == "mcq_multi" ? _chosenIndices.Contains(i) : _chosenIndex == i);
            tiles[i].Mark = isCorrect ? 1 : picked ? 2 : 3;
            tiles[i].Invalidate();
        }
    }

    void RebuildInputs(LiveQuestion q, bool locked)
    {
        _inputsHost.Controls.Clear();
        int w = ContentWidth();
        if (_chosenQuestion != q.Index) { _chosenIndex = -1; _chosenIndices = new(); }

        if (q.QType is "mcq_single" or "true_false")
        {
            for (int i = 0; i < q.Payload.Options.Count; i++)
            {
                int idx = i;
                var tile = new KTile
                {
                    Width = w,
                    Height = 58,
                    Margin = new Padding(0, 0, 0, 12),
                    BackColor = KahootColors[i % 4],
                    ForeColor = Color.White,
                    Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                    Shape = Shapes[i % 4],
                    Tag = idx,
                    Text = q.Payload.Options[i],
                    Enabled = !locked,
                };
                tile.Click += async (s, e) =>
                {
                    _chosenQuestion = q.Index; _chosenIndex = idx;
                    await SubmitQuizAsync(q.Index, new { index = idx });
                };
                if (!locked) tile.StartPop(i * 70);
                _inputsHost.Controls.Add(tile);
            }
        }
        else if (q.QType == "mcq_multi")
        {
            var checks = new List<KTile>();
            for (int i = 0; i < q.Payload.Options.Count; i++)
            {
                var cb = new KTile
                {
                    Width = w,
                    Height = 54,
                    Margin = new Padding(0, 0, 0, 10),
                    BackColor = KahootColors[i % 4],
                    ForeColor = Color.White,
                    Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                    Shape = Shapes[i % 4],
                    Text = q.Payload.Options[i],
                    CheckOnClick = true,
                    Enabled = !locked,
                };
                if (!locked) cb.StartPop(i * 70);
                checks.Add(cb);
                _inputsHost.Controls.Add(cb);
            }
            var ok = new KButton { Width = w, Height = 46, Text = "Chốt đáp án", BackColor = KahootPurple, ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), Enabled = !locked };
            ok.FlatAppearance.BorderSize = 0;
            ok.Click += async (s, e) =>
            {
                var indices = checks.Select((c, i) => (c.Checked, i)).Where(x => x.Checked).Select(x => x.i).ToList();
                _chosenQuestion = q.Index; _chosenIndices = indices;
                await SubmitQuizAsync(q.Index, new { indices });
            };
            _inputsHost.Controls.Add(ok);
        }
        else if (q.QType == "short_text")
        {
            var tb = new TextBox { Width = w, Enabled = !locked, Font = new Font("Segoe UI", 10f) };
            var ok = new KButton { Width = w, Height = 46, Text = "Nộp đáp án", BackColor = KahootPurple, ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Enabled = !locked, Margin = new Padding(0, 6, 0, 0) };
            ok.FlatAppearance.BorderSize = 0;
            ok.Click += async (s, e) => await SubmitQuizAsync(q.Index, new { text = tb.Text });
            _inputsHost.Controls.Add(tb);
            _inputsHost.Controls.Add(ok);
        }
        else if (q.QType == "order")
        {
            var lb = new ListBox { Width = w, Height = 115, Enabled = !locked, Font = new Font("Segoe UI", 9.5f) };
            foreach (var it in q.Payload.Items) lb.Items.Add(it);
            var row = new FlowLayoutPanel { Width = w, Height = 48, WrapContents = false, BackColor = StageBg };
            var up = new KButton { Text = "Lên", Width = 75, Height = 40, EdgeDepth = 3, BackColor = Color.FromArgb(0xE0, 0xE7, 0xFF), ForeColor = KahootPurpleDark, Enabled = !locked };
            var dn = new KButton { Text = "Xuống", Width = 75, Height = 40, EdgeDepth = 3, BackColor = Color.FromArgb(0xE0, 0xE7, 0xFF), ForeColor = KahootPurpleDark, Enabled = !locked };
            var ok = new KButton { Text = "Chốt thứ tự", Width = Math.Max(120, w - 165), Height = 40, BackColor = KahootPurple, ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 9f, FontStyle.Bold), Enabled = !locked };
            ok.FlatAppearance.BorderSize = 0;
            up.Click += (s, e) => MoveList(lb, -1);
            dn.Click += (s, e) => MoveList(lb, +1);
            ok.Click += async (s, e) => await SubmitQuizAsync(q.Index, new { order = lb.Items.Cast<string>().ToList() });
            row.Controls.AddRange(new Control[] { up, dn, ok });
            _inputsHost.Controls.Add(lb);
            _inputsHost.Controls.Add(row);
        }
        else if (q.QType == "excel_task")
        {
            var sheetInfo = new Label { Text = string.IsNullOrWhiteSpace(q.Payload.Sheet) ? "Làm trực tiếp trên workbook trận đấu" : $"Worksheet mục tiêu: {q.Payload.Sheet}", AutoSize = true, ForeColor = StageSoft, Font = new Font("Segoe UI", 9f, FontStyle.Bold), Margin = new Padding(0, 0, 0, 8) };
            var focusBtn = new KButton { Width = w, Height = 42, Text = "Mở workbook / Tới đúng Sheet", BackColor = Color.FromArgb(0x13, 0x68, 0xCE), ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 9f, FontStyle.Bold), Margin = new Padding(0, 0, 0, 6) };
            focusBtn.FlatAppearance.BorderSize = 0;
            focusBtn.Click += async (s, e) =>
            {
                if (_live == null) return;
                try { await _live.EnsureWorkbookOpenAsync(q.Payload.Sheet); }
                catch (Exception ex) { _feedbackLabel.Text = ex.Message; }
            };
            string taskBtnText = locked
                ? $"✓ Đã nộp Task {q.Index + 1} (Đã khóa)"
                : _pendingRetrySnapshot != null
                    ? $"Gửi lại Task {q.Index + 1}"
                    : $"Nộp Task {q.Index + 1}";
            var submitBtn = new KButton
            {
                Width = w,
                Height = 50,
                EdgeDepth = locked ? 2 : 5,
                Text = taskBtnText,
                BackColor = locked ? Color.FromArgb(0x64, 0x74, 0x8B) : KahootGreen,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Enabled = !locked
            };
            submitBtn.FlatAppearance.BorderSize = 0;
            submitBtn.Click += async (s, e) => await SubmitPracticalAsync(q.Index, submitBtn);
            _inputsHost.Controls.AddRange(new Control[] { sheetInfo, focusBtn, submitBtn });
        }
    }

    static void MoveList(ListBox lb, int d)
    {
        int i = lb.SelectedIndex;
        int t = i + d;
        if (i < 0 || t < 0 || t >= lb.Items.Count) return;
        var v = lb.Items[i];
        lb.Items.RemoveAt(i);
        lb.Items.Insert(t, v);
        lb.SelectedIndex = t;
    }

    async Task SubmitQuizAsync(int qIndex, object answer)
    {
        if (_live == null) return;
        DisableInputs();
        _submitting = true;
        try
        {
            using var http = new LiveHttpClient(_live.ServerUrl);
            var res = await http.SubmitQuizAsync(_live.RoomId, _live.PlayerToken, qIndex, answer);
            _submitting = false;
            ApplyAnswerFeedbackAndAdvance(res, qIndex);
        }
        catch (Exception ex)
        {
            _submitting = false;
            _feedbackLabel.ForeColor = Color.FromArgb(0xE2, 0x1B, 0x3C);
            _feedbackLabel.Text = "Lỗi nộp bài: " + ex.Message;
            _renderedQuestionKey = -99;
            RenderState();
            _ = ResyncAsync();
        }
    }

    async Task SubmitPracticalAsync(int qIndex, Button btn)
    {
        if (_live == null) return;
        btn.Enabled = false;
        _submitting = true;
        _feedbackLabel.ForeColor = KahootPurple;
        _feedbackLabel.Text = "Đang chụp workbook & chấm trên server...";
        try
        {
            var snap = _pendingRetrySnapshot != null && File.Exists(_pendingRetrySnapshot)
                ? _pendingRetrySnapshot
                : await _live.CaptureSnapshotAsync();
            _pendingRetrySnapshot = snap;

            using var http = new LiveHttpClient(_live.ServerUrl);
            var res = await http.SubmitPracticalAsync(_live.RoomId, _live.PlayerToken, qIndex, snap);
            try { File.Delete(snap); } catch { }
            _pendingRetrySnapshot = null;
            _submitting = false;
            ApplyAnswerFeedbackAndAdvance(res, qIndex);
        }
        catch (Exception ex)
        {
            _submitting = false;
            _feedbackLabel.ForeColor = Color.FromArgb(0xE2, 0x1B, 0x3C);
            _feedbackLabel.Text = $"Lỗi gửi bài ({ex.Message}). Bản chụp đã giữ lại — bấm để thử gửi lại.";
            btn.Text = "Thử gửi lại bài thực hành";
            btn.Enabled = true;
            _ = ResyncAsync();
        }
    }

    void ApplyAnswerFeedbackAndAdvance(LiveAnswerResult res, int qIndex)
    {
        if (_live == null) return;
        var st = _live.State;
        st.MyAnswer = res;
        _myAnswerIndex = qIndex;
        if (!st.IsSynchronous)
        {
            if (res.PlayerFinished)
                st.PlayerFinished = true;
            else if (res.NextQuestion != null)
            {
                st.CurrentIndex = res.NextQuestion.Index;
                st.Question = res.NextQuestion;
                st.MyAnswer = null;
                _myAnswerIndex = -1;
                _renderedQuestionKey = -99;
                if (res.NextQuestion.QType == "excel_task")
                    _ = _live.EnsureWorkbookOpenAsync(res.NextQuestion.Payload?.Sheet);
            }
        }
        RenderState();
    }

    void DisableInputs()
    {
        foreach (Control c in _inputsHost.Controls)
        {
            // Giữ màu ô mình vừa chốt, làm mờ các ô còn lại.
            if (c is KTile kt)
                kt.Mark = (kt.CheckOnClick ? kt.Checked : (kt.Tag is int ti && ti == _chosenIndex)) ? 4 : 3;
            c.Enabled = false;
            c.Invalidate();
        }
    }

    void UpdateCountdown()
    {
        if (_live == null)
        {
            _timerBadge.Text = "--s";
            return;
        }
        var st = _live.State;

        // Safety net: poll the server now and then so the pane always follows the host, even if a WS event was lost.
        if (_arenaStack.Visible && !_submitting && !_resyncing && st.Status != "finished")
        {
            bool overdue = st.Status == "question" && !st.Paused && _live.RemainingSeconds() == 0;
            double every = overdue ? 2.0 : 6.0;
            if ((DateTime.UtcNow - _lastResyncUtc).TotalSeconds >= every) _ = ResyncAsync();
        }

        if ((st.Status == "countdown" || st.Status == "intro") && !st.Paused && !_syncingPhase)
        {
            string targetIso = st.Status == "countdown" ? st.CountdownEndsAt : st.IntroEndsAt;
            if (DateTimeOffset.TryParse(targetIso, out var phaseEnd) && _live.ServerNowUtc() > phaseEnd.AddMilliseconds(400))
            {
                _syncingPhase = true;
                _ = Task.Run(async () =>
                {
                    try
                    {
                        using var http = new LiveHttpClient(_live.ServerUrl);
                        var latest = await http.GetStateAsync(_live.RoomId, _live.PlayerToken);
                        SafeUi(() =>
                        {
                            AdoptState(latest);
                            RenderState();
                        });
                    }
                    catch { }
                    finally { _syncingPhase = false; }
                });
            }
        }
        if (st.Status != "question")
        {
            _timerBadge.Text = "--s";
            return;
        }
        int left = _live.RemainingSeconds();
        var answered = CurrentAnswer() != null;
        if (answered)
        {
            // Submitted: stop the visible countdown, the player has nothing left to race against.
            _timerBadge.Text = "✓";
            _timerBadge.BackColor = KahootGreen;
        }
        else
        {
            _timerBadge.Text = st.Paused ? "⏸" : $"{left}s";
            _timerBadge.BackColor = left <= 5 ? Color.FromArgb(0xD9, 0x2B, 0x4B) : Color.FromArgb(0x6D, 0x28, 0xD9);
        }
        _timerBadge.ForeColor = Color.White;

        if (_scoreDecayBar.Visible && !answered)
        {
            if (DateTimeOffset.TryParse(st.QuestionStartedAt, out var sAt) && DateTimeOffset.TryParse(st.QuestionEndsAt, out var eAt) && eAt > sAt)
            {
                double limit = Math.Max(1000.0, (eAt - sAt).TotalMilliseconds);
                double remMs = st.Paused && st.PausedRemainingMs > 0
                    ? st.PausedRemainingMs
                    : Math.Max(0.0, Math.Min(limit, (eAt - _live.ServerNowUtc()).TotalMilliseconds));
                double elapsedRatio = Math.Max(0.0, Math.Min(1.0, (limit - remMs) / limit));
                double minRatio = st.Question?.QType == "excel_task" ? st.Settings.PracticalMinSpeedRatio : st.Settings.MinSpeedRatio;
                minRatio = Math.Max(0.1, Math.Min(1.0, minRatio));
                int basePts = st.Question?.Points > 0 ? st.Question.Points : st.Settings.BasePoints;
                int pot = (int)Math.Round(basePts * (1.0 - (1.0 - minRatio) * elapsedRatio));

                _scoreDecayBar.Ratio = remMs / limit;
                _scoreDecayBar.PotentialPoints = pot;
                _scoreDecayBar.SecondsLeft = (int)Math.Ceiling(remMs / 1000.0);
                _scoreDecayBar.Locked = false;
                _scoreDecayBar.Paused = st.Paused;
                _scoreDecayBar.Invalidate();
            }
        }
    }

    static string TypeLabel(string t) => t switch
    {
        "mcq_single" => "Trắc nghiệm",
        "mcq_multi" => "Nhiều đáp án",
        "true_false" => "Đúng / Sai",
        "short_text" => "Điền từ",
        "order" => "Sắp xếp",
        "excel_task" => "Thực hành Excel",
        _ => t,
    };

    void SafeUi(Action a)
    {
        if (IsDisposed) return;
        try
        {
            if (InvokeRequired) BeginInvoke(a);
            else a();
        }
        catch { }
    }

    void LeaveAndBack()
    {
        _clockTimer.Stop();
        if (_live != null)
        {
            _live.Dispose();
            LiveSession.Active = null;
            _live = null;
        }
        _onBack();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_live != null)
            {
                if (_wsEventHandler != null) _live.Ws.OnEvent -= _wsEventHandler;
                if (_wsStatusHandler != null) _live.Ws.OnStatus -= _wsStatusHandler;
            }
            _clockTimer.Stop();
            _clockTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}
