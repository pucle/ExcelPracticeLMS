# Nâng cấp UI/UX Web LMS (ExcelPractice)

Chép đè các file trong thư mục `Web/src/` vào dự án (giữ nguyên đường dẫn), rồi:

    cd Web && npm install && npm run build

Không thêm thư viện mới. Không đổi API, backend, add-in hay các trang thi đấu live (arena.css giữ nguyên).

## File mới
- `src/components/ui/ui.tsx`  Icon, Avatar chữ cái đầu, PageHeader, EmptyState, Tabs, Skeleton, Toast
- `src/styles/lms.css`        Toàn bộ giao diện khung LMS (sáng/tối), nạp sau arena.css
- `src/pages/HomePage.tsx`    Trang chủ giáo viên: lối tắt, tổng quan, bài nộp gần đây

## File sửa
- `src/App.tsx`               Thanh điều hướng trên cùng thay cho sidebar, menu người dùng (giao diện, cỡ chữ, âm thanh, đăng xuất), banner khi máy chủ Render đang khởi động
- `src/pages/ClassesPage.tsx` Danh sách lớp + chi tiết lớp, tìm kiếm, kéo thả CSV, xem trước trước khi nhập, toast
- `src/pages/LoginPage.tsx`   Bố cục hai cột, hiện/ẩn mật khẩu, lối vào PIN
- `src/main.tsx`              Nạp lms.css
- `src/styles/tokens.css`     Sửa lỗi font: weight 600/800 thiếu bộ ký tự Latin nên chữ bị rơi về font hệ thống

- `src/pages/StudentPortalPage.tsx`  Cổng học viên: thẻ chỉ số, bài được giao có thanh tiến độ số lần làm, lịch sử bài thi có thanh điểm
- `src/pages/ReportsPage.tsx`  Báo cáo: tab Bài thi / Trận live, bộ lọc gọn, chi tiết mở ở ngăn bên thay cho thẻ dưới bảng
- `src/pages/ExamSetsPage.tsx`  Bộ đề: danh sách làm chính (tìm kiếm, lọc chế độ, nhãn Quiz / Thực hành / Trộn), tạo và sửa mở ở ngăn bên, thông báo dạng toast
- `src/pages/LiveHostPage.tsx`  Sửa lỗi tạo phòng: bộ đề được chọn ngầm có thể là bộ thực hành trong khi ô chọn hiển thị bộ quiz, nên bấm "Tạo phòng" bị báo lỗi. Nút "Mở phòng" từ trang Bộ đề nay tự chọn đúng loại phòng
- `src/pages/LivePlayPage.tsx`  Phòng Excel Practice hiện nút sao chép "Máy chủ add-in" (địa chỉ API để học viên dán vào add-in). Trên điện thoại, khi người chơi đã vào phòng thì ẩn thanh đầu trang để dành toàn màn hình cho trận đấu
- `src/components/quiz/LeaderboardAnimated.tsx`  Thêm chế độ `projector`: bảng xếp hạng của host rộng, chữ lớn, thanh nền theo tỉ lệ điểm của người đứng đầu
- `src/pages/QuestionsPage.tsx`  Câu hỏi: danh sách làm chính (tìm, lọc loại và chủ đề, nhãn tiếng Việt), thêm/sửa và nhập CSV/JSON mở ở ngăn bên
- `src/pages/AssignmentsPanel.tsx` (mới) + tab "Bài giao cho lớp" trong trang Bộ đề: gán bài đã đưa lên từ add-in cho một lớp, chọn cách tính điểm, chế độ, số phút
- `src/pages/LoginPage.tsx`  Học viên đăng nhập chỉ bằng MSSV, bỏ ô Mã lớp (cần bản server mới, xem thư mục lms-assignment-fix)
- `src/pages/StudentPortalPage.tsx`  Không gửi mã lớp nữa
- `src/components/quiz/ExcelLink.tsx` (mới) + `src/pages/LivePlayPage.tsx`  Làm Excel Practice Live ngay trên web, không cần add-in (xem thư mục web-excel-khong-addin)

Trang Hồ sơ vẫn chỉ nhận giao diện mới qua các class dùng chung (.card, .btn, table, .pill...).
