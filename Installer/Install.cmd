@echo off
chcp 65001 >nul
echo Dang cai MosPractice...
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-MosPractice.ps1"
echo.
pause
