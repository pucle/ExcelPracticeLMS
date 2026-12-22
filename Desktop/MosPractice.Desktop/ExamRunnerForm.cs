using ExamEngine;
using Timer = System.Windows.Forms.Timer;

namespace MosPractice.Desktop;

/// <summary>
/// Unified GMetrix-style docked side-pane for Excel (MO-210), Word (MO-110), and PowerPoint (MO-310).
/// Docks to the right side of the primary display while the real Office app occupies the left side.
/// </summary>
public sealed class ExamRunnerForm : Form
{
    private const int PaneWidth = 420;

    private readonly OfficeComHost _office = new();
    private readonly Timer _clock = new() { Interval = 1000 };
    private readonly string _workRoot;

    private Exam? _exam;
    private string _examBaseDir = "";
    private string _appKind = "excel";
    private string _mode = "training"; // training | testing
    private int _projIdx;
    private int _taskIdx;
    private int _remainingSec;
    private int _elapsedSec;

    private readonly Dictionary<string, string> _projectWorkFiles = new();
    private readonly HashSet<string> _flaggedTasks = new();
    private readonly HashSet<string> _skippedTasks = new();
    private readonly Dictionary<string, TaskResult> _lastTaskResults = new();

    // UI controls
    private Panel _headerPanel = null!;
    private Label _lblBrand = null!;
    private Label _lblExamTitle = null!;
    private Label _lblTimer = null!;
    private ComboBox _cboMode = null!;
    private ComboBox _cboProject = null!;
    private Button _btnOpenExam = null!;
    private Button _btnResetProject = null!;
    private Button _btnPin = null!;
    private Label _lblObjective = null!;
    private Label _lblTaskCounter = null!;
    private RichTextBox _rtbTaskText = null!;
    private RichTextBox _rtbFeedback = null!;
    private Button _btnPrev = null!;
    private Button _btnNext = null!;
    private Button _btnFlag = null!;
    private Button _btnSkip = null!;
    private Button _btnCheckTask = null!;
    private Button _btnHint = null!;
    private Button _btnSolution = null!;
    private Button _btnOverview = null!;
    private Button _btnSubmit = null!;

    public ExamRunnerForm(string? initialExamPath, string initialMode)
    {
        _mode = initialMode == "testing" ? "testing" : "training";
        _workRoot = Path.Combine(Path.GetTempPath(), "MosPracticeDesktop", Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_workRoot);

        Text = "MosPractice Desktop — Luyện thi MOS";
        Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
        BackColor = Color.FromArgb(245, 247, 250);
        FormBorderStyle = FormBorderStyle.SizableToolWindow;
        StartPosition = FormStartPosition.Manual;
        DockRight();

        BuildLayout();
        _clock.Tick += (_, _) => OnClockTick();
        FormClosing += (_, _) =>
        {
            _clock.Stop();
            _office.Dispose();
        };

        if (!string.IsNullOrWhiteSpace(initialExamPath) && File.Exists(initialExamPath))
            LoadExam(initialExamPath);
    }

    private void DockRight()
    {
        var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1440, 900);
        Width = PaneWidth;
        Height = wa.Height;
        Left = wa.Right - PaneWidth;
        Top = wa.Top;
    }

    private Color SubjectAccent() => _appKind switch
    {
        "word" => Color.FromArgb(0x18, 0x5A, 0xBD),
        "powerpoint" => Color.FromArgb(0xC4, 0x3E, 0x1C),
        _ => Color.FromArgb(0x10, 0x7C, 0x41)
    };

    private string SubjectLabel() => _appKind switch
    {
        "word" => "WORD · MO-110",
        "powerpoint" => "POWERPOINT · MO-310",
        _ => "EXCEL · MO-210"
    };

    private void BuildLayout()
    {
        _headerPanel = new Panel { Dock = DockStyle.Top, Height = 92, BackColor = SubjectAccent(), Padding = new Padding(12, 10, 12, 10) };
        _lblBrand = new Label { Text = "MosPractice · EXCEL MO-210", ForeColor = Color.FromArgb(220, 240, 230), Font = new Font("Segoe UI Semibold", 8.5f), AutoSize = true, Location = new Point(12, 8) };
        _lblExamTitle = new Label { Text = "Chưa mở đề thi", ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 11f), Location = new Point(12, 28), Size = new Size(PaneWidth - 135, 24), AutoEllipsis = true };
        _lblTimer = new Label { Text = "50:00", ForeColor = Color.White, Font = new Font("Consolas", 13f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight, Location = new Point(PaneWidth - 115, 22), Size = new Size(92, 28) };

        _btnOpenExam = new Button { Text = "Mở đề...", FlatStyle = FlatStyle.Flat, ForeColor = Color.White, BackColor = Color.FromArgb(40, 255, 255, 255), Location = new Point(12, 58), Size = new Size(80, 26) };
        _btnOpenExam.FlatAppearance.BorderSize = 0;
        _btnOpenExam.Click += (_, _) => PromptOpenExam();

        _cboMode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(98, 59), Size = new Size(118, 25) };
        _cboMode.Items.AddRange(new object[] { "Training", "Testing (50p)" });
        _cboMode.SelectedIndex = _mode == "testing" ? 1 : 0;
        _cboMode.SelectedIndexChanged += (_, _) =>
        {
            _mode = _cboMode.SelectedIndex == 1 ? "testing" : "training";
            RefreshTaskView();
        };

        _btnPin = new Button { Text = "Ghim trên cùng", FlatStyle = FlatStyle.Flat, ForeColor = Color.White, BackColor = Color.FromArgb(40, 255, 255, 255), Location = new Point(PaneWidth - 122, 58), Size = new Size(102, 26) };
        _btnPin.FlatAppearance.BorderSize = 0;
        _btnPin.Click += (_, _) => { TopMost = !TopMost; _btnPin.Text = TopMost ? "Đang ghim" : "Ghim trên cùng"; };

        _headerPanel.Controls.AddRange(new Control[] { _lblBrand, _lblExamTitle, _lblTimer, _btnOpenExam, _cboMode, _btnPin });

        var projectBar = new Panel { Dock = DockStyle.Top, Height = 44, BackColor = Color.White, Padding = new Padding(12, 8, 12, 8) };
        _cboProject = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(12, 9), Size = new Size(268, 26) };
        _cboProject.SelectedIndexChanged += (_, _) => { if (_cboProject.SelectedIndex >= 0 && _cboProject.SelectedIndex != _projIdx) SwitchProject(_cboProject.SelectedIndex); };
        _btnResetProject = new Button { Text = "Reset Project", Location = new Point(288, 8), Size = new Size(108, 28), FlatStyle = FlatStyle.Flat };
        _btnResetProject.Click += (_, _) => ResetCurrentProject();
        projectBar.Controls.AddRange(new Control[] { _cboProject, _btnResetProject });

        var bodyPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12), BackColor = Color.FromArgb(245, 247, 250) };
        _lblTaskCounter = new Label { Text = "Câu 0 / 0", Font = new Font("Segoe UI Semibold", 10f), Location = new Point(12, 8), AutoSize = true };
        _lblObjective = new Label { Text = "", ForeColor = Color.DimGray, Font = new Font("Segoe UI", 8.5f), Location = new Point(12, 30), Size = new Size(PaneWidth - 36, 18), AutoEllipsis = true };

        _rtbTaskText = new RichTextBox
        {
            ReadOnly = true, BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 10f), Location = new Point(12, 54), Size = new Size(PaneWidth - 38, 210),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };

        var navRow = new FlowLayoutPanel { Location = new Point(10, 272), Size = new Size(PaneWidth - 34, 34), WrapContents = false };
        _btnPrev = MakeBtn("← Trước", 86, (_, _) => MoveTask(-1));
        _btnNext = MakeBtn("Sau →", 86, (_, _) => MoveTask(1));
        _btnFlag = MakeBtn("⚑ Đánh dấu", 98, (_, _) => ToggleFlag());
        _btnSkip = MakeBtn("Bỏ qua", 80, (_, _) => ToggleSkip());
        navRow.Controls.AddRange(new Control[] { _btnPrev, _btnNext, _btnFlag, _btnSkip });

        var trainingRow = new FlowLayoutPanel { Location = new Point(10, 312), Size = new Size(PaneWidth - 34, 34), WrapContents = false };
        _btnCheckTask = MakeBtn("✓ Chấm câu này", 132, (_, _) => GradeCurrentTask());
        _btnCheckTask.BackColor = SubjectAccent();
        _btnCheckTask.ForeColor = Color.White;
        _btnHint = MakeBtn("Gợi ý", 86, (_, _) => ShowHint());
        _btnSolution = MakeBtn("Lời giải", 92, (_, _) => ShowSolution());
        trainingRow.Controls.AddRange(new Control[] { _btnCheckTask, _btnHint, _btnSolution });

        _rtbFeedback = new RichTextBox
        {
            ReadOnly = true, BackColor = Color.FromArgb(250, 251, 253), BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 9f), Location = new Point(12, 354), Size = new Size(PaneWidth - 38, 200),
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
        };

        bodyPanel.Controls.AddRange(new Control[] { _lblTaskCounter, _lblObjective, _rtbTaskText, navRow, trainingRow, _rtbFeedback });

        var footerPanel = new Panel { Dock = DockStyle.Bottom, Height = 56, BackColor = Color.White, Padding = new Padding(12, 10, 12, 10) };
        _btnOverview = MakeBtn("Tổng quan bài thi", 168, (_, _) => ShowOverviewDialog());
        _btnOverview.Location = new Point(12, 11);
        _btnOverview.Height = 34;
        _btnSubmit = MakeBtn("Nộp bài & Chấm điểm", 198, (_, _) => SubmitExam());
        _btnSubmit.Location = new Point(190, 11);
        _btnSubmit.Height = 34;
        _btnSubmit.BackColor = Color.FromArgb(0x0F, 0x6C, 0xBD);
        _btnSubmit.ForeColor = Color.White;
        footerPanel.Controls.AddRange(new Control[] { _btnOverview, _btnSubmit });

        Controls.Add(bodyPanel);
        Controls.Add(projectBar);
        Controls.Add(_headerPanel);
        Controls.Add(footerPanel);
    }

    private static Button MakeBtn(string text, int width, EventHandler onClick)
    {
        var b = new Button { Text = text, Width = width, Height = 28, FlatStyle = FlatStyle.Flat, BackColor = Color.White, Margin = new Padding(2) };
        b.FlatAppearance.BorderColor = Color.FromArgb(210, 215, 222);
        b.Click += onClick;
        return b;
    }

    private void PromptOpenExam()
    {
        using var ofd = new OpenFileDialog { Filter = "MOS Exam JSON (*.json)|*.json", Title = "Chọn file đề thi MOS" };
        if (ofd.ShowDialog(this) == DialogResult.OK) LoadExam(ofd.FileName);
    }

    public void LoadExam(string examPath)
    {
        _exam = Exam.Load(examPath);
        _examBaseDir = Path.GetDirectoryName(Path.GetFullPath(examPath)) ?? "";
        _appKind = Grader.NormalizeApp(_exam.App, _exam.Projects.FirstOrDefault()?.Template);
        _remainingSec = Math.Max(60, _exam.DurationMinutes * 60);
        _elapsedSec = 0;
        _flaggedTasks.Clear();
        _skippedTasks.Clear();
        _lastTaskResults.Clear();
        _projectWorkFiles.Clear();

        ApplyTheme();
        _lblExamTitle.Text = _exam.Title;
        _cboProject.Items.Clear();
        for (int i = 0; i < _exam.Projects.Count; i++)
            _cboProject.Items.Add($"Project {i + 1}/{_exam.Projects.Count}: {_exam.Projects[i].Title}");

        _projIdx = 0;
        _taskIdx = 0;
        if (_cboProject.Items.Count > 0) _cboProject.SelectedIndex = 0;
        _clock.Start();
        OpenProjectInOffice(0, resetStarter: true);
        RefreshTaskView();
    }

    private void ApplyTheme()
    {
        var accent = SubjectAccent();
        _headerPanel.BackColor = accent;
        _btnCheckTask.BackColor = accent;
        _lblBrand.Text = $"MosPractice · {SubjectLabel()}";
        Text = $"MosPractice Desktop — {SubjectLabel()}";
    }

    private string PrepareProjectWorkingFile(ProjectDef proj, bool resetStarter)
    {
        if (!resetStarter && _projectWorkFiles.TryGetValue(proj.Id, out var existing) && File.Exists(existing))
            return existing;

        var ext = _appKind == "word" ? ".docx" : _appKind == "powerpoint" ? ".pptx" : ".xlsx";
        var dest = Path.Combine(_workRoot, $"{proj.Id}{ext}");

        if (proj.Workbook != null && _appKind == "excel")
        {
            WorkbookBuilder.Build(proj.Workbook, dest, proj.Files);
        }
        else if (!string.IsNullOrWhiteSpace(proj.Template))
        {
            var src = Path.Combine(_examBaseDir, proj.Template);
            if (!File.Exists(src)) throw new FileNotFoundException($"Không tìm thấy file mẫu: {src}");
            File.Copy(src, dest, overwrite: true);
        }
        else
        {
            throw new InvalidOperationException($"Project '{proj.Id}' không có file mẫu.");
        }

        _projectWorkFiles[proj.Id] = dest;
        return dest;
    }

    private void OpenProjectInOffice(int index, bool resetStarter)
    {
        if (_exam == null || index < 0 || index >= _exam.Projects.Count) return;
        var proj = _exam.Projects[index];
        try
        {
            var file = PrepareProjectWorkingFile(proj, resetStarter);
            if (OfficeComHost.IsOfficeInstalled(_appKind))
            {
                _office.OpenDocument(_appKind, file, PaneWidth);
                _rtbFeedback.Text = $"Đã mở {Path.GetFileName(file)} trong {SubjectLabel()}.";
            }
            else
            {
                _rtbFeedback.Text = $"Không tìm thấy ứng dụng Office ({_appKind}) trên máy. File thực hành: {file}";
            }
        }
        catch (Exception ex)
        {
            _rtbFeedback.Text = "Lỗi mở file Office: " + ex.Message;
        }
    }

    private void SwitchProject(int newIndex)
    {
        if (_exam == null) return;
        // Persist current edits before switching project
        SaveActiveSnapshotIfOpen();
        _projIdx = newIndex;
        _taskIdx = 0;
        OpenProjectInOffice(_projIdx, resetStarter: false);
        RefreshTaskView();
    }

    private void ResetCurrentProject()
    {
        if (_exam == null) return;
        if (MessageBox.Show(this, "Khôi phục file của Project này về trạng thái ban đầu?", "Reset Project", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        OpenProjectInOffice(_projIdx, resetStarter: true);
        _rtbFeedback.Text = "Đã khôi phục Project về file gốc.";
    }

    private void SaveActiveSnapshotIfOpen()
    {
        if (_exam == null || !_office.IsOpen) return;
        var proj = _exam.Projects[_projIdx];
        if (_projectWorkFiles.TryGetValue(proj.Id, out var path))
        {
            try
            {
                var snap = path + ".snap";
                _office.SaveSnapshot(snap);
                _office.CloseDocument();
                File.Copy(snap, path, true);
                File.Delete(snap);
            }
            catch { }
        }
    }

    private void RefreshTaskView()
    {
        if (_exam == null || _exam.Projects.Count == 0) return;
        var proj = _exam.Projects[_projIdx];
        if (proj.Tasks.Count == 0) return;
        _taskIdx = Math.Clamp(_taskIdx, 0, proj.Tasks.Count - 1);
        var task = proj.Tasks[_taskIdx];
        var key = $"{proj.Id}:{task.Id}";

        var tags = new List<string>();
        if (_flaggedTasks.Contains(key)) tags.Add("⚑ Đánh dấu");
        if (_skippedTasks.Contains(key)) tags.Add("Bỏ qua");
        if (_lastTaskResults.TryGetValue(key, out var lr)) tags.Add(lr.FullyCorrect ? "✓ Đạt" : "✗ Chưa đạt");

        _lblTaskCounter.Text = $"Project {_projIdx + 1} · Câu {_taskIdx + 1}/{proj.Tasks.Count}" + (tags.Count > 0 ? "   [" + string.Join(" · ", tags) + "]" : "");
        _lblObjective.Text = string.IsNullOrWhiteSpace(task.Objective) ? "" : $"Mục tiêu: {task.Objective}";
        _rtbTaskText.Text = task.Text;

        bool isTraining = _mode == "training";
        _btnCheckTask.Visible = isTraining;
        _btnHint.Visible = isTraining;
        _btnSolution.Visible = isTraining;
        _btnPrev.Enabled = _taskIdx > 0;
        _btnNext.Enabled = _taskIdx < proj.Tasks.Count - 1;
    }

    private void MoveTask(int delta)
    {
        _taskIdx += delta;
        RefreshTaskView();
    }

    private void ToggleFlag()
    {
        if (_exam == null) return;
        var key = $"{_exam.Projects[_projIdx].Id}:{_exam.Projects[_projIdx].Tasks[_taskIdx].Id}";
        if (!_flaggedTasks.Add(key)) _flaggedTasks.Remove(key);
        RefreshTaskView();
    }

    private void ToggleSkip()
    {
        if (_exam == null) return;
        var key = $"{_exam.Projects[_projIdx].Id}:{_exam.Projects[_projIdx].Tasks[_taskIdx].Id}";
        if (!_skippedTasks.Add(key)) _skippedTasks.Remove(key);
        RefreshTaskView();
    }

    private void ShowHint()
    {
        if (_exam == null) return;
        var task = _exam.Projects[_projIdx].Tasks[_taskIdx];
        _rtbFeedback.Text = task.Hints is { Count: > 0 }
            ? "GỢI Ý:\n• " + string.Join("\n• ", task.Hints)
            : "Câu này chưa có gợi ý bổ sung.";
    }

    private void ShowSolution()
    {
        if (_exam == null) return;
        var task = _exam.Projects[_projIdx].Tasks[_taskIdx];
        _rtbFeedback.Text = !string.IsNullOrWhiteSpace(task.Solution)
            ? "LỜI GIẢI TỪNG BƯỚC:\n" + task.Solution
            : "Câu này chưa có lời giải chi tiết.";
    }

    private void GradeCurrentTask()
    {
        if (_exam == null) return;
        var proj = _exam.Projects[_projIdx];
        var task = proj.Tasks[_taskIdx];
        try
        {
            var snapPath = Path.Combine(_workRoot, $"snap_{proj.Id}_{DateTime.UtcNow.Ticks}{Path.GetExtension(_projectWorkFiles[proj.Id])}");
            if (_office.IsOpen) _office.SaveSnapshot(snapPath);
            else File.Copy(_projectWorkFiles[proj.Id], snapPath, true);

            var res = Grader.GradeTaskAuto(_appKind, snapPath, task);
            _lastTaskResults[$"{proj.Id}:{task.Id}"] = res;
            try { File.Delete(snapPath); } catch { }

            var lines = new List<string>
            {
                res.FullyCorrect
                    ? $"✓ ĐẠT ({res.Earned:0.##}/{res.Max:0.##} điểm)"
                    : $"✗ CHƯA ĐẠT ({res.Earned:0.##}/{res.Max:0.##} điểm)"
            };
            foreach (var c in res.Checks)
                lines.Add($"  {(c.Passed ? "✓" : "✗")} [{c.Def.Type}] {c.Message}");
            _rtbFeedback.Text = string.Join("\n", lines);
            RefreshTaskView();
        }
        catch (Exception ex)
        {
            _rtbFeedback.Text = "Lỗi chấm câu: " + ex.Message;
        }
    }

    private void ShowOverviewDialog()
    {
        if (_exam == null) return;
        var lines = new List<string>();
        for (int pi = 0; pi < _exam.Projects.Count; pi++)
        {
            var p = _exam.Projects[pi];
            lines.Add($"Project {pi + 1}: {p.Title}");
            for (int ti = 0; ti < p.Tasks.Count; ti++)
            {
                var t = p.Tasks[ti];
                var key = $"{p.Id}:{t.Id}";
                var st = _flaggedTasks.Contains(key) ? "[Đánh dấu]" : _skippedTasks.Contains(key) ? "[Bỏ qua]" : _lastTaskResults.ContainsKey(key) ? "[Đã chấm thử]" : "[Đang mở]";
                lines.Add($"   Câu {ti + 1}: {st} {t.Id}");
            }
        }
        MessageBox.Show(this, string.Join("\n", lines), "Tổng quan bài thi trước khi nộp", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void SubmitExam()
    {
        if (_exam == null) return;
        if (MessageBox.Show(this, "Bạn có chắc muốn nộp bài và chấm toàn bộ các Project?", "Nộp bài thi MOS", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        _clock.Stop();
        SaveActiveSnapshotIfOpen();

        var examResult = new ExamResult();
        var missedTasks = new List<(string ProjectId, TaskDef Task)>();

        foreach (var p in _exam.Projects)
        {
            if (_projectWorkFiles.TryGetValue(p.Id, out var path) && File.Exists(path))
            {
                var pr = Grader.GradeProjectAuto(_appKind, path, p);
                examResult.Projects.Add(pr);
                foreach (var tr in pr.Tasks)
                    if (!tr.FullyCorrect) missedTasks.Add((p.Id, tr.Task));
            }
            else
            {
                examResult.Projects.Add(Grader.Ungraded(p));
                foreach (var t in p.Tasks) missedTasks.Add((p.Id, t));
            }
        }

        var passed = examResult.Score1000 >= _exam.PassingScore;
        var summary = $"KẾT QUẢ BÀI THI MOS ({SubjectLabel()})\n"
            + $"Điểm: {examResult.Score1000} / 1000  (Mức đạt: {_exam.PassingScore}) — {(passed ? "ĐẠT" : "CHƯA ĐẠT")}\n"
            + $"Số điểm tiêu chí: {examResult.Earned:0.##} / {examResult.Max:0.##}\n"
            + $"Số câu chưa đạt: {missedTasks.Count}\n\n"
            + (missedTasks.Count > 0 ? "Bấm YES để mở ngay chế độ Training ôn lại các câu sai!" : "Xuất sắc! Bạn đã hoàn thành toàn bộ câu hỏi.");

        var ans = MessageBox.Show(this, summary, "Báo cáo kết quả MOS",
            missedTasks.Count > 0 ? MessageBoxButtons.YesNo : MessageBoxButtons.OK,
            passed ? MessageBoxIcon.Information : MessageBoxIcon.Warning);

        if (ans == DialogResult.Yes && missedTasks.Count > 0)
        {
            // Review Missed Questions in Training Mode (GMetrix standard)
            _mode = "training";
            _cboMode.SelectedIndex = 0;
            var missedByProj = missedTasks.GroupBy(x => x.ProjectId).ToDictionary(g => g.Key, g => g.Select(x => x.Task).ToList());
            _exam.Projects = _exam.Projects
                .Where(p => missedByProj.ContainsKey(p.Id))
                .Select(p => new ProjectDef { Id = p.Id, Title = p.Title + " (Ôn câu sai)", Template = p.Template, Workbook = p.Workbook, Files = p.Files, Tasks = missedByProj[p.Id] })
                .ToList();
            _cboProject.Items.Clear();
            for (int i = 0; i < _exam.Projects.Count; i++)
                _cboProject.Items.Add($"Project {i + 1}/{_exam.Projects.Count}: {_exam.Projects[i].Title}");
            _projIdx = 0;
            _taskIdx = 0;
            if (_cboProject.Items.Count > 0) _cboProject.SelectedIndex = 0;
            OpenProjectInOffice(0, resetStarter: false);
            RefreshTaskView();
        }
    }

    private void OnClockTick()
    {
        if (_mode == "testing")
        {
            _remainingSec = Math.Max(0, _remainingSec - 1);
            _lblTimer.Text = $"{_remainingSec / 60:00}:{_remainingSec % 60:00}";
            if (_remainingSec == 0)
            {
                _clock.Stop();
                SubmitExam();
            }
        }
        else
        {
            _elapsedSec++;
            _lblTimer.Text = $"{_elapsedSec / 60:00}:{_elapsedSec % 60:00}";
        }
    }
}
