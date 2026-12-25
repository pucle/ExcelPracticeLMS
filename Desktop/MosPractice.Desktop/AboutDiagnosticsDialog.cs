using System.Diagnostics;
using System.Text;

namespace MosPractice.Desktop;

/// <summary>
/// "Giới thiệu / Chẩn đoán" dialog: displays running version, build time, commit SHA, running EXE path,
/// expected install path, legacy ExcelPractice check, server latest version, status, and 1-click Copy Diagnostics.
/// </summary>
public sealed class AboutDiagnosticsDialog : Form
{
    private readonly string _serverUrl;
    private readonly UpdateManifestInfo? _latestManifest;
    private readonly Action _onCheckUpdateNow;
    private TextBox _txtInfo = null!;

    public AboutDiagnosticsDialog(string serverUrl, UpdateManifestInfo? latestManifest, Action onCheckUpdateNow)
    {
        _serverUrl = serverUrl;
        _latestManifest = latestManifest;
        _onCheckUpdateNow = onCheckUpdateNow;

        Text = "CertiLab — Giới thiệu & Chẩn đoán";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(680, 430);
        BackColor = Color.FromArgb(0xF5, 0xF7, 0xFA);
        Font = new Font("Segoe UI", 9.5f);

        BuildUi();
        Shown += (_, _) => { _txtInfo.SelectionLength = 0; _txtInfo.SelectionStart = 0; };
    }

    private string BuildDiagnosticText()
    {
        var cur = UpdateService.CurrentVersion;
        var last = UpdateService.LastCheckResult;
        var manifest = _latestManifest ?? last?.Manifest;
        var latest = manifest?.LatestVersion ?? "(chưa kiểm tra)";
        string status = last?.Status switch
        {
            UpdateCheckStatus.Failed => $"Không kiểm tra được ({last.ErrorReason}) lúc {last.CheckedAtLocal:HH:mm:ss}",
            UpdateCheckStatus.UpdateAvailable => $"Có phiên bản mới: v{manifest?.LatestVersion} (kiểm tra lúc {last.CheckedAtLocal:HH:mm:ss})",
            UpdateCheckStatus.UpToDate => $"Đã mới nhất (kiểm tra lúc {last.CheckedAtLocal:HH:mm:ss})",
            _ => manifest == null
                ? "Chưa kiểm tra cập nhật"
                : UpdateService.IsNewer(manifest.LatestVersion, cur)
                    ? $"Có phiên bản mới: v{manifest.LatestVersion}"
                    : "Đã mới nhất"
        };
        if (UpdateService.IsPendingExcelRestart)
            status += " · Add-in Excel đang chờ khởi động lại Excel";

        var sb = new StringBuilder();
        sb.AppendLine($"Sản phẩm            : CertiLab — Nền tảng luyện thi và mô phỏng chứng chỉ MOS");
        sb.AppendLine($"Phiên bản đang chạy : v{cur}");
        sb.AppendLine($"Giờ build (UTC)     : {UpdateService.BuildTimeUtc}");
        sb.AppendLine($"Commit Git          : {UpdateService.BuildCommit}");
        sb.AppendLine($"Kênh cập nhật       : {manifest?.Channel ?? "stable"}");
        sb.AppendLine($"URL Manifest        : {(last?.ManifestUrl ?? $"{_serverUrl.TrimEnd('/')}/api/addin/update-manifest")}");
        sb.AppendLine($"Phiên bản máy chủ   : {(latest.StartsWith("(") ? latest : "v" + latest)}");
        sb.AppendLine($"Trạng thái          : {status}");
        sb.AppendLine();
        sb.AppendLine($"Đường dẫn đang chạy : {UpdateService.RunningExePath}");
        sb.AppendLine($"Thư mục cài chuẩn   : {UpdateService.ExpectedInstallDir}");
        sb.AppendLine($"Đúng thư mục chuẩn  : {(UpdateService.IsRunningFromExpectedInstallDir ? "Có" : "KHÔNG (đang chạy từ bản rời/thư mục khác)")}");
        sb.AppendLine($"Bản ExcelPractice cũ: {(UpdateService.HasLegacyExcelPracticeDir ? "Còn tồn tại (%LOCALAPPDATA%\\ExcelPractice\\App)" : "Đã dọn sạch")}");
        sb.AppendLine($"Add-in Excel (.xll) : {(UpdateService.IsPendingExcelRestart ? "Chờ khởi động lại Excel để áp dụng bản mới" : "Sẵn sàng")}");
        sb.AppendLine($"Nhật ký cập nhật    : {UpdateService.UpdateLogPath}");
        sb.AppendLine($"Hệ điều hành        : {Environment.OSVersion} ({(Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit")})");
        sb.AppendLine($"Máy chủ LMS         : {_serverUrl}");
        return sb.ToString();
    }

    private void BuildUi()
    {
        var header = new Panel { Dock = DockStyle.Top, Height = 54, BackColor = Color.FromArgb(0x0F, 0x6C, 0xBD), Padding = new Padding(16, 10, 16, 10) };
        var lblTitle = new Label
        {
            Text = $"CertiLab v{UpdateService.CurrentVersion} — Giới thiệu && Chẩn đoán",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 12f, FontStyle.Bold),
            Location = new Point(16, 14),
            AutoSize = true
        };
        header.Controls.Add(lblTitle);

        _txtInfo = new TextBox
        {
            Location = new Point(16, 68),
            Size = new Size(648, 294),
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = Color.White,
            Font = new Font("Consolas", 9.2f),
            TabStop = false,
            Text = BuildDiagnosticText()
        };

        var btnBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 52,
            Padding = new Padding(14, 8, 14, 8),
            WrapContents = false,
            BackColor = Color.Transparent
        };

        var btnCopy = new Button
        {
            Text = "Sao chép thông tin chẩn đoán",
            AutoSize = true,
            Height = 34,
            Padding = new Padding(10, 0, 10, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x0F, 0x6C, 0xBD),
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 9f),
            Margin = new Padding(0, 0, 8, 0)
        };
        btnCopy.FlatAppearance.BorderSize = 0;
        btnCopy.Click += (_, _) =>
        {
            try
            {
                Clipboard.SetText(_txtInfo.Text);
                btnCopy.Text = "✓ Đã sao chép!";
            }
            catch { }
        };

        var btnLogs = new Button
        {
            Text = "Mở thư mục logs",
            AutoSize = true,
            Height = 34,
            Padding = new Padding(10, 0, 10, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White,
            Margin = new Padding(0, 0, 8, 0)
        };
        btnLogs.Click += (_, _) =>
        {
            try
            {
                Directory.CreateDirectory(UpdateService.LogsDir);
                Process.Start(new ProcessStartInfo { FileName = UpdateService.LogsDir, UseShellExecute = true });
            }
            catch { }
        };

        var btnCheck = new Button
        {
            Text = "Kiểm tra cập nhật",
            AutoSize = true,
            Height = 34,
            Padding = new Padding(10, 0, 10, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White,
            Margin = new Padding(0, 0, 8, 0)
        };
        btnCheck.Click += (_, _) => { Close(); _onCheckUpdateNow(); };

        var btnClose = new Button
        {
            Text = "Đóng",
            AutoSize = true,
            MinimumSize = new Size(84, 34),
            Height = 34,
            Padding = new Padding(10, 0, 10, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White
        };
        btnClose.Click += (_, _) => Close();

        btnBar.Controls.AddRange(new Control[] { btnCopy, btnLogs, btnCheck, btnClose });
        Controls.AddRange(new Control[] { _txtInfo, btnBar, header });
    }
}
