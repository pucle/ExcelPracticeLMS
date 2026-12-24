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
    private readonly bool _demoComplete;
    private readonly bool _quiet;
    private readonly string? _payloadOverride;
    private readonly int _updateParentPid;
    private readonly string? _expectedUpdateVersion;
    private readonly string _installRoot;
    private readonly string _appDir;
    private readonly string _desktopExePath;
    private bool _pendingExcelRestart;
    private readonly Dictionary<string, CheckBox> _appChecks = new(StringComparer.OrdinalIgnoreCase);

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

    public SetupForm(bool demoComplete = false, string? payloadOverride = null, int updateParentPid = 0, string? expectedUpdateVersion = null, bool quiet = false)
    {
        _demoComplete = demoComplete;
        _quiet = quiet;
        _payloadOverride = payloadOverride;
        _updateParentPid = updateParentPid;
        _expectedUpdateVersion = expectedUpdateVersion;
        _installRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MosPractice");
        _appDir = Path.Combine(_installRoot, "App");
        _desktopExePath = Path.Combine(_appDir, "MosPractice.Desktop.exe");

        Text = $"Cài đặt MosPractice v{AppVersion}";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(700, 440);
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

    private void BuildHeader()
    {
        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 64,
            BackColor = Color.FromArgb(0x0F, 0x6C, 0xBD),
            Padding = new Padding(20, 12, 20, 10)
        };
        var title = new Label
        {
            Text = $"MosPractice v{AppVersion} — Trình cài đặt 1-Click",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 13f, FontStyle.Bold),
            Location = new Point(20, 10),
            AutoSize = true
        };
        var sub = new Label
        {
            Text = "Nền tảng luyện thi MOS tích hợp trực tiếp Word · Excel · PowerPoint",
            ForeColor = Color.FromArgb(220, 238, 255),
            Font = new Font("Segoe UI", 9f),
            Location = new Point(20, 36),
            AutoSize = true
        };
        header.Controls.AddRange(new Control[] { title, sub });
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
        _stageComplete = new Panel { Dock = DockStyle.Fill, Visible = false, Padding = new Padding(22, 14, 22, 14) };

        var lblOk = new Label
        {
            Text = $"✓ Cài đặt MosPractice v{AppVersion} thành công!",
            Font = new Font("Segoe UI", 13.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x10, 0x7C, 0x41),
            Location = new Point(22, 14),
            AutoSize = true
        };
        var lblAsk = new Label
        {
            Text = "Bạn muốn mở ứng dụng nào để bắt đầu luyện tập? (Đã đăng ký mospractice:// và .mospractice)",
            ForeColor = Color.FromArgb(0x4B, 0x55, 0x63),
            Location = new Point(22, 44),
            Size = new Size(636, 22)
        };
        _stageComplete.Controls.AddRange(new Control[] { lblOk, lblAsk });

        var apps = DetectOfficeApps();
        int x = 22;
        foreach (var a in apps)
        {
            var card = new Panel
            {
                Location = new Point(x, 80),
                Size = new Size(202, 182),
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
            var topBar = new Panel { Dock = DockStyle.Top, Height = 6, BackColor = a.BrandColor };
            var badge = new Label
            {
                Text = a.AppKey == "word" ? "W" : a.AppKey == "powerpoint" ? "P" : "X",
                BackColor = a.BrandColor,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 15f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(16, 18),
                Size = new Size(38, 38)
            };
            var name = new Label
            {
                Text = a.DisplayName,
                Font = new Font("Segoe UI Semibold", 10.5f),
                Location = new Point(16, 66),
                AutoSize = true
            };
            var status = new Label
            {
                Text = a.IsInstalled ? $"✓ Đã cài · {a.ExamCode}" : "✗ Chưa cài trên máy",
                ForeColor = a.IsInstalled ? Color.FromArgb(0x10, 0x7C, 0x41) : Color.FromArgb(0xC5, 0x0F, 0x1F),
                Font = new Font("Segoe UI", 8.5f),
                Location = new Point(16, 92),
                AutoSize = true
            };
            var chk = new CheckBox
            {
                Text = a.IsInstalled ? "Chọn mở ngay" : "Chưa cài Office",
                Checked = a.IsInstalled && a.AppKey == "excel",
                Enabled = a.IsInstalled,
                Location = new Point(16, 114),
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5f)
            };
            _appChecks[a.AppKey] = chk;
            var btn = new Button
            {
                Text = a.IsInstalled ? $"Mở {a.DisplayName.Replace("Microsoft ", "")}" : "Chưa có Office",
                Location = new Point(16, 140),
                Size = new Size(168, 30),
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

            card.Controls.AddRange(new Control[] { topBar, badge, name, status, chk, btn });
            _stageComplete.Controls.Add(card);
            x += 214;
        }

        var btnOpenSelected = new Button
        {
            Text = "Mở và bắt đầu",
            Location = new Point(22, 286),
            Size = new Size(146, 36),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x10, 0x7C, 0x41),
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 9.2f)
        };
        btnOpenSelected.FlatAppearance.BorderSize = 0;
        btnOpenSelected.Click += (_, _) =>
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

        var btnOpenDesktop = new Button
        {
            Text = "Chỉ mở MosPractice, chọn sau",
            Location = new Point(178, 286),
            Size = new Size(216, 36),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x0F, 0x6C, 0xBD),
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 9.2f)
        };
        btnOpenDesktop.FlatAppearance.BorderSize = 0;
        btnOpenDesktop.Click += (_, _) =>
        {
            TryStartDesktop("--home");
            Close();
        };

        var btnLater = new Button
        {
            Text = "Đóng",
            Location = new Point(572, 286),
            Size = new Size(84, 36),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White
        };
        btnLater.Click += (_, _) => Close();

        _stageComplete.Controls.AddRange(new Control[] { btnOpenSelected, btnOpenDesktop, btnLater });
        Controls.Add(_stageComplete);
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

                Log("4/5 Đăng ký Excel-DNA Add-in & Trusted Location (không đóng ép Office)...", 85);
                RegisterExcelAddInIfPresent();

                Log("5/5 Tạo lối tắt Desktop/Start Menu & hoàn tất phiên bản v" + AppVersion + "...", 100);
                CreateDesktopShortcut();
                File.WriteAllText(Path.Combine(_appDir, "version.txt"), AppVersion);
                var srvFile = Path.Combine(_appDir, "lms-server.txt");
                if (!File.Exists(srvFile))
                    File.WriteAllText(srvFile, "https://excelpractice.onrender.com");
            });

            await Task.Delay(300);
            if (_updateParentPid > 0 || !string.IsNullOrWhiteSpace(_expectedUpdateVersion))
            {
                var verifyVer = string.IsNullOrWhiteSpace(_expectedUpdateVersion) ? AppVersion : _expectedUpdateVersion;
                if (_pendingExcelRestart)
                {
                    MessageBox.Show(
                        this,
                        $"Đã cập nhật MosPractice Desktop lên v{verifyVer}!\n\nLưu ý: Microsoft Excel đang mở nên Add-in Excel (.xll) sẽ áp dụng sau khi bạn lưu bài và khởi động lại Excel.",
                        "Cập nhật hoàn tất — Chờ khởi động lại Excel",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                TryStartDesktop($"--post-update-verify {verifyVer}");
                Close();
                return;
            }
            if (_quiet)
            {
                Close();
                return;
            }
            ShowCompleteStage();
        }
        catch (Exception ex)
        {
            Log("Lỗi cài đặt: " + ex.Message, _progress.Value);
            MessageBox.Show(this, "Không thể hoàn tất cài đặt:\n" + ex.Message, "Lỗi cài đặt MosPractice", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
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

        using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\mospractice"))
        {
            k.SetValue("", "URL:MosPractice Protocol");
            k.SetValue("URL Protocol", "");
            using var cmd = k.CreateSubKey(@"shell\open\command");
            cmd.SetValue("", $"\"{targetExe}\" \"%1\"");
        }

        foreach (var ext in new[] { ".mospractice", ".expractice" })
        {
            using var ek = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ext}");
            ek.SetValue("", "MosPractice.ExamPackage");
        }
        using (var pk = Registry.CurrentUser.CreateSubKey(@"Software\Classes\MosPractice.ExamPackage"))
        {
            pk.SetValue("", "MosPractice Exam Package");
            using var cmd = pk.CreateSubKey(@"shell\open\command");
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
            var lnkPath = Path.Combine(desktop, "MosPractice.lnk");
            dynamic sc = shell.CreateShortcut(lnkPath);
            sc.TargetPath = _desktopExePath;
            sc.Arguments = "--pick-office";
            sc.WorkingDirectory = _appDir;
            sc.Description = "MosPractice — Luyện thi MOS Word, Excel, PowerPoint";
            sc.Save();

            var startPrograms = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "MosPractice");
            Directory.CreateDirectory(startPrograms);
            dynamic resetSc = shell.CreateShortcut(Path.Combine(startPrograms, "MosPractice - Khôi phục màn hình.lnk"));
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
