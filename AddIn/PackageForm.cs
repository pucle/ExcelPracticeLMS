using System.Windows.Forms;
using ExamEngine;

namespace ExcelPractice;

/// <summary>Giáo viên: thông tin để đóng gói bài giao (.expractice) gắn với LMS, có thể ký bằng khoá riêng.</summary>
sealed class PackageForm : Form
{
    readonly TextBox _server = new() { Width = 380 }, _id = new() { Width = 380 }, _submit = new() { Width = 380 }, _token = new() { Width = 380 }, _due = new() { Width = 380 }, _title = new() { Width = 380 }, _key = new() { Width = 300 };
    readonly NumericUpDown _version = new() { Minimum = 1, Maximum = 999, Value = 1, Width = 80 };

    public LmsInfo Lms { get; private set; } = new();
    public string KeyPath => _key.Text.Trim();

    public PackageForm(string examId, string title)
    {
        Text = "Xuất gói giao bài (.expractice)";
        Width = 560; Height = 440; StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
        var (url, token, _) = ExamLibrary.GetLms();
        _server.Text = url; _id.Text = examId; _title.Text = title; _submit.Text = "/api/submissions"; _token.Text = token;
        var grid = new TableLayoutPanel { Dock = DockStyle.Top, Height = 290, ColumnCount = 2, Padding = new Padding(12) };
        void Row(string label, Control c, int r) { grid.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 6, 8, 0) }, 0, r); grid.Controls.Add(c, 1, r); }
        Row("Địa chỉ LMS (để trống nếu nộp tay):", _server, 0);
        Row("Mã bài giao (assignment id):", _id, 1);
        Row("Đường dẫn nhận bài nộp:", _submit, 2);
        Row("Token (dùng chung, tuỳ chọn):", _token, 3);
        Row("Hạn nộp (ISO, vd 2026-12-31T23:59:00Z):", _due, 4);
        Row("Phiên bản:", _version, 5);
        var keyRow = new FlowLayoutPanel { AutoSize = true };
        var pick = new Button { Text = "Chọn…", AutoSize = true };
        var gen = new Button { Text = "Tạo khoá mới…", AutoSize = true };
        pick.Click += (s, e) => { using var od = new OpenFileDialog { Filter = "PEM (*.pem)|*.pem" }; if (od.ShowDialog(this) == DialogResult.OK) _key.Text = od.FileName; };
        gen.Click += (s, e) =>
        {
            using var fb = new FolderBrowserDialog { Description = "Chọn thư mục lưu cặp khoá (private.pem GIỮ BÍ MẬT, public.pem phát cho LMS/học viên)" };
            if (fb.ShowDialog(this) != DialogResult.OK) return;
            var (priv, pub) = AssignmentPackage.GenerateKeyPair();
            File.WriteAllText(Path.Combine(fb.SelectedPath, "private.pem"), priv); File.WriteAllText(Path.Combine(fb.SelectedPath, "public.pem"), pub);
            _key.Text = Path.Combine(fb.SelectedPath, "private.pem");
            MessageBox.Show(this, "Đã tạo private.pem và public.pem.\nĐưa public.pem lên LMS (đường dẫn /api/publickey) để học viên tự tin cậy.", "Khoá ký");
        };
        keyRow.Controls.AddRange(new Control[] { _key, pick, gen });
        Row("Khoá ký riêng private.pem (tuỳ chọn):", keyRow, 6);

        var ok = new Button { Text = "Tạo gói…", AutoSize = true, Left = 12, Top = 330 };
        var cancel = new Button { Text = "Hủy", AutoSize = true, Left = 110, Top = 330, DialogResult = DialogResult.Cancel };
        ok.Click += (s, e) =>
        {
            if (string.IsNullOrWhiteSpace(_id.Text)) { MessageBox.Show(this, "Nhập mã bài giao."); return; }
            Lms = new LmsInfo { ServerUrl = _server.Text.Trim(), AssignmentId = _id.Text.Trim(), SubmitUrl = string.IsNullOrWhiteSpace(_server.Text) ? "" : _submit.Text.Trim(), Token = _token.Text.Trim(), Title = _title.Text.Trim(), DueAt = _due.Text.Trim(), Version = (int)_version.Value };
            DialogResult = DialogResult.OK;
        };
        Controls.Add(grid); Controls.Add(ok); Controls.Add(cancel);
        AcceptButton = ok; CancelButton = cancel;
    }
}
