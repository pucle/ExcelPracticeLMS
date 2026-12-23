using Microsoft.Win32;

namespace MosPractice.Desktop;

/// <summary>
/// Detects real installed Microsoft Office apps (Word / Excel / PowerPoint, 32-bit & 64-bit, M365 / Click-to-Run)
/// via Windows Registry App Paths — never hardcoding installation folders.
/// </summary>
public static class OfficeDetector
{
    public sealed record OfficeAppStatus(string AppKey, string DisplayName, string ExamCode, Color BrandColor, string? ExePath)
    {
        public bool IsInstalled => !string.IsNullOrWhiteSpace(ExePath) && File.Exists(ExePath);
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

    public static OfficeAppStatus[] DetectAll() => new[]
    {
        new OfficeAppStatus("word", "Microsoft Word", "MO-110", Color.FromArgb(0x18, 0x5A, 0xBD), FindAppPath("WINWORD.EXE")),
        new OfficeAppStatus("excel", "Microsoft Excel", "MO-210", Color.FromArgb(0x10, 0x7C, 0x41), FindAppPath("EXCEL.EXE")),
        new OfficeAppStatus("powerpoint", "Microsoft PowerPoint", "MO-310", Color.FromArgb(0xC4, 0x3E, 0x1C), FindAppPath("POWERPNT.EXE")),
    };
}

/// <summary>
/// Visual 3-card chooser for Microsoft Word / Excel / PowerPoint (used after setup or standalone launch).
/// </summary>
public sealed class OfficePickerDialog : Form
{
    public string? SelectedApp { get; private set; }

    public OfficePickerDialog(string heading = "Bạn muốn mở ứng dụng nào để bắt đầu luyện tập?", string sub = "Chọn 1 ứng dụng Office — MosPractice sẽ tự mở đúng ứng dụng và giao diện môn đó.")
    {
        Text = "MosPractice — Chọn ứng dụng Office";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(640, 310);
        BackColor = Color.FromArgb(0xF5, 0xF7, 0xFA);
        Font = new Font("Segoe UI", 9.5f);

        var lblTitle = new Label
        {
            Text = heading,
            Font = new Font("Segoe UI", 13.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0x1B, 0x1F, 0x24),
            Location = new Point(22, 18),
            AutoSize = true
        };
        var lblSub = new Label
        {
            Text = sub,
            ForeColor = Color.FromArgb(0x57, 0x60, 0x6A),
            Location = new Point(22, 48),
            Size = new Size(596, 22)
        };
        Controls.AddRange(new Control[] { lblTitle, lblSub });

        var apps = OfficeDetector.DetectAll();
        int x = 22;
        foreach (var a in apps)
        {
            var card = new Panel
            {
                Location = new Point(x, 84),
                Size = new Size(190, 162),
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
            var topBar = new Panel { Dock = DockStyle.Top, Height = 6, BackColor = a.BrandColor };
            var badge = new Label
            {
                Text = a.AppKey == "word" ? "W" : a.AppKey == "powerpoint" ? "P" : "X",
                BackColor = a.BrandColor,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 14f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(14, 18),
                Size = new Size(36, 36)
            };
            var name = new Label
            {
                Text = a.DisplayName,
                Font = new Font("Segoe UI Semibold", 10.5f),
                Location = new Point(14, 62),
                AutoSize = true
            };
            var status = new Label
            {
                Text = a.IsInstalled ? $"✓ Đã cài · {a.ExamCode}" : "✗ Chưa cài trên máy",
                ForeColor = a.IsInstalled ? Color.FromArgb(0x10, 0x7C, 0x41) : Color.FromArgb(0xC5, 0x0F, 0x1F),
                Font = new Font("Segoe UI", 8.5f),
                Location = new Point(14, 86),
                AutoSize = true
            };
            var btn = new Button
            {
                Text = a.IsInstalled ? $"Mở {a.DisplayName.Replace("Microsoft ", "")}" : "Chưa có Office",
                Location = new Point(14, 118),
                Size = new Size(160, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = a.IsInstalled ? a.BrandColor : Color.FromArgb(0xE5, 0xE7, 0xEB),
                ForeColor = a.IsInstalled ? Color.White : Color.FromArgb(0x6B, 0x72, 0x80),
                Font = new Font("Segoe UI Semibold", 9f)
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.Click += (_, _) =>
            {
                if (!a.IsInstalled)
                {
                    MessageBox.Show(this, $"Chưa tìm thấy {a.DisplayName} trên máy tính.\n\nBạn có thể chọn ứng dụng Office khác đã cài hoặc cài Microsoft Office trước.", "Chưa tìm thấy ứng dụng Office", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                SelectedApp = a.AppKey;
                DialogResult = DialogResult.OK;
                Close();
            };

            card.Controls.AddRange(new Control[] { topBar, badge, name, status, btn });
            Controls.Add(card);
            x += 202;
        }

        var btnLater = new Button
        {
            Text = "Để sau",
            Location = new Point(526, 262),
            Size = new Size(92, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White
        };
        btnLater.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        Controls.Add(btnLater);
    }
}
