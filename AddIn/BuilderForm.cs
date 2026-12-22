using System.Drawing;
using System.IO.Compression;
using System.Text.Json;
using System.Windows.Forms;
using ExamEngine;
using ExcelDna.Integration;

namespace MosPractice;

/// <summary>Công cụ tạo/sửa đề: cây Exam > Project > Task > Check, lưu dạng Save As kèm file mẫu .xlsx.</summary>
public sealed class BuilderForm : Form
{
    static readonly string[] ChartTypes = { "(bất kỳ)", "column", "bar", "line", "pie", "scatter" };

    Exam _exam = new();
    readonly Dictionary<ProjectDef, string> _templates = new();   // project -> đường dẫn file mẫu nguồn
    string? _filePath;
    bool _dirty;
    int _depth;
    bool Loading => _depth > 0;

    /// <summary>Phát ra khi đề được lưu thành công (tham số: đường dẫn file đề).</summary>
    public event Action<string>? Saved;

    ProjectDef? _selProject;
    TaskDef? _selTask;
    CheckDef? _selCheck;

    readonly TreeView _tree = new() { Dock = DockStyle.Fill, HideSelection = false };
    readonly Panel _host = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(10) };
    readonly TableLayoutPanel _examPanel = NewTable();
    readonly TableLayoutPanel _projectPanel = NewTable();
    readonly TableLayoutPanel _taskPanel = NewTable();

    // Exam
    readonly TextBox _txtExamId = new();
    readonly TextBox _txtExamTitle = new();
    readonly NumericUpDown _numDuration = new() { Minimum = 1, Maximum = 600, Value = 30 };
    // Project
    readonly TextBox _txtProjId = new();
    readonly TextBox _txtProjTitle = new();
    readonly TextBox _txtOverview = new() { Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical };
    readonly TextBox _txtTemplate = new() { ReadOnly = true };
    readonly RadioButton _rbSpec = new() { Text = "Tự tạo file mẫu từ dữ liệu JSON (khuyên dùng)", AutoSize = true };
    readonly RadioButton _rbFile = new() { Text = "Dùng file .xlsx có sẵn", AutoSize = true };
    readonly TextBox _txtWorkbook = new() { Multiline = true, AcceptsReturn = true, WordWrap = false, ScrollBars = ScrollBars.Both, Font = new Font("Consolas", 9.5f) };
    readonly List<Control> _fileControls = new();
    readonly List<Control> _specControls = new();
    readonly Dictionary<ProjectDef, string> _previews = new();   // file xem thử đã dựng cho từng project

    /// <summary>Workbook ví dụ nhỏ, dùng khi tạo project mới hoặc bấm "Chèn dữ liệu ví dụ".</summary>
    const string SampleWorkbookJson = @"{
  ""sheets"": [
    {
      ""name"": ""Sheet1"",
      ""blocks"": [
        { ""at"": ""A1"", ""rows"": [ [""Title""] ] },
        { ""at"": ""A3"", ""rows"": [ [""Item"", ""Qty"", ""Price""], [""Pen"", 10, 2.5], [""Book"", 3, 12] ] }
      ],
      ""columnWidths"": { ""A"": 16 },
      ""styles"": [ { ""range"": ""A1"", ""bold"": true, ""fontSize"": 14 } ]
    }
  ]
}";
    // Task
    readonly TextBox _txtTaskId = new();
    readonly TextBox _txtTaskText = new() { Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical };
    readonly TextBox _txtSolution = new() { Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical };
    readonly TextBox _txtObjective = new();
    readonly TextBox _txtHints = new() { Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical };
    readonly TextBox _txtMedia = new();
    readonly TextBox _txtI18n = new() { Multiline = true, AcceptsReturn = true, WordWrap = false, ScrollBars = ScrollBars.Both, Font = new Font("Consolas", 9f) };
    readonly TextBox _fChildren = new() { Multiline = true, AcceptsReturn = true, WordWrap = false, ScrollBars = ScrollBars.Both, Font = new Font("Consolas", 9f) };
    readonly ListBox _lstChecks = new() { IntegralHeight = false };
    // Check editor
    readonly ComboBox _cmbType = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly TextBox _fSheet = new();
    readonly TextBox _fCell = new();
    readonly TextBox _fRange = new();
    readonly TextBox _fTarget = new();
    readonly ComboBox _fProperty = new() { DropDownStyle = ComboBoxStyle.DropDown };
    readonly TextBox _fValue = new();
    readonly ListBox _lstFiles = new() { IntegralHeight = false };
    readonly TextBox _fExpected = new();
    readonly TextBox _fAccept = new() { Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical };
    readonly TextBox _fColor = new();
    readonly TextBox _fFormat = new();
    readonly ComboBox _fChart = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly NumericUpDown _fTol = new() { DecimalPlaces = 6, Minimum = 0, Maximum = 1000000, Increment = 0.001m };
    readonly NumericUpDown _fPoints = new() { DecimalPlaces = 1, Minimum = 0.5m, Maximum = 100, Increment = 0.5m, Value = 1 };
    readonly TextBox _fHint = new();
    readonly Label _specHelp = new() { AutoSize = true, MaximumSize = new Size(620, 0), ForeColor = Color.DimGray, Margin = new Padding(0, 4, 0, 8) };
    readonly Dictionary<string, (Label Label, Control Input)> _rows = new();

    public BuilderForm(string? openPath = null)
    {
        Width = 1180;
        Height = 820;
        StartPosition = FormStartPosition.CenterScreen;

        var split = new SplitContainer { Dock = DockStyle.Fill };
        var treeButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 76, WrapContents = true };
        treeButtons.Controls.AddRange(new Control[]
        {
            Btn("+ Project", AddProject), Btn("+ Task", AddTask), Btn("Xóa", DeleteNode),
            Btn("▲ Lên", () => MoveNode(-1)), Btn("▼ Xuống", () => MoveNode(+1))
        });
        split.Panel1.Controls.Add(_tree);
        split.Panel1.Controls.Add(treeButtons);
        split.Panel2.Controls.Add(_host);
        _host.Controls.Add(_taskPanel);
        _host.Controls.Add(_projectPanel);
        _host.Controls.Add(_examPanel);

        Controls.Add(split);
        Controls.Add(BuildToolbar());
        Load += (s, e) => split.SplitterDistance = 330;

        BuildPanels();
        WireEvents();

        ResetModel();
        if (openPath != null) LoadFile(openPath);
    }

    // ================= dựng giao diện =================
    static TableLayoutPanel NewTable()
    {
        var t = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            Visible = false
        };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return t;
    }

    static Button Btn(string text, Action onClick)
    {
        var b = new Button { Text = text, AutoSize = true, Margin = new Padding(3) };
        b.Click += (s, e) => onClick();
        return b;
    }

    static Label Row(TableLayoutPanel t, string label, Control c, int height = 0)
    {
        int r = t.RowCount;
        t.RowCount = r + 1;
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var lb = new Label { Text = label, AutoSize = true, Margin = new Padding(0, 7, 12, 0) };
        c.Dock = DockStyle.Fill;
        c.Margin = new Padding(0, 3, 0, 3);
        if (height > 0) { c.MinimumSize = new Size(0, height); c.Height = height; }
        t.Controls.Add(lb, 0, r);
        t.Controls.Add(c, 1, r);
        return lb;
    }

    static void Span(TableLayoutPanel t, Control c)
    {
        int r = t.RowCount;
        t.RowCount = r + 1;
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.Controls.Add(c, 0, r);
        t.SetColumnSpan(c, 2);
    }

    ToolStrip BuildToolbar()
    {
        var ts = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden };
        ToolStripButton B(string text, Action a)
        {
            var b = new ToolStripButton(text) { DisplayStyle = ToolStripItemDisplayStyle.Text };
            b.Click += (s, e) => a();
            return b;
        }
        ts.Items.Add(B("Đề mới", NewFile));
        ts.Items.Add(B("Đề từ file Excel…", NewFromExcel));
        ts.Items.Add(B("Mở / nhập JSON…", OpenFile));
        ts.Items.Add(B("Nạp ví dụ", LoadExample));
        ts.Items.Add(B("Lưu", () => Save()));
        ts.Items.Add(B("Lưu thành…", () => SaveAs()));
        ts.Items.Add(new ToolStripSeparator());
        ts.Items.Add(B("Kiểm tra đề", ValidateExam));
        ts.Items.Add(B("Kiểm định đề…", AuditProject));
        ts.Items.Add(B("Xuất gói giao bài (.mospractice)…", ExportPackage));
        ts.Items.Add(B("Nhập đề từ CSV/Excel…", ImportCsv));
        ts.Items.Add(B("Xuất đề ra CSV…", ExportCsv));
        ts.Items.Add(B("In đề (HTML)…", ExportPrint));
        ts.Items.Add(B("Kiểm định TẤT CẢ đề (đáp án JSON)…", AuditEverything));
        ts.Items.Add(B("Xuất gói .zip…", ExportZip));
        ts.Items.Add(new ToolStripSeparator());
        ts.Items.Add(B("Lưu JSON ví dụ…", SaveExampleJson));
        return ts;
    }

    void BuildPanels()
    {
        // --- Exam ---
        Row(_examPanel, "Exam ID", _txtExamId);
        Row(_examPanel, "Tiêu đề", _txtExamTitle);
        Row(_examPanel, "Thời gian (phút)", _numDuration);

        // --- Project ---
        Row(_projectPanel, "Project ID", _txtProjId);
        Row(_projectPanel, "Tiêu đề", _txtProjTitle);
        Row(_projectPanel, "Mô tả (Overview)", _txtOverview, 90);
        var rbPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.TopDown };
        rbPanel.Controls.AddRange(new Control[] { _rbSpec, _rbFile });
        Row(_projectPanel, "Nguồn file mẫu", rbPanel);

        // --- tự dựng từ dữ liệu JSON ---
        var lblWb = Row(_projectPanel, "Dữ liệu workbook (JSON)", _txtWorkbook, 230);
        var wbBtns = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        wbBtns.Controls.AddRange(new Control[]
        {
            Btn("Áp dụng dữ liệu", ApplyWorkbook),
            Btn("Xem thử trong Excel", PreviewWorkbook),
            Btn("Soạn dạng lưới…", EditWorkbookGrid),
            Btn("Chèn dữ liệu ví dụ", InsertSampleWorkbook)
        });
        Span(_projectPanel, wbBtns);
        _specControls.AddRange(new Control[] { lblWb, _txtWorkbook, wbBtns });

        // --- tệp đính kèm ---
        Row(_projectPanel, "Tệp đính kèm (csv, txt...)", _lstFiles, 70);
        var fb = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        fb.Controls.AddRange(new Control[] { Btn("Thêm tệp…", AddAttachment), Btn("Xóa tệp", RemoveAttachment) });
        Span(_projectPanel, fb);

        // --- dùng file .xlsx có sẵn ---
        var lblTpl = Row(_projectPanel, "File mẫu (.xlsx)", _txtTemplate);
        var pb = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        pb.Controls.AddRange(new Control[]
        {
            Btn("Chọn file .xlsx có sẵn…", PickTemplate),
            Btn("Tạo file mẫu trống…", CreateBlankTemplate),
            Btn("Dùng workbook đang mở trong Excel", UseOpenWorkbook),
            Btn("Mở file mẫu trong Excel", OpenTemplateInExcel)
        });
        Span(_projectPanel, pb);
        _fileControls.AddRange(new Control[] { lblTpl, _txtTemplate, pb });
        UpdateSourceVisibility();

        // --- Task ---
        Row(_taskPanel, "Task ID", _txtTaskId);
        Row(_taskPanel, "Đề bài (**từ khoá** để in đậm)", _txtTaskText, 80);
        Row(_taskPanel, "Lời giải (mỗi bước 1 dòng)", _txtSolution, 80);
        Row(_taskPanel, "Nhóm kỹ năng (objective)", _txtObjective);
        Row(_taskPanel, "Gợi ý: dòng 1 = mức 1 (nhắc nhẹ), dòng 2 = mức 2 (chỉ đường)", _txtHints, 56);
        Row(_taskPanel, "Media (tên ảnh/GIF trong tệp đính kèm, cách nhau bằng ;)", _txtMedia);
        Row(_taskPanel, "Bản dịch i18n (JSON, tuỳ chọn)", _txtI18n, 70);
        Row(_taskPanel, "Các check", _lstChecks, 100);
        var cb = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        cb.Controls.AddRange(new Control[]
        {
            Btn("+ Thêm check", AddCheck),
            Btn("Xóa check", DeleteCheck),
            Btn("Tạo check từ file đáp án…", CaptureChecks),
            Btn("Chấm thử trên file…", TestOnFile),
            Btn("Sinh check bằng so sánh 2 file…", GenerateFromDiff),
            Btn("Chụp ảnh chuẩn…", CaptureReferenceImage)
        });
        Span(_taskPanel, cb);
        Span(_taskPanel, new Label { Text = "Chi tiết check đang chọn", Font = new Font("Segoe UI", 10, FontStyle.Bold), AutoSize = true, Margin = new Padding(0, 10, 0, 2) });

        _cmbType.Items.AddRange(CheckSpecs.All.Select(s => (object)s.Label).ToArray());
        _fChart.Items.AddRange(ChartTypes.Select(s => (object)s).ToArray());
        _fChart.SelectedIndex = 0;

        AddCheckRow("Type", "Loại check", _cmbType);
        AddCheckRow("Sheet", "Sheet", _fSheet);
        AddCheckRow("Cell", "Ô (vd F4)", _fCell);
        AddCheckRow("Range", "Vùng (vd A1:F1)", _fRange);
        AddCheckRow("Target", "Target (tên table / pivot / chart)", _fTarget);
        AddCheckRow("Property", "Property (chọn hoặc gõ)", _fProperty);
        AddCheckRow("Value", "Value (false = phải KHÔNG có)", _fValue);
        AddCheckRow("Expected", "Expected", _fExpected);
        AddCheckRow("Accept", "Accept (mỗi dòng 1 đáp án)", _fAccept, 56);
        AddCheckRow("Color", "Màu (RRGGBB)", _fColor);
        AddCheckRow("Format", "Number format", _fFormat);
        AddCheckRow("ChartType", "Loại biểu đồ", _fChart);
        AddCheckRow("Tolerance", "Sai số", _fTol);
        AddCheckRow("Points", "Điểm", _fPoints);
        AddCheckRow("Hint", "Hint", _fHint);
        AddCheckRow("Children", "Children (JSON - cho anyOf / allOf)", _fChildren, 110);
        Span(_taskPanel, _specHelp);
        ApplyFieldVisibility(null, hideAll: true);
    }

    void AddCheckRow(string key, string label, Control input, int height = 0)
    {
        var lb = Row(_taskPanel, label, input, height);
        _rows[key] = (lb, input);
    }

    // ================= nối sự kiện =================
    void Wire(TextBox tb, Action<string> set) =>
        tb.TextChanged += (s, e) => { if (Loading) return; set(tb.Text); MarkDirty(); };

    void WireCheck(TextBox tb, Action<CheckDef, string> set) =>
        tb.TextChanged += (s, e) =>
        {
            if (Loading || _selCheck == null) return;
            set(_selCheck, tb.Text);
            MarkDirty();
            UpdateListItem();
        };

    static string? Nz(string v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();

    void WireEvents()
    {
        _tree.AfterSelect += (s, e) => { if (!Loading) OnSelect(); };

        // exam
        Wire(_txtExamId, v => _exam.Id = v.Trim());
        Wire(_txtExamTitle, v => { _exam.Title = v; RefreshNodeTexts(); });
        _numDuration.ValueChanged += (s, e) => { if (Loading) return; _exam.DurationMinutes = (int)_numDuration.Value; MarkDirty(); };

        // project
        Wire(_txtProjId, v => { if (_selProject != null) _selProject.Id = v.Trim(); });
        Wire(_txtProjTitle, v => { if (_selProject != null) { _selProject.Title = v; RefreshNodeTexts(); } });
        Wire(_txtOverview, v => { if (_selProject != null) _selProject.Overview = v; });

        _rbSpec.CheckedChanged += (s, e) => OnSourceChanged();

        // task
        Wire(_txtTaskId, v => { if (_selTask != null) _selTask.Id = v.Trim(); });
        Wire(_txtTaskText, v => { if (_selTask != null) { _selTask.Text = v; RefreshNodeTexts(); } });
        Wire(_txtSolution, v => { if (_selTask != null) _selTask.Solution = string.IsNullOrWhiteSpace(v) ? null : v; });
        Wire(_txtObjective, v => { if (_selTask != null) _selTask.Objective = Nz(v); });
        Wire(_txtHints, v =>
        {
            if (_selTask == null) return;
            var lines = v.Replace("\r\n", "\n").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            _selTask.Hints = lines.Count == 0 ? null : lines;
        });
        Wire(_txtMedia, v =>
        {
            if (_selTask == null) return;
            var items = v.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            _selTask.Media = items.Count == 0 ? null : items;
        });
        _txtI18n.Leave += (s, e) => ApplyTaskI18n();
        _fChildren.Leave += (s, e) => ApplyChildren();
        _lstChecks.SelectedIndexChanged += (s, e) => { if (!Loading) LoadCheck(CurrentCheck()); };

        // check
        _cmbType.SelectedIndexChanged += (s, e) =>
        {
            if (Loading || _selCheck == null || _cmbType.SelectedIndex < 0) return;
            var spec = CheckSpecs.All[_cmbType.SelectedIndex];
            _selCheck.Type = spec.Type;
            if ((spec.Type == "anyOf" || spec.Type == "allOf") && _selCheck.Checks == null)
            {
                _selCheck.Checks = new List<CheckDef>
                {
                    new() { Type = "cellFormula", Sheet = "Sheet1", Cell = "B2", Accept = new List<string> { "=SUM(A1:A3)" }, Points = 2 },
                    new() { Type = "cellValue", Sheet = "Sheet1", Cell = "B2", Expected = "6", Points = 1 }
                };
                _depth++;
                try { _fChildren.Text = JsonSerializer.Serialize(_selCheck.Checks, ExamJson.Write).Replace("\r\n", "\n").Replace("\n", "\r\n"); }
                finally { _depth--; }
            }
            ApplyFieldVisibility(spec);
            MarkDirty();
            UpdateListItem();
        };
        WireCheck(_fSheet, (c, v) => c.Sheet = Nz(v));
        WireCheck(_fCell, (c, v) => c.Cell = Nz(v));
        WireCheck(_fRange, (c, v) => c.Range = Nz(v));
        WireCheck(_fTarget, (c, v) => c.Target = Nz(v));
        WireCheck(_fValue, (c, v) => c.Value = Nz(v));
        _fProperty.TextChanged += (s, e) =>
        {
            if (Loading || _selCheck == null) return;
            _selCheck.Property = Nz(_fProperty.Text);
            MarkDirty();
            UpdateListItem();
        };
        WireCheck(_fExpected, (c, v) => c.Expected = Nz(v));
        WireCheck(_fColor, (c, v) => c.Color = Nz(v));
        WireCheck(_fFormat, (c, v) => c.Format = v.Length == 0 ? null : v);
        WireCheck(_fHint, (c, v) => c.Hint = Nz(v));
        WireCheck(_fAccept, (c, v) =>
        {
            var lines = v.Replace("\r\n", "\n").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            c.Accept = lines.Count == 0 ? null : lines;
        });
        _fChart.SelectedIndexChanged += (s, e) =>
        {
            if (Loading || _selCheck == null) return;
            _selCheck.ChartType = _fChart.SelectedIndex <= 0 ? null : ChartTypes[_fChart.SelectedIndex];
            MarkDirty();
        };
        _fTol.ValueChanged += (s, e) => { if (Loading || _selCheck == null) return; _selCheck.Tolerance = (double)_fTol.Value; MarkDirty(); };
        _fPoints.ValueChanged += (s, e) =>
        {
            if (Loading || _selCheck == null) return;
            _selCheck.Points = (double)_fPoints.Value;
            MarkDirty();
            UpdateListItem();
        };
    }

    // ================= mô hình & cây =================
    void ResetModel()
    {
        _exam = new Exam { Id = "my-exam-01", Title = "My exam", DurationMinutes = 30 };
        _templates.Clear();
        var p = new ProjectDef { Id = "p1", Title = "Project 1", Overview = "", Workbook = WorkbookSpec.FromJson(SampleWorkbookJson) };
        p.Tasks.Add(new TaskDef { Id = "p1t1", Text = "" });
        _exam.Projects.Add(p);
        _templates[p] = "";
        _filePath = null;
        _dirty = false;
        UpdateTitle();
        RebuildTree(_exam);
    }

    void MarkDirty()
    {
        _dirty = true;
        UpdateTitle();
    }

    void UpdateTitle() => Text = "Exam Builder - " + (_filePath ?? "(chưa lưu)") + (_dirty ? " *" : "");

    string RootText() => $"Exam: {_exam.Title}";
    static string ProjectText(ProjectDef p, int i) => $"Project {i + 1}: {p.Title}";
    static string TaskText(TaskDef t, int j)
    {
        var s = (t.Text ?? "").Replace("**", "").Replace("\r", " ").Replace("\n", " ").Trim();
        if (s.Length > 38) s = s.Substring(0, 38) + "…";
        return $"Task {j + 1}: {s}";
    }

    void RebuildTree(object? select)
    {
        _depth++;
        try
        {
            _tree.BeginUpdate();
            _tree.Nodes.Clear();
            var root = new TreeNode(RootText()) { Tag = _exam };
            for (int i = 0; i < _exam.Projects.Count; i++)
            {
                var p = _exam.Projects[i];
                var pn = new TreeNode(ProjectText(p, i)) { Tag = p };
                for (int j = 0; j < p.Tasks.Count; j++)
                    pn.Nodes.Add(new TreeNode(TaskText(p.Tasks[j], j)) { Tag = p.Tasks[j] });
                root.Nodes.Add(pn);
            }
            _tree.Nodes.Add(root);
            root.ExpandAll();
            _tree.EndUpdate();
            _tree.SelectedNode = FindNode(root, select) ?? root;
        }
        finally { _depth--; }
        OnSelect();
    }

    static TreeNode? FindNode(TreeNode n, object? tag)
    {
        if (tag == null) return null;
        if (ReferenceEquals(n.Tag, tag)) return n;
        foreach (TreeNode c in n.Nodes)
        {
            var f = FindNode(c, tag);
            if (f != null) return f;
        }
        return null;
    }

    void RefreshNodeTexts()
    {
        if (_tree.Nodes.Count == 0) return;
        var root = _tree.Nodes[0];
        root.Text = RootText();
        for (int i = 0; i < root.Nodes.Count; i++)
        {
            var pn = root.Nodes[i];
            if (pn.Tag is ProjectDef p) pn.Text = ProjectText(p, i);
            for (int j = 0; j < pn.Nodes.Count; j++)
                if (pn.Nodes[j].Tag is TaskDef t) pn.Nodes[j].Text = TaskText(t, j);
        }
    }

    void OnSelect()
    {
        var n = _tree.SelectedNode;
        _selProject = null;
        _selTask = null;
        _selCheck = null;
        _examPanel.Visible = false;
        _projectPanel.Visible = false;
        _taskPanel.Visible = false;

        _depth++;
        try
        {
            switch (n?.Tag)
            {
                case Exam e:
                    _txtExamId.Text = e.Id;
                    _txtExamTitle.Text = e.Title;
                    _numDuration.Value = Math.Clamp(e.DurationMinutes, 1, 600);
                    _examPanel.Visible = true;
                    break;
                case ProjectDef p:
                    _selProject = p;
                    _txtProjId.Text = p.Id;
                    _txtProjTitle.Text = p.Title;
                    _txtOverview.Text = p.Overview;
                    _txtTemplate.Text = _templates.TryGetValue(p, out var tp) ? tp : "";
                    _rbSpec.Checked = p.Workbook != null;
                    _rbFile.Checked = p.Workbook == null;
                    ShowWorkbookJson(p);
                    ReloadFiles(p);
                    UpdateSourceVisibility();
                    _projectPanel.Visible = true;
                    break;
                case TaskDef t:
                    _selTask = t;
                    _selProject = n?.Parent?.Tag as ProjectDef;
                    _txtTaskId.Text = t.Id;
                    _txtTaskText.Text = t.Text;
                    _txtSolution.Text = t.Solution ?? "";
                    _txtObjective.Text = t.Objective ?? "";
                    _txtHints.Text = t.Hints == null ? "" : string.Join("\r\n", t.Hints);
                    _txtMedia.Text = t.Media == null ? "" : string.Join("; ", t.Media);
                    _txtI18n.Text = t.I18n == null ? "" : JsonSerializer.Serialize(t.I18n, ExamJson.Write).Replace("\r\n", "\n").Replace("\n", "\r\n");
                    _taskPanel.Visible = true;
                    break;
            }
        }
        finally { _depth--; }

        if (_selTask != null) ReloadChecks(0);
    }

    // ================= thêm / xóa / di chuyển =================
    static string NextId(string prefix, IEnumerable<string> existing)
    {
        var set = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
        int n = 1;
        while (set.Contains(prefix + n)) n++;
        return prefix + n;
    }

    void AddProject()
    {
        var p = new ProjectDef { Id = NextId("p", _exam.Projects.Select(x => x.Id)), Title = "New project", Overview = "", Workbook = WorkbookSpec.FromJson(SampleWorkbookJson) };
        _exam.Projects.Add(p);
        _templates[p] = "";
        MarkDirty();
        RebuildTree(p);
    }

    void AddTask()
    {
        var proj = _selProject ?? (_tree.SelectedNode?.Tag as Exam != null ? _exam.Projects.LastOrDefault() : null);
        if (proj == null) { MessageBox.Show(this, "Hãy thêm hoặc chọn một project trước.", "Thêm task"); return; }
        var all = _exam.Projects.SelectMany(p => p.Tasks).Select(t => t.Id);
        var t = new TaskDef { Id = NextId(proj.Id + "t", all), Text = "" };
        proj.Tasks.Add(t);
        MarkDirty();
        RebuildTree(t);
    }

    void DeleteNode()
    {
        var n = _tree.SelectedNode;
        if (n == null || n.Tag is Exam) return;
        if (MessageBox.Show(this, "Xóa mục đang chọn?", "Xóa", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        object? next = _exam;
        if (n.Tag is ProjectDef p) { _exam.Projects.Remove(p); _templates.Remove(p); }
        else if (n.Tag is TaskDef t && n.Parent?.Tag is ProjectDef pp) { pp.Tasks.Remove(t); next = pp; }
        MarkDirty();
        RebuildTree(next);
    }

    void MoveNode(int d)
    {
        var n = _tree.SelectedNode;
        if (n == null) return;
        if (n.Tag is ProjectDef p && Swap(_exam.Projects, _exam.Projects.IndexOf(p), d)) { MarkDirty(); RebuildTree(p); }
        else if (n.Tag is TaskDef t && n.Parent?.Tag is ProjectDef pp && Swap(pp.Tasks, pp.Tasks.IndexOf(t), d)) { MarkDirty(); RebuildTree(t); }
    }

    static bool Swap<T>(List<T> list, int i, int d)
    {
        int j = i + d;
        if (i < 0 || j < 0 || j >= list.Count) return false;
        (list[i], list[j]) = (list[j], list[i]);
        return true;
    }

    // ================= checks =================
    static string Describe(CheckDef c)
    {
        var label = CheckSpecs.Find(c.Type)?.Label ?? c.Type;
        var where = string.Join("", new[] { c.Sheet, c.Cell != null ? "!" + c.Cell : null, c.Range != null ? " " + c.Range : null });
        var prop = string.IsNullOrWhiteSpace(c.Property) ? "" : $"  {c.Property}";
        var kids = c.Checks is { Count: > 0 } ? $"  ({c.Checks.Count})" : "";
        return $"{label}{kids}  {where}{prop}  [{c.MaxPoints} đ]";
    }

    CheckDef? CurrentCheck()
    {
        if (_selTask == null) return null;
        int i = _lstChecks.SelectedIndex;
        return i >= 0 && i < _selTask.Checks.Count ? _selTask.Checks[i] : null;
    }

    void ReloadChecks(int select)
    {
        if (_selTask == null) return;
        _depth++;
        try
        {
            _lstChecks.Items.Clear();
            foreach (var c in _selTask.Checks) _lstChecks.Items.Add(Describe(c));
            if (_selTask.Checks.Count > 0) _lstChecks.SelectedIndex = Math.Clamp(select, 0, _selTask.Checks.Count - 1);
        }
        finally { _depth--; }
        LoadCheck(CurrentCheck());
    }

    void UpdateListItem()
    {
        if (_selTask == null || _selCheck == null) return;
        int i = _lstChecks.SelectedIndex;
        if (i < 0 || i >= _selTask.Checks.Count) return;
        _depth++;
        try
        {
            _lstChecks.Items[i] = Describe(_selCheck);
            _lstChecks.SelectedIndex = i;
        }
        finally { _depth--; }
    }

    static decimal ClampDec(double v, double min, double max) => (decimal)Math.Min(Math.Max(v, min), max);

    void LoadCheck(CheckDef? c)
    {
        _depth++;
        try
        {
            _selCheck = c;
            if (c == null) { ApplyFieldVisibility(null, hideAll: true); return; }
            var spec = CheckSpecs.Find(c.Type);
            _cmbType.SelectedIndex = spec == null ? -1 : Array.IndexOf(CheckSpecs.All, spec);
            _fSheet.Text = c.Sheet ?? "";
            _fCell.Text = c.Cell ?? "";
            _fRange.Text = c.Range ?? "";
            _fTarget.Text = c.Target ?? "";
            _fProperty.Text = c.Property ?? "";
            _fValue.Text = c.Value ?? "";
            _fExpected.Text = c.Expected ?? "";
            _fAccept.Text = c.Accept == null ? "" : string.Join("\r\n", c.Accept);
            _fColor.Text = c.Color ?? "";
            _fFormat.Text = c.Format ?? "";
            _fChart.SelectedIndex = c.ChartType == null ? 0 : Math.Max(0, Array.IndexOf(ChartTypes, c.ChartType));
            _fTol.Value = ClampDec(c.Tolerance, 0, 1000000);
            _fPoints.Value = ClampDec(c.Points, 0.5, 100);
            _fHint.Text = c.Hint ?? "";
            _fChildren.Text = c.Checks == null ? "" : JsonSerializer.Serialize(c.Checks, ExamJson.Write).Replace("\r\n", "\n").Replace("\n", "\r\n");
            ApplyFieldVisibility(spec);
        }
        finally { _depth--; }
    }

    void ApplyFieldVisibility(CheckSpec? spec, bool hideAll = false)
    {
        _depth++;
        try
        {
            var keep = _fProperty.Text;
            _fProperty.Items.Clear();
            if (spec?.Properties != null) _fProperty.Items.AddRange(spec.Properties.Select(x => (object)x).ToArray());
            _fProperty.Text = keep;
        }
        finally { _depth--; }

        foreach (var kv in _rows)
        {
            bool always = kv.Key == "Type" || kv.Key == "Points" || kv.Key == "Hint";
            bool vis = !hideAll && (always || (spec != null && spec.Fields.Contains(kv.Key)));
            kv.Value.Label.Visible = vis;
            kv.Value.Input.Visible = vis;
        }
        _specHelp.Text = hideAll ? "" : (spec?.Help ?? "");
    }

    void AddCheck()
    {
        if (_selTask == null) return;
        _selTask.Checks.Add(new CheckDef { Type = "cellValue", Points = 1 });
        MarkDirty();
        ReloadChecks(_selTask.Checks.Count - 1);
    }

    void DeleteCheck()
    {
        var c = CurrentCheck();
        if (_selTask == null || c == null) return;
        int i = _lstChecks.SelectedIndex;
        _selTask.Checks.Remove(c);
        MarkDirty();
        ReloadChecks(i);
    }

    /// <summary>Tự sinh check từ một file Excel "đáp án" do người ra đề làm sẵn.</summary>
    void CaptureChecks()
    {
        if (_selTask == null) return;
        string? initial = null;
        if (_selProject != null)
        {
            if (_previews.TryGetValue(_selProject, out var pv) && File.Exists(pv)) initial = pv;
            else if (_templates.TryGetValue(_selProject, out var tp) && File.Exists(tp)) initial = tp;
        }
        using var dlg = new CaptureDialog(initial);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var list = CheckCapture.FromRange(dlg.FilePath, dlg.Sheet, dlg.RangeText, dlg.Options);
            if (list.Count == 0)
            {
                MessageBox.Show(this, "Không đọc được gì ở vùng đã chọn (vùng trống hoặc chưa chọn loại nội dung).", "Tạo check");
                return;
            }
            int first = _selTask.Checks.Count;
            _selTask.Checks.AddRange(list);
            MarkDirty();
            ReloadChecks(first);
            MessageBox.Show(this, $"Đã tạo {list.Count} check. Hãy xem lại, xóa check không cần thiết và chỉnh điểm/hint.", "Tạo check");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Tạo check - lỗi");
        }
    }

    // ================= dữ liệu workbook (JSON) =================
    void UpdateSourceVisibility()
    {
        bool spec = _rbSpec.Checked;
        foreach (var c in _specControls) c.Visible = spec;
        foreach (var c in _fileControls) c.Visible = !spec;
    }

    void ShowWorkbookJson(ProjectDef p)
    {
        _depth++;
        try { _txtWorkbook.Text = (p.Workbook?.ToJson() ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n"); }
        finally { _depth--; }
    }

    void OnSourceChanged()
    {
        if (Loading || _selProject == null) return;
        if (_rbSpec.Checked)
        {
            _selProject.Workbook ??= WorkbookSpec.FromJson(SampleWorkbookJson);
            ShowWorkbookJson(_selProject);
        }
        else _selProject.Workbook = null;
        UpdateSourceVisibility();
        MarkDirty();
    }

    /// <summary>Đọc JSON trong ô, thử dựng .xlsx để kiểm tra; hợp lệ thì gán cho project.</summary>
    bool TryApplyWorkbook(bool announce)
    {
        if (_selProject == null) return false;
        try
        {
            var spec = WorkbookSpec.FromJson(_txtWorkbook.Text);
            if (spec.Sheets.Count == 0) throw new InvalidDataException("Workbook chưa có sheet nào.");
            var tmp = Path.Combine(Path.GetTempPath(), "probe_" + Guid.NewGuid().ToString("N") + ".xlsx");
            try { WorkbookBuilder.Build(spec, tmp, _selProject.Files); }
            finally { try { File.Delete(tmp); } catch { } }
            _selProject.Workbook = spec;
            MarkDirty();
            ShowWorkbookJson(_selProject);
            if (announce) MessageBox.Show(this, "Đã áp dụng dữ liệu workbook.", "Workbook");
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Dữ liệu workbook không hợp lệ:\n" + ex.Message, "Workbook");
            return false;
        }
    }

    void ApplyWorkbook() => TryApplyWorkbook(true);

    void PreviewWorkbook()
    {
        if (_selProject == null || !TryApplyWorkbook(false)) return;
        try
        {
            var path = Path.Combine(Path.GetTempPath(),
                $"preview_{ExamLibrary.Sanitize(_exam.Id)}_{ExamLibrary.Sanitize(_selProject.Id)}_{DateTime.Now:HHmmss}.xlsx");
            WorkbookBuilder.Build(_selProject.Workbook!, path, _selProject.Files);
            _previews[_selProject] = path;
            OpenInExcel(path);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Xem thử - lỗi"); }
    }

    void InsertSampleWorkbook()
    {
        if (_selProject == null) return;
        if (MessageBox.Show(this, "Thay dữ liệu workbook hiện tại bằng dữ liệu ví dụ?", "Workbook",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        _selProject.Workbook = WorkbookSpec.FromJson(SampleWorkbookJson);
        ShowWorkbookJson(_selProject);
        MarkDirty();
    }

    // ================= soạn lưới, workbook đang mở, i18n, children, sinh check bằng so sánh =================
    void EditWorkbookGrid()
    {
        if (_selProject == null || !TryApplyWorkbook(false)) return;
        using var f = new WorkbookGridForm(_selProject.Workbook ?? WorkbookSpec.FromJson(SampleWorkbookJson));
        if (f.ShowDialog(this) != DialogResult.OK) return;
        _selProject.Workbook = f.Result;
        ShowWorkbookJson(_selProject);
        MarkDirty();
    }

    /// <summary>Lấy workbook đang mở trong Excel (đã có chart, pivot, conditional formatting...) làm file mẫu của project.</summary>
    void UseOpenWorkbook()
    {
        if (_selProject == null) return;
        try
        {
            dynamic app = ExcelDnaUtil.Application;
            dynamic wb = app.ActiveWorkbook;
            if (wb == null) { MessageBox.Show(this, "Chưa có workbook nào đang mở trong Excel.", "Workbook đang mở"); return; }
            string full = wb.FullName;
            var ext = full.EndsWith(".xlsm", StringComparison.OrdinalIgnoreCase) ? ".xlsm" : ".xlsx";
            var tmp = Path.Combine(Path.GetTempPath(), $"template_{ExamLibrary.Sanitize(_exam.Id)}_{ExamLibrary.Sanitize(_selProject.Id)}_{DateTime.Now:HHmmss}{ext}");
            wb.SaveCopyAs(tmp);
            _rbFile.Checked = true;
            SetTemplate(tmp);
            MessageBox.Show(this, "Đã lấy bản sao của workbook đang mở làm file mẫu:\n" + tmp, "Workbook đang mở");
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Workbook đang mở - lỗi"); }
    }

    void ApplyTaskI18n()
    {
        if (_selTask == null || Loading) return;
        var txt = _txtI18n.Text.Trim();
        try
        {
            _selTask.I18n = txt.Length == 0 ? null : JsonSerializer.Deserialize<Dictionary<string, TaskText>>(txt, ExamJson.Read);
            MarkDirty();
        }
        catch (Exception ex) { MessageBox.Show(this, "Bản dịch i18n không phải JSON hợp lệ:\n" + ex.Message + "\n\nVí dụ: {\"vi\": {\"text\": \"...\", \"solution\": \"...\", \"hints\": [\"...\"]}}", "i18n"); }
    }

    void ApplyChildren()
    {
        if (_selCheck == null || Loading) return;
        var txt = _fChildren.Text.Trim();
        try
        {
            _selCheck.Checks = txt.Length == 0 ? null : JsonSerializer.Deserialize<List<CheckDef>>(txt, ExamJson.Read);
            MarkDirty();
            UpdateListItem();
        }
        catch (Exception ex) { MessageBox.Show(this, "Danh sách check con không phải JSON hợp lệ:\n" + ex.Message, "Children"); }
    }

    /// <summary>So sánh file gốc với file đáp án và đề xuất các check (dữ liệu, công thức, định dạng, table, chart, pivot, in ấn...).</summary>
    void GenerateFromDiff()
    {
        if (_selTask == null) return;
        string? original = null, tempOriginal = null;
        try
        {
            if (_selProject?.Workbook != null)
            {
                tempOriginal = Path.Combine(Path.GetTempPath(), "orig_" + Guid.NewGuid().ToString("N") + ".xlsx");
                WorkbookBuilder.Build(_selProject.Workbook, tempOriginal, _selProject.Files);       // file gốc = workbook dựng từ dữ liệu JSON của project
                original = tempOriginal;
            }
            else if (_selProject != null && _templates.TryGetValue(_selProject, out var tp) && File.Exists(tp)) original = tp;
            if (original == null)
            {
                using var o1 = new OpenFileDialog { Title = "Chọn file GỐC (trước khi làm task)", Filter = "Excel (*.xlsx;*.xlsm)|*.xlsx;*.xlsm", CheckFileExists = true };
                if (o1.ShowDialog(this) != DialogResult.OK) return;
                original = o1.FileName;
            }
            using var o2 = new OpenFileDialog { Title = "Chọn file ĐÁP ÁN (sau khi làm task)", Filter = "Excel (*.xlsx;*.xlsm)|*.xlsx;*.xlsm", CheckFileExists = true };
            if (o2.ShowDialog(this) != DialogResult.OK) return;
            var list = CheckDiff.Generate(original, o2.FileName);
            if (list.Count == 0) { MessageBox.Show(this, "Không thấy khác biệt nào giữa hai file.", "Sinh check"); return; }
            var preview = string.Join("\n", list.Take(12).Select(c => $"- {c.Type} {c.Property} {c.Sheet}{(c.Cell != null ? "!" + c.Cell : "")}{(c.Range != null ? " " + c.Range : "")} {c.Value ?? c.Expected}"));
            if (MessageBox.Show(this, $"Tìm thấy {list.Count} thay đổi. Thêm thành check cho task này?\n\n{preview}{(list.Count > 12 ? "\n..." : "")}\n\nBạn nên xem lại và xóa check không cần thiết.",
                    "Sinh check", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            int first = _selTask.Checks.Count;
            _selTask.Checks.AddRange(list);
            MarkDirty();
            ReloadChecks(first);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Sinh check - lỗi"); }
        finally { if (tempOriginal != null) try { File.Delete(tempOriginal); } catch { } }
    }

    // ================= từ file Excel có sẵn, kiểm định, ảnh chuẩn =================
    /// <summary>Tạo đề mới bắt đầu từ một file Excel bài tập có sẵn (chưa làm): file này trở thành file mẫu của project 1.</summary>
    void NewFromExcel()
    {
        if (!ConfirmDiscard()) return;
        using var od = new OpenFileDialog { Title = "Chọn file Excel bài tập (bản CHƯA làm)", Filter = "Excel (*.xlsx;*.xlsm)|*.xlsx;*.xlsm", CheckFileExists = true };
        if (od.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            ResetModel();
            var name = Path.GetFileNameWithoutExtension(od.FileName);
            string sheets;
            using (var pk = new Pkg(od.FileName)) sheets = string.Join(", ", pk.Sheets.Select(s => s.Name));
            var p = _exam.Projects[0];
            _exam.Id = ExamLibrary.Sanitize(name).ToLowerInvariant() + "-01";
            _exam.Title = name;
            p.Title = name;
            p.Workbook = null;
            p.Overview = "This workbook contains the worksheets: " + sheets + ".";
            _templates[p] = od.FileName;
            _dirty = true;
            UpdateTitle();
            RebuildTree(p);
            MessageBox.Show(this,
                "Đã dùng file Excel làm file mẫu của Project 1.\n\nBước tiếp theo cho mỗi task:\n" +
                "1. Chọn task, viết đề bài (và lời giải nếu muốn).\n" +
                "2. Làm task đó trên MỘT BẢN SAO của file mẫu rồi lưu (file đáp án).\n" +
                "3. Bấm \"Sinh check bằng so sánh 2 file…\" (file gốc = file mẫu, file đáp án = bản vừa làm) -> xem lại, xóa check thừa, chỉnh điểm.\n" +
                "4. Cuối cùng bấm \"Kiểm định đề…\" với file đáp án làm đủ mọi task: file đáp án phải đạt trọn điểm, file mẫu thì không.",
                "Đề từ file Excel");
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Đề từ file Excel - lỗi"); }
    }

    /// <summary>Kiểm định project đang chọn: chấm file mẫu và file đáp án với cùng bộ check để phát hiện check lỏng / sai.</summary>
    void AuditProject()
    {
        var p = _selProject ?? _exam.Projects.FirstOrDefault();
        if (p == null) return;
        string? tmpTemplate = null;
        try
        {
            string template;
            if (p.Workbook != null)
            {
                tmpTemplate = Path.Combine(Path.GetTempPath(), "audit_" + Guid.NewGuid().ToString("N") + ".xlsx");
                WorkbookBuilder.Build(p.Workbook, tmpTemplate, p.Files);
                template = tmpTemplate;
            }
            else if (_templates.TryGetValue(p, out var tp) && File.Exists(tp)) template = tp;
            else { MessageBox.Show(this, "Project này chưa có file mẫu.", "Kiểm định"); return; }

            using var od = new OpenFileDialog
            {
                Title = $"Chọn file ĐÁP ÁN của project \"{p.Title}\" (đã làm đúng TOÀN BỘ các task)",
                Filter = "Excel (*.xlsx;*.xlsm)|*.xlsx;*.xlsm", CheckFileExists = true
            };
            if (od.ShowDialog(this) != DialogResult.OK) return;
            var items = ExamAudit.Audit(p, template, od.FileName);
            new TextReportForm($"Kiểm định: {p.Title}", ExamAudit.Report(items)).Show(this);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Kiểm định - lỗi"); }
        finally { if (tmpTemplate != null) try { File.Delete(tmpTemplate); } catch { } }
    }

    /// <summary>Đóng gói bài giao (.expractice): đề + file mẫu + thông tin LMS, ký bằng khoá riêng nếu có. Gửi file này cho học viên hoặc tải lên LMS.</summary>
    void ExportPackage()
    {
        if (!Save()) return;
        using var f = new PackageForm(_exam.Id, _exam.Title);
        if (f.ShowDialog(this) != DialogResult.OK) return;
        using var sd = new SaveFileDialog { Title = "Lưu gói giao bài", Filter = "Gói giao bài (*.mospractice)|*.mospractice|Gói cũ (*.expractice)|*.expractice", DefaultExt = "mospractice", AddExtension = true, FileName = ExamLibrary.Sanitize(_exam.Id) + ".mospractice" };
        if (sd.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var key = f.KeyPath.Length > 0 ? File.ReadAllText(f.KeyPath) : null;
            var m = AssignmentPackage.Create(sd.FileName, _filePath!, f.Lms, key);
            MessageBox.Show(this, $"Đã tạo {sd.FileName}\nĐề: {m.ExamId}, {m.Files.Count} file, {(m.Signature != "" ? "đã ký (khoá " + m.KeyId + ")" : "KHÔNG ký")}.\n\nHọc viên bấm đúp file này (hoặc tải qua LMS) là vào làm bài.", "Gói giao bài");
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Gói giao bài - lỗi"); }
    }

    /// <summary>Nhập đề từ CSV hoặc sheet Excel: mỗi dòng một check (xem README / ExamCsv).</summary>
    void ImportCsv()
    {
        if (!ConfirmDiscard()) return;
        using var od = new OpenFileDialog { Title = "Chọn file CSV hoặc Excel chứa đề", Filter = "CSV / Excel (*.csv;*.xlsx)|*.csv;*.xlsx", CheckFileExists = true };
        if (od.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var exam = ExamCsv.ImportFile(od.FileName);
            var dir = Path.GetDirectoryName(od.FileName)!;
            _exam = exam;
            _templates.Clear();
            _previews.Clear();
            foreach (var p in exam.Projects)
            {
                var tpl = string.IsNullOrWhiteSpace(p.Template) ? "" : Path.Combine(dir, p.Template);
                if (tpl != "" && File.Exists(tpl)) _templates[p] = tpl;
                else { p.Template = ""; p.Workbook = WorkbookSpec.FromJson(SampleWorkbookJson); _templates[p] = ""; }
            }
            _filePath = null; _dirty = true;
            UpdateTitle(); RebuildTree(_exam);
            MessageBox.Show(this, $"Đã nhập {exam.Projects.Sum(p => p.Tasks.Count)} task. Project nào chưa có file mẫu được gán workbook ví dụ - hãy sửa dữ liệu ở mục Workbook.", "Nhập đề");
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Nhập đề - lỗi"); }
    }

    void ExportCsv()
    {
        using var sd = new SaveFileDialog { Title = "Xuất đề ra CSV", Filter = "CSV (*.csv)|*.csv", DefaultExt = "csv", AddExtension = true, FileName = ExamLibrary.Sanitize(_exam.Id) + ".csv" };
        if (sd.ShowDialog(this) != DialogResult.OK) return;
        try { File.WriteAllText(sd.FileName, ExamCsv.Export(_exam), new System.Text.UTF8Encoding(true)); MessageBox.Show(this, "Đã xuất " + sd.FileName + "\nMở bằng Excel để sửa hàng loạt rồi dùng \"Nhập đề từ CSV/Excel\".", "Xuất CSV"); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Xuất CSV - lỗi"); }
    }

    void ExportPrint()
    {
        var withSol = MessageBox.Show(this, "Kèm lời giải (bản dành cho giáo viên)?\nChọn No để in bản cho học viên.", "In đề", MessageBoxButtons.YesNo) == DialogResult.Yes;
        using var sd = new SaveFileDialog { Title = "Xuất đề để in", Filter = "HTML (*.html)|*.html", DefaultExt = "html", AddExtension = true, FileName = ExamLibrary.Sanitize(_exam.Id) + (withSol ? "-giao-vien" : "") + ".html" };
        if (sd.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            File.WriteAllText(sd.FileName, ExamPrint.ToHtml(_exam, withSol, Loc.Lang), new System.Text.UTF8Encoding(true));
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(sd.FileName) { UseShellExecute = true });
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "In đề - lỗi"); }
    }

    /// <summary>Kiểm định mọi đề trong thư viện bằng file đáp án JSON (answers\\*.answer.json): dựng mẫu + đáp án, Excel tính công thức, chấm bằng bộ chấm thật.</summary>
    void AuditEverything()
    {
        try
        {
            Cursor = Cursors.WaitCursor;
            var report = AuditAll.Run();
            Cursor = Cursors.Default;
            new TextReportForm("Kiểm định tất cả đề", report).Show(this);
        }
        catch (Exception ex) { Cursor = Cursors.Default; MessageBox.Show(this, ex.Message, "Kiểm định tất cả đề - lỗi"); }
    }

    /// <summary>Chụp ảnh chuẩn cho check imageMatch đang chọn từ workbook đang mở trong Excel (bản đã làm đúng).</summary>
    void CaptureReferenceImage()
    {
        if (_selCheck == null || _selTask == null || _selProject == null || _selCheck.Type != "imageMatch")
        {
            MessageBox.Show(this, "Hãy chọn một check loại \"So khớp ảnh chụp (imageMatch)\" và điền Sheet, Property (chart/range), Target hoặc Range.", "Ảnh chuẩn");
            return;
        }
        try
        {
            dynamic app = ExcelDnaUtil.Application;
            dynamic wb = app.ActiveWorkbook;
            if (wb == null) { MessageBox.Show(this, "Hãy mở workbook ĐÃ LÀM ĐÚNG trong Excel rồi bấm lại.", "Ảnh chuẩn"); return; }
            var kind = ImageExporter.KindOf(_selCheck);
            var key = ImageExporter.KeyOf(_selCheck);
            var tmp = Path.Combine(Path.GetTempPath(), "ref_" + Guid.NewGuid().ToString("N") + ".png");
            if (!ImageExporter.ExportOne(wb, _selCheck.Sheet, kind, key, tmp)) { MessageBox.Show(this, "Không dựng được ảnh. Kiểm tra Sheet và chart/vùng ô.", "Ảnh chuẩn"); return; }
            var name = $"ref_{ExamLibrary.Sanitize(_selTask.Id)}_{_selTask.Checks.IndexOf(_selCheck) + 1}.png";
            var spec = new FileSpec { Name = name, Base64 = Convert.ToBase64String(File.ReadAllBytes(tmp)) };
            try { File.Delete(tmp); } catch { }
            _selProject.Files ??= new List<FileSpec>();
            _selProject.Files.RemoveAll(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
            _selProject.Files.Add(spec);
            ExamPaths.WriteFiles(new[] { spec });
            _selCheck.Expected = name;
            _fExpected.Text = name;
            MarkDirty();
            ReloadFiles(_selProject);
            MessageBox.Show(this, "Đã lưu ảnh chuẩn \"" + name + "\" vào tệp đính kèm của project và gán cho check.", "Ảnh chuẩn");
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Ảnh chuẩn - lỗi"); }
    }

    // ================= tệp đính kèm & chấm thử =================
    void ReloadFiles(ProjectDef p)
    {
        _depth++;
        try
        {
            _lstFiles.Items.Clear();
            if (p.Files != null)
                foreach (var f in p.Files) _lstFiles.Items.Add($"{f.Name}   ({(f.Text != null ? f.Text.Length + " ký tự" : "nhị phân")})");
        }
        finally { _depth--; }
    }

    static readonly string[] TextExts = { ".csv", ".txt", ".tsv", ".json", ".xml", ".md", ".html", ".htm" };

    /// <summary>Thêm tệp (vd Accessories.csv) vào project: nội dung được nhúng vào đề và ghi ra thư mục ExcelPracticeFiles khi làm bài.</summary>
    void AddAttachment()
    {
        if (_selProject == null) return;
        using var od = new OpenFileDialog { Title = "Chọn tệp đính kèm cho project", CheckFileExists = true };
        if (od.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var name = Path.GetFileName(od.FileName);
            var spec = new FileSpec { Name = name };
            if (TextExts.Contains(Path.GetExtension(name).ToLowerInvariant())) spec.Text = File.ReadAllText(od.FileName);
            else spec.Base64 = Convert.ToBase64String(File.ReadAllBytes(od.FileName));
            _selProject.Files ??= new List<FileSpec>();
            _selProject.Files.RemoveAll(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
            _selProject.Files.Add(spec);
            MarkDirty();
            ReloadFiles(_selProject);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Thêm tệp - lỗi"); }
    }

    void RemoveAttachment()
    {
        if (_selProject?.Files == null || _lstFiles.SelectedIndex < 0 || _lstFiles.SelectedIndex >= _selProject.Files.Count) return;
        _selProject.Files.RemoveAt(_lstFiles.SelectedIndex);
        if (_selProject.Files.Count == 0) _selProject.Files = null;
        MarkDirty();
        ReloadFiles(_selProject);
    }

    /// <summary>Chấm các check của task đang chọn trên một file Excel bất kỳ (thường là file đáp án) để kiểm tra check có đúng không.</summary>
    void TestOnFile()
    {
        if (_selTask == null) return;
        using var od = new OpenFileDialog { Title = "Chọn file Excel đáp án để chấm thử", Filter = "Excel (*.xlsx;*.xlsm)|*.xlsx;*.xlsm", CheckFileExists = true };
        if (od.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var r = Grader.GradeTask(od.FileName, _selTask);
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"Kết quả: {r.Earned}/{r.Max} điểm  -  {(r.FullyCorrect ? "task ĐÚNG" : "task chưa đúng")}");
            sb.AppendLine();
            foreach (var c in r.Checks) sb.AppendLine($"{(c.Passed ? "[Đạt]  " : "[Sai]  ")} {c.Message}");
            MessageBox.Show(this, sb.ToString(), "Chấm thử");
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Chấm thử - lỗi"); }
    }

    // ================= ví dụ =================
    static string ExamplePath() =>
        Path.Combine(Path.GetDirectoryName(ExcelDnaUtil.XllPath) ?? "", "Examples", "example-exam.json");

    /// <summary>Nạp đề ví dụ đi kèm add-in như một đề mới chưa lưu (để xem cấu trúc và sửa thử).</summary>
    void LoadExample()
    {
        if (!ConfirmDiscard()) return;
        var p = ExamplePath();
        if (!File.Exists(p)) { MessageBox.Show(this, "Không thấy file ví dụ:\n" + p, "Ví dụ"); return; }
        LoadFile(p, asNew: true);
    }

    void SaveExampleJson()
    {
        var src = ExamplePath();
        if (!File.Exists(src)) { MessageBox.Show(this, "Không thấy file ví dụ:\n" + src, "Ví dụ"); return; }
        ExamLibrary.EnsureDefaultDir();
        using var sd = new SaveFileDialog
        {
            Title = "Lưu JSON ví dụ để tự chỉnh sửa",
            Filter = "Đề thi (*.json)|*.json",
            DefaultExt = "json",
            FileName = "example-exam.json",
            InitialDirectory = ExamLibrary.DefaultDir,
            OverwritePrompt = true
        };
        if (sd.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            File.Copy(src, sd.FileName, true);
            MessageBox.Show(this, "Đã lưu:\n" + sd.FileName + "\n\nSửa bằng trình soạn thảo bất kỳ rồi dùng \"Mở / nhập JSON…\" hoặc \"Nhập đề\" ở khung đề.", "Ví dụ");
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Ví dụ - lỗi"); }
    }

    // ================= file mẫu =================
    string TemplateName(ProjectDef p)
    {
        var ext = p.Workbook == null && _templates.TryGetValue(p, out var tp) && tp.EndsWith(".xlsm", StringComparison.OrdinalIgnoreCase) ? ".xlsm" : ".xlsx";
        return $"{ExamLibrary.Sanitize(_exam.Id)}_{ExamLibrary.Sanitize(p.Id)}{ext}";
    }

    void SetTemplate(string path)
    {
        if (_selProject == null) return;
        _templates[_selProject] = path;
        _txtTemplate.Text = path;
        MarkDirty();
    }

    void PickTemplate()
    {
        if (_selProject == null) return;
        using var od = new OpenFileDialog { Title = "Chọn file mẫu (.xlsx / .xlsm)", Filter = "Excel (*.xlsx;*.xlsm)|*.xlsx;*.xlsm", CheckFileExists = true };
        if (od.ShowDialog(this) == DialogResult.OK) SetTemplate(od.FileName);
    }

    void CreateBlankTemplate()
    {
        if (_selProject == null) return;
        ExamLibrary.EnsureDefaultDir();
        using var sd = new SaveFileDialog
        {
            Title = "Tạo file mẫu trống - lưu vào đâu?",
            Filter = "Excel (*.xlsx)|*.xlsx",
            DefaultExt = "xlsx",
            FileName = TemplateName(_selProject),
            InitialDirectory = ExamLibrary.DefaultDir,
            OverwritePrompt = true
        };
        if (sd.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            WorkbookBuilder.Build(new WorkbookSpec { Sheets = { new SheetSpec { Name = "Sheet1" } } }, sd.FileName);
            SetTemplate(sd.FileName);
            OpenInExcel(sd.FileName);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Tạo file mẫu - lỗi"); }
    }

    void OpenTemplateInExcel()
    {
        if (_selProject == null) return;
        if (!_templates.TryGetValue(_selProject, out var path) || !File.Exists(path))
        {
            MessageBox.Show(this, "Project này chưa có file mẫu.", "Mở trong Excel");
            return;
        }
        OpenInExcel(path);
    }

    static void OpenInExcel(string path)
    {
        try
        {
            dynamic app = ExcelDnaUtil.Application;
            app.Workbooks.Open(path);
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Mở trong Excel"); }
    }

    // ================= đề: mới / mở / lưu / kiểm tra / xuất gói =================
    bool ConfirmDiscard() =>
        !_dirty || MessageBox.Show(this, "Đề hiện tại chưa lưu. Bỏ thay đổi?", "Exam Builder", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;

    void NewFile()
    {
        if (ConfirmDiscard()) ResetModel();
    }

    void OpenFile()
    {
        if (!ConfirmDiscard()) return;
        using var od = new OpenFileDialog
        {
            Title = "Mở file đề để sửa",
            Filter = "Đề thi (*.json)|*.json",
            InitialDirectory = Directory.Exists(ExamLibrary.DefaultDir) ? ExamLibrary.DefaultDir : "",
            CheckFileExists = true
        };
        if (od.ShowDialog(this) == DialogResult.OK) LoadFile(od.FileName);
    }

    void LoadFile(string path, bool asNew = false)
    {
        try
        {
            var ex = Exam.Load(path);
            var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
            _exam = ex;
            _templates.Clear();
            foreach (var p in ex.Projects)
            {
                var tp = Path.Combine(dir, p.Template ?? "");
                _templates[p] = !string.IsNullOrEmpty(p.Template) && File.Exists(tp) ? tp : "";
            }
            // đề có sẵn (cạnh add-in) không ghi đè trực tiếp: buộc "Lưu thành..."
            _filePath = asNew || ExamLibrary.SamePath(dir, Session.ExamsDir()) ? null : Path.GetFullPath(path);
            _dirty = asNew;
            UpdateTitle();
            RebuildTree(_exam);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Mở đề - lỗi");
        }
    }

    List<string> AllProblems()
    {
        foreach (var p in _exam.Projects) p.Template = TemplateName(p);   // tên file mẫu sẽ dùng khi lưu
        var errs = ExamValidator.Validate(_exam, null);
        foreach (var p in _exam.Projects)
        {
            if (p.Workbook != null)
            {
                var probe = Path.Combine(Path.GetTempPath(), "probe_" + Guid.NewGuid().ToString("N") + ".xlsx");
                try { WorkbookBuilder.Build(p.Workbook, probe, p.Files); }
                catch (Exception ex) { errs.Add($"Project \"{p.Title}\": dữ liệu workbook lỗi - {ex.Message}"); }
                finally { try { File.Delete(probe); } catch { } }
                continue;
            }
            _templates.TryGetValue(p, out var path);
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                errs.Add($"Project \"{p.Title}\": chưa chọn file mẫu .xlsx (hoặc file không còn tồn tại).");
        }
        return errs;
    }

    void ValidateExam()
    {
        var errs = AllProblems();
        MessageBox.Show(this,
            errs.Count == 0 ? "Đề hợp lệ." : $"Có {errs.Count} vấn đề:\n\n" + string.Join("\n", errs.Take(20)),
            "Kiểm tra đề");
    }

    bool PreSaveCheck()
    {
        var errs = AllProblems();
        if (errs.Count == 0) return true;
        MessageBox.Show(this, $"Chưa thể lưu, đề còn {errs.Count} vấn đề:\n\n" + string.Join("\n", errs.Take(20)), "Lưu đề");
        return false;
    }

    bool Save() => _filePath == null ? SaveAs() : PreSaveCheck() && WriteTo(_filePath);

    bool SaveAs()
    {
        if (!PreSaveCheck()) return false;
        ExamLibrary.EnsureDefaultDir();
        using var sd = new SaveFileDialog
        {
            Title = "Lưu đề thi (các file mẫu .xlsx sẽ được lưu cùng thư mục)",
            Filter = "Đề thi (*.json)|*.json",
            DefaultExt = "json",
            FileName = ExamLibrary.Sanitize(_exam.Id) + ".json",
            InitialDirectory = _filePath != null ? Path.GetDirectoryName(_filePath)! : ExamLibrary.DefaultDir,
            OverwritePrompt = true
        };
        return sd.ShowDialog(this) == DialogResult.OK && WriteTo(sd.FileName);
    }

    bool WriteTo(string path)
    {
        try
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
            Directory.CreateDirectory(dir);

            var overwrites = new List<string>();
            foreach (var p in _exam.Projects)
            {
                if (p.Workbook != null) continue;   // file tự dựng thì luôn được tạo lại
                var dest = Path.Combine(dir, p.Template);
                if (File.Exists(dest) && !ExamLibrary.SamePath(dest, _templates[p])) overwrites.Add(p.Template);
            }
            if (overwrites.Count > 0 &&
                MessageBox.Show(this, "Các file mẫu sau đã tồn tại ở nơi lưu và sẽ bị ghi đè:\n" + string.Join("\n", overwrites) + "\n\nTiếp tục?",
                    "Lưu đề", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return false;

            foreach (var p in _exam.Projects)
            {
                var dest = Path.Combine(dir, p.Template);
                if (p.Workbook != null) WorkbookBuilder.Build(p.Workbook, dest, p.Files);   // tự dựng .xlsx từ dữ liệu JSON
                else ExamLibrary.CopyShared(_templates[p], dest);
                _templates[p] = dest;
            }
            _exam.Save(path);
            _filePath = Path.GetFullPath(path);
            _dirty = false;
            UpdateTitle();
            ExamLibrary.AddFile(_filePath);
            Saved?.Invoke(_filePath);
            MessageBox.Show(this, "Đã lưu đề:\n" + _filePath + "\n\nĐề đã xuất hiện trong danh sách ở khung đề.", "Lưu đề");
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Lưu đề - lỗi");
            return false;
        }
    }

    void ExportZip()
    {
        if (_filePath == null || _dirty)
        {
            MessageBox.Show(this, "Hãy lưu đề trước khi xuất gói.", "Xuất gói");
            return;
        }
        using var sd = new SaveFileDialog
        {
            Title = "Xuất gói đề (.zip) để chia sẻ",
            Filter = "Gói đề (*.zip)|*.zip",
            DefaultExt = "zip",
            FileName = Path.GetFileNameWithoutExtension(_filePath) + ".zip",
            OverwritePrompt = true
        };
        if (sd.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var dir = Path.GetDirectoryName(_filePath)!;
            var files = new List<string> { Path.GetFileName(_filePath) };
            files.AddRange(_exam.Projects.Select(p => p.Template));
            if (File.Exists(sd.FileName)) File.Delete(sd.FileName);
            using (var za = ZipFile.Open(sd.FileName, ZipArchiveMode.Create))
            {
                foreach (var name in files)
                {
                    var tmp = Path.Combine(Path.GetTempPath(), "pack_" + Guid.NewGuid().ToString("N"));
                    try
                    {
                        ExamLibrary.CopyShared(Path.Combine(dir, name), tmp);   // đọc được cả khi Excel đang mở file
                        za.CreateEntryFromFile(tmp, name);
                    }
                    finally { try { File.Delete(tmp); } catch { } }
                }
            }
            MessageBox.Show(this, "Đã xuất gói:\n" + sd.FileName + "\n\nNgười khác chỉ cần chọn \"Nhập đề\" và chọn file .zip này.", "Xuất gói");
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Xuất gói - lỗi"); }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_dirty && e.CloseReason == CloseReason.UserClosing &&
            MessageBox.Show(this, "Đề chưa lưu. Đóng và bỏ thay đổi?", "Exam Builder", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            e.Cancel = true;
        base.OnFormClosing(e);
    }
}

/// <summary>Hộp thoại chọn file đáp án + vùng để tự sinh check.</summary>
sealed class CaptureDialog : Form
{
    readonly TextBox _file = new() { Width = 400 };
    readonly TextBox _sheet = new() { Width = 220 };
    readonly TextBox _range = new() { Width = 220 };
    readonly CheckBox _cVal = new() { Text = "Giá trị / công thức", Checked = true, AutoSize = true };
    readonly CheckBox _cNum = new() { Text = "Định dạng số", Checked = true, AutoSize = true };
    readonly CheckBox _cFill = new() { Text = "Màu nền", Checked = true, AutoSize = true };
    readonly CheckBox _cBold = new() { Text = "In đậm", Checked = true, AutoSize = true };
    readonly CheckBox _cAlign = new() { Text = "Căn lề ngang", Checked = true, AutoSize = true };
    readonly CheckBox _cMerge = new() { Text = "Ô gộp (merge)", Checked = true, AutoSize = true };

    public string FilePath => _file.Text.Trim();
    public string Sheet => _sheet.Text.Trim();
    public string RangeText => _range.Text.Trim();
    public CaptureOptions Options { get; private set; }

    public CaptureDialog(string? initialFile)
    {
        Text = "Tạo check từ file đáp án";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(580, 360);
        _file.Text = initialFile ?? "";

        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(14) };
        panel.Controls.Add(new Label
        {
            Text = "Làm đúng task trên một bản sao của file mẫu, lưu lại, rồi chọn file đó ở đây. " +
                   "Tool đọc vùng bạn chỉ định và tự sinh các check tương ứng.",
            AutoSize = true,
            MaximumSize = new Size(540, 0),
            Margin = new Padding(0, 0, 0, 10)
        });

        var browse = new Button { Text = "Chọn…", AutoSize = true };
        browse.Click += (s, e) =>
        {
            using var od = new OpenFileDialog { Filter = "Excel (*.xlsx;*.xlsm)|*.xlsx;*.xlsm", CheckFileExists = true };
            if (od.ShowDialog(this) == DialogResult.OK) _file.Text = od.FileName;
        };
        var r1 = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        r1.Controls.AddRange(new Control[] { new Label { Text = "File đáp án:", AutoSize = true, Margin = new Padding(0, 7, 8, 0) }, _file, browse });
        var r2 = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        r2.Controls.AddRange(new Control[] { new Label { Text = "Tên sheet:", AutoSize = true, Margin = new Padding(0, 7, 8, 0) }, _sheet });
        var r3 = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        r3.Controls.AddRange(new Control[] { new Label { Text = "Vùng cần đọc (vd F4:F7):", AutoSize = true, Margin = new Padding(0, 7, 8, 0) }, _range });
        panel.Controls.AddRange(new Control[] { r1, r2, r3 });

        panel.Controls.Add(new Label { Text = "Sinh check cho:", AutoSize = true, Margin = new Padding(0, 12, 0, 2) });
        panel.Controls.AddRange(new Control[] { _cVal, _cNum, _cFill, _cBold, _cAlign, _cMerge });

        var ok = new Button { Text = "Tạo check", AutoSize = true, Margin = new Padding(0, 14, 8, 0) };
        var cancel = new Button { Text = "Hủy", AutoSize = true, Margin = new Padding(0, 14, 0, 0) };
        ok.Click += (s, e) => OnOk();
        cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; };
        var r4 = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        r4.Controls.AddRange(new Control[] { ok, cancel });
        panel.Controls.Add(r4);
        Controls.Add(panel);
        AcceptButton = ok;
        CancelButton = cancel;
    }

    void OnOk()
    {
        if (!File.Exists(FilePath)) { MessageBox.Show(this, "Hãy chọn file đáp án (.xlsx) hợp lệ.", "Tạo check"); return; }
        if (Sheet.Length == 0 || RangeText.Length == 0) { MessageBox.Show(this, "Nhập tên sheet và vùng cần đọc.", "Tạo check"); return; }
        var o = CaptureOptions.None;
        if (_cVal.Checked) o |= CaptureOptions.Values;
        if (_cNum.Checked) o |= CaptureOptions.NumberFormat;
        if (_cFill.Checked) o |= CaptureOptions.Fill;
        if (_cBold.Checked) o |= CaptureOptions.Bold;
        if (_cAlign.Checked) o |= CaptureOptions.Alignment;
        if (_cMerge.Checked) o |= CaptureOptions.Merged;
        Options = o;
        DialogResult = DialogResult.OK;
    }
}

/// <summary>Cửa sổ chỉ đọc hiện một báo cáo văn bản (vd kết quả kiểm định đề).</summary>
sealed class TextReportForm : Form
{
    public TextReportForm(string title, string text)
    {
        Text = title;
        Width = 900;
        Height = 640;
        StartPosition = FormStartPosition.CenterParent;
        Controls.Add(new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false,
            Font = new Font("Consolas", 10), Text = text.Replace("\r\n", "\n").Replace("\n", "\r\n")
        });
    }
}
