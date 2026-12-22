# MosPractice — Hệ thống thiết kế (Fluent 2 Multi-Subject Design System)

## 1. Nhận diện thương hiệu & Logo
- **Tên sản phẩm:** `MosPractice` — **Slogan:** `Nền tảng luyện thi MOS`.
- **Biểu tượng (Logo Mark):** Khối vuông bo góc `rx="14"` nền trung tính `#0F6CBD`, gồm 3 ô đại diện 3 môn MOS (`#185ABD` Word, `#107C41` Excel, `#C43E1C` PowerPoint) và 1 ô trắng có dấu kiểm hoàn thành (chấm điểm tức thì). Không sao chép logo bản quyền Microsoft.
- **Tệp tài sản nhẹ (SVG):**
  - [Web/public/favicon.svg](file:///d:/Downloads/ExcelPractice/Web/public/favicon.svg)
  - [Web/public/og-image.svg](file:///d:/Downloads/ExcelPractice/Web/public/og-image.svg)

## 2. Token màu theo môn (Light & Dark — WCAG AA)
Điều khiển qua thuộc tính `data-subject` và `data-theme` trên thẻ `<html>` ([fluent-subjects.css](file:///d:/Downloads/ExcelPractice/Web/src/styles/fluent-subjects.css)):

| Môn | `data-subject` | Light Accent | Light Soft | Dark Accent | Họa tiết nền Hero |
| :--- | :--- | :--- | :--- | :--- | :--- |
| Tổng quan MOS | `neutral` | `#0F6CBD` | `#EBF3FC` | `#479EF5` | Mesh gradient 3 màu dịu |
| Excel (MO-210) | `excel` | `#107C41` | `#E6F4EC` | `#33B66F` | Lưới ô tính `40×28px` cực nhẹ |
| Word (MO-110) | `word` | `#185ABD` | `#EBF2FC` | `#5B9BF8` | Dòng kẻ trang giấy `32px` cực nhẹ |
| PowerPoint (MO-310) | `powerpoint` | `#C43E1C` | `#FDECE8` | `#F2795A` | Lưới chấm slide `24×24px` cực nhẹ |

## 3. Thang chữ, Bóng đổ & Nhịp điệu
- **Font:** `'Segoe UI Variable Display', 'Segoe UI Variable Text', 'Segoe UI', 'Be Vietnam Pro', system-ui, sans-serif` (hiển thị dấu tiếng Việt sắc nét trên Windows/macOS/Linux).
- **Thang tiêu đề:** Hero H1 `clamp(2rem, 3.6vw, 3rem)` (`line-height: 1.12`, `letter-spacing: -0.025em`); Section H2 `clamp(1.45rem, 2.4vw, 1.95rem)`; Lead `1.05rem`, `max-width: 54ch`.
- **Elevation (Fluent 2):** 4 tầng `--shadow-2`, `--shadow-4`, `--shadow-8`, `--shadow-16` (có bản riêng cho Dark mode).
- **Nhịp điệu trang:** Các dải toàn chiều ngang `.mp-band` xen kẽ nền trắng (`--surface-card`) và nền phụ nhẹ (`--surface-alt`), khoảng cách chuẩn lưới `4px` (`56px` desktop, `36px` mobile).
- **Chuyển động:** Hiện dần nhẹ `mpFadeUp` (`220–240ms`), hiệu ứng slide `Fade / Push / Wipe` (`320ms`), vòng điểm SVG Excel (`320ms`), và tự tắt hoàn toàn khi `@media (prefers-reduced-motion: reduce)`.

## 4. Phân cấp Header & Zero-CLS Server Wake Toast
- **Header:**
  - Trái: Logo `MosPractice` + Office App Launcher (`SubjectSwitcher`).
  - Phải: Chấm trạng thái kết nối nhỏ gọn → Nút Sáng/Tối → Nút `VI/EN` → Nút phụ (`Nhập PIN`, `Tải add-in`) → **Nút chính nổi bật duy nhất (`Đăng nhập`)**.
  - Mobile (`≤ 820px`): Thu gọn các hành động phụ vào ngăn trượt `.mobile-drawer`, giữ thanh header 1 dòng gọn gàng trên `390px`.
- **Trạng thái máy chủ đang thức dậy (Zero CLS):**
  - **Đã bỏ** thanh banner vàng toàn chiều ngang trên cùng.
  - Thay bằng `.server-toast` nổi ở góc dưới bên phải (`position: fixed`), chỉ xuất hiện sau `3.2s` nếu máy chủ chưa phản hồi, có thanh tiến trình + nút ẩn/thử lại, **không gây dịch chuyển bố cục (`CLS = 0`)**.
- **Khuyến nghị giảm Cold Start (Render Free):**
  1. Thiết lập cron ping miễn phí (ví dụ UptimeRobot / Cron-job.org) gọi `GET /healthz` mỗi 10 phút trong khung giờ dạy học (7h–22h) để giữ Render ấm.
  2. Tách toàn bộ Landing Page, Demo tương tác và tài sản SVG tĩnh trên Vercel Edge CDN — người dùng xem và tương tác ngay lập tức (`0ms` chờ backend).

---

## 5. Quy tắc hệ màu có kỷ luật cho Dashboard & Báo cáo (WCAG AA & Thân thiện mù màu)

### 5.1 Tách biệt 4 lớp màu — không trộn lẫn ngữ nghĩa
1. **Màu Thương hiệu điều hướng (`--brand-nav: #0F6CBD` / Dark `#479EF5`):** Chỉ dùng cho chrome điều hướng & nút hành động chính khi ở chế độ tổng hợp 3 môn. **Không** dùng làm màu dữ liệu.
2. **Màu theo Môn (dùng xuyên suốt cho dữ liệu, chip mục tiêu, biểu đồ, viền thẻ):**
   - **Excel (MO-210):** `--sub-excel: #107C41` (Dark `#34C478`), soft `--sub-excel-soft`, ink `--sub-excel-ink`.
   - **Word (MO-110):** `--sub-word: #185ABD` (Dark `#5B9BF8`), soft `--sub-word-soft`, ink `--sub-word-ink`.
   - **PowerPoint (MO-310):** `--sub-ppt: #C43E1C` (Dark `#F2795A`), soft `--sub-ppt-soft`, ink `--sub-ppt-ink`.
3. **Màu Trạng thái (luôn kèm biểu tượng hoặc chữ, không chỉ dựa vào màu):**
   - **Đạt / Ổn định:** `--st-ok: #15803D` / nền `--st-ok-bg: #DCFCE7` (Dark `#4ADE80`).
   - **Cần chú ý:** `--st-warn: #B45309` / nền `--st-warn-bg: #FEF3C7` (Dark `#FBBF24`).
   - **Nguy cơ / Tụt điểm:** `--st-bad: #B91C1C` / nền `--st-bad-bg: #FEE2E2` (Dark `#F87171`).
   - **Chưa có dữ liệu:** `--st-empty: #64748B` + họa tiết gạch chéo nhẹ `--st-empty-hatch` (tách biệt hẳn khỏi màu trạng thái).
4. **Thang màu Heatmap liên tục (Mastery 0–100%, hiển thị số % trực tiếp trong ô):**
   - Chưa có dữ liệu: `--st-empty-hatch`
   - `< 40%`: `--hm-1-bg` (`#FEE2E2` / ink `#991B1B`)
   - `40–59%`: `--hm-2-bg` (`#FFEDD5` / ink `#9A3412`)
   - `60–74%`: `--hm-3-bg` (`#FEF3C7` / ink `#92400E`)
   - `75–89%`: `--hm-4-bg` (`#DCFCE7` / ink `#166534`)
   - `90–100%`: `--hm-5-bg` (`#15803D` / ink `#FFFFFF`)

### 5.2 Ba tầng bề mặt (Surface Depth)
- `--bg-canvas`: `#F3F6FA` (Dark `#0B111C`)
- `--bg-surface`: `#FFFFFF` (Dark `#121A28`)
- `--bg-elevated`: `#F8FAFD` (Dark `#182235`)
