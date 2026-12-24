using System.Diagnostics;

namespace MosPractice.Desktop;

public enum UpdatePromptAction { UpdateNow, SnoozeOneDay, Later }

/// <summary>
/// Friendly Vietnamese "Có phiên bản mới" dialog with Update Now / Snooze 1 Day / Later (or mandatory Update Now).
/// </summary>
public sealed class UpdatePromptDialog : Form
{
    public UpdatePromptAction Choice { get; private set; } = UpdatePromptAction.Later;

    public UpdatePromptDialog(UpdateManifestInfo info, bool examInProgress)
    {
        Text = $"Có phiên bản mới — MosPractice v{info.LatestVersion}";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(520, 330);
        BackColor = Color.FromArgb(0xF5, 0xF7, 0xFA);
        Font = new Font("Segoe UI", 9.5f);

        var header = new Panel { Dock = DockStyle.Top, Height = 56, BackColor = Color.FromArgb(0xD9, 0x77, 0x06) };
        var lblTitle = new Label
        {
            Text = $"⬆ Có phiên bản mới: MosPractice v{info.LatestVersion}",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 12f, FontStyle.Bold),
            Location = new Point(16, 10),
            AutoSize = true
        };
        var lblSub = new Label
        {
            Text = $"Phiên bản hiện tại: v{UpdateService.CurrentVersion}" + (info.Required ? " · Bắt buộc cập nhật" : ""),
            ForeColor = Color.FromArgb(255, 245, 225),
            Font = new Font("Segoe UI", 8.8f),
            Location = new Point(16, 33),
            AutoSize = true
        };
        header.Controls.AddRange(new Control[] { lblTitle, lblSub });

        var notesText = info.ReleaseNotes.Length > 0
            ? "Điểm mới trong phiên bản này:\r\n" + string.Join("\r\n", info.ReleaseNotes.Select(n => "• " + n))
            : "Cải thiện độ ổn định và sửa lỗi mới nhất cho MosPractice.";

        bool excelRunning = Process.GetProcessesByName("EXCEL").Length > 0;
        if (excelRunning)
            notesText += "\r\n\r\nLưu ý: Excel đang mở. Trình cập nhật sẽ KHÔNG tự đóng Excel; Add-in Excel sẽ áp dụng sau khi bạn khởi động lại Excel.";
        if (examInProgress)
            notesText += "\r\n\r\nTiến độ bài làm hiện tại sẽ được tự động lưu trước khi cập nhật.";

        var txtNotes = new TextBox
        {
            Location = new Point(16, 68),
            Size = new Size(488, 194),
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = Color.White,
            Text = notesText
        };

        var btnNow = new Button
        {
            Text = "Cập nhật ngay",
            Location = new Point(16, 278),
            Size = new Size(144, 34),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x10, 0x7C, 0x41),
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 9.5f)
        };
        btnNow.FlatAppearance.BorderSize = 0;
        btnNow.Click += (_, _) => { Choice = UpdatePromptAction.UpdateNow; DialogResult = DialogResult.OK; Close(); };

        Controls.AddRange(new Control[] { header, txtNotes, btnNow });

        if (!info.Required)
        {
            var btnSnooze = new Button
            {
                Text = "Nhắc lại sau 1 ngày",
                Location = new Point(172, 278),
                Size = new Size(166, 34),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White
            };
            btnSnooze.Click += (_, _) => { Choice = UpdatePromptAction.SnoozeOneDay; DialogResult = DialogResult.Cancel; Close(); };

            var btnLater = new Button
            {
                Text = "Để sau",
                Location = new Point(404, 278),
                Size = new Size(100, 34),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White
            };
            btnLater.Click += (_, _) => { Choice = UpdatePromptAction.Later; DialogResult = DialogResult.Cancel; Close(); };

            Controls.AddRange(new Control[] { btnSnooze, btnLater });
        }
    }
}
