namespace MosPractice.Desktop;

/// <summary>
/// Vấn đề 5: Hướng dẫn sử dụng riêng cho từng ứng dụng Office (Excel / Word / PowerPoint)
/// gồm 3 tab mở sẵn đúng môn hiện tại, hướng dẫn từng bước và mục xử lý sự cố.
/// </summary>
public sealed class PerAppGuideDialog : Form
{
    public PerAppGuideDialog(string initialApp = "excel")
    {
        var norm = SubjectTheme.NormalizeApp(initialApp);
        Text = "MosPractice — Hướng dẫn sử dụng theo môn (Excel · Word · PowerPoint)";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(720, 520);
        BackColor = Color.FromArgb(0xF5, 0xF7, 0xFA);
        Font = new Font("Segoe UI", 9.5f);

        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 56,
            BackColor = Color.FromArgb(0x0F, 0x6C, 0xBD),
            Padding = new Padding(18, 10, 18, 8)
        };
        header.Controls.Add(new Label
        {
            Text = "Hướng dẫn luyện thi MOS — Chọn tab môn học bên dưới",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 12f, FontStyle.Bold),
            Location = new Point(18, 8),
            AutoSize = true
        });
        header.Controls.Add(new Label
        {
            Text = "Hướng dẫn Microsoft Office (Excel · Word · PowerPoint) — Chấm trực tiếp không cần Ctrl+S.",
            ForeColor = Color.FromArgb(220, 238, 255),
            Font = new Font("Segoe UI", 8.6f),
            Location = new Point(18, 32),
            AutoSize = true
        });

        var tabs = new TabControl
        {
            Location = new Point(16, 68),
            Size = new Size(688, 392),
            Font = new Font("Segoe UI Semibold", 9.5f)
        };
        tabs.TabPages.Add(BuildTab("Excel (MO-210)", Color.FromArgb(0x10, 0x7C, 0x41), ExcelGuideText()));
        tabs.TabPages.Add(BuildTab("Word (MO-110)", Color.FromArgb(0x18, 0x5A, 0xBD), WordGuideText()));
        tabs.TabPages.Add(BuildTab("PowerPoint (MO-310)", Color.FromArgb(0xC4, 0x3E, 0x1C), PowerPointGuideText()));

        tabs.SelectedIndex = norm == "word" ? 1 : norm == "powerpoint" ? 2 : 0;

        var bottom = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 48,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(16, 8, 16, 8),
            BackColor = Color.White
        };
        var btnClose = new Button
        {
            Text = "Đóng",
            AutoSize = true,
            MinimumSize = new Size(92, 32),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x0F, 0x6C, 0xBD),
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 9f)
        };
        btnClose.FlatAppearance.BorderSize = 0;
        btnClose.Click += (_, _) => Close();
        bottom.Controls.Add(btnClose);

        Controls.AddRange(new Control[] { tabs, header, bottom });
    }

    private static TabPage BuildTab(string title, Color accent, string content)
    {
        var page = new TabPage(title) { BackColor = Color.White, Padding = new Padding(12) };
        var bar = new Panel { Dock = DockStyle.Top, Height = 4, BackColor = accent };
        var box = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.None,
            BackColor = Color.White,
            ForeColor = Color.FromArgb(0x1B, 0x1F, 0x24),
            Font = new Font("Segoe UI", 9.5f),
            Text = content
        };
        page.Controls.Add(box);
        page.Controls.Add(bar);
        return page;
    }

    private static string ExcelGuideText() => string.Join(Environment.NewLine, new[]
    {
        "1. MỞ MOSPRACTICE CÙNG EXCEL (MO-210)",
        "• Cách 1 (Khuyên dùng): Mở shortcut 'MosPractice' trên Desktop/Start Menu -> chọn môn Excel -> chọn đề và bấm 'Bắt đầu bài thi'. Ứng dụng sẽ tự mở file bài tập trong Microsoft Excel và gắn bảng thi phía dưới.",
        "• Cách 2 (Từ trong Excel): Mở Excel -> chọn tab 'Practice' trên thanh Ribbon -> bấm 'Mở bảng thi'.",
        "• Cách 3 (Từ Web LMS): Mở Study Guide / Bài tập lớp -> bấm 'Mở ngay trong MosPractice'.",
        "",
        "2. LÀM BÀI & CHẤM ĐIỂM TRỰC TIẾP (KHÔNG CẦN CTRL+S)",
        "• Đọc yêu cầu từng câu trên thanh bảng thi. Chuyển giữa các câu bằng tab Câu 1..N hoặc phím tắt Alt+← / Alt+→.",
        "• Chế độ Training: có thể bấm 'Kiểm tra câu này' ngay khi vừa thao tác xong (không cần nhấn Ctrl+S), xem 'Gợi ý' và 'Xem cách làm'.",
        "• Chế độ Testing: đồng hồ đếm ngược 50 phút, không hiển thị gợi ý; chấm tổng sau khi bấm 'Nộp project'.",
        "• Chế độ Bài tập (Assignment): xuất gói .zip gồm bài làm + điểm nộp cho giáo viên.",
        "",
        "3. PHÍM TẮT NHANH",
        "• Alt + ← / → : Chuyển câu trước / câu sau.",
        "• Alt + M : Thu gọn / mở rộng bảng thi.",
        "• Ctrl + Alt + Shift + M : Khôi phục màn hình ngay nếu chế độ dính đáy gặp sự cố.",
        "",
        "4. XỬ LÝ SỰ CỐ THƯỜNG GẶP (EXCEL)",
        "• Không chấm được khi đang gõ trong ô: nhấn Enter hoặc Esc để kết thúc nhập ô rồi bấm 'Kiểm tra câu này'.",
        "• Excel đang mở hộp thoại (Format Cells, Page Setup...): đóng hộp thoại đó trước khi chấm.",
        "• Mất tab 'Practice' trong Excel: vào File -> Options -> Add-ins -> Manage: Excel Add-ins -> Go -> tích MosPractice, hoặc chạy lại MosPractice-Setup.exe.",
        "• Máy có cài WPS Office: MosPractice tự động bỏ qua WPS và mở Microsoft Excel chính hãng."
    });

    private static string WordGuideText() => string.Join(Environment.NewLine, new[]
    {
        "1. MỞ MOSPRACTICE CÙNG WORD (MO-110)",
        "• Mở shortcut 'MosPractice' trên Desktop/Start Menu -> chọn môn Word (MO-110) -> chọn đề -> bấm 'Bắt đầu bài thi'.",
        "• Hoặc từ trang Web LMS (Study Guide / Bài tập lớp / Bài đã lưu), bấm 'Mở ngay trong MosPractice'.",
        "• MosPractice tự mở file .docx của project trong Microsoft Word chính hãng (bỏ qua WPS nếu máy có cài) và hiển thị bảng thi gọn ở cạnh dưới.",
        "",
        "2. LÀM BÀI & CHẤM ĐIỂM TRỰC TIẾP (KHÔNG CẦN CTRL+S)",
        "• Thực hiện các thao tác định dạng văn bản, Style (Heading 1/2), bảng biểu, Header/Footer, mục lục, ảnh/hình khối, Track Changes ngay trong Word.",
        "• Bấm 'Kiểm tra câu này' bất cứ lúc nào: MosPractice tự chụp bản sao tạm qua giao diện Word mà không làm đổi tên file hay mất lịch sử Undo/Redo.",
        "• Cần xem lại các tệp dữ liệu đi kèm project (ảnh, văn bản nguồn): bấm tab 'Tổng quan' -> bấm 'Mở thư mục file dự án'.",
        "",
        "3. PHÍM TẮT NHANH",
        "• Alt + ← / → : Chuyển câu trước / câu sau.",
        "• Alt + M : Thu gọn / mở rộng bảng thi.",
        "• Ctrl + Alt + Shift + M : Khôi phục màn hình ngay.",
        "",
        "4. XỬ LÝ SỰ CỐ THƯỜNG GẶP (WORD)",
        "• Word mở ở chế độ Protected View (thanh vàng): bấm 'Enable Editing' rồi bấm 'Kiểm tra câu này'.",
        "• Word đang mở hộp thoại (Font, Paragraph, Page Setup...): đóng hộp thoại trước khi chấm.",
        "• Chấm mục lục (TOC) / trường tự động: nếu vừa sửa Heading, nhớ cập nhật bảng mục lục (Update Field) trong Word trước khi chấm."
    });

    private static string PowerPointGuideText() => string.Join(Environment.NewLine, new[]
    {
        "1. MỞ MOSPRACTICE CÙNG POWERPOINT (MO-310)",
        "• Mở shortcut 'MosPractice' trên Desktop/Start Menu -> chọn môn PowerPoint (MO-310) -> chọn đề -> bấm 'Bắt đầu bài thi'.",
        "• Hoặc từ trang Web LMS, bấm 'Mở ngay trong MosPractice'.",
        "• MosPractice tự mở file .pptx trong Microsoft PowerPoint chính hãng và hiển thị bảng thi ở cạnh dưới.",
        "",
        "2. LÀM BÀI & CHẤM ĐIỂM TRỰC TIẾP (KHÔNG CẦN CTRL+S)",
        "• Thao tác trên slide: bố cục, Slide Master, Section, bảng/biểu đồ, SmartArt, hiệu ứng Transition & Animation, ghi chú thuyết trình (Speaker Notes).",
        "• Bấm 'Kiểm tra câu này' trực tiếp mà không cần nhấn Ctrl+S: hệ thống chụp bản sao tạm bằng PowerPoint SaveCopyAs và chấm ngay qua OOXML.",
        "• Khi bấm trình chiếu (Slide Show F5), bảng thi tự động nhường màn hình toàn bộ cho bài thuyết trình.",
        "",
        "3. PHÍM TẮT NHANH",
        "• Alt + ← / → : Chuyển câu trước / câu sau.",
        "• Alt + M : Thu gọn / mở rộng bảng thi.",
        "• Ctrl + Alt + Shift + M : Khôi phục màn hình ngay.",
        "",
        "4. XỬ LÝ SỰ CỐ THƯỜNG GẶP (POWERPOINT)",
        "• Đang ở chế độ Slide Show (F5): nhấn Esc để quay về chế độ chỉnh sửa trước khi bấm 'Kiểm tra câu này'.",
        "• PowerPoint bị WPS Office chiếm quyền mở file .pptx: MosPractice tự động gọi trực tiếp POWERPNT.EXE của Microsoft Office.",
        "• Nếu đang mở hộp thoại Format Background / Custom Slide Size: đóng hộp thoại rồi bấm chấm lại."
    });
}
