using System.Drawing;
using System.Windows.Forms;
using ExamEngine;

namespace ExcelPractice;

/// <summary>Học viên: kết nối LMS, xem danh sách bài được giao, bấm "Tải và làm bài".</summary>
sealed class LmsForm : Form
{
    readonly TextBox _url = new() { Width = 360 }, _token = new() { Width = 360, UseSystemPasswordChar = true }, _code = new() { Width = 160 };
    readonly ListView _list = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true, HideSelection = false };
    readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 24, Padding = new Padding(6, 4, 0, 0) };
    List<LmsAssignment> _items = new();

    public LmsForm()
    {
        Text = L.P("Bài tập từ LMS", "Assignments from the LMS");
        Width = 880; Height = 560; StartPosition = FormStartPosition.CenterScreen;
        var (url, token, code) = ExamLibrary.GetLms();
        _url.Text = url; _token.Text = token; _code.Text = code;

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 74, Padding = new Padding(8) };
        top.Controls.Add(new Label { Text = L.P("Địa chỉ LMS:", "LMS address:"), AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
        top.Controls.Add(_url);
        top.Controls.Add(new Label { Text = "Token:", AutoSize = true, Margin = new Padding(8, 6, 4, 0) });
        top.Controls.Add(_token);
        top.Controls.Add(new Label { Text = L.P("Mã lớp:", "Class code:"), AutoSize = true, Margin = new Padding(0, 10, 4, 0) });
        top.Controls.Add(_code);
        var load = new Button { Text = L.P("Tải danh sách", "Load list"), AutoSize = true, Margin = new Padding(8, 6, 0, 0) };
        load.Click += (s, e) => LoadList();
        top.Controls.Add(load);

        _list.Columns.Add(L.P("Bài tập", "Assignment"), 330); _list.Columns.Add(L.P("Hạn nộp", "Due"), 130); _list.Columns.Add(L.P("Lần nộp", "Attempts"), 80);
        _list.Columns.Add(L.P("Điểm cao nhất", "Best score"), 100); _list.Columns.Add(L.P("Ký", "Signed"), 60);
        _list.DoubleClick += (s, e) => StartSelected();

        var start = new Button { Text = L.P("Tải và làm bài", "Download and start"), AutoSize = true, Margin = new Padding(8) };
        var board = new Button { Text = L.P("Bảng xếp hạng", "Leaderboard"), AutoSize = true, Margin = new Padding(8) };
        start.Click += (s, e) => StartSelected();
        board.Click += (s, e) => ShowBoard();
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48 };
        bottom.Controls.AddRange(new Control[] { start, board });

        Controls.Add(_list);
        Controls.Add(bottom);
        Controls.Add(_status);
        Controls.Add(top);
        Shown += (s, e) => { if (_url.Text.Length > 0) LoadList(); };
    }

    LmsClient Client() { ExamLibrary.SetLms(_url.Text, _token.Text, _code.Text); return new LmsClient(_url.Text, _token.Text); }

    void LoadList()
    {
        if (string.IsNullOrWhiteSpace(_url.Text)) { _status.Text = L.P("Nhập địa chỉ LMS.", "Enter the LMS address."); return; }
        try
        {
            Cursor = Cursors.WaitCursor;
            using var c = Client();
            _items = c.ListAssignments(_code.Text, ExamLibrary.GetStudent().Id);
            _list.Items.Clear();
            foreach (var a in _items)
                _list.Items.Add(new ListViewItem(new[] { a.Title, a.DueAt, a.MaxAttempts > 0 ? $"{a.MyAttempts}/{a.MaxAttempts}" : a.MyAttempts.ToString(), a.MyBestScore?.ToString() ?? "-", a.Signed ? "✓" : "" }));
            _status.Text = L.P($"{_items.Count} bài tập.", $"{_items.Count} assignments.");
        }
        catch (Exception ex) { _status.Text = L.P("Lỗi: ", "Error: ") + ex.Message; }
        finally { Cursor = Cursors.Default; }
    }

    LmsAssignment? Selected() => _list.SelectedIndices.Count == 0 ? null : _items[_list.SelectedIndices[0]];

    void StartSelected()
    {
        var a = Selected();
        if (a == null) { _status.Text = L.P("Chọn một bài tập trong danh sách.", "Select an assignment."); return; }
        try
        {
            Cursor = Cursors.WaitCursor;
            using var c = Client();
            var path = Path.Combine(Path.GetTempPath(), ExamLibrary.Sanitize(a.Id) + AssignmentPackage.Ext);
            c.Download(a.PackageUrl, path);
            if (c.PublicKey() is { Length: > 0 } pem && !ExamLibrary.GetTrustedKeys().Contains(pem.Trim()))
                ExamLibrary.AddTrustedKey(pem);       // khoá công khai của chính LMS mà học viên đã đăng nhập: tin cậy
            Cursor = Cursors.Default;
            Close();
            LmsFlow.ImportAndStart(path, null);
        }
        catch (Exception ex) { Cursor = Cursors.Default; _status.Text = L.P("Lỗi: ", "Error: ") + ex.Message; }
    }

    void ShowBoard()
    {
        var a = Selected();
        if (a == null) return;
        try
        {
            using var c = Client();
            var rows = c.Leaderboard(a.Id);
            var text = string.Join("\r\n", rows.Select(r => $"{r.Rank,3}.  {r.Score,4}   {r.StudentName}  ({r.ClassName})"));
            new TextReportForm(L.P("Bảng xếp hạng: ", "Leaderboard: ") + a.Title, rows.Count == 0 ? L.P("Chưa có ai nộp bài.", "No submissions yet.") : text).Show(this);
        }
        catch (Exception ex) { _status.Text = ex.Message; }
    }
}
