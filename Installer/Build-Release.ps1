<# Giáo viên chạy MỘT LẦN để tạo gói cài đặt cho học viên (không cần học viên dùng terminal).
   Yêu cầu: .NET 8 SDK trên máy giáo viên.   Chạy:  powershell -ExecutionPolicy Bypass -File Installer\Build-Release.ps1 [-ServerUrl https://lms.truong.edu.vn]
   Kết quả: Release\ExcelPractice-Student.zip  (gửi cho học viên: giải nén, bấm đúp Install.cmd)
            Release\GradeCli\                  (công cụ dòng lệnh chấm bài / đóng gói, dùng cho giáo viên và server LMS) #>
param([string]$ServerUrl = "")
$ErrorActionPreference = "Stop"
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

$packed = Get-ChildItem -Path @(
    "$out\_publish",
    "$root\AddIn\bin\Release"
) -Recurse -File -Filter "*AddIn64-packed.xll" -ErrorAction SilentlyContinue |
    Select-Object -First 1

if ($packed) {
    Write-Host "Found packed x64 add-in: $($packed.FullName)"
    Copy-Item $packed.FullName (Join-Path $app "ExcelPractice.xll") -Force
}
else {
    $xll = Get-ChildItem -Path "$root\AddIn\bin\Release" `
        -Recurse -File -Filter "*AddIn64.xll" -ErrorAction SilentlyContinue |
        Select-Object -First 1

    if (-not $xll) {
        throw "Khong tim thay file Excel Add-in x64 (.xll)"
    }

    Write-Host "Found unpacked x64 add-in: $($xll.FullName)"

    Copy-Item (Join-Path $xll.DirectoryName "*") $app -Recurse -Force

    $target = Join-Path $app $xll.Name
    Rename-Item $target "ExcelPractice.xll" -Force
}

Copy-Item "$root\AddIn\Exams" (Join-Path $app "Exams") -Recurse -Force
Copy-Item "$PSScriptRoot\launcher.ps1" $app
Copy-Item "$PSScriptRoot\Install.cmd", "$PSScriptRoot\Install-ExcelPractice.ps1", "$PSScriptRoot\Uninstall-ExcelPractice.ps1", "$PSScriptRoot\README-HocVien.txt" $stu
if ($ServerUrl) { Set-Content -Path (Join-Path $stu "lms-server.txt") -Value $ServerUrl -Encoding UTF8 }

Write-Host "4/4 Nén..."
Compress-Archive -Path "$stu\*" -DestinationPath "$out\ExcelPractice-Student.zip" -Force
Remove-Item "$out\_publish" -Recurse -Force
Write-Host "XONG: $out\ExcelPractice-Student.zip"
