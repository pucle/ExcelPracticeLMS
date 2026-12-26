using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using ExamEngine;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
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
    private readonly Timer _webSyncTimer = new() { Interval = 350 };
    private readonly HashSet<string> _skippedTasks = new();
    private WebView2? _dockWeb;
    private bool _dockWebReady;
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
    private readonly string? _postUpdateVerifyVersion;
    private bool _updatePromptShownThisSession;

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

    public bool ReturnToHomeRequested { get; private set; }
    private readonly SnapshotHashCache _hashCache = new();
    private bool _autoGradeEnabled;
    private ToolStripMenuItem? _miAutoGrade;
    private Button _btnHome = null!;
    private Button _btnSwitchX = null!;
    private Button _btnSwitchW = null!;
    private Button _btnSwitchP = null!;
    private Button _btnMyItems = null!;
    private Button _btnChangeExam = null!;
    private Button _btnThemeToggle = null!;
    private Button _btnResetScreenBar = null!;
    private Button _btnSettings = null!;
    private Button _btnHelp = null!;
    private ContextMenuStrip _settingsMenu = null!;
    private Button _btnOpenProjectFolderInline = null!;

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
    private RichTextBox _lblBodyText = null!;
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
        bool forceAppBar = false,
        string? postUpdateVerifyVersion = null)
    {
        _mode = initialMode is "testing" or "assignment" ? initialMode : "training";
        _lockedHost = string.IsNullOrWhiteSpace(lockedHost) ? null : SubjectTheme.NormalizeApp(lockedHost);
        _appKind = _lockedHost ?? SubjectTheme.DetectRunningOfficeHost() ?? "excel";
        _isDark = forceDark ?? SubjectTheme.DetectOfficeDarkTheme();
        _dockMethod = NormalizeDockMode(dockMethod);
        _forceAppBar = forceAppBar;
        _simViewport = simViewport;
        _dpiScale = Math.Clamp(simDpiPercent / 100f, 1.0f, 2.0f);
        _launchUri = launchUri;
        _simulateUpdateVersion = simulateUpdateVersion;
        _postUpdateVerifyVersion = postUpdateVerifyVersion;
        _auth = SecureAuthStore.Load();
        _expandedHeight = Math.Clamp((int)Math.Round(190 * _dpiScale), 170, 290);
        _contentFontPt = 10.5f * (_dpiScale > 1.2f ? 1.15f : 1.0f);

        _workRoot = Path.Combine(Path.GetTempPath(), "MosPracticeDesktop", Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_workRoot);
        var appDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MosPractice");
        Directory.CreateDirectory(appDataDir);
        _prefsPath = Path.Combine(appDataDir, "desktop-prefs.json");
        _sessionPath = Path.Combine(appDataDir, "saved-session.json");
        LoadSavedHeightPreference();

        Text = $"{AppBrand.Name} v{UpdateService.CurrentVersion} — Bảng thi MOS";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = true;
        TopMost = true;
        KeyPreview = true;
        Font = new Font("Segoe UI", 9f * (_dpiScale > 1.2f ? 1.1f : 1f));
        StartPosition = FormStartPosition.Manual;

        BuildLayout();
        InitTrayAndEmergencyControls();
        ApplyTheme();
        _webSyncTimer.Tick += (_, _) => PushDockStateToWebView();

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
            _ = InitDockWebViewAsync();
            VerifyPostUpdateIfRequested();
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
            _webSyncTimer.Stop();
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

    private async Task InitDockWebViewAsync()
    {
        try
        {
            var htmlPath = Path.Combine(AppContext.BaseDirectory, "ui", "exam-bar.html");
            if (!File.Exists(htmlPath))
            {
                var probe = AppContext.BaseDirectory;
                for (int i = 0; i < 6; i++)
                {
                    var p = Directory.GetParent(probe);
                    if (p == null) break;
                    probe = p.FullName;
                    var cand = Path.Combine(probe, "Desktop", "MosPractice.Desktop", "ui", "exam-bar.html");
                    if (File.Exists(cand)) { htmlPath = cand; break; }
                }
            }
            if (!File.Exists(htmlPath)) return;

            var web = new WebView2 { Dock = DockStyle.Fill };
            Controls.Add(web);
            web.BringToFront();
            _dockWeb = web;

            var userDataDir = Path.Combine(AppBrand.DataDir, "WebView2CacheDock");
            Directory.CreateDirectory(userDataDir);
            var env = await CoreWebView2Environment.CreateAsync(null, userDataDir);
            await web.EnsureCoreWebView2Async(env);
            web.CoreWebView2.Settings.AreDevToolsEnabled = false;
            web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            web.CoreWebView2.WebMessageReceived += OnDockWebMessage;
            web.CoreWebView2.Navigate(new Uri(htmlPath).AbsoluteUri);
        }
        catch
        {
            try { if (_dockWeb != null) { Controls.Remove(_dockWeb); _dockWeb.Dispose(); _dockWeb = null; } } catch { }
        }
    }

    private void OnDockWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var doc = JsonDocument.Parse(e.TryGetWebMessageAsString());
            var r = doc.RootElement;
            var act = r.TryGetProperty("action", out var a) ? (a.GetString() ?? "") : "";
            switch (act)
            {
                case "ready":
                    _dockWebReady = true;
                    _webSyncTimer.Start();
                    PushDockStateToWebView();
                    break;
                case "home":
                    ReturnToHomeRequested = true;
                    Close();
                    break;
                case "reset":
                    ResetCurrentProject();
                    PushDockStateToWebView();
                    break;
                case "submit":
                    SubmitProject();
                    PushDockStateToWebView();
                    break;
                case "pickTab":
                    if (r.TryGetProperty("index", out var idxEl))
                    {
                        _activeTab = idxEl.GetInt32();
                        _hintOpen = false;
                        BuildTabs();
                        RefreshContent();
                        PushDockStateToWebView();
                    }
                    break;
                case "prev":
                    MoveTask(-1);
                    PushDockStateToWebView();
                    break;
                case "next":
                    MoveTask(1);
                    PushDockStateToWebView();
                    break;
                case "flag":
                    ToggleFlag();
                    PushDockStateToWebView();
                    break;
                case "done":
                    ToggleDone();
                    PushDockStateToWebView();
                    break;
                case "skip":
                    if (_exam != null && _activeTab > 0)
                    {
                        var proj = _exam.Projects[_projIdx];
                        var key = $"{proj.Id}:{proj.Tasks[_activeTab - 1].Id}";
                        if (!_skippedTasks.Add(key)) _skippedTasks.Remove(key);
                        MoveTask(1);
                        PushDockStateToWebView();
                    }
                    break;
                case "check":
                    GradeCurrentTask();
                    PushDockStateToWebView();
                    break;
                case "solution":
                    ShowSolutionDialog();
                    break;
                case "changeExam":
                    PromptOpenExam();
                    PushDockStateToWebView();
                    break;
                case "myItems":
                    OpenLoginOrMyItems();
                    PushDockStateToWebView();
                    break;
                case "toggleTheme":
                    _isDark = !_isDark;
                    ApplyTheme();
                    PushDockStateToWebView();
                    break;
                case "settings":
                    OpenAboutDiagnostics();
                    break;
                case "help":
                    using (var g = new PerAppGuideDialog(_appKind)) g.ShowDialog(this);
                    break;
            }
        }
        catch { }
    }

    private void PushDockStateToWebView()
    {
        if (!_dockWebReady || _dockWeb?.CoreWebView2 == null || IsDisposed) return;
        try
        {
            var subj = SubjectTheme.GetSubject(_appKind);
            int projCount = _exam?.Projects.Count ?? 0;
            var projLabel = _exam != null
                ? $"{subj.Name.Replace("Microsoft ", "")} {subj.ExamCode} · Dự án {_projIdx + 1}/{projCount}"
                : $"{subj.Name.Replace("Microsoft ", "")} {subj.ExamCode}";

            var tabs = new List<object>
            {
                new { index = 0, label = "Tổng quan", active = _activeTab == 0 }
            };
            bool isFlagged = false, isDone = false, isSkipped = false;
            string qText = "Chưa mở đề thi. Bấm menu '⋯' -> 'Đổi đề...' để bắt đầu.";
            string objText = "";
            string hintText = "";
            string overviewHtml = "";

            if (_exam != null && _projIdx >= 0 && _projIdx < _exam.Projects.Count)
            {
                var proj = _exam.Projects[_projIdx];
                for (int i = 0; i < proj.Tasks.Count; i++)
                {
                    var key = $"{proj.Id}:{proj.Tasks[i].Id}";
                    var mark = _doneTasks.Contains(key) ? " ✓" : _flaggedTasks.Contains(key) ? " ⚑" : _skippedTasks.Contains(key) ? " ○" : "";
                    tabs.Add(new { index = i + 1, label = $"Câu {i + 1}{mark}", active = _activeTab == i + 1 });
                }

                if (_activeTab == 0)
                {
                    overviewHtml = $"<strong>{System.Net.WebUtility.HtmlEncode(_exam.Title)}</strong><br/>"
                        + $"Dự án hiện tại: <strong>{System.Net.WebUtility.HtmlEncode(proj.Title)}</strong> ({proj.Tasks.Count} câu). "
                        + "Chọn tab <strong>Câu 1..N</strong> để xem yêu cầu.";
                }
                else if (_activeTab - 1 < proj.Tasks.Count)
                {
                    var task = proj.Tasks[_activeTab - 1];
                    var key = $"{proj.Id}:{task.Id}";
                    isFlagged = _flaggedTasks.Contains(key);
                    isDone = _doneTasks.Contains(key);
                    isSkipped = _skippedTasks.Contains(key);
                    qText = task.Text;
                    objText = task.Objective ?? "";
                    hintText = task.Hints?.Count > 0 ? string.Join(" ", task.Hints) : (task.Solution ?? "");
                }
            }

            var modeLabel = _mode == "testing" ? "Testing" : _mode == "assignment" ? "Bài tập" : "Training";
            var payload = new
            {
                app = _appKind,
                dark = _isDark,
                projectLabel = projLabel,
                mode = _mode,
                modeLabel,
                clockText = _lblClock.Text,
                objective = objText,
                feedbackText = _lblInlineFeedback.Text,
                isOverview = _activeTab == 0,
                overviewHtml,
                questionText = qText,
                hintText,
                hintOpen = _hintOpen,
                isFlagged,
                isDone,
                isSkipped,
                tabs
            };
            var json = JsonSerializer.Serialize(payload);
            _dockWeb.CoreWebView2.ExecuteScriptAsync($"window.certilabExamBar && window.certilabExamBar({json});");
        }
        catch { }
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
                if (AppBrand.IsDeepLink(a))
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

        // 2. Slim Title Bar (34px, subject color ONLY here — Vấn đề 4: un-hidden visible controls)
        _titleBar = new Panel { Dock = DockStyle.Top, Height = S(34), Padding = new Padding(6, 0, 6, 0) };

        var titleLeft = new FlowLayoutPanel
        {
            Dock = DockStyle.Left, AutoSize = true, WrapContents = false,
            BackColor = Color.Transparent, Padding = new Padding(0, S(4), 0, 0)
        };
        _btnHome = MakeHeaderBtn("🏠", S(28), (_, _) => { ReturnToHomeRequested = true; Close(); });
        _tip.SetToolTip(_btnHome, "Về màn hình chính CertiLab (chọn đề, chế độ, chấm hàng loạt)");
        _btnSwitchX = MakeSubjectSwitchBtn("X", "excel", Color.FromArgb(0x10, 0x7C, 0x41));
        _btnSwitchW = MakeSubjectSwitchBtn("W", "word", Color.FromArgb(0x18, 0x5A, 0xBD));
        _btnSwitchP = MakeSubjectSwitchBtn("P", "powerpoint", Color.FromArgb(0xC4, 0x3E, 0x1C));

        _lblSubject = new Label { Text = "EXCEL · MO-210", AutoSize = true, ForeColor = Color.White, Font = new Font("Segoe UI", 8.8f, FontStyle.Bold), Margin = new Padding(4, 4, 8, 0) };
        _lblProject = new Label { Text = "Dự án 1/7", AutoSize = true, ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 8.8f), Margin = new Padding(0, 4, 8, 0) };
        _lblMode = new Label { Text = _mode == "testing" ? "Testing" : _mode == "assignment" ? "Bài tập" : "Training", AutoSize = true, ForeColor = Color.FromArgb(230, 245, 235), Font = new Font("Segoe UI", 8.2f), Margin = new Padding(0, 4, 8, 0) };
        _lblClock = new Label { Text = _mode == "testing" ? "50:00" : "00:00", AutoSize = true, ForeColor = Color.White, Font = new Font("Consolas", 9.2f, FontStyle.Bold), Margin = new Padding(0, 3, 8, 0) };
        _tip.SetToolTip(_lblClock, _mode == "testing" ? "Thời gian còn lại (Testing Mode)" : "Thời gian đã dùng (Training không giới hạn)");

        _btnFontDec = MakeHeaderBtn("A-", S(26), (_, _) => AdjustFont(-1f));
        _btnFontReset = MakeHeaderBtn("A", S(22), (_, _) => { _contentFontPt = 10.5f; RefreshContent(); });
        _btnFontInc = MakeHeaderBtn("A+", S(28), (_, _) => AdjustFont(1f));
        _tip.SetToolTip(_btnFontDec, "Thu nhỏ chữ");
        _tip.SetToolTip(_btnFontInc, "Phóng to chữ");

        titleLeft.Controls.AddRange(new Control[] { _btnHome, _btnSwitchX, _btnSwitchW, _btnSwitchP, _lblSubject, _lblProject, _lblMode, _lblClock, _btnFontDec, _btnFontReset, _btnFontInc });

        var titleRight = new FlowLayoutPanel
        {
            Dock = DockStyle.Right, AutoSize = true, WrapContents = false,
            BackColor = Color.Transparent, Padding = new Padding(0, S(4), 0, 0)
        };
        _btnMyItems = MakeHeaderBtn("Bài của tôi", S(80), (_, _) => OpenLoginOrMyItems());
        _tip.SetToolTip(_btnMyItems, "Mở danh sách Study Guide, Saved Tests, Bài tập lớp");
        _btnChangeExam = MakeHeaderBtn("Đổi đề", S(50), (_, _) => PromptOpenExam());
        _tip.SetToolTip(_btnChangeExam, "Mở tệp đề thi khác (.mospractice / .json / .expractice)");
        _btnUpdate = MakeHeaderBtn($"v{UpdateService.CurrentVersion}", S(54), (_, _) => OnUpdateButtonClick());
        _tip.SetToolTip(_btnUpdate, $"Phiên bản hiện tại v{UpdateService.CurrentVersion} — bấm để kiểm tra và cập nhật tự động");
        _btnThemeToggle = MakeHeaderBtn(_isDark ? "☀" : "🌙", S(24), (_, _) => { _isDark = !_isDark; _btnThemeToggle.Text = _isDark ? "☀" : "🌙"; ApplyTheme(); });
        _tip.SetToolTip(_btnThemeToggle, "Chuyển giao diện Sáng / Tối");
        _btnResetScreenBar = MakeHeaderBtn("Khôi phục", S(64), (_, _) => ResetScreenAndSwitchToFloat());
        _btnResetScreenBar.Visible = _dockMethod == "appbar";
        _tip.SetToolTip(_btnResetScreenBar, "Gỡ dính đáy và khôi phục màn hình ngay (Ctrl+Alt+Shift+M)");

        _settingsMenu = new ContextMenuStrip();
        var dockSub = new ToolStripMenuItem("Chế độ hiển thị bảng thi");
        _miModeFloat = new ToolStripMenuItem("Thanh nổi ở đáy (An toàn · Mặc định)", null, (_, _) => SetDockMode("float"));
        _miModeAppBar = new ToolStripMenuItem("Dính đáy màn hình (AppBar)", null, (_, _) => SetDockMode("appbar"));
        _miModeOff = new ToolStripMenuItem("Ẩn xuống khay hệ thống (Tắt thanh)", null, (_, _) => SetDockMode("off"));
        dockSub.DropDownItems.AddRange(new ToolStripItem[] { _miModeFloat, _miModeAppBar, _miModeOff });
        _settingsMenu.Items.Add(dockSub);
        _miAutoGrade = new ToolStripMenuItem("Tự động chấm nền (chỉ Training, mặc định tắt)", null, (_, _) =>
        {
            _autoGradeEnabled = !_autoGradeEnabled;
            if (_miAutoGrade != null) _miAutoGrade.Checked = _autoGradeEnabled;
        });
        _settingsMenu.Items.Add(_miAutoGrade);
        _settingsMenu.Items.Add("Khôi phục màn hình ngay (Ctrl+Alt+Shift+M)", null, (_, _) => ResetScreenAndSwitchToFloat());

        _btnSettings = MakeHeaderBtn("⚙", S(24), (_, _) => _settingsMenu.Show(_btnSettings, new Point(0, _btnSettings.Height)));
        _tip.SetToolTip(_btnSettings, "Cài đặt hiển thị bảng thi & chấm tự động");

        _btnHelp = MakeHeaderBtn("?", S(24), (_, _) => { using var g = new PerAppGuideDialog(_appKind); g.ShowDialog(this); });
        _tip.SetToolTip(_btnHelp, "Hướng dẫn sử dụng Excel / Word / PowerPoint & xử lý sự cố");

        _btnAccount = MakeHeaderBtn(GetAccountButtonLabel(), S(72), (_, _) => OpenLoginOrMyItems());
        _tip.SetToolTip(_btnAccount, "Tài khoản CertiLab & Bài của tôi");
        _btnResetProject = MakeHeaderBtn("Làm lại", S(52), (_, _) => ResetCurrentProject());
        _tip.SetToolTip(_btnResetProject, "Khôi phục file của project hiện tại về trạng thái ban đầu");
        _btnSubmitProject = MakeHeaderBtn("Nộp bài", S(62), (_, _) => SubmitProject());
        _btnSubmitProject.Font = new Font("Segoe UI", 8.3f, FontStyle.Bold);
        _btnCollapse = MakeHeaderBtn("▾", S(26), (_, _) => ToggleCollapse());
        _tip.SetToolTip(_btnCollapse, "Thu gọn / Mở rộng thanh thi (Alt+M)");
        _btnMenu = MakeHeaderBtn("⋯", S(26), (_, _) => _moreMenu.Show(_btnMenu, new Point(0, _btnMenu.Height)));
        _tip.SetToolTip(_btnMenu, "Tùy chọn nâng cao (Giới thiệu & Chẩn đoán, Thoát)");

        _moreMenu = new ContextMenuStrip();
        _moreMenu.Items.Add("Giới thiệu & Chẩn đoán...", null, (_, _) => OpenAboutDiagnostics());
        _moreMenu.Items.Add("Phím tắt: Alt+←/→ câu · Alt+M thu gọn · Ctrl+Alt+Shift+M khôi phục", null, null).Enabled = false;
        _moreMenu.Items.Add(new ToolStripSeparator());
        _moreMenu.Items.Add("Thoát và khôi phục màn hình", null, (_, _) => { ResetScreenAndSwitchToFloat(); Close(); });
        UpdateDockMenuChecks();

        titleRight.Controls.AddRange(new Control[]
        {
            _btnMyItems, _btnChangeExam, _btnUpdate, _btnThemeToggle, _btnResetScreenBar,
            _btnSettings, _btnHelp, _btnAccount, _btnResetProject, _btnSubmitProject, _btnCollapse, _btnMenu
        });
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

        // 4. Bottom Action Bar (38px, compact & zero clipping even at 1366x768 @ 150% DPI)
        _actionBar = new Panel { Dock = DockStyle.Bottom, Height = S(38), Padding = new Padding(8, S(4), 8, S(4)) };

        var actLeft = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, BackColor = Color.Transparent };
        _btnPrev = MakeActionBtn("← Trước", S(76), (_, _) => MoveTask(-1));
        _tip.SetToolTip(_btnPrev, "Câu trước (Alt+Left)");
        actLeft.Controls.Add(_btnPrev);

        var actRight = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, BackColor = Color.Transparent };
        _btnNext = MakeActionBtn("Sau →", S(76), (_, _) => MoveTask(1));
        _tip.SetToolTip(_btnNext, "Câu sau (Alt+Right)");
        actRight.Controls.Add(_btnNext);

        var actCenter = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, BackColor = Color.Transparent, Padding = new Padding(8, 0, 8, 0) };
        _btnFlag = MakeActionBtn("⚑ Xem lại", S(84), (_, _) => ToggleFlag());
        _tip.SetToolTip(_btnFlag, "Đánh dấu xem lại (Alt+F)");
        _btnDone = MakeActionBtn("✓ Xong", S(74), (_, _) => ToggleDone());
        _tip.SetToolTip(_btnDone, "Đánh dấu hoàn thành (Alt+D)");
        _btnCheck = MakeActionBtn("Kiểm tra", S(86), (_, _) => GradeCurrentTask());
        _btnHint = MakeActionBtn("Gợi ý", S(62), (_, _) => { _hintOpen = !_hintOpen; RefreshContent(); });
        _btnSolution = MakeActionBtn("Cách làm", S(76), (_, _) => ShowSolutionDialog());
        _lblInlineFeedback = new Label { AutoSize = true, Font = new Font("Segoe UI Semibold", 8.5f), Margin = new Padding(8, 7, 0, 0), Text = "", UseMnemonic = false };

        bool isTraining = _mode == "training";
        _btnCheck.Visible = isTraining;
        _btnHint.Visible = isTraining;
        _btnSolution.Visible = isTraining;

        // Gom các nút phụ vào menu "Khác" để không bao giờ bị cắt nút ở màn 1366x768 / DPI 150%
        var actMoreMenu = new ContextMenuStrip();
        actMoreMenu.Items.Add("⚑ Đánh dấu xem lại (Alt+F)", null, (_, _) => ToggleFlag());
        actMoreMenu.Items.Add("✓ Đánh dấu hoàn thành (Alt+D)", null, (_, _) => ToggleDone());
        if (isTraining)
            actMoreMenu.Items.Add("Xem cách làm chi tiết", null, (_, _) => ShowSolutionDialog());
        var btnActMore = MakeActionBtn("⋯", S(34), (_, _) => { });
        btnActMore.Click += (_, _) => actMoreMenu.Show(btnActMore, new Point(0, -actMoreMenu.PreferredSize.Height));
        _tip.SetToolTip(btnActMore, "Thao tác khác: Đánh dấu xem lại, Đánh dấu hoàn thành, Xem cách làm");
        _btnFlag.Visible = false;
        _btnDone.Visible = false;
        _btnSolution.Visible = false;

        actCenter.Controls.AddRange(new Control[] { _btnCheck, _btnHint, btnActMore, _lblInlineFeedback });
        _actionBar.Controls.Add(actCenter);
        _actionBar.Controls.Add(actRight);
        _actionBar.Controls.Add(actLeft);

        // 5. Content Area (fills remaining height, high contrast, zero wasted space)
        _contentPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 6, 12, 4), AutoScroll = true };
        _lblObjective = new Label
        {
            Dock = DockStyle.Top, Height = S(20), TextAlign = ContentAlignment.MiddleRight,
            Font = new Font("Segoe UI Semibold", 8.5f), Text = "", UseMnemonic = false
        };
        _lblBodyText = new RichTextBox
        {
            Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None,
            ScrollBars = RichTextBoxScrollBars.Vertical, WordWrap = true, DetectUrls = true,
            Font = new Font("Segoe UI", _contentFontPt), Text = "Chưa mở đề thi. Bấm nút Đổi đề để bắt đầu..."
        };
        _hintPanel = new Panel { Dock = DockStyle.Top, AutoSize = true, Visible = false, Padding = new Padding(8, 4, 8, 4), Margin = new Padding(0, 4, 0, 0) };
        _lblHintText = new Label { AutoSize = true, Font = new Font("Segoe UI", 9f), Text = "" };
        _hintPanel.Controls.Add(_lblHintText);

        _btnOpenProjectFolderInline = new Button
        {
            Text = "📂 Mở thư mục file dự án",
            AutoSize = true,
            Height = S(28),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0xEE, 0xF4, 0xFB),
            ForeColor = Color.FromArgb(0x0F, 0x6C, 0xBD),
            Font = new Font("Segoe UI Semibold", 8.8f),
            Margin = new Padding(0, 6, 0, 0),
            Visible = false,
            Dock = DockStyle.Top
        };
        _btnOpenProjectFolderInline.FlatAppearance.BorderColor = Color.FromArgb(0x0F, 0x6C, 0xBD);
        _btnOpenProjectFolderInline.Click += (_, _) => OpenProjectFolder();

        _contentPanel.Controls.Add(_lblBodyText);
        _contentPanel.Controls.Add(_btnOpenProjectFolderInline);
        _contentPanel.Controls.Add(_hintPanel);
        _contentPanel.Controls.Add(_lblObjective);

        Controls.Add(_contentPanel);
        Controls.Add(_actionBar);
        Controls.Add(_tabBar);
        Controls.Add(_titleBar);
        Controls.Add(_resizeGrip);
    }

    private Button MakeSubjectSwitchBtn(string letter, string appKey, Color color)
    {
        bool installed = OfficeComHost.IsOfficeInstalled(appKey);
        var b = new Button
        {
            Text = letter,
            Size = new Size(S(24), S(24)),
            FlatStyle = FlatStyle.Flat,
            BackColor = installed ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(20, 255, 255, 255),
            ForeColor = installed ? Color.White : Color.FromArgb(170, 255, 255, 255),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            Margin = new Padding(1, 0, 1, 0),
            Tag = (appKey, color, installed),
            Cursor = installed ? Cursors.Hand : Cursors.Default
        };
        b.FlatAppearance.BorderSize = 0;
        var subj = SubjectTheme.GetSubject(appKey);
        _tip.SetToolTip(b, installed ? $"Chuyển sang {subj.Name} ({subj.ExamCode})" : $"{subj.Name} chưa được cài trên máy");
        b.Click += (_, _) =>
        {
            if (!installed)
            {
                MessageBox.Show(this, $"{subj.Name} chưa được cài đặt trên máy này.", "Chưa có Office", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (_appKind == appKey) return;
            var sample = FindBundledSampleForApp(appKey);
            if (!string.IsNullOrWhiteSpace(sample)) LoadExam(sample);
        };
        return b;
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
            trayMenu.Items.Add("Hiện bảng thi CertiLab", null, (_, _) =>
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
                Text = "CertiLab — Nền tảng luyện thi và mô phỏng chứng chỉ MOS",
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
        if (_btnResetScreenBar != null) _btnResetScreenBar.Visible = _dockMethod == "appbar";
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
                var resp = await ExamEngine.ApiClient.Shared.GetAsync(_auth.ServerUrl, "/api/addin/client-config");
                if (resp.Ok)
                {
                    using var doc = JsonDocument.Parse(resp.Body);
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
            await ExamEngine.ApiClient.Shared.PostJsonAsync(
                _auth.ServerUrl,
                "/api/addin/dock-telemetry",
                new { @event = evt, version = UpdateService.CurrentVersion });
        }
        catch { }
    }

    private void VerifyPostUpdateIfRequested()
    {
        if (string.IsNullOrWhiteSpace(_postUpdateVerifyVersion)) return;
        var cur = UpdateService.CurrentVersion;
        if (!UpdateService.IsNewer(_postUpdateVerifyVersion, cur))
        {
            UpdateService.LogUpdate($"Post-update verification PASSED: running v{cur} (expected >= v{_postUpdateVerifyVersion})");
            _lblInlineFeedback.Text = $"✓ Đã cập nhật thành công lên v{cur}!";
            _tray?.ShowBalloonTip(4000, "MosPractice đã cập nhật", $"Bạn đang sử dụng phiên bản mới nhất v{cur}.", ToolTipIcon.Info);
        }
        else
        {
            UpdateService.LogUpdate($"Post-update verification WARNING: running v{cur} < expected v{_postUpdateVerifyVersion} (path={UpdateService.RunningExePath})");
            MessageBox.Show(
                this,
                $"Cảnh báo: Tiến trình đang chạy vẫn là phiên bản v{cur} (chưa phải v{_postUpdateVerifyVersion}).\n\nĐường dẫn đang chạy:\n{UpdateService.RunningExePath}\n\nHãy mở mục 'Giới thiệu & Chẩn đoán' trong menu ⋯ để xem chi tiết.",
                "Xác minh phiên bản sau cập nhật",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    private void OpenAboutDiagnostics()
    {
        using var dlg = new AboutDiagnosticsDialog(_auth.ServerUrl, _availableUpdate, () => OnUpdateButtonClick());
        dlg.ShowDialog(this);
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
                        "Thống nhất 1 nguồn phiên bản 4 thành phần (hết vòng lặp cập nhật)",
                        "Màn hình Giới thiệu & Chẩn đoán kèm sao chép 1 bấm",
                        "Trình cập nhật an toàn có sao lưu & rollback khi tệp bị khóa"
                    },
                    SetupExeUrl: $"{_auth.ServerUrl.TrimEnd('/')}/api/addin/download",
                    DownloadUrl: $"{_auth.ServerUrl.TrimEnd('/')}/api/addin/download",
                    Sha256: "",
                    SetupSha256: "",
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
                    BeginInvoke(async () =>
                    {
                        _btnUpdate.Text = $"● Mới v{info.LatestVersion}";
                        _btnUpdate.BackColor = Color.FromArgb(0xDC, 0x26, 0x26); // Brief 1-time highlight pulse
                        _btnUpdate.ForeColor = Color.White;
                        _btnUpdate.Font = new Font("Segoe UI", 8.2f, FontStyle.Bold);
                        _tip.SetToolTip(_btnUpdate, $"Đã có phiên bản mới v{info.LatestVersion} (hiện tại v{UpdateService.CurrentVersion}). Bấm để cập nhật.");
                        await Task.Delay(550);
                        if (!IsDisposed) _btnUpdate.BackColor = Color.FromArgb(0xD9, 0x77, 0x06);

                        // Never interrupt an active exam; show startup dialog only when idle and not snoozed
                        bool canPromptNow = !_updatePromptShownThisSession &&
                                            (_exam == null || info.Required) &&
                                            (info.Required || !UpdateService.IsSnoozed(info.LatestVersion)) &&
                                            !_simViewport.HasValue;
                        if (canPromptNow)
                        {
                            _updatePromptShownThisSession = true;
                            await PromptAndRunUpdateAsync(info);
                        }
                    });
                }
            }
        }
        catch { }
    }

    private async void OnUpdateButtonClick()
    {
        var res = await UpdateService.CheckDetailedAsync(_auth.ServerUrl);
        if (res.Status == UpdateCheckStatus.Failed)
        {
            MessageBox.Show(
                this,
                $"Không kiểm tra được bản cập nhật lúc này:\n{res.ErrorReason}\n\nPhiên bản hiện tại: v{UpdateService.CurrentVersion}.\nBạn có thể thử lại hoặc mở mục 'Giới thiệu & Chẩn đoán' trong menu ⋯ để xem nhật ký.",
                "Không kiểm tra được cập nhật",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }
        var info = res.Manifest ?? _availableUpdate;
        if (info == null || res.Status == UpdateCheckStatus.UpToDate || !UpdateService.IsNewer(info.LatestVersion, UpdateService.CurrentVersion))
        {
            MessageBox.Show(
                this,
                $"Đã mới nhất (v{UpdateService.CurrentVersion}).\nKiểm tra lúc {res.CheckedAtLocal:HH:mm:ss}.",
                "Kiểm tra cập nhật",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        _availableUpdate = info;
        await PromptAndRunUpdateAsync(info);
    }

    private async Task PromptAndRunUpdateAsync(UpdateManifestInfo info)
    {
        using var dlg = new UpdatePromptDialog(info, _exam != null);
        var res = dlg.ShowDialog(this);
        if (dlg.Choice == UpdatePromptAction.SnoozeOneDay)
        {
            UpdateService.SnoozeVersionForOneDay(info.LatestVersion);
            return;
        }
        if (res != DialogResult.OK || dlg.Choice != UpdatePromptAction.UpdateNow)
            return;

        SaveSessionProgress();
        var useExe = !string.IsNullOrWhiteSpace(info.SetupExeUrl);
        var url = useExe ? info.SetupExeUrl : info.DownloadUrl;
        var expectedSha = useExe ? info.SetupSha256 : info.Sha256;
        _btnUpdate.Enabled = false;
        _btnUpdate.Text = "Đang tải 0%...";
        try
        {
            var prog = new Progress<int>(pct =>
            {
                if (IsHandleCreated && !IsDisposed) _btnUpdate.Text = $"Đang tải {pct}%...";
            });
            var file = await UpdateService.DownloadAndVerifyAsync(url, expectedSha, info.LatestVersion, prog);
            _btnUpdate.Text = $"⬆ Cài v{info.LatestVersion}";
            UpdateService.LaunchUpdaterHelper(file, info.LatestVersion);
        }
        catch (Exception ex)
        {
            UpdateService.LogUpdate($"Update failed: {ex.Message}");
            MessageBox.Show(this, "Không thể hoàn tất tải bản cập nhật:\n" + ex.Message, "Lỗi cập nhật", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _btnUpdate.Text = $"● Mới v{info.LatestVersion}";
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

            if (uri.Host.Equals("auth", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrWhiteSpace(code))
                {
                    using var httpAuth = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                    using var reqAuth = new HttpRequestMessage(HttpMethod.Post, $"{server.TrimEnd('/')}/api/auth/app-exchange")
                    {
                        Content = new StringContent(JsonSerializer.Serialize(new { code, codeVerifier = "" }), System.Text.Encoding.UTF8, "application/json")
                    };
                    using var respAuth = await httpAuth.SendAsync(reqAuth);
                    if (respAuth.IsSuccessStatusCode)
                    {
                        var authRaw = await respAuth.Content.ReadAsStringAsync();
                        using var adoc = JsonDocument.Parse(authRaw);
                        var ar = adoc.RootElement;
                        if (ar.TryGetProperty("token", out var at) && ar.TryGetProperty("user", out var au))
                        {
                            _auth = new SavedAuthSession
                            {
                                ServerUrl = server,
                                Token = at.GetString() ?? "",
                                UserId = au.TryGetProperty("id", out var idp) ? idp.GetString() ?? "" : "",
                                DisplayName = au.TryGetProperty("displayName", out var dnp) ? dnp.GetString() ?? "Học viên" : "Học viên",
                                Role = au.TryGetProperty("role", out var rp) ? rp.GetString() ?? "student" : "student",
                                StudentCode = au.TryGetProperty("studentCode", out var scp) ? scp.GetString() ?? "" : "",
                            };
                            SecureAuthStore.Save(_auth);
                            _btnAccount.Text = GetAccountButtonLabel();
                            _lblInlineFeedback.Text = $"✓ Đã đăng nhập: {_auth.DisplayName}";
                        }
                    }
                }
                return;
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
        _lblBodyText.BackColor = t.Surface;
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
            var projTitle = proj.Title;
            var projOverview = proj.Overview;
            if (DesktopStrings.IsEnglish && proj.I18n != null && proj.I18n.TryGetValue("en", out var pEn))
            {
                if (!string.IsNullOrWhiteSpace(pEn.Title)) projTitle = pEn.Title!;
                if (!string.IsNullOrWhiteSpace(pEn.Overview)) projOverview = pEn.Overview!;
            }
            _lblObjective.Text = DesktopStrings.IsEnglish ? $"Overview · {proj.Tasks.Count} tasks" : $"Tổng quan · {proj.Tasks.Count} câu";
            _lblBodyText.Text = $"{projTitle}\n{(string.IsNullOrWhiteSpace(projOverview) ? DesktopStrings.T("Hoàn thành các yêu cầu trong từng câu của dự án này.", "Complete all tasks in this project.") : projOverview)}";
            _btnOpenProjectFolderInline.Visible = true;
            _hintPanel.Visible = false;
            _btnFlag.Enabled = false;
            _btnDone.Enabled = false;
            _btnCheck.Enabled = false;
        }
        else
        {
            _btnOpenProjectFolderInline.Visible = false;
            int idx = Math.Clamp(_activeTab - 1, 0, proj.Tasks.Count - 1);
            var task = proj.Tasks[idx];
            var key = $"{proj.Id}:{task.Id}";
            var taskPrompt = task.Text;
            var taskHints = task.Hints;
            bool missingEn = false;
            if (DesktopStrings.IsEnglish)
            {
                if (task.I18n != null && task.I18n.TryGetValue("en", out var tEn) && !string.IsNullOrWhiteSpace(tEn.Text))
                {
                    taskPrompt = tEn.Text!;
                    if (tEn.Hints is { Count: > 0 }) taskHints = tEn.Hints;
                }
                else missingEn = true;
            }
            var (chipTxt, chipTip) = ObjectiveBadgeHelper.FormatChip(task.Objective, _appKind, DesktopStrings.IsEnglish);
            _lblObjective.Text = chipTxt;
            _tip.SetToolTip(_lblObjective, chipTip);

            var prefix = DesktopStrings.IsEnglish ? $"**Task {idx + 1}:** " : $"**Câu {idx + 1}:** ";
            var langNote = missingEn ? " _(chưa có bản tiếng Anh)_" : "";
            var tok = SubjectTheme.GetTokens(_appKind, _isDark);
            var codeBg = _isDark ? Color.FromArgb(0x2B, 0x35, 0x45) : Color.FromArgb(0xEE, 0xF2, 0xF7);
            var codeFg = _isDark ? Color.FromArgb(0x93, 0xC5, 0xFD) : Color.FromArgb(0x0F, 0x4C, 0x81);
            MarkdownTextRenderer.ApplyToRichTextBox(_lblBodyText, prefix + taskPrompt + langNote, _contentFontPt, tok.Text, tok.Surface, codeBg, codeFg);

            _btnFlag.Enabled = true;
            _btnDone.Enabled = true;
            _btnCheck.Enabled = _mode == "training";
            _btnFlag.Text = _flaggedTasks.Contains(key) ? DesktopStrings.T("⚑ Bỏ đánh dấu", "⚑ Unflag") : DesktopStrings.T("⚑ Đánh dấu xem lại", "⚑ Flag for review");
            _btnDone.Text = _doneTasks.Contains(key) ? DesktopStrings.T("✓ Bỏ hoàn thành", "✓ Unmark done") : DesktopStrings.T("✓ Đánh dấu hoàn thành", "✓ Mark complete");

            if (_mode == "training" && _hintOpen)
            {
                _lblHintText.Text = taskHints is { Count: > 0 } ? DesktopStrings.T("Gợi ý: ", "Hint: ") + string.Join(" · ", taskHints) : DesktopStrings.T("Câu này chưa có gợi ý.", "No hint available for this task.");
                _hintPanel.Visible = true;
            }
            else
            {
                _hintPanel.Visible = false;
            }

            if (_lastResults.TryGetValue(key, out var lr))
            {
                var t = SubjectTheme.GetTokens(_appKind, _isDark);
                _lblInlineFeedback.Text = ObjectiveBadgeHelper.FormatTaskResultBadge(lr.Earned, lr.Max, lr.FullyCorrect, DesktopStrings.IsEnglish);
                _lblInlineFeedback.ForeColor = lr.FullyCorrect ? t.StatusOk : lr.Earned > 0 ? t.StatusWarn : t.StatusErr;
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
            try
            {
                if (proj.Workbook != null && _appKind == "excel") WorkbookBuilder.Build(proj.Workbook, dest, proj.Files);
                else if (!string.IsNullOrWhiteSpace(proj.Template))
                {
                    var srcTpl = Path.Combine(_examBaseDir, proj.Template);
                    if (File.Exists(srcTpl))
                        File.WriteAllBytes(dest, File.ReadAllBytes(srcTpl));
                }
            }
            catch (IOException)
            {
                // File is currently locked by Word/Excel/PowerPoint: write to a fresh unique copy instead of crashing!
                dest = Path.Combine(_workRoot, $"{proj.Id}_{DateTime.UtcNow.Ticks % 100000}{ext}");
                try
                {
                    if (proj.Workbook != null && _appKind == "excel") WorkbookBuilder.Build(proj.Workbook, dest, proj.Files);
                    else if (!string.IsNullOrWhiteSpace(proj.Template))
                    {
                        var srcTpl = Path.Combine(_examBaseDir, proj.Template);
                        if (File.Exists(srcTpl))
                            File.WriteAllBytes(dest, File.ReadAllBytes(srcTpl));
                    }
                }
                catch { }
            }
            catch { }
        }
        _hashCache.Clear();
        _projectWorkFiles[proj.Id] = dest;
        try
        {
            if (OfficeComHost.IsOfficeInstalled(_appKind))
            {
                _officeLostNotified = false;
                var (_, _, cleanWa, _, _) = AppBarHelper.ComputeTargetBottomRect(Handle, _expandedHeight, _collapsed);
                _office.OpenDocumentBottomDocked(_appKind, dest, _simViewport, Height, cleanWa.ToRectangle(), $"{_activeAttemptId}:{proj.Id}");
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
        var objStats = new Dictionary<string, ObjectiveReportItem>(StringComparer.OrdinalIgnoreCase);
        var taskPayload = new List<object>();
        var taskReports = new List<TaskReportItem>();
        int globalIdx = 0, correctCnt = 0, wrongCnt = 0, skippedCnt = 0, flaggedCnt = 0;

        foreach (var proj in _exam.Projects)
        {
            var file = _submittedProjectSnapshots.TryGetValue(proj.Id, out var s) && File.Exists(s)
                ? s : (_projectWorkFiles.TryGetValue(proj.Id, out var w) ? w : "");
            foreach (var task in proj.Tasks)
            {
                globalIdx++;
                TaskResult tr;
                if (!string.IsNullOrEmpty(file) && File.Exists(file))
                {
                    try { tr = Grader.GradeTaskAuto(_appKind, file, task); }
                    catch { tr = new TaskResult { Task = task }; }
                }
                else tr = new TaskResult { Task = task };

                earned += tr.Earned;
                max += tr.Max;
                var key = $"{proj.Id}:{task.Id}";
                bool isFlagged = _flaggedTasks.Contains(key);
                bool isDone = _doneTasks.Contains(key);
                bool isSkipped = !tr.FullyCorrect && !isDone && tr.Earned == 0;
                if (tr.FullyCorrect) correctCnt++;
                else if (isSkipped) skippedCnt++;
                else wrongCnt++;
                if (isFlagged) flaggedCnt++;

                var rawObj = string.IsNullOrWhiteSpace(task.Objective) ? "Khác" : task.Objective!;
                var objParts = rawObj.Split('|', 2);
                var objId = objParts[0].Trim();
                var objName = objParts.Length > 1 ? objParts[1].Trim() : objId;
                if (!objStats.TryGetValue(objId, out var oItem))
                {
                    oItem = new ObjectiveReportItem { ObjectiveId = objId, NameVi = objName, Domain = SubjectTheme.GetSubject(_appKind).ExamCode };
                    objStats[objId] = oItem;
                }
                oItem.TotalTasks++;
                if (tr.FullyCorrect) oItem.CorrectTasks++;
                oItem.Earned += tr.Earned;
                oItem.Max += tr.Max;

                var criteria = tr.Checks.Select(c => new CriterionReportItem
                {
                    Label = ReportHumanizer.FriendlyCriterionLabel(c.Def),
                    Passed = c.Passed,
                    Detail = ReportHumanizer.FriendlyDetail(c),
                    Earned = c.Score,
                    Max = c.Def.MaxPoints
                }).ToList();
                var sol = task.GetStructuredSolution();

                taskReports.Add(new TaskReportItem
                {
                    GlobalIndex = globalIdx,
                    ProjectId = proj.Id,
                    ProjectTitle = string.IsNullOrWhiteSpace(proj.Title) ? proj.Id : proj.Title,
                    TaskId = task.Id,
                    ObjectiveId = objId,
                    Prompt = task.Text,
                    Passed = tr.FullyCorrect,
                    Skipped = isSkipped,
                    Flagged = isFlagged,
                    Earned = tr.Earned,
                    Max = tr.Max,
                    Criteria = criteria,
                    Solution = sol
                });

                taskPayload.Add(new
                {
                    taskId = task.Id,
                    projectId = proj.Id,
                    projectTitle = proj.Title,
                    objectiveId = objId,
                    prompt = task.Text,
                    earned = tr.Earned,
                    maxPoints = tr.Max,
                    passed = tr.FullyCorrect,
                    skipped = isSkipped,
                    flagged = isFlagged,
                    criteria = criteria.Select(c => new { label = c.Label, passed = c.Passed, detail = c.Detail, earned = c.Earned, max = c.Max }),
                    solution = new { steps = sol.Steps, notes = sol.Notes, commonMistakes = sol.CommonMistakes, shortcuts = sol.Shortcuts, verified = sol.Verified }
                });
            }
        }

        int score1000 = max > 0 ? (int)Math.Round(earned / max * 1000.0) : 0;
        int passMark = _exam.PassingScore > 0 ? _exam.PassingScore : 700;
        bool passed = score1000 >= passMark;

        string syncNote = "";
        string webReportUrl = "";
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
                if (ok)
                {
                    syncNote = "Đã đồng bộ kết quả về tài khoản Web.";
                    webReportUrl = $"{AppBrand.ResolveWebBaseUrl()}/ket-qua/{Uri.EscapeDataString(_activeAttemptId)}";
                }
            }
            catch { }
        }

        // Persist local history.jsonl for DesktopHomeForm
        try
        {
            var histPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MosPractice", "history.jsonl");
            var histEntry = JsonSerializer.Serialize(new
            {
                at = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                app = _appKind,
                examId = _exam.Id,
                title = _exam.Title,
                mode = _mode,
                score1000,
                passed,
                elapsedSec = _elapsedSec
            });
            File.AppendAllText(histPath, histEntry + Environment.NewLine);
        }
        catch { }

        // Assignment mode: export submission .zip (snapshot + result.json)
        if (_mode == "assignment")
        {
            try
            {
                var outDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MosPracticeSubmissions");
                Directory.CreateDirectory(outDir);
                var zipPath = Path.Combine(outDir, $"BaiNop_{_appKind}_{DateTime.Now:yyyyMMdd_HHmmss}.zip");
                using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                {
                    var resJson = JsonSerializer.Serialize(new { exam = _exam.Title, app = _appKind, score1000, passed, elapsedSec = _elapsedSec, tasks = taskPayload }, new JsonSerializerOptions { WriteIndented = true });
                    var re = zip.CreateEntry("result.json");
                    using (var sw = new StreamWriter(re.Open())) sw.Write(resJson);
                    foreach (var kv in _submittedProjectSnapshots)
                    {
                        if (File.Exists(kv.Value)) zip.CreateEntryFromFile(kv.Value, Path.GetFileName(kv.Value));
                    }
                }
            }
            catch { }
        }

        var objsSorted = objStats.Values.OrderBy(o => o.Percent).ThenBy(o => o.ObjectiveId).ToList();
        var reportData = new AttemptReportData
        {
            AttemptId = _activeAttemptId,
            ExamId = _exam.Id,
            ExamTitle = _exam.Title,
            App = _appKind,
            ExamCode = SubjectTheme.GetSubject(_appKind).ExamCode,
            Mode = _mode,
            SubmittedAt = DateTime.Now,
            Score1000 = score1000,
            PassingScore = passMark,
            ElapsedSeconds = _elapsedSec,
            DurationMinutes = _exam.DurationMinutes,
            CorrectCount = correctCnt,
            IncorrectCount = wrongCnt,
            SkippedCount = skippedCnt,
            FlaggedCount = flaggedCnt,
            SyncNote = syncNote,
            WebReportUrl = webReportUrl,
            Objectives = objsSorted,
            Tasks = taskReports,
            NextObjectives = objsSorted.Take(3).ToList()
        };

        using var dlg = new AttemptReportForm(reportData, _isDark);
        if (dlg.ShowDialog(this) == DialogResult.OK && dlg.RequestedAction == "retry-all")
        {
            if (!string.IsNullOrWhiteSpace(_currentExamPath) && File.Exists(_currentExamPath))
                LoadExam(_currentExamPath);
        }
    }

    private void GradeCurrentTask()
    {
        if (_exam == null || _activeTab == 0) return;
        var proj = _exam.Projects[_projIdx];
        var task = proj.Tasks[_activeTab - 1];
        var sw = Stopwatch.StartNew();
        var tokens = SubjectTheme.GetTokens(_appKind, _isDark);
        _lblInlineFeedback.Text = "Đang chấm...";
        _lblInlineFeedback.ForeColor = tokens.Muted;
        _lblInlineFeedback.Refresh();
        try
        {
            var snap = Path.Combine(_workRoot, $"snap_{proj.Id}_{DateTime.UtcNow.Ticks}{Path.GetExtension(_projectWorkFiles[proj.Id])}");
            if (_office.IsOpen) _office.SaveSnapshot(snap);
            else File.WriteAllBytes(snap, File.ReadAllBytes(_projectWorkFiles[proj.Id]));

            var hashKey = $"{proj.Id}:{task.Id}";
            var sha = SnapshotHashCache.ComputeFileSha256(snap);
            if (_hashCache.TryGetTask(hashKey, sha, out var cached))
            {
                try { File.Delete(snap); } catch { }
                sw.Stop();
                GradingTelemetry.Record(_appKind, "task", sw.ElapsedMilliseconds, true, _office.LastSnapshotMethod);
                _lblInlineFeedback.Text = ObjectiveBadgeHelper.FormatTaskResultBadge(cached.Earned, cached.Max, cached.FullyCorrect, DesktopStrings.IsEnglish)
                    + (DesktopStrings.IsEnglish ? " · No changes since last check" : " · Chưa có thay đổi từ lần chấm trước");
                _lblInlineFeedback.ForeColor = cached.FullyCorrect ? tokens.StatusOk : cached.Earned > 0 ? tokens.StatusWarn : tokens.StatusErr;
                return;
            }

            var res = Grader.GradeTaskAuto(_appKind, snap, task);
            _hashCache.SetTask(hashKey, sha, res);
            _lastResults[hashKey] = res;
            if (res.FullyCorrect) _doneTasks.Add(hashKey);
            try { File.Delete(snap); } catch { }
            sw.Stop();
            GradingTelemetry.Record(_appKind, "task", sw.ElapsedMilliseconds, false, _office.LastSnapshotMethod);
            BuildTabs();
            RefreshContent();
            _lblInlineFeedback.Text = ObjectiveBadgeHelper.FormatTaskResultBadge(res.Earned, res.Max, res.FullyCorrect, DesktopStrings.IsEnglish, sw.ElapsedMilliseconds);
            _lblInlineFeedback.ForeColor = res.FullyCorrect ? tokens.StatusOk : res.Earned > 0 ? tokens.StatusWarn : tokens.StatusErr;
        }
        catch (Exception ex)
        {
            sw.Stop();
            _lblInlineFeedback.Text = FriendlyComErrorMapper.ToVietnamese(ex);
            _lblInlineFeedback.ForeColor = tokens.StatusErr;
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
        if (_elapsedSec % 45 == 0 && _exam != null && _office.IsOpen && _projIdx < _exam.Projects.Count)
        {
            try
            {
                var proj = _exam.Projects[_projIdx];
                var autoDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MosPractice", "Autosave");
                Directory.CreateDirectory(autoDir);
                var autoSnap = Path.Combine(autoDir, $"autosave_{proj.Id}{Path.GetExtension(_projectWorkFiles[proj.Id])}");
                _office.SaveSnapshot(autoSnap);
            }
            catch { }
        }
        if (_autoGradeEnabled && _mode == "training" && _elapsedSec % 5 == 0 && _exam != null && _activeTab > 0 && _office.IsOpen)
        {
            GradeCurrentTask();
        }
        if (_elapsedSec % 4 == 0 && _exam != null && !_officeLostNotified && _office.IsOpen && !_office.IsAppResponsive())
        {
            _officeLostNotified = true;
            _lblInlineFeedback.Text = "⚠ Office đã đóng/không phản hồi — bấm Làm lại project để mở lại";
            _lblInlineFeedback.ForeColor = SubjectTheme.GetTokens(_appKind, _isDark).StatusWarn;
        }
    }
}
