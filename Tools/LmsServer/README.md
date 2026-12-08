# LMS tham chiếu (FastAPI)

    pip install -r requirements.txt
    set ADMIN_TOKEN=matkhau-giaovien
    set STUDENT_TOKENS=token-hv1,token-hv2         # bỏ trống = không kiểm tra (chỉ để thử)
    set EXPRACTICE_CLI=dotnet D:\\ExcelPractice\\Release\\GradeCli\\excelpractice-cli.dll
    uvicorn server:app --host 0.0.0.0 --port 8000

Giao bài (giáo viên): tải gói `.expractice` (tạo từ Exam Builder hoặc `excelpractice-cli pack`):

    curl -H "Authorization: Bearer matkhau-giaovien" -F id=b3-mini -F title="Buổi 3" -F dueAt=2026-12-31T23:59:00Z -F maxAttempts=3 -F file=@buoi3.expractice http://localhost:8000/api/admin/assignments

Đặt khoá công khai (để add-in tự tin cậy chữ ký): chép `public.pem` thành `data/public.pem`.

Kết quả: `GET /api/admin/assignments/b3-mini/results.csv` (token giáo viên), bảng xếp hạng: `GET /api/leaderboard/b3-mini`.
Nút trên trang LMS cho học viên: `<a href="excelpractice://open?package=https://lms.example/api/assignments/b3-mini/package&token=TOKEN">Làm bài</a>`.

Điểm lưu là **điểm server chấm lại**. Nếu chưa đặt `EXPRACTICE_CLI`, server nhận bài nhưng dùng điểm học viên khai và đánh dấu "chưa chấm lại".
Thay `need_student` bằng xác thực của LMS thật (SSO/JWT). Kiểm thử: `set EXPRACTICE_CLI=... & python test_server.py`.
