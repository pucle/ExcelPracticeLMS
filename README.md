# MosPractice — Nền tảng luyện thi MOS 3 môn (Excel MO-210, Word MO-110, PowerPoint MO-310)

> **Miễn trừ thương hiệu (Trademark Disclaimer):** MosPractice là nền tảng giáo dục độc lập, **không liên kết, không được tài trợ hay chứng nhận bởi Microsoft Corporation hoặc GMetrix**. Microsoft, Microsoft 365, Office, Excel, Word, PowerPoint và MOS là nhãn hiệu đã đăng ký của các chủ sở hữu tương ứng.

Nền tảng hỗ trợ luyện thi thực hành trực tiếp trên **Excel, Word và PowerPoint**, chấm điểm OOXML tự động trên thang 1000, có hai chế độ Training và Testing (50 phút), công cụ soạn đề (Authoring Studio) và đấu trường MOS Practice Live.

> **Mới (GĐ1 → GĐ6):** Dự án đã được mở rộng thành hệ thống **Web LMS + Thi đấu Realtime kiểu Kahoot/Quizizz/Blooket** (6 chế độ chơi, 5 loại Quiz + Thực hành Excel chấm trên server bằng `excelpractice-cli`, Avatar mở khóa, âm thanh Web Audio, pháo giấy Top 3, huy hiệu, báo cáo giáo viên, Docker Render + Vercel).
> - Xem tổng quan tính năng, lệnh chạy local & hướng dẫn sử dụng: **[Mục 9: Hệ thống Web LMS & Thi đấu Realtime (GĐ1 → GĐ6)](#9-hệ-thống-web-lms--thi-đấu-realtime-gđ1--gđ6)**
> - Xem hướng dẫn triển khai chi tiết từng bước lên Production: **[Mục 10: HƯỚNG DẪN TRIỂN KHAI PRODUCTION CHI TIẾT (TỪNG BƯỚC)](#10-hướng-dẫn-triển-khai-production-chi-tiết-từng-bước)**

---------------------------------------------------------------------------------------------------

## 0. v12: chấm điểm độc lập, bộ 31 đề buổi 1-7

**Lỗi gốc đã sửa.** Bộ chấm cũ mở mọi file bằng ClosedXML trước khi chấm. Nếu thư viện này gặp một tính năng nó không đọc được (PivotTable lạ, slicer, data model, chart đặc biệt...) nó ném lỗi và **mọi check đều thành "Could not evaluate"**, kể cả các check chỉ cần đọc XML. Kết quả bạn gặp: 138/179 check lỗi `ArgumentOutOfRangeException (Parameter 'part')` khi chạy `Tests/CheckerSmoke`, và các bài làm đúng nhưng bị chấm 0 hoặc báo lỗi.

**Cách sửa.** Việc chấm giờ đọc file bằng trình đọc OOXML riêng (`Core/XlsxBook.cs` + `Pkg`): giá trị đã tính, công thức (bung cả shared formula khi Excel điền xuống), kiểu dáng ô (kể cả màu theme + tint), ô gộp. Không còn ClosedXML hay OpenXML SDK trong đường chấm, và cũng không còn trong đường dựng file (`Core/XlsxWriter.cs`). Toàn bộ `Core` biên dịch không cần gói NuGet nào.

Kiểm chứng ở môi trường phát triển: bộ `Tests/CheckerSmoke` (179 check) chạy hết đúng mong đợi; `Tests/ReaderSmoke` (shared formula, định dạng số) đạt; trình đọc được so với openpyxl trên các file do LibreOffice ghi (127 ô: giá trị, công thức, đậm/nghiêng, màu nền, định dạng số, căn lề, viền) không lệch ô nào.

**Chấm định dạng theo LOẠI.** Excel sinh nhiều mã khác nhau cho cùng một nút trên ribbon (Currency có thể là `"$"#,##0.00`, `$#,##0.00_);($#,##0.00)`, `[$$-409]#,##0.00`...) nên so từng ký tự là nguyên nhân chấm sai oan. Dùng token `@currency`, `@accounting`, `@percent`, `@comma`, `@number`, `@date`, `@time`, `@text`, `@scientific`, `@fraction` (thêm `:n` để buộc số chữ số thập phân, vd `@currency:2`, `@percent:0`) trong `Accept` của `numberFormat` / `cellProperty numberFormat`. Màu so với sai số 2 mỗi kênh để bù cách Excel làm tròn màu theme.

**Giá trị công thức cần được lưu sẵn.** File do Excel lưu luôn có. File dựng từ JSON (chưa mở bằng Excel) chưa có giá trị tính sẵn nên khi *tự kiểm định* ứng dụng để Excel mở và tính lại trước khi chấm.

### Bộ 31 đề buổi 1-7 (AddIn/Exams)

| Buổi | Chủ đề | Đề |
|---|---|---|
| 1 | Nhập liệu, kiểu dữ liệu | `buoi1-nhap-lieu-mini`, `buoi1-thi-dua-tong-hop`, `buoi1-thi-dua-tong-hop-moi`, `buoi1-tim-loi-kieu-du-lieu` |
| 2 | Định dạng, Table | `buoi2-fill-dinh-dang-mini`, `buoi2-thi-dua-table-dinh-dang` (+`-moi`), `buoi2-tim-loi-bao-cao` |
| 3 | Hàm cơ bản, tham chiếu | `buoi3-mock-mini-exam`, `buoi3-tham-chieu-ham-tong-hop-mini`, `buoi3-thi-dua-ham-co-ban`, `buoi3-tim-loi-cong-thuc` |
| 4 | Quản lý dữ liệu, CF, validation | `buoi4-paste-sort-find-mini`, `buoi4-thi-dua-quan-ly-du-lieu` (+`-moi`), `buoi4-thu-thach-cf-validation` |
| 5 | Hàm điều kiện, tra cứu, văn bản, ngày | `buoi5-ham-dieu-kien-mini`, `buoi5-mock-mini-exam`, `buoi5-thi-dua-tra-cuu`, `buoi5-thu-thach-van-ban-ngay-thang` |
| 6 | Biểu đồ, PivotTable | `buoi6-bieu-do-co-ban-mini`, `buoi6-thi-dua-du-lieu-bieu-do`, `buoi6-thi-dua-pivot-moi`, `buoi6-thu-thach-bieu-do-cap` (+`-moi`) |
| 7 | Hoàn thiện báo cáo, view, sửa file lỗi | `buoi7-mock-mini-exam` (+`-moi`), `buoi7-thi-dua-sua-file-loi`, `buoi7-thu-thach-hoan-thien-bao-cao` (+`-moi`), `buoi7-view-freeze-mini` |

Mỗi đề có đề bài tiếng Anh + bản dịch tiếng Việt (nút EN/VI), lời giải, gợi ý và **file đáp án** `answers/<tên-đề>.answer.json` (trạng thái workbook sau khi làm đúng mọi task).

**Tự kiểm định:** Exam Builder > **Kiểm định TẤT CẢ đề (đáp án JSON)…**. Với mỗi project hệ thống dựng file mẫu và file đáp án, để Excel tính công thức, rồi chấm cả hai bằng bộ chấm thật: đáp án phải đạt trọn điểm, file mẫu không được đạt. Task không có đáp án tự động (tạo PivotTable) chỉ kiểm tra "file mẫu chưa đạt".

Kiểm định ở môi trường phát triển: 31 đề, 0 vấn đề (dựng bằng bộ dựng thật, LibreOffice tính công thức, chấm bằng bộ chấm thật). Đã thử đột biến (cố ý làm sai đáp án) và bộ kiểm định bắt được. Riêng các check PivotTable chưa kiểm chứng trên PivotTable do Excel tạo.

Thiết kế chống chấm sai oan: chấm theo **trạng thái cuối** nên mỗi việc làm đổi vị trí dữ liệu (sort, xóa trùng) đặt trên worksheet riêng; mỗi biểu đồ một worksheet; định dạng dùng loại thay vì mã chữ; màu theo Standard Colors. Mã nguồn sinh đề ở `Tools/ExamGenerator` (xem README ở đó): `python build_exams.py` để sinh lại.

---------------------------------------------------------------------------------------------------

## 0b. Tích hợp LMS: học viên cài một lần, bấm một nút là vào làm bài

**Lỗi 0/1000 của chế độ Bài tập đã sửa.** Nguyên nhân: khi kết thúc bài tập, add-in lưu bản cuối của workbook và *đổi luôn đường dẫn đang mở* sang bản sao, nên bước chấm không tìm thấy workbook đang mở và (lỗi bị nuốt im lặng) project bị tính 0 điểm. Nay bản cuối được lưu riêng cho gói nộp, đường dẫn đang mở giữ nguyên; nếu workbook đã bị đóng thì chấm theo bản đã lưu trên đĩa; mọi lỗi chấm được liệt kê trong mục "Cảnh báo khi chấm" của báo cáo thay vì âm thầm thành 0 điểm. (Từ v12 bộ chấm cũng không còn phụ thuộc ClosedXML, xem mục 0.)

### Luồng sử dụng

1. **Giáo viên** (một lần) chạy `Installer\Build-Release.ps1` -> ra `Release\ExcelPractice-Student.zip` (gửi cho học viên) và `Release\GradeCli` (công cụ dòng lệnh cho giáo viên/server).
2. **Học viên** (một lần) giải nén, bấm đúp `Install.cmd`. Không cần quyền admin, không cần terminal; Excel tự nạp add-in mỗi lần mở, `.xll` nằm trong Trusted Locations nên không hiện cảnh báo bảo mật.
3. **Giao bài:** Exam Builder > *Xuất gói giao bài (.expractice)…* (hoặc CLI `pack`) -> chọn địa chỉ LMS, mã bài, hạn nộp, khoá ký (tạo khoá mới ngay trong hộp thoại). Tải gói lên LMS (hoặc gửi trực tiếp).
4. **Vào làm bài** (chọn một):
   - bấm đúp file `.expractice`;
   - trên LMS bấm nút/link `excelpractice://open?package=<url gói>&token=<token>` -> mở Excel và vào bài;
   - trong Excel: tab Practice > **Bài tập từ LMS…** > chọn bài > *Tải và làm bài* (xem lần nộp, điểm cao nhất, bảng xếp hạng).
5. Học viên nhập họ tên/MSSV, làm bài trong Excel, *Grade Project* (chấm lại tuỳ ý), *Finish Exam* -> **bài tự động nộp lên LMS** (nếu bài có địa chỉ nộp). Luôn có bản sao `Documents\ExcelPractice\Submissions\*.zip`; mất mạng thì bấm *Nộp bài* để thử lại hoặc tải file lên tay.
6. **Giáo viên thu kết quả:** từ LMS (CSV, bảng xếp hạng) hoặc trong Excel: tab Practice > *Chấm thư mục bài nộp → CSV…* (chấm lại toàn bộ từ file output, báo bài bị sửa hoặc điểm khai khác điểm chấm lại).

### Điểm cắm vào LMS của bạn (hợp đồng HTTP)

| Việc | Yêu cầu |
|---|---|
| `GET /api/assignments?studentId=` | `[ {id,title,description,dueAt,version,packageUrl,signed,maxAttempts,myAttempts,myBestScore} ]` |
| `GET {packageUrl}` | file `.expractice` |
| `POST /api/submissions` (multipart) | `assignmentId, studentId, studentName, className, score, file=<zip>` -> `{ok,message,score,attempt}` |
| `GET /api/leaderboard/{id}` | `[ {rank,studentName,className,score} ]` |
| `GET /api/publickey` | khoá công khai PEM của giáo viên (add-in tự tin cậy khi học viên tải bài từ chính LMS đó) |
| Xác thực | `Authorization: Bearer <token>` (token cá nhân nhập trong form LMS, hoặc token chung nhúng trong gói) |

`Tools/LmsServer/server.py` là LMS tham chiếu (FastAPI + SQLite) cài đặt đúng hợp đồng trên, **chấm lại mọi bài nộp ở server** bằng `excelpractice-cli` (chạy được trên Linux/Windows, không cần Excel) nên điểm khai gian bị phát hiện ngay; có CSV và bảng xếp hạng. Cách dùng và thay phần đăng nhập bằng SSO/JWT của LMS thật: `Tools/LmsServer/README.md`. Nếu LMS của bạn đã có sẵn (Moodle, Canvas, hệ thống riêng...), chỉ cần cài 5 điểm cuối trên (hoặc viết adapter mỏng) và gọi `excelpractice-cli grade --submission x.zip --exams <thư mục đề> --json` để lấy điểm.

### Chữ ký, bảo mật

- Gói giao bài có mã băm từng file và chữ ký ECDSA P-256 (khoá do giáo viên tạo). Add-in báo nếu đề bị sửa hoặc do người lạ phát; có thể bật `requireSigned` trong `%LOCALAPPDATA%\ExcelPractice\settings.json`.
- Điểm học viên tự báo **không được tin**: server/giáo viên luôn chấm lại từ file output bằng đúng bộ check của đề. Chữ ký của gói nộp chỉ phát hiện sửa đổi vụng về.
- Dùng HTTPS cho LMS. Token chung trong gói giao bài chỉ nên dùng khi cần tiện; ưu tiên token cá nhân.

### Nhập đề từ CSV/Excel, in đề

- Exam Builder > *Nhập đề từ CSV/Excel…*, *Xuất đề ra CSV…*, *In đề (HTML)…* (có bản giáo viên kèm lời giải). Mỗi dòng bảng là một check; dòng có `task` mới bắt đầu task mới, dòng có `project` mới bắt đầu project mới. Cột: `project, projectTitle, template, task, text, textVi, objective, solution, hints, type, sheet, cell, range, property, value, expected, accept, points, tolerance, hint, format, color, target, chartType, children` (`accept`, `hints` cách nhau bằng `|`). Workbook mẫu không nằm trong CSV: dùng cột `template` (tên file xlsx cạnh file CSV). Đã thử xuất rồi nhập lại cả 35 đề (300 task) không lệch một check nào.
- CLI: `excelpractice-cli csv-export | csv-import | print | pack | verify | keygen | grade | grade-folder | make-submission | build-workbook | build-spec` (xem `Tools/GradeCli/README.md`).

### Đã kiểm chứng và chưa kiểm chứng

Đã chạy trong môi trường phát triển: đóng gói/ký/xác thực gói (kể cả khoá lạ và gói bị sửa), tạo bài nộp thật rồi chấm lại (đáp án 1000/1000, file chưa làm 0/1000), chấm cả thư mục ra CSV + bảng xếp hạng, LMS tham chiếu (giao bài, nộp bài, từ chối vượt số lần/quá hạn, khai gian điểm, xếp hạng, quyền giáo viên/học viên), nhập/xuất CSV.
**Chưa chạy được** ở đây (cần Windows + Excel): các form WinForms mới (LMS, đóng gói, chấm thư mục), việc nộp qua HTTP từ Excel, theo dõi thư mục Inbox, các script PowerShell cài đặt (`Installer\*.ps1`) và việc Excel-DNA sinh file `*-packed.xll` khi `dotnet publish`. Nếu một bước lỗi, gửi thông báo lỗi để mình sửa. **Chưa làm:** tự cập nhật add-in; add-in chưa so sánh `version` bài giao để báo có bản mới (hiện tải lại bài từ danh sách LMS là có bản mới nhất).

---------------------------------------------------------------------------------------------------

## 1. Cài đặt và chạy

Yêu cầu: Windows, Excel 365 desktop 64-bit, .NET 8 SDK (chỉ cần để build).

    cd AddIn
    Remove-Item -Recurse -Force bin, obj -ErrorAction SilentlyContinue
    dotnet build
    # mở bin\Debug\net8.0-windows\ExcelPractice.AddIn-AddIn64.xll bằng Excel

Trong Excel xuất hiện tab **Practice** -> **Bắt đầu bài thi** (hiện/ẩn khung đề bằng nút bên cạnh).
Sau lần build đầu, mọi việc thêm đề/sửa đề đều làm bằng giao diện, **không cần build lại**.

Thư mục dữ liệu:

| Đường dẫn | Nội dung |
|---|---|
| `%LOCALAPPDATA%\ExcelPractice\Exams` | thư mục mặc định để lưu đề bạn nhập/tạo |
| `%LOCALAPPDATA%\ExcelPractice\sessions` | các file Excel làm bài của từng lượt thi |
| `%LOCALAPPDATA%\ExcelPractice\history.jsonl` | lịch sử các lần làm bài |
| `%LOCALAPPDATA%\ExcelPractice\settings.json` | danh sách đề đã nhập, chủ đề màu |
| `Documents\ExcelPracticeFiles` | tệp đính kèm của đề (vd `Accessories.csv`) và nơi lưu file xuất ra (PDF...) |

---------------------------------------------------------------------------------------------------

## 2. Làm bài (khung đề)

**Màn hình bắt đầu:** chọn đề, xem nhanh số project/task/thời gian, chọn chế độ rồi bấm *Bắt đầu bài thi*.

| Chế độ | Có gì |
|---|---|
| **Practice** | Nút *Help* (Show hint / Show solution / Check this task), chấm lại nhiều lần, Restart Project, đi lại giữa các project |
| **Test (thi thử)** | Không có Help; bấm *Grade Project* là **khóa project** (không sửa/chấm lại/quay lại); kết quả chỉ hiện đúng/sai từng task |

**Thanh trên cùng:** `?` hướng dẫn, `AA` đổi cỡ chữ (3 mức), nút đổi **màu giao diện**, `Project n / N · Completed x/y`, đồng hồ đếm ngược,
**Summary**, **Restart Project**, **Save Project**, **Grade Project**.

**Hàng tab:** *Overview* (mô tả project) và *Task 1..n*; tab hiện ✓ khi bạn đánh dấu hoàn thành, ★ khi đánh dấu xem lại.

**Hàng nút dưới:** *Previous Task*, *Mark Completed*, *Mark for review*, *Next Task*, *Help* (Practice), *Next Project* (project cuối: *Finish Exam*).

**Luồng một project:** làm task trong Excel phía trên -> *Grade Project* -> xem kết quả -> *Next Project*.
**Kết thúc:** *Finish Exam* (hoặc hết giờ) chấm các project chưa chấm, hiện điểm tổng /1000, lưu lịch sử; có nút *Lưu báo cáo…* và *Về màn hình chính*.

**Màu giao diện:** *Tự động* (đọc theme Office/Windows: Excel trắng -> giao diện sáng, Excel tối -> giao diện tối, Colorful -> xanh kiểu GMetrix),
hoặc ép *Sáng / Tối / Xanh*. Lựa chọn được nhớ lại.

**Lịch sử làm bài:** nút *Lịch sử làm bài* ở màn hình bắt đầu (bấm đúp một dòng để xem điểm từng project/task).

Mẹo: *Summary* cho phép nhảy tới project bất kỳ (Practice) và bấm *Finish Exam*.

---------------------------------------------------------------------------------------------------

## 2b. Học thông minh: các tính năng bổ sung

| Tính năng | Cách dùng |
|---|---|
| **Khôi phục bài thi dở** | Trạng thái (project, task, giờ còn lại, đánh dấu, kết quả đã chấm) và bản tự lưu workbook mỗi 30 giây được ghi ra `%LOCALAPPDATA%\ExcelPractice\resume.json`. Đóng Excel rồi mở lại: màn hình bắt đầu hiện *Tiếp tục bài đang làm dở*. Thời gian chỉ tính lúc đang làm. |
| **Nhóm kỹ năng (`objective`)** | Mỗi task gắn một nhóm (vd `MO-210 \| Manage tables and table data`). Báo cáo cuối cho điểm theo từng nhóm và gợi ý nhóm dưới 70% cần ôn. |
| **Ôn theo chủ đề** | Nút *Ôn theo chủ đề…*: chọn nhóm kỹ năng, số task, lọc *tất cả / chưa thuộc / từng sai*; hệ thống ghép đề ôn từ mọi đề trong thư viện. Lịch ôn kiểu **Leitner** (task đúng thì giãn cách 1-3-7-14-30 ngày, sai thì quay lại ngay). Thống kê lưu ở `stats.json`. |
| **Gợi ý nhiều mức** | Help > *Hint level 1* (nhắc nhẹ) > *Hint level 2* (chỉ đường: bước đầu của lời giải) > *Full solution* (mức 3). Có thể tự viết bằng `hints`; không viết thì hệ thống lấy từ hint của check và lời giải. Số lần dùng gợi ý được ghi lại. |
| **Show me how** | Task có `media` (ảnh/GIF nằm trong tệp đính kèm của project) -> Help > *Show me how* mở cửa sổ xem, GIF động chạy trực tiếp. |
| **Bảng tiến bộ** | Nút *Tiến bộ*: điểm theo thời gian (Practice xanh, Test cam), tỉ lệ đúng theo nhóm kỹ năng, task tốn nhiều thời gian, danh sách cần ôn lại. |
| **Xuất báo cáo** | Sau khi kết thúc: *Xuất báo cáo…* -> **HTML** (có biểu đồ SVG, mở bằng trình duyệt), **Excel**, **PDF** (xuất bằng chính Excel) hoặc TXT. Dùng để gửi giáo viên. |
| **Phím tắt / thu gọn** | Toàn cục trong Excel: `Ctrl+Shift+K` task kế, `Ctrl+Shift+J` task trước, `Ctrl+Shift+G` chấm project, `Ctrl+Shift+M` thu gọn khung đề. Khi con trỏ ở khung đề: `Ctrl+→`, `Ctrl+←`, `Ctrl+Enter`, `Ctrl+M`. Nút thu gọn trên thanh trên cùng. |
| **Đa ngôn ngữ** | Nút `EN/VI` trên thanh trên cùng đổi giao diện Việt/Anh. Đề có thể khai báo bản dịch trong `i18n` (tiêu đề, đề bài, lời giải, gợi ý); chưa dịch thì dùng bản gốc. |

---------------------------------------------------------------------------------------------------

## 2c. Chế độ BÀI TẬP (Assignment): làm, nộp output và điểm, không có gợi ý

Ở màn hình bắt đầu chọn **Bài tập** (bên cạnh Practice và Test).

| | Practice | Test | **Bài tập** |
|---|---|---|---|
| Gợi ý / lời giải / Check task / Show me how | có | không | **không** |
| Giới hạn thời gian | theo đề | theo đề | **không** (đồng hồ đếm lên) |
| Chấm lại, làm lại project | được | khóa sau khi chấm | **được** (không khóa) |
| Xem chi tiết lỗi sau khi chấm | có | chỉ đúng/sai | **chỉ đúng/sai** (không tiết lộ chỗ sai) |
| Lưu và làm tiếp sau khi đóng Excel | có | có | **có** (thời gian tính theo lúc đang làm) |
| Nộp bài | - | - | **gói .zip: output + điểm** |

**Người làm bài:** nhập họ tên, MSSV/ID, lớp (được nhớ cho lần sau); thông tin này được ghi vào bài nộp.

**Nộp bài:** làm xong bấm *Finish Exam*; hệ thống chấm mọi project rồi mở hộp thoại lưu `submission_<MSSV>_<đề>_<giờ>.zip`. Nút *Nộp bài (xuất .zip)…* ở màn hình kết quả để lưu lại gói nếu cần. Gói gồm:
- file output (`.xlsx`/`.xlsm`) **của mọi project**, bản cuối cùng,
- `submission.json`: người làm, thời gian làm, điểm từng project và từng task, mã băm SHA-256 của file và chữ ký,
- `report.html`: báo cáo điểm (theo nhóm kỹ năng, từng task, thời gian).

**Giáo viên chấm lại:** nút *Chấm bài nộp… (giáo viên)* ở màn hình bắt đầu: chọn file `.zip`, hệ thống giải nén, **kiểm tra toàn vẹn** (chữ ký và mã băm file), tìm đề theo `examId` trong thư viện (hoặc hỏi file đề) rồi **chấm lại từ file output** bằng đúng bộ check của đề và so với điểm người làm đã nộp. Điểm đáng tin là điểm chấm lại.

Giới hạn trung thực: chữ ký/mã băm chỉ phát hiện sửa đổi *tình cờ* hoặc vụng về (ai biết cách có thể tự tạo lại chữ ký), nên đừng coi đó là chống gian lận; chấm lại từ file output mới là cách kiểm tra thật. Check chấm bằng ảnh (`imageMatch`) cần Excel dựng ảnh nên không chấm lại được ở máy giáo viên (tính là chưa đạt).

---------------------------------------------------------------------------------------------------

## 3. Quản lý đề (không cần build lại)

Ở màn hình bắt đầu:

- **Nhập đề…**: chọn file `.json` hoặc gói `.zip` -> kiểm tra đề -> (thiếu file mẫu thì hỏi chọn) -> **hỏi nơi lưu (Save As)** -> tự tạo file và thêm vào danh sách.
- **Tạo đề mới… / Sửa đề đã chọn…**: mở **Exam Builder** (mục 4).
- **Xóa / gỡ khỏi danh sách**: đề trong thư mục mặc định bị xóa file; đề ở nơi khác chỉ bị gỡ khỏi danh sách (file giữ nguyên); đề mẫu đi kèm không xóa được.

Danh sách đề gồm: đề mẫu cạnh add-in, thư mục mặc định, và các file đã nhập.
Đề đi kèm: `excel-basics-01` (cơ bản), `mock-exam-01` (4 project, 20 task), `mock-exam-02-mo210` (MO-210, 5 project, 34 task, có import CSV),
`mock-exam-03-mo211` (MO-211 Expert, 4 project, 27 task: pivot, slicer, combo chart, waterfall, bảo vệ sheet...).

---------------------------------------------------------------------------------------------------

## 4. Exam Builder (công cụ tạo đề)

Cây **Exam > Project > Task > Check** ở bên trái, bảng chỉnh sửa ở bên phải.

- **Thanh công cụ:** Đề mới · Mở / nhập JSON… · Nạp ví dụ · Lưu · Lưu thành… · Kiểm tra đề · Xuất gói .zip… · Lưu JSON ví dụ…
- **Project:** tiêu đề, Overview; nguồn file mẫu là **dữ liệu JSON** (hệ thống tự dựng `.xlsx`, có nút *Xem thử trong Excel*) hoặc **file .xlsx có sẵn**;
  **tệp đính kèm** (csv/txt...) được nhúng vào đề và ghi ra `Documents\ExcelPracticeFiles` khi làm bài.
- **Task:** đề bài (dùng `**từ khóa**` để in đậm), lời giải từng bước, danh sách check.
- **Check:** chọn loại, các ô không liên quan tự ẩn; ô *Property* có danh sách gợi ý theo loại; dòng mô tả cách dùng nằm bên dưới.
- **Tạo check từ file đáp án…:** làm đúng task trên bản sao file mẫu, lưu, chọn sheet + vùng -> tự sinh check (giá trị/công thức, định dạng số, màu nền, in đậm, căn lề, ô gộp).
- **Chấm thử trên file…:** chấm các check của task trên một file Excel bất kỳ (thường là file đáp án) để chắc chắn check đúng.
- **Sinh check bằng so sánh 2 file…:** chọn file gốc và file đã làm xong task -> hệ thống so sánh (dữ liệu, công thức, định dạng, sheet, table, chart, pivot, conditional formatting, data validation, thiết lập in, thuộc tính, macro...) và đề xuất check. Với project dựng từ JSON, file gốc được dựng tự động.
- **Soạn dạng lưới…:** soạn dữ liệu workbook như bảng tính (thêm/đổi tên/xóa sheet, dán từ Excel). **Dùng workbook đang mở trong Excel** lấy bản sao workbook bạn đang làm (có chart, pivot...) làm file mẫu; hỗ trợ `.xlsm`.
- **Task:** thêm nhóm kỹ năng, gợi ý 2 mức, media, bản dịch `i18n`; check **anyOf/allOf** sửa danh sách check con bằng JSON ở ô *Children*.
- **Kiểm tra đề:** báo thiếu file mẫu, ID trùng, thiếu trường bắt buộc, Property không hợp lệ, màu/range sai định dạng...
- **Lưu/Lưu thành…** luôn hỏi nơi lưu qua Save As, tạo `.json` + các `.xlsx` mẫu cùng thư mục. **Xuất gói .zip** để chia sẻ.

Đề cũng có thể viết tay bằng JSON: xem `AddIn/Examples/EXAM_FORMAT.md` và `example-exam.json`.

---------------------------------------------------------------------------------------------------

## 4b. Làm đề từ MỘT FILE EXCEL BÀI TẬP có sẵn (chưa làm)

Đây là cách nhanh nhất khi bạn đã có file Excel bài tập và muốn hệ thống chấm đúng/sai theo yêu cầu đề.

1. **Exam Builder -> Đề từ file Excel…** -> chọn file bài tập (bản chưa làm). File này trở thành **file mẫu** của Project 1 (hệ thống copy bản riêng cho mỗi lần thi, file gốc không bị sửa).
2. Với mỗi task: chọn node *Task*, gõ **đề bài** (tuỳ chọn: lời giải, gợi ý, nhóm kỹ năng).
3. **Làm đúng task đó trên một bản sao của file mẫu** rồi lưu (ví dụ `dap-an-task1.xlsx`). Nên làm từng task trên bản sao riêng để chỉ sinh check của task đó.
4. Bấm **Sinh check bằng so sánh 2 file…**: file gốc tự lấy là file mẫu, bạn chọn file đáp án. Hệ thống so sánh và đề xuất check: giá trị/công thức đã thay đổi, định dạng, ô gộp, sheet mới/đổi tên, table, chart, pivot, conditional formatting, data validation, thiết lập in, thuộc tính workbook, macro... Xem lại danh sách, **xóa check không thuộc task**, chỉnh điểm và hint.
   *(Hoặc tự thêm check bằng tay: chọn loại check, điền ô/vùng/giá trị; nút "Tạo check từ file đáp án…" sinh nhanh check cho một vùng ô.)*
5. **Chấm thử trên file…** (task) cho thấy từng check đúng/sai trên file đáp án.
6. Khi đã viết hết task, làm **một file đáp án làm đủ mọi task** rồi bấm **Kiểm định đề…**: hệ thống chấm cả *file mẫu* lẫn *file đáp án* với cùng bộ check.
   - File đáp án phải **đạt trọn điểm** (nếu không: check sai hoặc quá chặt).
   - File mẫu **không được đạt** (nếu đạt sẵn: task vô nghĩa hoặc check quá lỏng; check đạt một phần cũng được liệt kê).
7. **Lưu thành…** (chọn nơi lưu): tạo `.json` và file mẫu cùng thư mục, đề xuất hiện ngay ở màn hình bắt đầu. Có thể **Xuất gói .zip** để chia sẻ.

**Khi thi, hệ thống chấm đúng/sai thế nào?** Mỗi lượt thi copy file mẫu ra thư mục làm bài và mở trong Excel. Khi bấm *Grade Project* (hoặc *Check this task*), add-in lưu một **bản sao tạm** của workbook (kể cả phần chưa lưu) và chạy lần lượt các check của từng task trên bản sao đó (chấm theo **trạng thái cuối**, không quan tâm bạn làm bằng cách nào). Mỗi check ra đúng/sai kèm thông điệp; task đúng khi mọi check đạt; điểm = tổng `points` của các check đạt, quy về thang 1000.

Lưu ý khi chuẩn bị file mẫu:
- Giá trị công thức được đọc từ file do Excel lưu, nên hãy mở/lưu file mẫu bằng Excel ít nhất một lần (đừng dùng file chỉ do thư viện khác ghi ra nếu cần chấm giá trị công thức).
- File mẫu không nên đã có sẵn kết quả của task (ví dụ đã tô màu, đã có table...). Bước *Kiểm định đề* sẽ báo.
- Cần macro thì dùng file `.xlsm`; chart/pivot/conditional formatting có sẵn trong file thì dùng **file mẫu .xlsx** (đề dựng từ `workbook` JSON không tạo được các đối tượng này).
- Task phụ thuộc nhau (ví dụ sort rồi filter): chấm theo trạng thái cuối nên hãy viết check cho trạng thái cuối của mỗi task và kiểm định bằng file đáp án đầy đủ.
- Cách khác không dùng giao diện: đặt file `bai-tap.xlsx` cạnh file đề `.json` với `"template": "bai-tap.xlsx"` rồi *Nhập đề…*.

---------------------------------------------------------------------------------------------------

## 4c. Workbook dựng hoàn toàn từ JSON: những gì tạo được

Trong `project.workbook` (không cần file `.xlsx`) bạn mô tả từng sheet; hệ thống dựng file bằng bộ ghi XML riêng (XlsxWriter) rồi ghi thêm các đối tượng nâng cao trực tiếp vào XML. Ví dụ đầy đủ: `AddIn/Examples/example-workbook-features.json` (tạo bằng nút *Load ví dụ workbook* hoặc mở trực tiếp bằng *Nhập đề…*).

| Nhóm | Khóa trong sheet | Ghi chú |
|---|---|---|
| Dữ liệu | `blocks` | giá trị, số, TRUE/FALSE, công thức `"=SUM(B4:D4)"`; nhiều khối tại các ô khác nhau |
| Định dạng ô | `styles` | `bold, italic, underline, fontName, fontSize, fontColor, fill, numberFormat, align, vAlign, wrap, indent, rotation, border, merge, locked` |
| Hàng/cột | `columnWidths, rowHeights, hiddenRows, hiddenColumns, outlineRows, outlineColumns, freezeRows, freezeColumns` | nhóm (outline) cho hàng và cột |
| Sheet | `tabColor, hidden, zoom, showGridlines, showFormulas, protect, protectedRanges` | bảo vệ sheet không mật khẩu |
| Table | `tables` | tên, vùng, style |
| **Chart** | `charts` | `column, bar, line, pie, doughnut, area, scatter`; `grouping` (stacked/percentStacked); tiêu đề, legend, data labels, tiêu đề trục, trendline, alt text; **combo + trục phụ** qua `series` (mỗi series có `type` và `secondary`) |
| Conditional formatting | `conditionalFormats` | `cellIs, expression, containsText, duplicateValues, uniqueValues, top10, aboveAverage, belowAverage, dataBar, colorScale, iconSet` |
| Data validation | `validations` | `whole, decimal, list, date, time, textLength, custom`; thông báo nhập/lỗi, kiểu cảnh báo |
| Liên kết, ghi chú, ảnh | `hyperlinks, comments, images` | hyperlink ngoài (`url`) hoặc nội bộ (`location`); Note; ảnh png/jpg/gif lấy từ tệp đính kèm (`files`, Base64) |
| In ấn | `page` | hướng giấy, khổ giấy, scale hoặc fit-to-page, lề (normal/wide/narrow), vùng in, tiêu đề lặp, header/footer, căn giữa, in lưới |
| Workbook | `names`, `properties` | defined name (cả phạm vi sheet), thuộc tính tài liệu (title, author, subject, keywords, category, comments, company) |

Chưa tạo được từ JSON (hãy làm trong Excel rồi dùng file `.xlsx`/`.xlsm` mẫu): PivotTable, slicer/timeline, sparkline, shape/text box, Power Query, Data Model, macro VBA, chart sheet.

Lệnh *Kiểm tra đề* kiểm tra cú pháp của các khóa trên (địa chỉ ô, loại chart/validation/conditional format...) và thử dựng chart.

---------------------------------------------------------------------------------------------------

## 5. Các phép chấm

Điểm mỗi task = tổng `points` của các check đạt. Điểm tổng quy về thang 1000. Giá trị công thức được đọc sau khi Excel tính (file chấm là bản `SaveCopyAs`).

### Chấm cơ bản
`sheetExists` · `cellValue` · `cellFormula` · `formulaUses` (công thức phải dùng hàm/đoạn nào; tự bỏ tiền tố `_xlfn.`) · `numberFormat` (hiểu cả định dạng có sẵn của Excel) ·
`cellFill` · `fontBold` · `horizontalAlignment` · `mergedRange` (Value=false: phải KHÔNG merge) · `freezeRows` · `tableExists` · `chartExists` · `chartTitle` ·
`definedName` · `conditionalFormat` · `dataValidation`

### Chấm theo thuộc tính (nhóm mới, mỗi loại có `Property` + `Value`; `Value=false` nghĩa là phải KHÔNG có)
| Checker | Property chính |
|---|---|
| `cellProperty` (ô hoặc cả vùng) | bold, italic, underline, fontName, fontSize, fontColor, fillColor, horizontalAlignment, verticalAlignment, wrapText, indent, rotation, numberFormat, border*, locked, hiddenFormula, merged, hasFormula, formulaContains, isEmpty, isError, valueType, hyperlink, comment (note), threadedComment, **styleName** (Heading 1, Good...), arrayFormula |
| `rangeStat` | count, countBlank, distinct, sum, average, min, max, rows, contains, notContains, **duplicateRows**, **visibleRows** (kiểm tra Filter), **sorted**, **sortedMulti** (sắp xếp nhiều cột) |
| `sheetProperty` | state (ẩn/hiện), tabColor, zoom, view, showGridlines, showFormulas, freezeRows/Columns, columnWidth, rowHeight, columnHidden, rowHidden, columnOutline/rowOutline (Group), protected, protectedRange (Allow Edit Ranges), autoFilter, scenario |
| `pageSetup` | orientation, paperSize, scale, fitToPage/Width/Height, margins (+ preset), centerHorizontally, printGridlines, printArea, printTitleRows/Columns, header, footer, pageNumber... |
| `workbookProperty` | title, subject, author, keywords, company, calcMode, iterate, structureProtected, sheetCount, sheetOrder, hasMacros, hasDataModel, theme... |
| `tableProperty` | name, style, headerRow, totalsRow, banded*, firstColumn/lastColumn, filterButton, totalsFunction, calculatedColumn, **sort** (nhiều cấp), **filter** (theo cột/giá trị); `Target=autofilter` cho AutoFilter không phải Table |
| `chartProperty` | type (column/bar/line/pie/area/scatter/combo/**waterfall/funnel/boxWhisker/histogram/pareto/sunburst/treemap**...), title, legend, dataLabels, axis titles, gridlines, seriesCount/Name/Ref/Orientation (Switch Row/Column), secondaryAxis, trendline, errorBars, altText, position, onChartSheet, pivotChart |
| `pivotProperty` | rowField, columnField, filterField, valueField, summary (Sum/Average/...), showDataAs, valueFormat, calculatedField, grouped/groupBy, layout, source, **slicerCount/slicer**, timelineCount |
| `sparkline` | count, type (line/column/winLoss), location, dataRange, markers, high/low/first/last/negative |
| `conditionalFormat` (mở rộng) | exists, ruleCount, type, operator, formula, rank, iconSet, dataBar, colorScale, dxfFill, dxfFontColor... |
| `dataValidation` (mở rộng) | type, operator, formula1/2, allowBlank, inCellDropdown, input message, error alert (style/title/message) |
| `externalData` | query (Power Query, vd import CSV), connection, **dataModel**, queryTable, sourceFile, online, externalLink |
| `packagePart` | kiểm tra thành phần bên trong file (slicers, timelines, embeddings...) |
| `macroExists` | file `.xlsm` có VBA (kiểm tra nhanh; dùng `macroProperty` để chấm sâu hơn) |
| `macroProperty` | **đọc mã VBA** thật trong `.xlsm`: hasMacros, moduleExists, subExists/functionExists (tên thủ tục), procedureCount, codeContains (đoạn mã phải có), macroAssigned (macro gán cho nút/hình) |
| `queryProperty` | **Power Query**: đọc mã M thật - queryExists, queryCount, codeContains (vd `Table.PromoteHeaders`), sourceFile (vd `Accessories.csv`) |
| `modelProperty` | **Data Model / Power Pivot** qua PivotTable: hasDataModel, measureExists, measureCount, tableExists |
| `imageMatch` | **chấm bằng ảnh**: Excel dựng ảnh chart hoặc vùng ô lúc chấm rồi so với ảnh chuẩn (độ giống tối thiểu 0.90 mặc định) - dùng cho chart style, theme, bố cục |
| `drawingProperty` | hình, text box, ảnh, **form control** (Button, CheckBox...), alt text, macro gán cho nút |
| `anyOf` / `allOf` | **đúng một trong nhiều cách** (mỗi cách có điểm riêng) hoặc phải đúng tất cả; check con khai báo trong `checks` |
| `fileExists` | tệp đã được xuất/lưu (PDF, CSV...) trong `ExcelPracticeFiles`: tồn tại, kích thước, nội dung |

### Độ phủ theo bài thi MOS Excel (Microsoft 365 Apps)
Ký hiệu: ✔ chấm trực tiếp · ◐ chấm gián tiếp (qua kết quả, giá trị) · ✘ chưa chấm được.

**MO-210 (Associate)**
| Nhóm | Dạng bài | Mức |
|---|---|---|
| Manage worksheets & workbooks | Import text/CSV (Get Data) | ✔ `externalData`, `rangeStat`, `tableProperty` |
|  | Search data, Find & Replace | ✔ `cellValue`, `rangeStat/notContains` |
|  | Named range / hyperlink / notes | ✔ `definedName`, `cellProperty/hyperlink`, `comment` |
|  | Page setup, rows/cols size, header/footer, print area/titles | ✔ `pageSetup`, `sheetProperty` |
|  | Freeze panes, window views, properties, show formulas | ✔ `sheetProperty`, `workbookProperty` |
|  | Save/Export (PDF, CSV...) | ✔ `fileExists` (lưu ý: *Save As* đổi tên workbook đang mở; ưu tiên dạng Export) |
|  | Inspect workbook, Accessibility checker, tùy biến QAT | ◐ qua thuộc tính/alt text; ✘ QAT/thao tác thuần giao diện |
| Manage data in cells & ranges | Paste special, AutoFill, Flash Fill, insert/delete rows | ◐ `cellValue`, `cellProperty/hasFormula`, `rangeStat` |
|  | Merge, alignment, indent, wrap, rotation, number format, cell styles, borders, format painter | ✔ `mergedRange`, `cellProperty` |
|  | Sparklines, outline/group, subtotal, conditional formatting | ✔ `sparkline`, `sheetProperty/rowOutline`, `conditionalFormat`, `formulaUses(SUBTOTAL)` |
| Manage tables | Create/style table, rows/columns, total row, banded, convert to range | ✔ `tableExists`, `tableProperty` |
|  | Sort/filter table | ✔ `tableProperty/sort|filter`, `rangeStat/sortedMulti|visibleRows` |
| Formulas & functions | Relative/absolute/mixed/3D references, named ranges | ✔ `formulaUses` (token `$B$2`, `Sheet2!`) |
|  | SUM/AVERAGE/MIN/MAX/COUNT/COUNTA/COUNTBLANK, IF/SUMIF/COUNTIF..., RIGHT/LEFT/MID/UPPER/LOWER/LEN/CONCAT/TEXTJOIN | ✔ `formulaUses` + `cellValue` |
| Charts | Create, chart sheet, add series, switch row/col, elements, layouts, styles, alt text | ✔ `chartProperty` (layout = tổ hợp title/legend/labels; style = id style) |

**MO-211 (Expert)**
| Nhóm | Dạng bài | Mức |
|---|---|---|
| Workbook options & settings | Calculation options, iterative calc, protect sheet/ranges/structure, lock cells | ✔ `workbookProperty`, `sheetProperty`, `cellProperty/locked` |
|  | Reference other workbooks | ✔ `externalData/externalLink`, `formulaUses` |
|  | Comments & notes | ✔ `cellProperty/comment|threadedComment` |
|  | Macros (copy, enable), workbook versions | ✔ `macroProperty`, `drawingProperty` (cần mẫu .xlsm); ✘ enable macros/versions |
| Manage & format data | Flash Fill/Fill series, custom number formats, advanced conditional formatting, data validation, group/ungroup, subtotals, remove duplicates | ✔ `cellValue`, `cellProperty/numberFormat`, `conditionalFormat`, `dataValidation`, `sheetProperty`, `rangeStat/duplicateRows` |
| Advanced formulas & macros | IFS, SWITCH, XLOOKUP/INDEX-MATCH, dynamic arrays (SORT/UNIQUE/FILTER), date/time, LET | ✔ `formulaUses` (+`arrayFormula`) + `cellValue` |
|  | Goal Seek, Consolidate, Scenario Manager | ◐ `cellValue`; ✔ `sheetProperty/scenario` |
|  | Create/modify macros | ✔ `macroProperty/subExists|codeContains` (đọc mã nguồn VBA) |
| Advanced charts & tables | Combo, secondary axis, trendlines, waterfall/funnel/box & whisker/histogram/sunburst | ✔ `chartProperty` |
|  | PivotTable (fields, summary, grouping, calculated field, layout, slicer, timeline), PivotChart | ✔ `pivotProperty`, `chartProperty/pivotChart` |

Các phần ✘ là thao tác không để lại dấu vết kiểm tra được trong file (tùy biến giao diện Excel, bật macro, phiên bản) hoặc cần phân tích sâu hơn (nội dung VBA).

---------------------------------------------------------------------------------------------------

## 6. Kiểm thử

`Tests/CheckerSmoke`: sinh một file Excel thật có table, chart, conditional formatting, data validation, page setup, sparkline, pivot, kết nối dữ liệu...
rồi chấm ~170 check mẫu (cả chiều đúng lẫn chiều sai). Xem `Tests/CheckerSmoke/README.md`.

Lưu ý trung thực: các checker XML (sheet/page/workbook/table/chart/pivot/sparkline/...) đã được chạy thử trên file Excel sinh bởi thư viện openpyxl
(cùng chuẩn OOXML với Excel) và đạt toàn bộ. Từ v12 bộ chấm không còn dùng ClosedXML nên các checker ô (`cellValue`, `cellProperty`, `rangeStat`...) cũng chạy và được kiểm thử trong cùng bộ này; hành vi với file do chính Excel 365 lưu vẫn cần bạn xác nhận.
cần được xác nhận thêm trên máy bạn bằng bộ kiểm thử trên. Khi thấy một check chấm sai dù làm đúng, hãy dùng *Chấm thử trên file…* trong Exam Builder để xem thông điệp chi tiết.

---------------------------------------------------------------------------------------------------

## 7. Hạn chế đã biết

- Chỉ chạy trên **Windows + Excel desktop** (không chạy được Excel Online/Mac).
- Task *Save As* sang định dạng khác (csv, pdf bằng Save As) làm workbook đang mở đổi tên; hãy dùng *Export* và kiểm tra bằng `fileExists`.
- Test mode khóa **kết quả** chấm và các nút điều khiển; chưa chặn bạn gõ tiếp trong sheet.
- Workbook tự dựng từ JSON tạo được chart, conditional formatting, data validation, note, hyperlink, ảnh, thiết lập in... (mục 4c) nhưng **chưa** tạo được PivotTable, slicer, sparkline, shape, Power Query, macro: làm các thứ đó trong Excel, lưu `.xlsx`/`.xlsm` làm file mẫu rồi dùng *Dùng workbook đang mở*. Chart/XML do chương trình tự ghi đã được kiểm tra bằng bộ chấm của chính nó và openpyxl, nhưng nếu Excel báo "repair" khi mở một workbook sinh ra, hãy gửi file đó để mình sửa.
- Chấm **bằng ảnh** (`imageMatch`) so sánh ảnh thu nhỏ 48x48, nên chỉ phân biệt được khác biệt lớn (màu, kiểu, bố cục), không thay cho chấm cấu trúc; cần Excel dựng ảnh nên *Chấm thử trên file* và *Kiểm định đề* bỏ qua loại check này. **Công thức DAX** nằm trong dữ liệu nhị phân của model nên chưa đọc được (chỉ biết tên measure/bảng khi có PivotTable dùng); **3D Maps** chưa có checker riêng (dùng `packagePart` kiểm tra có thành phần tour).
- Đọc VBA chỉ để chấm tên thủ tục/mã nguồn, không chạy macro.
- Chủ đề màu "Tự động" dựa vào registry Office/Windows; nếu nhận sai, chọn tay bằng nút đổi màu.
- Phím tắt toàn cục dùng `Application.OnKey` của Excel; nếu trùng phím tắt khác thì đổi trong `AddIn/AddIn.cs` (lớp `PracticeCommands`).

---------------------------------------------------------------------------------------------------

## 8. Đề xuất nâng cấp tiếp theo

**Đã có trong bản này:** chấm bằng ảnh (`imageMatch`), đọc Power Query M và Data Model (measure/bảng), tạo đề từ file Excel có sẵn, kiểm định đề (file mẫu vs file đáp án), khôi phục bài dở, nhóm kỹ năng + báo cáo theo nhóm, ôn theo chủ đề (Leitner), gợi ý nhiều mức + Show me how, bảng tiến bộ, xuất báo cáo HTML/Excel/PDF, phím tắt + thu gọn, đa ngôn ngữ, đọc VBA, anyOf/allOf, sinh check bằng so sánh, trình soạn dữ liệu dạng lưới, workbook đang mở làm file mẫu, thêm checker hình/form control/dynamic named range/timeline.

**Còn lại / ý tưởng mới**
1. **Chấm ảnh nâng cao:** so sánh theo cấu trúc (SSIM, phát hiện cạnh) và ngưỡng riêng cho từng loại.
2. **Ghi log thao tác thời gian thực** (sự kiện Excel: SheetChange, BeforeSave...) để phát hiện mở file ngoài, sửa task đã khóa; khóa thật project đã chấm ở Test mode (đóng/chuyển chỉ đọc).
3. **Giải mã model Power Pivot** (XPress9/ABF) để đọc công thức DAX và quan hệ giữa bảng; checker cho 3D Maps.
4. **Hoàn thiện LMS:** tự cập nhật add-in, báo khi bài giao có phiên bản mới, đăng nhập SSO sẵn có, bảng xếp hạng lớp trong add-in theo thời gian thực. (Phần giao bài, ký, nộp, thu kết quả CSV đã có ở mục 0b.)
5. **Nhập đề từ CSV/Excel:** đã có (mục 0b); còn có thể bổ sung nhập cả dữ liệu workbook từ các sheet khác của file Excel.
6. **Mở rộng Word/PowerPoint:** dùng chung Engine/Grader (OpenXML), add-in riêng cho từng ứng dụng.
7. **Trình cài đặt** (MSIX/ClickOnce), ký số, tự cập nhật; kiểm thử trên Excel 32-bit và Office LTSC.
8. **CI + bộ kiểm thử:** chạy `Tests/CheckerSmoke` tự động trên mỗi thay đổi, bổ sung file mẫu do chính Excel 365 lưu.
9. **Trình soạn workbook nâng cao:** style, độ rộng cột, merge, table, conditional formatting, data validation ngay trong lưới (hiện lưới chỉ soạn dữ liệu).
10. **Phân tích điểm yếu thông minh:** gợi ý lộ trình ôn dựa trên lịch sử, dự đoán điểm thi thật, nhắc ôn hằng ngày.

---------------------------------------------------------------------------------------------------

## 9. Hệ thống Web LMS & Thi đấu Realtime (GĐ1 → GĐ6)

### 9.1. Kiến trúc tổng thể & cấu trúc thư mục

Hệ thống dùng chung **một lõi dữ liệu** và **một lõi chấm điểm OOXML (`ExamEngine.Core` / `excelpractice-cli`)**, giữ nguyên hoàn toàn các tính năng Practice / Test / Bài tập cũ:

| Thành phần | Thư mục / File chính | Công nghệ & Vai trò |
|---|---|---|
| **Core & CLI Grader** | `Core/`, `Tools/GradeCli/Program.cs` | C# `.NET 8.0` (0 NuGet phụ thuộc). Chạy đa nền tảng Windows/Linux không cần Excel. Có thêm lệnh `grade-task` (chấm 1 câu thực hành Live Game trả tiêu chí từng phần) và `grade --json` (trả thêm chi tiết từng task). `Core/LmsExamClient.cs` & `Core/LiveClient.cs` kết nối HTTP/WebSocket. |
| **Excel Add-in** | `AddIn/` (`AddIn.cs`, `ExamPane.cs`, `Session.cs`, `LmsFlow.cs`, `LiveSession.cs`, `LivePaneControl.cs`) | Excel-DNA `.xll` + WinForms trên **Windows Excel Desktop**. Bổ sung thu thập Họ tên + MSSV + theo dõi mất focus + đẩy kết quả về server ở chế độ **Test (Thi)**, và chế độ **Thi đấu (PIN)** dock phải `370px`. |
| **Backend & WebSocket** | `Tools/LmsServer/` (`server.py`, `db.py`, `migrate.py`, `storage.py`, `auth.py`, `lms_routes.py`, `live_engine.py`, `live_routes.py`, `live_analytics.py`, `scoring.py`, `quiz_grader.py`, `game_modes/`) | Python **FastAPI + Uvicorn WebSockets**. Hỗ trợ SQLite (local) / PostgreSQL (production), lưu file Local / S3-compatible (`boto3`), gọi `excelpractice-cli` chấm bài thực hành trên server. |
| **Web LMS & Arena** | `Web/` (`src/pages/*`, `src/components/*`, `src/api/*`, `src/utils/sound.ts`) | React 18 + Vite + TypeScript. Deploy tĩnh lên **Vercel**, tự đánh thức server Render qua `/healthz`, auto-reconnect WebSocket. |
| **Installer & Deploy** | `Installer/`, `Tools/LmsServer/Dockerfile`, `render.yaml`, `Web/vercel.json`, `DEPLOY_AND_INSTALL.md` | Đóng gói `.zip` 1-click cho học viên (`Install.cmd`), Blueprint Render Docker + Postgres và Vercel SPA. |

---

### 9.2. Tổng hợp tính năng theo từng giai đoạn (GĐ1 → GĐ6)

#### GĐ1 — Nền tảng LMS & 4 chế độ hoạt động
- **Migration DB có thể rollback** (`Tools/LmsServer/migrations/001..003`): bảng `users`, `classes`, `class_students`, `questions`, `exam_sets`, `exam_set_items`, `assignment_configs`, `exam_sessions`, `audit_logs`, `rooms`, `room_players`, `room_answers`, `student_profiles`.
- **Phân quyền & Cô lập dữ liệu:** `admin` (toàn quyền), `teacher` (chỉ xem/sửa lớp, câu hỏi, bộ đề, kết quả của mình), `student` (đăng nhập nhẹ bằng `Mã lớp + MSSV` đối chiếu với danh sách CSV của lớp, hoặc chơi nhanh Thi đấu bằng PIN không cần tài khoản).
- **Quản lý lớp & Import CSV:** hỗ trợ file/văn bản CSV có UTF-8 BOM, tự nhận diện tiêu đề tiếng Việt/Anh (`Họ tên`, `Họ và tên`, `MSSV`, `Mã sinh viên`, `Email`, `full_name`, `student_code`).
- **Ngân hàng câu hỏi & Bộ đề:** hỗ trợ 6 loại câu (`mcq_single`, `mcq_multi`, `true_false`, `short_text`, `order`, `excel_task`), gắn thẻ chủ đề (`topicTag`), độ khó (`easy|medium|hard`), và **Import trực tiếp đề JSON có sẵn** (`AddIn/Exams/*.json`) thành câu thực hành trong ngân hàng.
- **4 chế độ hoạt động:**
  1. **Luyện tập (Practice):** chạy local như cũ, có gợi ý, lời giải, làm lại không giới hạn, không gửi điểm về admin.
  2. **Bài tập (Assignment):** giao cho lớp, có hạn nộp, cấu hình số lần nộp & quy tắc lấy điểm (`highest` / `latest` / `average`).
  3. **Thi (Exam / Test):** bắt buộc nhập **Họ tên + MSSV** trước khi vào; đồng hồ lấy từ server khi online (giữ fallback offline nếu mất mạng); khi nộp tự đóng gói `.zip` + điểm từng câu + số lần mất focus (>3s ra khỏi cửa sổ Excel) gửi về `/api/lms/exams/submit`; chặn nộp trùng (`409`/`403`); giáo viên xem/lọc/xuất CSV.
  4. **Thi đấu (Live Game):** mô tả ở GĐ2–GĐ5 bên dưới.

#### GĐ2 — Engine Thi đấu Realtime & Công thức điểm
- **PIN 6 số duy nhất** cho mỗi phòng đang mở, chống dò PIN bằng `PinRateLimiter` (sai quá 8 lần/60s → HTTP `429`).
- **Chế độ Cổ điển (`classic`):** giáo viên điều khiển từng câu đồng bộ, tự khóa câu khi hết giờ hoặc khi tất cả người chơi đang hoạt động đã nộp, hiện đáp án & bảng xếp hạng sau mỗi câu.
- **5 loại Quiz chấm trên server** (`quiz_grader.py`): `mcq_single`, `mcq_multi` (có điểm từng phần), `true_false`, `short_text`, `order`. **Không gửi đáp án đúng xuống client trước khi câu bị khóa.**
- **Công thức tính điểm (`scoring.py`):**
  - Câu đúng: `basePoints × accuracy × speedMultiplier + streakBonus`.
  - Hệ số tốc độ giảm tuyến tính theo thời gian trả lời (mặc định từ `100%` xuống `50%`; câu thực hành giảm nhẹ hơn từ `100%` xuống `80%`).
  - Chuỗi đúng liên tiếp (`streak`): cộng thưởng tăng dần (`+streakStep` từ câu đúng thứ 2, có trần `streakCap`); sai hoặc hết giờ chưa nộp tính `0` và reset streak về `0`.
  - **3 Preset cấu hình lưu DB theo phòng:** `classic` (Cổ điển), `fair` (Công bằng — ít phụ thuộc tốc độ), `speed` (Tốc độ cao). Hòa điểm xếp theo tổng thời gian trả lời ngắn hơn.

#### GĐ3 — Tích hợp Excel Add-in
- Nút **Thi đấu (PIN)** ngay trên Ribbon tab **Practice** và màn hình chính `ExamPane` → dock khung đề sang **bên phải rộng `370px`** (`LivePaneControl`).
- Nhập PIN 6 số ngay trong Excel (tự yêu cầu Họ tên + MSSV nếu phòng bật **Thi chính thức**).
- **1 Workbook cho cả trận:** nếu bộ đề có câu `excel_task`, server tự ghép workbook mẫu `.xlsx` (qua `excelpractice-cli build-spec`) hoặc nhận file giáo viên upload; Add-in tự tải về `%LOCALAPPDATA%\ExcelPractice\live\`, mở trong Excel và tự `Activate()` đúng worksheet của câu đang làm.
- Nộp câu thực hành: Add-in chụp bản sao an toàn `wb.SaveCopyAs(tmp)` (kể cả phần chưa bấm `Ctrl+S`), upload lên `/api/live/rooms/{id}/answer-practical`, server chạy `excelpractice-cli grade-task` trả điểm chính thức và số tiêu chí đạt (`criteriaPassed / criteriaTotal`).
- Đồng hồ đếm ngược đồng bộ `serverNow` qua WebSocket `ping`/`pong`; mất mạng lúc nộp giữ nguyên file snapshot để bấm **Thử gửi lại**.

#### GĐ4 — 5 chế độ chơi cắm thêm qua interface `GameMode`
1. `classic`: Cổ điển (đồng bộ theo giáo viên).
2. `self_paced`: Tự chọn nhịp kiểu Quizizz (mỗi học sinh tự đi qua từng câu theo tốc độ riêng trong khung giờ chung).
3. `team_pk`: PK Đồng đội (2–4 đội tự cân bằng hoặc giáo viên chia, tính điểm `avg` hoặc `sum`, có thanh đối đầu).
4. `pvp_1v1`: PvP 1v1 đối kháng (ghép cặp tự động/thủ công, đấu loại trực tiếp nhiều vòng `pvp-next-round`).
5. `race`: Đua tiến độ kiểu Blooket (trả lời đúng giúp avatar tiến lên đích theo `%`).
6. `survival`: Sinh tồn (sau mỗi câu tự động loại `eliminatePerRound` người sai/chậm nhất sang chế độ khán giả đến khi còn 1 người thắng).

#### GĐ5 — Avatar mở khóa, Âm thanh, Hiệu ứng, Huy hiệu, Báo cáo & Chống gian lận
- **Avatar tùy chỉnh & mở khóa (`student_profiles`):** nhân vật (`🦉`, `🦊`, `🐱`, `🐼`, `🚀`, `⭐`), màu nền, phụ kiện (`🕶️`, `🎓`, `🎧`, `🦸`, `👑`), biểu cảm (`😊`, `🧐`, `😎`, `🤩`). Mở khóa theo điểm tích lũy / số trận / streak / vô địch Top 1; server chặn `403` nếu cố gửi vật phẩm chưa mở khóa.
- **Âm thanh tổng hợp Web Audio API (`Web/src/utils/sound.ts`):** nhạc chờ, âm đúng/sai, tick 5 giây cuối, fanfare chiến thắng — 100% nguyên bản, có nút bật/tắt 🔊/🔇.
- **Hiệu ứng & Tiếp cận:** card người chơi bay vào phòng chờ (`popIn`), pháo giấy `<canvas>` + bục **Top 3**, thông báo vượt hạng, nút đáp án kết hợp **màu + hình khối (`▲ ◆ ● ■`)**, nút đổi cỡ chữ `AA (SM/MD/LG)` và chế độ Sáng/Tối.
- **Huy hiệu sau trận:** `👑 Quán quân`, `⚡ Nhanh nhất`, `🔥 Chuỗi dài nhất`, `🎯 Chính xác nhất`.
- **Báo cáo giáo viên & Xuất CSV:** thống kê tỉ lệ đúng và thời gian trung bình từng câu (từ khó đến dễ), lịch sử audit bất thường, xuất CSV UTF-8 BOM.
- **Chống gian lận nâng cao:** `UNIQUE(room_id, player_id, question_index)` chống nộp trùng, rate limit spam nộp bài (`429`), kiểm tra chữ ký ZIP/OOXML và worksheet mục tiêu của `.xlsx` trước khi chấm (`verify_xlsx_workbook`), không gửi đáp án trước khi khóa câu, token phòng ngắn hạn.

#### GĐ6 — Triển khai Production & Kiểm thử tải
- **Docker đa tầng Render** (`Tools/LmsServer/Dockerfile`) + `render.yaml` + **Vercel** (`Web/vercel.json`) + `wakeServerWithRetry` đánh thức Render gói Free.
- **Kiểm thử tải 40 người chơi đồng thời** (`Tools/LmsServer/tests/load_test.py`) qua HTTP + WebSocket thật.

---

### 9.3. Yêu cầu môi trường & Biến môi trường

- **Backend & Grader:** Python `3.11+`, `.NET 8.0 SDK` (chạy `excelpractice-cli` và build Add-in).
- **Web Frontend:** Node.js `18+` (đã kiểm chứng với Node `v22.18.0`, npm `10.9.3`).
- **Excel Add-in:** Windows 10/11 + Excel Desktop 64-bit (Excel 365 / 2016+).
- **Lưu ý build .NET trên VS Code:** repo đã có sẵn [Directory.Build.targets](Directory.Build.targets) ở thư mục gốc để tránh lỗi `MSB4062` khi C# Dev Kit inject `EnableProjectDataOnBuild=true` trên .NET 8 SDK.

**Biến môi trường Backend** (mẫu đầy đủ tại [Tools/LmsServer/.env.example](Tools/LmsServer/.env.example) — **không hard-code secret**):

| Biến | Bắt buộc | Mô tả / Ví dụ |
|---|---|---|
| `JWT_SECRET` | Có (Prod) | Chuỗi bí mật ≥ 32 ký tự để ký JWT đăng nhập & token phòng |
| `ADMIN_TOKEN` | Tùy chọn | Token bearer tương thích API quản trị cũ / CLI |
| `BOOTSTRAP_ADMIN_USER` / `BOOTSTRAP_ADMIN_PASS` | Khuyến nghị | Tài khoản admin khởi tạo tự động lần đầu nếu chưa có trong DB |
| `EXPRACTICE_CLI` | Có (để chấm thực hành) | Lệnh chạy CLI, vd: `dotnet D:\Downloads\ExcelPractice\Tools\GradeCli\bin\Release\net8.0\excelpractice-cli.dll` |
| `LMS_DATA` | Tùy chọn | Thư mục lưu SQLite & storage local (mặc định `./data`) |
| `DATABASE_URL` | Prod | Chuỗi PostgreSQL (`postgresql://...`). Để trống sẽ dùng SQLite |
| `STORAGE_BACKEND` | Tùy chọn | `local` (dev) hoặc `s3` (Cloudflare R2 / AWS S3 với `S3_BUCKET`, `S3_ENDPOINT_URL`, `S3_ACCESS_KEY_ID`, `S3_SECRET_ACCESS_KEY`) |
| `CORS_ORIGINS` | Có | Danh sách origin được phép, vd `https://app.vercel.app,http://localhost:5173` |
| `ENABLE_LMS_V2` / `ENABLE_LIVE_GAME` | Tùy chọn | Feature flag `true` / `false` (mặc định `true`) |

**Biến môi trường Web (`Web/.env`, mẫu [Web/.env.example](Web/.env.example)):**
```env
VITE_API_BASE=http://localhost:8000
```

---

### 9.4. Hướng dẫn cài đặt & chạy Local bằng Terminal

#### Bước 1: Build lõi Grader CLI & Excel Add-in
```powershell
cd D:\Downloads\ExcelPractice

# 1) Build excelpractice-cli (Release) để Backend gọi chấm bài thực hành
dotnet build Tools\GradeCli\ExcelPractice.Cli.csproj -c Release

# 2) Build Excel Add-in (.xll cho Windows Excel)
dotnet build AddIn\ExcelPractice.AddIn.csproj
```

#### Bước 2: Cài đặt & chạy Backend FastAPI + WebSocket
```powershell
cd D:\Downloads\ExcelPractice\Tools\LmsServer
pip install -r requirements.txt

# Thiết lập biến môi trường (PowerShell)
$env:JWT_SECRET = "dev-secret-change-in-production-32-chars"
$env:ADMIN_TOKEN = "adm-dev-token"
$env:BOOTSTRAP_ADMIN_USER = "admin"
$env:BOOTSTRAP_ADMIN_PASS = "admin123"
$env:EXPRACTICE_CLI = "dotnet D:\Downloads\ExcelPractice\Tools\GradeCli\bin\Release\net8.0\excelpractice-cli.dll"
$env:CORS_ORIGINS = "http://localhost:5173,http://127.0.0.1:5173,http://localhost:8000"

# (Tùy chọn) Kiểm tra / chạy / rollback migration DB thủ công:
python migrate.py status
python migrate.py upgrade
# Rollback 1 bước nếu cần: python migrate.py downgrade --steps 1

# Khởi động server (mặc định cổng 8000)
uvicorn server:app --host 0.0.0.0 --port 8000 --reload
```
Kiểm tra nhanh tại `http://localhost:8000/healthz` → trả về `{"ok": true, "serverNow": "..."}`.

#### Bước 3: Cài đặt & chạy Web LMS (`Web/`)
Mở terminal thứ 2:
```powershell
cd D:\Downloads\ExcelPractice\Web
npm install
npm run dev
```
Mở trình duyệt tại `http://localhost:5173`. (Build production: `npm run build` → tạo thư mục `Web/dist/`).

#### Bước 4: Nạp Add-in vào Excel Desktop (Sideload thử nghiệm)
1. Mở Excel Desktop trên Windows, hoặc mở trực tiếp file:
   `D:\Downloads\ExcelPractice\AddIn\bin\Debug\net8.0-windows\ExcelPractice.AddIn-AddIn64.xll`
2. Trên thanh Ribbon xuất hiện tab **Practice** với 3 nút: **Bắt đầu bài thi**, **Hiện/ẩn khung đề**, **Thi đấu (PIN)**.
3. Để chế độ **Test (Thi)** tự gửi kết quả về server local, 
 hình địa chỉ LMS một lần qua nút **Bài tập từ LMS…** (nhập `http://localhost:8000`) hoặc ghi vào `%LOCALAPPDATA%\ExcelPractice\settings.json` trường `"lmsUrl": "http://localhost:8000"`.

---

### 9.5. Hướng dẫn thao tác từng vai trò

#### A. Giáo viên / Admin (trên Web LMS `http://localhost:5173`)
1. **Đăng nhập:** bấm tab **Đăng nhập LMS** → nhập `BOOTSTRAP_ADMIN_USER` / `BOOTSTRAP_ADMIN_PASS` (vd `admin` / `admin123`).
2. **Tạo lớp & Import học sinh từ CSV:**
   - Vào tab **Lớp & Học sinh** → nhập Mã lớp (vd `MOS210-A1`) + Tên lớp → **Tạo lớp**.
   - Chọn **Danh sách** → upload file `.csv` hoặc dán CSV (vd `Họ tên,MSSV,Email\nNguyễn Văn An,SV001,an@edu.vn`) → **Import CSV**.
3. **Quản lý Ngân hàng câu hỏi & Bộ đề:**
   - Vào tab **Ngân hàng câu hỏi**: tạo câu Quiz (`mcq_single`, `mcq_multi`, `true_false`, `short_text`, `order`), hoặc dùng mục **Import nhanh từ đề JSON có sẵn** để nạp các file trong `AddIn/Exams/*.json` (như `buoi1-nhap-lieu-mini.json`) thành câu `excel_task`.
   - Vào tab **Bộ đề**: đặt tên, chọn chế độ (`Bài tập` / `Thi nghiêm túc` / `Luyện tập` / `Thi đấu Live Game`), tick chọn câu hỏi → **Lưu bộ đề**.
4. **Tổ chức trận Thi đấu Live Game:**
   - Vào tab **Tổ chức Thi đấu** → chọn bộ đề, chọn 1 trong 6 chế độ (`Cổ điển`, `Tự chọn nhịp`, `PK Đồng đội`, `PvP 1v1`, `Đua tiến độ`, `Sinh tồn`), chọn Preset điểm (`Cổ điển` / `Công bằng` / `Tốc độ cao`), bật **Thi chính thức** nếu muốn thu Họ tên + MSSV → **Tạo phòng & Lấy mã PIN**.
   - Chiếu **Mã PIN 6 số** lên màn hình. Bật **🎵 Bật nhạc chờ** nếu muốn.
   - Bấm **Bắt đầu trận đấu ▶**; theo dõi số người đã nộp, bấm **Khóa câu hiện tại** / **Câu tiếp theo ▶** (hoặc **Chốt vòng PvP & Ghép vòng mới** ở chế độ PvP 1v1).
   - Cuối trận xem bục **Top 3**, huy hiệu, bấm **Xem báo cáo & thống kê câu hỏi** hoặc **Xuất CSV (Excel)**.
5. **Xem kết quả chế độ Thi (Exam):**
   - Vào tab **Kết quả Thi** → lọc theo Lớp / Đề / MSSV / `Chỉ bài có cảnh báo` → bấm **Chi tiết** để xem điểm từng câu & số lần mất focus, hoặc **Xuất CSV (Excel)**.

#### B. Học sinh
1. **Chơi Thi đấu trên Web (cho đề Quiz):**
   - Mở `http://localhost:5173` (mặc định ở tab **Thi đấu (Nhập PIN)**, không cần đăng nhập) → nhập PIN 6 số, Nickname, tùy chỉnh Avatar (nhân vật, phụ kiện, biểu cảm, màu) → **Vào phòng ngay!**.
   - Chọn đáp án (`▲ ◆ ● ■`) trước khi đồng hồ đếm ngược hết giờ. Nếu lỡ F5 hoặc rớt mạng, mở lại trang sẽ tự khôi phục đúng câu đang thi.
2. **Chơi Thi đấu trong Excel Add-in (cho đề có cả Quiz + Thực hành Excel):**
   - Mở Excel → tab **Practice** → bấm **Thi đấu (PIN)** (khung panel dock bên phải rộng ~370px).
   - Nhập Server URL (`http://localhost:8000` hoặc URL Render), PIN 6 số, Nickname, Avatar → **Vào phòng ▶**.
   - Nếu trận có câu thực hành Excel, Add-in tự tải workbook chung của trận và mở đúng worksheet cần làm. Học sinh thao tác trực tiếp trên Excel rồi bấm **Nộp bài thực hành (Chấm Server) ▶** (Add-in tự chụp bản sao ngay cả khi chưa Ctrl+S; nếu rớt mạng lúc nộp, bấm **Thử gửi lại bài thực hành**).
3. **Làm chế độ Thi (Exam) trong Add-in:**
   - Tab **Practice** → **Bắt đầu bài thi** → chọn đề → chọn **Test (thi thử)** → bấm **Bắt đầu bài thi**.
   - Hộp thoại bắt buộc nhập **Họ tên + MSSV** (+ Lớp). Nếu có kết nối LMS, đồng hồ sẽ đồng bộ theo server và khi bấm **Finish Exam**, kết quả + điểm từng câu + cảnh báo mất focus + file `.zip` tự gửi về trang **Kết quả Thi** của giáo viên (lưu dự phòng ở `%LOCALAPPDATA%\ExcelPractice\PendingExamSubmissions` nếu mất mạng).

---

### 9.6. Đóng gói gửi học viên & Triển khai Production (Render + Vercel)

1. **Đóng gói bộ cài cho học viên (trỏ sẵn về server production):**
   ```powershell
   powershell -ExecutionPolicy Bypass -File Installer\Build-Release.ps1 -ServerUrl "https://<your-render-service>.onrender.com"
   ```
   Gửi `Release\ExcelPractice-Student.zip` cho học viên → giải nén → bấm đúp `Install.cmd`.
2. **Deploy Backend lên Render & Frontend lên Vercel:** xem hướng dẫn chi tiết từng bước ngay bên dưới ở **[Mục 10](#10-hướng-dẫn-triển-khai-production-chi-tiết-từng-bước)** (hoặc bản tóm tắt tại [DEPLOY_AND_INSTALL.md](DEPLOY_AND_INSTALL.md)), sử dụng [Tools/LmsServer/Dockerfile](Tools/LmsServer/Dockerfile), [render.yaml](render.yaml) và [Web/vercel.json](Web/vercel.json).

---

### 9.7. Chạy toàn bộ bộ kiểm thử tự động & Kiểm thử tải (30–50 người chơi)

```powershell
# 1) Bộ 179 check OOXML/Grader
cd D:\Downloads\ExcelPractice\Tests\CheckerSmoke
dotnet run

# 2) Bộ test hợp đồng LMS cũ
cd D:\Downloads\ExcelPractice
$env:EXPRACTICE_CLI = "dotnet D:\Downloads\ExcelPractice\Tools\GradeCli\bin\Release\net8.0\excelpractice-cli.dll"
python Tools\LmsServer\test_server.py

# 3) Toàn bộ unit + integration test GĐ1 -> GĐ5 (10 test cases)
pytest Tools\LmsServer\tests -v

# 4) Kiểm thử tải đồng thời 40 người chơi giả lập (REST + WebSocket thật + reconnect)
python Tools\LmsServer\tests\load_test.py --players 40 --questions 4

# 5) Kiểm tra build TypeScript + Vite của Web
cd D:\Downloads\ExcelPractice\Web
npm run build
```

---

### 9.8. Lưu ý quan trọng & Xử lý tình huống
- **Mất mạng giữa chừng:** Web (`LiveWsClient`) và Add-in (`LiveWsBridge`) tự reconnect exponential backoff (`1s → 8s`) và nhận snapshot `room_state` mới nhất; trên Web dùng `sessionStorage`, trên Add-in dùng `live_session.json` để khôi phục nếu tải lại trang/Excel.
- **Nộp trùng / nộp sau giờ:** bị chặn ở DB (`UNIQUE(room_id, player_id, question_index)`) và kiểm tra đồng hồ server (`409` / `403`).
- **Người chơi vào muộn:** nếu giáo viên bật *Cho phép vào muộn*, nhập PIN giữa trận sẽ vào thẳng câu hiện tại và đồng bộ đúng giây còn lại.
- **Giáo viên rớt kết nối:** trạng thái phòng lưu trong DB nên giáo viên tải lại trang vẫn giữ nguyên phòng đang điều khiển qua `hostToken` / JWT.
- **Giới hạn nền tảng Add-in:** Excel-DNA `.xll` chỉ chạy trên **Windows Excel Desktop** (không chạy trên macOS / Excel Online).
- **Proxy môi trường khi test local:** nếu máy có biến môi trường `HTTP_PROXY` / `HTTPS_PROXY`, [load_test.py](Tools/LmsServer/tests/load_test.py) đã tự bypass proxy cho `127.0.0.1` (`trust_env=False`).

===================================================================================================

## 10. HƯỚNG DẪN TRIỂN KHAI PRODUCTION CHI TIẾT (TỪNG BƯỚC)

Mục này hướng dẫn đầy đủ từ **chuẩn bị hạ tầng → deploy Backend (Render) → deploy Web (Vercel) → đóng gói Add-in cho học viên → kích hoạt và vận hành toàn bộ tính năng LMS & Thi đấu trên môi trường thật**.

### Sơ đồ kết nối Production
```text
[Học viên: Excel Desktop + Add-in .xll]  ──HTTPS (REST + WSS)──┐
                                                                ▼
[Giáo viên / Học sinh: Trình duyệt] ──HTTPS──► [Vercel: Web React/Vite]
                                                │
                                                └──REST + WebSocket (WSS)──► [Render Docker: FastAPI + .NET 8 excelpractice-cli]
                                                                               ├──► [PostgreSQL (Render / Neon)]
                                                                               └──► [Object Storage S3 / Cloudflare R2]
```

---

### Bước 0: Chuẩn bị tài khoản & Secret (làm trước 1 lần)

1. **Đẩy toàn bộ mã nguồn lên GitHub** (private hoặc public repo).
2. **Tạo Object Storage (bắt buộc trên Render để không mất file khi restart/redeploy):**
   - Khuyến nghị **Cloudflare R2** (miễn phí 10GB, không tính phí egress) hoặc AWS S3 / Backblaze B2.
   - Tạo Bucket tên ví dụ `excelpractice-storage`.
   - Tạo API Token có quyền **Object Read & Write** trên bucket đó và lưu lại 4 thông tin:
     - `S3_BUCKET`: `excelpractice-storage`
     - `S3_ENDPOINT_URL`: `https://<ACCOUNT_ID>.r2.cloudflarestorage.com` (với AWS S3 để trống)
     - `S3_ACCESS_KEY_ID`: `<Access Key>`
     - `S3_SECRET_ACCESS_KEY`: `<Secret Key>`
     - `S3_REGION`: `auto` (với R2) hoặc region AWS (vd `ap-southeast-1`)
3. **Tạo PostgreSQL Managed (bắt buộc để lưu bền vững tài khoản, lớp, câu hỏi, điểm thi, hồ sơ avatar):**
   - Có thể dùng **Render Postgres** (tự tạo khi dùng `render.yaml`) hoặc **Neon.tech** (miễn phí, không hết hạn sau 90 ngày như Render Postgres Free).
   - Lưu lại chuỗi kết nối `DATABASE_URL` dạng `postgresql://user:password@host:5432/dbname?sslmode=require`.
4. **Sinh chuỗi bí mật ngẫu nhiên (không bao giờ dùng chuỗi mặc định):**
   Chạy lệnh PowerShell sau để lấy 2 chuỗi cho `JWT_SECRET` và `ADMIN_TOKEN`:
   ```powershell
   python -c "import secrets; print('JWT_SECRET=' + secrets.token_urlsafe(48)); print('ADMIN_TOKEN=' + secrets.token_urlsafe(32))"
   ```

---

### Bước 1: Deploy Backend + WebSocket + Grader CLI lên Render

Hệ thống dùng [Tools/LmsServer/Dockerfile](Tools/LmsServer/Dockerfile) (multi-stage build): tự biên dịch `excelpractice-cli` (.NET 8) và chạy chung với FastAPI/Uvicorn trên Linux mà không cần cài Excel trên server.

#### Cách A — Tự động bằng Blueprint (`render.yaml`)
1. Vào [Render Dashboard](https://dashboard.render.com) → **New +** → **Blueprint**.
2. Chọn repo GitHub của bạn (Render tự đọc file [render.yaml](render.yaml) ở thư mục gốc).
3. Nhập các biến môi trường đang để `sync: false` và bấm **Apply**.

#### Cách B — Tạo thủ công Web Service (nếu dùng Neon Postgres ngoài)
1. Render Dashboard → **New +** → **Web Service** → chọn repo GitHub.
2. Điền thông số build:
   - **Name:** `excelpractice-lms-api`
   - **Language / Runtime:** `Docker`
   - **Root Directory:** để trống (hoặc `.`) — *quan trọng vì Dockerfile cần đọc cả `Core/` và `Tools/`*
   - **Dockerfile Path:** `Tools/LmsServer/Dockerfile`
   - **Instance Type:** `Free` (hoặc `Starter` nếu thi thật đông người không muốn bị ngủ sau 15 phút)
   - **Health Check Path:** `/healthz`
3. Vào mục **Environment** → thêm đủ các biến sau:

   | Key | Giá trị mẫu / Ghi chú |
   |---|---|
   | `JWT_SECRET` | Chuỗi 48+ ký tự vừa sinh ở Bước 0 |
   | `ADMIN_TOKEN` | Token quản trị vừa sinh ở Bước 0 (dùng cho CLI / script) |
   | `BOOTSTRAP_ADMIN_USER` | `admin` (hoặc tên đăng nhập admin bạn muốn) |
   | `BOOTSTRAP_ADMIN_PASS` | Mật khẩu mạnh cho admin lần đầu (sau khi đăng nhập xong có thể giữ hoặc xóa biến này) |
   | `DATABASE_URL` | Chuỗi `postgresql://...` từ Neon hoặc Render Postgres |
   | `STORAGE_BACKEND` | `s3` |
   | `S3_BUCKET` | Tên bucket R2/S3 |
   | `S3_ENDPOINT_URL` | `https://<ACCOUNT_ID>.r2.cloudflarestorage.com` |
   | `S3_ACCESS_KEY_ID` | Access Key của R2/S3 |
   | `S3_SECRET_ACCESS_KEY` | Secret Key của R2/S3 |
   | `S3_REGION` | `auto` |
   | `CORS_ORIGINS` | Tạm đặt `*` hoặc `http://localhost:5173`; **sau Bước 2 nhớ đổi lại đúng domain Vercel!** |
   | `ENABLE_LMS_V2` | `true` |
   | `ENABLE_LIVE_GAME` | `true` |

   *(Lưu ý: biến `EXPRACTICE_CLI="dotnet /app/cli/excelpractice-cli.dll"` đã được cấu hình sẵn bên trong `Dockerfile`, không cần điền tay.)*

4. Bấm **Create Web Service** và chờ ~3–5 phút để Docker build xong.
5. **Kiểm tra sau khi deploy Render:**
   - Mở `https://<ten-service>.onrender.com/healthz` → phải trả `{"ok": true, "serverNow": "..."}`.
   - Kiểm tra **Logs** trên Render xem có dòng `Uvicorn running on http://0.0.0.0:10000` (Render tự cấp biến `PORT`). Hệ thống đã tự chạy 3 file migration SQL (`001_lms_core`, `002_live_game`, `003_profiles_and_reports`) và tự tạo tài khoản `BOOTSTRAP_ADMIN_USER` khi khởi động.

---

### Bước 2: Deploy Web LMS + Đấu trường lên Vercel

1. Vào [Vercel Dashboard](https://vercel.com) → **Add New…** → **Project** → Import repo GitHub.
2. Cấu hình Build:
   - **Root Directory:** bấm *Edit* và chọn `Web`
   - **Framework Preset:** `Vite`
   - **Build Command:** `npm run build`
   - **Output Directory:** `dist`
3. Mở mục **Environment Variables**, thêm:
   - `VITE_API_BASE` = `https://<ten-service>.onrender.com` *(không có dấu `/` ở cuối)*
   *(File [Web/vercel.json](Web/vercel.json) đã cấu hình rewrite SPA `/(.*) -> /index.html` sẵn.)*
4. Bấm **Deploy** → nhận domain production dạng `https://excelpractice-lms.vercel.app`.
5. **BẮT BUỘC — Khóa CORS đúng domain trên Render:**
   - Quay lại **Render Dashboard → Environment** → sửa biến:
     `CORS_ORIGINS=https://excelpractice-lms.vercel.app,http://localhost:5173`
   - Bấm **Save Changes** (Render tự restart lại backend với CORS mới).
6. **Kiểm tra Web Production:**
   - Mở `https://excelpractice-lms.vercel.app`.
   - Nếu Render Free đang ngủ, góc trên bên trái sẽ hiện pill **`Đang đánh thức server Render (1..6)...`** và tự chuyển sang **`Server online`** sau khi backend thức dậy (`wakeServerWithRetry()`).

---

### Bước 3: Đóng gói & Cài đặt Excel Add-in trỏ thẳng Production

Add-in của dự án dùng **Excel-DNA (`.xll`) + WinForms** (chạy trên **Windows Excel 365/2016+ Desktop 64-bit**).

1. Trên máy Windows của giáo viên (đã cài `.NET 8 SDK`), chạy lệnh đóng gói kèm đúng URL Render vừa deploy:
   ```powershell
   cd D:\Downloads\ExcelPractice
   powershell -ExecutionPolicy Bypass -File Installer\Build-Release.ps1 -ServerUrl "https://<ten-service>.onrender.com"
   ```
   Lệnh này tự động:
   - Publish `AddIn` bản Release và gom thành 1 file `ExcelPractice.xll` đã pack.
   - Đóng gói sẵn toàn bộ bộ đề mẫu trong `AddIn/Exams/`.
   - Ghi URL server production vào `lms-server.txt`.
   - Xuất ra 2 thư mục:
     - `Release\ExcelPractice-Student.zip` → gửi cho học viên.
     - `Release\GradeCli\` → công cụ CLI dự phòng cho giáo viên chấm offline.

2. **Hướng dẫn phía học viên (chỉ làm 1 lần, không cần quyền Admin):**
   - Giải nén `ExcelPractice-Student.zip` vào một thư mục trên máy (vd `D:\ExcelPractice` hoặc `Downloads`).
   - Bấm đúp **`Install.cmd`** (script sẽ chép add-in vào `%LOCALAPPDATA%\ExcelPractice\App`, thêm vào **Trusted Locations** của Excel để không hiện cảnh báo bảo mật, đăng ký Excel tự nạp `.xll`, gắn giao thức `excelpractice://`, và ghi sẵn `"lmsUrl"` vào `%LOCALAPPDATA%\ExcelPractice\settings.json`).
   - Mở Excel → thấy tab **Practice** trên Ribbon với các nút **Bắt đầu bài thi**, **Hiện/ẩn khung đề**, **Thi đấu (PIN)**.

3. **Kiểm tra nhanh Add-in đã trỏ đúng server Production chưa:**
   - Trong Excel, bấm **Practice → Thi đấu (PIN)** → ô **Địa chỉ Server LMS** phải tự điền sẵn `https://<ten-service>.onrender.com`.
   - Hoặc bấm **Practice → Bắt đầu bài thi → Bài tập từ LMS…** → ô **Địa chỉ LMS** phải tự điền URL Render.

*(Nếu sau này bạn đổi domain Backend, chỉ cần chạy lại `Build-Release.ps1 -ServerUrl "<URL mới>"` và gửi học viên chạy đè `Install.cmd`, hoặc học viên gõ trực tiếp URL mới trong hộp thoại LMS / Thi đấu là được lưu lại ngay.)*

---

### Bước 4: Thiết lập & Vận hành đầy đủ các tính năng sau khi Deploy

#### 4.1. Khởi tạo tài khoản Giáo viên & Lớp học
1. Truy cập Web LMS (`https://<your-app>.vercel.app`) → tab **Đăng nhập LMS** → đăng nhập tài khoản Admin (`BOOTSTRAP_ADMIN_USER` / `BOOTSTRAP_ADMIN_PASS`).
2. Tạo tài khoản cho các giáo viên khác (qua API `POST /api/lms/users` với `role: "teacher"` hoặc dùng chính tài khoản Admin):
   ```powershell
   $hdr = @{ Authorization = "Bearer <JWT_ADMIN_HOAC_ADMIN_TOKEN>" }
   Invoke-RestMethod -Method Post -Uri "https://<ten-service>.onrender.com/api/lms/users" -Headers $hdr -ContentType "application/json" -Body '{"username":"gv_lan","password":"MatKhauManh123","role":"teacher","displayName":"Cô Lan"}'
   ```
   Mỗi giáo viên khi đăng nhập sẽ **chỉ thấy và quản lý lớp, câu hỏi, bộ đề, phòng thi và báo cáo của riêng mình**.
3. Vào tab **Lớp & Học sinh** → tạo lớp (vd `MOS210-K1`) → upload file CSV danh sách lớp (`Họ tên,MSSV,Email`).

#### 4.2. Chuẩn bị Ngân hàng câu hỏi & Bộ đề cho 4 chế độ
1. Vào tab **Ngân hàng câu hỏi**:
   - Tạo thêm các câu Quiz (`mcq_single`, `mcq_multi`, `true_false`, `short_text`, `order`).
   - Bấm **Import nhanh từ đề JSON có sẵn** → chọn file trong `AddIn/Exams/*.json` (vd `buoi1-nhap-lieu-mini.json`, `buoi2-thi-dua-table-dinh-dang.json`, `mock-exam-02-mo210.json`…) để nạp ngay các câu **Thực hành Excel** kèm `workbookSpec`, `sheet` mục tiêu và `graderSpec`.
2. Vào tab **Bộ đề** → đặt tên bộ đề, chọn chế độ và tick chọn câu hỏi (khuyến nghị 8–12 câu trộn Quiz + Thực hành cho mỗi trận Thi đấu).

#### 4.3. Vận hành chế độ Bài tập (Assignment) & Thi nghiêm túc (Exam)
- **Giao Bài tập `.expractice` lên LMS (cho chế độ Bài tập):**
  ```powershell
  # 1) (Khuyến nghị) Tạo cặp khóa ký đề 1 lần
  dotnet Release\GradeCli\excelpractice-cli.dll keygen --out keys

  # 2) Đóng gói đề thành .expractice gắn link LMS & chữ ký
  dotnet Release\GradeCli\excelpractice-cli.dll pack --exam AddIn\Exams\buoi3-mock-mini-exam.json --out buoi3.expractice --server https://<ten-service>.onrender.com --assignment b3 --submit-url /api/submissions --key keys\private.pem

  # 3) Upload lên Render (dùng ADMIN_TOKEN)
  curl.exe -H "Authorization: Bearer <ADMIN_TOKEN>" -F id=b3 -F title="Buổi 3 - Mock Exam" -F maxAttempts=3 -F file=@buoi3.expractice https://<ten-service>.onrender.com/api/admin/assignments
  ```
  *(Nếu dùng chữ ký, đặt `public.pem` tại `LMS_DATA/public.pem` — mặc định `/app/data/public.pem` trong Docker — để `/api/publickey` phục vụ khóa công khai cho Add-in.)*
- **Thi nghiêm túc (Exam / Test):**
  - Học sinh mở Excel → **Practice → Bắt đầu bài thi** → chọn đề → chọn **Test (thi thử)**.
  - Add-in bắt buộc nhập **Họ tên + MSSV** (+ Lớp), kết nối `/api/lms/exams/start` lấy giờ kết thúc chuẩn từ server, ghi nhận cảnh báo mất focus nếu rời cửa sổ Excel > 3 giây.
  - Khi hết giờ hoặc bấm **Finish Exam**, Add-in gửi điểm, thời gian làm, điểm từng câu và file `.zip` bài làm lên `/api/lms/exams/submit` để server chấm lại. Giáo viên xem trực tiếp ở tab **Kết quả Thi** và bấm **Xuất CSV (Excel)**.

#### 4.4. Tổ chức một trận Thi đấu Live Game trên Production
1. **Giáo viên** (trên máy chiếu): vào tab **Tổ chức Thi đấu** → chọn Bộ đề, Chế độ chơi (`classic` / `self_paced` / `team_pk` / `pvp_1v1` / `race` / `survival`), Preset điểm (`classic` / `fair` / `speed`), bật **Thi chính thức** nếu cần thu MSSV → **Tạo phòng & Lấy mã PIN**.
   - Nếu có câu `excel_task`, server tự sinh file `.xlsx` chung cho trận và lưu lên S3/R2 (hoặc giáo viên upload workbook mẫu tùy chỉnh qua `POST /api/live/rooms/{room_id}/workbook`).
2. **Học sinh:**
   - Nếu trận **chỉ có Quiz**: nhập PIN trên Web (`https://<your-app>.vercel.app`) hoặc trong Excel Add-in.
   - Nếu trận **có câu Thực hành Excel**: mở Excel → tab **Practice → Thi đấu (PIN)** → nhập PIN 6 số → Add-in tự tải `.xlsx` về máy, mở đúng sheet mục tiêu; làm xong bấm **Nộp bài thực hành (Chấm Server)** → server chấm qua `excelpractice-cli grade-task` trên Render và phát bảng xếp hạng realtime về Web + Add-in.
3. **Sau trận:** xem **Top 3 + Pháo giấy + Huy hiệu**, mở **Xem báo cáo & thống kê câu hỏi** (tỉ lệ đúng từ khó → dễ, cảnh báo chống gian lận), bấm **Xuất CSV (Excel)**.

---

### Bước 5: Bảo mật, Sao lưu & Xử lý sự cố khi chạy Production

- **Đừng quên đánh thức Render Free trước giờ thi 1–2 phút:** gói Free ngủ sau 15 phút không truy cập (khởi động lại mất ~20–40 giây). Giáo viên chỉ cần mở trang Web LMS trước giờ vào lớp để badge chuyển sang **`Server online`**. Nếu thi đông 30–50+ học sinh hoặc thi chính thức quan trọng, khuyến nghị nâng Render Web Service lên gói **Starter** (không bị sleep).
- **Lỗi CORS trên trình duyệt:** kiểm tra `CORS_ORIGINS` trên Render khớp **chính xác** `https://...vercel.app` (có `https://`, không có `/` ở cuối).
- **Lỗi mất dữ liệu sau khi Render redeploy:** kiểm tra lại `DATABASE_URL` (phải trỏ tới PostgreSQL, không để trống về SQLite) và `STORAGE_BACKEND=s3` (không để `local`, vì ổ đĩa container Render sẽ reset mỗi lần deploy).
- **Lỗi chấm bài thực hành trả `Server chưa cấu hình EXPRACTICE_CLI`:** chỉ xảy ra nếu chạy ngoài Docker; khi deploy bằng [Tools/LmsServer/Dockerfile](Tools/LmsServer/Dockerfile), biến `EXPRACTICE_CLI` và bản publish `.NET 8` đã nằm sẵn trong image.
- **Tắt khẩn cấp một phân hệ bằng Feature Flag:** trên Render Dashboard đặt `ENABLE_LIVE_GAME=false` hoặc `ENABLE_LMS_V2=false` để tạm tắt route mới mà vẫn giữ nguyên các endpoint LMS cơ bản.
- **Rollback Migration DB nếu cần:**
  ```bash
  # Chạy trong Render Shell hoặc container backend
  python migrate.py status
  python migrate.py downgrade --steps 1
  ```


---

## Nguồn Asset & Bản quyền (ArenaDS Live Quiz UI)

Tất cả tài nguyên giao diện và âm thanh trong chế độ Live Quiz (`ArenaDS`) đều là tài nguyên nguyên bản hoặc mã nguồn mở hợp lệ (không sao chép tài sản độc quyền từ Kahoot hay bên thứ ba):
- **Biểu tượng hình học đáp án (`AnswerShapes.tsx`) & Hình minh họa biểu đồ (`chart-compare.svg`):** SVG tự thiết kế nguyên bản.
- **Mã QR phòng chờ (`QrCodeBox.tsx`):** Thuật toán tạo ma trận QR SVG thuần TypeScript tự viết, không phụ thuộc thư viện ngoài.
- **Âm thanh (`Web/src/utils/sound.ts`):** Tổng hợp trực tiếp bằng Web Audio API (`OscillatorNode` + `GainNode`), không dùng tệp âm thanh có bản quyền.
- **Phông chữ tự host (`Web/public/fonts/`):**
  - **Be Vietnam Pro** (SIL Open Font License 1.1 — Fontsource)
  - **JetBrains Mono** (SIL Open Font License 1.1 — Fontsource)
