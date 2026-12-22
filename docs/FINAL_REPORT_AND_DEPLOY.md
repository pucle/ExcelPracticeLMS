# MosPractice — Báo cáo Tổng kết & Hướng dẫn Triển khai (Phases 0–9)

Nền tảng cộng đồng luyện thi MOS 3 môn: **Excel (MO-210)**, **Word (MO-110)**, **PowerPoint (MO-310)** (Microsoft 365 Apps Associate).

---

## 1. Tổng hợp những gì đã hoàn thành (Phases 0–9)

| Phase | Nội dung chính | Tài liệu / Module |
|---|---|---|
| **Phase 0** | Audit toàn repo, ước lượng dung lượng Neon/B2 cho 100 / 1.000 / 10.000 người dùng, kế hoạch 9 phase | `phase0_audit_and_plan.md` |
| **Phase 1** | Phân bổ Neon (pooled + cold-start retry + rollup tables) & Backblaze B2 (private presigned URL, key `{app}/{category}/{YYYY-MM}/...`, nén `.jsonl.gz`, quota alert) | `migrations/007_mos_platform_core`, `db.py`, `storage.py`, `ops_routes.py` |
| **Phase 2** | Google OAuth + phiên backend lưu trong Neon, Onboarding (Giáo viên / Học sinh tự học), đổi vai trò, khóa tài khoản, liên kết MSSV cũ 2 bước | `migrations/008_auth_oauth_onboarding`, `auth_oauth_routes.py`, `OnboardingPage.tsx` |
| **Phase 3 & Brand** | Đổi tên `ExcelPractice` → `MosPractice` (tương thích ngược 100%), Fluent 2 Design System đa môn (`#107C41` / `#185ABD` / `#C43E1C`), Landing 3 môn & demo tương tác, zero-CLS server wake toast, slug riêng cho từng mục | `fluent-subjects.css`, `LandingPage.tsx`, `docs/DESIGN_SYSTEM.md`, `docs/UPGRADE_AND_DOMAIN_CUTOVER.md` |
| **Phase 4** | Ghi nhận đầy đủ session GMetrix (Training/Testing, Saved/Completed Tests, active time loại trừ >5 phút nhàn rỗi, mastery có trọng số `0.7^k` yêu cầu ≥3 câu, cập nhật bảng tổng hợp tức thì) | `migrations/009_gmetrix_sessions`, `attempts_routes.py`, `mos_objectives.py` |
| **Phase 5** | Dashboard Giáo viên đa môn & Redesign 5 bước (KPI sparkline + mốc 700, Histogram + Scatter + Gợi ý củng cố, Bảng học sinh + Drawer Radar, Heatmap 5 bậc màu + Xuất CSV/PDF lưu B2) | `teacher_analytics_routes.py`, `ReportsPage.tsx` |
| **Phase 6** | Trải nghiệm Học sinh / Tự học (vòng tiến độ + đếm ngược ngày thi, thẻ "Luyện đúng chỗ yếu", Radar domain, biểu đồ tiến bộ, Study Guide cây mục tiêu + Quick Review, Ôn lại câu sai) | `student_analytics_routes.py`, `StudentMosDashboard.tsx` |
| **Phase 7** | Ứng dụng Desktop Windows thống nhất (.NET 8 + late-bound Office COM cho Excel/Word/PowerPoint), bộ chấm OOXML đầy đủ 3 môn (21 check Word, 21 check PowerPoint, mở rộng Excel), `mospractice-cli validate --check-zero`, 3 ma trận phủ, JSON Schema, 6 đề mẫu 50 phút (210 câu, 0 điểm trên file gốc) | `Desktop/MosPractice.Desktop/`, `Core/Word/`, `Core/PowerPoint/`, `Core/ExcelExtendedChecks.cs`, `docs/coverage-mo*.md`, `AddIn/Exams/Samples/` |
| **Phase 8** | Cộng đồng: hồ sơ công khai tùy chọn, thư viện đề cộng đồng theo môn (đánh giá sao, thẻ mục tiêu), BXH tuần/toàn thời gian có ẩn danh, Hỏi đáp & Kiểm duyệt báo cáo, Điều khoản/Quyền riêng tư & Xóa vĩnh viễn tài khoản trên cả Neon + B2 | `migrations/010_community_privacy`, `community_routes.py`, `CommunityPage.tsx` |
| **Phase 9** | Authoring Studio (`/soan-de`): quản lý phiên bản & nhân bản (Fork), "Ghi lời giải" so sánh file OOXML trước/sau gợi ý check + `anyOf`, ghép đề ngẫu nhiên từ ngân hàng, biến thể dữ liệu theo Seed chống chép, cửa sổ bài giao mở/đóng, Item Analysis | `migrations/011_authoring_studio`, `Core/SolutionRecorder.cs`, `Core/SeedVariant.cs`, `authoring_routes.py`, `AuthoringStudioPage.tsx` |

---

## 2. Hướng dẫn Chạy Local & Triển khai Production

### A. Chạy Local
1. **Backend FastAPI (`Tools/LmsServer/`):**
   ```powershell
   cd Tools/LmsServer
   uvicorn server:app --reload --port 8000
   ```
2. **Frontend React/Vite (`Web/`):**
   ```powershell
   cd Web
   npm install
   npm run dev
   ```
3. **Ứng dụng Desktop Windows (.NET 8) & CLI:**
   ```powershell
   dotnet build Desktop/MosPractice.Desktop/MosPractice.Desktop.csproj -c Release -p:EnableSourceControlManagerQueries=false
   dotnet run --project Tests/MosGraderTests/MosGraderTests.csproj -c Release -p:EnableSourceControlManagerQueries=false
   ```

### B. Biến môi trường Production (Render + Vercel)
- **Render (Backend):**
  - `DATABASE_URL`: Neon **pooled** connection string (`...?sslmode=require`)
  - `JWT_SECRET`: chuỗi ngẫu nhiên ≥32 ký tự
  - `GOOGLE_CLIENT_ID`, `GOOGLE_CLIENT_SECRET`, `GOOGLE_REDIRECT_URI`
  - `STORAGE_BACKEND=s3`, `S3_ENDPOINT_URL=https://s3.<region>.backblazeb2.com`, `S3_BUCKET`, `S3_ACCESS_KEY_ID`, `S3_SECRET_ACCESS_KEY`, `S3_REGION`
  - `CORS_ORIGINS=https://<your-domain>,https://<old-vercel-domain>`
- **Vercel (Frontend `Web/`):**
  - `VITE_API_BASE=https://<your-render-backend>`

### C. Cấu hình Backblaze B2
1. Tạo bucket **Private** cho đề thi, bản chụp bài làm, báo cáo xuất, archive `.jsonl.gz` và backup Neon.
2. Đặt Lifecycle Rule tự xóa file xuất báo cáo tạm (`*/exports/*`) sau 30 ngày.
3. Khi có domain riêng, gắn Cloudflare phía trước bucket **Public** cho avatar/ảnh tĩnh để hưởng 0 phí egress.

---

## 3. Rủi ro đã biết & Hướng phát triển tiếp theo
- **Desktop App chỉ chạy trên Windows:** Do phụ thuộc Office COM (`Excel.Application`, `Word.Application`, `PowerPoint.Application`), người dùng macOS chưa chạy được chế độ dính cạnh Office thật (có thể dùng luồng tải/nộp file trên web).
- **Render Free Tier cold start:** Đã xử lý UX bằng toast không dịch bố cục + retry tự động; khi lưu lượng lớp học tăng, nâng lên gói Always-On hoặc thêm cron ping `/healthz` mỗi 10 phút.
- **Git Push:** Nhớ chạy `git push origin main` từ terminal của bạn để đẩy toàn bộ các commit Phase 1–9 lên GitHub và kích hoạt auto-deploy trên Vercel/Render.
