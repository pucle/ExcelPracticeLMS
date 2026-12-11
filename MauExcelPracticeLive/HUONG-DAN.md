# Bộ Excel Practice Live mẫu

3 đề, 23 câu thực hành, viết bằng tiếng Việt kèm bản tiếng Anh, theo mục MOS-200. Đã chạy thử đầy đủ:
nhập vào LMS, mở phòng Excel Practice Live, nộp file đáp án, bộ chấm thật cho điểm tối đa ở cả 23 câu; file đề chưa làm chấm 0 điểm ở cả 23 câu.

| Đề | File | Số câu | Nội dung |
|---|---|---|---|
| 1 | de-json/practice-live-mau-1-ham-thong-ke.json | 8 | SUMIF, COUNTIFS, AVERAGEIF, SUMIFS, MAX/MIN, ROUND, UPPER+LEFT+LEN, RANK |
| 2 | de-json/practice-live-mau-2-do-tim-logic.json | 8 | VLOOKUP, XLOOKUP, INDEX+MATCH, IF, IF lồng, IF+AND, IFERROR, COUNTIF ký tự đại diện |
| 3 | de-json/practice-live-mau-3-bang-tinh-dinh-dang.json | 7 | Gộp ô, cố định hàng, đổi tên sheet, đặt tên vùng, Data Validation, Conditional Formatting, nhập dữ liệu |

Mỗi câu nằm trên một sheet riêng (Cau01_..., Cau02_...), có gợi ý hai mức và lời giải.

## Dùng trên LMS
1. Đăng nhập giáo viên → **Bộ đề** → **Tạo bộ đề** → tab **Nhập đề Add-in (.json / .zip)**.
2. Chọn một file trong `de-json/`. Chế độ chọn **Thi đấu Live Game**, thời gian theo đề (20 phút cho đề 1 và 2, 15 phút cho đề 3).
   Bấm **Nhập đề & Tạo bộ đề**: các câu thực hành và bộ đề được tạo cùng lúc, không cần chọn câu thủ công. Mỗi câu mặc định 100 điểm.
3. **Tổ chức thi đấu → Excel Practice Live**: chọn bộ đề vừa tạo, tạo phòng, chiếu mã PIN.
4. Học viên vào bằng PIN, trên web (Chrome/Edge: "Tạo file bài làm") hoặc trong add-in, làm từng câu và bấm Nộp.

File đề của phòng do máy chủ tự dựng từ các câu trong bộ đề. Thư mục `file-de-xlsx/` là bản tham khảo để học viên luyện ngoài giờ.

## Thử nhanh bằng file đáp án
Trong web, ở câu thực hành chọn **Chọn file Excel của tôi** và chọn file trong `file-dap-an-xlsx/` (đúng đề), rồi bấm Nộp: mọi câu phải ra **Chính xác**.
File đáp án được tạo bằng chương trình (không phải bằng Excel), công thức đã kèm sẵn giá trị tính.

## Ghi chú
- Câu XLOOKUP (đề 2, câu 2) cần Excel 2021 hoặc Microsoft 365.
- Đề 3, câu 3: sheet ban đầu tên `Du_Lieu`, học viên phải đổi thành `BaoCao`. Phần "Sheet thực hành" hiện trên màn hình ghi tên đích là BaoCao.
- Bảng, biểu đồ và PivotTable không có trong bộ mẫu này vì tạo file đáp án cho chúng phức tạp hơn. Bộ "Excel Practice Live (10 câu thực hành Add-in)" có sẵn trong LMS đã có câu Table và biểu đồ.

## Tạo thêm đề
`cong-cu/make_samples.py` là script tạo các đề này: mỗi câu khai báo dữ liệu, tiêu chí chấm và ô đáp án. Chạy:

    set EXPRACTICE_CLI=dotnet Tools\GradeCli\bin\Release\net8.0\excelpractice-cli.dll
    set LMS_SERVER_DIR=Tools\LmsServer
    python make_samples.py

Script tự kiểm tra hai điều: file đề chưa làm phải 0 điểm, file đáp án phải đạt đủ.
Các loại tiêu chí chấm xem `AddIn/Examples/EXAM_FORMAT.md`.
