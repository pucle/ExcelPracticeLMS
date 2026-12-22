# Hướng dẫn Nâng cấp (`ExcelPractice` → `MosPractice`) & Kế hoạch Cắt chuyển Domain

## 1. Dành cho học viên / giáo viên đang cài Add-in `ExcelPractice` cũ

### Cách 1 — Tự cập nhật ngay trong Excel (khuyến nghị)
1. Mở Excel → tab **Practice** → bấm **Cập nhật**.
2. Add-in bản cũ (`v1.2.0`) tự tải gói `MosPractice-Student.zip` mới nhất từ máy chủ LMS.
3. Gói mới có kèm shim tương thích ngược `Install-ExcelPractice.ps1` → tự gọi `Install-MosPractice.ps1 -Quiet`:
   - Tự chép `settings.json`, `lms-server.txt`, `history.json`, `Exams/`, `Inbox/`, `History/` từ `%LOCALAPPDATA%\ExcelPractice` sang `%LOCALAPPDATA%\MosPractice`.
   - Tự chép tệp dữ liệu thực hành từ `Documents\ExcelPracticeFiles` sang `Documents\MosPracticeFiles`.
   - Gỡ đăng ký `ExcelPractice.xll` & `LocationExcelPractice` cũ, đăng ký `MosPractice.xll` & `LocationMosPractice` mới.
   - Đăng ký song song cả `.mospractice` + `.expractice` và `mospractice://` + `excelpractice://`.
4. Excel tự đóng và mở lại với **MosPractice** — giữ nguyên toàn bộ cấu hình và lịch sử.

### Cách 2 — Cài đè thủ công
1. Vào `/tai-add-in` trên Web LMS → tải `MosPractice-Student.zip`.
2. Giải nén và bấm đúp `Install.cmd` (không cần quyền Admin).
3. Muốn gỡ sạch hoàn toàn (cả bản cũ lẫn bản mới): chạy `Uninstall-MosPractice.ps1` (dữ liệu học tập ngoài thư mục `App` vẫn được giữ an toàn).

---

## 2. Kế hoạch cắt chuyển Domain không gián đoạn (Zero-Downtime Cutover)

> [!IMPORTANT]
> **KHÔNG** đổi tên service Render (`excelpractice-lms-api`), tên bucket Backblaze B2, hay tên database/bảng Neon. Chỉ gắn domain mới và giữ domain cũ chuyển hướng `301`.

### Bước A — Chuẩn bị song song (TRƯỚC khi cắt chuyển)
1. **Vercel (Frontend):**
   - Gắn domain mới (ví dụ `mospractice.vercel.app` hoặc custom domain `mospractice.vn`) vào cùng project Vercel hiện tại.
   - **Chưa** xóa domain cũ (`excel-practice-lms.vercel.app`).
2. **Render (Backend `CORS_ORIGINS`):**
   - Cập nhật biến `CORS_ORIGINS` chứa **CẢ HAI** origin, cách nhau bằng dấu phẩy:
     ```text
     https://mospractice.vn,https://excel-practice-lms.vercel.app
     ```
   - Xác nhận biến `MOSPRACTICE_CLI` (hoặc `EXPRACTICE_CLI` cũ — backend đã hỗ trợ fallback).
3. **Google Cloud Console (Google OAuth 2.0):**
   - Trong *Authorized JavaScript origins* và *Authorized redirect URIs*, thêm domain mới **song song** với domain cũ.
   - Kiểm tra đăng nhập Google trên cả 2 domain đều thành công.

### Bước B — Bật chuyển hướng 301 & Theo dõi
1. Trong Vercel Domains, đặt domain mới làm **Primary Domain** và cấu hình domain cũ (`excel-practice-lms.vercel.app`) **Redirect 301 (Permanent)** sang domain mới.
2. Người dùng truy cập URL cũ (ví dụ `/excel`, `/thi-dau?pin=123456`) tự động được chuyển 301 sang đúng slug tương ứng trên domain mới.
3. **Lưu ý về phiên trình duyệt khi đổi domain:**
   - Cùng domain: `migrateLegacyStorage()` tự chép `ep_*` → `mp_*`, người dùng không phải đăng nhập lại.
   - Khác domain: trình duyệt tách `localStorage` theo origin nên người dùng bấm "Đăng nhập với Google" 1 lần trên domain mới; backend JWT vẫn giữ nguyên tương thích cả `iss="mospractice"` và token cũ.

### Bước C — Giai đoạn chuyển tiếp (sau 30–60 ngày)
- Sau khi toàn bộ học viên đã nâng cấp Add-in lên `MosPractice` (`>= 1.3.0`), có thể bỏ bản alias `ExcelPractice-Student-base.zip` trong `.github/workflows/build-addin.yml`.
- Vẫn nên giữ vĩnh viễn hỗ trợ đọc file `.expractice` và redirect 301 từ domain cũ để không làm hỏng tài liệu/đề đã phát hành trước đó.

---

## 3. Bảng URL Slug từng phần trên Web

| Chức năng | Slug tiếng Việt (chính) | Alias hỗ trợ |
| :--- | :--- | :--- |
| Trang chủ 3 môn | `/` | — |
| Môn Excel (MO-210) | `/excel` | — |
| Môn Word (MO-110) | `/word` | — |
| Môn PowerPoint (MO-310) | `/powerpoint` | — |
| Tổng quan giáo viên | `/tong-quan` | `/home` |
| Lớp học | `/lop-hoc` | `/classes` |
| Ngân hàng câu hỏi | `/ngan-hang-cau-hoi` | `/questions` |
| Bộ đề | `/bo-de` | `/exams` |
| Báo cáo | `/bao-cao` | `/reports` |
| Bài của tôi (học sinh) | `/bai-cua-toi` | `/student` |
| Tự ra đề & Luyện tập | `/tu-ra-de` | `/self-study` |
| Thi đấu Live (nhập PIN) | `/thi-dau` | `/live` |
| Tổ chức thi đấu (Host) | `/to-chuc-thi-dau` | `/host`, `/live-host` |
| Tải Add-in Excel | `/tai-add-in` | `/addin` |
| Hồ sơ cá nhân | `/ho-so` | `/profile` |
| Đăng nhập | `/dang-nhap` | `/login` |
| Thiết lập lần đầu (Onboarding) | `/bat-dau` | `/onboarding` |
| Design System | `/design` | `#/design` |
