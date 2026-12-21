<# Cài Excel Practice cho học viên: KHÔNG cần quyền admin, KHÔNG cần terminal (bấm đúp Install.cmd).
   - chép add-in vào %LOCALAPPDATA%\ExcelPractice\App
   - đăng ký để Excel tự nạp add-in mỗi lần mở + thêm thư mục vào Trusted Locations (không hỏi cảnh báo)
   - gắn đuôi .expractice và liên kết excelpractice:// : bấm đúp gói bài tập hoặc bấm nút "Làm bài" trên LMS là mở Excel và vào làm bài
   Chạy lại bất cứ lúc nào để cập nhật. #>
param([switch]$Quiet)
$ErrorActionPreference = "Stop"
$src = Join-Path $PSScriptRoot "app"
if (-not (Test-Path $src)) { throw "Không thấy thư mục 'app' cạnh file cài đặt." }
if (Get-Process excel -ErrorAction SilentlyContinue) {
    if ($Quiet) {
        for ($i = 0; $i -lt 20; $i++) {
            if (-not (Get-Process excel -ErrorAction SilentlyContinue)) { break }
            Start-Sleep -Milliseconds 500
        }
    } else {
        Write-Host "Hãy đóng Excel trước khi cài (đang mở)." -ForegroundColor Yellow
        Read-Host "Đóng Excel xong bấm Enter"
    }
}

$dest = Join-Path $env:LOCALAPPDATA "ExcelPractice\App"
New-Item -ItemType Directory -Force $dest | Out-Null
Copy-Item "$src\*" $dest -Recurse -Force
Get-ChildItem $dest -Recurse -File | Unblock-File

# --- Tu dong nhan dien Excel 32-bit hay 64-bit de nap dung file .xll (tranh loi mo file ra chu 'MZ... This program cannot be run in DOS mode') ---
function Get-ExcelBitness {
    # 1. Kiem tra PE header cua excel.exe (chinh xac 100%)
    $candidates = @()
    foreach ($rp in @(
        "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\excel.exe",
        "HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths\excel.exe",
        "HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\excel.exe"
    )) {
        try {
            $p = (Get-ItemProperty $rp -ErrorAction SilentlyContinue).'(default)'
            if ($p -and (Test-Path $p)) { $candidates += $p }
        } catch { }
    }
    $candidates += @(
        "$env:ProgramFiles\Microsoft Office\root\Office16\EXCEL.EXE",
        "${env:ProgramFiles(x86)}\Microsoft Office\root\Office16\EXCEL.EXE",
        "$env:ProgramFiles\Microsoft Office\Office16\EXCEL.EXE",
        "${env:ProgramFiles(x86)}\Microsoft Office\Office16\EXCEL.EXE"
    )
    foreach ($exe in ($candidates | Select-Object -Unique)) {
        if (-not $exe -or -not (Test-Path $exe)) { continue }
        try {
            $fs = [IO.File]::OpenRead($exe)
            $br = New-Object IO.BinaryReader($fs)
            $fs.Position = 0x3C
            $peOffset = $br.ReadInt32()
            $fs.Position = $peOffset + 4
            $machine = $br.ReadUInt16()
            $br.Close(); $fs.Close()
            if ($machine -eq 0x8664) { return "x64" }
            if ($machine -eq 0x014C) { return "x86" }
        } catch { }
    }
    # 2. Fallback: Registry Office Bitness
    foreach ($rk in @(
        "HKLM:\SOFTWARE\Microsoft\Office\ClickToRun\Configuration",
        "HKLM:\SOFTWARE\Microsoft\Office\16.0\Outlook",
        "HKLM:\SOFTWARE\WOW6432Node\Microsoft\Office\16.0\Outlook"
    )) {
        try {
            $b = (Get-ItemProperty $rk -ErrorAction SilentlyContinue).Platform
            if (-not $b) { $b = (Get-ItemProperty $rk -ErrorAction SilentlyContinue).Bitness }
            if ($b -match '64') { return "x64" }
            if ($b -match '86|32') { return "x86" }
        } catch { }
    }
    return "x64"
}

$excelBits = Get-ExcelBitness
$xll64 = Join-Path $dest "ExcelPractice64.xll"
$xll32 = Join-Path $dest "ExcelPractice32.xll"
$xll = Join-Path $dest "ExcelPractice.xll"
if ($excelBits -eq "x86" -and (Test-Path $xll32)) {
    Copy-Item $xll32 $xll -Force
    Write-Host "Phat hien Excel 32-bit -> chon add-in 32-bit." -ForegroundColor Cyan
} elseif (Test-Path $xll64) {
    Copy-Item $xll64 $xll -Force
    Write-Host "Phat hien Excel 64-bit -> chon add-in 64-bit." -ForegroundColor Cyan
}
Unblock-File $xll -ErrorAction SilentlyContinue

# --- Kiem tra & TU DONG CAI .NET 8 Desktop Runtime khop bitness Excel (x64 / x86) ---
try { [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12 } catch { }

function Test-Net8DesktopRuntime([string]$Bits) {
    $dirs = if ($Bits -eq "x86") {
        @("${env:ProgramFiles(x86)}\dotnet\shared\Microsoft.WindowsDesktop.App", "$env:LOCALAPPDATA\Microsoft\dotnet\shared\Microsoft.WindowsDesktop.App")
    } else {
        @("$env:ProgramFiles\dotnet\shared\Microsoft.WindowsDesktop.App", "$env:LOCALAPPDATA\Microsoft\dotnet\shared\Microsoft.WindowsDesktop.App")
    }
    foreach ($d in $dirs) {
        if ((Test-Path $d) -and (@(Get-ChildItem $d -Directory -Filter "8.*" -ErrorAction SilentlyContinue).Count -gt 0)) {
            return $true
        }
    }
    return $false
}

function Install-Net8DesktopRuntime([string]$Bits) {
    Write-Host "May chua co .NET 8 Desktop Runtime ($Bits). Dang tu dong tai va cai dat..." -ForegroundColor Yellow

    # Cach 1: dung winget (co san tren Windows 10/11)
    $winget = Get-Command winget -ErrorAction SilentlyContinue
    if ($winget) {
        try {
            Write-Host "  [1/2] Dang cai qua winget (co the mat 1-2 phut)..." -ForegroundColor Cyan
            $p = Start-Process -FilePath $winget.Source -ArgumentList @(
                "install", "Microsoft.DotNet.DesktopRuntime.8",
                "--architecture", $Bits,
                "--accept-package-agreements", "--accept-source-agreements",
                "--silent"
            ) -Wait -PassThru -NoNewWindow
            if ($p.ExitCode -eq 0 -or (Test-Net8DesktopRuntime $Bits)) {
                Write-Host "  Da cai xong .NET 8 Desktop Runtime ($Bits)!" -ForegroundColor Green
                return $true
            }
        } catch { }
    }

    # Cach 2: tai bo cai chinh thuc tu Microsoft release metadata
    try {
        Write-Host "  [2/2] Dang tai bo cai chinh thuc tu Microsoft (.NET 8 Desktop Runtime $Bits)..." -ForegroundColor Cyan
        $meta = Invoke-RestMethod -Uri "https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/8.0/releases.json" -TimeoutSec 30
        $latest = $meta.releases | Select-Object -First 1
        $rid = if ($Bits -eq "x86") { "win-x86" } else { "win-x64" }
        $fileObj = $latest.'windowsdesktop'.files | Where-Object { $_.rid -eq $rid -and $_.name -like "*.exe" } | Select-Object -First 1
        if ($fileObj -and $fileObj.url) {
            $tmpExe = Join-Path $env:TEMP ("windowsdesktop-runtime-8-" + $rid + ".exe")
            Invoke-WebRequest -Uri $fileObj.url -OutFile $tmpExe -UseBasicParsing -TimeoutSec 120
            Write-Host "  Dang chay trinh cai dat .NET 8 Desktop Runtime (vui long bam Yes neu Windows hoi UAC)..." -ForegroundColor Cyan
            $p2 = Start-Process -FilePath $tmpExe -ArgumentList @("/install", "/passive", "/norestart") -Wait -PassThru
            Remove-Item $tmpExe -Force -ErrorAction SilentlyContinue
            if ($p2.ExitCode -eq 0 -or $p2.ExitCode -eq 3010 -or (Test-Net8DesktopRuntime $Bits)) {
                Write-Host "  Da cai xong .NET 8 Desktop Runtime ($Bits)!" -ForegroundColor Green
                return $true
            }
        }
    } catch {
        Write-Host "  Khong the tu dong tai bo cai: $($_.Exception.Message)" -ForegroundColor Yellow
    }

    Write-Host "KHONG THE TU DONG CAI .NET 8 Desktop Runtime ($Bits)." -ForegroundColor Red
    Write-Host "Trinh duyet se mo trang tai chinh thuc cua Microsoft: hay tai '.NET Desktop Runtime 8.0 - Windows $Bits' va cai dat, sau do mo lai Excel." -ForegroundColor Yellow
    try { Start-Process "https://dotnet.microsoft.com/en-us/download/dotnet/8.0" } catch { }
    return $false
}

if (-not (Test-Net8DesktopRuntime $excelBits)) {
    [void](Install-Net8DesktopRuntime $excelBits)
} else {
    Write-Host "Da co san .NET 8 Desktop Runtime ($excelBits)." -ForegroundColor Green
}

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
    # Go ExcelPractice khoi DisabledItems neu lan mo truoc bi loi (do thieu .NET 8) khien Excel tu khoa add-in
    $dis = "HKCU:\Software\Microsoft\Office\$ver\Excel\Resiliency\DisabledItems"
    if (Test-Path $dis) {
        try {
            $dProps = (Get-ItemProperty $dis).PSObject.Properties | Where-Object { $_.Name -notlike 'PS*' }
            foreach ($dp in $dProps) {
                if ($dp.Value -is [byte[]]) {
                    $txt = [Text.Encoding]::Unicode.GetString($dp.Value)
                    if ($txt -like "*ExcelPractice*") {
                        Remove-ItemProperty -Path $dis -Name $dp.Name -ErrorAction SilentlyContinue
                    }
                }
            }
        } catch { }
    }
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

# --- Dia chi may chu (ASCII de khong loi font tren PowerShell 5.1) ---
try { [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12 } catch { }
function Normalize-ServerUrl([string]$u) {
    $u = "$u".Trim().Trim('"').TrimEnd('/')
    if ($u -match '/api$') { $u = $u.Substring(0, $u.Length - 4).TrimEnd('/') }
    if ($u -and $u -notmatch '^https?://') { $u = "https://$u" }
    return $u
}
$url = ""
$srvFile = Join-Path $PSScriptRoot "lms-server.txt"
if (Test-Path $srvFile) { $url = Normalize-ServerUrl (Get-Content $srvFile -Raw) }
if (-not $url) {
    $appFile = Join-Path $dest "lms-server.txt"
    if (Test-Path $appFile) { $url = Normalize-ServerUrl (Get-Content $appFile -Raw) }
}
if (-not $url -or $url -match '://(localhost|127\.)') {
    if (-not $Quiet) {
        $url = Normalize-ServerUrl (Read-Host "Nhap dia chi may chu (giao vien cung cap), vi du https://ten-dich-vu.onrender.com")
    }
}
$verSrc = Join-Path $PSScriptRoot "version.txt"
if (Test-Path $verSrc) { Copy-Item $verSrc (Join-Path $dest "version.txt") -Force }
if ($url) {
    # add-in doc file lms-server.txt canh file .xll; dia chi cu/sai trong settings.json se tu bi bo qua khi mo add-in
    Set-Content -Path (Join-Path $dest "lms-server.txt") -Value $url -Encoding UTF8
    $healthy = $false
    try { $r = Invoke-RestMethod -Uri "$url/healthz" -TimeoutSec 45; $healthy = [bool]$r.ok } catch { }
    if ($healthy) { Write-Host "Da ket noi may chu: $url" -ForegroundColor Green }
    else { Write-Host "Chua ket noi duoc $url (may chu co the dang ngu, thu mo lai sau 1 phut) - hoac dia chi khong dung. Kiem tra bang cach mo $url/healthz tren trinh duyet." -ForegroundColor Yellow }
} else {
    Write-Host "Chua co dia chi may chu. Hay chay lai Install.cmd va nhap dia chi do giao vien cung cap." -ForegroundColor Yellow
}
New-Item -ItemType Directory -Force (Join-Path $env:LOCALAPPDATA "ExcelPractice\Inbox") | Out-Null
Write-Host ""
Write-Host "Cài đặt xong." -ForegroundColor Green
Write-Host "Mở Excel: tab 'Practice' sẽ xuất hiện. Bấm đúp một file .expractice hoặc dùng nút 'Bài tập từ LMS...' để vào làm bài."
