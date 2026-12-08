<# Cài Excel Practice cho học viên: KHÔNG cần quyền admin, KHÔNG cần terminal (bấm đúp Install.cmd).
   - chép add-in vào %LOCALAPPDATA%\ExcelPractice\App
   - đăng ký để Excel tự nạp add-in mỗi lần mở + thêm thư mục vào Trusted Locations (không hỏi cảnh báo)
   - gắn đuôi .expractice và liên kết excelpractice:// : bấm đúp gói bài tập hoặc bấm nút "Làm bài" trên LMS là mở Excel và vào làm bài
   Chạy lại bất cứ lúc nào để cập nhật. #>
$ErrorActionPreference = "Stop"
$src = Join-Path $PSScriptRoot "app"
if (-not (Test-Path $src)) { throw "Không thấy thư mục 'app' cạnh file cài đặt." }
if (Get-Process excel -ErrorAction SilentlyContinue) { Write-Host "Hãy đóng Excel trước khi cài (đang mở)." -ForegroundColor Yellow; Read-Host "Đóng Excel xong bấm Enter"; }

$dest = Join-Path $env:LOCALAPPDATA "ExcelPractice\App"
New-Item -ItemType Directory -Force $dest | Out-Null
Copy-Item "$src\*" $dest -Recurse -Force
Get-ChildItem $dest -Recurse -File | Unblock-File
$xll = (Join-Path $dest "ExcelPractice.xll")
$launcher = (Join-Path $dest "launcher.ps1")

# thư mục đề: Excel Practice đọc đề ở thư mục Exams cạnh file .xll
# --- Excel tự nạp add-in ---
$registered = $false
foreach ($ver in "16.0", "15.0", "14.0") {
    $opt = "HKCU:\Software\Microsoft\Office\$ver\Excel\Options"
    if (-not (Test-Path $opt)) { continue }
    $props = (Get-ItemProperty $opt).PSObject.Properties | Where-Object { $_.Name -match '^OPEN\d*$' }
    $existing = $props | Where-Object { "$($_.Value)" -like "*ExcelPractice.xll*" } | Select-Object -First 1
    if ($existing) { Set-ItemProperty $opt $existing.Name "/R `"$xll`"" }
    else {
        $n = 0; while ($props.Name -contains $(if ($n -eq 0) { "OPEN" } else { "OPEN$n" })) { $n++ }
        New-ItemProperty $opt $(if ($n -eq 0) { "OPEN" } else { "OPEN$n" }) -Value "/R `"$xll`"" -PropertyType String -Force | Out-Null
    }
    # Trusted Location: không hiện hộp thoại bảo mật khi nạp .xll
    $tl = "HKCU:\Software\Microsoft\Office\$ver\Excel\Security\Trusted Locations\LocationExcelPractice"
    New-Item -Path $tl -Force | Out-Null
    New-ItemProperty $tl "Path" -Value ($dest + "\") -PropertyType String -Force | Out-Null
    New-ItemProperty $tl "AllowSubFolders" -Value 1 -PropertyType DWord -Force | Out-Null
    New-ItemProperty $tl "Description" -Value "Excel Practice" -PropertyType String -Force | Out-Null
    $registered = $true
}
if (-not $registered) { Write-Host "Không tìm thấy khoá cấu hình Excel (hãy mở Excel một lần rồi chạy lại)." -ForegroundColor Yellow }

# --- .expractice và excelpractice:// ---
$cmd = "powershell.exe -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$launcher`" `"%1`""
$cls = "HKCU:\Software\Classes"
New-Item "$cls\.expractice" -Force | Out-Null; Set-ItemProperty "$cls\.expractice" "(default)" "ExcelPractice.Package"
New-Item "$cls\ExcelPractice.Package\shell\open\command" -Force | Out-Null
Set-ItemProperty "$cls\ExcelPractice.Package" "(default)" "Bài tập Excel Practice"
Set-ItemProperty "$cls\ExcelPractice.Package\shell\open\command" "(default)" $cmd
New-Item "$cls\excelpractice\shell\open\command" -Force | Out-Null
Set-ItemProperty "$cls\excelpractice" "(default)" "URL:Excel Practice"
New-ItemProperty "$cls\excelpractice" "URL Protocol" -Value "" -PropertyType String -Force | Out-Null
Set-ItemProperty "$cls\excelpractice\shell\open\command" "(default)" $cmd

# --- địa chỉ LMS mặc định (nếu gói có kèm) ---
$srvFile = Join-Path $PSScriptRoot "lms-server.txt"
if (Test-Path $srvFile) {
    $data = Join-Path $env:LOCALAPPDATA "ExcelPractice"; New-Item -ItemType Directory -Force $data | Out-Null
    $settings = Join-Path $data "settings.json"
    $obj = if (Test-Path $settings) { Get-Content $settings -Raw | ConvertFrom-Json } else { [pscustomobject]@{} }
    $url = (Get-Content $srvFile -Raw).Trim()
    if ($obj.PSObject.Properties.Name -contains "lmsUrl") { $obj.lmsUrl = $url } else { $obj | Add-Member -NotePropertyName lmsUrl -NotePropertyValue $url }
    $obj | ConvertTo-Json -Depth 5 | Set-Content $settings -Encoding UTF8
}
New-Item -ItemType Directory -Force (Join-Path $env:LOCALAPPDATA "ExcelPractice\Inbox") | Out-Null
Write-Host ""
Write-Host "Cài đặt xong." -ForegroundColor Green
Write-Host "Mở Excel: tab 'Practice' sẽ xuất hiện. Bấm đúp một file .expractice hoặc dùng nút 'Bài tập từ LMS...' để vào làm bài."
