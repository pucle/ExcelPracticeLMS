using System.Diagnostics;
using System.Text.Json;

namespace MosPractice.Desktop;

/// <summary>
/// Unified Login & "Bài của tôi" (My Assignments / Saved Tests / Study Guide / Samples / Completed) dialog
/// for MosPractice.Desktop. Stores credentials via DPAPI (SecureAuthStore).
/// </summary>
public sealed class LoginMyItemsDialog : Form
{
    public SavedAuthSession Session { get; private set; }
    public LoadedExamPackage? SelectedPackage { get; private set; }

    private readonly string _workTempDir;
    private Panel _headerPanel = null!;
    private Label _lblUser = null!;
    private Button _btnLogout = null!;
    private Panel _loginPanel = null!;
    private Panel _itemsPanel = null!;

    // Login controls
    private TextBox _txtServer = null!;
    private RadioButton _rbStudent = null!;
    private RadioButton _rbAccount = null!;
    private Label _lblUserField = null!;
    private TextBox _txtUser = null!;
    private Label _lblPassField = null!;
    private TextBox _txtPass = null!;
    private Button _btnLogin = null!;
    private Label _lblLoginStatus = null!;

    // My Items controls
    private ComboBox _cboAppFilter = null!;
    private TextBox _txtSearch = null!;
    private Button _btnRefresh = null!;
    private ListView _listView = null!;
    private Label _lblItemsStatus = null!;
    private Button _btnOpenSelected = null!;

    private sealed record ItemRow(
        string Kind, // saved | sample | personal | completed
        string Id,
        string Title,
        string App,
        string Mode,
        string StatusLabel,
        string PackagePath);

    private readonly List<ItemRow> _allRows = new();

    public LoginMyItemsDialog(SavedAuthSession currentSession)
    {
        Session = currentSession;
        _workTempDir = Path.Combine(Path.GetTempPath(), "MosPracticeDownloads");
        Directory.CreateDirectory(_workTempDir);

        Text = "MosPractice — Tài khoản & Bài của tôi";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(720, 480);
        BackColor = Color.FromArgb(0xF5, 0xF7, 0xFA);
        Font = new Font("Segoe UI", 9.5f);

        BuildUi();
        RefreshMode();
    }

    private void BuildUi()
    {
        _headerPanel = new Panel { Dock = DockStyle.Top, Height = 52, BackColor = Color.FromArgb(0x0F, 0x6C, 0xBD), Padding = new Padding(16, 10, 16, 10) };
        _lblUser = new Label { AutoSize = true, ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 11f), Location = new Point(16, 14) };
        _btnLogout = new Button
        {
            Text = "Đăng xuất", AutoSize = true, FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(50, 255, 255, 255), ForeColor = Color.White,
            Location = new Point(606, 11), Height = 28, Padding = new Padding(8, 0, 8, 0)
        };
        _btnLogout.FlatAppearance.BorderSize = 0;
        _btnLogout.Click += (_, _) =>
        {
            SecureAuthStore.Logout();
            Session = new SavedAuthSession { ServerUrl = Session.ServerUrl };
            RefreshMode();
        };
        _headerPanel.Controls.AddRange(new Control[] { _lblUser, _btnLogout });

        // --- Login Panel ---
        _loginPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(28, 22, 28, 20) };
        var lblIntro = new Label
        {
            Text = "Đăng nhập để mở Study Guide, Bài đang làm (Saved Tests), Bài tập lớp và đồng bộ điểm tự động về Web.",
            Location = new Point(28, 18), Size = new Size(660, 36), ForeColor = Color.FromArgb(0x37, 0x41, 0x51)
        };
        var lblSrv = new Label { Text = "Máy chủ LMS:", Location = new Point(28, 62), AutoSize = true };
        _txtServer = new TextBox { Location = new Point(28, 84), Size = new Size(640, 26), Text = Session.ServerUrl };

        _rbStudent = new RadioButton { Text = "Học viên (MSSV)", Location = new Point(28, 122), AutoSize = true, Checked = true };
        _rbAccount = new RadioButton { Text = "Giáo viên / Tài khoản lớp", Location = new Point(210, 122), AutoSize = true };
        _rbStudent.CheckedChanged += (_, _) => UpdateLoginFields();
        _rbAccount.CheckedChanged += (_, _) => UpdateLoginFields();

        _lblUserField = new Label { Text = "Mã số sinh viên (MSSV):", Location = new Point(28, 156), AutoSize = true };
        _txtUser = new TextBox { Location = new Point(28, 178), Size = new Size(340, 26) };
        _lblPassField = new Label { Text = "Mật khẩu:", Location = new Point(28, 214), AutoSize = true, Visible = false };
        _txtPass = new TextBox { Location = new Point(28, 236), Size = new Size(340, 26), UseSystemPasswordChar = true, Visible = false };

        _btnLogin = new Button
        {
            Text = "Đăng nhập ngay", Location = new Point(28, 280), Size = new Size(160, 34),
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0x0F, 0x6C, 0xBD), ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 9.5f)
        };
        _btnLogin.FlatAppearance.BorderSize = 0;
        _btnLogin.Click += async (_, _) => await DoLoginAsync();

        var btnGoogle = new Button
        {
            Text = "Đăng nhập Google qua Web", Location = new Point(198, 280), Size = new Size(210, 34),
            FlatStyle = FlatStyle.Flat, BackColor = Color.White, ForeColor = Color.FromArgb(0x1F, 0x29, 0x37)
        };
        btnGoogle.Click += (_, _) =>
        {
            try
            {
                var webUrl = "https://excel-practice-lms.vercel.app/dang-nhap";
                Process.Start(new ProcessStartInfo { FileName = webUrl, UseShellExecute = true });
                _lblLoginStatus.ForeColor = Color.FromArgb(0x0F, 0x6C, 0xBD);
                _lblLoginStatus.Text = "Đã mở trang đăng nhập Google. Sau khi đăng nhập, bấm 'Mở ngay trong MosPractice' trên Web để tự đồng bộ phiên.";
            }
            catch { }
        };

        var btnOffline = new Button
        {
            Text = "Tiếp tục offline", Location = new Point(418, 280), Size = new Size(130, 34),
            FlatStyle = FlatStyle.Flat, BackColor = Color.White
        };
        btnOffline.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };

        _lblLoginStatus = new Label { Location = new Point(28, 326), Size = new Size(650, 44), ForeColor = Color.FromArgb(0xC5, 0x0F, 0x1F) };

        _loginPanel.Controls.AddRange(new Control[]
        {
            lblIntro, lblSrv, _txtServer, _rbStudent, _rbAccount,
            _lblUserField, _txtUser, _lblPassField, _txtPass,
            _btnLogin, btnGoogle, btnOffline, _lblLoginStatus
        });

        // --- My Items Panel ---
        _itemsPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 12) };
        var filterBar = new Panel { Dock = DockStyle.Top, Height = 36 };
        _cboAppFilter = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(0, 4), Width = 140 };
        _cboAppFilter.Items.AddRange(new object[] { "Tất cả 3 môn", "Excel", "Word", "PowerPoint" });
        _cboAppFilter.SelectedIndex = 0;
        _cboAppFilter.SelectedIndexChanged += (_, _) => RenderList();

        _txtSearch = new TextBox { Location = new Point(150, 4), Width = 320, PlaceholderText = "Tìm tên bài, mục tiêu MOS..." };
        _txtSearch.TextChanged += (_, _) => RenderList();

        _btnRefresh = new Button { Text = "Làm mới", Location = new Point(480, 3), Size = new Size(92, 28), FlatStyle = FlatStyle.Flat, BackColor = Color.White };
        _btnRefresh.Click += async (_, _) => await LoadMyItemsAsync();
        filterBar.Controls.AddRange(new Control[] { _cboAppFilter, _txtSearch, _btnRefresh });

        _listView = new ListView
        {
            Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false,
            GridLines = true, BackColor = Color.White
        };
        _listView.Columns.Add("Tên bài", 320);
        _listView.Columns.Add("Môn", 95);
        _listView.Columns.Add("Chế độ", 90);
        _listView.Columns.Add("Trạng thái / Điểm", 160);
        _listView.DoubleClick += async (_, _) => await OpenSelectedItemAsync();

        var bottomBar = new Panel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(0, 8, 0, 0) };
        _lblItemsStatus = new Label { Location = new Point(0, 14), Size = new Size(420, 22), ForeColor = Color.FromArgb(0x4B, 0x55, 0x63) };
        _btnOpenSelected = new Button
        {
            Text = "Mở bài ngay", Location = new Point(448, 6), Size = new Size(136, 32),
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0x10, 0x7C, 0x41), ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 9.5f)
        };
        _btnOpenSelected.FlatAppearance.BorderSize = 0;
        _btnOpenSelected.Click += async (_, _) => await OpenSelectedItemAsync();

        var btnClose = new Button { Text = "Đóng", Location = new Point(594, 6), Size = new Size(90, 32), FlatStyle = FlatStyle.Flat, BackColor = Color.White };
        btnClose.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };

        bottomBar.Controls.AddRange(new Control[] { _lblItemsStatus, _btnOpenSelected, btnClose });
        _itemsPanel.Controls.Add(_listView);
        _itemsPanel.Controls.Add(bottomBar);
        _itemsPanel.Controls.Add(filterBar);

        Controls.Add(_itemsPanel);
        Controls.Add(_loginPanel);
        Controls.Add(_headerPanel);
    }

    private void UpdateLoginFields()
    {
        bool isStudent = _rbStudent.Checked;
        _lblUserField.Text = isStudent ? "Mã số sinh viên (MSSV):" : "Tên đăng nhập:";
        _lblPassField.Visible = !isStudent;
        _txtPass.Visible = !isStudent;
    }

    private void RefreshMode()
    {
        bool signedIn = Session.IsSignedIn;
        _lblUser.Text = signedIn
            ? $"👤 {Session.DisplayName}  ·  {(Session.Role == "teacher" || Session.Role == "admin" ? "Giáo viên" : "Học viên")}"
            : "MosPractice · Đăng nhập tài khoản";
        _btnLogout.Visible = signedIn;
        _loginPanel.Visible = !signedIn;
        _itemsPanel.Visible = signedIn;
        if (signedIn) _ = LoadMyItemsAsync();
    }

    private async Task DoLoginAsync()
    {
        if (string.IsNullOrWhiteSpace(_txtUser.Text))
        {
            _lblLoginStatus.Text = "Vui lòng nhập MSSV hoặc tên đăng nhập.";
            return;
        }
        _btnLogin.Enabled = false;
        _lblLoginStatus.ForeColor = Color.FromArgb(0x4B, 0x55, 0x63);
        _lblLoginStatus.Text = "Đang đăng nhập và mã hóa phiên (DPAPI)...";
        try
        {
            Session = await SecureAuthStore.LoginAsync(_txtServer.Text, _txtUser.Text, _txtPass.Text, _rbStudent.Checked);
            _lblLoginStatus.Text = "";
            RefreshMode();
        }
        catch (Exception ex)
        {
            _lblLoginStatus.ForeColor = Color.FromArgb(0xC5, 0x0F, 0x1F);
            _lblLoginStatus.Text = ex.Message;
        }
        finally
        {
            _btnLogin.Enabled = true;
        }
    }

    private async Task LoadMyItemsAsync()
    {
        _lblItemsStatus.Text = "Đang tải danh sách 'Bài của tôi'...";
        _allRows.Clear();
        try
        {
            using var doc = await SecureAuthStore.GetAuthedJsonAsync(Session, "/api/desktop/my-items");
            var root = doc.RootElement;

            void AddArr(string prop, string kind, Func<JsonElement, ItemRow?> map)
            {
                if (!root.TryGetProperty(prop, out var arr) || arr.ValueKind != JsonValueKind.Array) return;
                foreach (var el in arr.EnumerateArray())
                {
                    var row = map(el);
                    if (row != null) _allRows.Add(row);
                }
            }

            AddArr("savedTests", "saved", el => new ItemRow(
                "saved",
                Str(el, "id"),
                Str(el, "examKey", "Study Guide"),
                Str(el, "app", "excel"),
                Str(el, "mode", "training"),
                $"Đang làm · {Int(el, "elapsedSeconds")}s",
                Str(el, "packageUrl")));

            AddArr("sampleExams", "sample", el => new ItemRow(
                "sample",
                Str(el, "id"),
                Str(el, "title", "Đề mẫu MOS"),
                Str(el, "app", "excel"),
                "training",
                $"{Int(el, "durationMinutes", 50)} phút · Đề mẫu",
                Str(el, "packageUrl")));

            AddArr("completedTests", "completed", el => new ItemRow(
                "completed",
                Str(el, "id"),
                Str(el, "examKey", "Bài thi"),
                Str(el, "app", "excel"),
                Str(el, "mode", "testing"),
                $"Hoàn thành · {Int(el, "score1000")}/1000",
                Str(el, "packageUrl")));

            RenderList();
            _lblItemsStatus.Text = $"Đã tải {_allRows.Count} mục (nhấp đúp để mở ngay trong Office).";
        }
        catch (Exception ex)
        {
            _lblItemsStatus.Text = "Lỗi tải dữ liệu: " + ex.Message;
        }
    }

    private void RenderList()
    {
        _listView.BeginUpdate();
        _listView.Items.Clear();
        _listView.Groups.Clear();

        var grpSaved = new ListViewGroup("saved", "Bài đang làm & Study Guide (Saved Tests)");
        var grpSample = new ListViewGroup("sample", "Thư viện đề mẫu 3 môn (Excel / Word / PowerPoint)");
        var grpDone = new ListViewGroup("completed", "Bài đã hoàn thành (Completed Tests)");
        _listView.Groups.AddRange(new[] { grpSaved, grpSample, grpDone });

        var appFilter = _cboAppFilter.SelectedIndex switch { 1 => "excel", 2 => "word", 3 => "powerpoint", _ => "" };
        var q = _txtSearch.Text.Trim();

        foreach (var row in _allRows)
        {
            if (!string.IsNullOrEmpty(appFilter) && !row.App.Equals(appFilter, StringComparison.OrdinalIgnoreCase)) continue;
            if (!string.IsNullOrEmpty(q) && !row.Title.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;

            var grp = row.Kind == "saved" ? grpSaved : row.Kind == "completed" ? grpDone : grpSample;
            var item = new ListViewItem(new[] { row.Title, row.App.ToUpperInvariant(), row.Mode.ToUpperInvariant(), row.StatusLabel }, grp) { Tag = row };
            _listView.Items.Add(item);
        }
        _listView.EndUpdate();
    }

    private async Task OpenSelectedItemAsync()
    {
        if (_listView.SelectedItems.Count == 0) return;
        if (_listView.SelectedItems[0].Tag is not ItemRow row || string.IsNullOrWhiteSpace(row.PackagePath)) return;

        _btnOpenSelected.Enabled = false;
        _lblItemsStatus.Text = $"Đang tải gói bài '{row.Title}' (.mospractice)...";
        try
        {
            var dest = Path.Combine(_workTempDir, $"{row.Kind}_{row.Id}_{DateTime.Now:HHmmss}.mospractice");
            await SecureAuthStore.DownloadAuthedPackageAsync(Session, row.PackagePath, dest);
            SelectedPackage = MosPackageLoader.Load(dest, row.Mode);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            _lblItemsStatus.Text = "Không thể mở bài: " + ex.Message;
            MessageBox.Show(this, ex.Message, "Không thể mở bài", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _btnOpenSelected.Enabled = true;
        }
    }

    private static string Str(JsonElement el, string prop, string fallback = "") =>
        el.TryGetProperty(prop, out var p) && p.ValueKind == JsonValueKind.String ? (p.GetString() ?? fallback) : fallback;

    private static int Int(JsonElement el, string prop, int fallback = 0) =>
        el.TryGetProperty(prop, out var p) && p.TryGetInt32(out var v) ? v : fallback;
}
