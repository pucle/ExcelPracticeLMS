# Bộ sinh đề (31 file buổi 1-7)

Đề được mô tả bằng Python: dữ liệu, đề bài (EN + VI), check chấm điểm VÀ đáp án của từng task. Nhờ có đáp án, mỗi đề tự kiểm định được:
file mẫu (chưa làm) **không được đạt**, file đáp án (đã làm đúng) **phải đạt trọn điểm**.

## Sinh lại đề
    python build_exams.py          # ghi AddIn/Exams/*.json và AddIn/Exams/answers/*.answer.json

## Kiểm định ngay trong Excel (khuyên dùng)
Exam Builder > **Kiểm định TẤT CẢ đề (đáp án JSON)…**: dựng file mẫu và đáp án bằng bộ dựng của ứng dụng, Excel tính công thức, chấm bằng bộ chấm thật rồi báo task nào sai.

## Kiểm định ngoài Excel (tuỳ chọn, cần openpyxl, lxml, LibreOffice và .NET 8 SDK)
`run_all.py` + `verify.py`: dựng workbook bằng bộ dựng C#, LibreOffice tính công thức, chấm bằng bộ chấm C#. Cần biên dịch hai chương trình nhỏ b.dll (dựng) và g.dll (chấm) từ thư mục Core (xem verify.py).

## Quy tắc khi viết thêm đề (để chấm không bao giờ sai oan)
- Chấm theo **trạng thái cuối**: đừng viết hai task có check mâu thuẫn trên cùng ô (vd task 1 tính tổng ở E4 rồi task 2 sắp xếp lại bảng).
  Mỗi việc làm đổi vị trí dữ liệu (sort, xóa trùng, chèn) nên đặt trên **một worksheet riêng**.
- Mỗi biểu đồ nên ở một worksheet riêng (check chart dùng số thứ tự chart trên sheet).
- Định dạng số dùng **loại** (@currency:2, @percent:0, @date...) thay vì mã chữ; màu dùng Standard Colors.
- Không đổi tên worksheet đang được các check khác dùng.
