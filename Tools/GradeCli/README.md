# excelpractice-cli

Công cụ dòng lệnh dùng chung cho giáo viên và server LMS. Chạy trên Windows/Linux/macOS, **không cần Excel** (Core không phụ thuộc thư viện ngoài).

    dotnet publish -c Release            # hoặc: Installer\\Build-Release.ps1
    dotnet excelpractice-cli.dll <lệnh> ...

| Lệnh | Việc |
|---|---|
| `grade --submission x.zip --exams <thư mục đề> [--json]` | chấm lại một bài nộp, kiểm tra toàn vẹn, so với điểm khai |
| `grade-folder --dir <thư mục zip> --exams <thư mục đề> [--csv out.csv] [--leaderboard]` | chấm cả thư mục, xuất CSV/xếp hạng |
| `pack --exam e.json --out x.expractice [--server --assignment --submit-url --token --due --version --title] [--key private.pem]` | đóng gói bài giao (ký nếu có khoá) |
| `verify --package x.expractice [--trust public.pem]` | kiểm tra mã băm và chữ ký |
| `keygen --out <thư mục>` | tạo cặp khoá ký (private.pem giữ bí mật) |
| `csv-export / csv-import` | đề <-> CSV hoặc xlsx (mỗi dòng một check) |
| `print --exam e.json --out e.html [--solutions] [--lang vi]` | đề cứng để in |
| `build-workbook --exam e.json --project p1 --out f.xlsx` | dựng file Excel ban đầu của project |
| `build-spec --spec w.json --out f.xlsx` | dựng xlsx từ một WorkbookSpec |
| `make-submission ...` | tạo bài nộp mô phỏng từ các file output (dùng để thử LMS) |

Lưu ý: file output có công thức phải do Excel (hoặc phần mềm bảng tính khác) lưu để có sẵn giá trị tính; bài học viên nộp từ add-in luôn thoả điều kiện này.
