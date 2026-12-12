# Tóm tắt lần cập nhật này

Dùng gói **ExcelPractice-ma-nguon-day-du.zip** (mã nguồn đầy đủ, 294 file, không có bin/obj/node_modules). Giải nén ra thư mục mới rồi build,
thay vì chép đè từng file vào thư mục cũ: nhiều lỗi build là do chép thiếu hoặc lẫn bản cũ (ví dụ thiếu `AddIn\KahootControls.cs`).
Nên xoá hẳn các thư mục `bin` và `obj` cũ trước khi build (script Build-Release.ps1 mới tự làm việc này).

## Đã kiểm tra trong gói này
- Web: `tsc` và `vite build` sạch.
- Server: 15 test qua (gồm chấm bài thật bằng bộ chấm .NET).
- Core (.NET): build sạch.
- Build-Release.ps1 và BuildHelpers.ps1: đã chạy thật bằng PowerShell 7 để thử từng hàm (kiểm tra máy chủ, thiếu file nguồn, trùng định nghĩa, lỗi biên dịch). Chạy trên Windows PowerShell 5.1 thì chưa.
- Bộ Excel Practice Live mẫu (thư mục MauExcelPracticeLive): 23 câu qua cả đường nhập của web, mở phòng và nộp bài với bộ chấm thật.

## Chưa kiểm tra
- Build toàn bộ add-in (cần Windows, ExcelDna, NuGet) và chạy trong Excel.
- Máy chủ thật trên Render + Neon: số đo tốc độ bên dưới là trên máy mình, có mô phỏng độ trễ cơ sở dữ liệu.

## Tốc độ (40 người trả lời cùng lúc, đo trên máy mình)
| | Trước | Sau |
|---|---|---|
| Độ trễ nộp bài (không trễ DB) | P50 394 ms, P95 696 ms | P50 110 ms, P95 171 ms |
| Độ trễ nộp bài (DB trễ 20 ms/truy vấn) | P50 8,3 giây, P95 15,4 giây | P50 1,6 giây, P95 2,7 giây |
| Tin nhắn mỗi người mỗi câu | 91 | 16 |
| Dữ liệu mỗi người mỗi câu | 482 KB | 46 KB |
| Máy khách nhận "hết câu" trước khi nhận kết quả của chính mình | có | không |

Cách giảm: bỏ gửi bảng xếp hạng đầy đủ cho từng người sau mỗi lượt nộp (giờ chỉ chủ phòng nhận, gộp 0,4 giây một lần), gửi song song
thay vì lần lượt, đẩy phần truy vấn DB và chấm bài ra luồng riêng để không chặn kết nối khác, giảm truy vấn mỗi lượt nộp từ khoảng 12 xuống 6,
và trả lời người nộp trước rồi mới thông báo cả phòng.
Yếu tố lớn nhất còn lại là khoảng cách giữa Render và Neon: hãy đặt cùng một khu vực.

## "Failed to fetch" dù CORS đúng
Nguyên nhân hay gặp: máy chủ gặp lỗi 500 chưa được bắt thì phản hồi không có header CORS, trình duyệt chỉ báo "Failed to fetch". Đã sửa:
máy chủ luôn trả JSON kèm header CORS, bỏ dấu "/" cuối trong CORS_ORIGINS, thêm CORS_ORIGIN_REGEX (cho bản xem trước Vercel),
web tự thử lại khi máy chủ đang thức dậy và báo nguyên nhân dễ hiểu thay vì "Failed to fetch".
Nếu vẫn còn: mở Console/Network của trình duyệt, gửi mình dòng đỏ và mã trạng thái (status) của yêu cầu lỗi.
