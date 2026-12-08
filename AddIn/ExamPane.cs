using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using ExamEngine;
using ExcelDna.Integration;

namespace ExcelPractice;

sealed class ExamItem
{
    public string FilePath = "";
    public string Title = "";
    public bool BuiltIn;
    public bool Registered;
    public bool InDefaultDir;
    public override string ToString() => BuiltIn ? Title + L.T("   [đề mẫu]") : Title;
}

/// <summary>Interface rỗng: bắt buộc từ .NET 6 để control làm được task pane (IDispatch).</summary>
public interface IExamPane { }

/// <summary>Khung đề LMS ở đáy cửa sổ Excel (gọn, sạch, không icon thừa, hỗ trợ cuộn và song ngữ VI/EN).</summary>
[ComVisible(true)]
[Guid("6F1D2B0A-3C4E-4B7A-9E21-5A8C0D7F4E13")]
[ComDefaultInterface(typeof(IExamPane))]
public class ExamPane : UserControl, IExamPane
{
    enum Mode { Overview, Task, Summary, Result }

    static Theme T => Theme.Current;
    static Color HeaderBg => T.Header;
    static Color HeaderHover => T.HeaderHover;
    static Color Bg => T.Bg;
    static Color Surface => T.Surface;
    static Color SurfaceAlt => T.SurfaceAlt;
    static Color BorderCol => T.Border;
    static Color Ink => T.Ink;
    static Color TabDark => T.Tab;
    static Color TabActive => T.TabActive;
    static Color Accent => T.Accent;
    static Color TextOn(Color back) => Theme.TextOn(back);
    static readonly int[] FontSizes = { 11, 13, 15 };
    static int _fontIndex;
    static ExamPane? _current;
    static string? _pendingSelectPath;

    // Thanh điều hướng trên cùng (LMS Header)
    readonly Panel _bar = new() { Dock = DockStyle.Top, Height = 42, BackColor = HeaderBg };
    readonly Panel _barDivider = new() { Dock = DockStyle.Top, Height = 1, BackColor = BorderCol };
    readonly Label _brandLabel = new()
    {
        AutoSize = true,
        Text = "ExcelPractice LMS",
        ForeColor = TextOn(HeaderBg),
        Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
        Margin = new Padding(6, 9, 12, 0)
    };
    readonly Label _projLabel = new()
    {
        AutoSize = true,
        ForeColor = TextOn(HeaderBg),
        Font = new Font("Segoe UI", 10f, FontStyle.Bold),
        Margin = new Padding(6, 10, 8, 0)
    };
    readonly Label _timer = new()
    {
        Dock = DockStyle.Fill,
        ForeColor = TextOn(HeaderBg),
        Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
        TextAlign = ContentAlignment.MiddleCenter,
        Text = ""
    };
    readonly ToolTip _tip = new() { InitialDelay = 350 };
    readonly Button _helpGuideBtn, _fontBtn, _themeBtn, _compactBtn, _langBtn;
    readonly Button _summaryBtn, _restartBtn, _saveBtn, _gradeBtn;

    // Hàng tab bài thi
    readonly Panel _tabsHost = new() { Dock = DockStyle.Top, Height = 42, BackColor = Bg };
    readonly FlowLayoutPanel _tabs = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, BackColor = Bg };

    // Thanh điều hướng project (màn Summary)
    readonly FlowLayoutPanel _summaryNav = new() { Dock = DockStyle.Top, Height = 42, BackColor = Bg, WrapContents = false, Visible = false, Padding = new Padding(12, 6, 12, 0) };

    // Vùng đọc đề
    readonly Panel _textHost = new() { Dock = DockStyle.Fill, BackColor = Bg };
    readonly Panel _textCard = new() { Dock = DockStyle.Fill, BackColor = Surface, Padding = new Padding(18, 14, 18, 14) };
    readonly RichTextBox _text = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        BorderStyle = BorderStyle.None,
        BackColor = Surface,
        ForeColor = Ink,
        DetectUrls = false,
        TabStop = false,
        ScrollBars = RichTextBoxScrollBars.Vertical
    };
    Font _fontReg = new("Segoe UI", 11f);
    Font _fontBold = new("Segoe UI", 11f, FontStyle.Bold);

    // Hàng nút dưới khi làm bài
    readonly Panel _btnRow = new() { Dock = DockStyle.Bottom, Height = 48, BackColor = Bg };
    readonly FlowLayoutPanel _btnFlow = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, BackColor = Bg };
    readonly Button _prevBtn, _completeBtn, _reviewBtn, _nextBtn, _helpBtn, _projBtn;
    readonly ContextMenuStrip _helpMenu = new();

    // Tính năng bổ sung
    readonly Button _practiceBtn, _progressBtn, _resumeBtn, _discardBtn, _exportBtn;
    readonly Label _resumeInfo = new() { AutoSize = true, ForeColor = Accent, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Margin = new Padding(0, 0, 0, 8) };
    static bool _compactMode;
    DateTime _lastAuto = DateTime.Now;
    ReportData? _lastData;

    // Màn hình chính LMS (cuộn mượt)
    readonly Panel _startPanel = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Bg, Padding = new Padding(20, 14, 20, 20) };
    readonly Panel _startStack = new() { Dock = DockStyle.Top, AutoSize = true, BackColor = Bg };
    readonly Panel _resumeCard = new() { BackColor = Surface, Padding = new Padding(14, 10, 14, 10), Margin = new Padding(0, 0, 0, 12), AutoSize = true, Visible = false };
    readonly Panel _examCard = new() { BackColor = Surface, Padding = new Padding(16, 14, 16, 14), Margin = new Padding(0, 0, 0, 12), AutoSize = true };
    readonly Panel _toolsCard = new() { BackColor = Surface, Padding = new Padding(16, 12, 16, 14), Margin = new Padding(0, 0, 0, 12), AutoSize = true };

    readonly TextBox _examSearch = new() { Width = 220, Font = new Font("Segoe UI", 9.5f), BorderStyle = BorderStyle.FixedSingle };
    readonly ComboBox _examList = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 460 };
    readonly RadioButton _modePractice = new() { Text = L.T("Practice - có hint, solution, chấm lại được"), Checked = true, AutoSize = true, ForeColor = Ink, Font = new Font("Segoe UI", 9.5f), Margin = new Padding(0, 6, 0, 2) };
    readonly RadioButton _modeTest = new() { Text = L.T("Test (thi thử) - không hint/solution, chấm project xong thì không làm lại được"), AutoSize = true, ForeColor = Ink, Font = new Font("Segoe UI", 9.5f), Margin = new Padding(0, 2, 0, 2) };
    readonly RadioButton _modeAssignment = new() { Text = L.P("Bài tập - không gợi ý, không giới hạn thời gian, chấm lại được, nộp output + điểm (.zip)", "Assignment - no hints, no time limit, regrade allowed, submit output + score (.zip)"), AutoSize = true, ForeColor = Ink, Font = new Font("Segoe UI", 9.5f), Margin = new Padding(0, 2, 0, 10) };
    readonly Button _submitBtn, _gradeSubBtn, _lmsBtn, _gradeFolderBtn, _liveGameBtn;
    readonly Button _startBtn, _importBtn, _newExamBtn, _editExamBtn, _removeExamBtn, _historyBtn;
    readonly Button _homeLangViBtn, _homeLangEnBtn;
    readonly Label _info = new() { AutoSize = true, ForeColor = T.Muted, Font = new Font("Segoe UI", 9f), Margin = new Padding(0, 4, 0, 6) };
    readonly Panel _reportRow = new() { Dock = DockStyle.Bottom, Height = 48, BackColor = Bg, Visible = false };
    readonly Button _saveReportBtn, _homeBtn;

    readonly System.Windows.Forms.Timer _tick = new() { Interval = 500 };

    List<ExamItem> _allExams = new();
    Session? _s;
    Session? _lastSession;
    LivePaneControl? _liveControl;
    Mode _mode = Mode.Overview;
    string _resultText = "";
    string? _report;
    DateTime? _unfocusedSince;
    bool _focusCountedThisBlur;

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    static bool IsOurAppFocused()
    {
        try
        {
            var hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return true;
            GetWindowThreadProcessId(hwnd, out var pid);
            return pid == (uint)Process.GetCurrentProcess().Id;
        }
        catch { return true; }
    }

    public ExamPane()
    {
        _current = this;
        BackColor = Bg;
        ForeColor = Ink;
        Font = new Font("Segoe UI", 9.5f);

        // ----- Khởi tạo các nút thanh trên cùng (chỉ dùng chữ sạch sẽ, bỏ toàn bộ icon vẽ tay) -----
        _langBtn = HeaderPill(Loc.English ? "EN -> VI" : "VI -> EN", ToggleLanguage);
        _fontBtn = HeaderPill($"{L.P("Cỡ chữ", "Text")}: {FontSizeLabel()}", CycleFont);
        _themeBtn = HeaderPill($"{L.P("Giao diện", "Theme")}: {Theme.ModeLabel(Theme.Mode)}", () =>
        {
            _pendingSelectPath = (_examList.SelectedItem as ExamItem)?.FilePath;
            Theme.Cycle();
            RunLater(() => PaneHost.Show());
        });
        _compactBtn = HeaderPill(_compactMode ? L.P("Mở rộng", "Expand") : L.P("Thu gọn", "Compact"), ToggleCompact);
        _helpGuideBtn = HeaderPill(L.P("Hướng dẫn", "Guide"), ShowInstructions);

        _summaryBtn = HeaderPill(L.P("Tổng quan", "Summary"), ShowSummary);
        _restartBtn = HeaderPill(L.P("Làm lại", "Restart"), RestartProject);
        _saveBtn = HeaderPill(L.P("Lưu", "Save"), SaveProject);
        _gradeBtn = HeaderAccentPill(L.P("Chấm điểm", "Grade Project"), GradeProject);

        _tip.SetToolTip(_langBtn, L.P("Chuyển ngôn ngữ giao diện và đề thi (Tiếng Việt / English)", "Switch UI and exam language (Vietnamese / English)"));
        _tip.SetToolTip(_fontBtn, L.T("Đổi cỡ chữ"));
        _tip.SetToolTip(_themeBtn, L.T("Đổi màu giao diện (Tự động / Sáng / Tối / Xanh)"));
        _tip.SetToolTip(_compactBtn, L.P("Thu gọn / mở rộng khung đề (Ctrl+Shift+M)", "Compact / expand the panel (Ctrl+Shift+M)"));
        _tip.SetToolTip(_helpGuideBtn, L.T("Hướng dẫn sử dụng"));

        var leftFlow = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = false,
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            BackColor = HeaderBg,
            Padding = new Padding(6, 4, 0, 0)
        };
        leftFlow.Controls.AddRange(new Control[] { _brandLabel, _projLabel, _langBtn, _fontBtn, _themeBtn, _compactBtn, _helpGuideBtn });

        var rightFlow = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = false,
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            BackColor = HeaderBg,
            Padding = new Padding(0, 4, 8, 0)
        };
        rightFlow.Controls.AddRange(new Control[] { _summaryBtn, _restartBtn, _saveBtn, _gradeBtn });

        var barLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, BackColor = HeaderBg };
        barLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        barLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        barLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        barLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        barLayout.Controls.Add(leftFlow, 0, 0);
        barLayout.Controls.Add(_timer, 1, 0);
        barLayout.Controls.Add(rightFlow, 2, 0);
        _bar.Controls.Add(barLayout);

        // ----- Hàng tab -----
        _tabsHost.Controls.Add(_tabs);
        CenterIn(_tabsHost, _tabs, 6);

        // ----- Vùng đề (card sạch với viền nhẹ) -----
        _textCard.Paint += (s, e) => DrawCardBorder(e.Graphics, _textCard.ClientRectangle);
        _textCard.Controls.Add(_text);
        _textHost.Controls.Add(_textCard);
        _textHost.Resize += (s, e) =>
        {
            int side = Math.Max(16, _textHost.Width * 7 / 100);
            _textHost.Padding = new Padding(side, 10, side, 8);
        };

        // ----- Hàng nút dưới -----
        _prevBtn = Flat(L.P("Câu trước", "Previous Task"), SurfaceAlt, () => StepTask(-1));
        _completeBtn = Flat(L.P("Đã xong", "Mark Completed"), T.Teal, ToggleCompleted);
        _reviewBtn = Flat(L.P("Xem lại", "Mark for review"), T.Orange, ToggleReview);
        _nextBtn = Flat(L.P("Câu tiếp", "Next Task"), SurfaceAlt, () => StepTask(+1));
        _helpBtn = Flat(L.P("Trợ giúp", "Help"), T.Blue, ShowHelpMenu);
        _projBtn = Flat(L.P("Project tiếp", "Next Project"), Accent, NextProject);
        _projBtn.Margin = new Padding(18, 0, 2, 0);
        _btnFlow.Controls.AddRange(new Control[] { _prevBtn, _completeBtn, _reviewBtn, _nextBtn, _helpBtn, _projBtn });
        _tip.SetToolTip(_summaryBtn, L.T("Xem tổng quan các project và chuyển project"));
        _tip.SetToolTip(_restartBtn, L.T("Làm lại project hiện tại từ đầu"));
        _tip.SetToolTip(_saveBtn, L.T("Lưu project hiện tại"));
        _tip.SetToolTip(_gradeBtn, L.T("Chấm điểm project hiện tại"));
        _tip.SetToolTip(_completeBtn, L.T("Đánh dấu task đã làm xong (hiện dấu ✓ trên tab)"));
        _tip.SetToolTip(_reviewBtn, L.T("Đánh dấu task cần xem lại (hiện dấu ★ trên tab)"));
        _tip.SetToolTip(_helpBtn, L.T("Gợi ý, lời giải và kiểm tra task (chỉ ở chế độ Practice)"));
        _tip.SetToolTip(_projBtn, L.T("Sang project kế tiếp (ở project cuối: kết thúc bài thi)"));
        _btnRow.Controls.Add(_btnFlow);
        CenterIn(_btnRow, _btnFlow, 8);

        _helpMenu.Items.Add(L.P("Gợi ý mức 1 (nhắc nhẹ)", "Hint level 1 (nudge)"), null, (s, e) => ShowHintLevel(1));
        _helpMenu.Items.Add(L.P("Gợi ý mức 2 (chỉ đường)", "Hint level 2 (direction)"), null, (s, e) => ShowHintLevel(2));
        _helpMenu.Items.Add(L.P("Lời giải đầy đủ (mức 3)", "Full solution (level 3)"), null, (s, e) => ShowSolution());
        _helpMenu.Items.Add(L.P("Minh họa (ảnh / GIF)", "Show me how (pictures / GIF)"), null, (s, e) => ShowMeHow());
        _helpMenu.Items.Add(L.P("Kiểm tra task này", "Check this task"), null, (s, e) => CheckTask());

        // ----- Màn hình chính LMS (có thể cuộn dọc mượt mà) -----
        _startBtn = PrimaryBtn(L.T("Bắt đầu bài thi"), Start);
        _resumeBtn = PrimaryBtn(L.P("Tiếp tục bài đang làm dở", "Resume unfinished exam"), ResumeExam);
        _discardBtn = SoftBtn(L.P("Bỏ bài dở", "Discard"), DiscardResume);
        _exportBtn = SoftBtn(L.P("Xuất báo cáo…", "Export report…"), ExportReport);

        _lmsBtn = ColoredBtn(L.P("Bài tập từ LMS", "LMS Assignments"), Accent, OpenLms);
        _liveGameBtn = ColoredBtn(L.P("Thi đấu Quiz (PIN)", "Live Quiz (PIN)"), T.Blue, EnterLiveMode);
        _practiceBtn = ColoredBtn(L.P("Ôn theo chủ đề", "Practice by Topic"), T.Teal, PracticeByTopic);
        _progressBtn = SoftBtn(L.P("Tiến bộ", "Progress"), ShowProgress);
        _historyBtn = SoftBtn(L.T("Lịch sử làm bài"), ShowHistory);

        _importBtn = SoftBtn(L.T("Nhập đề…"), ImportExam);
        _newExamBtn = SoftBtn(L.T("Tạo đề mới…"), NewExam);
        _editExamBtn = SoftBtn(L.T("Sửa đề đã chọn…"), EditExam);
        _removeExamBtn = SoftBtn(L.T("Xóa / gỡ khỏi danh sách"), RemoveExam);

        _gradeSubBtn = SoftBtn(L.P("Chấm bài nộp (.zip)", "Grade submission (.zip)"), GradeSubmission);
        _gradeFolderBtn = SoftBtn(L.P("Chấm thư mục -> CSV", "Grade folder -> CSV"), GradeFolder);

        _submitBtn = PrimaryBtn(L.P("Nộp bài (xuất .zip)…", "Submit (export .zip)…"), SubmitAssignment);
        _submitBtn.Visible = false;

        _homeLangViBtn = SoftBtn("Tiếng Việt", () => SetLanguage("vi"));
        _homeLangEnBtn = SoftBtn("English", () => SetLanguage("en"));
        StyleLanguageButtons();

        BuildHomeDashboard();

        // Thứ tự Add quan trọng với Dock
        Controls.Add(_textHost);
        Controls.Add(_startPanel);
        _saveReportBtn = SoftBtn(L.T("Lưu báo cáo…"), SaveReport);
        _homeBtn = PrimaryBtn(L.T("Về màn hình chính"), GoHome);
        var reportFlow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, BackColor = Bg };
        reportFlow.Controls.AddRange(new Control[] { _submitBtn, _exportBtn, _saveReportBtn, _homeBtn });
        _reportRow.Controls.Add(reportFlow);
        CenterIn(_reportRow, reportFlow, 8);
        Controls.Add(_reportRow);
        Controls.Add(_btnRow);
        Controls.Add(_summaryNav);
        Controls.Add(_tabsHost);
        Controls.Add(_barDivider);
        Controls.Add(_bar);

        ApplyFont();
        LoadExamList(_pendingSelectPath);
        _pendingSelectPath = null;
        _examList.SelectedIndexChanged += (s, e) => UpdateInfo();
        _examSearch.TextChanged += (s, e) => ApplyExamFilter();
        UpdateInfo();

        _tick.Tick += (s, e) => UpdateTimer();

        if (LiveSession.Active != null)
        {
            EnterLiveMode();
            return;
        }
        if (Session.Active != null)
        {
            _s = Session.Active;
            _mode = Mode.Overview;
            _tick.Start();
        }
        Render();
    }

    void BuildHomeDashboard()
    {
        // Card 1: Resume banner
        _resumeCard.Paint += (s, e) => DrawCardBorder(e.Graphics, _resumeCard.ClientRectangle);
        var resumeFlow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Surface };
        var resumeBtns = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = Surface, Margin = new Padding(0, 2, 0, 0) };
        _resumeBtn.Margin = new Padding(0, 0, 8, 0);
        resumeBtns.Controls.AddRange(new Control[] { _resumeBtn, _discardBtn });
        resumeFlow.Controls.AddRange(new Control[] { _resumeInfo, resumeBtns });
        _resumeCard.Controls.Add(resumeFlow);

        // Card 2: Exam Selector & Mode
        _examCard.Paint += (s, e) => DrawCardBorder(e.Graphics, _examCard.ClientRectangle);
        var examFlow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Surface };

        var headerRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = Surface, Margin = new Padding(0, 0, 0, 10) };
        var heading = new Label
        {
            Text = L.P("Chọn bài thi & chế độ làm bài", "Select Exam & Practice Mode"),
            AutoSize = true,
            ForeColor = Ink,
            Font = new Font("Segoe UI", 12f, FontStyle.Bold),
            Margin = new Padding(0, 4, 18, 0)
        };
        var langLbl = new Label
        {
            Text = L.P("Ngôn ngữ đề:", "Exam language:"),
            AutoSize = true,
            ForeColor = T.Muted,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Margin = new Padding(0, 8, 6, 0)
        };
        _homeLangViBtn.Margin = new Padding(0, 2, 4, 0);
        _homeLangEnBtn.Margin = new Padding(0, 2, 0, 0);
        headerRow.Controls.AddRange(new Control[] { heading, langLbl, _homeLangViBtn, _homeLangEnBtn });

        var pickerRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = Surface, Margin = new Padding(0, 0, 0, 2) };
        var pickLbl = new Label
        {
            Text = L.T("Bài thi:"),
            AutoSize = true,
            ForeColor = Ink,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Margin = new Padding(0, 6, 8, 0)
        };
        _examList.Font = new Font("Segoe UI", 10f);
        _examList.ForeColor = T.FieldText;
        _examList.BackColor = T.Field;
        _examList.Margin = new Padding(0, 2, 10, 4);

        var searchLbl = new Label
        {
            Text = L.P("Tìm nhanh:", "Filter:"),
            AutoSize = true,
            ForeColor = T.Muted,
            Font = new Font("Segoe UI", 9.5f),
            Margin = new Padding(0, 6, 6, 0)
        };
        _examSearch.BackColor = T.Field;
        _examSearch.ForeColor = T.FieldText;
        _examSearch.Margin = new Padding(0, 3, 0, 4);
        pickerRow.Controls.AddRange(new Control[] { pickLbl, _examList, searchLbl, _examSearch });

        var modesBox = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Surface, Margin = new Padding(0, 4, 0, 6) };
        modesBox.Controls.AddRange(new Control[] { _modePractice, _modeTest, _modeAssignment });

        _startBtn.Margin = new Padding(0, 4, 0, 2);
        examFlow.Controls.AddRange(new Control[] { headerRow, pickerRow, _info, modesBox, _startBtn });
        _examCard.Controls.Add(examFlow);

        // Card 3: LMS & Tools grouped cleanly
        _toolsCard.Paint += (s, e) => DrawCardBorder(e.Graphics, _toolsCard.ClientRectangle);
        var toolsFlow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Surface };

        void AddGroup(string title, Control[] buttons)
        {
            var lbl = new Label
            {
                Text = title,
                AutoSize = true,
                ForeColor = T.Muted,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Margin = new Padding(0, 6, 0, 4)
            };
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = Surface, Margin = new Padding(0, 0, 0, 6) };
            foreach (var b in buttons)
            {
                b.Margin = new Padding(0, 0, 8, 6);
                row.Controls.Add(b);
            }
            toolsFlow.Controls.Add(lbl);
            toolsFlow.Controls.Add(row);
        }

        AddGroup(L.P("HỌC TẬP & LMS", "LEARNING & LMS"), new Control[] { _lmsBtn, _liveGameBtn, _practiceBtn, _progressBtn, _historyBtn });
        AddGroup(L.P("THƯ VIỆN ĐỀ THI", "EXAM LIBRARY"), new Control[] { _importBtn, _newExamBtn, _editExamBtn, _removeExamBtn });
        AddGroup(L.P("GIÁO VIÊN", "INSTRUCTOR"), new Control[] { _gradeSubBtn, _gradeFolderBtn });
        _toolsCard.Controls.Add(toolsFlow);

        // Stack cards vertically inside scrollable _startPanel
        var stackFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Bg
        };
        stackFlow.Controls.AddRange(new Control[] { _resumeCard, _examCard, _toolsCard });
        _startPanel.Controls.Add(stackFlow);

        // Responsive card width so wrapping & scrolling always behave cleanly
        void SyncWidths()
        {
            int w = Math.Max(360, _startPanel.ClientSize.Width - 44);
            stackFlow.MaximumSize = new Size(w, 0);
            foreach (Control card in new Control[] { _resumeCard, _examCard, _toolsCard })
                card.MinimumSize = new Size(w, 0);
            foreach (Control inner in new Control[] { resumeFlow, examFlow, toolsFlow })
                inner.MaximumSize = new Size(Math.Max(320, w - 34), 0);
            _examList.Width = Math.Clamp(w - 320, 240, 460);
        }
        _startPanel.Resize += (s, e) => SyncWidths();
        SyncWidths();
    }

    void StyleLanguageButtons()
    {
        bool en = Loc.English;
        _homeLangViBtn.BackColor = !en ? Accent : SurfaceAlt;
        _homeLangViBtn.ForeColor = !en ? TextOn(Accent) : Ink;
        _homeLangEnBtn.BackColor = en ? Accent : SurfaceAlt;
        _homeLangEnBtn.ForeColor = en ? TextOn(Accent) : Ink;
    }

    void DrawCardBorder(Graphics g, Rectangle r)
    {
        using var pen = new Pen(BorderCol, 1f);
        g.DrawRectangle(pen, 0, 0, Math.Max(0, r.Width - 1), Math.Max(0, r.Height - 1));
    }

    static string FontSizeLabel() => (_fontIndex % FontSizes.Length) switch { 0 => "S", 1 => "M", _ => "L" };

    public void EnterLiveMode()
    {
        if (_liveControl != null) return;
        _tick.Stop();
        foreach (Control c in Controls) c.Visible = false;
        _liveControl = new LivePaneControl(ExitLiveMode) { Dock = DockStyle.Fill };
        Controls.Add(_liveControl);
        _liveControl.BringToFront();
        PaneHost.DockRight(380);
    }

    void ExitLiveMode()
    {
        if (_liveControl != null)
        {
            Controls.Remove(_liveControl);
            _liveControl.Dispose();
            _liveControl = null;
        }
        PaneHost.DockBottom(_compactMode ? 170 : 300);
        _bar.Visible = true;
        _barDivider.Visible = true;
        Render();
    }

    // ---------- Dựng control sạch đẹp ----------
    static Button HeaderPill(string text, Action onClick)
    {
        var b = new Button
        {
            Text = text,
            UseMnemonic = false,
            FlatStyle = FlatStyle.Flat,
            ForeColor = TextOn(HeaderBg),
            BackColor = HeaderBg,
            Font = new Font("Segoe UI", 9f, FontStyle.Regular),
            AutoSize = true,
            Height = 30,
            Cursor = Cursors.Hand,
            Margin = new Padding(2, 2, 2, 2),
            Padding = new Padding(8, 2, 8, 2)
        };
        b.FlatAppearance.BorderSize = 1;
        b.FlatAppearance.BorderColor = BorderCol;
        b.FlatAppearance.MouseOverBackColor = HeaderHover;
        b.Click += (s, e) => onClick();
        return b;
    }

    static Button HeaderAccentPill(string text, Action onClick)
    {
        var b = HeaderPill(text, onClick);
        b.BackColor = Accent;
        b.ForeColor = TextOn(Accent);
        b.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = T.AccentHover;
        return b;
    }

    static Button PrimaryBtn(string text, Action onClick)
    {
        var b = new Button
        {
            Text = text,
            UseMnemonic = false,
            FlatStyle = FlatStyle.Flat,
            BackColor = Accent,
            ForeColor = TextOn(Accent),
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            AutoSize = true,
            MinimumSize = new Size(140, 34),
            Cursor = Cursors.Hand,
            Padding = new Padding(14, 5, 14, 5)
        };
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = T.AccentHover;
        b.Click += (s, e) => onClick();
        return b;
    }

    static Button ColoredBtn(string text, Color back, Action onClick)
    {
        var b = new Button
        {
            Text = text,
            UseMnemonic = false,
            FlatStyle = FlatStyle.Flat,
            BackColor = back,
            ForeColor = TextOn(back),
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            AutoSize = true,
            MinimumSize = new Size(116, 30),
            Cursor = Cursors.Hand,
            Padding = new Padding(10, 3, 10, 3)
        };
        b.FlatAppearance.BorderSize = 0;
        b.Click += (s, e) => onClick();
        return b;
    }

    static Button SoftBtn(string text, Action onClick)
    {
        var b = new Button
        {
            Text = text,
            UseMnemonic = false,
            FlatStyle = FlatStyle.Flat,
            BackColor = SurfaceAlt,
            ForeColor = Ink,
            Font = new Font("Segoe UI", 9.5f),
            AutoSize = true,
            MinimumSize = new Size(96, 30),
            Cursor = Cursors.Hand,
            Padding = new Padding(10, 3, 10, 3)
        };
        b.FlatAppearance.BorderSize = 1;
        b.FlatAppearance.BorderColor = BorderCol;
        b.FlatAppearance.MouseOverBackColor = HeaderHover;
        b.Click += (s, e) => onClick();
        return b;
    }

    static Button Flat(string text, Color back, Action onClick)
    {
        var b = new Button
        {
            Text = text,
            UseMnemonic = false,
            FlatStyle = FlatStyle.Flat,
            ForeColor = TextOn(back),
            BackColor = back,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            AutoSize = true,
            MinimumSize = new Size(106, 30),
            Cursor = Cursors.Hand,
            Margin = new Padding(3, 0, 3, 0),
            Padding = new Padding(10, 2, 10, 2)
        };
        b.FlatAppearance.BorderSize = 0;
        b.Click += (s, e) => onClick();
        return b;
    }

    static Button MakeTab(string text, bool active, Action onClick)
    {
        var b = Flat(text, active ? TabActive : TabDark, onClick);
        b.ForeColor = TextOn(b.BackColor);
        b.MinimumSize = new Size(76, 30);
        return b;
    }

    static void CenterIn(Control host, Control inner, int top)
    {
        void Do() => inner.Location = new Point(Math.Max(0, (host.ClientSize.Width - inner.Width) / 2), top);
        host.Resize += (s, e) => Do();
        inner.SizeChanged += (s, e) => Do();
        Do();
    }

    // ---------- Thư viện đề ----------
    void LoadExamList(string? select = null)
    {
        var keep = select ?? (_examList.SelectedItem as ExamItem)?.FilePath;
        _allExams = ExamLibrary.List(Session.ExamsDir()).Select(e => new ExamItem
        {
            FilePath = e.FilePath,
            Title = e.Title,
            BuiltIn = e.BuiltIn,
            Registered = e.Registered,
            InDefaultDir = e.InDefaultDir
        }).ToList();
        ApplyExamFilter(keep);
    }

    void ApplyExamFilter(string? keepPath = null)
    {
        var keep = keepPath ?? (_examList.SelectedItem as ExamItem)?.FilePath;
        var q = (_examSearch.Text ?? "").Trim();
        _examList.Items.Clear();
        int selIndex = -1;
        foreach (var e in _allExams)
        {
            if (q.Length > 0 && !e.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                && !Path.GetFileNameWithoutExtension(e.FilePath).Contains(q, StringComparison.OrdinalIgnoreCase))
                continue;
            int i = _examList.Items.Add(e);
            if (keep != null && ExamLibrary.SamePath(e.FilePath, keep)) selIndex = i;
        }
        if (_examList.Items.Count > 0) _examList.SelectedIndex = selIndex >= 0 ? selIndex : 0;
        _startBtn.Enabled = _examList.Items.Count > 0;
        UpdateInfo();
    }

    void UpdateInfo()
    {
        if (_examList.SelectedItem is not ExamItem it)
        {
            _info.Text = _allExams.Count == 0
                ? L.T("Chưa có đề nào. Dùng \"Nhập đề…\" hoặc \"Tạo đề mới…\".")
                : L.P("Không có đề phù hợp với từ khóa tìm kiếm.", "No exams match your search.");
            return;
        }
        try
        {
            var ex = Exam.Load(it.FilePath);
            int tasks = ex.Projects.Sum(p => p.Tasks.Count);
            _info.Text = $"{ex.Projects.Count} {(ex.Projects.Count == 1 ? "project" : "projects")}  ·  {tasks} {(tasks == 1 ? "task" : "tasks")}  ·  {ex.DurationMinutes} {L.P("phút", "min")}";
        }
        catch { _info.Text = ""; }
    }

    void ShowHistory()
    {
        try { new HistoryForm().Show(); }
        catch (Exception ex) { ShowError(ex, L.T("lỗi mở lịch sử")); }
    }

    void SaveReport()
    {
        if (_report == null) return;
        using var sd = new SaveFileDialog
        {
            Title = L.T("Lưu báo cáo kết quả"),
            Filter = L.T("Văn bản (*.txt)|*.txt"),
            DefaultExt = "txt",
            FileName = $"bao-cao-{DateTime.Now:yyyyMMdd-HHmm}.txt",
            OverwritePrompt = true
        };
        if (sd.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            File.WriteAllText(sd.FileName, _report.Replace("**", "").Replace("\n", "\r\n"), new UTF8Encoding(true));
            MessageBox.Show(L.T("Đã lưu báo cáo:\n") + sd.FileName, L.T("Báo cáo"));
        }
        catch (Exception ex) { ShowError(ex, L.T("lỗi khi lưu báo cáo")); }
    }

    void GoHome()
    {
        _report = null;
        Render();
    }

    void ImportExam()
    {
        var path = ExamImporter.Run(this);
        if (path == null) return;
        LoadExamList(path);
        MessageBox.Show(L.T("Đã nhập đề:\n") + path + L.T("\n\nĐề đã được chọn sẵn trong danh sách."), L.T("Nhập đề"));
    }

    void NewExam() => OpenBuilder(null);

    void EditExam()
    {
        if (_examList.SelectedItem is not ExamItem item)
        {
            MessageBox.Show(L.T("Chọn một đề trong danh sách trước."), L.T("Sửa đề"));
            return;
        }
        OpenBuilder(item.FilePath);
    }

    void OpenBuilder(string? path)
    {
        try
        {
            var f = new BuilderForm(path);
            f.Saved += p => { if (!IsDisposed) LoadExamList(p); };
            f.Show();
        }
        catch (Exception ex) { ShowError(ex, L.T("lỗi mở Exam Builder")); }
    }

    void RemoveExam()
    {
        if (_examList.SelectedItem is not ExamItem item)
        {
            MessageBox.Show(L.T("Chọn một đề trong danh sách trước."), L.T("Xóa đề"));
            return;
        }
        if (item.BuiltIn)
        {
            MessageBox.Show(L.T("Đề mẫu đi kèm add-in không xóa được. Bạn có thể tạo bản sao bằng \"Sửa đề đã chọn\" rồi \"Lưu thành\"."), L.T("Xóa đề"));
            return;
        }
        try
        {
            if (item.InDefaultDir)
            {
                if (MessageBox.Show(L.P($"Xóa đề \"{item.Title}\" cùng các file mẫu .xlsx của nó khỏi ổ đĩa?\n{item.FilePath}",
                            $"Delete exam \"{item.Title}\" and its .xlsx template files from disk?\n{item.FilePath}"),
                        L.T("Xóa đề"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                ExamLibrary.DeleteExamFiles(item.FilePath);
            }
            else
            {
                if (MessageBox.Show(L.P($"Gỡ đề \"{item.Title}\" khỏi danh sách? (File đề vẫn được giữ nguyên tại nơi lưu.)",
                            $"Remove \"{item.Title}\" from the list? (The file remains on disk.)"),
                        L.T("Gỡ đề"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                ExamLibrary.RemoveFile(item.FilePath);
            }
            LoadExamList();
        }
        catch (Exception ex) { ShowError(ex, L.T("lỗi khi xóa đề")); }
    }

    void ApplyFont()
    {
        var size = FontSizes[_fontIndex % FontSizes.Length];
        _fontReg = new Font("Segoe UI", size);
        _fontBold = new Font("Segoe UI", size, FontStyle.Bold);
        _text.Font = _fontReg;
    }

    void SetText(string markup)
    {
        _text.SuspendLayout();
        _text.Clear();
        var parts = markup.Replace("\r\n", "\n").Split("**");
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0) continue;
            _text.SelectionStart = _text.TextLength;
            _text.SelectionLength = 0;
            _text.SelectionFont = i % 2 == 1 ? _fontBold : _fontReg;
            _text.SelectedText = parts[i];
        }
        _text.SelectionStart = 0;
        _text.ScrollToCaret();
        _text.ResumeLayout();
    }

    static void ShowError(Exception ex, string title) => MessageBox.Show(ex.ToString(), "Excel Practice - " + title);

    static void RunLater(Action a) =>
        ExcelAsyncUtil.QueueAsMacro(() =>
        {
            try { a(); }
            catch (Exception ex) { ShowError(ex, L.T("lỗi")); }
        });

    // ---------- Hiển thị ----------
    void Render()
    {
        bool active = _s != null;
        _startPanel.Visible = !active && _report == null;
        _reportRow.Visible = !active && _report != null;
        _textHost.Visible = active || _report != null;
        _tabsHost.Visible = active;
        _btnRow.Visible = active && !_compactMode;
        _summaryNav.Visible = active && _mode == Mode.Summary;
        _brandLabel.Visible = !active;
        _projLabel.Visible = active;
        _timer.Visible = active;
        _compactBtn.Visible = active;
        foreach (var b in new[] { _summaryBtn, _restartBtn, _saveBtn, _gradeBtn }) b.Visible = active;
        _startBtn.Enabled = _examList.Items.Count > 0;

        if (_s == null)
        {
            _projLabel.Text = "";
            if (_report != null) SetText(_report);
            else UpdateResumeBanner();
            return;
        }

        int doneCount = _s.Project.Tasks.Count(t => _s.Completed.Contains(t.Id));
        _projLabel.Text = $"Project {_s.ProjectIndex + 1} / {_s.Exam.Projects.Count}   ·   {L.P("Hoàn thành", "Completed")} {doneCount}/{_s.Project.Tasks.Count}";
        RebuildTabs();
        if (_mode == Mode.Summary) RebuildSummaryNav();

        bool locked = _s.IsLocked;
        bool lastProject = _s.ProjectIndex == _s.Exam.Projects.Count - 1;
        _helpBtn.Visible = !_s.TestMode;
        _restartBtn.Visible = !locked;
        _saveBtn.Visible = !locked;
        _gradeBtn.Visible = !locked;
        _completeBtn.Enabled = !locked;
        _reviewBtn.Enabled = !locked;
        _projBtn.Text = lastProject ? L.P("Kết thúc bài", "Finish Exam") : L.P("Project tiếp", "Next Project");

        var task = _s.CurrentTask;
        _completeBtn.Text = task != null && _s.Completed.Contains(task.Id)
            ? L.P("Đã xong ✓", "Completed ✓")
            : L.P("Đánh dấu xong", "Mark Completed");
        _reviewBtn.Text = task != null && _s.Flagged.Contains(task.Id)
            ? L.P("Xem lại ★", "Flagged ★")
            : L.P("Cần xem lại", "Mark for review");

        switch (_mode)
        {
            case Mode.Overview: SetText(OverviewText()); break;
            case Mode.Task: SetText(task?.TextL() ?? ""); break;
            case Mode.Summary: SetText(SummaryText()); break;
            case Mode.Result: SetText(_resultText); break;
        }
        UpdateTimer();
        _s.SaveState();
    }

    void RebuildTabs()
    {
        if (_s == null) return;
        _tabs.SuspendLayout();
        _tabs.Controls.Clear();
        _tabs.Controls.Add(MakeTab(L.P("Tổng quan", "Overview"), _mode == Mode.Overview, () => SelectTab(-1)));
        for (int i = 0; i < _s.Project.Tasks.Count; i++)
        {
            int idx = i;
            var task = _s.Project.Tasks[i];
            var label = $"Task {i + 1}";
            if (_s.Completed.Contains(task.Id)) label += " ✓";
            if (_s.Flagged.Contains(task.Id)) label += " ★";
            _tabs.Controls.Add(MakeTab(label, _mode == Mode.Task && _s.TaskIndex == i, () => SelectTab(idx)));
        }
        _tabs.ResumeLayout(true);
    }

    void RebuildSummaryNav()
    {
        if (_s == null) return;
        var s = _s;
        _summaryNav.Controls.Clear();
        _summaryNav.Controls.Add(new Label { Text = L.P("Chuyển tới:", "Go to:"), AutoSize = true, ForeColor = Ink, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Margin = new Padding(0, 7, 8, 0) });
        for (int i = 0; i < s.Exam.Projects.Count; i++)
        {
            int target = i;
            var b = Flat($"Project {i + 1}", i == s.ProjectIndex ? TabActive : TabDark, () => GoToProject(target));
            b.ForeColor = TextOn(b.BackColor);
            b.Enabled = i == s.ProjectIndex || !(s.Locking && s.Results[i] != null);
            _summaryNav.Controls.Add(b);
        }
        var fin = Flat(L.P("Kết thúc bài", "Finish Exam"), Accent, FinishExam);
        fin.Margin = new Padding(20, 0, 2, 0);
        _summaryNav.Controls.Add(fin);
    }

    void SelectTab(int idx)
    {
        if (_s == null) return;
        _s.TaskIndex = idx;
        _mode = idx < 0 ? Mode.Overview : Mode.Task;
        Render();
    }

    string OverviewText()
    {
        var p = _s!.Project;
        return $"**{p.TitleL()}**\n\n{p.OverviewL()}\n\n" +
               L.P($"Project này có {p.Tasks.Count} task. Chọn tab Task ở trên hoặc bấm Câu tiếp để xem đề bài. Khi làm xong, chọn Chấm điểm.",
                   $"This project has {p.Tasks.Count} task(s). Select a task tab above, or use Next Task, to see its instructions. When you are finished, select Grade Project.");
    }

    string SummaryText()
    {
        var s = _s!;
        var sb = new StringBuilder();
        var left = s.Remaining < TimeSpan.Zero ? TimeSpan.Zero : s.Remaining;
        if (s.Assignment)
        {
            var spent = TimeSpan.FromSeconds(s.ActiveSeconds);
            sb.AppendLine(L.P($"Chế độ: Bài tập ({s.Student.Name} - {s.Student.Id})   -   Thời gian đã làm: {(int)spent.TotalHours:00}:{spent.Minutes:00}:{spent.Seconds:00} (không giới hạn)",
                              $"Mode: Assignment ({s.Student.Name} - {s.Student.Id})   -   Time spent: {(int)spent.TotalHours:00}:{spent.Minutes:00}:{spent.Seconds:00} (no time limit)"));
            sb.AppendLine(L.P("Không gợi ý. Bạn có thể chấm lại nhiều lần; khi xong chọn Kết thúc bài để nộp.",
                              "No hints. You can grade each project as often as you like; when you finish, select Finish Exam to submit."));
        }
        else
            sb.AppendLine(L.P($"Chế độ: {(s.TestMode ? "Thi thử (Test)" : "Luyện tập (Practice)")}   -   Thời gian còn lại: {(int)left.TotalHours:00}:{left.Minutes:00}:{left.Seconds:00}",
                              $"Mode: {(s.TestMode ? "Test" : "Practice")}   -   Time remaining: {(int)left.TotalHours:00}:{left.Minutes:00}:{left.Seconds:00}"));
        sb.AppendLine();
        for (int i = 0; i < s.Exam.Projects.Count; i++)
        {
            var p = s.Exam.Projects[i];
            var r = s.Results[i];
            var status = r == null
                ? L.P("chưa chấm", "not graded yet")
                : L.P($"đã chấm: {r.Earned}/{r.Max} điểm", $"graded: {r.Earned}/{r.Max} points");
            sb.AppendLine($"**Project {i + 1}: {p.TitleL()}** - {status}{(i == s.ProjectIndex ? L.P("   (hiện tại)", "   (current)") : "")}");
            for (int t = 0; t < p.Tasks.Count; t++)
            {
                var id = p.Tasks[t].Id;
                var parts = new List<string>();
                if (s.Completed.Contains(id)) parts.Add(L.P("đã xong", "completed"));
                if (s.Flagged.Contains(id)) parts.Add(L.P("cần xem lại", "marked for review"));
                if (r != null) parts.Add(r.Tasks[t].FullyCorrect ? L.P("đạt", "correct") : L.P("chưa đạt", "incorrect"));
                sb.AppendLine($"    Task {t + 1}: {(parts.Count == 0 ? "-" : string.Join(", ", parts))}");
            }
        }
        return sb.ToString();
    }

    static string TaskLines(ProjectResult r, bool details)
    {
        var sb = new StringBuilder();
        for (int t = 0; t < r.Tasks.Count; t++)
        {
            var tr = r.Tasks[t];
            sb.AppendLine($"Task {t + 1}: {(tr.FullyCorrect ? L.P("đạt", "correct") : L.P("chưa đạt", "incorrect"))}  ({tr.Earned}/{tr.Max})");
            if (!details) continue;
            foreach (var c in tr.Checks.Where(c => !c.Passed))
            {
                var hint = c.Def.Hint != null ? $"  ({L.P("Gợi ý", "Hint")}: {c.Def.Hint})" : "";
                sb.AppendLine($"    - {c.Message}{hint}");
            }
        }
        return sb.ToString();
    }

    // ---------- Timer ----------
    void UpdateTimer()
    {
        if (!ReferenceEquals(_current, this)) { _tick.Stop(); return; }
        if (_s == null) { _timer.Text = ""; return; }
        _s.AccumulateTime(_mode == Mode.Task);
        if (_s.TestMode && !_s.Assignment)
        {
            if (IsOurAppFocused())
            {
                _unfocusedSince = null;
                _focusCountedThisBlur = false;
            }
            else
            {
                _unfocusedSince ??= DateTime.Now;
                var sec = (int)(DateTime.Now - _unfocusedSince.Value).TotalSeconds;
                if (sec >= 3 && !_focusCountedThisBlur)
                {
                    _focusCountedThisBlur = true;
                    _s.RecordFocusLoss(sec);
                }
            }
        }
        if ((DateTime.Now - _lastAuto).TotalSeconds >= 30) { _lastAuto = DateTime.Now; _s.Autosave(); }
        if (_s.Assignment)
        {
            var spent = TimeSpan.FromSeconds(_s.ActiveSeconds);
            _timer.Text = $"{(int)spent.TotalHours:00}:{spent.Minutes:00}:{spent.Seconds:00}";
            return;
        }
        var left = _s.Remaining;
        if (left <= TimeSpan.Zero)
        {
            _tick.Stop();
            _timer.Text = "00:00:00";
            DoFinish(auto: true);
            return;
        }
        _timer.Text = $"{(int)left.TotalHours:00}:{left.Minutes:00}:{left.Seconds:00}";
    }

    // ---------- Hành động ----------
    void Start()
    {
        if (_examList.SelectedItem is not ExamItem item)
        {
            MessageBox.Show(L.T("Chưa có đề để chọn."), "Excel Practice");
            return;
        }
        if (SessionState.Exists && MessageBox.Show(L.P("Đang có một bài thi làm dở. Bắt đầu bài mới sẽ thay thế bài dở đó. Tiếp tục?", "There is an unfinished exam. Starting a new one will replace it. Continue?"),
                "Excel Practice", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        try
        {
            _tick.Stop();
            _report = null;
            StudentInfo? student = null;
            if (_modeAssignment.Checked || _modeTest.Checked)
            {
                var formTitle = _modeTest.Checked
                    ? L.P("Thông tin thí sinh (bắt buộc trước khi thi)", "Exam candidate details (required)")
                    : L.P("Thông tin người làm bài tập", "Assignment - your details");
                using var sf = new StudentForm(ExamLibrary.GetStudent(), formTitle);
                if (sf.ShowDialog(this) != DialogResult.OK) return;
                student = sf.Result;
                ExamLibrary.SetStudent(student);
            }
            var s = new Session(item.FilePath, _modeTest.Checked, _modeAssignment.Checked, student);
            if (_modeTest.Checked && !_modeAssignment.Checked && !LmsFlow.TryStartExamOnServer(s, this))
            {
                SessionState.Delete();
                return;
            }
            Session.Active = s;
            RunLater(() => PaneHost.Show());
        }
        catch (Exception ex) { ShowError(ex, L.T("lỗi")); }
    }

    void GoToProject(int target)
    {
        if (_s == null) return;
        var s = _s;
        if (target == s.ProjectIndex) return;
        if (s.Locking && s.Results[target] != null)
        {
            MessageBox.Show(L.T("Project này đã được chấm; trong chế độ Test không thể quay lại."), "Test mode");
            return;
        }
        RunLater(() =>
        {
            var old = s.SwitchTo(target, false);
            PaneHost.Show();
            Session.CloseWorkbook(old);
        });
    }

    void NextProject()
    {
        if (_s == null) return;
        var s = _s;
        if (s.ProjectIndex == s.Exam.Projects.Count - 1) { FinishExam(); return; }
        if (s.Locking && s.Results[s.ProjectIndex] == null &&
            MessageBox.Show(L.T("Project này chưa được chấm. Sang project tiếp theo? (Project sẽ được chấm khi kết thúc bài thi.)"),
                "Next Project", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        GoToProject(s.ProjectIndex + 1);
    }

    void RestartProject()
    {
        if (_s == null || _s.IsLocked) return;
        var s = _s;
        if (MessageBox.Show(L.T("Làm lại project này từ đầu? Mọi thay đổi trong project hiện tại sẽ bị bỏ."),
                "Restart Project", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        RunLater(() =>
        {
            var old = s.SwitchTo(s.ProjectIndex, true);
            PaneHost.Show();
            Session.CloseWorkbook(old);
        });
    }

    void SaveProject()
    {
        if (_s == null) return;
        try { MessageBox.Show(_s.SaveProject(), "Save Project"); }
        catch (Exception ex) { ShowError(ex, L.T("lỗi khi lưu")); }
    }

    void ShowSummary()
    {
        if (_s == null) return;
        _mode = Mode.Summary;
        Render();
    }

    void StepTask(int d)
    {
        if (_s == null) return;
        int cur = _mode == Mode.Overview ? -1 : _s.TaskIndex;
        int idx = Math.Clamp(cur + d, -1, _s.Project.Tasks.Count - 1);
        SelectTab(idx);
    }

    void ToggleCompleted()
    {
        var task = _s?.CurrentTask;
        if (_s == null || task == null) return;
        if (!_s.Completed.Add(task.Id)) _s.Completed.Remove(task.Id);
        Render();
    }

    void ToggleReview()
    {
        var task = _s?.CurrentTask;
        if (_s == null || task == null) return;
        if (!_s.Flagged.Add(task.Id)) _s.Flagged.Remove(task.Id);
        Render();
    }

    void ShowHelpMenu() => _helpMenu.Show(_helpBtn, new Point(0, -_helpMenu.PreferredSize.Height));

    static string FirstStep(string? solution)
    {
        var line = (solution ?? "").Replace("\r", "").Split('\n').Select(x => x.Trim()).FirstOrDefault(x => x.Length > 0) ?? "";
        return line.Length == 0 ? "" : L.P("Bước đầu: ", "First step: ") + line;
    }

    void ShowHintLevel(int level)
    {
        if (_s == null || _s.TestMode) return;
        var task = _s.CurrentTask;
        if (task == null || _mode != Mode.Task)
        {
            MessageBox.Show(L.T("Hãy chọn một tab Task trước."), "Hint");
            return;
        }
        var hints = task.HintsL();
        string text;
        if (level == 1)
            text = hints is { Count: > 0 } ? hints[0]
                 : task.Checks.Select(c => c.Hint).FirstOrDefault(h => !string.IsNullOrWhiteSpace(h))
                   ?? L.P("Xác định lệnh nằm ở tab nào trên Ribbon (Home, Insert, Data, Page Layout...).", "Work out which Ribbon tab holds the command (Home, Insert, Data, Page Layout...).");
        else
            text = hints is { Count: > 1 } ? hints[1] : FirstStep(task.SolutionL());
        if (string.IsNullOrWhiteSpace(text)) text = L.T("Không có gợi ý cho mục này.");
        _s.UseHint(task.Id);
        SetText(task.TextL() + "\n\n**" + L.P($"Gợi ý mức {level}", $"Hint level {level}") + "**\n" + text);
    }

    void ShowSolution()
    {
        if (_s == null || _s.TestMode) return;
        var task = _s.CurrentTask;
        if (task == null || _mode != Mode.Task)
        {
            MessageBox.Show(L.T("Hãy chọn một tab Task trước."), "Show solution");
            return;
        }
        var sol = string.IsNullOrWhiteSpace(task.SolutionL()) ? L.T("Chưa có lời giải cho task này.") : task.SolutionL();
        _s.UseHint(task.Id);
        SetText(task.TextL() + "\n\n**Solution**\n" + sol);
    }

    void ShowMeHow()
    {
        if (_s == null || _s.TestMode) return;
        var task = _s.CurrentTask;
        if (task == null || _mode != Mode.Task) { MessageBox.Show(L.T("Hãy chọn một tab Task trước."), "Show me how"); return; }
        if (task.Media == null || task.Media.Count == 0)
        {
            MessageBox.Show(L.P("Task này chưa có ảnh/GIF minh họa. Người ra đề có thể thêm ở Exam Builder (ô Media).", "This task has no pictures/GIFs yet. The exam author can add them in Exam Builder (Media box)."), "Show me how");
            return;
        }
        _s.UseHint(task.Id);
        try { new MediaForm(task.Media).Show(); }
        catch (Exception ex) { ShowError(ex, "Show me how"); }
    }

    void UpdateResumeBanner()
    {
        var st = SessionState.Exists ? SessionState.Load() : null;
        bool has = st != null;
        _resumeCard.Visible = has;
        if (st != null)
        {
            var left = TimeSpan.FromSeconds(st.RemainingSeconds).ToString(@"hh\:mm\:ss");
            _resumeInfo.Text = st.Assignment
                ? L.P($"Bài tập đang làm dở: {st.Title} (đã làm {TimeSpan.FromSeconds(st.ActiveSeconds):hh\\:mm\\:ss}, lưu lúc {st.Saved:dd/MM HH:mm})",
                      $"Unfinished assignment: {st.Title} ({TimeSpan.FromSeconds(st.ActiveSeconds):hh\\:mm\\:ss} spent, saved {st.Saved:dd/MM HH:mm})")
                : L.P($"Bài thi đang làm dở: {st.Title} (còn {left}, lưu lúc {st.Saved:dd/MM HH:mm})",
                      $"Unfinished exam: {st.Title} ({left} left, saved {st.Saved:dd/MM HH:mm})");
        }
    }

    void ResumeExam()
    {
        try
        {
            var st = SessionState.Load();
            if (st == null) { UpdateResumeBanner(); return; }
            _tick.Stop();
            _report = null;
            Session.Active = Session.Resume(st);
            RunLater(() => PaneHost.Show());
        }
        catch (Exception ex) { ShowError(ex, L.P("không khôi phục được bài thi", "could not resume the exam")); }
    }

    void DiscardResume()
    {
        if (MessageBox.Show(L.P("Bỏ bài thi đang làm dở? Không thể hoàn tác.", "Discard the unfinished exam? This cannot be undone."), "Excel Practice",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        SessionState.Delete();
        Render();
    }

    void PracticeByTopic()
    {
        using var f = new PracticeForm();
        if (f.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var (exam, n) = PracticeComposer.Build(f.Config);
            if (exam == null) { MessageBox.Show(L.P("Không có task nào phù hợp.", "No matching tasks."), "Excel Practice"); return; }
            if (SessionState.Exists && MessageBox.Show(L.P("Đang có một bài thi làm dở. Bắt đầu buổi ôn tập sẽ thay thế nó. Tiếp tục?", "There is an unfinished exam. Starting a practice session will replace it. Continue?"),
                    "Excel Practice", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            _tick.Stop();
            _report = null;
            Session.Active = new Session(exam, Session.ExamsDir(), testMode: false);
            RunLater(() => PaneHost.Show());
        }
        catch (Exception ex) { ShowError(ex, L.T("lỗi")); }
    }

    void ShowProgress()
    {
        try { new ProgressForm().Show(); }
        catch (Exception ex) { ShowError(ex, L.P("lỗi mở bảng tiến bộ", "error opening the progress dashboard")); }
    }

    void ExportReport()
    {
        if (_lastData == null) { SaveReport(); return; }
        using var sd = new SaveFileDialog
        {
            Title = L.T("Lưu báo cáo kết quả"),
            Filter = "HTML (*.html)|*.html|Excel (*.xlsx)|*.xlsx|PDF (*.pdf)|*.pdf|Text (*.txt)|*.txt",
            DefaultExt = "html",
            AddExtension = true,
            FileName = $"report-{DateTime.Now:yyyyMMdd-HHmm}",
            OverwritePrompt = true
        };
        if (sd.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            switch (Path.GetExtension(sd.FileName).ToLowerInvariant())
            {
                case ".xlsx": ReportWriter.WriteXlsx(sd.FileName, _lastData); break;
                case ".pdf": ReportWriter.WritePdf(sd.FileName, _lastData); break;
                case ".txt": File.WriteAllText(sd.FileName, _lastData.Plain(), new UTF8Encoding(true)); break;
                default: ReportWriter.WriteHtml(sd.FileName, _lastData); break;
            }
            MessageBox.Show(L.T("Đã lưu báo cáo:\n") + sd.FileName, L.T("Báo cáo"));
        }
        catch (Exception ex) { ShowError(ex, L.T("lỗi khi lưu báo cáo")); }
    }

    void ToggleLanguage() => SetLanguage(Loc.English ? "vi" : "en");

    void SetLanguage(string lang)
    {
        if (string.Equals(Loc.Lang, lang, StringComparison.OrdinalIgnoreCase)) return;
        _pendingSelectPath = (_examList.SelectedItem as ExamItem)?.FilePath;
        ExamLibrary.SetLanguage(lang);
        RunLater(() => PaneHost.Show());
    }

    void ToggleCompact()
    {
        _compactMode = !_compactMode;
        PaneHost.SetHeight(_compactMode ? 170 : 300);
        _compactBtn.Text = _compactMode ? L.P("Mở rộng", "Expand") : L.P("Thu gọn", "Compact");
        Render();
    }

    public static void Hot(string cmd)
    {
        var p = _current;
        if (p == null || p._s == null) return;
        switch (cmd)
        {
            case "next": p.StepTask(+1); break;
            case "prev": p.StepTask(-1); break;
            case "grade": p.GradeProject(); break;
            case "compact": p.ToggleCompact(); break;
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_s != null)
        {
            if (keyData == (Keys.Control | Keys.Right)) { StepTask(+1); return true; }
            if (keyData == (Keys.Control | Keys.Left)) { StepTask(-1); return true; }
            if (keyData == (Keys.Control | Keys.Enter)) { GradeProject(); return true; }
            if (keyData == (Keys.Control | Keys.M)) { ToggleCompact(); return true; }
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    void ShowInstructions() =>
        MessageBox.Show(
            L.T("Làm bài trực tiếp trong Excel ở phía trên.\n\n") +
            L.T("- Overview / Task n, Previous / Next Task: xem đề.\n") +
            L.T("- Mark Completed, Mark for review: đánh dấu task (hiện trên tab).\n") +
            L.T("- Grade Project: chấm project hiện tại. Next Project: sang project kế (project cuối: Finish Exam).\n") +
            L.T("- Summary: xem tổng quan, chuyển project, Finish Exam.\n") +
            L.T("- AA: đổi cỡ chữ.\n\n") +
            L.T("Chế độ Practice: có Help (hint, solution, kiểm tra task), được chấm lại và làm lại project.\n") +
            L.T("Chế độ Test: không có Help; sau khi Grade Project thì project bị khoá, không làm hay chấm lại được."),
            L.T("Hướng dẫn"));

    void CycleFont()
    {
        _fontIndex = (_fontIndex + 1) % FontSizes.Length;
        _fontBtn.Text = $"{L.P("Cỡ chữ", "Text")}: {FontSizeLabel()}";
        ApplyFont();
        if (_s != null || _report != null) Render();
    }

    void CheckTask()
    {
        if (_s == null || _s.TestMode) return;
        if (_s.CurrentTask == null || _mode != Mode.Task)
        {
            MessageBox.Show(L.T("Hãy chọn một tab Task trước."), "Check this task");
            return;
        }
        try
        {
            var r = _s.GradeCurrentTask();
            var sb = new StringBuilder();
            sb.AppendLine(_s.CurrentTask.TextL());
            sb.AppendLine();
            if (r.FullyCorrect) sb.AppendLine(L.P("Đạt - task này đã hoàn thành.", "Correct - this task is complete."));
            else
            {
                sb.AppendLine(L.P($"Chưa đạt - đáp ứng {r.Checks.Count(c => c.Passed)}/{r.Checks.Count} tiêu chí:",
                                  $"Not yet - {r.Checks.Count(c => c.Passed)} of {r.Checks.Count} requirements met:"));
                foreach (var c in r.Checks.Where(c => !c.Passed))
                {
                    var hint = c.Def.Hint != null ? $"  ({L.P("Gợi ý", "Hint")}: {c.Def.Hint})" : "";
                    sb.AppendLine($"  - {c.Message}{hint}");
                }
            }
            SetText(sb.ToString());
        }
        catch (Exception ex) { ShowError(ex, L.T("lỗi khi kiểm tra")); }
    }

    void GradeProject()
    {
        if (_s == null || _s.IsLocked) return;
        var s = _s;
        if (s.Locking && MessageBox.Show(L.T("Sau khi chấm, bạn sẽ không thể sửa hoặc chấm lại project này. Tiếp tục?"),
                "Grade Project", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        try
        {
            var r = s.GradeCurrentProject();
            bool last = s.ProjectIndex == s.Exam.Projects.Count - 1;
            var sb = new StringBuilder();
            sb.AppendLine($"**Project {s.ProjectIndex + 1} {(L.P("đã chấm", "graded"))}: {r.Earned} / {r.Max} {L.P("điểm", "points")}**");
            sb.AppendLine();
            sb.Append(TaskLines(r, details: !s.TestMode));
            sb.AppendLine();
            if (s.Assignment)
                sb.AppendLine(last
                    ? L.P("Bạn có thể tiếp tục sửa và chấm lại, hoặc chọn Kết thúc bài để nộp.", "You can keep working and grade again, or select Finish Exam to submit.")
                    : L.P("Bạn có thể tiếp tục sửa và chấm lại, hoặc sang Project tiếp theo.", "You can keep working and grade again, or select Next Project."));
            else if (s.TestMode)
                sb.AppendLine(L.P("Project này đã được khóa. ", "This project is now locked. ") +
                              (last ? L.P("Chọn Kết thúc bài để xem điểm cuối.", "Select Finish Exam to see your final score.")
                                    : L.P("Chọn Project tiếp để tiếp tục.", "Select Next Project to continue.")));
            else
                sb.AppendLine(last
                    ? L.P("Bạn có thể sửa lại rồi bấm Chấm điểm lần nữa, hoặc chọn Kết thúc bài.", "You can fix the project and select Grade Project again, or select Finish Exam.")
                    : L.P("Bạn có thể sửa lại rồi bấm Chấm điểm lần nữa, hoặc sang Project tiếp.", "You can fix the project and select Grade Project again, or select Next Project."));
            _resultText = sb.ToString();
            _mode = Mode.Result;
            Render();
        }
        catch (Exception ex) { ShowError(ex, L.T("lỗi khi chấm")); }
    }

    void FinishExam()
    {
        if (_s == null) return;
        if (MessageBox.Show(_s.Assignment
                ? L.P("Chấm tất cả project, kết thúc và chuẩn bị nộp bài (.zip gồm file output và điểm)?", "Grade all projects, finish and prepare the submission (.zip with your output files and score)?")
                : L.T("Chấm các project chưa chấm và kết thúc bài thi?"), "Finish Exam",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        DoFinish(auto: false);
    }

    void DoFinish(bool auto)
    {
        if (_s == null) return;
        _tick.Stop();
        try
        {
            bool test = _s.TestMode;
            var session = _s;
            _lastSession = _s;
            var r = _s.FinishExam();
            var data = ReportData.Build(session, r);
            _lastData = data;
            var sb = new StringBuilder();
            if (auto) sb.AppendLine(L.P("Đã hết thời gian làm bài.", "Time is up."));
            sb.AppendLine($"**{L.P("ĐIỂM TỔNG KẾT", "FINAL SCORE")}: {r.Score1000} / 1000**   ({r.Earned} / {r.Max} {L.P("điểm", "points")})   -   {(session.Assignment ? "Assignment" : test ? "Test" : "Practice")}");
            sb.AppendLine();
            if (session.GradeErrors.Count > 0)
            {
                sb.AppendLine("**" + L.P("Cảnh báo khi chấm", "Grading warnings") + "**");
                foreach (var w in session.GradeErrors) sb.AppendLine("    ! " + w);
                sb.AppendLine();
            }
            if (data.Objectives.Count > 0 && data.Objectives.Any(o => o.Objective != Reporting.NoObjective))
            {
                sb.AppendLine("**" + L.P("Theo nhóm kỹ năng", "By skill") + "**");
                foreach (var o in data.Objectives) sb.AppendLine($"    {o.Percent,3:0}%   {o.Objective}   ({o.Correct}/{o.Tasks})");
                if (data.Weak.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("**" + L.P("Nên ôn thêm", "Practice more") + ":** " + string.Join("; ", data.Weak.Select(w => $"{w.Objective} ({w.Percent:0}%)")) +
                                  "   " + L.P("(dùng nút \"Ôn theo chủ đề\" ở màn hình chính)", "(use \"Practice by topic\" on the start screen)"));
                }
                sb.AppendLine();
            }
            for (int i = 0; i < r.Projects.Count; i++)
            {
                var p = r.Projects[i];
                sb.AppendLine($"**Project {i + 1}: {p.Project.TitleL()}** - {p.Earned}/{p.Max}{(p.Graded ? "" : L.T(" (chưa chấm)"))}");
                sb.Append(TaskLines(p, details: !test));
                sb.AppendLine();
            }
            _report = sb.ToString();
            _s = null;
            _submitBtn.Visible = session.Assignment;
            Render();
            if (session.Assignment) RunLater(SubmitAssignment);
            else if (session.TestMode) RunLater(() => LmsFlow.SubmitExamResult(session, this));
        }
        catch (Exception ex) { ShowError(ex, L.T("lỗi khi kết thúc")); }
    }

    void SubmitAssignment()
    {
        var s = _lastSession;
        if (s == null || !s.Assignment || s.LastResult == null)
        {
            MessageBox.Show(L.P("Chỉ nộp được sau khi kết thúc một bài tập.", "You can only submit after finishing an assignment."), "Excel Practice");
            return;
        }
        if (s.Lms != null && !string.IsNullOrWhiteSpace(s.Lms.SubmitUrl)) { LmsFlow.Submit(s, this); return; }
        using var sd = new SaveFileDialog
        {
            Title = L.P("Lưu gói nộp bài", "Save the submission package"),
            Filter = "ZIP (*.zip)|*.zip", DefaultExt = "zip", AddExtension = true, OverwritePrompt = true,
            FileName = $"submission_{ExamLibrary.Sanitize(s.Student.Id)}_{ExamLibrary.Sanitize(s.Exam.Id)}_{DateTime.Now:yyyyMMdd-HHmm}.zip"
        };
        if (sd.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            s.ExportSubmission(sd.FileName);
            MessageBox.Show(L.P($"Đã tạo gói nộp bài:\n{sd.FileName}\n\nĐiểm: {s.LastResult.Score1000} / 1000. Hãy nộp file .zip này cho giáo viên.",
                                $"Submission created:\n{sd.FileName}\n\nScore: {s.LastResult.Score1000} / 1000. Hand this .zip file in to your teacher."), "Excel Practice");
        }
        catch (Exception ex) { ShowError(ex, L.P("lỗi khi tạo gói nộp bài", "error creating the submission")); }
    }

    void OpenLms()
    {
        try { new LmsForm().Show(); }
        catch (Exception ex) { ShowError(ex, L.P("lỗi mở LMS", "error opening the LMS")); }
    }

    void GradeFolder()
    {
        using var fb = new FolderBrowserDialog { Description = L.P("Chọn thư mục chứa các bài nộp (.zip)", "Choose the folder with the submissions (.zip)") };
        if (fb.ShowDialog(this) != DialogResult.OK) return;
        using var sd = new SaveFileDialog { Title = L.P("Lưu kết quả CSV", "Save results CSV"), Filter = "CSV (*.csv)|*.csv", FileName = "ket-qua.csv", DefaultExt = "csv", AddExtension = true };
        if (sd.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            Cursor = Cursors.WaitCursor;
            var cache = new Dictionary<string, Exam?>();
            foreach (var e in ExamLibrary.List(Session.ExamsDir())) { try { var ex = Exam.Load(e.FilePath); cache[ex.Id] = ex; } catch { } }
            var rows = SubmissionBatch.GradeFolder(fb.SelectedPath, id => cache.TryGetValue(id, out var x) ? x : null);
            SubmissionBatch.WriteCsv(sd.FileName, rows);
            var board = SubmissionBatch.Leaderboard(rows);
            Cursor = Cursors.Default;
            var sb = new StringBuilder();
            sb.AppendLine(L.P($"Đã chấm {rows.Count} bài nộp. CSV: {sd.FileName}", $"Graded {rows.Count} submissions. CSV: {sd.FileName}")).AppendLine();
            sb.AppendLine(L.P("BẢNG XẾP HẠNG (điểm chấm lại, mỗi học viên lấy bài tốt nhất)", "LEADERBOARD (regraded scores, best attempt per student)"));
            int rk = 0;
            foreach (var r in board) sb.AppendLine($"{++rk,3}.  {r.Regraded,4}   {r.StudentName} ({r.StudentId})   {r.ExamId}");
            var odd = rows.Where(r => r.Error != "" || !r.IntegrityOk || !r.Match).ToList();
            if (odd.Count > 0)
            {
                sb.AppendLine().AppendLine(L.P("CẦN XEM LẠI (lỗi, toàn vẹn hoặc điểm báo khác điểm chấm lại):", "NEEDS A LOOK (errors, integrity, or claimed score differs from the regrade):"));
                foreach (var r in odd) sb.AppendLine($"  - {r.File}: báo {r.Claimed}, chấm lại {r.Regraded}. {r.Error} {r.Integrity}");
            }
            new TextReportForm(L.P("Kết quả chấm thư mục", "Folder grading results"), sb.ToString()).Show(this);
        }
        catch (Exception ex) { Cursor = Cursors.Default; ShowError(ex, L.P("lỗi khi chấm thư mục", "error grading the folder")); }
    }

    void GradeSubmission()
    {
        using var od = new OpenFileDialog { Title = L.P("Chọn gói nộp bài (.zip)", "Choose a submission (.zip)"), Filter = "ZIP (*.zip)|*.zip", CheckFileExists = true };
        if (od.ShowDialog(this) != DialogResult.OK) return;
        var dir = Path.Combine(Path.GetTempPath(), "submission_" + Guid.NewGuid().ToString("N"));
        try
        {
            var meta = SubmissionPackage.Read(od.FileName, dir, out var issues);
            Exam? exam = null;
            foreach (var e in ExamLibrary.List(Session.ExamsDir()))
            {
                try { var ex = Exam.Load(e.FilePath); if (ex.Id == meta.ExamId) { exam = ex; break; } } catch { }
            }
            if (exam == null)
            {
                using var od2 = new OpenFileDialog { Title = L.P($"Không thấy đề '{meta.ExamId}' trong thư viện - chọn file đề (.json)", $"Exam '{meta.ExamId}' not in the library - choose the exam file (.json)"), Filter = "JSON (*.json)|*.json", CheckFileExists = true };
                if (od2.ShowDialog(this) != DialogResult.OK) return;
                exam = Exam.Load(od2.FileName);
            }
            new TextReportForm(L.P("Chấm bài nộp", "Submission grading") + ": " + meta.Student.Name, SubmissionPackage.Regrade(exam, meta, dir, issues)).Show(this);
        }
        catch (Exception ex) { ShowError(ex, L.P("lỗi khi chấm bài nộp", "error grading the submission")); }
    }
}
