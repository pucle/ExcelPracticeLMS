using System.Runtime.InteropServices;
using System.Text.Json;
using ExamEngine;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

namespace MosPractice.Desktop;

/// <summary>
/// Phase 2 Spike: Bottom-docked horizontal exam bar for Windows Desktop (Excel / Word / PowerPoint).
/// Fixes old right-pane flaws:
/// - Slim 34px subject-colored title bar ONLY (no large color blocks)
/// - Training mode shows elapsed time (NEVER countdown)
/// - Mode locked at launch (no mid-exam Training/Testing switcher)
/// - "Đổi đề" moved into "..." menu
/// - Compact desktop-sized buttons (32-34px), tab strip (Tổng quan + Câu 1..N with flag & tick), zero wasted whitespace
/// - Resizable height (160-260px), collapsible to 34px, supports SHAppBarMessage (ABE_BOTTOM) and SetWindowPos
/// </summary>
public sealed class BottomExamBarForm : Form
{
    private const int HotkeyIdResetScreen = 0x4D50;
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly OfficeComHost _office = new();
    private readonly AppBarHelper _appBar = new();
    private readonly Timer _clock = new() { Interval = 1000 };
    private readonly Timer _dockDebounce = new() { Interval = 200 };
    private readonly ToolTip _tip = new();
    private NotifyIcon? _tray;
    private ToolStripMenuItem? _miModeFloat;
    private ToolStripMenuItem? _miModeAppBar;
    private ToolStripMenuItem? _miModeOff;
    private string _pendingDockReason = "debounce";
    private readonly string _workRoot;
    private readonly string? _lockedHost;
    private string _mode; // locked at exam start: training | testing
    private string _dockMethod; // float (safe default) | appbar | off
    private readonly bool _forceAppBar;
    private readonly Size? _simViewport;
    private readonly float _dpiScale;
    private readonly string? _launchUri;
    private readonly string? _simulateUpdateVersion;

    private SavedAuthSession _auth;
    private string _activeAttemptId = "";
    private UpdateManifestInfo? _availableUpdate;
    private Exam? _exam;
    private string _examBaseDir = "";
    private string _appKind = "excel";
    private bool _isDark;
    private bool _collapsed;
    private int _expandedHeight = 204;
    private float _contentFontPt = 10.5f;
    private int _projIdx;
    private int _activeTab = 1; // 0 = Tổng quan, 1..N = Câu 1..N
    private int _remainingSec = 50 * 60;
    private int _elapsedSec;
    private bool _hintOpen;

    private readonly Dictionary<string, string> _projectWorkFiles = new();
    private readonly Dictionary<string, string> _submittedProjectSnapshots = new();
    private readonly HashSet<string> _flaggedTasks = new();
    private readonly HashSet<string> _doneTasks = new();
    private readonly Dictionary<string, TaskResult> _lastResults = new();
    private readonly string _prefsPath;
    private readonly string _sessionPath;
    private string _currentExamPath = "";
    private bool _officeLostNotified;

    // Panels
    private Panel _resizeGrip = null!;
    private Panel _titleBar = null!;
    private Panel _tabBar = null!;
    private FlowLayoutPanel _tabFlow = null!;
    private Panel _contentPanel = null!;
    private Panel _hintPanel = null!;
    private Panel _actionBar = null!;

    // Title bar controls
    private Label _lblSubject = null!;
    private Label _lblProject = null!;
    private Label _lblMode = null!;
    private Label _lblClock = null!;
    private Button _btnFontDec = null!;
    private Button _btnFontReset = null!;
    private Button _btnFontInc = null!;
    private Button _btnResetProject = null!;
    private Button _btnSubmitProject = null!;
    private Button _btnAccount = null!;
    private Button _btnUpdate = null!;
    private Button _btnCollapse = null!;
    private Button _btnMenu = null!;
    private ContextMenuStrip _moreMenu = null!;

    // Content controls
    private Label _lblObjective = null!;
    private Label _lblBodyText = null!;
    private Label _lblHintText = null!;

    // Bottom action controls
    private Button _btnPrev = null!;
    private Button _btnFlag = null!;
    private Button _btnDone = null!;
    private Button _btnCheck = null!;
    private Button _btnHint = null!;
    private Button _btnSolution = null!;
    private Label _lblInlineFeedback = null!;
    private Button _btnNext = null!;

    // Resize drag state
    private bool _draggingResize;
    private int _dragStartY;
    private int _dragStartH;

    public BottomExamBarForm(
        string? initialExamPath,
        string initialMode,
        string? lockedHost = null,
        bool? forceDark = null,
        string dockMethod = "float",
        Size? simViewport = null,
        int simDpiPercent = 100,
        string? launchUri = null,
        string? simulateUpdateVersion = null,
        bool forceAppBar = false)
    {
        _mode = initialMode == "testing" ? "testing" : "training";
        _lockedHost = string.IsNullOrWhiteSpace(lockedHost) ? null : SubjectTheme.NormalizeApp(lockedHost);
        _appKind = _lockedHost ?? SubjectTheme.DetectRunningOfficeHost() ?? "excel";
        _isDark = forceDark ?? SubjectTheme.DetectOfficeDarkTheme();
        _dockMethod = NormalizeDockMode(dockMethod);
        _forceAppBar = forceAppBar;
        _simViewport = simViewport;
        _dpiScale = Math.Clamp(simDpiPercent / 100f, 1.0f, 2.0f);
        _launchUri = launchUri;
        _simulateUpdateVersion = simulateUpdateVersion;
        _auth = SecureAuthStore.Load();
        _expandedHeight = Math.Clamp((int)Math.Round(198 * _dpiScale), 160, 290);
        _contentFontPt = 10.5f * (_dpiScale > 1.2f ? 1.15f : 1.0f);

        _workRoot = Path.Combine(Path.GetTempPath(), "MosPracticeDesktop", Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_workRoot);
        var appDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MosPractice");
        Directory.CreateDirectory(appDataDir);
        _prefsPath = Path.Combine(appDataDir, "desktop-prefs.json");
        _sessionPath = Path.Combine(appDataDir, "saved-session.json");
        LoadSavedHeightPreference();

        Text = $"MosPractice v{UpdateService.CurrentVersion} — Bảng thi MOS";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = true;
        TopMost = true;
        KeyPreview = true;
        Font = new Font("Segoe UI", 9f * (_dpiScale > 1.2f ? 1.1f : 1f));
        StartPosition = FormStartPosition.Manual;

        BuildLayout();
        InitTrayAndEmergencyControls();
        ApplyTheme();

        _dockDebounce.Tick += (_, _) =>
        {
            _dockDebounce.Stop();
            ApplyBottomDock(_pendingDockReason);
        };
        _appBar.FallbackToFloatRequested += reason =>
        {
            _dockMethod = "float";
            UpdateDockMenuChecks();
            if (IsHandleCreated && !IsDisposed)
            {
                BeginInvoke(() =>
                {
                    _lblInlineFeedback.Text = "⚠ Đã tự chuyển sang Thanh nổi an toàn & khôi phục màn hình";
                    _tray?.ShowBalloonTip(3500, "MosPractice — Bảo vệ màn hình", reason, ToolTipIcon.Info);
                });
            }
            _ = ReportAnonymousDockTelemetryAsync("loop_breaker_tripped");
        };

        _clock.Tick += (_, _) => OnClockTick();
        KeyDown += OnKeyShortcut;
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        DpiChanged += (_, _) => ScheduleDebouncedDock("dpi_change");
        Shown += (_, _) =>
        {
            try { RegisterHotKey(Handle, HotkeyIdResetScreen, MOD_CONTROL | MOD_ALT | MOD_SHIFT, (uint)Keys.M); } catch { }
            ApplyBottomDock("init");
            if (DockStabilitySelfTest.IsRunning) return;
            _ = CheckRemoteClientConfigAndUpdatesAsync();
            if (!string.IsNullOrWhiteSpace(_launchUri))
                BeginInvoke(async () => await HandleLaunchUriAsync(_launchUri));
            else if (!string.IsNullOrWhiteSpace(initialExamPath) && File.Exists(initialExamPath))
                BeginInvoke(() => LoadExam(initialExamPath));
            else
            {
                var bundled = FindBundledSampleForApp(_appKind);
                if (!string.IsNullOrWhiteSpace(bundled))
                    BeginInvoke(() => LoadExam(bundled));
            }
        };
        EventHandler onProcessExit = (_, _) => EmergencyReleaseDock();
        FormClosing += (_, _) =>
        {
            _clock.Stop();
            _dockDebounce.Stop();
            SaveSessionProgress();
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            AppDomain.CurrentDomain.ProcessExit -= onProcessExit;
            EmergencyReleaseDock();
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); _tray = null; }
            _office.Dispose();
        };
        AppDomain.CurrentDomain.ProcessExit += onProcessExit;
    }

    private static string NormalizeDockMode(string? mode) => (mode ?? "").Trim().ToLowerInvariant() switch
    {
        "appbar" => "appbar",
        "off" => "off",
        _ => "float"
    };

    public void EmergencyReleaseDock()
    {
        try { if (!IsDisposed && IsHandleCreated) UnregisterHotKey(Handle, HotkeyIdResetScreen); } catch { }
        try { _appBar.Unregister(); } catch { }
    }

    public void ReceiveForwardedArgsFromPipe(string[] args)
    {
        if (!IsHandleCreated || IsDisposed) return;
        BeginInvoke(async () =>
        {
            if (_dockMethod == "off") SetDockMode("float");
            Visible = true;
            Activate();
            for (int i = 0; i < args.Length; i++)
            {
                var a = args[i];
                if (a.StartsWith("mospractice://", StringComparison.OrdinalIgnoreCase))
                {
                    await HandleLaunchUriAsync(a);
                    return;
                }
                if (a == "--uri" && i + 1 < args.Length)
                {
                    await HandleLaunchUriAsync(args[++i]);
                    return;
                }
                if (a == "--exam" && i + 1 < args.Length && File.Exists(args[i + 1]))
                {
                    LoadExam(args[++i]);
                    return;
                }
                if (!a.StartsWith("--") && File.Exists(a))
                {
                    LoadExam(a);
                    return;
                }
            }
        });
    }

    private void OnDisplayChanged(object? sender, EventArgs e)
    {
        ScheduleDebouncedDock("display_change");
    }

    private void ScheduleDebouncedDock(string reason)
    {
        if (!IsHandleCreated || IsDisposed || _dockMethod == "off") return;
        _pendingDockReason = reason;
        _dockDebounce.Stop();
        _dockDebounce.Start();
    }

    private void LoadSavedHeightPreference()
    {
        if (_simViewport.HasValue) return;
        try
        {
            if (!File.Exists(_prefsPath)) return;
            using var doc = JsonDocument.Parse(File.ReadAllText(_prefsPath));
            if (doc.RootElement.TryGetProperty("bottomBarHeight", out var hProp) && hProp.TryGetInt32(out int h))
                _expandedHeight = Math.Clamp(h, 160, 300);
        }
        catch { }
    }

    private void SaveHeightPreference()
    {
        if (_simViewport.HasValue) return;
        try
        {
            File.WriteAllText(_prefsPath, JsonSerializer.Serialize(new { bottomBarHeight = _expandedHeight }));
        }
        catch { }
    }

    private void SaveSessionProgress()
    {
        if (_exam == null || string.IsNullOrWhiteSpace(_currentExamPath)) return;
        try
        {
            var payload = new
            {
                examPath = _currentExamPath,
                examId = _exam.Id,
                mode = _mode,
                projIdx = _projIdx,
                activeTab = _activeTab,
                elapsedSec = _elapsedSec,
                remainingSec = _remainingSec,
                flagged = _flaggedTasks.ToArray(),
                done = _doneTasks.ToArray(),
                savedAt = DateTime.UtcNow.ToString("O")
            };
            File.WriteAllText(_sessionPath, JsonSerializer.Serialize(payload));
        }
        catch { }
    }

    private int S(int px) => (int)Math.Round(px * _dpiScale);

    private void BuildLayout()
    {
        // 1. Top resize grip (4px)
        _resizeGrip = new Panel { Dock = DockStyle.Top, Height = 4, Cursor = Cursors.SizeNS };
        _resizeGrip.MouseDown += (_, e) => { _draggingResize = true; _dragStartY = Cursor.Position.Y; _dragStartH = Height; };
        _resizeGrip.MouseMove += (_, _) =>
        {
            if (!_draggingResize) return;
            int delta = _dragStartY - Cursor.Position.Y;
            _expandedHeight = Math.Clamp(_dragStartH + delta, 150, 300);
            _collapsed = false;
            ApplyBottomDock("user_resize");
        };
        _resizeGrip.MouseUp += (_, _) => { _draggingResize = false; SaveHeightPreference(); };

        // 2. Slim Title Bar (34px, subject color ONLY here)
        _titleBar = new Panel { Dock = DockStyle.Top, Height = S(34), Padding = new Padding(8, 0, 8, 0) };

        var titleLeft = new FlowLayoutPanel
        {
            Dock = DockStyle.Left, AutoSize = true, WrapContents = false,
            BackColor = Color.Transparent, Padding = new Padding(0, S(5), 0, 0)
        };
        _lblSubject = new Label { Text = "EXCEL · MO-210", AutoSize = true, ForeColor = Color.White, Font = new Font("Segoe UI", 9f, FontStyle.Bold), Margin = new Padding(0, 3, 10, 0) };
        _lblProject = new Label { Text = "Dự án 1/7", AutoSize = true, ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 9f), Margin = new Padding(0, 3, 10, 0) };
        _lblMode = new Label { Text = _mode == "testing" ? "Testing" : "Training", AutoSize = true, ForeColor = Color.FromArgb(230, 245, 235), Font = new Font("Segoe UI", 8.5f), Margin = new Padding(0, 3, 12, 0) };
        _lblClock = new Label { Text = _mode == "testing" ? "50:00" : "00:00", AutoSize = true, ForeColor = Color.White, Font = new Font("Consolas", 9.5f, FontStyle.Bold), Margin = new Padding(0, 2, 12, 0) };
        _tip.SetToolTip(_lblClock, _mode == "testing" ? "Thời gian còn lại (Testing Mode)" : "Thời gian đã dùng (Training không giới hạn)");

        _btnFontDec = MakeHeaderBtn("A-", S(28), (_, _) => AdjustFont(-1f));
        _btnFontReset = MakeHeaderBtn("A", S(24), (_, _) => { _contentFontPt = 10.5f; RefreshContent(); });
        _btnFontInc = MakeHeaderBtn("A+", S(30), (_, _) => AdjustFont(1f));
        _tip.SetToolTip(_btnFontDec, "Thu nhỏ chữ");
        _tip.SetToolTip(_btnFontInc, "Phóng to chữ");

        titleLeft.Controls.AddRange(new Control[] { _lblSubject, _lblProject, _lblMode, _lblClock, _btnFontDec, _btnFontReset, _btnFontInc });

        var titleRight = new FlowLayoutPanel
        {
            Dock = DockStyle.Right, AutoSize = true, WrapContents = false,
            BackColor = Color.Transparent, Padding = new Padding(0, S(4), 0, 0)
        };
        _btnAccount = MakeHeaderBtn(GetAccountButtonLabel(), S(104), (_, _) => OpenLoginOrMyItems());
        _tip.SetToolTip(_btnAccount, "Đăng nhập & mở danh sách Bài của tôi (Study Guide, Saved Tests, Đề mẫu)");
        _btnUpdate = MakeHeaderBtn($"v{UpdateService.CurrentVersion}", S(56), (_, _) => OnUpdateButtonClick());
        _tip.SetToolTip(_btnUpdate, "Phiên bản hiện tại & kiểm tra cập nhật tự động");
        _btnResetProject = MakeHeaderBtn("Làm lại project", S(98), (_, _) => ResetCurrentProject());
        _btnSubmitProject = MakeHeaderBtn("Nộp project", S(88), (_, _) => SubmitProject());
        _btnSubmitProject.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        _btnCollapse = MakeHeaderBtn("▾", S(28), (_, _) => ToggleCollapse());
        _tip.SetToolTip(_btnCollapse, "Thu gọn / Mở rộng thanh thi (Alt+M)");
        _btnMenu = MakeHeaderBtn("⋯", S(30), (_, _) => _moreMenu.Show(_btnMenu, new Point(0, _btnMenu.Height)));
        _tip.SetToolTip(_btnMenu, "Menu khác (Bài của tôi, Đổi đề, Chọn môn Office, Cập nhật, Sáng/Tối)");

        _moreMenu = new ContextMenuStrip();
        _moreMenu.Items.Add("Bài của tôi / Đăng nhập...", null, (_, _) => OpenLoginOrMyItems());
        _moreMenu.Items.Add("Đổi đề thi (.mospractice / .json)...", null, (_, _) => PromptOpenExam());
        _moreMenu.Items.Add("Chọn ứng dụng Office (Word / Excel / PowerPoint)...", null, (_, _) => OpenOfficePicker());
        _moreMenu.Items.Add(new ToolStripSeparator());

        var dockSub = new ToolStripMenuItem("Chế độ hiển thị bảng thi");
        _miModeFloat = new ToolStripMenuItem("Thanh nổi ở đáy (An toàn · Mặc định)", null, (_, _) => SetDockMode("float"));
        _miModeAppBar = new ToolStripMenuItem("Dính đáy màn hình (AppBar)", null, (_, _) => SetDockMode("appbar"));
        _miModeOff = new ToolStripMenuItem("Ẩn xuống khay hệ thống (Tắt thanh)", null, (_, _) => SetDockMode("off"));
        dockSub.DropDownItems.AddRange(new ToolStripItem[] { _miModeFloat, _miModeAppBar, _miModeOff });
        _moreMenu.Items.Add(dockSub);
        _moreMenu.Items.Add("Khôi phục màn hình ngay (Ctrl+Alt+Shift+M)", null, (_, _) => ResetScreenAndSwitchToFloat());
        _moreMenu.Items.Add(new ToolStripSeparator());

        _moreMenu.Items.Add($"Kiểm tra cập nhật (v{UpdateService.CurrentVersion})", null, (_, _) => OnUpdateButtonClick());
        _moreMenu.Items.Add("Mở thư mục file dự án", null, (_, _) => OpenProjectFolder());
        _moreMenu.Items.Add("Chuyển giao diện Sáng / Tối", null, (_, _) => { _isDark = !_isDark; ApplyTheme(); });
        _moreMenu.Items.Add("Phím tắt: Alt+←/→ câu, Alt+M thu gọn, Ctrl+Alt+Shift+M khôi phục màn hình", null, null).Enabled = false;
        _moreMenu.Items.Add(new ToolStripSeparator());
        _moreMenu.Items.Add("Thoát và khôi phục màn hình", null, (_, _) => { ResetScreenAndSwitchToFloat(); Close(); });
        UpdateDockMenuChecks();

        titleRight.Controls.AddRange(new Control[] { _btnAccount, _btnUpdate, _btnResetProject, _btnSubmitProject, _btnCollapse, _btnMenu });
        _titleBar.Controls.Add(titleRight);
        _titleBar.Controls.Add(titleLeft);

        // 3. Tab Row (30px: Tổng quan + Câu 1..N)
        _tabBar = new Panel { Dock = DockStyle.Top, Height = S(30), Padding = new Padding(6, 2, 6, 0) };
        _tabFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, WrapContents = false, AutoScroll = true,
            BackColor = Color.Transparent, Margin = new Padding(0)
        };
        _tabBar.Controls.Add(_tabFlow);

        // 4. Bottom Action Bar (34px, desktop-sized controls)
        _actionBar = new Panel { Dock = DockStyle.Bottom, Height = S(34), Padding = new Padding(8, S(3), 8, S(3)) };

        var actLeft = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, BackColor = Color.Transparent };
        _btnPrev = MakeActionBtn("← Câu trước", S(94), (_, _) => MoveTask(-1));
        _tip.SetToolTip(_btnPrev, "Câu trước (Alt+Left)");
        actLeft.Controls.Add(_btnPrev);

        var actRight = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, BackColor = Color.Transparent };
        _btnNext = MakeActionBtn("Câu sau →", S(90), (_, _) => MoveTask(1));
        _tip.SetToolTip(_btnNext, "Câu sau (Alt+Right)");
        actRight.Controls.Add(_btnNext);

        var actCenter = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, BackColor = Color.Transparent, Padding = new Padding(8, 0, 8, 0) };
        _btnFlag = MakeActionBtn("⚑ Đánh dấu xem lại", S(136), (_, _) => ToggleFlag());
        _tip.SetToolTip(_btnFlag, "Đánh dấu xem lại (Alt+F)");
        _btnDone = MakeActionBtn("✓ Đánh dấu hoàn thành", S(152), (_, _) => ToggleDone());
        _tip.SetToolTip(_btnDone, "Đánh dấu hoàn thành (Alt+D)");
        _btnCheck = MakeActionBtn("Kiểm tra câu này", S(116), (_, _) => GradeCurrentTask());
        _btnHint = MakeActionBtn("Gợi ý", S(58), (_, _) => { _hintOpen = !_hintOpen; RefreshContent(); });
        _btnSolution = MakeActionBtn("Xem cách làm", S(96), (_, _) => ShowSolutionDialog());
        _lblInlineFeedback = new Label { AutoSize = true, Font = new Font("Segoe UI Semibold", 8.5f), Margin = new Padding(8, 6, 0, 0), Text = "" };

        bool isTraining = _mode == "training";
        _btnCheck.Visible = isTraining;
        _btnHint.Visible = isTraining;
        _btnSolution.Visible = isTraining;

        actCenter.Controls.AddRange(new Control[] { _btnFlag, _btnDone, _btnCheck, _btnHint, _btnSolution, _lblInlineFeedback });
        _actionBar.Controls.Add(actCenter);
        _actionBar.Controls.Add(actRight);
        _actionBar.Controls.Add(actLeft);

        // 5. Content Area (fills remaining height, high contrast, zero wasted space)
        _contentPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 6, 12, 4), AutoScroll = true };
        _lblObjective = new Label
        {
            Dock = DockStyle.Top, Height = S(18), TextAlign = ContentAlignment.MiddleRight,
            Font = new Font("Consolas", 8f), Text = ""
        };
        _lblBodyText = new Label
        {
            Dock = DockStyle.Top, AutoSize = true, MaximumSize = new Size(1800, 0),
            Font = new Font("Segoe UI", _contentFontPt), Text = "Chưa mở đề thi. Bấm menu ⋯ > Đổi đề thi..."
        };
        _hintPanel = new Panel { Dock = DockStyle.Top, AutoSize = true, Visible = false, Padding = new Padding(8, 4, 8, 4), Margin = new Padding(0, 4, 0, 0) };
        _lblHintText = new Label { AutoSize = true, Font = new Font("Segoe UI", 9f), Text = "" };
        _hintPanel.Controls.Add(_lblHintText);

        _contentPanel.Controls.Add(_hintPanel);
        _contentPanel.Controls.Add(_lblBodyText);
        _contentPanel.Controls.Add(_lblObjective);

        Controls.Add(_contentPanel);
        Controls.Add(_actionBar);
        Controls.Add(_tabBar);
        Controls.Add(_titleBar);
        Controls.Add(_resizeGrip);
    }

    private Button MakeHeaderBtn(string text, int width, EventHandler onClick)
    {
        var b = new Button
        {
            Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(Math.Max(26, width), S(24)), Height = S(24),
            Padding = new Padding(6, 0, 6, 0), FlatStyle = FlatStyle.Flat,
            ForeColor = Color.White, BackColor = Color.FromArgb(44, 255, 255, 255),
            Font = new Font("Segoe UI", 8.2f), Margin = new Padding(2, 0, 2, 0), TabStop = true
        };
        b.FlatAppearance.BorderSize = 0;
        b.Click += onClick;
        return b;
    }

    private Button MakeActionBtn(string text, int width, EventHandler onClick)
    {
        var b = new Button
        {
            Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(Math.Max(56, width), S(26)), Height = S(26),
            Padding = new Padding(8, 0, 8, 0), FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 8.5f), Margin = new Padding(2, 0, 2, 0), TabStop = true
        };
        b.FlatAppearance.BorderSize = 1;
        b.Click += onClick;
        return b;
    }

    private void InitTrayAndEmergencyControls()
    {
        if (DockStabilitySelfTest.IsRunning) return;
        try
        {
            var trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("Hiện bảng thi MosPractice", null, (_, _) =>
            {
                if (_dockMethod == "off") SetDockMode("float");
                Visible = true;
                Activate();
            });
            trayMenu.Items.Add("Chế độ Thanh nổi (An toàn · Mặc định)", null, (_, _) => SetDockMode("float"));
            trayMenu.Items.Add("Chế độ Dính đáy (AppBar)", null, (_, _) => SetDockMode("appbar"));
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("Khôi phục màn hình ngay (Ctrl+Alt+Shift+M)", null, (_, _) => ResetScreenAndSwitchToFloat());
            trayMenu.Items.Add("Thoát và khôi phục màn hình", null, (_, _) =>
            {
                ResetScreenAndSwitchToFloat();
                Close();
            });

            _tray = new NotifyIcon
            {
                Icon = SystemIcons.Application,
                Text = "MosPractice — Luyện thi MOS (Chuột phải để khôi phục màn hình)",
                ContextMenuStrip = trayMenu,
                Visible = !_simViewport.HasValue
            };
            _tray.DoubleClick += (_, _) =>
            {
                if (_dockMethod == "off") SetDockMode("float");
                Visible = true;
                Activate();
            };
        }
        catch { }
    }

    private void UpdateDockMenuChecks()
    {
        if (_miModeFloat != null) _miModeFloat.Checked = _dockMethod == "float";
        if (_miModeAppBar != null) _miModeAppBar.Checked = _dockMethod == "appbar";
        if (_miModeOff != null) _miModeOff.Checked = _dockMethod == "off";
    }

    public void SetDockMode(string newMode)
    {
        var norm = NormalizeDockMode(newMode);
        if (_dockMethod == norm && Visible == (norm != "off")) return;
        DockDiagLogger.Log("SET_DOCK_MODE", $"{_dockMethod} -> {norm}", Handle, "user");
        if (_dockMethod == "appbar" && norm != "appbar")
            _appBar.Unregister();

        _dockMethod = norm;
        UpdateDockMenuChecks();

        if (_dockMethod == "off")
        {
            Visible = false;
            _tray?.ShowBalloonTip(2500, "MosPractice đang chạy dưới khay hệ thống", "Nhấp đúp biểu tượng MosPractice ở khay hệ thống để mở lại bảng thi.", ToolTipIcon.Info);
            return;
        }

        Visible = true;
        ApplyBottomDock("mode_switch");
    }

    public void ResetScreenAndSwitchToFloat()
    {
        DockDiagLogger.Log("EMERGENCY_RESET_SCREEN", "Detaching AppBar and restoring WorkArea", Handle, "hotkey");
        _appBar.Unregister();
        ScreenRecovery.RestoreAllMonitorsWorkArea();
        _dockMethod = "float";
        UpdateDockMenuChecks();
        Visible = true;
        ApplyBottomDock("mode_switch");
        _lblInlineFeedback.Text = "✓ Đã khôi phục vùng làm việc màn hình & chuyển sang Thanh nổi an toàn";
    }

    private void ApplyBottomDock(string reason = "manual")
    {
        if (_dockMethod == "off")
        {
            _appBar.Unregister();
            Visible = false;
            return;
        }

        int targetH = _collapsed ? S(38) : _expandedHeight;
        _tabBar.Visible = !_collapsed;
        _contentPanel.Visible = !_collapsed;
        _actionBar.Visible = !_collapsed;
        _btnCollapse.Text = _collapsed ? "▴" : "▾";

        if (_simViewport.HasValue)
        {
            var bounds = new Rectangle(0, 0, _simViewport.Value.Width, _simViewport.Value.Height);
            AppBarHelper.ApplySetWindowPosBottom(this, bounds, targetH);
        }
        else if (_dockMethod == "appbar")
        {
            _appBar.ApplyAppBarBottom(this, targetH, _collapsed, reason);
        }
        else
        {
            if (_appBar.IsRegistered) _appBar.Unregister();
            _appBar.ApplyFloatBottom(this, targetH, _collapsed);
        }

        _lblBodyText.MaximumSize = new Size(Math.Max(400, Width - 36), 0);
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_QUERYENDSESSION = 0x0011;
        const int WM_ENDSESSION = 0x0016;
        const int WM_WINDOWPOSCHANGING = 0x0046;
        const int WM_WINDOWPOSCHANGED = 0x0047;
        const int WM_DISPLAYCHANGE = 0x007E;
        const int WM_DPICHANGED = 0x02E0;
        const int WM_HOTKEY = 0x0312;

        if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HotkeyIdResetScreen)
        {
            ResetScreenAndSwitchToFloat();
            return;
        }
        if (m.Msg == WM_QUERYENDSESSION || m.Msg == WM_ENDSESSION)
        {
            EmergencyReleaseDock();
        }
        else if (m.Msg == WM_WINDOWPOSCHANGING)
        {
            if (_dockMethod == "appbar" && _appBar.IsRegistered && !_draggingResize)
                _appBar.LockWindowPosIfDocked(ref m);
        }
        else if (m.Msg == _appBar.CallbackMessageId)
        {
            int wp = m.WParam.ToInt32();
            if (wp == AppBarHelper.ABN_FULLSCREENAPP)
            {
                _appBar.HandleFullscreenApp(this, m.LParam != IntPtr.Zero);
            }
            else if (wp == AppBarHelper.ABN_POSCHANGED)
            {
                DockDiagLogger.Log("ABN_POSCHANGED", $"lParam={m.LParam} curBounds={Bounds}", Handle, "shell");
                if (_dockMethod == "appbar" && !_appBar.ShouldIgnoreSelfPosChanged())
                    ScheduleDebouncedDock("abn_poschanged");
            }
        }
        else if (m.Msg == WM_WINDOWPOSCHANGED)
        {
            DockDiagLogger.Log("WM_WINDOWPOSCHANGED", $"curBounds={Bounds}", Handle, "win32");
        }
        else if (m.Msg == WM_DPICHANGED)
        {
            DockDiagLogger.Log("WM_DPICHANGED", $"wParam={m.WParam}", Handle, "win32");
            ScheduleDebouncedDock("dpi_change");
        }
        else if (m.Msg == WM_DISPLAYCHANGE)
        {
            DockDiagLogger.Log("WM_DISPLAYCHANGE", $"lParam={m.LParam}", Handle, "win32");
            ScheduleDebouncedDock("display_change");
        }
        base.WndProc(ref m);
    }

    private void ToggleCollapse()
    {
        _collapsed = !_collapsed;
        ApplyBottomDock("user_collapse");
    }

    private void AdjustFont(float delta)
    {
        _contentFontPt = Math.Clamp(_contentFontPt + delta, 8.5f, 16f);
        RefreshContent();
    }

    private void OnKeyShortcut(object? sender, KeyEventArgs e)
    {
        if (!e.Alt) return;
        if (e.KeyCode == Keys.Left) { MoveTask(-1); e.Handled = true; }
        else if (e.KeyCode == Keys.Right) { MoveTask(1); e.Handled = true; }
        else if (e.KeyCode == Keys.F) { ToggleFlag(); e.Handled = true; }
        else if (e.KeyCode == Keys.D) { ToggleDone(); e.Handled = true; }
        else if (e.KeyCode == Keys.M) { ToggleCollapse(); e.Handled = true; }
    }

    private static string? FindBundledSampleForApp(string appKind)
    {
        var fileName = appKind switch
        {
            "word" => "mo110-sample-1.json",
            "powerpoint" => "mo310-sample-1.json",
            _ => "mo210-sample-1.json"
        };
        var localApp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MosPractice", "App");
        var roots = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Exams", "Samples"),
            Path.Combine(AppContext.BaseDirectory, "Samples"),
            Path.Combine(localApp, "Exams", "Samples"),
            Path.Combine(localApp, "Samples"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "AddIn", "Exams", "Samples")),
        };
        foreach (var dir in roots)
        {
            try
            {
                var p = Path.Combine(dir, fileName);
                if (File.Exists(p)) return p;
            }
            catch { }
        }
        return null;
    }

    private string GetAccountButtonLabel()
    {
        if (!_auth.IsSignedIn) return "👤 Đăng nhập";
        var shortName = _auth.DisplayName.Length > 16 ? _auth.DisplayName[..15] + "…" : _auth.DisplayName;
        return $"👤 {shortName}";
    }

    private void OpenLoginOrMyItems()
    {
        using var dlg = new LoginMyItemsDialog(_auth);
        var res = dlg.ShowDialog(this);
        _auth = dlg.Session;
        _btnAccount.Text = GetAccountButtonLabel();
        if (res == DialogResult.OK && dlg.SelectedPackage != null)
            LoadExamPackage(dlg.SelectedPackage);
    }

    private void OpenOfficePicker()
    {
        using var dlg = new OfficePickerDialog("Chuyển môn / Mở ứng dụng Office", "Chọn Word, Excel hoặc PowerPoint để đổi giao diện và mở ứng dụng tương ứng.");
        if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedApp))
        {
            _appKind = dlg.SelectedApp;
            ApplyTheme();
            RefreshContent();
        }
    }

    private async Task CheckRemoteClientConfigAndUpdatesAsync()
    {
        if (!_forceAppBar && !_simViewport.HasValue && !string.IsNullOrWhiteSpace(_auth.ServerUrl))
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
                using var resp = await http.GetAsync($"{_auth.ServerUrl.TrimEnd('/')}/api/addin/client-config");
                if (resp.IsSuccessStatusCode)
                {
                    using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                    var r = doc.RootElement;
                    bool killAppBar = r.TryGetProperty("killAppBar", out var kp) && kp.ValueKind == JsonValueKind.True;
                    string remoteDock = r.TryGetProperty("dockMode", out var dp) ? (dp.GetString() ?? "float") : "float";
                    if (killAppBar && _dockMethod == "appbar")
                    {
                        DockDiagLogger.Log("REMOTE_KILL_SWITCH_ACTIVE", "Server disabled AppBar -> switching to float", Handle, "server");
                        if (IsHandleCreated && !IsDisposed)
                            BeginInvoke(() => SetDockMode("float"));
                    }
                    else if (remoteDock == "off" && _dockMethod != "off")
                    {
                        if (IsHandleCreated && !IsDisposed)
                            BeginInvoke(() => SetDockMode("off"));
                    }
                }
            }
            catch { }
        }
        await CheckForUpdatesBackgroundAsync();
    }

    private async Task ReportAnonymousDockTelemetryAsync(string evt)
    {
        if (string.IsNullOrWhiteSpace(_auth.ServerUrl)) return;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
            using var content = new StringContent(
                JsonSerializer.Serialize(new { @event = evt, version = UpdateService.CurrentVersion }),
                System.Text.Encoding.UTF8,
                "application/json");
            await http.PostAsync($"{_auth.ServerUrl.TrimEnd('/')}/api/addin/dock-telemetry", content);
        }
        catch { }
    }

    private async Task CheckForUpdatesBackgroundAsync()
    {
        try
        {
            UpdateManifestInfo? info = null;
            if (!string.IsNullOrWhiteSpace(_simulateUpdateVersion))
            {
                info = new UpdateManifestInfo(
                    LatestVersion: _simulateUpdateVersion,
                    MinSupportedVersion: "1.0.0",
                    ReleaseDate: DateTime.UtcNow.ToString("yyyy-MM-dd"),
                    ReleaseNotes: new[]
                    {
                        "Liên thông Study Guide / Saved Tests 1-click với mospractice://",
                        "Hỗ trợ gói .mospractice v2 (kèm file starter & đồng bộ điểm)",
                        "Bộ cài 1-Click MosPractice-Setup.exe tích hợp chọn Word / Excel / PowerPoint"
                    },
                    SetupExeUrl: $"{_auth.ServerUrl.TrimEnd('/')}/api/addin/download",
                    DownloadUrl: $"{_auth.ServerUrl.TrimEnd('/')}/api/addin/download",
                    Sha256: "",
                    Size: 0,
                    Required: false);
            }
            else
            {
                info = await UpdateService.CheckAsync(_auth.ServerUrl);
            }

            if (info != null && UpdateService.IsNewer(info.LatestVersion, UpdateService.CurrentVersion))
            {
                _availableUpdate = info;
                if (IsHandleCreated && !IsDisposed)
                {
                    BeginInvoke(() =>
                    {
                        _btnUpdate.Text = $"⬆ Cập nhật v{info.LatestVersion}";
                        _btnUpdate.BackColor = Color.FromArgb(0xD9, 0x77, 0x06); // Prominent amber badge
                        _btnUpdate.ForeColor = Color.White;
                        _btnUpdate.Font = new Font("Segoe UI", 8.2f, FontStyle.Bold);
                        _tip.SetToolTip(_btnUpdate, $"Đã có phiên bản mới v{info.LatestVersion} (hiện tại v{UpdateService.CurrentVersion}). Bấm để cập nhật.");
                    });
                }
            }
        }
        catch { }
    }

    private async void OnUpdateButtonClick()
    {
        var info = _availableUpdate ?? await UpdateService.CheckAsync(_auth.ServerUrl);
        if (info == null)
        {
            MessageBox.Show(this, $"Không thể kiểm tra cập nhật lúc này.\nPhiên bản hiện tại: v{UpdateService.CurrentVersion}.", "Kiểm tra cập nhật", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (!UpdateService.IsNewer(info.LatestVersion, UpdateService.CurrentVersion))
        {
            MessageBox.Show(this, $"MosPractice đang ở phiên bản mới nhất (v{UpdateService.CurrentVersion}).", "Đã cập nhật mới nhất", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _availableUpdate = info;
        var notes = info.ReleaseNotes.Length > 0 ? "\n• " + string.Join("\n• ", info.ReleaseNotes) : "";
        var warnActive = _exam != null ? "\n\n(Bài làm hiện tại sẽ được tự động lưu tiến độ trước khi mở trình cập nhật. Ứng dụng Office đang mở sẽ KHÔNG bị đóng ép.)" : "";
        var answer = MessageBox.Show(
            this,
            $"Đã có phiên bản MosPractice v{info.LatestVersion} (đang dùng v{UpdateService.CurrentVersion}).\n\nĐiểm mới:{notes}{warnActive}\n\nBạn có muốn tải và cập nhật ngay bây giờ?",
            "Cập nhật MosPractice",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Information);
        if (answer != DialogResult.Yes) return;

        SaveSessionProgress();
        var url = !string.IsNullOrWhiteSpace(info.SetupExeUrl) ? info.SetupExeUrl : info.DownloadUrl;
        _btnUpdate.Enabled = false;
        _btnUpdate.Text = "Đang tải 0%...";
        try
        {
            var prog = new Progress<int>(pct =>
            {
                if (IsHandleCreated && !IsDisposed) _btnUpdate.Text = $"Đang tải {pct}%...";
            });
            var file = await UpdateService.DownloadAndVerifyAsync(url, info.Sha256, prog);
            _btnUpdate.Text = $"⬆ Cài v{info.LatestVersion}";
            UpdateService.LaunchInstaller(file);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Không thể tải bản cập nhật: " + ex.Message, "Lỗi cập nhật", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _btnUpdate.Text = $"⬆ Cập nhật v{info.LatestVersion}";
        }
        finally
        {
            _btnUpdate.Enabled = true;
        }
    }

    private async Task HandleLaunchUriAsync(string uriText)
    {
        try
        {
            var uri = new Uri(uriText);
            var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            string sessionId = segments.Length > 0 ? segments[^1] : "";
            if (uri.Host.Equals("session", StringComparison.OrdinalIgnoreCase) && segments.Length > 0)
                sessionId = segments[0];

            string code = "";
            string server = _auth.ServerUrl;
            var q = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries);
            foreach (var kv in q)
            {
                var idx = kv.IndexOf('=');
                if (idx <= 0) continue;
                var k = Uri.UnescapeDataString(kv[..idx]);
                var v = Uri.UnescapeDataString(kv[(idx + 1)..]);
                if (k.Equals("code", StringComparison.OrdinalIgnoreCase)) code = v;
                else if (k.Equals("server", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(v)) server = v.TrimEnd('/');
            }

            if (string.IsNullOrWhiteSpace(code))
            {
                MessageBox.Show(this, "Liên kết mở bài thiếu mã xác thực phiên. Vui lòng bấm lại nút 'Mở ngay trong MosPractice' trên Web.", "Liên kết không hợp lệ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _lblBodyText.Text = "Đang xác thực phiên học từ MosPractice Web và tải gói bài...";
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{server.TrimEnd('/')}/api/sessions/exchange-code")
            {
                Content = new StringContent(JsonSerializer.Serialize(new { code }), System.Text.Encoding.UTF8, "application/json")
            };
            using var resp = await http.SendAsync(req);
            var raw = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
            {
                MessageBox.Show(this, $"Mã mở bài đã hết hạn hoặc đã được sử dụng.\nVui lòng bấm lại 'Mở ngay trong MosPractice' trên Web.", "Không thể mở phiên học", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            if (root.TryGetProperty("token", out var tokProp) && root.TryGetProperty("user", out var uProp))
            {
                _auth = new SavedAuthSession
                {
                    ServerUrl = server,
                    Token = tokProp.GetString() ?? "",
                    UserId = uProp.TryGetProperty("id", out var idp) ? idp.GetString() ?? "" : "",
                    DisplayName = uProp.TryGetProperty("displayName", out var dnp) ? dnp.GetString() ?? "Học viên" : "Học viên",
                    Role = uProp.TryGetProperty("role", out var rp) ? rp.GetString() ?? "student" : "student",
                    StudentCode = uProp.TryGetProperty("studentCode", out var scp) ? scp.GetString() ?? "" : "",
                };
                SecureAuthStore.Save(_auth);
                _btnAccount.Text = GetAccountButtonLabel();
            }

            var sess = root.GetProperty("session");
            var attemptId = sess.TryGetProperty("id", out var aid) ? aid.GetString() ?? sessionId : sessionId;
            var mode = sess.TryGetProperty("mode", out var mp) ? mp.GetString() ?? "training" : "training";
            int elapsed = sess.TryGetProperty("elapsedSeconds", out var ep) && ep.TryGetInt32(out var eVal) ? eVal : 0;

            var pkgDest = Path.Combine(_workRoot, $"session_{attemptId}.mospractice");
            await SecureAuthStore.DownloadAuthedPackageAsync(_auth, $"/api/sessions/{Uri.EscapeDataString(attemptId)}/package.mospractice", pkgDest);
            var pkg = MosPackageLoader.Load(pkgDest, mode);
            LoadExamPackage(pkg with { AttemptId = attemptId, ServerUrl = server }, elapsed);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Không thể mở phiên học từ liên kết: " + ex.Message, "Lỗi mở phiên học", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void PromptOpenExam()
    {
        using var ofd = new OpenFileDialog
        {
            Filter = "Gói đề MosPractice (*.mospractice;*.expractice;*.json)|*.mospractice;*.expractice;*.json|Tất cả (*.*)|*.*",
            Title = "Chọn gói đề thi MosPractice"
        };
        if (ofd.ShowDialog(this) == DialogResult.OK) LoadExam(ofd.FileName);
    }

    private void OpenProjectFolder()
    {
        try
        {
            var dir = Directory.Exists(_workRoot) ? _workRoot : _examBaseDir;
            if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = dir, UseShellExecute = true });
        }
        catch { }
    }

    public void LoadExam(string examPath)
    {
        try
        {
            var pkg = MosPackageLoader.Load(examPath, _mode);
            _currentExamPath = Path.GetFullPath(examPath);
            LoadExamPackage(pkg);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Không thể mở tệp đề", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    public void LoadExamPackage(LoadedExamPackage pkg, int initialElapsedSec = 0)
    {
        var match = SubjectTheme.CheckHostExamMatch(_lockedHost, pkg.AppKind);
        if (!match.Allowed)
        {
            MessageBox.Show(this, $"{match.Reason}\n\n{match.Hint}", "Không thể mở đề khác môn", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _exam = pkg.Exam;
        _examBaseDir = pkg.BaseDir;
        _appKind = pkg.AppKind;
        _activeAttemptId = pkg.AttemptId;
        _mode = pkg.Mode == "testing" ? "testing" : "training";
        _lblMode.Text = _mode == "testing" ? "Testing" : "Training";
        bool isTraining = _mode == "training";
        _btnCheck.Visible = isTraining;
        _btnHint.Visible = isTraining;
        _btnSolution.Visible = isTraining;

        _remainingSec = Math.Max(60, _exam.DurationMinutes * 60 - Math.Max(0, initialElapsedSec));
        _elapsedSec = Math.Max(0, initialElapsedSec);
        _projIdx = 0;
        _activeTab = 1;
        _hintOpen = false;
        _officeLostNotified = false;
        _flaggedTasks.Clear();
        _doneTasks.Clear();
        _lastResults.Clear();
        _projectWorkFiles.Clear();
        _submittedProjectSnapshots.Clear();

        ApplyTheme();
        BuildTabs();
        RefreshContent();
        _clock.Start();
        OpenProjectInOffice(0, resetStarter: true);
    }

    private void ApplyTheme()
    {
        var t = SubjectTheme.GetTokens(_appKind, _isDark);
        var subj = SubjectTheme.GetSubject(_appKind);

        BackColor = t.Bg;
        _resizeGrip.BackColor = t.Border;
        _titleBar.BackColor = t.HeaderBg;
        _tabBar.BackColor = t.SurfaceAlt;
        _contentPanel.BackColor = t.Surface;
        _actionBar.BackColor = t.SurfaceAlt;
        _hintPanel.BackColor = t.Bg;

        _lblSubject.Text = $"{subj.Name.Replace("Microsoft ", "").ToUpperInvariant()} · {subj.ExamCode}";
        _lblObjective.ForeColor = t.Muted;
        _lblBodyText.ForeColor = t.Text;
        _lblHintText.ForeColor = t.Text;

        foreach (var b in new[] { _btnPrev, _btnNext, _btnFlag, _btnDone, _btnHint, _btnSolution })
        {
            b.BackColor = t.Surface;
            b.ForeColor = t.Text;
            b.FlatAppearance.BorderColor = t.Border;
        }
        _btnCheck.BackColor = t.Accent;
        _btnCheck.ForeColor = Color.White;
        _btnCheck.FlatAppearance.BorderColor = t.Accent;
        BuildTabs();
    }

    private void BuildTabs()
    {
        _tabFlow.Controls.Clear();
        if (_exam == null || _exam.Projects.Count == 0) return;
        var proj = _exam.Projects[_projIdx];
        var t = SubjectTheme.GetTokens(_appKind, _isDark);

        AddTabButton(0, "Tổng quan", t);
        for (int i = 0; i < proj.Tasks.Count; i++)
        {
            var key = $"{proj.Id}:{proj.Tasks[i].Id}";
            var prefix = "";
            if (_doneTasks.Contains(key)) prefix += "✓ ";
            if (_flaggedTasks.Contains(key)) prefix += "⚑ ";
            AddTabButton(i + 1, $"{prefix}Câu {i + 1}", t);
        }
    }

    private void AddTabButton(int tabIndex, string text, SurfaceTokens t)
    {
        bool active = tabIndex == _activeTab;
        var b = new Button
        {
            Text = text, AutoSize = true, Height = S(24), FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 8.5f, active ? FontStyle.Bold : FontStyle.Regular),
            BackColor = active ? t.Surface : Color.Transparent,
            ForeColor = active ? t.Accent : t.Muted,
            Padding = new Padding(6, 0, 6, 0), Margin = new Padding(2, 0, 2, 0)
        };
        b.FlatAppearance.BorderSize = active ? 1 : 0;
        b.FlatAppearance.BorderColor = active ? t.Accent : t.Border;
        b.Click += (_, _) => { _activeTab = tabIndex; _hintOpen = false; BuildTabs(); RefreshContent(); };
        _tabFlow.Controls.Add(b);
    }

    private void RefreshContent()
    {
        if (_exam == null || _exam.Projects.Count == 0) return;
        var proj = _exam.Projects[_projIdx];
        _lblProject.Text = $"Dự án {_projIdx + 1}/{_exam.Projects.Count}";
        _lblBodyText.Font = new Font("Segoe UI", _contentFontPt);

        if (_activeTab == 0)
        {
            _lblObjective.Text = $"Tổng quan · {proj.Tasks.Count} câu";
            _lblBodyText.Text = $"{proj.Title}\n{(string.IsNullOrWhiteSpace(proj.Overview) ? "Hoàn thành các yêu cầu trong từng câu của dự án này." : proj.Overview)}";
            _hintPanel.Visible = false;
            _btnFlag.Enabled = false;
            _btnDone.Enabled = false;
            _btnCheck.Enabled = false;
        }
        else
        {
            int idx = Math.Clamp(_activeTab - 1, 0, proj.Tasks.Count - 1);
            var task = proj.Tasks[idx];
            var key = $"{proj.Id}:{task.Id}";
            _lblObjective.Text = string.IsNullOrWhiteSpace(task.Objective) ? "" : task.Objective;
            _lblBodyText.Text = $"Câu {idx + 1}: {task.Text}";

            _btnFlag.Enabled = true;
            _btnDone.Enabled = true;
            _btnCheck.Enabled = _mode == "training";
            _btnFlag.Text = _flaggedTasks.Contains(key) ? "⚑ Bỏ đánh dấu" : "⚑ Đánh dấu xem lại";
            _btnDone.Text = _doneTasks.Contains(key) ? "✓ Bỏ hoàn thành" : "✓ Đánh dấu hoàn thành";

            if (_mode == "training" && _hintOpen)
            {
                _lblHintText.Text = task.Hints is { Count: > 0 } ? "Gợi ý: " + string.Join(" · ", task.Hints) : "Câu này chưa có gợi ý.";
                _hintPanel.Visible = true;
            }
            else
            {
                _hintPanel.Visible = false;
            }

            if (_lastResults.TryGetValue(key, out var lr))
            {
                var t = SubjectTheme.GetTokens(_appKind, _isDark);
                _lblInlineFeedback.Text = lr.FullyCorrect ? $"✓ Đạt ({lr.Earned:0.##}/{lr.Max:0.##})" : $"✗ Chưa đạt ({lr.Earned:0.##}/{lr.Max:0.##})";
                _lblInlineFeedback.ForeColor = lr.FullyCorrect ? t.StatusOk : t.StatusErr;
            }
            else _lblInlineFeedback.Text = "";
        }

        _btnPrev.Enabled = _activeTab > 0;
        _btnNext.Enabled = _activeTab < proj.Tasks.Count;
    }

    private void MoveTask(int delta)
    {
        if (_exam == null) return;
        int maxTab = _exam.Projects[_projIdx].Tasks.Count;
        _activeTab = Math.Clamp(_activeTab + delta, 0, maxTab);
        _hintOpen = false;
        BuildTabs();
        RefreshContent();
    }

    private void ToggleFlag()
    {
        if (_exam == null || _activeTab == 0) return;
        var proj = _exam.Projects[_projIdx];
        var key = $"{proj.Id}:{proj.Tasks[_activeTab - 1].Id}";
        if (!_flaggedTasks.Add(key)) _flaggedTasks.Remove(key);
        BuildTabs();
        RefreshContent();
    }

    private void ToggleDone()
    {
        if (_exam == null || _activeTab == 0) return;
        var proj = _exam.Projects[_projIdx];
        var key = $"{proj.Id}:{proj.Tasks[_activeTab - 1].Id}";
        if (!_doneTasks.Add(key)) _doneTasks.Remove(key);
        BuildTabs();
        RefreshContent();
    }

    private void ShowSolutionDialog()
    {
        if (_exam == null || _activeTab == 0) return;
        var task = _exam.Projects[_projIdx].Tasks[_activeTab - 1];
        MessageBox.Show(this, string.IsNullOrWhiteSpace(task.Solution) ? "Chưa có hướng dẫn chi tiết." : task.Solution, "Cách làm (Training Mode)", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void OpenProjectInOffice(int index, bool resetStarter)
    {
        if (_exam == null || index < 0 || index >= _exam.Projects.Count) return;
        var proj = _exam.Projects[index];
        var ext = _appKind == "word" ? ".docx" : _appKind == "powerpoint" ? ".pptx" : ".xlsx";
        var dest = Path.Combine(_workRoot, $"{proj.Id}{ext}");
        if (resetStarter || !File.Exists(dest))
        {
            if (proj.Workbook != null && _appKind == "excel") WorkbookBuilder.Build(proj.Workbook, dest, proj.Files);
            else if (!string.IsNullOrWhiteSpace(proj.Template)) File.Copy(Path.Combine(_examBaseDir, proj.Template), dest, true);
        }
        _projectWorkFiles[proj.Id] = dest;
        try
        {
            if (OfficeComHost.IsOfficeInstalled(_appKind))
            {
                _officeLostNotified = false;
                var (_, _, cleanWa, _, _) = AppBarHelper.ComputeTargetBottomRect(Handle, _expandedHeight, _collapsed);
                _office.OpenDocumentBottomDocked(_appKind, dest, _simViewport, Height, cleanWa.ToRectangle());
            }
        }
        catch { }
    }

    private void ResetCurrentProject()
    {
        if (_exam == null) return;
        if (MessageBox.Show(this, "Khôi phục file của project hiện tại về trạng thái ban đầu?", "Làm lại project", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        OpenProjectInOffice(_projIdx, resetStarter: true);
    }

    private void SubmitProject()
    {
        if (_exam == null) return;
        var proj = _exam.Projects[_projIdx];
        int done = proj.Tasks.Count(t => _doneTasks.Contains($"{proj.Id}:{t.Id}"));
        int flagged = proj.Tasks.Count(t => _flaggedTasks.Contains($"{proj.Id}:{t.Id}"));
        int untouched = proj.Tasks.Count - done;
        string msg = $"Dự án {_projIdx + 1}/{_exam.Projects.Count} ({proj.Title}):\n• Đã đánh dấu hoàn thành: {done}/{proj.Tasks.Count}\n• Chưa hoàn thành: {untouched}\n• Đánh dấu xem lại: {flagged}\n\nXác nhận nộp project này?";
        if (MessageBox.Show(this, msg, "Nộp project", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

        // Snapshot current project file before moving on
        try
        {
            var ext = Path.GetExtension(_projectWorkFiles[proj.Id]);
            var finalSnap = Path.Combine(_workRoot, $"submitted_{proj.Id}{ext}");
            if (_office.IsOpen) _office.SaveSnapshot(finalSnap);
            else if (File.Exists(_projectWorkFiles[proj.Id])) File.Copy(_projectWorkFiles[proj.Id], finalSnap, true);
            _submittedProjectSnapshots[proj.Id] = finalSnap;
        }
        catch { }
        SaveSessionProgress();

        if (_projIdx + 1 < _exam.Projects.Count)
        {
            _projIdx++;
            _activeTab = 1;
            _hintOpen = false;
            BuildTabs();
            OpenProjectInOffice(_projIdx, resetStarter: true);
            RefreshContent();
        }
        else
        {
            _clock.Stop();
            ShowFinalReport1000();
        }
    }

    private async void ShowFinalReport1000()
    {
        if (_exam == null) return;
        double earned = 0, max = 0;
        var missed = new List<string>();
        var objStats = new Dictionary<string, (double e, double m)>();
        var taskPayload = new List<object>();

        foreach (var proj in _exam.Projects)
        {
            var file = _submittedProjectSnapshots.TryGetValue(proj.Id, out var s) && File.Exists(s)
                ? s : (_projectWorkFiles.TryGetValue(proj.Id, out var w) ? w : "");
            foreach (var task in proj.Tasks)
            {
                TaskResult tr;
                if (!string.IsNullOrEmpty(file) && File.Exists(file))
                {
                    try { tr = Grader.GradeTaskAuto(_appKind, file, task); }
                    catch { tr = new TaskResult { Task = task }; }
                }
                else
                {
                    tr = new TaskResult { Task = task };
                }
                earned += tr.Earned;
                max += tr.Max;
                var obj = string.IsNullOrWhiteSpace(task.Objective) ? "Khác" : task.Objective;
                var cur = objStats.TryGetValue(obj, out var v) ? v : (0.0, 0.0);
                objStats[obj] = (cur.Item1 + tr.Earned, cur.Item2 + tr.Max);
                if (!tr.FullyCorrect) missed.Add($"• [{proj.Id}] {task.Id}: {task.Text}");
                taskPayload.Add(new
                {
                    taskId = task.Id,
                    projectId = proj.Id,
                    objectiveId = task.Objective ?? "",
                    earned = tr.Earned,
                    maxPoints = tr.Max,
                    passed = tr.FullyCorrect
                });
            }
        }

        int score1000 = max > 0 ? (int)Math.Round(earned / max * 1000.0) : 0;
        int passMark = _exam.PassingScore > 0 ? _exam.PassingScore : 700;
        bool passed = score1000 >= passMark;

        string syncNote = "";
        if (!string.IsNullOrWhiteSpace(_activeAttemptId) && _auth.IsSignedIn)
        {
            try
            {
                bool ok = await SecureAuthStore.SyncResultAsync(_auth, _activeAttemptId, new
                {
                    score1000,
                    earnedPoints = earned,
                    maxPoints = max,
                    elapsedSeconds = _elapsedSec,
                    tasks = taskPayload
                });
                syncNote = ok
                    ? "\n✓ Đã đồng bộ kết quả về tài khoản Web (Completed Tests, Radar & Streak)."
                    : "\n⚠ Chưa đồng bộ được kết quả về Web (mất kết nối hoặc phiên hết hạn).";
            }
            catch
            {
                syncNote = "\n⚠ Chưa đồng bộ được kết quả về Web (lỗi kết nối).";
            }
        }

        var report = new System.Text.StringBuilder();
        report.AppendLine($"KẾT QUẢ BÀI THI: {_exam.Title}");
        report.AppendLine($"Điểm thang 1000: {score1000} / 1000  (Mức đạt: {passMark})  =>  {(passed ? "ĐẠT" : "CHƯA ĐẠT")}");
        report.AppendLine($"Thời gian làm bài: {_elapsedSec / 60:00}:{_elapsedSec % 60:00}");
        if (!string.IsNullOrEmpty(syncNote)) report.AppendLine(syncNote);
        report.AppendLine();
        report.AppendLine("Theo mục tiêu MOS:");
        foreach (var kv in objStats.Take(10))
        {
            int pct = kv.Value.m > 0 ? (int)Math.Round(kv.Value.e / kv.Value.m * 100) : 0;
            report.AppendLine($"  • {kv.Key}: {pct}% ({kv.Value.e:0.##}/{kv.Value.m:0.##})");
        }
        if (missed.Count > 0)
        {
            report.AppendLine();
            report.AppendLine($"Câu cần ôn lại ({missed.Count}):");
            foreach (var m in missed.Take(8)) report.AppendLine(m);
            if (missed.Count > 8) report.AppendLine($"  ... và {missed.Count - 8} câu khác.");
        }

        MessageBox.Show(this, report.ToString(), "Báo cáo kết quả MosPractice", MessageBoxButtons.OK, passed ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }

    private void GradeCurrentTask()
    {
        if (_exam == null || _activeTab == 0) return;
        var proj = _exam.Projects[_projIdx];
        var task = proj.Tasks[_activeTab - 1];
        try
        {
            var snap = Path.Combine(_workRoot, $"snap_{proj.Id}_{DateTime.UtcNow.Ticks}{Path.GetExtension(_projectWorkFiles[proj.Id])}");
            if (_office.IsOpen) _office.SaveSnapshot(snap);
            else File.Copy(_projectWorkFiles[proj.Id], snap, true);
            var res = Grader.GradeTaskAuto(_appKind, snap, task);
            _lastResults[$"{proj.Id}:{task.Id}"] = res;
            if (res.FullyCorrect) _doneTasks.Add($"{proj.Id}:{task.Id}");
            try { File.Delete(snap); } catch { }
            BuildTabs();
            RefreshContent();
        }
        catch (Exception ex)
        {
            _lblInlineFeedback.Text = "Lỗi chấm: " + ex.Message;
        }
    }

    private void OnClockTick()
    {
        _elapsedSec++;
        if (_mode == "testing")
        {
            if (_remainingSec > 0) _remainingSec--;
            _lblClock.Text = $"{_remainingSec / 60:00}:{_remainingSec % 60:00}";
            if (_remainingSec == 0)
            {
                _clock.Stop();
                ShowFinalReport1000();
            }
        }
        else
        {
            _lblClock.Text = $"{_elapsedSec / 60:00}:{_elapsedSec % 60:00}";
        }

        if (_elapsedSec % 15 == 0) SaveSessionProgress();
        if (_elapsedSec % 4 == 0 && _exam != null && !_officeLostNotified && _office.IsOpen && !_office.IsAppResponsive())
        {
            _officeLostNotified = true;
            _lblInlineFeedback.Text = "⚠ Office đã đóng/không phản hồi — bấm Làm lại project để mở lại";
            _lblInlineFeedback.ForeColor = SubjectTheme.GetTokens(_appKind, _isDark).StatusWarn;
        }
    }
}
