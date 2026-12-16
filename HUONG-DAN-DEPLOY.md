# Hướng dẫn deploy ExcelPractice LMS (Render + Vercel) và phát add-in

Tài liệu này dựa trên mã nguồn trong dự án: `render.yaml`, `Tools/LmsServer/Dockerfile`, `Tools/LmsServer/.env.example`, `Web/vercel.json`, `Installer/`.

## 0. Tổng quan: có 3 địa chỉ, đừng nhầm

```
 Học viên / Giáo viên (trình duyệt)          Học viên (Excel + add-in, tuỳ chọn)
        │                                              │
        ▼                                              ▼
 Vercel  https://ten-app.vercel.app            Render  https://ten-dich-vu.onrender.com
 (Web: giao diện, KHÔNG có /api)  ── gọi API ──▶ (API + WebSocket + bộ chấm .NET)
                                                     │            │
                                              Postgres (Neon)   Lưu file (Cloudflare R2)
```

| Địa chỉ | Dùng để | Ghi vào đâu |
|---|---|---|
| **Địa chỉ web** (Vercel) | Người dùng mở trong trình duyệt | Gửi cho học viên, và vào `CORS_ORIGINS` của Render |
| **Địa chỉ API** (Render) | Web và add-in gọi dữ liệu | `VITE_API_BASE` của Vercel, `-ServerUrl` khi build add-in |
| Địa chỉ DB, bucket | Chỉ máy chủ dùng | Biến môi trường của Render |

Lỗi hay gặp nhất: dán **địa chỉ web (Vercel)** vào chỗ cần **địa chỉ API (Render)**. Vercel không có `/api` nên mọi lệnh trả 404.
Kiểm tra nhanh: mở `<địa chỉ API>/healthz` trên trình duyệt, phải thấy `{"ok":true,...}`.

## 1. Chuẩn bị

- Tài khoản: GitHub, Render, Vercel, Neon (Postgres), Cloudflare (R2 để lưu file).
- Máy giáo viên có: Git, Node.js 18+ (chạy web local), Python 3.11+ (chạy server local), .NET 8 SDK (chỉ cần để build add-in và chạy bộ chấm khi chạy local; deploy Render đã build sẵn trong Docker).
- Quy ước: thay `TEN-DICH-VU`, `TEN-APP` bằng tên bạn đặt.

## 2. Đưa mã lên GitHub

```bash
cd ExcelPractice
git init && git add . && git commit -m "ExcelPractice LMS"
git branch -M main
git remote add origin https://github.com/<ban>/<repo>.git
git push -u origin main
```

Repo đã có `.gitignore` để KHÔNG đưa `node_modules`, `dist`, `bin`, `obj`, `Release`, `.env` lên GitHub. Nếu trước đây đã lỡ commit `node_modules`, gỡ ra:

```bash
git rm -r --cached Web/node_modules Web/dist
git add .gitignore Web/package.json Web/vercel.json
git commit -m "Bo node_modules khoi git" && git push
```

Không commit file `.env` thật. Thư mục gốc repo phải chứa cả `Core/`, `Tools/`, `Web/`, `Installer/` (Dockerfile build bộ chấm từ `Core` và `Tools/GradeCli`).

## 3. Cơ sở dữ liệu (Neon, miễn phí)

1. Vào neon.tech, tạo project và database.
2. Copy **connection string** dạng `postgresql://user:pass@ep-xxx.neon.tech/dbname?sslmode=require`. Giữ nguyên phần `?sslmode=require`.
3. Dùng chuỗi này làm `DATABASE_URL`. Bảng được tạo tự động khi server khởi động (migration).

Nếu để trống `DATABASE_URL`, server dùng SQLite trong ổ đĩa của container. Ổ đĩa trên Render **không bền** (mất khi khởi động lại), nên production bắt buộc dùng Postgres.

Dùng Postgres của Render (`render.yaml` đã khai báo `excelpractice-db`) cũng được. Gói miễn phí của Render Postgres có giới hạn thời gian sử dụng, hãy xem chính sách hiện hành của Render trước khi dùng cho lớp thật.

## 4. Lưu file (Cloudflare R2)

Workbook đề, bài nộp, bản xuất báo cáo được lưu ở đây (ổ đĩa Render không giữ được).

1. Cloudflare Dashboard → R2 → **Create bucket** (ví dụ `excelpractice`).
2. R2 → **Manage R2 API Tokens** → tạo token quyền **Object Read & Write** cho bucket đó. Lưu lại **Access Key ID** và **Secret Access Key** (chỉ hiện một lần).
3. Endpoint có dạng `https://<ACCOUNT_ID>.r2.cloudflarestorage.com` (xem ở trang bucket).

Dùng AWS S3 thì đặt `S3_ENDPOINT_URL` trống hoặc theo vùng, `S3_REGION` là vùng thật (ví dụ `ap-southeast-1`).

## 5. Backend lên Render

### Cách 1: Blueprint (dùng `render.yaml`)

1. Render → **New → Blueprint** → chọn repo GitHub. Render đọc `render.yaml`, tạo web service `excelpractice-lms-api` (Docker) và database.
2. Render hỏi các biến để trống (`sync: false`). Điền theo bảng ở mục 5.3.

### Cách 2: tạo tay

Render → **New → Web Service** → chọn repo →
- Runtime: **Docker**
- Dockerfile Path: `./Tools/LmsServer/Dockerfile`
- Docker Build Context Directory: `.` (thư mục gốc repo)
- Health Check Path: `/healthz`
- Instance type: Free (thử) hoặc Starter (dùng thật)

Sau đó **Environment** → thêm biến theo bảng dưới. Không cần đặt `PORT`, `EXPRACTICE_CLI`, `LMS_DATA` (Dockerfile đã đặt sẵn; đừng ghi đè `EXPRACTICE_CLI`, đó là đường dẫn tới bộ chấm trong container).

### 5.3 Biến môi trường của Render

| Biến | Bắt buộc | Giá trị / cách tạo | Ghi chú |
|---|---|---|---|
| `JWT_SECRET` | Có | Chuỗi ngẫu nhiên dài ≥ 32 ký tự. Tạo: `python -c "import secrets;print(secrets.token_urlsafe(48))"` | Ký phiên đăng nhập. Đổi giá trị thì mọi người bị đăng xuất. |
| `ADMIN_TOKEN` | Có | Chuỗi ngẫu nhiên khác | Token quản trị cho công cụ dòng lệnh, upload gói bài từ add-in giáo viên. Giữ bí mật. |
| `BOOTSTRAP_ADMIN_USER` | Có (lần đầu) | `admin` | Tài khoản admin tạo lúc khởi động nếu chưa có. |
| `BOOTSTRAP_ADMIN_PASS` | Có (lần đầu) | Mật khẩu mạnh | Chỉ dùng lúc tạo tài khoản. Đổi biến này sau đó **không** đổi mật khẩu đã tạo, hãy đổi trong trang Hồ sơ cá nhân. |
| `DATABASE_URL` | Có | Chuỗi Postgres (mục 3) | Trống = SQLite, mất dữ liệu khi khởi động lại. |
| `STORAGE_BACKEND` | Có | `s3` | `local` chỉ dùng khi chạy thử. |
| `S3_BUCKET` | Có (nếu s3) | `excelpractice` | |
| `S3_ENDPOINT_URL` | Có (nếu R2) | `https://<ACCOUNT_ID>.r2.cloudflarestorage.com` | |
| `S3_ACCESS_KEY_ID` | Có (nếu s3) | Từ token R2 | |
| `S3_SECRET_ACCESS_KEY` | Có (nếu s3) | Từ token R2 | |
| `S3_REGION` | Không | `auto` (R2) | |
| `CORS_ORIGINS` | Có | `https://TEN-APP.vercel.app` | Địa chỉ **web**, cách nhau bằng dấu phẩy, **không** có `/` ở cuối. Thêm tên miền riêng nếu có. Add-in không bị CORS chặn nhưng trình duyệt thì có. |
| `STUDENT_TOKENS` | Không | Để trống | Trống = ai cũng lấy được danh sách bài. Nếu đặt: add-in tự đăng nhập bằng MSSV để lấy phiên, token tĩnh vẫn dùng được. |
| `ENABLE_LMS_V2` | Không | `true` (mặc định) | Bật LMS (lớp, ngân hàng câu hỏi, báo cáo). |
| `ENABLE_LIVE_GAME` | Không | `true` (mặc định) | Bật thi đấu live (Live Quiz, Excel Practice Live). |

Sau khi lưu biến, Render tự build và deploy (lần đầu mất vài phút vì build .NET trong Docker).

### 5.4 Kiểm tra backend

```bash
curl https://TEN-DICH-VU.onrender.com/healthz
# {"ok":true,"serverNow":"..."}

curl -X POST https://TEN-DICH-VU.onrender.com/api/lms/auth/login \
  -H "content-type: application/json" \
  -d '{"username":"admin","password":"<BOOTSTRAP_ADMIN_PASS>"}'
# trả về {"token":"...","user":{...}}
```

Nếu `/healthz` không lên: vào Render → **Logs** xem lỗi (thường là sai `DATABASE_URL` hoặc thiếu biến S3).

## 6. Web lên Vercel

1. Vercel → **Add New → Project** → chọn repo.
2. **Root Directory**: `Web`. Framework: Vite (tự nhận). Build: `npm run build`, Output: `dist`.
3. **Environment Variables** (áp dụng cho Production):

| Biến | Giá trị |
|---|---|
| `VITE_API_BASE` | `https://TEN-DICH-VU.onrender.com` (địa chỉ **API**, không có `/` ở cuối, không có `/api`) |

4. **Deploy**. `Web/vercel.json` đã có luật chuyển mọi đường dẫn về `index.html` (để tải lại trang không bị 404).

Lưu ý quan trọng: `VITE_API_BASE` được **nhúng lúc build**. Đổi biến này xong phải **Redeploy** (Deployments → Redeploy) thì mới có tác dụng.

5. Quay lại Render, đặt `CORS_ORIGINS` đúng địa chỉ Vercel vừa có (kể cả khi dùng tên miền riêng), rồi để Render deploy lại.

## 7. Thiết lập lần đầu (5 phút)

1. Mở địa chỉ web, **Đăng nhập** bằng `admin` và `BOOTSTRAP_ADMIN_PASS`.
2. Menu người dùng (góc phải) → **Hồ sơ cá nhân** → đổi mật khẩu.
3. **Lớp học** → Tạo lớp → Nhập CSV (họ tên, MSSV, email).
4. **Câu hỏi / Bộ đề**: tạo hoặc nhập; hoặc dùng bộ mẫu đã có.
5. **Tổ chức thi đấu** → tạo thử một phòng Live Quiz, mở trang web bằng điện thoại, nhập PIN để thử.

Học viên dùng web: đăng nhập bằng **MSSV** (không cần mã lớp) ở tab Học viên, hoặc chỉ nhập PIN để vào trận.

## 8. Phát add-in cho học viên (Windows)

### 8.0 Cách khuyến nghị: học viên tự tải ngay trên LMS

Học viên vào LMS, bấm **Tải add-in Excel** (menu người dùng, chân trang, hoặc nút ở trang chủ học viên), tải về, giải nén, bấm đúp `Install.cmd`.
Không build lại, không gửi file riêng, không dùng terminal. Mỗi lần tải, máy chủ **tự gắn địa chỉ máy chủ của chính nó** vào gói, nên không bao giờ lệch địa chỉ.

Máy chủ cần một **gói gốc** (`ExcelPractice-Student-base.zip`, không chứa địa chỉ máy chủ). Có hai cách đưa nó lên:

**Cách A: tải lên thủ công, một lần** (đơn giản nhất)
1. Trên máy Windows có .NET 8 SDK: `powershell -ExecutionPolicy Bypass -File Installer\Build-Release.ps1 -Base`
2. Đăng nhập LMS bằng tài khoản giáo viên, vào **Tải add-in Excel**, bấm **Tải gói gốc lên**, chọn `Release\ExcelPractice-Student-base.zip`.
3. Xong. Học viên bấm tải là có gói đúng địa chỉ. Khi có bản add-in mới, build và tải lên lại.

Gói gốc được lưu trong storage của máy chủ (R2/S3 theo mục 4), nên không mất khi Render khởi động lại. Nếu để `STORAGE_BACKEND=local` thì sẽ mất, hãy tải lên lại.

**Cách B: GitHub tự build, máy chủ tự lấy** (không phải làm gì sau khi cài đặt)
1. File `.github/workflows/build-addin.yml` đã có sẵn: mỗi lần bạn đẩy mã add-in lên `main`, GitHub build gói gốc trên máy Windows và đăng lên Release `addin-latest`.
2. Trên Render thêm biến môi trường (xem bảng): `ADDIN_GITHUB_REPO=pucle/ExcelPracticeLMS`. Repo riêng tư thì thêm `GITHUB_TOKEN` (token chỉ cần quyền đọc nội dung/Releases của repo).
3. Máy chủ tự kiểm tra bản mới tối đa 10 phút một lần, hoặc giáo viên bấm **Đồng bộ bản mới từ GitHub** trên trang Tải add-in.

| Biến (Render) | Bắt buộc | Ý nghĩa |
|---|---|---|
| `PUBLIC_API_URL` | Không | Địa chỉ công khai của máy chủ gắn vào gói, ví dụ `https://excelpractice-lms-api.onrender.com`. Để trống thì lấy từ chính yêu cầu tải (Render gửi sẵn). Đặt khi dùng tên miền riêng hoặc proxy. |
| `ADDIN_GITHUB_REPO` | Không | `chu-so-huu/ten-repo`, bật cách B |
| `ADDIN_RELEASE_TAG` | Không | Mặc định `addin-latest` |
| `GITHUB_TOKEN` | Không | Chỉ khi repo riêng tư |

### 8.0.1 Về cảnh báo của Windows (nói thẳng)

Gói chưa được **ký số** bằng chứng chỉ mã hoá (code signing). Vì vậy Windows SmartScreen có thể hiện "Windows protected your PC" khi mở `Install.cmd`, và Excel có thể hỏi bật add-in lần đầu.
Điều này không phải lỗi của gói và chỉ mất hẳn khi ký số. Trang tải đã nói rõ điều này, liệt kê đúng những gì gói cài đặt làm, và hiện mã SHA-256 để đối chiếu, để học viên không bị hoang mang.
Để hết cảnh báo cần mua chứng chỉ ký mã hoặc dùng dịch vụ ký số (điều kiện và giá thay đổi, hãy kiểm tra trước khi quyết định), rồi ký file `.xll` và các tập lệnh trong bước build.
Học viên không muốn cài vẫn làm được bài thực hành ngay trên web bằng Chrome/Edge (mục "Không muốn cài gì?" trên trang tải).

### 8.1 Build gói riêng cho một máy chủ (cách cũ, vẫn dùng được)


Add-in là tuỳ chọn. Excel Practice Live cũng làm được ngay trên web bằng Chrome/Edge (trang đọc file Excel học viên chọn).



```powershell
powershell -ExecutionPolicy Bypass -File Installer\Build-Release.ps1 -ServerUrl https://TEN-DICH-VU.onrender.com
```

Script sẽ: chuẩn hoá địa chỉ, **từ chối localhost**, gọi `/healthz` để chắc đó là máy chủ API (không phải trang web), build add-in, nhúng địa chỉ vào gói. Kết quả: `Release\ExcelPractice-Student.zip`. Dùng `-SkipCheck` nếu build khi chưa có mạng.

Máy giáo viên cần .NET 8 SDK. Học viên cần .NET 8 Desktop Runtime nếu add-in nhắm `net8.0-windows`.

### 8.2 Học viên cài

Giải nén `ExcelPractice-Student.zip` → bấm đúp `Install.cmd`. Không cần quyền admin, không cần gõ lệnh. Script cũng kiểm tra địa chỉ và báo "Da ket noi may chu". Mở Excel: thấy tab **Practice**.

Cài lại bất cứ lúc nào để cập nhật. Add-in tự bỏ qua địa chỉ cũ/sai còn lưu trên máy và dùng địa chỉ đúng của gói.

### 8.3 Cách add-in chọn địa chỉ máy chủ

Add-in thử lần lượt và dùng địa chỉ **đầu tiên trả `/healthz` đúng**:
1. Địa chỉ đang nhập ở ô "Máy chủ" (mục Nâng cao)
2. Địa chỉ đã lưu (`%LOCALAPPDATA%\ExcelPractice\settings.json`, trường `LmsUrl`)
3. Biến môi trường `EXCELPRACTICE_SERVER_URL`
4. File `lms-server.txt` cạnh file `.xll` (`%LOCALAPPDATA%\ExcelPractice\App\lms-server.txt`)
5. Mặc định biên dịch sẵn `http://localhost:8000` (chỉ để dev)

Sửa địa chỉ tay trên một máy: tạo/sửa file `lms-server.txt` ở mục 4 với một dòng là địa chỉ API.

## 9. Chạy local (phát triển)

```bash
# Backend
cd Tools/LmsServer
python -m venv .venv && source .venv/bin/activate     # Windows: .venv\Scripts\activate
pip install -r requirements.txt
cp .env.example .env        # rồi sửa JWT_SECRET, ADMIN_TOKEN, BOOTSTRAP_ADMIN_PASS
# Bộ chấm (cần .NET 8 SDK):
dotnet build ../GradeCli/ExcelPractice.Cli.csproj -c Release
export EXPRACTICE_CLI="dotnet $(pwd)/../GradeCli/bin/Release/net8.0/excelpractice-cli.dll"   # Windows: set EXPRACTICE_CLI=...
export $(grep -v '^#' .env | xargs)    # nạp .env (hoặc đặt từng biến)
uvicorn server:app --port 8000

# Web (cửa sổ khác)
cd Web
npm install
VITE_API_BASE=http://localhost:8000 npm run dev          # Windows PowerShell: $env:VITE_API_BASE="http://localhost:8000"; npm run dev
```

Chạy bộ test server: `cd Tools/LmsServer && python -m pytest -q tests` (đặt `EXPRACTICE_CLI` trỏ tới bản Release như trên để các test chấm thật chạy).

## 10. Bảng biến môi trường tóm tắt

**Máy chủ (Render / local):** `PUBLIC_API_URL`, `ADDIN_GITHUB_REPO`, `ADDIN_RELEASE_TAG`, `GITHUB_TOKEN` (bốn biến này tuỳ chọn, mục 8.0), `CORS_ORIGIN_REGEX` (tuỳ chọn), `JWT_SECRET`, `ADMIN_TOKEN`, `BOOTSTRAP_ADMIN_USER`, `BOOTSTRAP_ADMIN_PASS`, `DATABASE_URL`, `STORAGE_BACKEND`, `S3_BUCKET`, `S3_ENDPOINT_URL`, `S3_ACCESS_KEY_ID`, `S3_SECRET_ACCESS_KEY`, `S3_REGION`, `CORS_ORIGINS`, `STUDENT_TOKENS`, `ENABLE_LMS_V2`, `ENABLE_LIVE_GAME`, `EXPRACTICE_CLI` (Docker đã đặt), `LMS_DATA` (Docker đã đặt `/app/data`), `PORT` (Render tự đặt).

**Web (Vercel):** `VITE_API_BASE` (lúc build).

**Add-in (máy học viên, tuỳ chọn):** `EXCELPRACTICE_SERVER_URL`.

## 11. Lỗi thường gặp

| Triệu chứng | Nguyên nhân | Cách xử lý |
|---|---|---|
| Add-in/web báo **404** khi nhập PIN hoặc tải bài | Đang dùng địa chỉ web (Vercel) thay vì địa chỉ API (Render) | Dùng địa chỉ Render; kiểm tra `<địa chỉ>/healthz`; build lại gói với `-ServerUrl` đúng |
| Add-in báo "không phải máy chủ LMS" | Như trên, add-in tự phát hiện | Sửa `lms-server.txt` hoặc cài lại gói mới |
| Add-in không kết nối, địa chỉ là `localhost` | Gói build không có `-ServerUrl` | Build lại gói có `-ServerUrl` (script mới bắt buộc) |
| Trình duyệt báo lỗi **CORS** | `CORS_ORIGINS` thiếu địa chỉ web, hoặc có `/` cuối | Sửa đúng `https://TEN-APP.vercel.app`, deploy lại Render |
| Vercel báo `tsc: Permission denied` (exit 126) | `node_modules` đã bị commit lên GitHub nên mất quyền chạy | Gỡ khỏi git như mục 2 (đã có `.gitignore`); `package.json` và `vercel.json` mới cũng tự xoá `node_modules` và chạy bằng `node`, nên deploy lại là được |
| Build-Release.ps1 báo "Không tìm thấy file .xll sau khi publish" | ExcelDna ghi file đóng gói vào `AddIn\bin\Release\net8.0-windows\publish\`, không phải thư mục `-o` | Dùng `Build-Release.ps1` bản mới (tự tìm đúng chỗ, chỉ nhận file mới tạo trong lần build này) |
| Web vẫn gọi `localhost:8000` sau khi deploy | Chưa đặt `VITE_API_BASE` hoặc chưa Redeploy | Đặt biến, **Redeploy** trên Vercel |
| Lần đầu vào chậm 20–40 giây | Render gói Free ngủ khi lâu không có truy cập | Mở trang trước giờ học vài phút, hoặc dùng gói trả phí |
| Mất bài, mất workbook sau khi Render khởi động lại | Đang dùng SQLite/`local` trên ổ đĩa tạm | Đặt `DATABASE_URL` và `STORAGE_BACKEND=s3` |
| `401 Cần đăng nhập` khi lấy bài tập | Đã đặt `STUDENT_TOKENS` mà học viên không đăng nhập được | Học viên nhập MSSV có trong danh sách lớp; hoặc để `STUDENT_TOKENS` trống |
| `MSSV ... chưa có trong lớp nào` | MSSV chưa được import | Nhập danh sách lớp (CSV) |
| Chấm bài thực hành lỗi / "chưa cấu hình EXPRACTICE_CLI" | Chạy ngoài Docker mà thiếu bộ chấm | Build `GradeCli` và đặt `EXPRACTICE_CLI` (mục 9) |
| Thi đấu live rớt kết nối liên tục | Máy chủ ngủ hoặc mạng yếu | Giữ máy chủ thức (gói trả phí); client tự kết nối lại |
| Đăng nhập admin không được sau khi đổi `BOOTSTRAP_ADMIN_PASS` | Biến này chỉ dùng lúc tạo tài khoản | Đổi mật khẩu trong trang Hồ sơ, hoặc xoá tài khoản trong DB để tạo lại |

## 12. Cập nhật, sao lưu, bảo mật

- **Cập nhật:** `git push` lên `main`, Render và Vercel tự deploy lại. Thay đổi cơ sở dữ liệu đi qua migration tự động khi khởi động.
- **Sao lưu:** Neon có sao lưu theo gói; có thể tự chạy `pg_dump "$DATABASE_URL" > backup.sql`. Bucket R2 có thể bật versioning.
- **Bí mật:** không commit `.env`; đặt `JWT_SECRET`, `ADMIN_TOKEN`, khoá S3 chỉ trong bảng Environment của Render. Nếu lộ, tạo lại và deploy lại.
- **Tài khoản mặc định:** đổi mật khẩu admin ngay lần đầu; không để `change-me-...` ở production.
- **Trước buổi thi thật:** thử với 2 điện thoại và 1 máy Excel; mở trang trước 5 phút để máy chủ Free kịp thức; có thể chạy `Tools/LmsServer/tests/load_test.py` để thử khoảng 40 người chơi giả lập.

## 13. Danh sách kiểm tra sau deploy

- [ ] `<API>/healthz` trả `{"ok":true,...}`
- [ ] Đăng nhập admin trên web thành công, đã đổi mật khẩu
- [ ] Import CSV lớp thành công, học viên đăng nhập bằng MSSV được
- [ ] Tạo phòng Live Quiz, điện thoại nhập PIN vào được, chơi hết câu và thấy podium
- [ ] Tạo phòng Excel Practice Live, nộp một câu bằng web (Chrome/Edge) và nhận điểm
- [ ] Khởi động lại dịch vụ Render một lần, dữ liệu (lớp, câu hỏi, workbook phòng) vẫn còn
- [ ] Máy học viên cài `Install.cmd`, add-in vào được phòng bằng PIN
