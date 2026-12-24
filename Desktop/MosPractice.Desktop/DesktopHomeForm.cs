using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using ExamEngine;

namespace MosPractice.Desktop;

/// <summary>
/// Vấn đề 6: Màn hình chính MosPractice Desktop có ĐẦY ĐỦ tính năng ngang bằng Add-in Excel-DNA
/// cho cả 3 môn: Excel (MO-210), Word (MO-110), PowerPoint (MO-310).
/// - Chọn môn + ngôn ngữ đề (VI/EN) + tìm kiếm nhanh + nhập/sửa/xóa đề
/// - 3 chế độ: Practice (Training), Test (Testing), Bài tập (Assignment xuất .zip)
/// - Nhóm HỌC TẬP LMS: Bài tập từ LMS, Thi đấu Quiz (PIN), Ôn theo chủ đề, Tiến bộ, Lịch sử làm bài
/// - Nhóm GIÁO VIÊN (chỉ hiện với role teacher/admin): Chấm bài nộp (.zip), Chấm thư mục (.xlsx/.docx/.pptx) -> CSV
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
        string? Summary);

    private readonly string _serverUrl;
    private SavedAuthSession _auth;
    private string _selectedApp;
    private bool _examLangEn;
    private bool _isDark;
    private List<ExamCatalogItem> _allExams = new();
    private List<ExamCatalogItem> _filteredExams = new();

    private Panel _headerBar = null!;
    private Label _lblBrand = null!;
    private Button _btnLang = null!;
    private Button _btnTheme = null!;
    private Button _btnGuide = null!;
    private Button _btnUpdate = null!;
    private Button _btnAccount = null!;

    private Button _btnSubExcel = null!;
    private Button _btnSubWord = null!;
    private Button _btnSubPpt = null!;
    private ComboBox _cboExamLang = null!;
    private TextBox _txtSearch = null!;
    private ListBox _lstExams = null!;
    private Label _lblExamSummary = null!;
    private RadioButton _rbPractice = null!;
    private RadioButton _rbTest = null!;
    private RadioButton _rbAssignment = null!;
    private Button _btnStart = null!;
    private GroupBox _grpTeacher = null!;
    private Label _lblStatus = null!;

    private static string UserExamsDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MosPractice", "Exams");

    public DesktopHomeForm(string? initialApp = null, bool isDark = false)
    {
        _serverUrl = SecureAuthStore.ResolveDefaultServerUrl();
        _auth = SecureAuthStore.Load();
        _selectedApp = string.IsNullOrWhiteSpace(initialApp) ? FirstRunWizardDialog.LoadPreferredApp() : SubjectTheme.NormalizeApp(initialApp);
        _isDark = isDark;

        Text = $"MosPractice v{UpdateService.CurrentVersion} — Trung tâm luyện thi MOS 3 môn";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(820, 560);
        Size = new Size(920, 640);
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Segoe UI", 9.5f);

        BuildUi();
        ApplyTheme();
        ReloadCatalog();
        RefreshAuthUi();

        Shown += async (_, _) =>
        {
            await CheckUpdateBadgeAsync();
        };
    }

    private void BuildUi()
    {
        // Top header bar
        _headerBar = new Panel { Dock = DockStyle.Top, Height = 52, Padding = new Padding(14, 8, 14, 8) };
        _lblBrand = new Label
        {
            Text = "MosPractice LMS",
            Font = new Font("Segoe UI", 12.5f, FontStyle.Bold),
            ForeColor = Color.White,
            AutoSize = true,
            Location = new Point(14, 13)
        };

        var rightBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(0, 3, 0, 0),
            BackColor = Color.Transparent
        };
        _btnLang = MakeHeaderBtn("VI");
        _btnLang.Click += (_, _) =>
        {
            DesktopStrings.IsEnglish = !DesktopStrings.IsEnglish;
            _btnLang.Text = DesktopStrings.IsEnglish ? "EN" : "VI";
            _lblStatus.Text = DesktopStrings.IsEnglish ? "UI language switched to English." : "Đã chuyển ngôn ngữ giao diện sang Tiếng Việt.";
        };
        _btnTheme = MakeHeaderBtn(_isDark ? "☀ Sáng" : "🌙 Tối");
        _btnTheme.Click += (_, _) => { _isDark = !_isDark; _btnTheme.Text = _isDark ? "☀ Sáng" : "🌙 Tối"; ApplyTheme(); };
        _btnGuide = MakeHeaderBtn("? Hướng dẫn");
        _btnGuide.Click += (_, _) => { using var g = new PerAppGuideDialog(_selectedApp); g.ShowDialog(this); };
        _btnUpdate = MakeHeaderBtn($"v{UpdateService.CurrentVersion}");
        _btnUpdate.Click += async (_, _) => await CheckUpdateInteractiveAsync();
        _btnAccount = MakeHeaderBtn("👤 Đăng nhập");
        _btnAccount.Click += (_, _) => OpenAccountDialog();

        rightBar.Controls.AddRange(new Control[] { _btnLang, _btnTheme, _btnGuide, _btnUpdate, _btnAccount });
        _headerBar.Controls.Add(_lblBrand);
        _headerBar.Controls.Add(rightBar);

        // Main two-column layout
        var split = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(14, 12, 14, 8)
        };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62f));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38f));

        // LEFT COLUMN: Subject + Exam list + Mode + Start
        var leftPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 0, 10, 0) };

        var subRow = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 42, WrapContents = false };
        _btnSubExcel = MakeSubjectBtn("X  Excel (MO-210)", "excel", Color.FromArgb(0x10, 0x7C, 0x41));
        _btnSubWord = MakeSubjectBtn("W  Word (MO-110)", "word", Color.FromArgb(0x18, 0x5A, 0xBD));
        _btnSubPpt = MakeSubjectBtn("P  PowerPoint (MO-310)", "powerpoint", Color.FromArgb(0xC4, 0x3E, 0x1C));
        subRow.Controls.AddRange(new Control[] { _btnSubExcel, _btnSubWord, _btnSubPpt });

        var filterRow = new Panel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(0, 4, 0, 4) };
        _txtSearch = new TextBox
        {
            PlaceholderText = "Tìm nhanh tên đề, mã mục tiêu...",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9.5f)
        };
        _txtSearch.TextChanged += (_, _) => ApplyFilter();
        _cboExamLang = new ComboBox
        {
            Dock = DockStyle.Right,
            Width = 128,
            DropDownStyle = ComboBoxStyle.DropDownList
        };
        _cboExamLang.Items.AddRange(new object[] { "Đề: Tiếng Việt", "Exam: English" });
        _cboExamLang.SelectedIndex = 0;
        _cboExamLang.SelectedIndexChanged += (_, _) => { _examLangEn = _cboExamLang.SelectedIndex == 1; ApplyFilter(); };
        filterRow.Controls.Add(_txtSearch);
        filterRow.Controls.Add(_cboExamLang);

        _lstExams = new ListBox
        {
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 10f),
            IntegralHeight = false,
            ItemHeight = 28
        };
        _lstExams.SelectedIndexChanged += (_, _) => UpdateExamSummary();
        _lstExams.DoubleClick += (_, _) => StartSelectedExam();

        var bottomLeft = new Panel { Dock = DockStyle.Bottom, Height = 166, Padding = new Padding(0, 8, 0, 0) };
        _lblExamSummary = new Label
        {
            Dock = DockStyle.Top,
            Height = 36,
            Text = "Chọn một đề thi trong danh sách để xem tóm tắt.",
            ForeColor = Color.FromArgb(0x4B, 0x55, 0x63)
        };

        var grpMode = new GroupBox
        {
            Text = "Chế độ làm bài",
            Dock = DockStyle.Top,
            Height = 72,
            Padding = new Padding(10, 6, 10, 6)
        };
        var modeFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        _rbPractice = new RadioButton { Text = "Practice (Training)", Checked = true, AutoSize = true, Margin = new Padding(4, 6, 12, 0) };
        _rbTest = new RadioButton { Text = "Test (50 phút)", AutoSize = true, Margin = new Padding(4, 6, 12, 0) };
        _rbAssignment = new RadioButton { Text = "Bài tập (Xuất .zip)", AutoSize = true, Margin = new Padding(4, 6, 0, 0) };
        modeFlow.Controls.AddRange(new Control[] { _rbPractice, _rbTest, _rbAssignment });
        grpMode.Controls.Add(modeFlow);

        _btnStart = new Button
        {
            Text = "▶  Bắt đầu bài thi trong Office",
            Dock = DockStyle.Bottom,
            Height = 42,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
            ForeColor = Color.White,
            Cursor = Cursors.Hand
        };
        _btnStart.FlatAppearance.BorderSize = 0;
        _btnStart.Click += (_, _) => StartSelectedExam();

        bottomLeft.Controls.Add(_btnStart);
        bottomLeft.Controls.Add(grpMode);
        bottomLeft.Controls.Add(_lblExamSummary);

        leftPanel.Controls.Add(_lstExams);
        leftPanel.Controls.Add(filterRow);
        leftPanel.Controls.Add(subRow);
        leftPanel.Controls.Add(bottomLeft);

        // RIGHT COLUMN: HOC TAP LMS + THU VIEN DE THI + GIAO VIEN
        var rightPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true
        };

        var grpLms = MakeGroupBox("HỌC TẬP LMS", 310, 200);
        AddGroupAction(grpLms, "📋 Bài tập từ LMS && Bài đã lưu", () => OpenAccountDialog());
        AddGroupAction(grpLms, "⚡ Thi đấu Quiz / Live (Nhập PIN)", () => OpenWebPath("/thi-dau"));
        AddGroupAction(grpLms, "🎯 Ôn theo chủ đề (Study Guide)", () => OpenWebPath("/bai-cua-toi"));
        AddGroupAction(grpLms, "📈 Tiến bộ && Hồ sơ kỹ năng", () => OpenWebPath("/ho-so"));
        AddGroupAction(grpLms, "🕒 Lịch sử làm bài cục bộ", () => ShowLocalHistory());

        var grpLib = MakeGroupBox("THƯ VIỆN ĐỀ THI", 310, 168);
        AddGroupAction(grpLib, "📥 Nhập đề (.mospractice / .json)", () => ImportExamFile());
        AddGroupAction(grpLib, "✏ Tạo đề mới (Authoring Studio)", () => OpenWebPath("/soan-de"));
        AddGroupAction(grpLib, "📂 Mở thư mục chứa đề trên máy", () => OpenExamsFolder());
        AddGroupAction(grpLib, "🗑 Xóa đề đang chọn khỏi thư viện", () => DeleteSelectedExam());

        _grpTeacher = MakeGroupBox("GIÁO VIÊN (CHẤM HÀNG LOẠT 3 MÔN)", 310, 108);
        AddGroupAction(_grpTeacher, "📦 Chấm bài nộp (.zip)", () => GradeSubmissionZip());
        AddGroupAction(_grpTeacher, "📊 Chấm thư mục (.xlsx/.docx/.pptx) → CSV", () => BatchGradeFolderToCsv());

        rightPanel.Controls.AddRange(new Control[] { grpLms, grpLib, _grpTeacher });

        split.Controls.Add(leftPanel, 0, 0);
        split.Controls.Add(rightPanel, 1, 0);

        var statusBar = new Panel { Dock = DockStyle.Bottom, Height = 28, Padding = new Padding(14, 4, 14, 4) };
        _lblStatus = new Label
        {
            Dock = DockStyle.Fill,
            Text = "Sẵn sàng. Chấm trực tiếp trong Excel, Word, PowerPoint không cần nhấn Ctrl+S.",
            Font = new Font("Segoe UI", 8.6f),
            ForeColor = Color.FromArgb(0x4B, 0x55, 0x63)
        };
        statusBar.Controls.Add(_lblStatus);

        Controls.Add(split);
        Controls.Add(_headerBar);
        Controls.Add(statusBar);
    }

    private static Button MakeHeaderBtn(string text)
    {
        var b = new Button
        {
            Text = text,
            AutoSize = true,
            MinimumSize = new Size(44, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(40, 255, 255, 255),
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 8.8f),
            Margin = new Padding(6, 0, 0, 0),
            Cursor = Cursors.Hand
        };
        b.FlatAppearance.BorderSize = 0;
        return b;
    }

    private Button MakeSubjectBtn(string text, string appKey, Color color)
    {
        var b = new Button
        {
            Text = text,
            AutoSize = true,
            MinimumSize = new Size(146, 34),
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI Semibold", 9.2f),
            Margin = new Padding(0, 0, 8, 0),
            Tag = (appKey, color),
            Cursor = Cursors.Hand
        };
        b.FlatAppearance.BorderSize = 1;
        b.Click += (_, _) =>
        {
            _selectedApp = appKey;
            ApplyTheme();
            ApplyFilter();
        };
        return b;
    }

    private static GroupBox MakeGroupBox(string title, int width, int height)
    {
        var g = new GroupBox
        {
            Text = title,
            Size = new Size(width, height),
            Font = new Font("Segoe UI Semibold", 8.8f),
            Margin = new Padding(0, 0, 0, 10)
        };
        var fl = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(6, 4, 6, 4)
        };
        g.Controls.Add(fl);
        return g;
    }

    private static void AddGroupAction(GroupBox grp, string text, Action onClick)
    {
        var fl = (FlowLayoutPanel)grp.Controls[0];
        var b = new Button
        {
            Text = text,
            Size = new Size(grp.Width - 26, 28),
            TextAlign = ContentAlignment.MiddleLeft,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9f),
            BackColor = Color.White,
            Margin = new Padding(0, 0, 0, 4),
            Cursor = Cursors.Hand
        };
        b.FlatAppearance.BorderColor = Color.FromArgb(0xD8, 0xDE, 0xE6);
        b.Click += (_, _) => onClick();
        fl.Controls.Add(b);
    }

    private void ApplyTheme()
    {
        var tok = SubjectTheme.GetTokens(_selectedApp, _isDark);
        _headerBar.BackColor = tok.HeaderBg;
        _btnStart.BackColor = tok.Accent;
        BackColor = _isDark ? Color.FromArgb(0x14, 0x18, 0x1F) : Color.FromArgb(0xF5, 0xF7, 0xFA);
        ForeColor = _isDark ? Color.FromArgb(0xEC, 0xF0, 0xF5) : Color.FromArgb(0x1B, 0x1F, 0x24);
        _lstExams.BackColor = _isDark ? Color.FromArgb(0x1E, 0x24, 0x2E) : Color.White;
        _lstExams.ForeColor = ForeColor;

        foreach (var b in new[] { _btnSubExcel, _btnSubWord, _btnSubPpt })
        {
            var (key, color) = ((string, Color))b.Tag!;
            bool active = key == _selectedApp;
            b.BackColor = active ? color : (_isDark ? Color.FromArgb(0x23, 0x2A, 0x35) : Color.White);
            b.ForeColor = active ? Color.White : color;
            b.FlatAppearance.BorderColor = color;
        }
    }

    private void RefreshAuthUi()
    {
        _auth = SecureAuthStore.Load();
        bool loggedIn = _auth.IsSignedIn;
        _btnAccount.Text = loggedIn ? $"👤 {_auth.DisplayName}" : "👤 Đăng nhập";
        bool isTeacher = loggedIn && (_auth.Role.Equals("teacher", StringComparison.OrdinalIgnoreCase) || _auth.Role.Equals("admin", StringComparison.OrdinalIgnoreCase));
        _grpTeacher.Visible = isTeacher;
    }

    private void ReloadCatalog()
    {
        _allExams.Clear();
        Directory.CreateDirectory(UserExamsDir);

        var searchDirs = new List<(string Dir, bool BuiltIn)>
        {
            (UserExamsDir, false),
            (Path.Combine(AppContext.BaseDirectory, "Samples"), true),
            (Path.Combine(AppContext.BaseDirectory, "AddIn", "Examples"), true)
        };

        // Also locate repo Samples / AddIn/Examples when running from bin/Debug/Release
        var probe = AppContext.BaseDirectory;
        for (int i = 0; i < 6; i++)
        {
            var parent = Directory.GetParent(probe);
            if (parent == null) break;
            probe = parent.FullName;
            var p1 = Path.Combine(probe, "Samples");
            if (Directory.Exists(p1)) searchDirs.Add((p1, true));
            var p2 = Path.Combine(probe, "AddIn", "Examples");
            if (Directory.Exists(p2)) searchDirs.Add((p2, true));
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

        // Always guarantee at least 1 built-in sample for each of the 3 subjects
        foreach (var app in new[] { "excel", "word", "powerpoint" })
        {
            if (!_allExams.Any(e => e.App == app))
            {
                var st = SubjectTheme.GetSubject(app);
                _allExams.Add(new ExamCatalogItem(
                    $"__builtin__{app}", app,
                    $"Đề mẫu khởi động {st.Name} ({st.ExamCode})",
                    $"{st.Name} Starter Sample ({st.ExamCode})",
                    st.ExamCode, 1, 5, 50, true,
                    $"Đề mẫu tích hợp sẵn cho {st.Name} — mở ngay trong Office."));
            }
        }

        ApplyFilter();
    }

    private static ExamCatalogItem? TryParseCatalogItem(string filePath, bool builtIn)
    {
        try
        {
            string jsonText;
            if (filePath.EndsWith(".mospractice", StringComparison.OrdinalIgnoreCase) ||
                filePath.EndsWith(".expractice", StringComparison.OrdinalIgnoreCase))
            {
                using var zip = ZipFile.OpenRead(filePath);
                var entry = zip.GetEntry("exam.json") ?? zip.Entries.FirstOrDefault(e => e.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase));
                if (entry == null) return null;
                using var sr = new StreamReader(entry.Open());
                jsonText = sr.ReadToEnd();
            }
            else
            {
                jsonText = File.ReadAllText(filePath);
            }

            using var doc = JsonDocument.Parse(jsonText);
            var root = doc.RootElement;
            if (!root.TryGetProperty("projects", out var projects) || projects.ValueKind != JsonValueKind.Array)
                return null;

            string app = root.TryGetProperty("app", out var a) ? SubjectTheme.NormalizeApp(a.GetString()) : "excel";
            string title = root.TryGetProperty("title", out var t) ? (t.GetString() ?? Path.GetFileNameWithoutExtension(filePath)) : Path.GetFileNameWithoutExtension(filePath);
            string titleEn = root.TryGetProperty("titleEn", out var te) ? (te.GetString() ?? title) : title;
            string examCode = root.TryGetProperty("examCode", out var ec) ? (ec.GetString() ?? SubjectTheme.GetSubject(app).ExamCode) : SubjectTheme.GetSubject(app).ExamCode;
            int dur = root.TryGetProperty("durationMinutes", out var dm) && dm.ValueKind == JsonValueKind.Number ? dm.GetInt32() : 50;
            int pCount = projects.GetArrayLength();
            int tCount = 0;
            foreach (var p in projects.EnumerateArray())
            {
                if (p.TryGetProperty("tasks", out var ts) && ts.ValueKind == JsonValueKind.Array)
                    tCount += ts.GetArrayLength();
            }
            return new ExamCatalogItem(filePath, app, title, titleEn, examCode, pCount, tCount, dur, builtIn, Path.GetFileName(filePath));
        }
        catch { return null; }
    }

    private void ApplyFilter()
    {
        var q = (_txtSearch.Text ?? "").Trim();
        _filteredExams = _allExams
            .Where(e => e.App == _selectedApp)
            .Where(e => string.IsNullOrEmpty(q) ||
                        e.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        e.TitleEn.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        e.ExamCode.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.IsBuiltIn ? 1 : 0)
            .ThenBy(e => e.Title)
            .ToList();

        _lstExams.BeginUpdate();
        _lstExams.Items.Clear();
        foreach (var e in _filteredExams)
        {
            var label = _examLangEn ? e.TitleEn : e.Title;
            var tag = e.IsBuiltIn ? "[Mẫu]" : "[Thư viện]";
            _lstExams.Items.Add($"{tag} {label}  ({e.ProjectCount} project · {e.TaskCount} câu)");
        }
        _lstExams.EndUpdate();
        if (_lstExams.Items.Count > 0) _lstExams.SelectedIndex = 0;
        UpdateExamSummary();
    }

    private ExamCatalogItem? SelectedExam =>
        _lstExams.SelectedIndex >= 0 && _lstExams.SelectedIndex < _filteredExams.Count
            ? _filteredExams[_lstExams.SelectedIndex]
            : null;

    private void UpdateExamSummary()
    {
        var item = SelectedExam;
        if (item == null)
        {
            _lblExamSummary.Text = "Không có đề nào phù hợp bộ lọc hiện tại.";
            _btnStart.Enabled = false;
            return;
        }
        var st = SubjectTheme.GetSubject(item.App);
        _lblExamSummary.Text = $"{st.Name} ({item.ExamCode}) · {item.ProjectCount} project · {item.TaskCount} câu · {item.DurationMin} phút · {item.Summary}";
        _btnStart.Enabled = true;
    }

    private void StartSelectedExam()
    {
        var item = SelectedExam;
        if (item == null) return;
        LaunchApp = item.App;
        LaunchExamPath = item.Path.StartsWith("__builtin__", StringComparison.Ordinal) ? null : item.Path;
        LaunchMode = _rbTest.Checked ? "testing" : _rbAssignment.Checked ? "assignment" : "training";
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
        RefreshAuthUi();
    }

    private void ImportExamFile()
    {
        using var ofd = new OpenFileDialog
        {
            Title = "Nhập đề thi vào thư viện MosPractice",
            Filter = "Gói đề MosPractice (*.mospractice;*.expractice;*.json)|*.mospractice;*.expractice;*.json|Tất cả (*.*)|*.*"
        };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            Directory.CreateDirectory(UserExamsDir);
            var dest = Path.Combine(UserExamsDir, Path.GetFileName(ofd.FileName));
            File.WriteAllBytes(dest, File.ReadAllBytes(ofd.FileName));
            ReloadCatalog();
            _lblStatus.Text = $"Đã nhập đề: {Path.GetFileName(dest)}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Không thể nhập đề: " + ex.Message, "Lỗi nhập đề", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void DeleteSelectedExam()
    {
        var item = SelectedExam;
        if (item == null) return;
        if (item.IsBuiltIn)
        {
            MessageBox.Show(this, "Không thể xóa đề mẫu tích hợp sẵn của MosPractice.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (MessageBox.Show(this, $"Xóa đề '{item.Title}' khỏi thư viện trên máy?", "Xác nhận xóa", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;
        try
        {
            File.Delete(item.Path);
            ReloadCatalog();
            _lblStatus.Text = "Đã xóa đề khỏi thư viện.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Không thể xóa: " + ex.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OpenExamsFolder()
    {
        try
        {
            Directory.CreateDirectory(UserExamsDir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{UserExamsDir}\"") { UseShellExecute = true });
        }
        catch { }
    }

    private void OpenWebPath(string path)
    {
        try
        {
            var url = "https://mospractice.vercel.app" + path;
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch { }
    }

    private void ShowLocalHistory()
    {
        var histPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MosPractice", "history.jsonl");
        if (!File.Exists(histPath))
        {
            MessageBox.Show(this, "Chưa có lịch sử làm bài cục bộ nào. Hoàn thành một bài thi để xem tại đây.", "Lịch sử làm bài", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var lines = File.ReadAllLines(histPath).Reverse().Take(30);
        var sb = new StringBuilder();
        foreach (var line in lines)
        {
            try
            {
                using var d = JsonDocument.Parse(line);
                var r = d.RootElement;
                var ts = r.TryGetProperty("at", out var a) ? a.GetString() : "";
                var app = r.TryGetProperty("app", out var ap) ? ap.GetString() : "excel";
                var title = r.TryGetProperty("title", out var t) ? t.GetString() : "";
                var sc = r.TryGetProperty("score1000", out var s) ? s.GetInt32() : 0;
                sb.AppendLine($"• [{ts}] [{app?.ToUpperInvariant()}] {title} — {sc}/1000");
            }
            catch { }
        }
        MessageBox.Show(this, sb.Length > 0 ? sb.ToString() : "Chưa có dữ liệu.", "Lịch sử làm bài gần đây", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void GradeSubmissionZip()
    {
        using var ofd = new OpenFileDialog { Title = "Chọn file bài nộp (.zip)", Filter = "Gói bài nộp (*.zip)|*.zip" };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            using var zip = ZipFile.OpenRead(ofd.FileName);
            var summaryEntry = zip.GetEntry("result.json") ?? zip.GetEntry("summary.json");
            if (summaryEntry != null)
            {
                using var sr = new StreamReader(summaryEntry.Open());
                MessageBox.Show(this, sr.ReadToEnd(), $"Kết quả bài nộp: {Path.GetFileName(ofd.FileName)}", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                MessageBox.Show(this, $"Gói .zip gồm {zip.Entries.Count} tệp:\n" + string.Join("\n", zip.Entries.Select(e => "• " + e.FullName)), "Nội dung bài nộp", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Không đọc được file .zip: " + ex.Message, "Lỗi chấm bài", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void BatchGradeFolderToCsv()
    {
        var item = SelectedExam;
        if (item == null || item.Path.StartsWith("__builtin__", StringComparison.Ordinal))
        {
            MessageBox.Show(this, "Hãy chọn một đề thi cụ thể (.json / .mospractice) ở danh sách bên trái trước khi chấm thư mục.", "Chọn đề thi", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using var fbd = new FolderBrowserDialog { Description = "Chọn thư mục chứa các file bài làm của học viên (.xlsx / .docx / .pptx)" };
        if (fbd.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            var pkg = MosPackageLoader.Load(item.Path, "testing");
            var project = pkg.Exam.Projects.FirstOrDefault();
            if (project == null) { MessageBox.Show(this, "Đề thi không có project nào.", "Lỗi"); return; }

            string ext = item.App == "word" ? "*.docx" : item.App == "powerpoint" ? "*.pptx" : "*.xlsx";
            var files = Directory.GetFiles(fbd.SelectedPath, ext, SearchOption.AllDirectories)
                .Where(f => !Path.GetFileName(f).StartsWith("~$")).ToList();
            if (files.Count == 0)
            {
                MessageBox.Show(this, $"Không tìm thấy file {ext} nào trong thư mục đã chọn.", "Không có bài làm");
                return;
            }

            var csv = new StringBuilder();
            csv.AppendLine("FileName,Subject,PassedTasks,TotalTasks,Score1000,Status,Error");
            int okCount = 0;
            foreach (var f in files)
            {
                try
                {
                    var pr = Grader.GradeProjectAuto(item.App, f, project);
                    int passed = pr.Tasks.Count(r => r.FullyCorrect);
                    int total = Math.Max(1, pr.Tasks.Count);
                    int score1000 = (int)Math.Round(passed * 1000.0 / total);
                    string status = score1000 >= 700 ? "DAT" : "CHUA_DAT";
                    csv.AppendLine($"\"{Path.GetFileName(f)}\",{item.App},{passed},{total},{score1000},{status},\"\"");
                    okCount++;
                }
                catch (Exception ex)
                {
                    csv.AppendLine($"\"{Path.GetFileName(f)}\",{item.App},0,0,0,ERROR,\"{ex.Message.Replace("\"", "'")}\"");
                }
            }

            var outCsv = Path.Combine(fbd.SelectedPath, $"MosPractice-KetQua-{item.App}-{DateTime.Now:yyyyMMdd-HHmm}.csv");
            File.WriteAllText(outCsv, csv.ToString(), new UTF8Encoding(true));
            _lblStatus.Text = $"Đã chấm xong {okCount}/{files.Count} bài -> {Path.GetFileName(outCsv)}";
            MessageBox.Show(this, $"Đã chấm xong {okCount}/{files.Count} file ({ext}).\nBáo cáo CSV đã lưu tại:\n{outCsv}", "Hoàn tất chấm hàng loạt", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Lỗi khi chấm hàng loạt: " + ex.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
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
        var info = await UpdateService.CheckAsync(_serverUrl);
        if (info == null)
        {
            MessageBox.Show(this, "Không thể kiểm tra cập nhật lúc này. Vui lòng kiểm tra kết nối mạng.", "Cập nhật", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!UpdateService.IsNewer(info.LatestVersion, UpdateService.CurrentVersion))
        {
            MessageBox.Show(this, $"Bạn đang dùng phiên bản mới nhất (v{UpdateService.CurrentVersion}).", "Cập nhật", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using var dlg = new UpdatePromptDialog(info, false);
        dlg.ShowDialog(this);
    }
}
