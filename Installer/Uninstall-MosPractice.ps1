<# Gỡ MosPractice và mọi dấu vết đăng ký ExcelPractice cũ (không xoá dữ liệu học tập ngoài thư mục App). #>
$ErrorActionPreference = "SilentlyContinue"
foreach ($ver in "16.0", "15.0", "14.0") {
    $opt = "HKCU:\Software\Microsoft\Office\$ver\Excel\Options"
    if (Test-Path $opt) {
        (Get-ItemProperty $opt).PSObject.Properties | Where-Object {
            $_.Name -match '^OPEN\d*$' -and ("$($_.Value)" -like "*MosPractice.xll*" -or "$($_.Value)" -like "*ExcelPractice.xll*")
        } | ForEach-Object { Remove-ItemProperty $opt $_.Name }
    }
    Remove-Item "HKCU:\Software\Microsoft\Office\$ver\Excel\Security\Trusted Locations\LocationMosPractice" -Recurse
    Remove-Item "HKCU:\Software\Microsoft\Office\$ver\Excel\Security\Trusted Locations\LocationExcelPractice" -Recurse
}
Remove-Item "HKCU:\Software\Classes\.mospractice", "HKCU:\Software\Classes\.expractice", "HKCU:\Software\Classes\MosPractice.Package", "HKCU:\Software\Classes\ExcelPractice.Package", "HKCU:\Software\Classes\mospractice", "HKCU:\Software\Classes\excelpractice" -Recurse
Remove-Item (Join-Path $env:LOCALAPPDATA "MosPractice\App") -Recurse -Force
Remove-Item (Join-Path $env:LOCALAPPDATA "ExcelPractice\App") -Recurse -Force
Write-Host "Đã gỡ MosPractice."
