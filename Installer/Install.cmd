@echo off
chcp 65001 >nul
if exist "%~dp0MosPractice-Setup.exe" (
    start "" "%~dp0MosPractice-Setup.exe" %*
    exit /b 0
)
echo Đang khởi chạy trình cài đặt MosPractice (Word · Excel · PowerPoint)...
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-MosPractice.ps1" %*
set RC=%ERRORLEVEL%
if "%1"=="--quiet" exit /b %RC%
if "%1"=="/S" exit /b %RC%
echo.
pause
exit /b %RC%
