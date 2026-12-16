# Cập nhật: tải add-in ngay trên LMS, chẩn đoán kết nối

Dùng gói **ExcelPractice-ma-nguon-day-du.zip**: giải nén ra thư mục mới rồi build, đừng chép đè từng file.

## 1. Học viên tải add-in ngay trên LMS
- Trang mới **Tải add-in Excel** (menu người dùng, chân trang, nút "Tải add-in" cho người chưa đăng nhập, và lời nhắc ở trang học viên).
- Máy chủ giữ một **gói gốc**; mỗi lần tải, nó tự gắn địa chỉ máy chủ của chính nó vào gói. Không build lại, không gửi file riêng, không terminal.
- Giáo viên đưa gói gốc lên bằng một trong hai cách: tải lên thủ công trên trang đó, hoặc để GitHub Actions (`.github/workflows/build-addin.yml`) tự build và LMS tự lấy (đặt `ADDIN_GITHUB_REPO` trên Render).
- Trang hiện mã SHA-256 của đúng file sẽ tải, liệt kê những gì gói cài đặt làm, và nói rõ cảnh báo của Windows.
- Hướng dẫn chi tiết: mục 8 trong `HUONG-DAN-DEPLOY.md`.

### Nói thẳng về "tránh nghi ngờ"
Gói chưa được ký số, nên Windows SmartScreen vẫn có thể hiện "Windows protected your PC" và Excel có thể hỏi bật add-in. Chỉ ký số bằng chứng chỉ mã hoá mới làm hết cảnh báo này.
Cách làm hiện tại giảm nghi ngờ bằng minh bạch: tải từ chính trang LMS, nêu rõ mọi thay đổi trên máy, hiện mã SHA-256, tập lệnh cài đặt là văn bản đọc được.

### Rà soát bảo mật khi viết trang này
Gói cài đặt cũ có hai điểm người dùng cẩn thận cần biết, đã ghi trên trang tải:
- Nó thêm thư mục add-in vào Trusted Locations của Excel và bỏ dấu "tải từ Internet" của file trong thư mục đó.
- Nó đăng ký liên kết `excelpractice://`; trước đây liên kết này tải file từ địa chỉ BẤT KỲ. Đã sửa: bộ mở liên kết chỉ tải từ máy chủ LMS ghi trong `lms-server.txt` (đã thử 7 trường hợp, gồm tên miền giả mạo và cổng khác).

## 2. Lỗi CORS / "blocked"
Nút **Chẩn đoán kết nối** (trên banner cảnh báo, ở chân trang, hoặc mở `?diag=1`) tự thử từng bước và nói đúng nguyên nhân:
- Cấu hình sai địa chỉ (localhost, http trên trang https, trùng địa chỉ chính trang web).
- Yêu cầu bị chặn TRƯỚC khi tới máy chủ (Brave Shields, tiện ích chặn quảng cáo, mạng/VPN, mixed content): lỗi này không sửa được bằng `CORS_ORIGINS`.
- CORS thật sự sai: máy chủ đến được, và nó in đúng giá trị `origin` cần đưa vào `CORS_ORIGINS`.

Đã thử cả ba tình huống trong trình duyệt thật. Bấm "Sao chép kết quả" rồi gửi lại nếu cần hỗ trợ.

Ảnh bạn gửi trước đó còn hiện dòng "20–40 giây" của bản cũ, nghĩa là Vercel chưa chạy bản mới: lần deploy gần đây báo `tsc: Permission denied` vì `node_modules` nằm trong git.
Làm theo dòng "Vercel báo tsc: Permission denied" trong `HUONG-DAN-DEPLOY.md`, rồi kiểm tra trạng thái Ready ở tab Deployments.

## Đã kiểm tra
- Server: 17 test qua (gồm phát gói cài, gắn địa chỉ, đồng bộ GitHub bằng GitHub giả lập, chấm bài thật).
- Web: `tsc` và build sạch; trang tải add-in, nút tải thật và chẩn đoán đã chạy trong trình duyệt.
- PowerShell 7: `Build-Release.ps1` (cả `-Base`), `BuildHelpers.ps1`, `launcher.ps1` phân tích cú pháp 0 lỗi; hàm kiểm tra địa chỉ và bộ lọc liên kết đã thử.

## Chưa kiểm tra
- Build add-in thật trên Windows (ExcelDna) và workflow GitHub Actions (YAML đã kiểm tra cú pháp, chưa chạy).
- Chạy trên Windows PowerShell 5.1 và Excel thật.
- Máy chủ Render + Neon thật.
