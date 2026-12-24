using System.Diagnostics;
using System.Text.Json;

namespace MosPractice.Desktop;

/// <summary>
/// "Bài của tôi": danh sách dòng đủ thông tin (huy hiệu môn, tên đầy đủ, chế độ, tiến độ, thời gian, ngày, trạng thái),
/// lọc môn/trạng thái, tìm kiếm, mới nhất trước, Enter/đúp chuột để mở, tiến trình từng bước + Hủy, lỗi thân thiện + hành động.
/// </summary>
public sealed class MyItemsPanel : UserControl
{
    public event Action<LoadedExamPackage>? PackageReady;
    public event Action? CloseRequested;

    private SavedAuthSession _session = new();
    private readonly List<MyItem> _all = new();
    private List<MyItem> _view = new();
    private CancellationTokenSource? _cts;
    private MyItem? _failedItem;
    private OpenSessionException? _failure;

    private readonly ComboBox _cboApp = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    private readonly ComboBox _cboStatus = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    private readonly TextBox _txtSearch = new() { PlaceholderText = "Tìm theo tên bài hoặc mã mục tiêu..." };
    private readonly Button _btnRefresh = new() { Text = "Làm mới", Width = 96, Height = 30 };
    private readonly ListBox _list = new();
    private readonly Label _empty = new();
    private readonly Panel _progressPanel = new() { Height = 54, Visible = false };
    private readonly Label _lblStep = new();
    private readonly ProgressBar _bar = new() { Maximum = 4, Minimum = 0 };
    private readonly Button _btnCancel = new() { Text = "Hủy", Width = 84, Height = 28 };
    private readonly Panel _errorPanel = new() { Height = 78, Visible = false };
    private readonly Label _lblError = new();
    private readonly FlowLayoutPanel _errActions = new();
    private readonly Label _lblStatus = new();
    private readonly Button _btnOpen = new() { Text = "Mở bài ngay", Width = 150, Height = 34 };
    private readonly Button _btnClose = new() { Text = "Đóng", Width = 90, Height = 34 };

    public MyItemsPanel()
    {
        Dock = DockStyle.Fill;
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Segoe UI", 9.5f);
        BackColor = Color.FromArgb(0xF5, 0xF7, 0xFA);
        Padding = new Padding(16, 12, 16, 12);

        _cboApp.Items.AddRange(new object[] { "Tất cả môn", "Excel", "Word", "PowerPoint" });
        _cboStatus.Items.AddRange(new object[] { "Mọi trạng thái", "Đang làm", "Hoàn thành", "Hết hạn", "Đề mẫu" });
        _cboApp.SelectedIndex = 0;
        _cboStatus.SelectedIndex = 0;

        var filter = new Panel { Dock = DockStyle.Top, Height = 42 };
        _cboApp.Location = new Point(0, 6);
        _cboStatus.Location = new Point(140, 6);
        _txtSearch.Location = new Point(290, 7);
        _txtSearch.Width = 300;
        _txtSearch.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _btnRefresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        filter.Controls.AddRange(new Control[] { _cboApp, _cboStatus, _txtSearch, _btnRefresh });
        filter.Resize += (_, _) =>
        {
            _btnRefresh.Location = new Point(filter.Width - _btnRefresh.Width, 5);
            _txtSearch.Width = Math.Max(160, _btnRefresh.Left - _txtSearch.Left - 10);
        };

        _list.Dock = DockStyle.Fill;
        _list.DrawMode = DrawMode.OwnerDrawFixed;
        _list.ItemHeight = 78;
        _list.IntegralHeight = false;
        _list.BorderStyle = BorderStyle.None;
        _list.BackColor = Color.FromArgb(0xF5, 0xF7, 0xFA);
        _list.DrawItem += DrawRow;

        _empty.Dock = DockStyle.Fill;
        _empty.TextAlign = ContentAlignment.MiddleCenter;
        _empty.ForeColor = Color.FromArgb(0x4B, 0x55, 0x63);
        _empty.Font = new Font("Segoe UI", 10.5f);
        _empty.Visible = false;

        var center = new Panel { Dock = DockStyle.Fill };
        center.Controls.Add(_empty);
        center.Controls.Add(_list);

        _lblStep.Location = new Point(0, 4);
        _lblStep.AutoSize = true;
        _lblStep.Font = new Font("Segoe UI Semibold", 9.5f);
        _bar.Location = new Point(0, 28);
        _bar.Height = 16;
        _bar.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _btnCancel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _progressPanel.Dock = DockStyle.Bottom;
        _progressPanel.Controls.AddRange(new Control[] { _lblStep, _bar, _btnCancel });
        _progressPanel.Resize += (_, _) =>
        {
            _btnCancel.Location = new Point(_progressPanel.Width - _btnCancel.Width, 20);
            _bar.Width = _btnCancel.Left - 12;
        };

        _errorPanel.Dock = DockStyle.Bottom;
        _errorPanel.BackColor = Color.FromArgb(0xFD, 0xEC, 0xEC);
        _errorPanel.Padding = new Padding(10, 6, 10, 6);
        _lblError.Dock = DockStyle.Top;
        _lblError.Height = 34;
        _lblError.ForeColor = Color.FromArgb(0x9B, 0x1C, 0x1C);
        _lblError.Font = new Font("Segoe UI Semibold", 9.2f);
        _errActions.Dock = DockStyle.Fill;
        _errActions.WrapContents = false;
        _errorPanel.Controls.Add(_errActions);
        _errorPanel.Controls.Add(_lblError);

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 46, Padding = new Padding(0, 8, 0, 0) };
        _lblStatus.Dock = DockStyle.Fill;
        _lblStatus.TextAlign = ContentAlignment.MiddleLeft;
        _lblStatus.ForeColor = Color.FromArgb(0x4B, 0x55, 0x63);
        StyleButton(_btnOpen, Color.FromArgb(0x10, 0x7C, 0x41), Color.White);
        StyleButton(_btnClose, Color.White, Color.FromArgb(0x1B, 0x1F, 0x24));
        var right = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        right.Controls.AddRange(new Control[] { _btnOpen, _btnClose });
        bottom.Controls.Add(_lblStatus);
        bottom.Controls.Add(right);

        Controls.Add(center);
        Controls.Add(_errorPanel);
        Controls.Add(_progressPanel);
        Controls.Add(bottom);
        Controls.Add(filter);

        _cboApp.SelectedIndexChanged += (_, _) => ApplyFilter();
        _cboStatus.SelectedIndexChanged += (_, _) => ApplyFilter();
        _txtSearch.TextChanged += (_, _) => ApplyFilter();
        _btnRefresh.Click += async (_, _) => await LoadAsync();
        _btnOpen.Click += async (_, _) => await OpenSelectedAsync();
        _btnClose.Click += (_, _) => CloseRequested?.Invoke();
        _btnCancel.Click += (_, _) => _cts?.Cancel();
        _list.DoubleClick += async (_, _) => await OpenSelectedAsync();
        _list.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.Handled = true; await OpenSelectedAsync(); }
            if (e.KeyCode == Keys.F5) { e.Handled = true; await LoadAsync(); }
        };
        _list.SelectedIndexChanged += (_, _) => _btnOpen.Enabled = _list.SelectedIndex >= 0 && _cts == null;
    }

    private static void StyleButton(Button b, Color back, Color fore)
    {
        b.FlatStyle = FlatStyle.Flat;
        b.BackColor = back;
        b.ForeColor = fore;
        b.Margin = new Padding(8, 0, 0, 0);
        b.Font = new Font("Segoe UI Semibold", 9.5f);
        b.FlatAppearance.BorderColor = Color.FromArgb(0xD8, 0xDE, 0xE6);
    }

    public void Bind(SavedAuthSession session)
    {
        _session = session;
        _ = LoadAsync();
    }

    public IReadOnlyList<MyItem> Items => _all;

    public async Task LoadAsync()
    {
        _lblStatus.Text = "Đang tải danh sách Bài của tôi...";
        _btnRefresh.Enabled = false;
        try
        {
            using var doc = await SecureAuthStore.GetAuthedJsonAsync(_session, "/api/desktop/my-items");
            LoadFromJson(doc.RootElement);
            _lblStatus.Text = $"Đã tải {_all.Count} mục · nhấp đúp hoặc nhấn Enter để mở trong Office.";
        }
        catch (Exception ex)
        {
            SessionOpener.Log("load my-items failed: " + ex.Message);
            _lblStatus.Text = "Lỗi tải danh sách: " + ex.Message;
        }
        finally { _btnRefresh.Enabled = true; }
    }

    public void LoadFromJson(JsonElement root)
    {
        _all.Clear();
        void Add(string prop, string kind)
        {
            if (!root.TryGetProperty(prop, out var arr) || arr.ValueKind != JsonValueKind.Array) return;
            foreach (var el in arr.EnumerateArray())
            {
                var it = MyItem.FromJson(kind, el);
                if (it != null) _all.Add(it);
            }
        }
        Add("savedTests", "saved");
        Add("completedTests", "completed");
        Add("sampleExams", "sample");
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var app = _cboApp.SelectedIndex switch { 1 => "excel", 2 => "word", 3 => "powerpoint", _ => "" };
        var status = _cboStatus.SelectedIndex switch { 1 => "in_progress", 2 => "completed", 3 => "expired", 4 => "sample", _ => "" };
        var q = _txtSearch.Text.Trim();
        _view = _all
            .Where(i => app.Length == 0 || i.App == app)
            .Where(i => status.Length == 0 || i.Status == status)
            .Where(i => q.Length == 0 || i.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                        || i.Objectives.Any(o => o.Contains(q, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(i => i.Kind == "sample" ? 1 : 0)
            .ThenByDescending(i => i.UpdatedAt ?? DateTime.MinValue)
            .ToList();
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var i in _view) _list.Items.Add(i);
        _list.EndUpdate();
        if (_view.Count > 0) _list.SelectedIndex = 0;

        bool none = _view.Count == 0;
        _empty.Visible = none;
        _list.Visible = !none;
        _empty.Text = _all.Count == 0
            ? "Bạn chưa có bài nào.\n\nVào Study Guide trên web, chọn mục tiêu rồi bấm \"Mở ngay trong MosPractice\",\nhoặc chọn một đề mẫu ở màn hình chính."
            : "Không có bài nào khớp bộ lọc hiện tại.";
        _btnOpen.Enabled = !none && _cts == null;
    }

    // ---------- Vẽ từng dòng ----------
    internal static string FormatElapsed(int sec, int done)
    {
        if (sec <= 0) return done > 0 ? "dưới 1 phút" : "0 phút";
        if (sec < 60) return $"{sec} giây";
        if (sec < 3600) return $"{sec / 60} phút";
        return $"{sec / 3600} giờ {sec % 3600 / 60} phút";
    }

    internal static string StatusLabel(MyItem i) => i.Status switch
    {
        "completed" => $"Hoàn thành · {i.Score1000}/1000",
        "expired" => "Hết hạn",
        "sample" => "Đề mẫu",
        "not_started" => "Chưa bắt đầu",
        _ => (i.ElapsedSeconds == 0 && i.Done == 0) ? "Chưa bắt đầu" : "Đang làm"
    };

    internal static string ModeLabel(string m) => m == "testing" ? "Testing" : m == "assignment" ? "Bài tập" : "Training";

    private void DrawRow(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _view.Count) return;
        var it = _view[e.Index];
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        var r = Rectangle.Inflate(e.Bounds, -2, -3);
        bool sel = (e.State & DrawItemState.Selected) != 0;
        var subj = SubjectTheme.GetSubject(it.App);

        using (var bg = new SolidBrush(sel ? Color.FromArgb(0xE8, 0xF1, 0xFB) : Color.White)) g.FillRectangle(bg, r);
        using (var bd = new Pen(sel ? subj.AccentLight : Color.FromArgb(0xE1, 0xE6, 0xEC))) g.DrawRectangle(bd, r);

        // Huy hiệu môn (màu + chữ cái) — luôn đủ rộng, không bị cắt
        var badge = new Rectangle(r.Left + 10, r.Top + 12, 46, 46);
        using (var bb = new SolidBrush(subj.AccentLight)) g.FillEllipse(bb, badge);
        var letter = it.App == "word" ? "W" : it.App == "powerpoint" ? "P" : "X";
        using (var f = new Font("Segoe UI", 15f, FontStyle.Bold))
            TextRenderer.DrawText(g, letter, f, badge, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        // Chip trạng thái bên phải
        var chipText = StatusLabel(it);
        var chipColor = it.Status switch
        {
            "completed" => Color.FromArgb(0x10, 0x7C, 0x41),
            "expired" => Color.FromArgb(0x6B, 0x72, 0x80),
            "sample" => Color.FromArgb(0x0F, 0x6C, 0xBD),
            _ => Color.FromArgb(0xB4, 0x5F, 0x06)
        };
        var chipIcon = it.Status switch { "completed" => "✓ ", "expired" => "⌛ ", "sample" => "★ ", _ => "▶ " };
        using var chipFont = new Font("Segoe UI Semibold", 9f);
        var chipSize = TextRenderer.MeasureText(chipIcon + chipText, chipFont);
        var chip = new Rectangle(r.Right - chipSize.Width - 30, r.Top + 10, chipSize.Width + 20, 24);
        using (var cb = new SolidBrush(Color.FromArgb(24, chipColor))) g.FillRectangle(cb, chip);
        TextRenderer.DrawText(g, chipIcon + chipText, chipFont, chip, chipColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        // Tên đầy đủ (rút gọn bằng dấu … thay vì cắt cụt)
        var textLeft = badge.Right + 12;
        var titleRect = new Rectangle(textLeft, r.Top + 8, Math.Max(80, chip.Left - textLeft - 10), 22);
        using var titleFont = new Font("Segoe UI Semibold", 10.5f);
        TextRenderer.DrawText(g, it.Title, titleFont, titleRect, Color.FromArgb(0x1B, 0x1F, 0x24), TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        // Dòng phụ: Môn · Chế độ · Câu · Tiến độ · Thời gian dùng · Cập nhật
        var parts = new List<string> { subj.Name.Replace("Microsoft ", "") + " " + subj.ExamCode, ModeLabel(it.Mode) };
        if (it.Kind == "sample") parts.Add($"{it.DurationMinutes} phút");
        else
        {
            if (it.Questions > 0) parts.Add($"{it.Done}/{it.Questions} câu");
            parts.Add("Đã dùng: " + FormatElapsed(it.ElapsedSeconds, it.Done));
        }
        var line2 = string.Join("  ·  ", parts);
        var line2Rect = new Rectangle(textLeft, r.Top + 34, r.Right - textLeft - 10, 18);
        using var subFont = new Font("Segoe UI", 9f);
        TextRenderer.DrawText(g, line2, subFont, line2Rect, Color.FromArgb(0x4B, 0x55, 0x63), TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        if (it.Kind != "sample")
        {
            var createdText = Fmt(it.CreatedAt ?? it.UpdatedAt);
            var dates = $"Tạo: {createdText}  ·  Cập nhật: {Fmt(it.UpdatedAt)}";
            var line3Rect = new Rectangle(textLeft, r.Top + 56, r.Right - textLeft - 10, 16);
            using var dFont = new Font("Segoe UI", 8.5f);
            TextRenderer.DrawText(g, dates, dFont, line3Rect, Color.FromArgb(0x6B, 0x72, 0x80), TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
        if (it.Kind == "saved" && it.Questions > 0)
        {
            var barRect = new Rectangle(chip.Left, r.Top + 46, chip.Width, 6);
            using (var tb = new SolidBrush(Color.FromArgb(0xE5, 0xE7, 0xEB))) g.FillRectangle(tb, barRect);
            using (var fb = new SolidBrush(subj.AccentLight))
                g.FillRectangle(fb, new Rectangle(barRect.X, barRect.Y, (int)(barRect.Width * Math.Clamp(it.Done / (double)it.Questions, 0, 1)), barRect.Height));
        }
    }

    private static string Fmt(DateTime? d) => d.HasValue ? d.Value.ToString("dd/MM/yyyy HH:mm") : "—";

    // ---------- Mở bài ----------
    private async Task OpenSelectedAsync()
    {
        if (_list.SelectedIndex < 0 || _list.SelectedIndex >= _view.Count || _cts != null) return;
        await OpenItemAsync(_view[_list.SelectedIndex]);
    }

    private async Task OpenItemAsync(MyItem item)
    {
        _errorPanel.Visible = false;
        _cts = new CancellationTokenSource();
        _btnOpen.Enabled = false;
        _list.Enabled = false;
        _progressPanel.Visible = true;
        _bar.Value = 0;
        var prog = new Progress<OpenProgress>(p =>
        {
            _lblStep.Text = $"Bước {p.Step}/{p.Total}: {p.Text}";
            _bar.Value = Math.Min(_bar.Maximum, p.Step);
        });
        try
        {
            var workDir = Path.Combine(Path.GetTempPath(), "MosPracticeDownloads");
            var pkg = await SessionOpener.OpenAsync(_session, item, workDir, prog, _cts.Token);
            PackageReady?.Invoke(pkg);
        }
        catch (OpenSessionException ex) when (ex.Kind == OpenFailureKind.Cancelled)
        {
            _lblStatus.Text = "Đã hủy mở bài.";
        }
        catch (OpenSessionException ex)
        {
            ShowFailure(item, ex);
        }
        finally
        {
            _progressPanel.Visible = false;
            _cts?.Dispose();
            _cts = null;
            _list.Enabled = true;
            _btnOpen.Enabled = _list.SelectedIndex >= 0;
        }
    }

    private void ShowFailure(MyItem item, OpenSessionException ex)
    {
        _failedItem = item;
        _failure = ex;
        _lblError.Text = ex.Message + "  " + SessionOpener.NextActionHint(ex.Kind);
        _errActions.Controls.Clear();

        void Act(string text, Action a)
        {
            var b = new Button { Text = text, AutoSize = true, Height = 28, FlatStyle = FlatStyle.Flat, BackColor = Color.White, Margin = new Padding(0, 0, 8, 0) };
            b.Click += (_, _) => a();
            _errActions.Controls.Add(b);
        }

        Act("Thử lại", async () => { if (_failedItem != null) await OpenItemAsync(_failedItem); });
        if (item.IsStudyGuide && item.Kind != "sample" && ex.Kind is OpenFailureKind.NoPackage or OpenFailureKind.Corrupt or OpenFailureKind.Unknown or OpenFailureKind.Expired)
            Act("Tạo lại phiên trên máy chủ", async () => await RegenerateAndOpenAsync(item));
        Act("Tải gói .mospractice thủ công", () => DownloadManually(item));
        Act("Chi tiết kỹ thuật & Sao chép", () => SendReport(item, ex));
        _errorPanel.Visible = true;
        _lblStatus.Text = string.IsNullOrWhiteSpace(ex.ErrorCode) ? "Không mở được bài." : $"Không mở được bài (mã: {ex.ErrorCode}).";
    }

    private async Task RegenerateAndOpenAsync(MyItem item)
    {
        try
        {
            _errorPanel.Visible = false;
            _lblStatus.Text = "Đang yêu cầu máy chủ dựng lại phiên...";
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(40));
            var fresh = await SessionOpener.RegenerateStudyGuideAsync(_session, item, cts.Token);
            await OpenItemAsync(fresh);
            await LoadAsync();
        }
        catch (OpenSessionException ex) { ShowFailure(item, ex); }
        catch (Exception ex) { ShowFailure(item, new OpenSessionException(OpenFailureKind.Unknown, ex.Message, ex)); }
    }

    private void DownloadManually(MyItem item)
    {
        try
        {
            var url = _session.ServerUrl.TrimEnd('/') + "/tai-add-in";
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            _lblStatus.Text = "Đã mở trang web: vào Bài của tôi, bấm \"Tải gói bài (.mospractice)\", rồi mở tệp đó.";
        }
        catch { }
    }

    private void SendReport(MyItem item, OpenSessionException ex)
    {
        var report = $"MosPractice v{UpdateService.CurrentVersion}\nItem: {item.Kind}/{item.Id} app={item.App} mode={item.Mode}\nMã lỗi: {ex.ErrorCode} ({ex.Kind})\nRequest ID: {ex.RequestId}\nNội dung: {ex.Message}\nChi tiết: {ex.InnerException?.Message}\nLog: {SessionOpener.LogPath}";
        try { Clipboard.SetText(report); } catch { }
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{SessionOpener.LogPath}\"") { UseShellExecute = true }); } catch { }
        _lblStatus.Text = "Đã sao chép thông tin lỗi vào clipboard và mở thư mục log. Dán vào email/tin nhắn gửi giáo viên hoặc hỗ trợ.";
    }
}

