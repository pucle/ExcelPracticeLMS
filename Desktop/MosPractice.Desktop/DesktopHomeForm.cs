using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using ExamEngine;

namespace MosPractice.Desktop;

/// <summary>
/// Vấn đề 11: Giao diện màn hình chủ MosPractice Desktop hiện đại (native .NET 8, PerMonitorV2, zero WebView2 dependency):
/// - Cửa sổ co giãn tối thiểu 1100x700, nhớ kích thước & vị trí
/// - Thanh bên trái: Trang chủ, Chọn đề, Bài của tôi, Study Guide, Tiến bộ, Thi đấu (PIN), Thư viện đề, Giáo viên, Cài đặt, Trợ giúp
/// - Thanh trên: Logo MosPractice, tab môn (Excel/Word/PowerPoint), tìm kiếm chung, Cập nhật, VI/EN (đổi ngay), Sáng/Tối, Tài khoản
/// - Trang chủ: Tiếp tục bài đang làm, 3 thẻ chế độ, Mục tiêu nên ôn, Kết quả gần đây, Đề mẫu của môn
/// - Chọn đề: Lưới thẻ đề + ngăn chi tiết bên phải (3 thẻ chọn chế độ + nút "Bắt đầu trong Office")
/// </summary>
public sealed class DesktopHomeForm : Form
{
    public string? LaunchExamPath { get; private set; }
    public string LaunchApp { get; private set; } = "excel";
    public string LaunchMode { get; private set; } = "training";
    public string? LaunchUri { get; private set; }
    public LoadedExamPackage? LaunchPackage { get; private set; }
    public bool LaunchDark { get; private set; }

    private sealed record ExamCatalogItem(
        string Path,
        string App,
        string Title,
        string TitleEn,
        string ExamCode,
        int ProjectCount,
        int TaskCount,
        int DurationMin,
        bool IsBuiltIn,
        bool HasEn,
        string[] Objectives,
        string Summary);

    private sealed record HistoryEntry(string At, string App, string Title, string Mode, int Score1000, bool Passed);

    private readonly string _serverUrl;
    private SavedAuthSession _auth;
    private string _selectedApp;
    private string _selectedNav = "home"; // home | exams | myitems | library | teacher | settings
    private string _selectedMode = "training"; // training | testing | assignment
    private bool _examLangEn;
    private bool _isDark;
    private SurfaceTokens _t = null!;
    private SubjectPalette _subj = null!;
    private List<ExamCatalogItem> _allExams = new();
    private List<ExamCatalogItem> _filteredExams = new();
    private ExamCatalogItem? _selectedExam;
    private string _searchQuery = "";

    private Panel _topBar = null!;
    private Panel _sidebar = null!;
    private Panel _contentHost = null!;
    private TextBox _txtGlobalSearch = null!;
    private Button _btnUpdate = null!;
    private Button _btnLang = null!;
    private Button _btnTheme = null!;
    private Button _btnAccount = null!;
    private Button _btnSubAll = null!;
    private Button _btnSubExcel = null!;
    private Button _btnSubWord = null!;
    private Button _btnSubPpt = null!;
    private Label _lblStatus = null!;
    private readonly Dictionary<string, Button> _navBtns = new();
    private MyItemsPanel? _embeddedMyItems;

    private static string PrefsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MosPractice", "desktop-prefs.json");

    private static string UserExamsDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MosPractice", "Exams");

    private static string HistoryPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MosPractice", "history.jsonl");

    private static string SavedSessionPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MosPractice", "saved-session.json");

    private static bool En => DesktopStrings.IsEnglish;

    public DesktopHomeForm(string? initialApp = null, bool isDark = false, string initialNav = "home")
    {
        _serverUrl = SecureAuthStore.ResolveDefaultServerUrl();
        _auth = SecureAuthStore.Load();
        _selectedApp = string.IsNullOrWhiteSpace(initialApp) ? "all" : SubjectTheme.NormalizeApp(initialApp);
        _isDark = isDark;
        _selectedNav = initialNav;
        _examLangEn = DesktopStrings.IsEnglish;

        Text = En
            ? $"{AppBrand.Name} v{UpdateService.CurrentVersion} — {AppBrand.TaglineEn}"
            : $"{AppBrand.Name} v{UpdateService.CurrentVersion} — {AppBrand.TaglineVi}";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1100, 700);
        Size = new Size(1240, 760);
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Segoe UI", 9.5f);
        LoadWindowBounds();

        BuildShell();
        ReloadCatalog();
        RefreshShellTheme();
        RenderNavContent();

        FormClosing += (_, _) => SaveWindowBounds();
        Shown += async (_, _) =>
        {
            ExamEngine.ApiClient.Shared.WakeStatusChanged += OnWakeStatusChanged;
            await CheckUpdateBadgeAsync();
            if (ExamEngine.ApiClient.Shared.IsLikelyAwake(_serverUrl))
                _ = ExamEngine.ApiClient.Shared.FlushPendingPostsAsync(_auth.Token);
        };
        FormClosed += (_, _) => ExamEngine.ApiClient.Shared.WakeStatusChanged -= OnWakeStatusChanged;
    }

    private void OnWakeStatusChanged(ExamEngine.BackendWakeStatus st)
    {
        if (IsDisposed || !IsHandleCreated) return;
        BeginInvoke(() =>
        {
            if (st.IsAwake)
            {
                _lblStatus.Text = En ? "Ready. Server connected." : "Sẵn sàng. Đã kết nối máy chủ.";
                _lblStatus.ForeColor = _t.StatusOk;
                _ = ExamEngine.ApiClient.Shared.FlushPendingPostsAsync(_auth.Token);
            }
            else if (st.IsOffline)
            {
                _lblStatus.Text = En ? "Offline mode — practice and grading work locally." : "Chế độ offline — làm bài và chấm điểm không cần máy chủ.";
                _lblStatus.ForeColor = _t.Muted;
            }
            else if (st.Failed)
            {
                _lblStatus.Text = st.Message;
                _lblStatus.ForeColor = _t.StatusWarn;
            }
            else
            {
                _lblStatus.Text = st.Message;
                _lblStatus.ForeColor = _t.Accent;
            }
        });
    }

    private void LoadWindowBounds()
    {
        try
        {
            if (!File.Exists(PrefsPath)) return;
            using var doc = JsonDocument.Parse(File.ReadAllText(PrefsPath));
            var r = doc.RootElement;
            if (r.TryGetProperty("homeW", out var pw) && r.TryGetProperty("homeH", out var ph))
            {
                int w = Math.Clamp(pw.GetInt32(), 1100, Screen.PrimaryScreen?.WorkingArea.Width ?? 1920);
                int h = Math.Clamp(ph.GetInt32(), 700, Screen.PrimaryScreen?.WorkingArea.Height ?? 1080);
                Size = new Size(w, h);
            }
        }
        catch { }
    }

    private void SaveWindowBounds()
    {
        try
        {
            var dict = new Dictionary<string, object?>();
            if (File.Exists(PrefsPath))
            {
                var existing = JsonSerializer.Deserialize<Dictionary<string, object?>>(File.ReadAllText(PrefsPath));
                if (existing != null) foreach (var kv in existing) dict[kv.Key] = kv.Value;
            }
            if (WindowState == FormWindowState.Normal)
            {
                dict["homeW"] = Width;
                dict["homeH"] = Height;
            }
            dict["preferredApp"] = _selectedApp;
            Directory.CreateDirectory(Path.GetDirectoryName(PrefsPath)!);
            File.WriteAllText(PrefsPath, JsonSerializer.Serialize(dict, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    private void BuildShell()
    {
        // --- Top Bar (56px) ---
        _topBar = new Panel { Dock = DockStyle.Top, Height = 56, Padding = new Padding(16, 10, 16, 10) };
        var lblBrand = new Label
        {
            Text = AppBrand.Name,
            Font = new Font("Segoe UI", 13f, FontStyle.Bold),
            ForeColor = Color.White,
            AutoSize = true,
            Location = new Point(16, 15)
        };

        var subjFlow = new FlowLayoutPanel
        {
            Location = new Point(152, 11),
            Size = new Size(412, 34),
            WrapContents = false,
            BackColor = Color.Transparent
        };
        _btnSubAll = MakeSubjectTab(En ? "All (3)" : "3 môn", "all", CertiLabTheme.BrandInk);
        _btnSubExcel = MakeSubjectTab("Excel", "excel", CertiLabTheme.Excel);
        _btnSubWord = MakeSubjectTab("Word", "word", CertiLabTheme.Word);
        _btnSubPpt = MakeSubjectTab("PowerPoint", "powerpoint", CertiLabTheme.PowerPoint);
        subjFlow.Controls.AddRange(new Control[] { _btnSubAll, _btnSubExcel, _btnSubWord, _btnSubPpt });

        var rightBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            WrapContents = false,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 3, 0, 0)
        };
        _txtGlobalSearch = new TextBox
        {
            Width = 152,
            PlaceholderText = En ? "Search exams..." : "Tìm đề, mục tiêu...",
            Font = CertiLabTheme.MakeFont(9f),
            Margin = new Padding(0, 3, 8, 0)
        };
        _txtGlobalSearch.TextChanged += (_, _) =>
        {
            _searchQuery = (_txtGlobalSearch.Text ?? "").Trim();
            ApplyFilter();
            if (_selectedNav != "exams" && !string.IsNullOrEmpty(_searchQuery))
            {
                _selectedNav = "exams";
                RefreshNavActive();
            }
            RenderNavContent();
        };

        _btnUpdate = MakeTopBtn($"v{UpdateService.CurrentVersion}", () => _ = CheckUpdateInteractiveAsync());
        _btnLang = MakeTopBtn(En ? "EN" : "VI", () =>
        {
            DesktopStrings.IsEnglish = !DesktopStrings.IsEnglish;
            _examLangEn = DesktopStrings.IsEnglish;
            _btnLang.Text = En ? "EN" : "VI";
            Text = En
                ? $"{AppBrand.Name} v{UpdateService.CurrentVersion} — {AppBrand.TaglineEn}"
                : $"{AppBrand.Name} v{UpdateService.CurrentVersion} — {AppBrand.TaglineVi}";
            _lblStatus.Text = En
                ? "Ready. Live grading works directly in Excel, Word, and PowerPoint without Ctrl+S."
                : "Sẵn sàng. Chấm trực tiếp trong Excel, Word, PowerPoint không cần nhấn Ctrl+S.";
            _txtGlobalSearch.PlaceholderText = En ? "Search exams..." : "Tìm đề, mục tiêu...";
            RebuildSidebar();
            RefreshShellTheme();
            RenderNavContent();
        });
        _btnTheme = MakeTopBtn(_isDark ? "Light" : "Dark", () =>
        {
            _isDark = !_isDark;
            _btnTheme.Text = _isDark ? "Light" : "Dark";
            RefreshShellTheme();
            RenderNavContent();
        });
        _btnAccount = MakeTopBtn(AccountText(), OpenAccountDialog);
        rightBar.Controls.AddRange(new Control[] { _txtGlobalSearch, _btnUpdate, _btnLang, _btnTheme, _btnAccount });

        _topBar.Controls.Add(lblBrand);
        _topBar.Controls.Add(subjFlow);
        _topBar.Controls.Add(rightBar);

        // --- Sidebar (216px) ---
        _sidebar = new Panel { Dock = DockStyle.Left, Width = 216, Padding = new Padding(10, 12, 10, 12) };
        RebuildSidebar();

        // --- Content Host ---
        _contentHost = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(22, 18, 22, 18) };

        // --- Status Bar ---
        var statusBar = new Panel { Dock = DockStyle.Bottom, Height = 26, Padding = new Padding(14, 4, 14, 4) };
        _lblStatus = new Label
        {
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 8.5f),
            Text = En ? "Ready. Live grading works directly in Excel, Word, and PowerPoint without Ctrl+S." : "Sẵn sàng. Chấm trực tiếp trong Excel, Word, PowerPoint không cần nhấn Ctrl+S."
        };
        statusBar.Controls.Add(_lblStatus);

        Controls.Add(_contentHost);
        Controls.Add(_sidebar);
        Controls.Add(_topBar);
        Controls.Add(statusBar);
    }

    private void RebuildSidebar()
    {
        _sidebar.Controls.Clear();
        _navBtns.Clear();
        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true
        };

        bool isTeacher = _auth.IsSignedIn &&
            (_auth.Role.Equals("teacher", StringComparison.OrdinalIgnoreCase) || _auth.Role.Equals("admin", StringComparison.OrdinalIgnoreCase));

        var items = new List<(string Key, string Label, Action? Direct)>
        {
            ("home", En ? "Home" : "Trang chủ", null),
            ("exams", En ? "Exams" : "Chọn đề", null),
            ("myitems", En ? "My Items" : "Bài của tôi", null),
            ("studyguide", En ? "Study Guide" : "Bản đồ mục tiêu", () => OpenWebPath("/bai-cua-toi")),
            ("progress", En ? "Progress" : "Tiến bộ", () => OpenWebPath("/ho-so")),
            ("live", En ? "Live Quiz (PIN)" : "Thi đấu (PIN)", () => OpenWebPath("/thi-dau")),
            ("library", En ? "Exam Library" : "Thư viện đề", null),
        };
        if (isTeacher)
            items.Add(("teacher", En ? "Teacher Tools" : "Giáo viên", null));
        items.Add(("settings", En ? "Settings" : "Cài đặt", null));
        items.Add(("help", En ? "Help & Guides" : "Trợ giúp", () => { using var g = new PerAppGuideDialog(_selectedApp); g.ShowDialog(this); }));

        foreach (var (key, label, direct) in items)
        {
            var b = new Button
            {
                Text = "  " + label,
                Image = CertiLabTheme.CreateVectorIcon(key, CertiLabTheme.BrandInk, 16),
                ImageAlign = ContentAlignment.MiddleLeft,
                TextImageRelation = TextImageRelation.ImageBeforeText,
                Width = 192,
                Height = 38,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 0, 8, 0),
                FlatStyle = FlatStyle.Flat,
                Font = CertiLabTheme.MakeFont(9.4f, FontStyle.Regular),
                Margin = new Padding(0, 0, 0, 4),
                Cursor = Cursors.Hand,
                UseMnemonic = false
            };
            b.FlatAppearance.BorderSize = 0;
            var k = key;
            b.Click += (_, _) =>
            {
                if (direct != null) { direct(); return; }
                _selectedNav = k;
                RefreshNavActive();
                RenderNavContent();
            };
            _navBtns[key] = b;
            flow.Controls.Add(b);
        }

        _sidebar.Controls.Add(flow);
        RefreshNavActive();
    }

    private Button MakeSubjectTab(string text, string appKey, Color color)
    {
        var b = new Button
        {
            Text = text,
            AutoSize = false,
            Size = new Size(96, 30),
            FlatStyle = FlatStyle.Flat,
            Font = CertiLabTheme.MakeFont(8.9f, FontStyle.Bold),
            Margin = new Padding(0, 0, 6, 0),
            Tag = (appKey, color),
            Cursor = Cursors.Hand,
            UseMnemonic = false
        };
        b.FlatAppearance.BorderSize = 0;
        b.Click += (_, _) =>
        {
            _selectedApp = appKey;
            ApplyFilter();
            RefreshShellTheme();
            RenderNavContent();
        };
        return b;
    }

    private static Button MakeTopBtn(string text, Action onClick)
    {
        var b = new Button
        {
            Text = text,
            AutoSize = true,
            MinimumSize = new Size(38, 30),
            Height = 30,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(46, 255, 255, 255),
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 8.8f),
            Margin = new Padding(6, 0, 0, 0),
            Padding = new Padding(8, 0, 8, 0),
            Cursor = Cursors.Hand,
            UseMnemonic = false
        };
        b.FlatAppearance.BorderSize = 0;
        b.Click += (_, _) => onClick();
        return b;
    }

    private string AccountText() => _auth.IsSignedIn ? _auth.DisplayName : (En ? "Sign in" : "Đăng nhập");

    private void RefreshShellTheme()
    {
        // Header luôn cố định màu xanh mực thương hiệu CertiLab (#14213D), màu môn chỉ làm điểm nhấn
        _t = CertiLabTheme.GetSurfaceTokens(_selectedApp, _isDark);
        if (_selectedApp == "all")
        {
            _subj = new SubjectPalette(
                "all",
                En ? "All 3 MOS subjects" : "Tất cả 3 môn MOS",
                "MO-210 / MO-110 / MO-310",
                CertiLabTheme.BrandInk,
                CertiLabTheme.BrandAccent,
                En ? "Choose Excel, Word, or PowerPoint exam to start." : "Chọn đề Excel, Word hoặc PowerPoint để bắt đầu.");
        }
        else
        {
            _subj = SubjectTheme.GetSubject(_selectedApp);
        }
        _topBar.BackColor = CertiLabTheme.BrandInk;
        _sidebar.BackColor = _t.Surface;
        _contentHost.BackColor = _t.Bg;
        BackColor = _t.Bg;
        ForeColor = _t.Text;
        _lblStatus.ForeColor = _t.Muted;
        _btnAccount.Text = AccountText();
        _btnSubAll.Text = En ? "All (3)" : "3 môn";

        foreach (var b in new[] { _btnSubAll, _btnSubExcel, _btnSubWord, _btnSubPpt })
        {
            var (key, dotColor) = ((string, Color))b.Tag!;
            bool active = key == _selectedApp;
            b.BackColor = active ? Color.White : Color.FromArgb(34, 255, 255, 255);
            b.ForeColor = active ? (key == "all" ? CertiLabTheme.BrandInk : dotColor) : Color.White;
        }
        RefreshNavActive();
    }

    private void RefreshNavActive()
    {
        if (_t == null) return;
        foreach (var kv in _navBtns)
        {
            bool active = kv.Key == _selectedNav;
            var fg = active ? _t.Accent : _t.Text;
            kv.Value.BackColor = active ? Color.FromArgb(20, _t.Accent) : Color.Transparent;
            kv.Value.ForeColor = fg;
            kv.Value.Image?.Dispose();
            kv.Value.Image = CertiLabTheme.CreateVectorIcon(kv.Key, fg, 16);
        }
    }

    // ---------- Content Views ----------
    private void RenderNavContent()
    {
        _contentHost.SuspendLayout();
        _contentHost.Controls.Clear();
        switch (_selectedNav)
        {
            case "exams": RenderExamsView(); break;
            case "myitems": RenderMyItemsView(); break;
            case "library": RenderLibraryView(); break;
            case "teacher": RenderTeacherView(); break;
            case "settings": RenderSettingsView(); break;
            default: RenderHomeDashboard(); break;
        }
        _contentHost.ResumeLayout();
    }

    private void RenderHomeDashboard()
    {
        var stack = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Width = Math.Max(820, _contentHost.ClientSize.Width - 52)
        };
        int W = stack.Width;

        // 1. Hero / Continue Banner
        var hero = new Panel { Width = W, Height = 122, BackColor = _t.Surface, Margin = new Padding(0, 0, 0, 16) };
        var stripe = new Panel { Dock = DockStyle.Left, Width = 6, BackColor = _t.Accent };
        var hasSaved = File.Exists(SavedSessionPath);
        var heroTitle = new Label
        {
            Text = hasSaved
                ? (En ? "Continue your last practice session" : "Tiếp tục bài đang làm gần nhất")
                : (En ? $"Ready for {_subj.Name} ({_subj.ExamCode})?" : $"Sẵn sàng luyện thi {_subj.Name} ({_subj.ExamCode})?"),
            Font = new Font("Segoe UI", 13.5f, FontStyle.Bold),
            ForeColor = _t.Text,
            Location = new Point(22, 16),
            Size = new Size(W - 266, 34),
            AutoEllipsis = true,
            UseMnemonic = false
        };
        var heroSub = new Label
        {
            Text = En
                ? "Work directly inside real Microsoft Office and grade immediately — no Ctrl+S required."
                : "Làm bài trực tiếp trong Microsoft Office thật, bấm kiểm tra ngay lập tức — không cần nhấn Ctrl+S.",
            Font = new Font("Segoe UI", 9.6f),
            ForeColor = _t.Muted,
            Location = new Point(22, 52),
            Size = new Size(W - 260, 24)
        };
        var btnHeroCta = MakeAccentBtn(En ? "▶  Browse exams" : "▶  Chọn đề bắt đầu", _t.Accent, new Size(212, 40), () =>
        {
            _selectedNav = "exams";
            RefreshNavActive();
            RenderNavContent();
        });
        btnHeroCta.Location = new Point(W - 236, 40);
        var lblMeta = new Label
        {
            Text = En
                ? $"{_filteredExams.Count} exams available · Training, Testing & Assignment"
                : $"Hiện có {_filteredExams.Count} đề {_subj.ExamCode} · Đầy đủ Training, Testing & Bài tập",
            Font = new Font("Segoe UI", 8.8f),
            ForeColor = _t.Accent,
            Location = new Point(22, 82),
            AutoSize = true,
            UseMnemonic = false
        };
        hero.Controls.AddRange(new Control[] { stripe, heroTitle, heroSub, lblMeta, btnHeroCta });
        stack.Controls.Add(hero);

        // 2. Three Quick Mode Cards
        var modeRow = new TableLayoutPanel { Width = W, Height = 128, ColumnCount = 3, RowCount = 1, Margin = new Padding(0, 0, 0, 16) };
        for (int i = 0; i < 3; i++) modeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        int defaultDur = _filteredExams.Count > 0 ? _filteredExams[0].DurationMin : 50;
        string testTitle = En ? $"Test ({defaultDur} min)" : $"Test ({defaultDur} phút)";
        string testDesc = En
            ? "Real MOS exam simulation · no hints · 700 pass mark"
            : $"Mô phỏng thi thật {defaultDur} phút (theo đề) · không gợi ý · mốc đạt 700";
        modeRow.Controls.Add(MakeModeCard("Practice (Training)", En ? "No timer · step-by-step hints & detailed solutions" : "Không giới hạn thời gian · có gợi ý & lời giải từng bước", "training", Color.FromArgb(0x10, 0x7C, 0x41)), 0, 0);
        modeRow.Controls.Add(MakeModeCard(testTitle, testDesc, "testing", Color.FromArgb(0x18, 0x5A, 0xBD)), 1, 0);
        modeRow.Controls.Add(MakeModeCard(En ? "Assignment (.zip)" : "Bài tập (Xuất .zip)", En ? "Practice & export .zip output + score report for teachers" : "Luyện không giới hạn · xuất gói .zip bài làm nộp giáo viên", "assignment", Color.FromArgb(0xC4, 0x3E, 0x1C)), 2, 0);
        stack.Controls.Add(modeRow);

        // 3. Two-Column Insights Row: Recommended Objectives + Recent Scores
        var twoCol = new TableLayoutPanel { Width = W, Height = 216, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 0, 0, 16) };
        twoCol.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        twoCol.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));

        var objCard = new Panel { Dock = DockStyle.Fill, BackColor = _t.Surface, Padding = new Padding(16), Margin = new Padding(0, 0, 8, 0) };
        objCard.Controls.Add(new Label
        {
            Text = En ? $"MOS Objective Map — {_subj.ExamCode}" : $"Bản đồ mục tiêu MOS — {_subj.ExamCode}",
            Font = CertiLabTheme.MakeFont(10.5f, FontStyle.Bold), ForeColor = _t.Text,
            Location = new Point(16, 14), AutoSize = true, UseMnemonic = false
        });
        var histAll = LoadRecentHistory();
        var recs = _selectedApp switch
        {
            "all" => En
                ? new[] { ("MO-210", "excel", "Excel · Formulas, Tables & Charts"), ("MO-110", "word", "Word · Styles, Tables & TOC"), ("MO-310", "powerpoint", "PowerPoint · Slide Master, Transitions & Animations") }
                : new[] { ("MO-210", "excel", "Excel · Công thức, Table & Biểu đồ"), ("MO-110", "word", "Word · Styles, Bảng biểu & Mục lục (TOC)"), ("MO-310", "powerpoint", "PowerPoint · Slide Master, Chuyển cảnh & Hoạt ảnh") },
            "word" => En
                ? new[] { ("MO110.2.2", "word", "Apply Styles & format paragraphs"), ("MO110.3.1", "word", "Create & format Word tables"), ("MO110.4.2", "word", "Insert & update Table of Contents") }
                : new[] { ("MO110.2.2", "word", "Áp dụng Styles & định dạng đoạn văn"), ("MO110.3.1", "word", "Tạo & định dạng bảng biểu Word"), ("MO110.4.2", "word", "Chèn và cập nhật mục lục tự động (TOC)") },
            "powerpoint" => En
                ? new[] { ("MO310.1.3", "powerpoint", "Configure Slide Size & Slide Master"), ("MO310.4.1", "powerpoint", "Apply slide transitions"), ("MO310.4.2", "powerpoint", "Apply object animations") }
                : new[] { ("MO310.1.3", "powerpoint", "Thiết lập Slide Size & Slide Master"), ("MO310.4.1", "powerpoint", "Hiệu ứng chuyển cảnh (Transitions)"), ("MO310.4.2", "powerpoint", "Hoạt ảnh đối tượng (Animations)") },
            _ => En
                ? new[] { ("MO210.3.1", "excel", "Create & manage Excel Tables"), ("MO210.4.2", "excel", "Formulas: SUM / AVERAGE / COUNT / IF"), ("MO210.1.3", "excel", "Merge cells, Freeze Panes & page setup") }
                : new[] { ("MO210.3.1", "excel", "Tạo và quản lý Excel Table"), ("MO210.4.2", "excel", "Công thức SUM / AVERAGE / COUNT / IF"), ("MO210.1.3", "excel", "Gộp ô, Freeze Panes & thiết lập trang in") }
        };
        int ry = 46;
        int rowW = Math.Max(220, W / 2 - 48);
        foreach (var (oid, objApp, name) in recs)
        {
            var accent = CertiLabTheme.SubjectAccent(objApp);
            var appScores = histAll.Where(h => string.Equals(h.App, objApp, StringComparison.OrdinalIgnoreCase)).Select(h => h.Score1000).ToList();
            int pct = appScores.Count > 0 ? Math.Clamp((int)Math.Round(appScores.Average() / 10.0), 0, 100) : 0;

            var rPanel = new Panel { Location = new Point(16, ry), Size = new Size(rowW, 46), BackColor = _t.SurfaceAlt, Cursor = Cursors.Hand };
            var barLeft = new Panel { Dock = DockStyle.Left, Width = 4, BackColor = accent };
            var lblId = new Label { Text = oid, Font = new Font("Consolas", 8.6f, FontStyle.Bold), ForeColor = accent, Location = new Point(12, 8), AutoSize = true, UseMnemonic = false };
            var lblName = new Label { Text = name, Font = CertiLabTheme.MakeFont(9f), ForeColor = _t.Text, Location = new Point(98, 7), Size = new Size(Math.Max(110, rowW - 150), 19), UseMnemonic = false, AutoEllipsis = true };
            var lblPct = new Label { Text = appScores.Count > 0 ? $"{pct}%" : "—", Font = CertiLabTheme.MakeFont(8.4f, FontStyle.Bold), ForeColor = appScores.Count > 0 ? (pct >= 70 ? CertiLabTheme.Pass : CertiLabTheme.Warn) : _t.Muted, Location = new Point(rowW - 48, 8), Size = new Size(40, 18), TextAlign = ContentAlignment.MiddleRight };

            var track = new Panel { Location = new Point(12, 33), Size = new Size(rowW - 24, 5), BackColor = _t.Border };
            if (pct > 0)
                track.Controls.Add(new Panel { Dock = DockStyle.Left, Width = Math.Max(4, (track.Width * pct) / 100), BackColor = pct >= 70 ? CertiLabTheme.Pass : accent });

            void JumpToObjective()
            {
                _selectedApp = objApp;
                _searchQuery = "";
                _selectedNav = "exams";
                ApplyFilter();
                RefreshShellTheme();
                RenderNavContent();
            }
            rPanel.Click += (_, _) => JumpToObjective();
            lblId.Click += (_, _) => JumpToObjective();
            lblName.Click += (_, _) => JumpToObjective();
            lblPct.Click += (_, _) => JumpToObjective();

            rPanel.Controls.AddRange(new Control[] { barLeft, lblId, lblName, lblPct, track });
            objCard.Controls.Add(rPanel);
            ry += 52;
        }
        twoCol.Controls.Add(objCard, 0, 0);

        var histCard = new Panel { Dock = DockStyle.Fill, BackColor = _t.Surface, Padding = new Padding(16), Margin = new Padding(8, 0, 0, 0) };
        histCard.Controls.Add(new Label
        {
            Text = En ? "Recent results" : "Kết quả gần đây",
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), ForeColor = _t.Text,
            Location = new Point(16, 14), AutoSize = true
        });
        var hist = LoadRecentHistory().Take(3).ToList();
        if (hist.Count == 0)
        {
            histCard.Controls.Add(new Label
            {
                Text = En
                    ? "No completed attempts yet.\nStart a sample exam to see your 0–1000 score gauge and objective breakdown here."
                    : "Bạn chưa có lượt nộp bài nào.\nHãy bắt đầu một đề mẫu để xem điểm thang 1000 và phân tích mục tiêu tại đây.",
                ForeColor = _t.Muted, Font = new Font("Segoe UI", 9.2f),
                Location = new Point(16, 56), Size = new Size(W / 2 - 48, 70)
            });
            var btnStartSample = MakeAccentBtn(En ? "Start sample exam" : "Mở đề mẫu đầu tiên", _t.Accent, new Size(180, 34), () =>
            {
                _selectedNav = "exams";
                RefreshNavActive();
                RenderNavContent();
            });
            btnStartSample.Location = new Point(16, 134);
            histCard.Controls.Add(btnStartSample);
        }
        else
        {
            int hy = 48;
            foreach (var h in hist)
            {
                var hp = new Panel { Location = new Point(16, hy), Size = new Size(W / 2 - 48, 44), BackColor = _t.SurfaceAlt };
                var scCol = h.Passed ? _t.StatusOk : _t.StatusErr;
                hp.Controls.Add(new Label { Text = h.Title, Font = new Font("Segoe UI Semibold", 9f), ForeColor = _t.Text, Location = new Point(10, 6), Size = new Size(Math.Max(140, W / 2 - 170), 18), AutoEllipsis = true, UseMnemonic = false });
                hp.Controls.Add(new Label { Text = $"{h.App.ToUpperInvariant()} · {h.At}", Font = new Font("Segoe UI", 8f), ForeColor = _t.Muted, Location = new Point(10, 24), AutoSize = true });
                hp.Controls.Add(new Label { Text = $"{h.Score1000}/1000", Font = new Font("Segoe UI", 10f, FontStyle.Bold), ForeColor = scCol, Location = new Point(Math.Max(160, W / 2 - 154), 11), Size = new Size(100, 22), TextAlign = ContentAlignment.MiddleRight });
                histCard.Controls.Add(hp);
                hy += 50;
            }
        }
        twoCol.Controls.Add(histCard, 1, 0);
        stack.Controls.Add(twoCol);

        // 4. Sample Exams Strip
        stack.Controls.Add(new Label
        {
            Text = En ? $"Featured {_subj.ExamCode} exams" : $"Đề mẫu {_subj.Name} ({_subj.ExamCode})",
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), ForeColor = _t.Text,
            AutoSize = true, Margin = new Padding(0, 0, 0, 8)
        });
        var sampleFlow = new FlowLayoutPanel { Width = W, AutoSize = true, WrapContents = true };
        foreach (var ex in _filteredExams.Take(4))
            sampleFlow.Controls.Add(MakeExamCard(ex, Math.Max(260, (W - 36) / 2)));
        stack.Controls.Add(sampleFlow);

        _contentHost.Controls.Add(stack);
    }

    private Panel MakeModeCard(string title, string desc, string modeKey, Color accent)
    {
        var p = new Panel { Dock = DockStyle.Fill, BackColor = _t.Surface, Margin = new Padding(0, 0, 10, 0), Cursor = Cursors.Hand };
        var top = new Panel { Dock = DockStyle.Top, Height = 5, BackColor = accent };
        var lblT = new Label { Text = title, Font = new Font("Segoe UI", 11f, FontStyle.Bold), ForeColor = accent, Location = new Point(14, 18), AutoSize = true, UseMnemonic = false };
        var lblD = new Label { Text = desc, Font = new Font("Segoe UI", 8.9f), ForeColor = _t.Muted, Location = new Point(14, 46), Size = new Size(260, 50), UseMnemonic = false };
        var lblGo = new Label { Text = En ? "Select mode →" : "Chọn chế độ này →", Font = new Font("Segoe UI Semibold", 8.6f), ForeColor = _t.Text, Location = new Point(14, 96), AutoSize = true };
        void Pick() { _selectedMode = modeKey; _selectedNav = "exams"; RefreshNavActive(); RenderNavContent(); }
        p.Click += (_, _) => Pick();
        lblT.Click += (_, _) => Pick();
        lblD.Click += (_, _) => Pick();
        lblGo.Click += (_, _) => Pick();
        p.Controls.AddRange(new Control[] { top, lblT, lblD, lblGo });
        return p;
    }

    private void RenderExamsView()
    {
        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62f));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38f));

        // Left: Exam Card Grid
        var left = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(0, 0, 14, 0) };
        var head = new Label
        {
            Text = En ? $"{_subj.Name} ({_subj.ExamCode}) — {_filteredExams.Count} exams" : $"{_subj.Name} ({_subj.ExamCode}) — {_filteredExams.Count} đề thi",
            Font = new Font("Segoe UI", 12f, FontStyle.Bold), ForeColor = _t.Text,
            Dock = DockStyle.Top, Height = 34
        };
        var grid = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, WrapContents = true };
        if (_filteredExams.Count == 0)
        {
            grid.Controls.Add(new Label
            {
                Text = En ? "No matching exams found. Clear search or import a .mospractice file." : "Không tìm thấy đề phù hợp. Hãy xóa từ khóa tìm kiếm hoặc nhập thêm tệp .mospractice.",
                ForeColor = _t.Muted, Font = new Font("Segoe UI", 10f), AutoSize = true, Margin = new Padding(4, 24, 4, 4)
            });
        }
        else
        {
            int leftW = Math.Max(540, (int)((_contentHost.ClientSize.Width - 60) * 0.62));
            int cardW = Math.Max(250, (leftW - 44) / 2);
            foreach (var item in _filteredExams)
                grid.Controls.Add(MakeExamCard(item, cardW));
        }
        left.Controls.Add(grid);
        left.Controls.Add(head);

        // Right: Detail Drawer + 3 Mode Cards + Launch Button
        var drawer = new Panel { Dock = DockStyle.Fill, BackColor = _t.Surface, Padding = new Padding(18), AutoScroll = true };
        var sel = _selectedExam ?? _filteredExams.FirstOrDefault();
        if (sel != null)
        {
            _selectedExam = sel;
            var bar = new Panel { Dock = DockStyle.Top, Height = 5, BackColor = _t.Accent };
            var lblTitle = new Label
            {
                Text = _examLangEn ? sel.TitleEn : sel.Title,
                Font = new Font("Segoe UI", 11.5f, FontStyle.Bold), ForeColor = _t.Text,
                Dock = DockStyle.Top, Height = 56, Padding = new Padding(0, 10, 0, 0),
                AutoEllipsis = true, UseMnemonic = false
            };
            var lblMeta = new Label
            {
                Text = En
                    ? $"{_subj.Name} ({sel.ExamCode})  ·  {sel.ProjectCount} projects  ·  {sel.TaskCount} tasks  ·  {sel.DurationMin} min\nSource: {(sel.IsBuiltIn ? "Built-in sample" : "My Library")}"
                    : $"{_subj.Name} ({sel.ExamCode})  ·  {sel.ProjectCount} project  ·  {sel.TaskCount} câu  ·  {sel.DurationMin} phút\nNguồn: {(sel.IsBuiltIn ? "Đề mẫu tích hợp" : "Thư viện của tôi")}",
                Font = new Font("Segoe UI", 9f), ForeColor = _t.Muted,
                Dock = DockStyle.Top, Height = 44, UseMnemonic = false
            };
            var langRow = new Panel { Dock = DockStyle.Top, Height = 36 };
            var cboLang = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170, Location = new Point(0, 4) };
            cboLang.Items.AddRange(new object[] { "Tiếng Việt (VI)", "English (EN)" });
            cboLang.SelectedIndex = _examLangEn ? 1 : 0;
            cboLang.SelectedIndexChanged += (_, _) => { _examLangEn = cboLang.SelectedIndex == 1; RenderNavContent(); };
            langRow.Controls.Add(cboLang);

            var modeLbl = new Label
            {
                Text = En ? "Select mode:" : "Chọn chế độ làm bài:",
                Font = new Font("Segoe UI Semibold", 9.5f), ForeColor = _t.Text,
                Dock = DockStyle.Top, Height = 28, Padding = new Padding(0, 8, 0, 0)
            };
            var modes = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            foreach (var (mk, mt, md) in new[]
            {
                ("training", "Practice (Training)", En ? "Unlimited time, hints & step-by-step solutions" : "Không giới hạn giờ, có gợi ý & lời giải chi tiết"),
                ("testing", "Test (50 min)", En ? "Timed MOS exam simulation, no hints, 700 passing mark" : "Giới hạn 50 phút, không gợi ý, mốc đạt 700"),
                ("assignment", En ? "Assignment (.zip)" : "Bài tập (Xuất .zip)", En ? "Unlimited retries, exports .zip output + score report" : "Chấm lại được, xuất .zip bài làm & điểm nộp GV"),
            })
            {
                bool active = _selectedMode == mk;
                var mp = new Panel
                {
                    Width = 308, Height = 58,
                    BackColor = active ? Color.FromArgb(24, _t.Accent) : _t.SurfaceAlt,
                    BorderStyle = active ? BorderStyle.FixedSingle : BorderStyle.None,
                    Margin = new Padding(0, 0, 0, 8), Cursor = Cursors.Hand
                };
                var rb = new RadioButton
                {
                    Text = mt, Checked = active, AutoSize = true,
                    Font = new Font("Segoe UI Semibold", 9.5f),
                    ForeColor = active ? _t.Accent : _t.Text,
                    Location = new Point(10, 7)
                };
                var sub = new Label { Text = md, Font = new Font("Segoe UI", 8.2f), ForeColor = _t.Muted, Location = new Point(28, 30), Size = new Size(272, 22), UseMnemonic = false };
                void PickMode() { _selectedMode = mk; RenderNavContent(); }
                mp.Click += (_, _) => PickMode();
                rb.Click += (_, _) => PickMode();
                sub.Click += (_, _) => PickMode();
                mp.Controls.AddRange(new Control[] { rb, sub });
                modes.Controls.Add(mp);
            }

            var btnLaunch = MakeAccentBtn(En ? "▶  Start in Office" : "▶  Bắt đầu trong Office", _t.Accent, new Size(308, 44), () => StartExamItem(sel));
            btnLaunch.Dock = DockStyle.Top;
            btnLaunch.Margin = new Padding(0, 12, 0, 0);

            // DockStyle.Top stacks bottom-to-top, so add in reverse order
            drawer.Controls.Add(btnLaunch);
            drawer.Controls.Add(modes);
            drawer.Controls.Add(modeLbl);
            drawer.Controls.Add(langRow);
            drawer.Controls.Add(lblMeta);
            drawer.Controls.Add(lblTitle);
            drawer.Controls.Add(bar);
        }

        split.Controls.Add(left, 0, 0);
        split.Controls.Add(drawer, 1, 0);
        _contentHost.Controls.Add(split);
    }

    private Panel MakeExamCard(ExamCatalogItem ex, int width)
    {
        bool selected = _selectedExam?.Path == ex.Path;
        var card = new Panel
        {
            Width = width, Height = 122,
            BackColor = selected ? Color.FromArgb(20, _t.Accent) : _t.Surface,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(0, 0, 12, 12),
            Cursor = Cursors.Hand
        };
        var top = new Panel { Dock = DockStyle.Top, Height = 4, BackColor = _t.Accent };
        var tag = new Label
        {
            Text = $"{ex.ExamCode} · {(ex.IsBuiltIn ? (En ? "Sample" : "Mẫu") : (En ? "Library" : "Của tôi"))} · {(ex.HasEn ? "VI/EN" : "VI")}",
            Font = new Font("Segoe UI Semibold", 8f), ForeColor = _t.Accent,
            Location = new Point(12, 12), AutoSize = true
        };
        var lblTitle = new Label
        {
            Text = _examLangEn ? ex.TitleEn : ex.Title,
            Font = new Font("Segoe UI Semibold", 9.6f), ForeColor = _t.Text,
            Location = new Point(12, 32), Size = new Size(width - 24, 48),
            AutoEllipsis = true, UseMnemonic = false
        };
        var lblInfo = new Label
        {
            Text = En
                ? $"{ex.ProjectCount} projects · {ex.TaskCount} tasks · {ex.DurationMin} min"
                : $"{ex.ProjectCount} project · {ex.TaskCount} câu · {ex.DurationMin} phút",
            Font = new Font("Segoe UI", 8.5f), ForeColor = _t.Muted,
            Location = new Point(12, 88), AutoSize = true, UseMnemonic = false
        };
        void Pick() { _selectedExam = ex; _selectedNav = "exams"; RefreshNavActive(); RenderNavContent(); }
        void Launch() { StartExamItem(ex); }
        card.Click += (_, _) => Pick();
        lblTitle.Click += (_, _) => Pick();
        tag.Click += (_, _) => Pick();
        lblInfo.Click += (_, _) => Pick();
        card.DoubleClick += (_, _) => Launch();
        lblTitle.DoubleClick += (_, _) => Launch();
        card.Controls.AddRange(new Control[] { top, tag, lblTitle, lblInfo });
        return card;
    }

    private void RenderMyItemsView()
    {
        if (!_auth.IsSignedIn)
        {
            var box = new Panel { Width = 520, Height = 200, BackColor = _t.Surface, Padding = new Padding(24), Location = new Point(22, 18) };
            box.Controls.Add(new Label
            {
                Text = En ? "Sign in to view your synced items" : "Đăng nhập để mở Bài của tôi",
                Font = new Font("Segoe UI", 12.5f, FontStyle.Bold), ForeColor = _t.Text, Location = new Point(24, 24), AutoSize = true
            });
            box.Controls.Add(new Label
            {
                Text = En
                    ? "Sign in with Google or Student ID to sync Study Guide sessions, Saved Tests, and Completed Tests."
                    : "Đăng nhập bằng Google hoặc MSSV để đồng bộ Study Guide, Bài đang làm và Bài đã hoàn thành từ Web LMS.",
                Font = new Font("Segoe UI", 9.5f), ForeColor = _t.Muted, Location = new Point(24, 58), Size = new Size(460, 48)
            });
            var btn = MakeAccentBtn(En ? "Sign in now" : "Đăng nhập ngay", _t.Accent, new Size(160, 38), OpenAccountDialog);
            btn.Location = new Point(24, 122);
            box.Controls.Add(btn);
            _contentHost.Controls.Add(box);
            return;
        }

        if (_embeddedMyItems == null)
        {
            _embeddedMyItems = new MyItemsPanel { Dock = DockStyle.Fill };
            _embeddedMyItems.PackageReady += pkg =>
            {
                LaunchPackage = pkg;
                LaunchApp = pkg.AppKind;
                LaunchMode = pkg.Mode;
                LaunchDark = _isDark;
                DialogResult = DialogResult.OK;
                Close();
            };
        }
        _contentHost.Controls.Add(_embeddedMyItems);
        _embeddedMyItems.Bind(_auth);
    }

    private void RenderLibraryView()
    {
        var flow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        flow.Controls.Add(new Label { Text = En ? "Exam Library" : "Thư viện đề thi", Font = new Font("Segoe UI", 13f, FontStyle.Bold), ForeColor = _t.Text, AutoSize = true, Margin = new Padding(0, 0, 0, 12) });
        flow.Controls.Add(MakeActionRow(En ? "📥  Import exam (.mospractice / .json)" : "📥  Nhập đề thi (.mospractice / .json)", ImportExamFile));
        flow.Controls.Add(MakeActionRow(En ? "✏  Create new exam (Authoring Studio)" : "✏  Tạo đề mới trên Web (Authoring Studio)", () => OpenWebPath("/soan-de")));
        flow.Controls.Add(MakeActionRow(En ? "📂  Open local Exams folder" : "📂  Mở thư mục chứa đề trên máy", OpenExamsFolder));
        flow.Controls.Add(MakeActionRow(En ? "🗑  Delete selected custom exam" : "🗑  Xóa đề tự nhập đang chọn", DeleteSelectedExam));
        _contentHost.Controls.Add(flow);
    }

    private void RenderTeacherView()
    {
        var flow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        flow.Controls.Add(new Label { Text = En ? "Teacher Grading Tools (All 3 Subjects)" : "Công cụ Giáo viên — Chấm hàng loạt 3 môn", Font = new Font("Segoe UI", 13f, FontStyle.Bold), ForeColor = _t.Text, AutoSize = true, Margin = new Padding(0, 0, 0, 12) });
        flow.Controls.Add(MakeActionRow(En ? "📦  Inspect submission package (.zip)" : "📦  Xem/Chấm gói bài nộp (.zip)", GradeSubmissionZip));
        flow.Controls.Add(MakeActionRow(En ? "📊  Batch grade folder (.xlsx/.docx/.pptx) → CSV" : "📊  Chấm thư mục bài làm (.xlsx/.docx/.pptx) → CSV", BatchGradeFolderToCsv));
        _contentHost.Controls.Add(flow);
    }

    private void RenderSettingsView()
    {
        var flow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        flow.Controls.Add(new Label { Text = En ? "Settings" : "Cài đặt", Font = new Font("Segoe UI", 13f, FontStyle.Bold), ForeColor = _t.Text, AutoSize = true, Margin = new Padding(0, 0, 0, 12) });
        flow.Controls.Add(MakeActionRow(En ? "🌐  Switch language (VI ↔ EN)" : "🌐  Đổi ngôn ngữ giao diện (VI ↔ EN)", () => _btnLang.PerformClick()));
        flow.Controls.Add(MakeActionRow(En ? "🎨  Toggle Light / Dark theme" : "🎨  Chuyển giao diện Sáng / Tối", () => _btnTheme.PerformClick()));
        flow.Controls.Add(MakeActionRow(En ? "ℹ  About & Diagnostics" : "ℹ  Giới thiệu & Chẩn đoán phiên bản", () => { using var a = new AboutDiagnosticsDialog(_serverUrl, null, () => _ = CheckUpdateInteractiveAsync()); a.ShowDialog(this); }));
        _contentHost.Controls.Add(flow);
    }

    private Button MakeActionRow(string text, Action onClick)
    {
        var b = new Button
        {
            Text = text, Width = 520, Height = 44, TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(14, 0, 12, 0), FlatStyle = FlatStyle.Flat,
            BackColor = _t.Surface, ForeColor = _t.Text, Font = new Font("Segoe UI Semibold", 9.6f),
            Margin = new Padding(0, 0, 0, 8), Cursor = Cursors.Hand, UseMnemonic = false
        };
        b.FlatAppearance.BorderColor = _t.Border;
        b.Click += (_, _) => onClick();
        return b;
    }

    private static Button MakeAccentBtn(string text, Color back, Size size, Action onClick)
    {
        var b = new Button
        {
            Text = text, Size = size, FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 9.8f), Cursor = Cursors.Hand
        };
        b.FlatAppearance.BorderSize = 0;
        b.Click += (_, _) => onClick();
        return b;
    }

    // ---------- Data & Actions ----------
    private void ReloadCatalog()
    {
        _allExams.Clear();
        Directory.CreateDirectory(UserExamsDir);

        var searchDirs = new List<(string Dir, bool BuiltIn)> { (UserExamsDir, false) };
        // Installed package locations (Build-Release.ps1 copies Samples directly into AppDir\Exams\Samples or AppDir\Samples)
        foreach (var rel in new[] { Path.Combine("Exams", "Samples"), "Samples", "Exams" })
        {
            var d = Path.Combine(AppContext.BaseDirectory, rel);
            if (Directory.Exists(d)) searchDirs.Add((d, true));
        }
        var probe = AppContext.BaseDirectory;
        for (int i = 0; i < 6; i++)
        {
            var p = Directory.GetParent(probe);
            if (p == null) break;
            probe = p.FullName;
            var s1 = Path.Combine(probe, "AddIn", "Exams", "Samples");
            if (Directory.Exists(s1)) searchDirs.Add((s1, true));
            var s2 = Path.Combine(probe, "AddIn", "Examples");
            if (Directory.Exists(s2)) searchDirs.Add((s2, true));
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (dir, builtIn) in searchDirs)
        {
            if (!Directory.Exists(dir)) continue;
            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(dir, "*.json")
                    .Concat(Directory.EnumerateFiles(dir, "*.mospractice"))
                    .Concat(Directory.EnumerateFiles(dir, "*.expractice"));
            }
            catch { continue; }
            foreach (var f in files)
            {
                var full = Path.GetFullPath(f);
                if (!seen.Add(full)) continue;
                var item = TryParseCatalogItem(full, builtIn);
                if (item != null) _allExams.Add(item);
            }
        }
        ApplyFilter();
    }

    private static ExamCatalogItem? TryParseCatalogItem(string filePath, bool builtIn)
    {
        try
        {
            string jsonText;
            if (filePath.EndsWith(".mospractice", StringComparison.OrdinalIgnoreCase) || filePath.EndsWith(".expractice", StringComparison.OrdinalIgnoreCase))
            {
                using var zip = ZipFile.OpenRead(filePath);
                var entry = zip.GetEntry("exam.json") ?? zip.Entries.FirstOrDefault(e => e.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase));
                if (entry == null) return null;
                using var sr = new StreamReader(entry.Open());
                jsonText = sr.ReadToEnd();
            }
            else jsonText = File.ReadAllText(filePath);

            using var doc = JsonDocument.Parse(jsonText);
            var root = doc.RootElement;
            if (!root.TryGetProperty("projects", out var projects) || projects.ValueKind != JsonValueKind.Array) return null;

            string app = root.TryGetProperty("app", out var a) ? SubjectTheme.NormalizeApp(a.GetString()) : "excel";
            string title = root.TryGetProperty("title", out var t) ? (t.GetString() ?? Path.GetFileNameWithoutExtension(filePath)) : Path.GetFileNameWithoutExtension(filePath);
            string titleEn = title;
            bool hasEn = false;
            if (root.TryGetProperty("i18n", out var i18n) && i18n.TryGetProperty("en", out var enObj))
            {
                hasEn = true;
                if (enObj.TryGetProperty("title", out var te) && !string.IsNullOrWhiteSpace(te.GetString()))
                    titleEn = te.GetString()!;
            }
            string examCode = SubjectTheme.GetSubject(app).ExamCode;
            int dur = root.TryGetProperty("durationMinutes", out var dm) && dm.ValueKind == JsonValueKind.Number
                ? dm.GetInt32()
                : (root.TryGetProperty("timeLimitMinutes", out var tl) && tl.ValueKind == JsonValueKind.Number ? tl.GetInt32() : 50);
            int pCount = projects.GetArrayLength();
            int tCount = 0;
            var objs = new HashSet<string>();
            foreach (var p in projects.EnumerateArray())
            {
                if (p.TryGetProperty("tasks", out var ts) && ts.ValueKind == JsonValueKind.Array)
                {
                    tCount += ts.GetArrayLength();
                    foreach (var task in ts.EnumerateArray())
                    {
                        if (task.TryGetProperty("i18n", out var ti) && ti.TryGetProperty("en", out _)) hasEn = true;
                        if (task.TryGetProperty("objective", out var ov))
                        {
                            if (ov.ValueKind == JsonValueKind.String) objs.Add((ov.GetString() ?? "").Split('|')[0].Trim());
                            else if (ov.ValueKind == JsonValueKind.Object && ov.TryGetProperty("objectiveId", out var oid)) objs.Add(oid.GetString() ?? "");
                        }
                    }
                }
            }
            return new ExamCatalogItem(filePath, app, title, titleEn, examCode, pCount, tCount, dur, builtIn, hasEn, objs.Where(x => x.Length > 0).Take(6).ToArray(), Path.GetFileName(filePath));
        }
        catch { return null; }
    }

    private void ApplyFilter()
    {
        _filteredExams = _allExams
            .Where(e => _selectedApp == "all" || e.App == _selectedApp)
            .Where(e => string.IsNullOrEmpty(_searchQuery) ||
                        e.Title.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase) ||
                        e.TitleEn.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase) ||
                        e.ExamCode.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase) ||
                        e.Objectives.Any(o => o.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(e => e.IsBuiltIn ? 1 : 0)
            .ThenBy(e => e.Title)
            .ToList();
        if (_selectedExam == null || !_filteredExams.Any(e => e.Path == _selectedExam.Path))
            _selectedExam = _filteredExams.FirstOrDefault();
    }

    private List<HistoryEntry> LoadRecentHistory()
    {
        var list = new List<HistoryEntry>();
        try
        {
            if (!File.Exists(HistoryPath)) return list;
            foreach (var line in File.ReadAllLines(HistoryPath).Reverse().Take(10))
            {
                using var d = JsonDocument.Parse(line);
                var r = d.RootElement;
                list.Add(new HistoryEntry(
                    r.TryGetProperty("at", out var a) ? (a.GetString() ?? "") : "",
                    r.TryGetProperty("app", out var ap) ? SubjectTheme.NormalizeApp(ap.GetString()) : "excel",
                    r.TryGetProperty("title", out var t) ? (t.GetString() ?? "") : "",
                    r.TryGetProperty("mode", out var m) ? (m.GetString() ?? "training") : "training",
                    r.TryGetProperty("score1000", out var sc) ? sc.GetInt32() : 0,
                    r.TryGetProperty("passed", out var pa) && pa.GetBoolean()));
            }
        }
        catch { }
        return _selectedApp == "all"
            ? list
            : list.Where(h => string.Equals(h.App, _selectedApp, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private void StartExamItem(ExamCatalogItem item)
    {
        LaunchApp = item.App;
        LaunchExamPath = item.Path;
        LaunchMode = _selectedMode;
        LaunchDark = _isDark;
        FirstRunWizardDialog.MarkCompleted(item.App);
        DialogResult = DialogResult.OK;
        Close();
    }

    private void OpenAccountDialog()
    {
        using var dlg = new LoginMyItemsDialog(_auth);
        if (dlg.ShowDialog(this) == DialogResult.OK && dlg.SelectedPackage != null)
        {
            LaunchPackage = dlg.SelectedPackage;
            LaunchApp = dlg.SelectedPackage.AppKind;
            LaunchMode = dlg.SelectedPackage.Mode;
            LaunchDark = _isDark;
            DialogResult = DialogResult.OK;
            Close();
            return;
        }
        _auth = SecureAuthStore.Load();
        RebuildSidebar();
        RefreshShellTheme();
        RenderNavContent();
    }

    private void ImportExamFile()
    {
        using var ofd = new OpenFileDialog { Title = "Nhập đề thi vào thư viện MosPractice", Filter = "Gói đề MosPractice (*.mospractice;*.expractice;*.json)|*.mospractice;*.expractice;*.json" };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            Directory.CreateDirectory(UserExamsDir);
            var dest = Path.Combine(UserExamsDir, Path.GetFileName(ofd.FileName));
            File.WriteAllBytes(dest, File.ReadAllBytes(ofd.FileName));
            ReloadCatalog();
            RenderNavContent();
            _lblStatus.Text = $"Đã nhập đề: {Path.GetFileName(dest)}";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Lỗi nhập đề", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private void DeleteSelectedExam()
    {
        var item = _selectedExam;
        if (item == null || item.IsBuiltIn)
        {
            MessageBox.Show(this, "Hãy chọn một đề tự nhập trong mục Chọn đề để xóa (không xóa đề mẫu tích hợp sẵn).", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (MessageBox.Show(this, $"Xóa đề '{item.Title}'?", "Xác nhận xóa", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        try { File.Delete(item.Path); ReloadCatalog(); RenderNavContent(); } catch (Exception ex) { MessageBox.Show(this, ex.Message); }
    }

    private void OpenExamsFolder()
    {
        try { Directory.CreateDirectory(UserExamsDir); Process.Start(new ProcessStartInfo("explorer.exe", $"\"{UserExamsDir}\"") { UseShellExecute = true }); } catch { }
    }

    private static void OpenWebPath(string path)
    {
        var url = AppBrand.ResolveWebBaseUrl() + (path.StartsWith("/") ? path : "/" + path);
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Không mở được trang Web:\n{url}\n\nChi tiết: {ex.Message}",
                $"{AppBrand.Name} — Lỗi mở Web",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    private void GradeSubmissionZip()
    {
        using var ofd = new OpenFileDialog { Title = "Chọn gói bài nộp (.zip)", Filter = "Gói bài nộp (*.zip)|*.zip" };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            using var zip = ZipFile.OpenRead(ofd.FileName);
            var entry = zip.GetEntry("result.json") ?? zip.GetEntry("summary.json");
            var msg = entry != null ? new StreamReader(entry.Open()).ReadToEnd() : $"Gói .zip gồm {zip.Entries.Count} tệp.";
            MessageBox.Show(this, msg, $"Kết quả bài nộp: {Path.GetFileName(ofd.FileName)}", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Lỗi đọc .zip"); }
    }

    private void BatchGradeFolderToCsv()
    {
        var item = _selectedExam;
        if (item == null) { MessageBox.Show(this, "Hãy chọn một đề thi trước khi chấm thư mục."); return; }
        using var fbd = new FolderBrowserDialog { Description = "Chọn thư mục chứa các bài làm (.xlsx / .docx / .pptx)" };
        if (fbd.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var pkg = MosPackageLoader.Load(item.Path, "testing");
            var proj = pkg.Exam.Projects.FirstOrDefault();
            if (proj == null) return;
            string ext = item.App == "word" ? "*.docx" : item.App == "powerpoint" ? "*.pptx" : "*.xlsx";
            var files = Directory.GetFiles(fbd.SelectedPath, ext, SearchOption.AllDirectories).Where(f => !Path.GetFileName(f).StartsWith("~$")).ToList();
            var csv = new StringBuilder("FileName,Subject,PassedTasks,TotalTasks,Score1000,Status,Error\n");
            foreach (var f in files)
            {
                try
                {
                    var pr = Grader.GradeProjectAuto(item.App, f, proj);
                    int ok = pr.Tasks.Count(t => t.FullyCorrect), tot = Math.Max(1, pr.Tasks.Count);
                    int sc = (int)Math.Round(ok * 1000.0 / tot);
                    csv.AppendLine($"\"{Path.GetFileName(f)}\",{item.App},{ok},{tot},{sc},{(sc >= 700 ? "DAT" : "CHUA_DAT")},\"\"");
                }
                catch (Exception ex) { csv.AppendLine($"\"{Path.GetFileName(f)}\",{item.App},0,0,0,ERROR,\"{ex.Message.Replace("\"", "'")}\""); }
            }
            var outCsv = Path.Combine(fbd.SelectedPath, $"MosPractice-KetQua-{item.App}-{DateTime.Now:yyyyMMdd-HHmm}.csv");
            File.WriteAllText(outCsv, csv.ToString(), new UTF8Encoding(true));
            MessageBox.Show(this, $"Đã chấm xong {files.Count} bài.\nXuất CSV tại:\n{outCsv}", "Hoàn tất chấm hàng loạt");
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Lỗi chấm hàng loạt"); }
    }

    private async Task CheckUpdateBadgeAsync()
    {
        try
        {
            var info = await UpdateService.CheckAsync(_serverUrl);
            if (info != null && UpdateService.IsNewer(info.LatestVersion, UpdateService.CurrentVersion) && !IsDisposed)
            {
                _btnUpdate.Text = $"⬆ Mới v{info.LatestVersion}";
                _btnUpdate.BackColor = Color.FromArgb(0xD9, 0x77, 0x06);
            }
        }
        catch { }
    }

    private async Task CheckUpdateInteractiveAsync()
    {
        _btnUpdate.Enabled = false;
        _btnUpdate.Text = En ? "Checking..." : "Đang kiểm tra...";
        try
        {
            var res = await UpdateService.CheckDetailedAsync(_serverUrl);
            if (res.Status == UpdateCheckStatus.Failed)
            {
                _btnUpdate.Text = $"⚠ v{UpdateService.CurrentVersion}";
                var choice = MessageBox.Show(
                    this,
                    (En ? $"Could not check for updates:\n{res.ErrorReason}\n\nOpen the download page manually?" : $"Không kiểm tra được bản cập nhật:\n{res.ErrorReason}\n\nBạn có muốn mở trang tải thủ công không?"),
                    En ? "Update check failed" : "Không kiểm tra được cập nhật",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (choice == DialogResult.Yes) OpenWebPath("/tai-add-in");
                return;
            }
            if (res.Status == UpdateCheckStatus.UpToDate || res.Manifest == null)
            {
                _btnUpdate.Text = $"v{UpdateService.CurrentVersion}";
                MessageBox.Show(
                    this,
                    En
                        ? $"You are up to date (v{UpdateService.CurrentVersion}).\nChecked at {res.CheckedAtLocal:HH:mm:ss}."
                        : $"Đã mới nhất (v{UpdateService.CurrentVersion}).\nKiểm tra lúc {res.CheckedAtLocal:HH:mm:ss}.",
                    En ? "Up to date" : "Kiểm tra cập nhật",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }
            _btnUpdate.Text = $"⬆ v{res.Manifest.LatestVersion}";
            using var dlg = new UpdatePromptDialog(res.Manifest, false);
            dlg.ShowDialog(this);
        }
        finally
        {
            _btnUpdate.Enabled = true;
        }
    }
}
