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

    private static readonly string DefaultWebOrigin = AppBrand.ResolveWebBaseUrl();
    private readonly string _workTempDir;
    private CancellationTokenSource? _googleCts;

    private Panel _headerPanel = null!;
    private Label _lblUser = null!;
    private Button _btnLogout = null!;
    private Panel _loginPanel = null!;
    private Panel _itemsPanel = null!;
    private MyItemsPanel _myItems = null!;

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

    public LoginMyItemsDialog(SavedAuthSession currentSession)
    {
        Session = currentSession;
        _workTempDir = Path.Combine(Path.GetTempPath(), "MosPracticeDownloads");
        Directory.CreateDirectory(_workTempDir);

        Text = "CertiLab — Tài khoản & Bài của tôi";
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
        _headerPanel = new Panel { Dock = DockStyle.Top, Height = 52, BackColor = CertiLabTheme.BrandInk, Padding = new Padding(16, 10, 16, 10) };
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
            FlatStyle = FlatStyle.Flat, BackColor = CertiLabTheme.BrandInk, ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 10.5f)
        };
        _btnGoogle.FlatAppearance.BorderSize = 0;
        _btnGoogle.Click += async (_, _) => await DoGooglePkceLoginAsync();

        _btnDeviceCode = new Button
        {
            Text = "Đăng nhập bằng mã thiết bị",
            Location = new Point(372, 52), Size = new Size(268, 40),
            FlatStyle = FlatStyle.Flat, BackColor = Color.White, ForeColor = Color.FromArgb(0x1F, 0x29, 0x37),
            Font = new Font("Segoe UI", 9f),
            UseMnemonic = false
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

        // --- My Items Panel (MyItemsPanel: danh sách đầy đủ thông tin, lọc, mở bài có tiến trình/Hủy/lỗi thân thiện) ---
        _myItems = new MyItemsPanel { Dock = DockStyle.Fill };
        _myItems.PackageReady += pkg => { SelectedPackage = pkg; DialogResult = DialogResult.OK; Close(); };
        _myItems.CloseRequested += () => { DialogResult = DialogResult.Cancel; Close(); };
        _itemsPanel = new Panel { Dock = DockStyle.Fill };
        _itemsPanel.Controls.Add(_myItems);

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
        if (signedIn)
        {
            Text = "MosPractice — Bài của tôi";
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimumSize = new Size(900, 560);
            if (ClientSize.Width < 980 || ClientSize.Height < 640)
            {
                ClientSize = new Size(Math.Max(ClientSize.Width, 980), Math.Max(ClientSize.Height, 640));
                CenterToScreen();
            }
            _myItems.Bind(Session);
        }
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
            var wakeProgress = new Progress<ExamEngine.BackendWakeStatus>(st =>
            {
                if (!IsDisposed && IsHandleCreated)
                    _lblLoginStatus.Text = st.Message;
            });
            var startResp = await ExamEngine.ApiClient.Shared.PostJsonAsync(
                srv, "/api/auth/device/start",
                new { deviceName = Environment.MachineName },
                progress: wakeProgress, ct: _googleCts.Token);
            if (!startResp.Ok)
                throw new InvalidOperationException(startResp.Error ?? "Không kết nối được máy chủ để tạo mã thiết bị.");

            using var startDoc = JsonDocument.Parse(startResp.Body);
            var userCode = startDoc.RootElement.GetProperty("userCode").GetString() ?? "";
            var deviceCode = startDoc.RootElement.GetProperty("deviceCode").GetString() ?? "";

            var verifyUrl = $"{DefaultWebOrigin}/thiet-bi?code={Uri.EscapeDataString(userCode)}";
            try { Process.Start(new ProcessStartInfo { FileName = verifyUrl, UseShellExecute = true }); } catch { }

            _lblLoginStatus.Text = $"Mã thiết bị của bạn:  {userCode}\nMở {DefaultWebOrigin}/thiet-bi trên bất kỳ trình duyệt nào và nhập mã để duyệt. Đang chờ xác nhận...";

            while (!_googleCts.Token.IsCancellationRequested)
            {
                await Task.Delay(2500, _googleCts.Token);
                var pollResp = await ExamEngine.ApiClient.Shared.GetAsync(
                    srv, $"/api/auth/device/poll?deviceCode={Uri.EscapeDataString(deviceCode)}", ct: _googleCts.Token);
                if (!pollResp.Ok) continue;
                using var pDoc = JsonDocument.Parse(pollResp.Body);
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

    private static string Str(JsonElement el, string prop, string fallback = "") =>
        el.TryGetProperty(prop, out var p) && p.ValueKind == JsonValueKind.String ? (p.GetString() ?? fallback) : fallback;

    private static int Int(JsonElement el, string prop, int fallback = 0) =>
        el.TryGetProperty(prop, out var p) && p.TryGetInt32(out var v) ? v : fallback;
}
