using System.Drawing;
using System.Windows.Forms;
using ExamEngine;

namespace ExcelPractice;

sealed class PracticeConfig
{
    public HashSet<string> Objectives { get; } = new();
    public int Count { get; set; } = 10;
    /// <summary>all = mọi task phù hợp | due = chưa thuộc (sai hoặc đến hạn ôn) | wrong = lần gần nhất làm sai</summary>
    public string Mode { get; set; } = "all";
    public bool Shuffle { get; set; } = true;
}

sealed record PracticeCand(Exam Exam, string Dir, ProjectDef Project, TaskDef Task);

/// <summary>Ghép một đề ôn tập từ ngân hàng các đề trong thư viện: lọc theo nhóm kỹ năng, task từng sai hoặc đến hạn ôn (Leitner).</summary>
static class PracticeComposer
{
    public static List<PracticeCand> Candidates()
    {
        var list = new List<PracticeCand>();
        foreach (var e in ExamLibrary.List(Session.ExamsDir()))
        {
            try
            {
                var ex = Exam.Load(e.FilePath);
                var dir = Path.GetDirectoryName(e.FilePath)!;
                foreach (var p in ex.Projects)
                    foreach (var t in p.Tasks)
                        list.Add(new PracticeCand(ex, dir, p, t));
            }
            catch { /* bỏ qua đề hỏng */ }
        }
        return list;
    }

    public static string ObjectiveOf(TaskDef t) => string.IsNullOrWhiteSpace(t.Objective) ? Reporting.NoObjective : t.Objective!;

    public static List<PracticeCand> Filter(List<PracticeCand> all, PracticeConfig cfg)
    {
        var stats = StatsStore.Load();
        return all.Where(c =>
        {
            if (!cfg.Objectives.Contains(ObjectiveOf(c.Task))) return false;
            stats.TryGetValue(StatsStore.Key(c.Exam.Id, c.Task.Id), out var s);
            return cfg.Mode switch
            {
                "due" => StatsStore.IsDue(s),
                "wrong" => s != null && !s.LastCorrect,
                _ => true
            };
        }).ToList();
    }

    public static (Exam? exam, int tasks) Build(PracticeConfig cfg)
    {
        var pool = Filter(Candidates(), cfg);
        if (pool.Count == 0) return (null, 0);
        var rnd = new Random();
        var picked = (cfg.Shuffle ? pool.OrderBy(_ => rnd.Next()) : pool.AsEnumerable()).Take(Math.Max(1, cfg.Count)).ToList();

        var projects = new List<ProjectDef>();
        foreach (var grp in picked.GroupBy(c => (c.Exam.Id, c.Project.Id)))
        {
            var first = grp.First();
            var src = first.Project;
            var keep = new HashSet<string>(grp.Select(c => c.Task.Id));
            projects.Add(new ProjectDef
            {
                Id = first.Exam.Id + "-" + src.Id,
                Title = src.Title, Overview = src.Overview, Template = src.Template, Workbook = src.Workbook, Files = src.Files, I18n = src.I18n,
                BaseDir = first.Dir, SourceExamId = first.Exam.Id,
                Tasks = src.Tasks.Where(t => keep.Contains(t.Id)).ToList()
            });
        }
        var exam = new Exam
        {
            Id = "practice-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"),
            Title = $"{L.P("Ôn tập", "Practice")}: {picked.Count} task",
            DurationMinutes = Math.Max(10, picked.Count * 2),
            Projects = projects
        };
        return (exam, picked.Count);
    }
}

/// <summary>Hộp thoại chọn nhóm kỹ năng, số task và kiểu lọc cho buổi ôn tập.</summary>
sealed class PracticeForm : Form
{
    readonly CheckedListBox _objs = new() { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
    readonly NumericUpDown _count = new() { Minimum = 1, Maximum = 100, Value = 10, Width = 70 };
    readonly ComboBox _mode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 330 };
    readonly CheckBox _shuffle = new() { Checked = true, AutoSize = true };
    readonly Label _info = new() { AutoSize = true, MaximumSize = new Size(520, 0), Margin = new Padding(0, 8, 0, 0) };
    readonly List<PracticeCand> _all = PracticeComposer.Candidates();
    readonly List<string> _keys = new();

    public PracticeConfig Config { get; } = new();

    public PracticeForm()
    {
        Text = L.P("Ôn theo chủ đề", "Practice by topic");
        Width = 640;
        Height = 560;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;

        var stats = StatsStore.Load();
        foreach (var g in _all.GroupBy(c => PracticeComposer.ObjectiveOf(c.Task)).OrderBy(g => g.Key))
        {
            int due = g.Count(c => { stats.TryGetValue(StatsStore.Key(c.Exam.Id, c.Task.Id), out var s); return StatsStore.IsDue(s); });
            _keys.Add(g.Key);
            _objs.Items.Add($"{g.Key}   ({g.Count()} task, {due} {L.P("cần ôn", "due")})", false);
        }
        _mode.Items.AddRange(new object[]
        {
            L.P("Tất cả task trong nhóm đã chọn", "All tasks in the selected topics"),
            L.P("Task chưa thuộc (sai hoặc đến hạn ôn lại)", "Tasks not learned yet (wrong or due for review)"),
            L.P("Chỉ task lần gần nhất làm sai", "Only tasks I got wrong last time")
        });
        _mode.SelectedIndex = 1;
        _shuffle.Text = L.P("Trộn ngẫu nhiên", "Shuffle randomly");

        var top = new Label { Text = L.P("Chọn nhóm kỹ năng cần ôn:", "Choose the topics to practice:"), Dock = DockStyle.Top, Height = 26, Padding = new Padding(8, 6, 0, 0) };
        var all = new Button { Text = L.P("Chọn tất cả", "Select all"), AutoSize = true };
        var none = new Button { Text = L.P("Bỏ chọn", "Clear"), AutoSize = true };
        all.Click += (s, e) => { for (int i = 0; i < _objs.Items.Count; i++) _objs.SetItemChecked(i, true); Recount(); };
        none.Click += (s, e) => { for (int i = 0; i < _objs.Items.Count; i++) _objs.SetItemChecked(i, false); Recount(); };
        var topButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 36, Padding = new Padding(4, 2, 0, 0) };
        topButtons.Controls.AddRange(new Control[] { all, none });

        var left = new Panel { Dock = DockStyle.Fill };
        left.Controls.Add(_objs);
        left.Controls.Add(topButtons);
        left.Controls.Add(top);

        var opts = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 170, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(10) };
        var r1 = new FlowLayoutPanel { AutoSize = true };
        r1.Controls.AddRange(new Control[] { new Label { Text = L.P("Số task:", "Number of tasks:"), AutoSize = true, Margin = new Padding(0, 6, 6, 0) }, _count });
        var ok = new Button { Text = L.P("Bắt đầu ôn tập", "Start practice"), AutoSize = true, Margin = new Padding(0, 10, 8, 0) };
        var cancel = new Button { Text = L.P("Hủy", "Cancel"), AutoSize = true, Margin = new Padding(0, 10, 0, 0) };
        ok.Click += (s, e) => OnOk();
        cancel.Click += (s, e) => DialogResult = DialogResult.Cancel;
        var r2 = new FlowLayoutPanel { AutoSize = true };
        r2.Controls.AddRange(new Control[] { ok, cancel });
        opts.Controls.AddRange(new Control[] { r1, _mode, _shuffle, _info, r2 });

        Controls.Add(left);
        Controls.Add(opts);
        _objs.ItemCheck += (s, e) => BeginInvoke(new Action(Recount));
        _mode.SelectedIndexChanged += (s, e) => Recount();
        Recount();
    }

    PracticeConfig Collect()
    {
        var c = new PracticeConfig { Count = (int)_count.Value, Shuffle = _shuffle.Checked, Mode = _mode.SelectedIndex switch { 1 => "due", 2 => "wrong", _ => "all" } };
        for (int i = 0; i < _objs.Items.Count; i++) if (_objs.GetItemChecked(i)) c.Objectives.Add(_keys[i]);
        return c;
    }

    void Recount()
    {
        var c = Collect();
        int n = PracticeComposer.Filter(_all, c).Count;
        _info.Text = c.Objectives.Count == 0
            ? L.P("Hãy chọn ít nhất một nhóm kỹ năng.", "Select at least one topic.")
            : L.P($"Có {n} task phù hợp. Mỗi project giữ nguyên file mẫu của nó; các task chọn từ cùng một project sẽ làm chung một workbook.",
                  $"{n} matching tasks. Each project keeps its own workbook; tasks from the same project share one workbook.");
    }

    void OnOk()
    {
        var c = Collect();
        if (c.Objectives.Count == 0) { MessageBox.Show(this, L.P("Hãy chọn ít nhất một nhóm kỹ năng.", "Select at least one topic."), Text); return; }
        if (PracticeComposer.Filter(_all, c).Count == 0) { MessageBox.Show(this, L.P("Không có task nào phù hợp với lựa chọn này.", "No task matches this selection."), Text); return; }
        Config.Objectives.UnionWith(c.Objectives);
        Config.Count = c.Count; Config.Mode = c.Mode; Config.Shuffle = c.Shuffle;
        DialogResult = DialogResult.OK;
    }
}
