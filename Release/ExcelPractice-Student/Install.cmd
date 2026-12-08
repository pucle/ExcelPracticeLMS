@echo off
chcp 65001 >nul
echo Dang cai Excel Practice...
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-ExcelPractice.ps1"
echo.
pause
