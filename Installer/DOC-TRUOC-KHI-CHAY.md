# Thay 3 file này rồi chạy lại

Chép 3 file trong thư mục `Installer` của gói này đè vào `D:\Downloads\ExcelPractice\Installer\`:
Build-Release.ps1, BuildHelpers.ps1, Install-ExcelPractice.ps1.

Kiểm tra đã thay đúng (PowerShell, ở thư mục gốc dự án). Lệnh phải ra một dòng có chữ `Find-AddInXll`:

    Select-String -Path Installer\Build-Release.ps1, Installer\BuildHelpers.ps1 -Pattern 'Find-AddInXll' | Select-Object -First 2

Chạy:

    powershell -ExecutionPolicy Bypass -File Installer\Build-Release.ps1 -ServerUrl "https://excelpractice-lms-api.onrender.com"

Dòng ĐẦU TIÊN in ra phải là: `Build-Release.ps1 phien ban 3 (...)`. Nếu không thấy dòng này tức là vẫn đang chạy file cũ.

Khi thành công sẽ thấy dòng `Dung file add-in dong goi: ...\AddIn\bin\Release\net8.0-windows\publish\ExcelPractice.AddIn-AddIn64-packed.xll`.
Nếu vẫn lỗi, thông báo mới liệt kê những thư mục đã tìm và các file .xll đang có; dán nguyên văn cho mình.

## Cách vá nhanh nếu chưa muốn thay file
Một dòng PowerShell sửa đúng chỗ tìm file trong script cũ:

    $f='Installer\Build-Release.ps1'; $s=Get-Content $f -Raw -Encoding UTF8; $s=$s.Replace('Get-ChildItem "$out\_publish" -Filter "*AddIn64-packed.xll"','Get-ChildItem "$root\AddIn\bin\Release\net8.0-windows\publish" -Filter "*AddIn64-packed.xll"'); Set-Content $f $s -Encoding UTF8
