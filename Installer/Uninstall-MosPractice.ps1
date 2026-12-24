<# Gỡ MosPractice và mọi dấu vết đăng ký cũ (giữ lại đề thi và lịch sử học tập của bạn). #>
param([switch]$Quiet)
$ErrorActionPreference = "SilentlyContinue"
try { [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false) } catch { }

Get-Process "MosPractice.Desktop" | ForEach-Object {
    $_.CloseMainWindow() | Out-Null
    if (-not $_.WaitForExit(2500)) { $_.Kill() }
}

foreach ($ver in "16.0", "15.0", "14.0") {
    $opt = "HKCU:\Software\Microsoft\Office\$ver\Excel\Options"
    if (Test-Path $opt) {
        (Get-ItemProperty $opt).PSObject.Properties | Where-Object {
            $_.Name -match '^OPEN\d*$' -and ("$($_.Value)" -like "*MosPractice*" -or "$($_.Value)" -like "*ExcelPractice*")
        } | ForEach-Object { Remove-ItemProperty $opt $_.Name }
    }
    Remove-Item "HKCU:\Software\Microsoft\Office\$ver\Excel\Security\Trusted Locations\MosPractice" -Recurse
    Remove-Item "HKCU:\Software\Microsoft\Office\$ver\Excel\Security\Trusted Locations\LocationMosPractice" -Recurse
    Remove-Item "HKCU:\Software\Microsoft\Office\$ver\Excel\Security\Trusted Locations\LocationExcelPractice" -Recurse
}

Remove-Item `
    "HKCU:\Software\Classes\.mospractice", `
    "HKCU:\Software\Classes\.expractice", `
    "HKCU:\Software\Classes\MosPractice.ExamPackage", `
    "HKCU:\Software\Classes\MosPractice.Package", `
    "HKCU:\Software\Classes\ExcelPractice.Package", `
    "HKCU:\Software\Classes\mospractice", `
    "HKCU:\Software\Classes\excelpractice", `
    "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\MosPractice" -Recurse

$desk = [Environment]::GetFolderPath("Desktop")
$startMenu = Join-Path ([Environment]::GetFolderPath("Programs")) "MosPractice"
Remove-Item (Join-Path $desk "MosPractice.lnk") -Force
Remove-Item $startMenu -Recurse -Force
Remove-Item (Join-Path $env:LOCALAPPDATA "MosPractice\App") -Recurse -Force
Remove-Item (Join-Path $env:LOCALAPPDATA "ExcelPractice\App") -Recurse -Force

if (-not $Quiet) {
    Write-Host "Đã gỡ cài đặt MosPractice sạch sẽ (giữ lại dữ liệu học tập của bạn)." -ForegroundColor Green
}
exit 0
