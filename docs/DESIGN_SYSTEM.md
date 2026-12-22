# Design System — MOS Practice Platform (Fluent 2 Inspired)

## 1. Kiến trúc Token 2 tầng
- **File:** `Web/src/styles/tokens.css` + `Web/src/styles/lms.css` + `Web/src/styles/fluent-subjects.css`.
- **Lưới khoảng cách:** Chuẩn 4px (`4, 8, 12, 16, 24, 32px`).
- **Font chữ:** `'Segoe UI Variable', 'Segoe UI', 'Be Vietnam Pro', system-ui, sans-serif` (tối ưu tiếng Việt trên cả Windows, macOS và mobile) + `'JetBrains Mono'` cho công thức/mã PIN/đồng hồ.

## 2. Bảng màu theo môn (`data-subject`) — Đạt chuẩn tương phản WCAG AA
| Chủ đề (`data-subject`) | Light Primary (`on-primary: #FFF`) | Dark Primary (`on-primary: dark`) | Ngôn ngữ trực quan |
|---|---|---|---|
| `neutral` (Landing / Tổng quan) | `#0F6CBD` | `#4BA0E8` | Sạch, nhẹ kiểu Fluent 2, thẻ launcher 3 môn |
| `excel` (MO-210) | `#107C41` | `#34C77B` | Lưới ô tính, thanh công thức `fx`, số dạng bảng `tabular-nums` |
| `word` (MO-110) | `#185ABD` | `#6CA6FF` | Khung trang giấy, thước kẻ trên cùng, kiểu đoạn văn & lề |
| `powerpoint` (MO-310) | `#C43E1C` | `#F27A59` | Thẻ slide tỷ lệ `16:9`, cột thumbnail dọc, thanh chuyển cảnh |

## 3. Chuyển môn & Đa ngôn ngữ
- Component `SubjectSwitcher` (Office App Launcher) nằm trên AppBar, đổi `data-subject` + đồng bộ URL (`/`, `/excel`, `/word`, `/powerpoint`).
- Hỗ trợ chuyển `VI / EN` (`ep_lang` trong `localStorage`), mặc định tiếng Việt.
