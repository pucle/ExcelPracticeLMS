<# Shim tương thích ngược cho bản ExcelPractice cũ (v1.2.0) khi tự động cập nhật sang MosPractice. #>
param([switch]$Quiet)
& (Join-Path $PSScriptRoot "Install-MosPractice.ps1") -Quiet:$Quiet
