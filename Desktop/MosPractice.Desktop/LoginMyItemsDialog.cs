using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace MosPractice.Desktop;

/// <summary>
/// Redesigned Login & "Bài của tôi" Dialog (Vấn đề 2 & 3):
/// - Primary prominent "Đăng nhập bằng Google" (system browser PKCE + loopback 127.0.0.1 + mospractice://auth)
/// - Fallback "Đăng nhập bằng mã thiết bị (8 ký tự)" (/thiet-bi)
/// - Secondary "Đăng nhập bằng MSSV hoặc tài khoản lớp"
/// - Subtle "Dùng offline" link; old "Máy chủ LMS" hidden inside collapsible "Nâng cao ▾"
/// - Zero typos, consistent "Học viên" terminology, DPAPI encrypted token storage.
/// </summary>
public sealed class LoginMyItemsDialog : Form
{
    public SavedAuthSession Session { get; private set; }
    public LoadedExamPackage? SelectedPackage { get; private set; }

    private const string DefaultWebOrigin = "https://excel-practice-lms.vercel.app";
    private readonly string _workTempDir;
    private CancellationTokenSource? _googleCts;

    private Panel _headerPanel = null!;
    private Label _lblUser = null!;
    private Button _btnLogout = null!;
    private Panel _loginPanel = null!;
    private Panel _itemsPanel = null!;

    // Login controls
    private Button _btnGoogle = null!;
    private Button _btnDeviceCode = null!;
    private RadioButton _rbStudent = null!;
    private RadioButton _rbAccount = null!;
    private Label _lblUserField = null!;
    private TextBox _txtUser = null!;
    private Label _lblPassField = null!;
    private TextBox _txtPass = null!;
    private Button _btnLogin = null!;
    private Panel _advancedPanel = null!;
    private TextBox _txtServer = null!;
    private Label _lblLoginStatus = null!;

    // My Items controls
    private ComboBox _cboAppFilter = null!;
    private TextBox _txtSearch = null!;
    private Button _btnRefresh = null!;
    private ListView _listView = null!;
    private Label _lblItemsStatus = null!;
    private Button _btnOpenSelected = null!;

    private sealed record ItemRow(string Kind, string Id, string Title, string App, string Mode, string StatusLabel, string PackagePath);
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
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(680, 470);
        BackColor = Color.FromArgb(0xF5, 0xF7, 0xFA);
        Font = new Font("Segoe UI", 9.5f);

        BuildUi();
        RefreshMode();
        FormClosing += (_, _) => { try { _googleCts?.Cancel(); } catch { } };
    }

    private void BuildUi()
    {
        _headerPanel = new Panel { Dock = DockStyle.Top, Height = 50, BackColor = Color.FromArgb(0x0F, 0x6C, 0xBD), Padding = new Padding(16, 10, 16, 10) };
        _lblUser = new Label { AutoSize = true, ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 11f), Location = new Point(16, 14) };
        _btnLogout = new Button
        {
            Text = "Đăng xuất", AutoSize = true, FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(50, 255, 255, 255), ForeColor = Color.White,
            Location = new Point(572, 10), Height = 28, Padding = new Padding(10, 0, 10, 0)
        };
        _btnLogout.FlatAppearance.BorderSize = 0;
        _btnLogout.Click += (_, _) =>
        {
            SecureAuthStore.Logout();
            Session = new SavedAuthSession { ServerUrl = Session.ServerUrl };
            RefreshMode();
        };
        _headerPanel.Controls.AddRange(new Control[] { _lblUser, _btnLogout });

        // --- Login Panel (compact, clear hierarchy) ---
        _loginPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(28, 16, 28, 14), AutoScroll = true };

        var lblIntro = new Label
        {
            Text = "Đăng nhập để mở Study Guide, Bài đang làm, Bài tập lớp và tự động đồng bộ điểm về tài khoản.",
            Location = new Point(28, 14), Size = new Size(620, 32), ForeColor = Color.FromArgb(0x37, 0x41, 0x51)
        };

        // 1. Primary CTA: Đăng nhập bằng Google
        _btnGoogle = new Button
        {
            Text = "  " + DesktopStrings.SignInWithGoogle,
            Location = new Point(28, 52), Size = new Size(340, 40),
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0x0F, 0x6C, 0xBD), ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 10.5f)
        };
        _btnGoogle.FlatAppearance.BorderSize = 0;
        _btnGoogle.Click += async (_, _) => await DoGooglePkceLoginAsync();

        _btnDeviceCode = new Button
        {
            Text = DesktopStrings.UseDeviceCode,
            Location = new Point(380, 52), Size = new Size(256, 40),
            FlatStyle = FlatStyle.Flat, BackColor = Color.White, ForeColor = Color.FromArgb(0x1F, 0x29, 0x37),
            Font = new Font("Segoe UI", 9f)
        };
        _btnDeviceCode.Click += async (_, _) => await DoDeviceCodeLoginAsync();

        var sep = new Label
        {
            Text = "──────────  Hoặc " + DesktopStrings.SignInWithAccount + "  ──────────",
            Location = new Point(28, 104), Size = new Size(608, 20),
            ForeColor = Color.FromArgb(0x6B, 0x72, 0x80), TextAlign = ContentAlignment.MiddleCenter
        };

        // 2. Secondary: MSSV / Tài khoản lớp
        _rbStudent = new RadioButton { Text = "Học viên (MSSV)", Location = new Point(28, 132), AutoSize = true, Checked = true };
        _rbAccount = new RadioButton { Text = "Giáo viên / Tài khoản lớp", Location = new Point(210, 132), AutoSize = true };
        _rbStudent.CheckedChanged += (_, _) => UpdateLoginFields();
        _rbAccount.CheckedChanged += (_, _) => UpdateLoginFields();

        _lblUserField = new Label { Text = "Mã số học viên (MSSV):", Location = new Point(28, 162), AutoSize = true };
        _txtUser = new TextBox { Location = new Point(28, 184), Size = new Size(340, 26) };
        _lblPassField = new Label { Text = "Mật khẩu:", Location = new Point(384, 162), AutoSize = true, Visible = false };
        _txtPass = new TextBox { Location = new Point(384, 184), Size = new Size(252, 26), UseSystemPasswordChar = true, Visible = false };

        _btnLogin = new Button
        {
            Text = "Đăng nhập", Location = new Point(28, 222), Size = new Size(160, 34),
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0x10, 0x7C, 0x41), ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 9.5f)
        };
        _btnLogin.FlatAppearance.BorderSize = 0;
        _btnLogin.Click += async (_, _) => await DoLoginAsync();

        // 3. Subtle links: Dùng offline & Nâng cao (ẩn Máy chủ LMS)
        var lnkOffline = new LinkLabel
        {
            Text = DesktopStrings.UseOffline,
            Location = new Point(204, 230), AutoSize = true, LinkColor = Color.FromArgb(0x4B, 0x55, 0x63)
        };
        lnkOffline.LinkClicked += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };

        var lnkAdv = new LinkLabel
        {
            Text = DesktopStrings.Advanced,
            Location = new Point(552, 230), AutoSize = true, LinkColor = Color.FromArgb(0x4B, 0x55, 0x63)
        };
        lnkAdv.LinkClicked += (_, _) => { _advancedPanel.Visible = !_advancedPanel.Visible; };

        _advancedPanel = new Panel
        {
            Location = new Point(28, 264), Size = new Size(608, 56), Visible = false,
            BackColor = Color.FromArgb(0xEC, 0xF0, 0xF5), Padding = new Padding(8)
        };
        var lblSrv = new Label { Text = "Máy chủ LMS (chỉ dành cho quản trị viên / nhà phát triển):", Location = new Point(8, 6), AutoSize = true, Font = new Font("Segoe UI", 8.5f) };
        _txtServer = new TextBox { Location = new Point(8, 24), Size = new Size(588, 24), Text = Session.ServerUrl };
        _advancedPanel.Controls.AddRange(new Control[] { lblSrv, _txtServer });

        _lblLoginStatus = new Label { Location = new Point(28, 326), Size = new Size(612, 66), ForeColor = Color.FromArgb(0xC5, 0x0F, 0x1F) };

        _loginPanel.Controls.AddRange(new Control[]
        {
            lblIntro, _btnGoogle, _btnDeviceCode, sep, _rbStudent, _rbAccount,
            _lblUserField, _txtUser, _lblPassField, _txtPass,
            _btnLogin, lnkOffline, lnkAdv, _advancedPanel, _lblLoginStatus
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
        _listView.Columns.Add("Tên bài", 300);
        _listView.Columns.Add("Môn", 90);
        _listView.Columns.Add("Chế độ", 90);
        _listView.Columns.Add("Trạng thái / Điểm", 150);
        _listView.DoubleClick += async (_, _) => await OpenSelectedItemAsync();

        var bottomBar = new Panel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(0, 8, 0, 0) };
        _lblItemsStatus = new Label { Location = new Point(0, 14), Size = new Size(390, 22), ForeColor = Color.FromArgb(0x4B, 0x55, 0x63) };
        _btnOpenSelected = new Button
        {
            Text = "Mở bài ngay", Location = new Point(410, 6), Size = new Size(136, 32),
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0x10, 0x7C, 0x41), ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 9.5f)
        };
        _btnOpenSelected.FlatAppearance.BorderSize = 0;
        _btnOpenSelected.Click += async (_, _) => await OpenSelectedItemAsync();

        var btnClose = new Button { Text = "Đóng", Location = new Point(556, 6), Size = new Size(90, 32), FlatStyle = FlatStyle.Flat, BackColor = Color.White };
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
        _lblUserField.Text = isStudent ? "Mã số học viên (MSSV):" : "Tên đăng nhập:";
        _lblPassField.Visible = !isStudent;
        _txtPass.Visible = !isStudent;
    }

    private void RefreshMode()
    {
        bool signedIn = Session.IsSignedIn;
        _lblUser.Text = signedIn
            ? $"👤 {Session.DisplayName}  ·  {(Session.Role == "teacher" || Session.Role == "admin" ? DesktopStrings.TeacherRoleLabel : DesktopStrings.StudentRoleLabel)}"
            : "MosPractice · Đăng nhập tài khoản";
        _btnLogout.Visible = signedIn;
        _loginPanel.Visible = !signedIn;
        _itemsPanel.Visible = signedIn;
        if (signedIn) _ = LoadMyItemsAsync();
    }

    private async Task DoGooglePkceLoginAsync()
    {
        _googleCts?.Cancel();
        _googleCts = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        _btnGoogle.Enabled = false;
        _lblLoginStatus.ForeColor = Color.FromArgb(0x0F, 0x6C, 0xBD);
        _lblLoginStatus.Text = "Đang mở trình duyệt hệ thống để đăng nhập bằng Google... (hỗ trợ tự quay về qua cổng cục bộ & mospractice://)";

        try
        {
            using var loopback = new LoopbackAuthListener();
            loopback.Start();
            var url = $"{DefaultWebOrigin}/app-login?state={Uri.EscapeDataString(loopback.State)}&code_challenge={Uri.EscapeDataString(loopback.CodeChallenge)}&port={loopback.Port}";
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });

            var code = await loopback.WaitForCodeAsync(_googleCts.Token);
            if (string.IsNullOrWhiteSpace(code))
            {
                _lblLoginStatus.ForeColor = Color.FromArgb(0xC5, 0x0F, 0x1F);
                _lblLoginStatus.Text = "Bạn đã đóng trình duyệt hoặc hết thời gian chờ. Bạn có thể bấm thử lại hoặc dùng 'Đăng nhập bằng mã thiết bị'.";
                return;
            }

            _lblLoginStatus.Text = "Đã nhận mã xác thực PKCE! Đang hoàn tất đăng nhập...";
            Session = await LoopbackAuthListener.ExchangePkceCodeAsync(_txtServer.Text, code, loopback.CodeVerifier);
            _lblLoginStatus.Text = "";
            RefreshMode();
        }
        catch (Exception ex)
        {
            _lblLoginStatus.ForeColor = Color.FromArgb(0xC5, 0x0F, 0x1F);
            _lblLoginStatus.Text = "Lỗi đăng nhập Google: " + ex.Message;
        }
        finally
        {
            _btnGoogle.Enabled = true;
        }
    }

    private async Task DoDeviceCodeLoginAsync()
    {
        _googleCts?.Cancel();
        _googleCts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        _btnDeviceCode.Enabled = false;
        _lblLoginStatus.ForeColor = Color.FromArgb(0x0F, 0x6C, 0xBD);
        _lblLoginStatus.Text = "Đang tạo mã thiết bị 8 ký tự...";
        try
        {
            var srv = _txtServer.Text.Trim().TrimEnd('/');
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            using var startResp = await http.PostAsync(
                $"{srv}/api/auth/device/start",
                new StringContent(JsonSerializer.Serialize(new { deviceName = Environment.MachineName }), Encoding.UTF8, "application/json"),
                _googleCts.Token);
            if (!startResp.IsSuccessStatusCode)
                throw new InvalidOperationException("Không kết nối được máy chủ để tạo mã thiết bị.");

            using var startDoc = JsonDocument.Parse(await startResp.Content.ReadAsStringAsync());
            var userCode = startDoc.RootElement.GetProperty("userCode").GetString() ?? "";
            var deviceCode = startDoc.RootElement.GetProperty("deviceCode").GetString() ?? "";

            var verifyUrl = $"{DefaultWebOrigin}/thiet-bi?code={Uri.EscapeDataString(userCode)}";
            try { Process.Start(new ProcessStartInfo { FileName = verifyUrl, UseShellExecute = true }); } catch { }

            _lblLoginStatus.Text = $"Mã thiết bị của bạn:  {userCode}\nMở {DefaultWebOrigin}/thiet-bi trên bất kỳ trình duyệt nào và nhập mã để duyệt. Đang chờ xác nhận...";

            while (!_googleCts.Token.IsCancellationRequested)
            {
                await Task.Delay(2500, _googleCts.Token);
                using var pollResp = await http.GetAsync($"{srv}/api/auth/device/poll?deviceCode={Uri.EscapeDataString(deviceCode)}", _googleCts.Token);
                if (!pollResp.IsSuccessStatusCode) continue;
                using var pDoc = JsonDocument.Parse(await pollResp.Content.ReadAsStringAsync());
                var st = pDoc.RootElement.TryGetProperty("status", out var sp) ? sp.GetString() : "";
                if (st == "approved")
                {
                    var u = pDoc.RootElement.GetProperty("user");
                    Session = new SavedAuthSession
                    {
                        ServerUrl = srv,
                        Token = pDoc.RootElement.GetProperty("token").GetString() ?? "",
                        UserId = u.TryGetProperty("id", out var idp) ? idp.GetString() ?? "" : "",
                        DisplayName = u.TryGetProperty("displayName", out var dnp) ? dnp.GetString() ?? "Học viên" : "Học viên",
                        Role = u.TryGetProperty("role", out var rp) ? rp.GetString() ?? "student" : "student",
                        StudentCode = u.TryGetProperty("studentCode", out var scp) ? scp.GetString() ?? "" : ""
                    };
                    SecureAuthStore.Save(Session);
                    _lblLoginStatus.Text = "";
                    RefreshMode();
                    return;
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _lblLoginStatus.ForeColor = Color.FromArgb(0xC5, 0x0F, 0x1F);
            _lblLoginStatus.Text = "Lỗi đăng nhập mã thiết bị: " + ex.Message;
        }
        finally
        {
            _btnDeviceCode.Enabled = true;
        }
    }

    private async Task DoLoginAsync()
    {
        if (string.IsNullOrWhiteSpace(_txtUser.Text))
        {
            _lblLoginStatus.ForeColor = Color.FromArgb(0xC5, 0x0F, 0x1F);
            _lblLoginStatus.Text = "Vui lòng nhập MSSV hoặc tên đăng nhập.";
            return;
        }
        _btnLogin.Enabled = false;
        _lblLoginStatus.ForeColor = Color.FromArgb(0x4B, 0x55, 0x63);
        _lblLoginStatus.Text = "Đang đăng nhập và lưu phiên an toàn (DPAPI)...";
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

            AddArr("savedTests", "saved", el => new ItemRow("saved", Str(el, "id"), Str(el, "examKey", "Study Guide"), Str(el, "app", "excel"), Str(el, "mode", "training"), $"Đang làm · {Int(el, "elapsedSeconds")}s", Str(el, "packageUrl")));
            AddArr("sampleExams", "sample", el => new ItemRow("sample", Str(el, "id"), Str(el, "title", "Đề mẫu MOS"), Str(el, "app", "excel"), "training", $"{Int(el, "durationMinutes", 50)} phút · Đề mẫu", Str(el, "packageUrl")));
            AddArr("completedTests", "completed", el => new ItemRow("completed", Str(el, "id"), Str(el, "examKey", "Bài thi"), Str(el, "app", "excel"), Str(el, "mode", "testing"), $"Hoàn thành · {Int(el, "score1000")}/1000", Str(el, "packageUrl")));

            RenderList();
            _lblItemsStatus.Text = $"Đã tải {_allRows.Count} mục (nhấp đúp để mở ngay trong ứng dụng Office).";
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

        var grpSaved = new ListViewGroup("saved", "Bài đang làm & Study Guide");
        var grpSample = new ListViewGroup("sample", "Thư viện đề mẫu 3 môn (Excel / Word / PowerPoint)");
        var grpDone = new ListViewGroup("completed", "Bài đã hoàn thành");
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
