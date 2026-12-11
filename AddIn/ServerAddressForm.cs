using System.Drawing;
using System.Windows.Forms;
using ExamEngine;

namespace ExcelPractice;

/// <summary>
/// Hộp hỏi địa chỉ máy chủ khi máy này chưa được cấu hình (hoặc địa chỉ đang dùng không kết nối được).
/// Kiểm tra bằng /healthz trước khi lưu để không lưu nhầm địa chỉ trang web (Vercel).
/// </summary>
sealed class ServerAddressForm : Form
{
    readonly TextBox _url = new() { Dock = DockStyle.Top, Font = new Font("Segoe UI", 10.5f) };
    readonly Label _status = new() { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 9f), Padding = new Padding(0, 8, 0, 0) };
    readonly Button _ok = new() { Text = "Kiểm tra và lưu", AutoSize = true, Padding = new Padding(10, 4, 10, 4) };
    readonly Button _later = new() { Text = "Để sau", AutoSize = true, Padding = new Padding(10, 4, 10, 4), DialogResult = DialogResult.Cancel };
    bool _busy;

    /// <summary>Địa chỉ đã kiểm tra và lưu (null nếu người dùng chọn "Để sau").</summary>
    public string? Result { get; private set; }

    public ServerAddressForm(string? initial, string? reason)
    {
        Text = "Địa chỉ máy chủ của lớp";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(460, 250);
        Padding = new Padding(16);

        var intro = new Label
        {
            Dock = DockStyle.Top, Height = 92, Font = new Font("Segoe UI", 9.5f),
            Text = (string.IsNullOrWhiteSpace(reason) ? "" : reason + "\n\n") +
                   "Nhập địa chỉ MÁY CHỦ do giáo viên cung cấp, ví dụ https://ten-dich-vu.onrender.com\n" +
                   "(không phải địa chỉ trang web Vercel).",
        };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft };
        buttons.Controls.Add(_later);
        buttons.Controls.Add(_ok);

        var local = (initial ?? "").Contains("localhost", StringComparison.OrdinalIgnoreCase) || (initial ?? "").Contains("127.0.0.1");
        _url.Text = local ? "" : (initial ?? "");

        Controls.Add(_status);
        Controls.Add(buttons);
        Controls.Add(new Panel { Dock = DockStyle.Top, Height = 8 });
        Controls.Add(_url);
        Controls.Add(intro);
        AcceptButton = _ok; CancelButton = _later;
        _ok.Click += async (s, e) => await CheckAndSaveAsync();
        Shown += (s, e) => _url.Focus();
    }

    async Task CheckAndSaveAsync()
    {
        if (_busy) return;
        var url = ExamLibrary.NormalizeServerUrl(_url.Text);
        if (url.Length == 0) { _status.ForeColor = Color.FromArgb(0xB9, 0x1C, 0x1C); _status.Text = "Hãy nhập địa chỉ máy chủ."; return; }
        _busy = true; _ok.Enabled = false;
        _status.ForeColor = Color.FromArgb(0x43, 0x38, 0xCA);
        _status.Text = "Đang kiểm tra " + url + " (máy chủ có thể cần 20–40 giây để thức dậy)…";
        try
        {
            var problem = await LiveHttpClient.CheckServerAsync(url, 4);
            if (problem != null) { _status.ForeColor = Color.FromArgb(0xB9, 0x1C, 0x1C); _status.Text = problem; return; }
            var (_, tok, cls) = ExamLibrary.GetLms();
            ExamLibrary.SetLms(url, tok, cls);
            Result = url;
            DialogResult = DialogResult.OK;
            Close();
        }
        finally { _busy = false; _ok.Enabled = true; }
    }
}
