# Hướng dẫn Triển khai (Render + Vercel) & Cài đặt Add-in

## 1. Kiến trúc triển khai
- **Frontend Web LMS (`Web/`)**: deploy lên **Vercel** (hoặc Firebase Hosting). Cấu hình rewrite SPA tại [vercel.json](Web/vercel.json).
- **Backend + WebSocket + Grader (`Tools/LmsServer/`)**: deploy bằng Docker ([Dockerfile](Tools/LmsServer/Dockerfile) + [render.yaml](render.yaml)) lên **Render** (chứa Python FastAPI/WebSocket và `.NET 8 Runtime` + `excelpractice-cli.dll` chạy trên Linux không cần Excel).
- **Database**:
  - Local dev: SQLite (`LMS_DATA/lms.db`).
  - Production: PostgreSQL managed (Render Postgres hoặc Neon) qua biến môi trường `DATABASE_URL`.
- **Object Storage (bền vững khi Render restart)**:
  - Local dev: `STORAGE_BACKEND=local`.
  - Production: `STORAGE_BACKEND=s3` (Cloudflare R2 hoặc AWS S3) qua `S3_BUCKET`, `S3_ENDPOINT_URL`, `S3_ACCESS_KEY_ID`, `S3_SECRET_ACCESS_KEY`.
- **Excel Add-in (`AddIn/`)**: Excel-DNA `.xll` cho **Windows Excel Desktop** (cài 1 lần qua `Install.cmd` hoặc sideload `.xll`).

---

## 2. Triển khai Backend lên Render
1. Đẩy mã nguồn lên GitHub.
2. Trên Render, chọn **New → Blueprint** và trỏ tới file `render.yaml` ở thư mục gốc repo (hoặc tạo **Web Service → Docker** dùng `Tools/LmsServer/Dockerfile`, `Docker Context = .`).
3. Điền các biến môi trường (tham khảo [Tools/LmsServer/.env.example](Tools/LmsServer/.env.example)):
   - `JWT_SECRET`: chuỗi ngẫu nhiên ≥ 32 ký tự.
   - `ADMIN_TOKEN`: token bí mật cho CLI/API quản trị.
   - `BOOTSTRAP_ADMIN_USER`, `BOOTSTRAP_ADMIN_PASS`: tài khoản admin khởi tạo lần đầu.
   - `DATABASE_URL`: chuỗi kết nối PostgreSQL (`postgresql://...`).
   - `STORAGE_BACKEND=s3` + `S3_BUCKET`, `S3_ENDPOINT_URL`, `S3_ACCESS_KEY_ID`, `S3_SECRET_ACCESS_KEY`.
   - `CORS_ORIGINS=https://<your-web>.vercel.app,http://localhost:5173`.
   - `ENABLE_LMS_V2=true`, `ENABLE_LIVE_GAME=true`.
4. Kiểm tra `/healthz` trả `{"ok": true, ...}`.

*Lưu ý gói Free của Render:* service có thể ngủ sau 15 phút không truy cập. Frontend `Web` đã có `wakeServerWithRetry()` tự đánh thức server qua `/healthz`, `LiveWsClient` và `LiveWsBridge` tự reconnect WebSocket với exponential backoff và khôi phục trạng thái phòng từ DB.

---

## 3. Triển khai Web LMS lên Vercel
1. Trên Vercel, Import repo và đặt **Root Directory = `Web`**.
2. Framework Preset: **Vite** (`npm run build`, Output Directory: `dist`).
3. Thêm Environment Variable:
   - `VITE_API_BASE=https://<your-render-service>.onrender.com`
4. Deploy.

---

## 4. Build & Cài đặt Excel Add-in cho học viên (Windows)
> **Lưu ý nền tảng:** Add-in hiện tại dùng **Excel-DNA (`.xll`) + WinForms**, chạy trên **Windows Excel 365/2016+ Desktop** (không chạy trên macOS).

### Cách A: Đóng gói gửi học viên (1 click, trỏ sẵn server production)
Giáo viên chạy trên máy Windows có .NET 8 SDK:
```powershell
powershell -ExecutionPolicy Bypass -File Installer\Build-Release.ps1 -ServerUrl "https://<your-render-service>.onrender.com"
```
Gửi file `Release\ExcelPractice-Student.zip` cho học viên. Học viên chỉ cần:
1. Giải nén file `.zip`.
2. Bấm đúp `Install.cmd` (không cần quyền Admin; tự nạp add-in vào Excel, thêm Trusted Locations, đăng ký `excelpractice://` và ghi sẵn địa chỉ server vào `%LOCALAPPDATA%\ExcelPractice\settings.json`).
3. Mở Excel → chọn tab **Practice** → bấm **Thi đấu (PIN)** (hoặc **Bắt đầu bài thi**).

### Cách B: Sideload thử nghiệm cho dev / kiểm thử
1. Build add-in:
   ```powershell
   dotnet build AddIn\ExcelPractice.AddIn.csproj
   ```
2. Mở file `AddIn\bin\Debug\net8.0-windows\ExcelPractice.AddIn-AddIn64.xll` (hoặc bản packed trong `publish\`) bằng Excel Desktop.
3. Trong cửa sổ **Thi đấu (PIN)**, nhập địa chỉ server (`http://localhost:8000` hoặc URL Render) và mã PIN 6 số.

---

## 5. Chạy Local & Kiểm thử tải (40 người chơi giả lập)
1. Cài dependencies backend & build CLI:
   ```powershell
   dotnet build Tools\GradeCli\ExcelPractice.Cli.csproj -c Release
   pip install -r Tools\LmsServer\requirements.txt
   ```
2. Chạy toàn bộ unit & integration test:
   ```powershell
   $env:EXPRACTICE_CLI = "dotnet D:\Downloads\ExcelPractice\Tools\GradeCli\bin\Release\net8.0\excelpractice-cli.dll"
   pytest Tools\LmsServer\tests -v
   ```
3. Chạy kiểm thử tải đồng thời 40 người chơi (REST + WebSocket thật):
   ```powershell
   python Tools\LmsServer\tests\load_test.py --players 40 --questions 5
   ```
