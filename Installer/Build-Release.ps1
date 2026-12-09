<# Giáo viên chạy MỘT LẦN để tạo gói cài đặt cho học viên (không cần học viên dùng terminal).
   Yêu cầu: .NET 8 SDK trên máy giáo viên.   Chạy:  powershell -ExecutionPolicy Bypass -File Installer\Build-Release.ps1 [-ServerUrl https://lms.truong.edu.vn]
   Kết quả: Release\ExcelPractice-Student.zip  (gửi cho học viên: giải nén, bấm đúp Install.cmd)
            Release\GradeCli\                  (công cụ dòng lệnh chấm bài / đóng gói, dùng cho giáo viên và server LMS) #>
param([string]$ServerUrl = "", [switch]$SkipCheck)
$ErrorActionPreference = "Stop"

# --- Dia chi MAY CHU API (Render) bat buoc phai dung, neu khong hoc vien se bi loi 404 / khong ket noi ---
function Normalize-ServerUrl([string]$u) {
    $u = "$u".Trim().Trim('"').TrimEnd('/')
    if ($u -match '/api$') { $u = $u.Substring(0, $u.Length - 4).TrimEnd('/') }
    if ($u -and $u -notmatch '^https?://') { $u = "https://$u" }
    return $u
}
$ServerUrl = Normalize-ServerUrl $ServerUrl
if (-not $ServerUrl) {
    $ServerUrl = Normalize-ServerUrl (Read-Host "Nhap dia chi MAY CHU API (Render), vi du https://ten-dich-vu.onrender.com (KHONG phai dia chi Vercel)")
}
if (-not $ServerUrl) { throw "Can dia chi may chu API. Chay lai voi: -ServerUrl https://ten-dich-vu.onrender.com" }
if (-not $SkipCheck) {
    if ($ServerUrl -match '://(localhost|127\.)') { throw "Khong dung localhost cho goi gui hoc vien. Dung dia chi Render (hoac them -SkipCheck neu chi thu tren may nay)." }
    Write-Host "Kiem tra $ServerUrl/healthz (may chu Render co the can ~40 giay de thuc day)..."
    $ok = $false
    for ($i = 1; $i -le 6 -and -not $ok; $i++) {
        try {
            $r = Invoke-RestMethod -Uri "$ServerUrl/healthz" -TimeoutSec 30
            if ($r.ok) { $ok = $true }
        } catch { }
        if (-not $ok -and $i -lt 6) { Start-Sleep -Seconds 5 }
    }
    if (-not $ok) { throw "$ServerUrl/healthz khong tra ve {""ok"":true}. Day khong phai may chu API (co the la dia chi trang web Vercel?) hoac may chu chua chay. Mo $ServerUrl/healthz tren trinh duyet de kiem tra." }
    Write-Host "May chu hoat dong: $ServerUrl" -ForegroundColor Green
}
$root = (Resolve-Path "$PSScriptRoot\..").Path
$out = Join-Path $root "Release"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory $out | Out-Null

Write-Host "1/4 Build add-in (Release)..."
dotnet publish "$root\AddIn\ExcelPractice.AddIn.csproj" -c Release -o "$out\_publish"
if ($LASTEXITCODE -ne 0) { throw "dotnet publish add-in thất bại" }

Write-Host "2/4 Build công cụ dòng lệnh..."
dotnet publish "$root\Tools\GradeCli\ExcelPractice.Cli.csproj" -c Release -o "$out\GradeCli"
if ($LASTEXITCODE -ne 0) { throw "dotnet publish CLI thất bại" }

Write-Host "3/4 Gom gói học viên..."
$stu = Join-Path $out "ExcelPractice-Student"
$app = Join-Path $stu "app"
New-Item -ItemType Directory -Force $app | Out-Null

# Tim XLL packed: uu tien ban 64-bit trong output cua ExcelDNA
$packed = Get-ChildItem "$root\AddIn\bin\Release" -Recurse -File -Filter "*AddIn64-packed.xll" |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1

if ($packed) {
    Copy-Item $packed.FullName (Join-Path $app "ExcelPractice.xll") -Force
}
else {
    # Fallback: tim XLL 64-bit chua packed
    $x = Get-ChildItem "$root\AddIn\bin\Release" -Recurse -File -Filter "*AddIn64.xll" |
        Where-Object { $_.FullName -notlike "*\publish\*" } |
        Select-Object -First 1

    if (-not $x) {
        throw "Khong tim thay ExcelDNA XLL 64-bit trong AddIn\bin\Release"
    }

    Copy-Item $x.FullName (Join-Path $app "ExcelPractice.xll") -Force

    # Copy cac dependency can thiet khi XLL chua packed
    Copy-Item "$out\_publish\*" $app -Recurse -Force
}

Copy-Item "$root\AddIn\Exams" (Join-Path $app "Exams") -Recurse -Force
Copy-Item "$PSScriptRoot\launcher.ps1" $app
Copy-Item "$PSScriptRoot\Install.cmd", "$PSScriptRoot\Install-ExcelPractice.ps1", "$PSScriptRoot\Uninstall-ExcelPractice.ps1", "$PSScriptRoot\README-HocVien.txt" $stu
# Ghi dia chi may chu vao CA goi cai dat va thu muc app (add-in doc file nay canh file .xll)
Set-Content -Path (Join-Path $stu "lms-server.txt") -Value $ServerUrl -Encoding UTF8
Set-Content -Path (Join-Path $app "lms-server.txt") -Value $ServerUrl -Encoding UTF8
Write-Host "Da nhung dia chi may chu vao goi: $ServerUrl"

Write-Host "4/4 Nén..."
Compress-Archive -Path "$stu\*" -DestinationPath "$out\ExcelPractice-Student.zip" -Force
Remove-Item "$out\_publish" -Recurse -Force
Write-Host "XONG: $out\ExcelPractice-Student.zip"
