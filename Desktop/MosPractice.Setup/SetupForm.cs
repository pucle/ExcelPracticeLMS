using System.Diagnostics;
using System.Reflection;
using Microsoft.Win32;

namespace MosPractice.Setup;

/// <summary>
/// 1-Click Native Windows Installer (MosPractice-Setup.exe):
/// - Zero terminal / zero Install.cmd / zero admin rights required (per-user HKCU + %LOCALAPPDATA%\MosPractice\App)
/// - Migrates legacy ExcelPractice user data safely
/// - Never force-closes open Office applications
/// - Registers mospractice:// URI protocol & .mospractice/.expractice file associations -> MosPractice.Desktop.exe
/// - Registers Excel-DNA .xll + Trusted Locations
/// - Finishes with 3-card Word / Excel / PowerPoint Office Picker detected from Windows Registry
/// </summary>
public sealed class SetupForm : Form
{
    public int ExitCode { get; private set; }
    private readonly bool _demoComplete;
    private readonly bool _quiet;
    private bool _en;
    private readonly string? _payloadOverride;
    private readonly int _updateParentPid;
    private readonly string? _expectedUpdateVersion;
    private readonly string _installRoot;
    private readonly string _appDir;
    private readonly string _desktopExePath;
    private bool _pendingExcelRestart;
    private string _selectedGuideApp = "excel";
    private readonly Dictionary<string, CheckBox> _appChecks = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(OfficeAppInfo App, Label Status, CheckBox Chk, Button Btn)> _appCardControls = new();
    private Label _lblHeaderTitle = null!;
    private Label _lblHeaderSub = null!;
    private Button _btnLangToggle = null!;
    private Label _lblCompleteOk = null!;
    private Label _lblCompleteAsk = null!;
    private Label _lblQuickGuideTitle = null!;
    private Label _lblQuickGuideBody = null!;
    private Button _btnFullGuide = null!;
    private Button _btnOpenSelected = null!;
    private Button _btnOpenDesktop = null!;
    private Button _btnClose = null!;

    private Panel _stageInstall = null!;
    private ProgressBar _progress = null!;
    private Label _lblStep = null!;
    private TextBox _txtLog = null!;

    private Panel _stageComplete = null!;

    private sealed record OfficeAppInfo(string AppKey, string DisplayName, string ExamCode, Color BrandColor, string? ExePath)
    {
        public bool IsInstalled => !string.IsNullOrWhiteSpace(ExePath) && File.Exists(ExePath);
    }

    private static string AppVersion
    {
        get
        {
            var asm = Assembly.GetExecutingAssembly();
            var infoAttr = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(infoAttr))
            {
                var clean = infoAttr.Split('+')[0].Trim().TrimStart('v', 'V');
                if (clean.Length > 0) return clean.EndsWith(".0") && clean.Split('.').Length == 4 ? clean[..^2] : clean;
            }
            var v = asm.GetName().Version;
            if (v != null)
                return v.Revision > 0 ? $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}.{v.Revision}" : $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
            return "2.0.0";
        }
    }

    public SetupForm(bool demoComplete = false, string? payloadOverride = null, int updateParentPid = 0, string? expectedUpdateVersion = null, bool quiet = false, bool english = false)
    {
        _demoComplete = demoComplete;
        _quiet = quiet;
        _en = english;
        _payloadOverride = payloadOverride;
        _updateParentPid = updateParentPid;
        _expectedUpdateVersion = expectedUpdateVersion;
        _installRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MosPractice");
        _appDir = Path.Combine(_installRoot, "App");
        _desktopExePath = Path.Combine(_appDir, "MosPractice.Desktop.exe");

        Text = _en ? $"MosPractice v{AppVersion} Setup" : $"Cài đặt MosPractice v{AppVersion}";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(740, 560);
        BackColor = Color.FromArgb(0xF5, 0xF7, 0xFA);
        Font = new Font("Segoe UI", 9.5f);
        if (_quiet)
        {
            Opacity = 0;
            ShowInTaskbar = false;
            WindowState = FormWindowState.Minimized;
        }

        BuildHeader();
        BuildInstallStage();
        BuildCompleteStage();
        ApplyLanguage();

        Shown += async (_, _) =>
        {
            if (_demoComplete)
            {
                ShowCompleteStage();
            }
            else
            {
                await RunInstallAsync();
            }
        };
    }

    public void CaptureProofScreenshot(string outPng)
    {
        StartPosition = FormStartPosition.Manual;
        Location = new Point(40, 40);
        Show();
        ShowCompleteStage();
        PerformLayout();
        Refresh();
        Application.DoEvents();
        using var bmp = new Bitmap(Width, Height);
        DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
        Directory.CreateDirectory(Path.GetDirectoryName(outPng)!);
        bmp.Save(outPng, System.Drawing.Imaging.ImageFormat.Png);
        Close();
    }

    public static int CheckInstalledVersionExitCode()
    {
        try
        {
            var verPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MosPractice", "App", "version.txt");
            if (!File.Exists(verPath)) return 0;
            var installed = File.ReadAllText(verPath).Trim();
            if (Version.TryParse(NormalizeVer(installed), out var vInst) && Version.TryParse(NormalizeVer(AppVersion), out var vCur))
                return vInst >= vCur ? 3 : 0;
            return string.Equals(installed, AppVersion, StringComparison.OrdinalIgnoreCase) ? 3 : 0;
        }
        catch { return 1; }
    }

    private static string NormalizeVer(string v)
    {
        var p = v.Split('+')[0].Trim().TrimStart('v', 'V').Split('.');
        return p.Length switch { 1 => $"{p[0]}.0.0.0", 2 => $"{p[0]}.{p[1]}.0.0", 3 => $"{p[0]}.{p[1]}.{p[2]}.0", _ => string.Join(".", p.Take(4)) };
    }

    public static int RunUninstall(bool quiet, bool en)
    {
        if (!quiet)
        {
            var msg = en
                ? "Uninstall MosPractice from this PC?\n(Your saved exam files and study history will be kept.)"
                : "Gỡ cài đặt MosPractice khỏi máy tính này?\n(Dữ liệu đề thi cá nhân và lịch sử học tập của bạn vẫn được giữ lại.)";
            if (MessageBox.Show(msg, en ? "Uninstall MosPractice" : "Gỡ cài đặt MosPractice", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return 0;
        }

        try
        {
            foreach (var p in Process.GetProcessesByName("MosPractice.Desktop"))
            {
                try { p.CloseMainWindow(); if (!p.WaitForExit(2500)) p.Kill(); } catch { } finally { p.Dispose(); }
            }

            foreach (var ver in new[] { "16.0", "15.0", "14.0" })
            {
                try
                {
                    using var opt = Registry.CurrentUser.OpenSubKey($@"Software\Microsoft\Office\{ver}\Excel\Options", writable: true);
                    if (opt != null)
                    {
                        foreach (var name in opt.GetValueNames().Where(n => n.StartsWith("OPEN", StringComparison.OrdinalIgnoreCase)))
                        {
                            var val = opt.GetValue(name) as string ?? "";
                            if (val.Contains("MosPractice", StringComparison.OrdinalIgnoreCase) || val.Contains("ExcelPractice", StringComparison.OrdinalIgnoreCase))
                                opt.DeleteValue(name, false);
                        }
                    }
                    Registry.CurrentUser.DeleteSubKeyTree($@"Software\Microsoft\Office\{ver}\Excel\Security\Trusted Locations\MosPractice", false);
                    Registry.CurrentUser.DeleteSubKeyTree($@"Software\Microsoft\Office\{ver}\Excel\Security\Trusted Locations\LocationMosPractice", false);
                    Registry.CurrentUser.DeleteSubKeyTree($@"Software\Microsoft\Office\{ver}\Excel\Security\Trusted Locations\LocationExcelPractice", false);
                }
                catch { }
            }

            foreach (var key in new[]
            {
                @"Software\Classes\mospractice", @"Software\Classes\excelpractice",
                @"Software\Classes\.mospractice", @"Software\Classes\.expractice",
                @"Software\Classes\MosPractice.ExamPackage", @"Software\Classes\MosPractice.Package",
                @"Software\Classes\ExcelPractice.Package",
                @"Software\Microsoft\Windows\CurrentVersion\Uninstall\MosPractice"
            })
            {
                try { Registry.CurrentUser.DeleteSubKeyTree(key, false); } catch { }
            }

            var desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var startMenu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs", "MosPractice");
            try { File.Delete(Path.Combine(desk, "MosPractice.lnk")); } catch { }
            try { if (Directory.Exists(startMenu)) Directory.Delete(startMenu, true); } catch { }

            var appDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MosPractice", "App");
            var legacyApp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ExcelPractice", "App");
            try { if (Directory.Exists(legacyApp)) Directory.Delete(legacyApp, true); } catch { }
            try { if (Directory.Exists(appDir)) Directory.Delete(appDir, true); } catch { }

            if (!quiet)
            {
                MessageBox.Show(
                    en ? "MosPractice has been uninstalled cleanly." : "Đã gỡ cài đặt MosPractice sạch sẽ.",
                    "MosPractice", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            return 0;
        }
        catch (Exception ex)
        {
            if (!quiet) MessageBox.Show(ex.Message, "MosPractice", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 2;
        }
    }

    private void BuildHeader()
    {
        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 64,
            BackColor = Color.FromArgb(0x0F, 0x6C, 0xBD),
            Padding = new Padding(20, 12, 20, 10)
        };
        _lblHeaderTitle = new Label
        {
            Text = $"MosPractice v{AppVersion} — Trình cài đặt 1-Click",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 13f, FontStyle.Bold),
            Location = new Point(20, 10),
            AutoSize = true
        };
        _lblHeaderSub = new Label
        {
            Text = "Nền tảng luyện thi MOS cho Microsoft Word · Excel · PowerPoint",
            ForeColor = Color.FromArgb(220, 238, 255),
            Font = new Font("Segoe UI", 9f),
            Location = new Point(20, 36),
            AutoSize = true
        };
        _btnLangToggle = new Button
        {
            Text = _en ? "Tiếng Việt" : "English",
            Location = new Point(628, 16),
            Size = new Size(92, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(50, 255, 255, 255),
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 8.8f),
            Cursor = Cursors.Hand
        };
        _btnLangToggle.FlatAppearance.BorderSize = 0;
        _btnLangToggle.Click += (_, _) => { _en = !_en; ApplyLanguage(); };
        header.Controls.AddRange(new Control[] { _lblHeaderTitle, _lblHeaderSub, _btnLangToggle });
        Controls.Add(header);
    }

    private void BuildInstallStage()
    {
        _stageInstall = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24, 18, 24, 18) };
        _lblStep = new Label
        {
            Text = "Đang chuẩn bị cài đặt MosPractice...",
            Font = new Font("Segoe UI Semibold", 10.5f),
            ForeColor = Color.FromArgb(0x1B, 0x1F, 0x24),
            Location = new Point(24, 18),
            Size = new Size(620, 26)
        };
        _progress = new ProgressBar
        {
            Location = new Point(24, 52),
            Size = new Size(632, 22),
            Style = ProgressBarStyle.Continuous,
            Maximum = 100
        };
        _txtLog = new TextBox
        {
            Location = new Point(24, 88),
            Size = new Size(632, 220),
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = Color.White,
            Font = new Font("Consolas", 8.8f)
        };
        _stageInstall.Controls.AddRange(new Control[] { _lblStep, _progress, _txtLog });
        Controls.Add(_stageInstall);
        _stageInstall.BringToFront();
    }

    private void BuildCompleteStage()
    {
        _stageComplete = new Panel { Dock = DockStyle.Fill, Visible = false, Padding = new Padding(22, 12, 22, 12) };

        _lblCompleteOk = new Label
        {
            Text = "✓ Cài đặt xong. Bạn muốn bắt đầu với ứng dụng nào?",
            Font = new Font("Segoe UI", 11.2f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x10, 0x7C, 0x41),
            Location = new Point(22, 12),
            AutoSize = true
        };
        _lblCompleteAsk = new Label
        {
            Text = "Chọn một hoặc nhiều ứng dụng Office bên dưới để xem hướng dẫn nhanh và mở luyện tập ngay.",
            ForeColor = Color.FromArgb(0x4B, 0x55, 0x63),
            Location = new Point(22, 40),
            Size = new Size(690, 20)
        };
        _stageComplete.Controls.AddRange(new Control[] { _lblCompleteOk, _lblCompleteAsk });

        var apps = DetectOfficeApps();
        int x = 22;
        foreach (var a in apps)
        {
            var card = new Panel
            {
                Location = new Point(x, 68),
                Size = new Size(218, 174),
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Cursor = Cursors.Hand
            };
            var topBar = new Panel { Dock = DockStyle.Top, Height = 6, BackColor = a.BrandColor };
            var badge = new Label
            {
                Text = a.AppKey == "word" ? "W" : a.AppKey == "powerpoint" ? "P" : "X",
                BackColor = a.BrandColor,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 14f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(14, 16),
                Size = new Size(36, 36)
            };
            var name = new Label
            {
                Text = a.DisplayName,
                Font = new Font("Segoe UI Semibold", 10.2f),
                Location = new Point(14, 60),
                AutoSize = true
            };
            var status = new Label
            {
                Text = a.IsInstalled ? $"✓ Đã cài · {a.ExamCode}" : "✗ Chưa cài trên máy",
                ForeColor = a.IsInstalled ? Color.FromArgb(0x10, 0x7C, 0x41) : Color.FromArgb(0xC5, 0x0F, 0x1F),
                Font = new Font("Segoe UI", 8.5f),
                Location = new Point(14, 84),
                AutoSize = true
            };
            var chk = new CheckBox
            {
                Text = a.IsInstalled ? "Chọn mở ngay" : "Chưa cài Office",
                Checked = false,
                Enabled = a.IsInstalled,
                Location = new Point(14, 106),
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5f)
            };
            chk.CheckedChanged += (_, _) => { if (chk.Checked) { _selectedGuideApp = a.AppKey; UpdateQuickGuide(); } };
            _appChecks[a.AppKey] = chk;
            var btn = new Button
            {
                Text = a.IsInstalled ? $"Mở {a.DisplayName.Replace("Microsoft ", "")}" : "Chưa có Office",
                Location = new Point(14, 134),
                Size = new Size(188, 28),
                FlatStyle = FlatStyle.Flat,
                BackColor = a.IsInstalled ? a.BrandColor : Color.FromArgb(0xE5, 0xE7, 0xEB),
                ForeColor = a.IsInstalled ? Color.White : Color.FromArgb(0x6B, 0x72, 0x80),
                Font = new Font("Segoe UI Semibold", 9f)
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.Click += (_, _) =>
            {
                SavePreferredApp(a.AppKey);
                LaunchOfficeAndMosPractice(a);
            };
            card.Click += (_, _) => { _selectedGuideApp = a.AppKey; UpdateQuickGuide(); };
            name.Click += (_, _) => { _selectedGuideApp = a.AppKey; UpdateQuickGuide(); };
            badge.Click += (_, _) => { _selectedGuideApp = a.AppKey; UpdateQuickGuide(); };

            card.Controls.AddRange(new Control[] { topBar, badge, name, status, chk, btn });
            _appCardControls.Add((a, status, chk, btn));
            _stageComplete.Controls.Add(card);
            x += 230;
        }

        // Dynamic per-app quick-start guide panel
        var guideBox = new Panel
        {
            Location = new Point(22, 254),
            Size = new Size(678, 174),
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            Padding = new Padding(14, 10, 14, 10)
        };
        _lblQuickGuideTitle = new Label
        {
            Location = new Point(14, 10),
            Size = new Size(446, 22),
            Font = new Font("Segoe UI Semibold", 10f),
            ForeColor = Color.FromArgb(0x0F, 0x6C, 0xBD)
        };
        _btnFullGuide = new Button
        {
            Text = "Hướng dẫn chi tiết (3 môn) ↗",
            Location = new Point(466, 7),
            Size = new Size(198, 26),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0xEE, 0xF4, 0xFB),
            ForeColor = Color.FromArgb(0x0F, 0x6C, 0xBD),
            Font = new Font("Segoe UI Semibold", 8.5f),
            Cursor = Cursors.Hand
        };
        _btnFullGuide.FlatAppearance.BorderColor = Color.FromArgb(0x0F, 0x6C, 0xBD);
        _btnFullGuide.Click += (_, _) => ShowDetailedGuideDialog();

        _lblQuickGuideBody = new Label
        {
            Location = new Point(14, 38),
            Size = new Size(650, 126),
            Font = new Font("Segoe UI", 9.2f),
            ForeColor = Color.FromArgb(0x1B, 0x1F, 0x24),
            UseMnemonic = false
        };
        guideBox.Controls.AddRange(new Control[] { _lblQuickGuideTitle, _btnFullGuide, _lblQuickGuideBody });
        _stageComplete.Controls.Add(guideBox);

        _btnOpenSelected = new Button
        {
            Text = "Mở và bắt đầu",
            Location = new Point(22, 442),
            Size = new Size(156, 36),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x10, 0x7C, 0x41),
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 9.5f),
            UseMnemonic = false
        };
        _btnOpenSelected.FlatAppearance.BorderSize = 0;
        _btnOpenSelected.Click += (_, _) =>
        {
            var chosen = apps.Where(a => a.IsInstalled && _appChecks.TryGetValue(a.AppKey, out var cb) && cb.Checked).ToList();
            if (chosen.Count == 0)
            {
                TryStartDesktop("--home");
                Close();
                return;
            }
            SavePreferredApp(chosen[0].AppKey);
            foreach (var c in chosen)
            {
                if (!string.IsNullOrWhiteSpace(c.ExePath) && File.Exists(c.ExePath))
                {
                    try { Process.Start(new ProcessStartInfo(c.ExePath) { UseShellExecute = true }); } catch { }
                }
            }
            TryStartDesktop($"--host {chosen[0].AppKey}");
            Close();
        };

        _btnOpenDesktop = new Button
        {
            Text = "Mở Trang chủ MosPractice",
            Location = new Point(188, 442),
            Size = new Size(256, 36),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x0F, 0x6C, 0xBD),
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 9.5f)
        };
        _btnOpenDesktop.FlatAppearance.BorderSize = 0;
        _btnOpenDesktop.Click += (_, _) =>
        {
            TryStartDesktop("--home");
            Close();
        };

        _btnClose = new Button
        {
            Text = "Đóng",
            Location = new Point(612, 442),
            Size = new Size(88, 36),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White
        };
        _btnClose.Click += (_, _) => Close();

        _stageComplete.Controls.AddRange(new Control[] { _btnOpenSelected, _btnOpenDesktop, _btnClose });
        Controls.Add(_stageComplete);
        UpdateQuickGuide();
    }

    private void ApplyLanguage()
    {
        Text = _en ? $"CertiLab v{AppVersion} Setup" : $"Cài đặt CertiLab v{AppVersion}";
        _lblHeaderTitle.Text = _en ? $"CertiLab v{AppVersion} — 1-Click Installer" : $"CertiLab v{AppVersion} — Trình cài đặt 1-Click";
        _lblHeaderSub.Text = _en ? "MOS Practice & Exam Simulation Platform" : "Nền tảng luyện thi và mô phỏng chứng chỉ MOS";
        _btnLangToggle.Text = _en ? "Tiếng Việt" : "English";
        _lblCompleteOk.Text = _en
            ? "✓ Installation complete. Which app would you like to start with?"
            : "✓ Cài đặt xong. Bạn muốn bắt đầu với ứng dụng nào?";
        _lblCompleteAsk.Text = _en
            ? "Select one or more Office apps below to view quick instructions and start practicing."
            : "Chọn một hoặc nhiều ứng dụng Office bên dưới để xem hướng dẫn nhanh và mở luyện tập ngay.";
        _btnFullGuide.Text = _en ? "Detailed 3-App Guide ↗" : "Hướng dẫn chi tiết ↗";
        _btnOpenSelected.Text = _en ? "Open & Start" : "Mở và bắt đầu";
        _btnOpenDesktop.Text = _en ? "Open CertiLab Home" : "Mở Trang chủ CertiLab";
        _btnClose.Text = _en ? "Close" : "Đóng";
        foreach (var (app, st, cb, btn) in _appCardControls)
        {
            var shortName = app.DisplayName.Replace("Microsoft ", "");
            st.Text = app.IsInstalled
                ? (_en ? $"✓ Installed · {app.ExamCode}" : $"✓ Đã cài · {app.ExamCode}")
                : (_en ? "✗ Not installed" : "✗ Chưa cài trên máy");
            cb.Text = app.IsInstalled
                ? (_en ? "Launch now" : "Chọn mở ngay")
                : (_en ? "Office not found" : "Chưa cài Office");
            btn.Text = app.IsInstalled
                ? (_en ? $"Open {shortName}" : $"Mở {shortName}")
                : (_en ? "Not installed" : "Chưa có Office");
        }
        UpdateQuickGuide();
    }

    private void UpdateQuickGuide()
    {
        if (_lblQuickGuideTitle == null) return;
        if (_selectedGuideApp == "word")
        {
            _lblQuickGuideTitle.Text = _en ? "Quick start — Microsoft Word (MO-110)" : "Hướng dẫn nhanh — Microsoft Word (MO-110)";
            _lblQuickGuideBody.Text = _en
                ? "1. Open: Click the MosPractice desktop shortcut -> pick Word (MO-110), or click 'Open in MosPractice' on the Web LMS.\n2. Practice: MosPractice opens the .docx project in Microsoft Word and attaches the exam bar at the bottom.\n3. Grade & Submit: Click 'Check task' anytime (no Ctrl+S required), then click 'Submit project' to view your score & sync to Web."
                : "1. Mở ở đâu: Bấm lối tắt MosPractice trên Desktop -> chọn Word (MO-110), hoặc bấm 'Mở ngay trong MosPractice' trên Web LMS.\n2. Bắt đầu bài: MosPractice tự mở file .docx trong Microsoft Word và gắn bảng thi gọn ở cạnh dưới.\n3. Chấm & nộp bài: Bấm 'Kiểm tra câu này' ngay lập tức (không cần nhấn Ctrl+S), xong bấm 'Nộp bài' để xem điểm và đồng bộ lên Web.";
        }
        else if (_selectedGuideApp == "powerpoint")
        {
            _lblQuickGuideTitle.Text = _en ? "Quick start — Microsoft PowerPoint (MO-310)" : "Hướng dẫn nhanh — Microsoft PowerPoint (MO-310)";
            _lblQuickGuideBody.Text = _en
                ? "1. Open: Click the MosPractice desktop shortcut -> pick PowerPoint (MO-310), or launch from Web LMS.\n2. Practice: MosPractice opens the .pptx deck in Microsoft PowerPoint; during Slide Show (F5), the bar hides automatically.\n3. Grade & Submit: Click 'Check task' anytime (no Ctrl+S required), then click 'Submit project' to score and sync."
                : "1. Mở ở đâu: Bấm lối tắt MosPractice trên Desktop -> chọn PowerPoint (MO-310), hoặc mở từ Study Guide / Bài tập trên Web LMS.\n2. Bắt đầu bài: MosPractice tự mở file .pptx trong Microsoft PowerPoint; khi trình chiếu (F5) bảng thi tự nhường toàn màn hình.\n3. Chấm & nộp bài: Bấm 'Kiểm tra câu này' trực tiếp (không cần nhấn Ctrl+S), xong bấm 'Nộp bài' để xem điểm và đồng bộ lên Web.";
        }
        else
        {
            _lblQuickGuideTitle.Text = _en ? "Quick start — Microsoft Excel (MO-210)" : "Hướng dẫn nhanh — Microsoft Excel (MO-210)";
            _lblQuickGuideBody.Text = _en
                ? "1. Open: Click the MosPractice desktop shortcut -> pick Excel (MO-210), or use the 'Practice' tab inside Excel.\n2. Practice: MosPractice opens the .xlsx workbook in Microsoft Excel with the exam bar at the bottom.\n3. Grade & Submit: Click 'Check task' anytime (no Ctrl+S required), then click 'Submit project' to view your score & sync."
                : "1. Mở ở đâu: Bấm lối tắt MosPractice trên Desktop -> chọn Excel (MO-210), hoặc mở tab 'Practice' trên thanh Ribbon của Excel.\n2. Bắt đầu bài: MosPractice tự mở sổ tính .xlsx trong Microsoft Excel kèm bảng thi gọn ở cạnh dưới.\n3. Chấm & nộp bài: Bấm 'Kiểm tra câu này' trực tiếp (không cần nhấn Ctrl+S), xong bấm 'Nộp bài' để xem điểm và đồng bộ lên Web.";
        }
    }

    private void ShowDetailedGuideDialog()
    {
        using var dlg = new Form
        {
            Text = _en ? "MosPractice — Detailed Guide (Excel · Word · PowerPoint)" : "MosPractice — Hướng dẫn chi tiết theo môn (Excel · Word · PowerPoint)",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false,
            MinimizeBox = false,
            AutoScaleMode = AutoScaleMode.None,
            ClientSize = new Size(680, 440),
            BackColor = Color.White,
            Font = new Font("Segoe UI", 9.5f)
        };
        var tabs = new TabControl { Dock = DockStyle.Fill };
        TabPage MakePage(string title, string body)
        {
            var tp = new TabPage(title) { Padding = new Padding(12), BackColor = Color.White };
            tp.Controls.Add(new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = Color.White, Text = body });
            return tp;
        }
        tabs.TabPages.Add(MakePage("Excel (MO-210)", "• Mở MosPractice từ Desktop/Start Menu hoặc tab 'Practice' trong Excel.\n• Hỗ trợ gói đề chuẩn .mospractice và Study Guide trực tiếp từ Web LMS.\n• Chấm ngay trên bài đang làm (không cần Ctrl+S). Nếu đang gõ dở trong ô, nhấn Enter/Esc trước khi chấm."));
        tabs.TabPages.Add(MakePage("Word (MO-110)", "• Mở MosPractice từ Desktop/Start Menu -> chọn Word (MO-110) hoặc bấm 'Mở ngay trong MosPractice' trên Web LMS.\n• Chấm trực tiếp Styles, bảng biểu, Header/Footer, mục lục, Track Changes mà không cần nhấn Ctrl+S.\n• Nếu Word hiện thanh vàng Protected View, bấm 'Enable Editing' trước khi chấm."));
        tabs.TabPages.Add(MakePage("PowerPoint (MO-310)", "• Mở MosPractice từ Desktop/Start Menu -> chọn PowerPoint (MO-310) hoặc mở từ Web LMS.\n• Chấm trực tiếp Slide Master, Section, bảng/biểu đồ, Transition/Animation, Speaker Notes mà không cần Ctrl+S.\n• Khi đang trình chiếu (F5), nhấn Esc về chế độ chỉnh sửa trước khi chấm."));
        tabs.SelectedIndex = _selectedGuideApp == "word" ? 1 : _selectedGuideApp == "powerpoint" ? 2 : 0;
        dlg.Controls.Add(tabs);
        dlg.ShowDialog(this);
    }

    private void SavePreferredApp(string appKey)
    {
        try
        {
            Directory.CreateDirectory(_installRoot);
            File.WriteAllText(Path.Combine(_installRoot, "preferred-app.txt"), appKey);
        }
        catch { }
    }

    private void Log(string msg, int pct)
    {
        if (InvokeRequired)
        {
            Invoke(() => Log(msg, pct));
            return;
        }
        _lblStep.Text = msg;
        _progress.Value = Math.Clamp(pct, 0, 100);
        _txtLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {msg}{Environment.NewLine}");
    }

    private async Task RunInstallAsync()
    {
        try
        {
            await Task.Run(() =>
            {
                Log("1/5 Kiểm tra bản cũ & đóng tiến trình MosPractice cũ nếu đang mở...", 15);
                Directory.CreateDirectory(_installRoot);
                Directory.CreateDirectory(_appDir);
                CloseRunningMosPracticeDesktopIfUpdating();
                MigrateAndCleanLegacyExcelPracticeData();

                Log("2/5 Sao chép nguyên tử ứng dụng MosPractice v" + AppVersion + " (có sao lưu rollback)...", 40);
                CopyPayloadFiles();

                Log("3/5 Đăng ký giao thức mospractice:// & định dạng .mospractice...", 68);
                RegisterProtocolAndAssociations();

                Log("4/5 Đăng ký tích hợp Microsoft Office (không đóng ép Word / PowerPoint / Excel)...", 85);
                RegisterExcelAddInIfPresent();
                RegisterAddRemoveProgramsEntry();

                Log("5/5 Tạo lối tắt Desktop/Start Menu & hoàn tất phiên bản v" + AppVersion + "...", 100);
                CreateDesktopShortcut();
                File.WriteAllText(Path.Combine(_appDir, "version.txt"), AppVersion);
                var srvFile = Path.Combine(_appDir, "lms-server.txt");
                if (!File.Exists(srvFile))
                    File.WriteAllText(srvFile, "https://excelpractice-lms-api.onrender.com");
            });

            if (_pendingExcelRestart && !_quiet && _updateParentPid == 0 && string.IsNullOrWhiteSpace(_expectedUpdateVersion))
            {
                // Clean up orphaned headless background EXCEL.EXE (MainWindowHandle == 0) silently; only prompt if a visible Excel window is open
                var visibleExcel = Process.GetProcessesByName("EXCEL").Where(p => p.MainWindowHandle != IntPtr.Zero).ToList();
                if (visibleExcel.Count == 0)
                {
                    foreach (var z in Process.GetProcessesByName("EXCEL"))
                    {
                        try { if (z.MainWindowHandle == IntPtr.Zero) z.Kill(); } catch { } finally { z.Dispose(); }
                    }
                    try { CopyPayloadFiles(); _pendingExcelRestart = false; } catch { }
                }
                else
                {
                    var ask = MessageBox.Show(
                        this,
                        _en
                            ? "Microsoft Excel is currently open, so the Excel ribbon add-in (.xll) is waiting to update.\n\n• Click Yes: Close Excel gracefully (Excel will prompt to save any unsaved work).\n• Click No: Continue now (Word & PowerPoint are ready immediately; Excel add-in applies after you restart Excel)."
                            : "Microsoft Excel đang mở nên phần mở rộng Excel (.xll) cần đóng Excel để cập nhật ngay.\n(Word và PowerPoint đã sẵn sàng, không bị ảnh hưởng.)\n\n• Chọn Yes — Đóng giúp tôi (Excel sẽ hỏi lưu các tệp chưa lưu).\n• Chọn No — Tiếp tục ngay (phần mở rộng Excel sẽ áp dụng sau khi bạn mở lại Excel).",
                        _en ? "Microsoft Excel is open" : "Microsoft Excel đang mở",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Information);
                    if (ask == DialogResult.Yes)
                    {
                        foreach (var p in visibleExcel)
                        {
                            try { p.CloseMainWindow(); p.WaitForExit(5000); } catch { } finally { p.Dispose(); }
                        }
                        try { CopyPayloadFiles(); _pendingExcelRestart = false; } catch { }
                    }
                }
            }

            await Task.Delay(300);
            if (_updateParentPid > 0 || !string.IsNullOrWhiteSpace(_expectedUpdateVersion))
            {
                var verifyVer = string.IsNullOrWhiteSpace(_expectedUpdateVersion) ? AppVersion : _expectedUpdateVersion;
                if (_pendingExcelRestart && !_quiet)
                {
                    MessageBox.Show(
                        this,
                        $"Đã cập nhật MosPractice Desktop lên v{verifyVer}!\n\nLưu ý: Microsoft Excel đang mở nên phần mở rộng Excel (.xll) sẽ áp dụng sau khi bạn lưu bài và khởi động lại Excel.",
                        "Cập nhật hoàn tất — Chờ khởi động lại Excel",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                TryStartDesktop($"--home --post-update-verify {verifyVer}");
                ExitCode = 0;
                Close();
                return;
            }
            ExitCode = 0;
            if (_quiet)
            {
                Close();
                return;
            }
            TryStartDesktop("--home");
            ShowCompleteStage();
        }
        catch (IOException ex)
        {
            ExitCode = 2;
            Log("Lỗi tệp bị khóa / quyền ghi: " + ex.Message, _progress.Value);
            if (!_quiet) MessageBox.Show(this, "Không thể ghi tệp cài đặt:\n" + ex.Message, "Lỗi cài đặt MosPractice", MessageBoxButtons.OK, MessageBoxIcon.Error);
            else Close();
        }
        catch (Exception ex)
        {
            ExitCode = 1;
            Log("Lỗi cài đặt: " + ex.Message, _progress.Value);
            if (!_quiet) MessageBox.Show(this, "Không thể hoàn tất cài đặt:\n" + ex.Message, "Lỗi cài đặt MosPractice", MessageBoxButtons.OK, MessageBoxIcon.Error);
            else Close();
        }
    }

    private void RegisterAddRemoveProgramsEntry()
    {
        try
        {
            var selfExe = Environment.ProcessPath;
            var uninstExe = Path.Combine(_appDir, "MosPractice-Uninstaller.exe");
            if (!string.IsNullOrWhiteSpace(selfExe) && File.Exists(selfExe) &&
                !string.Equals(selfExe, uninstExe, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Copy(selfExe, uninstExe, overwrite: true); } catch { }
            }
            using var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\MosPractice");
            k.SetValue("DisplayName", "CertiLab — Nền tảng luyện thi và mô phỏng chứng chỉ MOS");
            k.SetValue("DisplayVersion", AppVersion);
            k.SetValue("Publisher", "CertiLab");
            k.SetValue("InstallLocation", _appDir);
            k.SetValue("DisplayIcon", _desktopExePath);
            k.SetValue("UninstallString", $"\"{uninstExe}\" --uninstall");
            k.SetValue("QuietUninstallString", $"\"{uninstExe}\" --uninstall --quiet");
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }
        catch { }
    }

    private void ShowCompleteStage()
    {
        _stageInstall.Visible = false;
        _stageComplete.Visible = true;
        _stageComplete.BringToFront();
    }

    private void CloseRunningMosPracticeDesktopIfUpdating()
    {
        try
        {
            var procs = Process.GetProcessesByName("MosPractice.Desktop");
            foreach (var p in procs)
            {
                try
                {
                    if (_updateParentPid > 0 || p.Id == _updateParentPid)
                    {
                        p.CloseMainWindow();
                        if (!p.WaitForExit(3000)) p.Kill();
                    }
                    else
                    {
                        p.CloseMainWindow();
                        p.WaitForExit(2000);
                    }
                }
                catch { }
                finally { p.Dispose(); }
            }
        }
        catch { }
    }

    private void MigrateAndCleanLegacyExcelPracticeData()
    {
        var legacyDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ExcelPractice");
        if (!Directory.Exists(legacyDir)) return;
        foreach (var file in new[] { "lms-server.txt", "desktop-prefs.json", "saved-session.json", "settings.json", "history.json" })
        {
            var src = Path.Combine(legacyDir, file);
            var dst = Path.Combine(_installRoot, file);
            if (File.Exists(src) && !File.Exists(dst))
            {
                try { File.Copy(src, dst, false); } catch { }
            }
        }
        // Clean legacy ExcelPractice\App binaries so shortcuts / handlers can never launch old copies
        var legacyApp = Path.Combine(legacyDir, "App");
        if (Directory.Exists(legacyApp))
        {
            try { Directory.Delete(legacyApp, recursive: true); } catch { }
        }
    }

    private void CopyPayloadFiles()
    {
        // 1. Prefer embedded self-contained payload ZIP inside MosPractice-Setup.exe
        var asm = Assembly.GetExecutingAssembly();
        using (var resStream = asm.GetManifestResourceStream("MosPracticePayload.zip"))
        {
            if (resStream != null)
            {
                var tmpZip = Path.Combine(Path.GetTempPath(), $"mos_payload_{Guid.NewGuid():N}.zip");
                var tmpDir = Path.Combine(Path.GetTempPath(), $"mos_payload_{Guid.NewGuid():N}");
                try
                {
                    using (var fs = File.Create(tmpZip)) resStream.CopyTo(fs);
                    System.IO.Compression.ZipFile.ExtractToDirectory(tmpZip, tmpDir, overwriteFiles: true);
                    CopyDirectorySafe(tmpDir, _appDir);
                    return;
                }
                finally
                {
                    try { File.Delete(tmpZip); } catch { }
                    try { Directory.Delete(tmpDir, true); } catch { }
                }
            }
        }

        // 2. Fallback: sibling app/ folder or repo build output
        var candidates = new[]
        {
            _payloadOverride ?? "",
            Path.Combine(AppContext.BaseDirectory, "app"),
            AppContext.BaseDirectory
        }.Where(d => !string.IsNullOrWhiteSpace(d) && Directory.Exists(d)).Distinct();

        foreach (var srcDir in candidates)
        {
            var deskExe = Path.Combine(srcDir, "MosPractice.Desktop.exe");
            if (File.Exists(deskExe))
            {
                CopyDirectorySafe(srcDir, _appDir);
                return;
            }
        }
    }

    private void CopyDirectorySafe(string srcDir, string dstDir)
    {
        Directory.CreateDirectory(dstDir);
        foreach (var file in Directory.GetFiles(srcDir))
        {
            var name = Path.GetFileName(file);
            if (name.Equals("MosPractice-Setup.exe", StringComparison.OrdinalIgnoreCase)) continue;
            var dst = Path.Combine(dstDir, name);
            var bak = dst + ".bak";
            bool isCriticalDesktop = name.Equals("MosPractice.Desktop.exe", StringComparison.OrdinalIgnoreCase);
            bool isXll = name.EndsWith(".xll", StringComparison.OrdinalIgnoreCase);

            try
            {
                if (File.Exists(dst))
                {
                    if (File.Exists(bak)) File.Delete(bak);
                    File.Copy(dst, bak, overwrite: true);
                }
                File.Copy(file, dst, overwrite: true);
                if (File.Exists(bak)) { try { File.Delete(bak); } catch { } }
            }
            catch (IOException ex)
            {
                if (isXll)
                {
                    // Excel is holding .xll open: do NOT force-close Excel, flag pending restart
                    _pendingExcelRestart = true;
                    try { File.WriteAllText(Path.Combine(_installRoot, "pending-excel-restart.flag"), DateTime.UtcNow.ToString("O")); } catch { }
                    continue;
                }
                if (isCriticalDesktop)
                {
                    // Atomic rollback if MosPractice.Desktop.exe could not be replaced — NEVER report fake success!
                    if (File.Exists(bak) && !File.Exists(dst))
                    {
                        try { File.Move(bak, dst); } catch { }
                    }
                    throw new IOException($"Tệp MosPractice.Desktop.exe đang bị khóa và không thể cập nhật ({ex.Message}). Đã giữ nguyên phiên bản cũ (rollback). Vui lòng đóng MosPractice rồi thử lại.", ex);
                }
            }
        }
        foreach (var dir in Directory.GetDirectories(srcDir))
        {
            var name = Path.GetFileName(dir);
            CopyDirectorySafe(dir, Path.Combine(dstDir, name));
        }
    }

    private void RegisterProtocolAndAssociations()
    {
        var targetExe = File.Exists(_desktopExePath)
            ? _desktopExePath
            : Path.Combine(AppContext.BaseDirectory, "MosPractice.Desktop.exe");

        foreach (var proto in new[] { "certilab", "mospractice" })
        {
            using var k = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{proto}");
            k.SetValue("", $"URL:{(proto == "certilab" ? "CertiLab" : "MosPractice (legacy)")} Protocol");
            k.SetValue("URL Protocol", "");
            using var cmd = k.CreateSubKey(@"shell\open\command");
            cmd.SetValue("", $"\"{targetExe}\" \"%1\"");
        }

        foreach (var ext in new[] { ".certilab", ".mospractice", ".expractice" })
        {
            using var ek = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ext}");
            ek.SetValue("", "CertiLab.ExamPackage");
        }
        using (var pk = Registry.CurrentUser.CreateSubKey(@"Software\Classes\CertiLab.ExamPackage"))
        {
            pk.SetValue("", "CertiLab Exam Package");
            using var cmd = pk.CreateSubKey(@"shell\open\command");
            cmd.SetValue("", $"\"{targetExe}\" \"%1\"");
        }
        using (var pkLegacy = Registry.CurrentUser.CreateSubKey(@"Software\Classes\MosPractice.ExamPackage"))
        {
            pkLegacy.SetValue("", "CertiLab Exam Package (legacy)");
            using var cmd = pkLegacy.CreateSubKey(@"shell\open\command");
            cmd.SetValue("", $"\"{targetExe}\" \"%1\"");
        }
    }

    private void RegisterExcelAddInIfPresent()
    {
        var xll64 = Path.Combine(_appDir, "MosPractice64.xll");
        var xll32 = Path.Combine(_appDir, "MosPractice32.xll");
        var xllDefault = Path.Combine(_appDir, "MosPractice.xll");
        var chosen = File.Exists(xll64) ? xll64 : (File.Exists(xllDefault) ? xllDefault : (File.Exists(xll32) ? xll32 : null));
        if (chosen == null) return;

        try
        {
            using var tl = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Office\16.0\Excel\Security\Trusted Locations\MosPractice");
            tl.SetValue("Path", _appDir);
            tl.SetValue("AllowSubfolders", 1, RegistryValueKind.DWord);
            tl.SetValue("Description", "MosPractice Add-in");

            using var opt = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Office\16.0\Excel\Options");
            var existing = opt.GetValueNames()
                .Where(n => n.StartsWith("OPEN", StringComparison.OrdinalIgnoreCase))
                .ToList();
            bool already = existing.Any(n => (opt.GetValue(n) as string)?.Contains("MosPractice", StringComparison.OrdinalIgnoreCase) == true);
            if (!already)
            {
                string keyName = existing.Count == 0 ? "OPEN" : $"OPEN{existing.Count}";
                opt.SetValue(keyName, $"/R \"{chosen}\"");
            }
        }
        catch { }
    }

    private static string? FindAppPath(string exeName)
    {
        foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            foreach (var sub in new[]
            {
                $@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{exeName}",
                $@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths\{exeName}"
            })
            {
                try
                {
                    using var k = root.OpenSubKey(sub);
                    var val = k?.GetValue("") as string;
                    if (!string.IsNullOrWhiteSpace(val) && File.Exists(val))
                        return val;
                }
                catch { }
            }
        }
        return null;
    }

    private static OfficeAppInfo[] DetectOfficeApps() => new[]
    {
        new OfficeAppInfo("word", "Microsoft Word", "MO-110", Color.FromArgb(0x18, 0x5A, 0xBD), FindAppPath("WINWORD.EXE")),
        new OfficeAppInfo("excel", "Microsoft Excel", "MO-210", Color.FromArgb(0x10, 0x7C, 0x41), FindAppPath("EXCEL.EXE")),
        new OfficeAppInfo("powerpoint", "Microsoft PowerPoint", "MO-310", Color.FromArgb(0xC4, 0x3E, 0x1C), FindAppPath("POWERPNT.EXE")),
    };

    private void CreateDesktopShortcut()
    {
        if (!File.Exists(_desktopExePath)) return;
        try
        {
            var t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) return;
            dynamic? shell = Activator.CreateInstance(t);
            if (shell == null) return;
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            // Upgrade-in-place: gỡ shortcut cũ MosPractice.lnk để không bị trùng 2 biểu tượng trên Desktop
            var legacyLnk = Path.Combine(desktop, "MosPractice.lnk");
            if (File.Exists(legacyLnk)) { try { File.Delete(legacyLnk); } catch { } }
            var lnkPath = Path.Combine(desktop, "CertiLab.lnk");
            dynamic sc = shell.CreateShortcut(lnkPath);
            sc.TargetPath = _desktopExePath;
            sc.Arguments = "--home";
            sc.WorkingDirectory = _appDir;
            sc.Description = "CertiLab — Nền tảng luyện thi và mô phỏng chứng chỉ MOS";
            sc.Save();

            var startPrograms = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "CertiLab");
            Directory.CreateDirectory(startPrograms);
            dynamic resetSc = shell.CreateShortcut(Path.Combine(startPrograms, "CertiLab - Khôi phục màn hình.lnk"));
            resetSc.TargetPath = _desktopExePath;
            resetSc.Arguments = "--reset-screen";
            resetSc.WorkingDirectory = _appDir;
            resetSc.Description = "Khôi phục ngay vùng làm việc màn hình Windows";
            resetSc.Save();
        }
        catch { }
    }

    private void LaunchOfficeAndMosPractice(OfficeAppInfo app)
    {
        if (!app.IsInstalled || string.IsNullOrWhiteSpace(app.ExePath))
        {
            MessageBox.Show(
                this,
                $"Chưa tìm thấy {app.DisplayName} trên máy tính.\n\nBạn có thể chọn ứng dụng Office khác đã cài hoặc cài Microsoft Office trước.",
                "Chưa tìm thấy ứng dụng Office",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        // Launch MosPractice.Desktop directly with --host <app>: it auto-loads the subject sample exam,
        // opens the real starter .docx/.pptx/.xlsx in Office, and docks the bottom exam bar cleanly!
        if (!TryStartDesktop($"--host {app.AppKey}"))
        {
            MessageBox.Show(
                this,
                $"Không tìm thấy tệp ứng dụng MosPractice.Desktop.exe tại:\n{_desktopExePath}\n\nVui lòng tải bản cài đặt đầy đủ MosPractice-Setup.exe từ trang Tải add-in.",
                "Thiếu tệp MosPractice.Desktop.exe",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }
        Close();
    }

    private bool TryStartDesktop(string args)
    {
        var exe = File.Exists(_desktopExePath)
            ? _desktopExePath
            : Path.Combine(AppContext.BaseDirectory, "MosPractice.Desktop.exe");
        if (File.Exists(exe))
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = exe, Arguments = args, WorkingDirectory = Path.GetDirectoryName(exe)!, UseShellExecute = true });
                return true;
            }
            catch { }
        }
        return false;
    }
}
