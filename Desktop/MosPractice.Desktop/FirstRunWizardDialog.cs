using System.Text.Json;

namespace MosPractice.Desktop;

/// <summary>
/// Vấn đề 5: Trình hướng dẫn lần đầu (First-Run Wizard) 3 bước, có thể bỏ qua:
/// 1. Chọn ứng dụng Office (Excel / Word / PowerPoint)
/// 2. Đăng nhập Google / MSSV hoặc dùng offline
/// 3. Sẵn sàng mở đề mẫu đầu tiên
/// </summary>
public sealed class FirstRunWizardDialog : Form
{
    public string SelectedApp { get; private set; } = "excel";
    public bool StartFirstSampleImmediately { get; private set; }

    private int _step;
    private readonly Panel _body = new() { Dock = DockStyle.Fill, Padding = new Padding(24, 16, 24, 12) };
    private readonly Label _lblStepTitle = new();
    private readonly Label _lblStepSub = new();
    private readonly Button _btnBack = new();
    private readonly Button _btnSkip = new();
    private readonly Button _btnNext = new();
    private readonly string _serverUrl;

    private static string PrefsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MosPractice", "desktop-prefs.json");

    public static bool ShouldShow()
    {
        try
        {
            if (!File.Exists(PrefsPath)) return true;
            using var doc = JsonDocument.Parse(File.ReadAllText(PrefsPath));
            return !(doc.RootElement.TryGetProperty("firstRunCompleted", out var v) && v.GetBoolean());
        }
        catch { return true; }
    }

    public static void MarkCompleted(string preferredApp)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PrefsPath)!);
            var payload = new Dictionary<string, object?>
            {
                ["firstRunCompleted"] = true,
                ["preferredApp"] = SubjectTheme.NormalizeApp(preferredApp),
                ["completedAt"] = DateTime.UtcNow.ToString("O")
            };
            File.WriteAllText(PrefsPath, JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    public static string LoadPreferredApp()
    {
        try
        {
            var appTxt = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MosPractice", "preferred-app.txt");
            if (File.Exists(appTxt))
                return SubjectTheme.NormalizeApp(File.ReadAllText(appTxt).Trim());
            if (File.Exists(PrefsPath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(PrefsPath));
                if (doc.RootElement.TryGetProperty("preferredApp", out var v))
                    return SubjectTheme.NormalizeApp(v.GetString());
            }
        }
        catch { }
        return "excel";
    }

    public FirstRunWizardDialog(string serverUrl)
    {
        _serverUrl = serverUrl;
        SelectedApp = LoadPreferredApp();

        Text = "Chào mừng đến với MosPractice";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = false;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(640, 420);
        BackColor = Color.FromArgb(0xF5, 0xF7, 0xFA);
        Font = new Font("Segoe UI", 9.5f);

        var header = new Panel { Dock = DockStyle.Top, Height = 68, BackColor = Color.FromArgb(0x0F, 0x6C, 0xBD) };
        _lblStepTitle.ForeColor = Color.White;
        _lblStepTitle.Font = new Font("Segoe UI", 12.5f, FontStyle.Bold);
        _lblStepTitle.Location = new Point(22, 10);
        _lblStepTitle.AutoSize = true;

        _lblStepSub.ForeColor = Color.FromArgb(220, 238, 255);
        _lblStepSub.Font = new Font("Segoe UI", 9f);
        _lblStepSub.Location = new Point(22, 38);
        _lblStepSub.AutoSize = true;
        header.Controls.AddRange(new Control[] { _lblStepTitle, _lblStepSub });

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 54, BackColor = Color.White };
        _btnSkip.Text = "Bỏ qua";
        _btnSkip.Location = new Point(20, 11);
        _btnSkip.Size = new Size(88, 32);
        _btnSkip.FlatStyle = FlatStyle.Flat;
        _btnSkip.FlatAppearance.BorderSize = 0;
        _btnSkip.ForeColor = Color.FromArgb(0x5B, 0x65, 0x73);
        _btnSkip.Click += (_, _) => { MarkCompleted(SelectedApp); DialogResult = DialogResult.Cancel; Close(); };

        _btnBack.Text = "← Quay lại";
        _btnBack.Location = new Point(386, 11);
        _btnBack.Size = new Size(102, 32);
        _btnBack.FlatStyle = FlatStyle.Flat;
        _btnBack.BackColor = Color.White;
        _btnBack.Click += (_, _) => { if (_step > 0) { _step--; RenderStep(); } };

        _btnNext.Text = "Tiếp tục →";
        _btnNext.Location = new Point(498, 11);
        _btnNext.Size = new Size(122, 32);
        _btnNext.FlatStyle = FlatStyle.Flat;
        _btnNext.FlatAppearance.BorderSize = 0;
        _btnNext.BackColor = Color.FromArgb(0x0F, 0x6C, 0xBD);
        _btnNext.ForeColor = Color.White;
        _btnNext.Font = new Font("Segoe UI Semibold", 9.2f);
        _btnNext.Click += (_, _) =>
        {
            if (_step < 2)
            {
                _step++;
                RenderStep();
            }
            else
            {
                MarkCompleted(SelectedApp);
                DialogResult = DialogResult.OK;
                Close();
            }
        };

        footer.Controls.AddRange(new Control[] { _btnSkip, _btnBack, _btnNext });
        Controls.AddRange(new Control[] { _body, header, footer });
        RenderStep();
    }

    private void RenderStep()
    {
        _body.Controls.Clear();
        _btnBack.Visible = _step > 0;
        _btnNext.Text = _step < 2 ? "Tiếp tục →" : "Vào màn hình chính";

        if (_step == 0)
        {
            _lblStepTitle.Text = "Bước 1/3 — Chọn môn học chính của bạn";
            _lblStepSub.Text = "Bạn luôn có thể chuyển đổi qua lại giữa Excel, Word và PowerPoint bất cứ lúc nào.";
            var items = new[]
            {
                ("excel", "Microsoft Excel", "MO-210 · Bảng tính, công thức, biểu đồ, Pivot/Table", Color.FromArgb(0x10, 0x7C, 0x41)),
                ("word", "Microsoft Word", "MO-110 · Văn bản, Styles, bảng biểu, mục lục, Header/Footer", Color.FromArgb(0x18, 0x5A, 0xBD)),
                ("powerpoint", "Microsoft PowerPoint", "MO-310 · Slide Master, Section, hiệu ứng, thuyết trình", Color.FromArgb(0xC4, 0x3E, 0x1C)),
            };
            int y = 16;
            foreach (var (key, title, desc, color) in items)
            {
                bool active = SelectedApp == key;
                var card = new Panel
                {
                    Location = new Point(24, y),
                    Size = new Size(576, 74),
                    BackColor = active ? Color.FromArgb(236, 245, 255) : Color.White,
                    BorderStyle = BorderStyle.FixedSingle,
                    Cursor = Cursors.Hand
                };
                var bar = new Panel { Dock = DockStyle.Left, Width = 6, BackColor = color };
                var rb = new RadioButton
                {
                    Text = title,
                    Checked = active,
                    Font = new Font("Segoe UI Semibold", 10.5f),
                    ForeColor = color,
                    Location = new Point(18, 12),
                    AutoSize = true
                };
                var lbl = new Label
                {
                    Text = desc,
                    ForeColor = Color.FromArgb(0x4B, 0x55, 0x63),
                    Location = new Point(36, 40),
                    AutoSize = true
                };
                void Pick() { SelectedApp = key; RenderStep(); }
                rb.CheckedChanged += (_, _) => { if (rb.Checked) Pick(); };
                card.Click += (_, _) => Pick();
                lbl.Click += (_, _) => Pick();
                card.Controls.AddRange(new Control[] { bar, rb, lbl });
                _body.Controls.Add(card);
                y += 86;
            }
        }
        else if (_step == 1)
        {
            _lblStepTitle.Text = "Bước 2/3 — Đăng nhập tài khoản MosPractice (tùy chọn)";
            _lblStepSub.Text = "Đăng nhập để mở Study Guide, Bài tập lớp và tự động đồng bộ điểm lên Web LMS.";

            var auth = SecureAuthStore.Load();
            var lblInfo = new Label
            {
                Text = auth.IsSignedIn
                    ? $"✓ Bạn đã đăng nhập với tài khoản: {auth.DisplayName} ({auth.Role}).\nNhấn 'Tiếp tục' để sang bước cuối."
                    : "Bạn có thể đăng nhập bằng Google, MSSV hoặc tài khoản lớp. Nếu chưa cần đồng bộ, hãy chọn 'Dùng offline' và bấm Tiếp tục.",
                Location = new Point(24, 24),
                Size = new Size(576, 54),
                ForeColor = Color.FromArgb(0x1B, 0x1F, 0x24)
            };
            var btnLogin = new Button
            {
                Text = auth.IsSignedIn ? "Đổi tài khoản / Xem Bài của tôi" : "Đăng nhập bằng Google / MSSV",
                Location = new Point(24, 92),
                Size = new Size(260, 38),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(0x0F, 0x6C, 0xBD),
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 9.5f)
            };
            btnLogin.FlatAppearance.BorderSize = 0;
            btnLogin.Click += (_, _) =>
            {
                using var dlg = new LoginMyItemsDialog(SecureAuthStore.Load());
                dlg.ShowDialog(this);
                RenderStep();
            };

            var btnGuide = new Button
            {
                Text = "Xem hướng dẫn nhanh theo môn (?)",
                Location = new Point(296, 92),
                Size = new Size(240, 38),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White
            };
            btnGuide.Click += (_, _) =>
            {
                using var g = new PerAppGuideDialog(SelectedApp);
                g.ShowDialog(this);
            };

            _body.Controls.AddRange(new Control[] { lblInfo, btnLogin, btnGuide });
        }
        else
        {
            var subj = SubjectTheme.GetSubject(SelectedApp);
            var tokens = SubjectTheme.GetTokens(SelectedApp, false);
            _lblStepTitle.Text = "Bước 3/3 — Sẵn sàng luyện thi MOS!";
            _lblStepSub.Text = $"Đã chọn môn mặc định: {subj.Name} ({subj.ExamCode}).";

            var lbl = new Label
            {
                Text = "• Bạn có thể làm bài trực tiếp trong Excel, Word, PowerPoint và bấm 'Kiểm tra câu này' ngay lập tức mà KHÔNG cần nhấn Ctrl+S.\n"
                     + "• Chế độ Training có gợi ý & đáp án; chế độ Testing mô phỏng thi thật 50 phút.\n"
                     + "• Mọi bài làm đang dở được tự động sao lưu định kỳ để khôi phục nếu Office đóng đột ngột.",
                Location = new Point(24, 22),
                Size = new Size(576, 110),
                ForeColor = Color.FromArgb(0x1B, 0x1F, 0x24)
            };

            var btnStartNow = new Button
            {
                Text = $"Mở ngay đề mẫu {subj.Name} ({subj.ExamCode})",
                Location = new Point(24, 148),
                Size = new Size(320, 40),
                FlatStyle = FlatStyle.Flat,
                BackColor = tokens.Accent,
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 9.8f)
            };
            btnStartNow.FlatAppearance.BorderSize = 0;
            btnStartNow.Click += (_, _) =>
            {
                StartFirstSampleImmediately = true;
                MarkCompleted(SelectedApp);
                DialogResult = DialogResult.OK;
                Close();
            };
            _body.Controls.AddRange(new Control[] { lbl, btnStartNow });
        }
    }
}
