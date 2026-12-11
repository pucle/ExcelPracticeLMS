using System.Drawing;
using System.Net.Http;
using System.Windows.Forms;
using ExamEngine;

namespace ExcelPractice;

/// <summary>
/// Học viên: nhập MSSV, xem danh sách bài được giao, bấm "Tải và làm bài".
/// Không còn phải nhập địa chỉ LMS, token hay mã lớp: địa chỉ lấy từ cấu hình của máy (settings / lms-server.txt / biến môi trường),
/// phiên làm việc do máy chủ cấp theo MSSV, và danh sách bài được máy chủ lọc theo lớp của học viên.
/// </summary>
sealed class LmsForm : Form
{
    readonly TextBox _mssv = new() { Width = 180 };
    readonly TextBox _url = new() { Width = 320, Visible = false };
    readonly Label _urlLabel = new() { Text = "Máy chủ:", AutoSize = true, Margin = new Padding(8, 8, 4, 0), Visible = false };
    readonly LinkLabel _advanced = new() { Text = "Nâng cao", AutoSize = true, Margin = new Padding(10, 8, 0, 0) };
    readonly ListView _list = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true, HideSelection = false };
    readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(6, 4, 6, 0) };
    readonly Button _load = new() { AutoSize = true, Margin = new Padding(8, 3, 0, 0) };
    List<LmsAssignment> _items = new();
    bool _busy;

    public LmsForm()
    {
        Text = L.P("Bài tập từ LMS", "Assignments from the LMS");
        Width = 880; Height = 560; StartPosition = FormStartPosition.CenterScreen;
        var (savedUrl, _, _) = ExamLibrary.GetLms();
        _url.Text = string.IsNullOrWhiteSpace(savedUrl) ? ExamLibrary.ResolveServerUrl(XllDir()) : savedUrl;
        _mssv.Text = ExamLibrary.GetStudent().Id;

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46, Padding = new Padding(8, 8, 8, 0) };
        top.Controls.Add(new Label { Text = L.P("MSSV của bạn:", "Your student ID:"), AutoSize = true, Margin = new Padding(0, 8, 4, 0) });
        top.Controls.Add(_mssv);
        _load.Text = L.P("Tải danh sách", "Load list");
        _load.Click += (s, e) => LoadList();
        top.Controls.Add(_load);
        _advanced.Click += (s, e) => { _url.Visible = _urlLabel.Visible = !_url.Visible; };
        top.Controls.Add(_advanced);
        top.Controls.Add(_urlLabel);
        top.Controls.Add(_url);
        _mssv.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; LoadList(); } };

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
        Shown += (s, e) => { if (_mssv.Text.Trim().Length > 0) LoadList(); else _mssv.Focus(); };
    }

    /// <summary>Thư mục chứa add-in (.xll): nơi gói cài đặt đặt file lms-server.txt.</summary>
    static string XllDir()
    {
        try { return Path.GetDirectoryName(ExcelDna.Integration.ExcelDnaUtil.XllPath) ?? ""; }
        catch { return ""; }
    }

    string ServerUrl() => string.IsNullOrWhiteSpace(_url.Text) ? ExamLibrary.ResolveServerUrl(XllDir()) : ExamLibrary.NormalizeServerUrl(_url.Text);

    /// <summary>Đổi lỗi kỹ thuật thành câu học viên đọc hiểu được và biết cần làm gì.</summary>
    string Explain(Exception ex)
    {
        var e = ex is AggregateException ae && ae.InnerException != null ? ae.InnerException : ex;
        var url = ServerUrl();
        if (e is TaskCanceledException || e is TimeoutException || e.InnerException is TimeoutException)
            return L.P("Máy chủ chưa phản hồi. Nếu lâu không dùng, máy chủ cần 20–40 giây để khởi động: hãy bấm Tải danh sách lại.",
                       "The server did not answer in time. If it was idle it needs 20-40 seconds to wake up: press Load list again.");
        if (e is HttpRequestException hre && hre.StatusCode == null && !hre.Message.StartsWith("MSSV", StringComparison.OrdinalIgnoreCase) && hre.InnerException != null)
        {
            var hint = url.Contains("localhost", StringComparison.OrdinalIgnoreCase)
                ? L.P(" Máy này chưa được cấu hình địa chỉ máy chủ của lớp: nhờ giáo viên cung cấp file lms-server.txt (đặt cạnh add-in) hoặc bấm Nâng cao để nhập.",
                      " This PC has no class server configured: ask your teacher for lms-server.txt or use Advanced.")
                : "";
            return L.P($"Không kết nối được máy chủ ({url}). Kiểm tra kết nối mạng rồi thử lại.{hint}",
                       $"Cannot reach the server ({url}). Check your network and try again.{hint}");
        }
        return e.Message;
    }

    async void LoadList()
    {
        if (_busy) return;
        var mssv = _mssv.Text.Trim();
        if (mssv.Length == 0) { _status.Text = L.P("Nhập MSSV của bạn.", "Enter your student ID."); _mssv.Focus(); return; }
        _busy = true; _load.Enabled = false;
        try
        {
            Cursor = Cursors.WaitCursor;
            _status.Text = L.P("Đang kết nối máy chủ (máy chủ có thể cần 20–40 giây để thức dậy)…", "Connecting (the server may need 20-40 s to wake up)…");
            // Thử địa chỉ đang nhập rồi các địa chỉ đã cấu hình; địa chỉ cũ/sai (localhost, địa chỉ trang web) tự bị bỏ qua.
            var (found, problem) = await ExamLibrary.FindWorkingServerAsync(XllDir(), _url.Visible ? _url.Text : null);
            if (found == null)
            {
                using var ask = new ServerAddressForm(_url.Text, problem);
                if (ask.ShowDialog(this) == DialogResult.OK && ask.Result != null) found = ask.Result;
                else throw new HttpRequestException(problem ?? L.P("Không kết nối được máy chủ.", "Cannot reach the server."));
            }
            var url = found;
            _url.Text = url;
            var result = await Task.Run(() =>
            {
                using var c = new LmsClient(url, null);
                BeginInvoke(new Action(() => _status.Text = L.P("Đang đăng nhập bằng MSSV…", "Signing in…")));
                c.LoginStudent(mssv);                                  // MSSV không có trong lớp nào thì ném lỗi có lý do rõ ràng
                return c.ListAssignments(null, mssv);
            });
            _items = result;
            var st = ExamLibrary.GetStudent();
            if (!string.Equals(st.Id, mssv, StringComparison.OrdinalIgnoreCase)) { st.Id = mssv; ExamLibrary.SetStudent(st); }
            _list.Items.Clear();
            foreach (var a in _items)
                _list.Items.Add(new ListViewItem(new[] { a.Title, a.DueAt, a.MaxAttempts > 0 ? $"{a.MyAttempts}/{a.MaxAttempts}" : a.MyAttempts.ToString(), a.MyBestScore?.ToString() ?? "-", a.Signed ? "✓" : "" }));
            _status.Text = _items.Count == 0
                ? L.P("Chưa có bài tập nào được giao cho bạn.", "No assignments for you yet.")
                : L.P($"{_items.Count} bài tập.", $"{_items.Count} assignments.");
        }
        catch (Exception ex) { _status.Text = L.P("Lỗi: ", "Error: ") + Explain(ex); }
        finally { Cursor = Cursors.Default; _busy = false; _load.Enabled = true; }
    }

    LmsAssignment? Selected() => _list.SelectedIndices.Count == 0 ? null : _items[_list.SelectedIndices[0]];

    async void StartSelected()
    {
        var a = Selected();
        if (a == null) { _status.Text = L.P("Chọn một bài tập trong danh sách.", "Select an assignment."); return; }
        if (_busy) return;
        _busy = true;
        var url = ServerUrl(); var mssv = _mssv.Text.Trim();
        try
        {
            Cursor = Cursors.WaitCursor;
            _status.Text = L.P("Đang tải bài…", "Downloading…");
            var path = Path.Combine(Path.GetTempPath(), ExamLibrary.Sanitize(a.Id) + AssignmentPackage.Ext);
            var pem = await Task.Run(() =>
            {
                using var c = new LmsClient(url, null);
                c.LoginStudent(mssv);
                c.Download(a.PackageUrl, path);
                return c.PublicKey();
            });
            if (pem is { Length: > 0 } && !ExamLibrary.GetTrustedKeys().Contains(pem.Trim()))
                ExamLibrary.AddTrustedKey(pem);       // khoá công khai của chính LMS mà học viên đã đăng nhập: tin cậy
            Cursor = Cursors.Default;
            Close();
            LmsFlow.ImportAndStart(path, null);
        }
        catch (Exception ex) { Cursor = Cursors.Default; _status.Text = L.P("Lỗi: ", "Error: ") + Explain(ex); }
        finally { _busy = false; }
    }

    async void ShowBoard()
    {
        var a = Selected();
        if (a == null) return;
        var url = ServerUrl(); var mssv = _mssv.Text.Trim();
        try
        {
            var rows = await Task.Run(() =>
            {
                using var c = new LmsClient(url, null);
                c.LoginStudent(mssv);
                return c.Leaderboard(a.Id);
            });
            var text = string.Join("\r\n", rows.Select(r => $"{r.Rank,3}.  {r.Score,4}   {r.StudentName}  ({r.ClassName})"));
            new TextReportForm(L.P("Bảng xếp hạng: ", "Leaderboard: ") + a.Title, rows.Count == 0 ? L.P("Chưa có ai nộp bài.", "No submissions yet.") : text).Show(this);
        }
        catch (Exception ex) { _status.Text = Explain(ex); }
    }
}
