<# Cài MosPractice (Word · Excel · PowerPoint) cho học viên: KHÔNG cần quyền admin.
   - Tự di chuyển dữ liệu cũ từ %LOCALAPPDATA%\ExcelPractice và Documents\ExcelPracticeFiles sang MosPractice (không mất bài/cấu hình).
   - Chép ứng dụng vào %LOCALAPPDATA%\MosPractice\App và gỡ đăng ký bản cũ sạch sẽ.
   - Đăng ký lối tắt Desktop/Start Menu, giao thức mospractice://, gói .mospractice (tương thích ngược tệp cũ).
   - Tự đăng ký phần mở rộng Excel khi có Microsoft Excel (không bắt đóng Office nếu bạn chỉ dùng Word/PowerPoint). #>
param([switch]$Quiet)
$ErrorActionPreference = "Stop"
try { [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false) } catch { }
$src = Join-Path $PSScriptRoot "app"
if (-not (Test-Path $src)) { throw "Không tìm thấy thư mục 'app' cạnh tệp cài đặt." }
$excelRunning = @(Get-Process excel -ErrorAction SilentlyContinue).Count -gt 0
if ($excelRunning -and -not $Quiet) {
    Write-Host "Lưu ý: Microsoft Excel đang mở." -ForegroundColor Yellow
    Write-Host "  • Word và PowerPoint vẫn cài và sử dụng ngay mà không cần đóng Excel."
    Write-Host "  • Nhấn Y để đóng Excel nhẹ nhàng (Excel sẽ hỏi lưu tệp chưa lưu), hoặc Enter để tiếp tục (phần mở rộng Excel sẽ áp dụng sau khi mở lại Excel)."
    $ans = Read-Host "Đóng Excel ngay? (Y/N, mặc định N)"
    if ($ans -match '^[Yy]') {
        Get-Process excel -ErrorAction SilentlyContinue | ForEach-Object {
            $_.CloseMainWindow() | Out-Null
            $_.WaitForExit(5000) | Out-Null
        }
    }
}

# --- Di chuyen du lieu tu ban cu ExcelPractice -> MosPractice (khong mat cau hinh / lich su / bai tap) ---
$legacyRoot = Join-Path $env:LOCALAPPDATA "ExcelPractice"
$newRoot = Join-Path $env:LOCALAPPDATA "MosPractice"
$dest = Join-Path $newRoot "App"
New-Item -ItemType Directory -Force $dest | Out-Null

if (Test-Path $legacyRoot) {
    foreach ($fName in @("settings.json", "lms-server.txt", "history.json")) {
        $s = Join-Path $legacyRoot $fName
        $d = Join-Path $newRoot $fName
        if ((Test-Path $s) -and -not (Test-Path $d)) { Copy-Item $s $d -Force -ErrorAction SilentlyContinue }
    }
    $oldAppSrv = Join-Path $legacyRoot "App\lms-server.txt"
    $newAppSrv = Join-Path $dest "lms-server.txt"
    if ((Test-Path $oldAppSrv) -and -not (Test-Path $newAppSrv)) { Copy-Item $oldAppSrv $newAppSrv -Force -ErrorAction SilentlyContinue }
    foreach ($sub in @("Exams", "Inbox", "History")) {
        $sSub = Join-Path $legacyRoot $sub
        $dSub = Join-Path $newRoot $sub
        if (Test-Path $sSub) {
            New-Item -ItemType Directory -Force $dSub | Out-Null
            Get-ChildItem $sSub -File -ErrorAction SilentlyContinue | ForEach-Object {
                $dstFile = Join-Path $dSub $_.Name
                if (-not (Test-Path $dstFile)) { Copy-Item $_.FullName $dstFile -Force -ErrorAction SilentlyContinue }
            }
        }
    }
}
$docs = [Environment]::GetFolderPath("MyDocuments")
$oldFilesDir = Join-Path $docs "ExcelPracticeFiles"
$newFilesDir = Join-Path $docs "MosPracticeFiles"
if ((Test-Path $oldFilesDir) -and -not (Test-Path $newFilesDir)) {
    New-Item -ItemType Directory -Force $newFilesDir | Out-Null
    Copy-Item "$oldFilesDir\*" $newFilesDir -Recurse -Force -ErrorAction SilentlyContinue
}

Copy-Item "$src\*" $dest -Recurse -Force
Get-ChildItem $dest -Recurse -File | Unblock-File

# --- Tu dong nhan dien Excel 32-bit hay 64-bit de nap dung file .xll ---
function Get-ExcelBitness {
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
$xll64 = Join-Path $dest "MosPractice64.xll"
$xll32 = Join-Path $dest "MosPractice32.xll"
$xll = Join-Path $dest "MosPractice.xll"
if ($excelBits -eq "x86" -and (Test-Path $xll32)) {
    Copy-Item $xll32 $xll -Force -ErrorAction SilentlyContinue
    Write-Host "Phát hiện Microsoft Excel 32-bit -> chọn phần mở rộng 32-bit." -ForegroundColor Cyan
} elseif (Test-Path $xll64) {
    Copy-Item $xll64 $xll -Force -ErrorAction SilentlyContinue
    Write-Host "Phát hiện Microsoft Excel 64-bit -> chọn phần mở rộng 64-bit." -ForegroundColor Cyan
}
Unblock-File $xll -ErrorAction SilentlyContinue

# --- Kiem tra & TU DONG CAI .NET 8 Desktop Runtime khop bitness Excel (x64 / x86) ---
try { [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12 } catch { }

function Test-Net8DesktopRuntime([string]$Bits) {
    $localDotnet = Join-Path $env:LOCALAPPDATA "MosPractice\dotnet\shared\Microsoft.WindowsDesktop.App"
    $dirs = if ($Bits -eq "x86") {
        @("${env:ProgramFiles(x86)}\dotnet\shared\Microsoft.WindowsDesktop.App", "$env:LOCALAPPDATA\Microsoft\dotnet\shared\Microsoft.WindowsDesktop.App", $localDotnet)
    } else {
        @("$env:ProgramFiles\dotnet\shared\Microsoft.WindowsDesktop.App", "$env:LOCALAPPDATA\Microsoft\dotnet\shared\Microsoft.WindowsDesktop.App", $localDotnet)
    }
    foreach ($d in $dirs) {
        if ((Test-Path $d) -and (@(Get-ChildItem $d -Directory -Filter "8.*" -ErrorAction SilentlyContinue).Count -gt 0)) {
            return $true
        }
    }
    return $false
}

if (-not (Test-Net8DesktopRuntime $excelBits)) {
    Write-Host "Máy chưa có .NET 8 Desktop Runtime ($excelBits). Đang tự động tải và cài đặt..." -ForegroundColor Yellow
    $installedNet8 = $false
    $winget = Get-Command winget -ErrorAction SilentlyContinue
    if ($winget) {
        try {
            $arch = if ($excelBits -eq "x86") { "x86" } else { "x64" }
            & winget install --id Microsoft.DotNet.DesktopRuntime.8 --architecture $arch --silent --accept-package-agreements --accept-source-agreements 2>$null | Out-Null
            if (Test-Net8DesktopRuntime $excelBits) { $installedNet8 = $true }
        } catch { }
    }
    if (-not $installedNet8) {
        try {
            $meta = Invoke-RestMethod -Uri "https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/8.0/releases.json" -TimeoutSec 30
            $latest = $meta.releases[0].windowsdesktop.files | Where-Object { $_.rid -eq "win-$excelBits" -and $_.name -like "*.exe" } | Select-Object -First 1
            if ($latest -and $latest.url) {
                $tmpExe = Join-Path $env:TEMP ("windowsdesktop-runtime-8-win-" + $excelBits + ".exe")
                Write-Host "Đang tải bộ cài .NET 8 Desktop Runtime ($excelBits)..." -ForegroundColor Cyan
                Invoke-WebRequest -Uri $latest.url -OutFile $tmpExe -UseBasicParsing -TimeoutSec 180
                Write-Host "Đang cài đặt .NET 8 Desktop Runtime (vui lòng chờ 15-30 giây)..." -ForegroundColor Cyan
                $p = Start-Process -FilePath $tmpExe -ArgumentList "/install", "/quiet", "/norestart" -Wait -PassThru
                Remove-Item $tmpExe -Force -ErrorAction SilentlyContinue
                if ($p.ExitCode -eq 0 -or $p.ExitCode -eq 3010 -or (Test-Net8DesktopRuntime $excelBits)) { $installedNet8 = $true }
            }
        } catch {
            Write-Host "Khong cai duoc ban .exe (co the khong co quyen Admin), chuyen sang ban portable khong can quyen Admin..." -ForegroundColor Yellow
        }
    }
    # Fallback 100% KHONG CAN QUYEN ADMIN: tai goi .zip portable (.NET 8 Runtime + WindowsDesktop) vao %LOCALAPPDATA%\MosPractice\dotnet
    if (-not $installedNet8) {
        try {
            $meta = Invoke-RestMethod -Uri "https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/8.0/releases.json" -TimeoutSec 30
            $dotnetLocal = Join-Path $newRoot "dotnet"
            New-Item -ItemType Directory -Force $dotnetLocal | Out-Null
            $rtZip = $meta.releases[0].runtime.files | Where-Object { $_.rid -eq "win-$excelBits" -and $_.name -like "*.zip" } | Select-Object -First 1
            $wdZip = $meta.releases[0].windowsdesktop.files | Where-Object { $_.rid -eq "win-$excelBits" -and $_.name -like "*.zip" } | Select-Object -First 1
            foreach ($pkg in @($rtZip, $wdZip)) {
                if ($pkg -and $pkg.url) {
                    $tmpZ = Join-Path $env:TEMP $pkg.name
                    Write-Host "Dang tai goi portable $($pkg.name) (khong can Admin)..." -ForegroundColor Cyan
                    Invoke-WebRequest -Uri $pkg.url -OutFile $tmpZ -UseBasicParsing -TimeoutSec 180
                    Expand-Archive -Path $tmpZ -DestinationPath $dotnetLocal -Force
                    Remove-Item $tmpZ -Force -ErrorAction SilentlyContinue
                }
            }
            $envName = if ($excelBits -eq "x86") { "DOTNET_ROOT(x86)" } else { "DOTNET_ROOT" }
            [Environment]::SetEnvironmentVariable($envName, $dotnetLocal, "User")
            if (Test-Net8DesktopRuntime $excelBits) { $installedNet8 = $true }
        } catch {
            Write-Host "Loi khi tai ban portable .NET 8: $($_.Exception.Message)" -ForegroundColor Red
        }
    }
    if ($installedNet8) {
        Write-Host "Da cai xong .NET 8 Desktop Runtime ($excelBits)!" -ForegroundColor Green
    } else {
        Write-Host "Chua tu cai duoc .NET 8 Desktop Runtime ($excelBits). Ban van co the dung MosPractice Desktop (tu dong goi san runtime, khong can .NET)." -ForegroundColor Yellow
    }
}

# --- Tai & cai / cap nhat MosPractice.Desktop.exe (3 mon Word/Excel/PowerPoint) vao %LOCALAPPDATA%\MosPractice\App ---
$desktopExe = Join-Path $dest "MosPractice.Desktop.exe"
$needDownloadDesktop = -not (Test-Path (Join-Path $src "MosPractice.Desktop.exe"))
if ($needDownloadDesktop) {
    try {
        $ghRepo = ""
        $repoFile = Join-Path $dest "github-repo.txt"
        if (Test-Path $repoFile) { $ghRepo = (Get-Content $repoFile -Raw).Trim() }
        if (-not $ghRepo) {
            $earlyUrl = ""
            foreach ($sf in @((Join-Path $PSScriptRoot "lms-server.txt"), (Join-Path $dest "lms-server.txt"))) {
                if ((Test-Path $sf) -and -not $earlyUrl) { $earlyUrl = (Get-Content $sf -Raw).Trim().TrimEnd('/') }
            }
            if (-not $earlyUrl) { $earlyUrl = "https://excelpractice.onrender.com" }
            try {
                $info = Invoke-RestMethod -Uri "$earlyUrl/api/addin/info" -TimeoutSec 20
                if ($info -and $info.githubRepo) { $ghRepo = "$($info.githubRepo)".Trim() }
            } catch { }
        }
        if ($ghRepo) {
            $deskZipUrl = "https://github.com/$ghRepo/releases/download/addin-latest/MosPractice-Desktop-win-x64.zip"
            $tmpDeskZip = Join-Path $env:TEMP "MosPractice-Desktop-win-x64.zip"
            Write-Host "Dang tai ung dung MosPractice 3 mon (Word / Excel / PowerPoint) tu GitHub ($ghRepo)..." -ForegroundColor Cyan
            Invoke-WebRequest -Uri $deskZipUrl -OutFile $tmpDeskZip -UseBasicParsing -TimeoutSec 240
            # Dong ban MosPractice.Desktop cu neu dang chay de cap nhat sach
            Get-Process -Name "MosPractice.Desktop" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
            Start-Sleep -Milliseconds 300
            Expand-Archive -Path $tmpDeskZip -DestinationPath $dest -Force
            Remove-Item $tmpDeskZip -Force -ErrorAction SilentlyContinue
            Write-Host "Da cai dat xong MosPractice Desktop cho ca 3 mon Word / Excel / PowerPoint!" -ForegroundColor Green
        } else {
            Write-Host "Khong xac dinh duoc kho GitHub (thieu github-repo.txt). Chi cai Excel Add-in." -ForegroundColor Yellow
        }
    } catch {
        Write-Host "Khong tai duoc MosPractice.Desktop.exe luc nay ($($_.Exception.Message)). Van tiep tuc cai Excel Add-in." -ForegroundColor Yellow
    }
}

# --- Tao cac shortcut co dinh tren Desktop & Start Menu (bam la chay ngay, khong can tim/cai lai) ---
if (Test-Path $desktopExe) {
    Unblock-File $desktopExe -ErrorAction SilentlyContinue
    try {
        $ws = New-Object -ComObject WScript.Shell
        $desktopDir = [Environment]::GetFolderPath("Desktop")
        $startMenuDir = Join-Path ([Environment]::GetFolderPath("Programs")) "MosPractice"
        New-Item -ItemType Directory -Force $startMenuDir | Out-Null

        # 1. Shortcut chinh tren Desktop -> mo ngay bang chon 3 mon Word / Excel / PowerPoint
        $lnk = $ws.CreateShortcut((Join-Path $desktopDir "MosPractice.lnk"))
        $lnk.TargetPath = $desktopExe
        $lnk.Arguments = "--pick-office"
        $lnk.WorkingDirectory = $dest
        $lnk.Description = "MosPractice — Luyen thi MOS Word, Excel, PowerPoint"
        $lnk.Save()

        # 2. Cac shortcut nhanh trong Start Menu cho tung mon & khoi phuc man hinh
        $shortcuts = @(
            @{ name = "MosPractice.lnk"; args = "--pick-office"; desc = "MosPractice — Chon mon Word / Excel / PowerPoint" },
            @{ name = "MosPractice - Word (MO-110).lnk"; args = "--host word"; desc = "Mo nhanh luyen thi MOS Word" },
            @{ name = "MosPractice - Excel (MO-210).lnk"; args = "--host excel"; desc = "Mo nhanh luyen thi MOS Excel" },
            @{ name = "MosPractice - PowerPoint (MO-310).lnk"; args = "--host powerpoint"; desc = "Mo nhanh luyen thi MOS PowerPoint" },
            @{ name = "MosPractice - Khoi phuc man hinh.lnk"; args = "--reset-screen"; desc = "Khoi phuc vung lam viec man hinh Windows" }
        )
        foreach ($scDef in $shortcuts) {
            $sLnk = $ws.CreateShortcut((Join-Path $startMenuDir $scDef.name))
            $sLnk.TargetPath = $desktopExe
            $sLnk.Arguments = $scDef.args
            $sLnk.WorkingDirectory = $dest
            $sLnk.Description = $scDef.desc
            $sLnk.Save()
        }
        Write-Host "Da tao shortcut 'MosPractice' tren Desktop va Start Menu (Word / Excel / PowerPoint)." -ForegroundColor Green
    } catch { }
}

# --- Dang ky nut MosPractice tren Ribbon cua Word, PowerPoint va Excel (Office.js WEF Developer, khong canh bao macro) ---
$manifestPath = Join-Path $dest "OfficeAddin\manifest.xml"
if (Test-Path $manifestPath) {
    try {
        $wefKey = "HKCU:\Software\Microsoft\Office\16.0\WEF\Developer"
        New-Item -Path $wefKey -Force | Out-Null
        New-ItemProperty -Path $wefKey -Name "a4c1d9e0-7b2f-4a1e-9c83-2d5f6e8a1b20" -Value $manifestPath -PropertyType String -Force | Out-Null
        Write-Host "Da dang ky nut MosPractice trong Office Add-ins cho Word, PowerPoint va Excel." -ForegroundColor Green
    } catch { }
}

$launcher = Join-Path $dest "launcher.ps1"

# --- Excel tu nap MosPractice.xll & go dang ky ExcelPractice.xll cu ---
$registered = $false
foreach ($ver in "16.0", "15.0", "14.0") {
    $opt = "HKCU:\Software\Microsoft\Office\$ver\Excel\Options"
    if (-not (Test-Path $opt)) { continue }
    $props = @((Get-ItemProperty $opt).PSObject.Properties | Where-Object { $_.Name -match '^OPEN\d*$' })
    # Go ban cu ExcelPractice.xll neu co
    foreach ($oldP in ($props | Where-Object { "$($_.Value)" -like "*ExcelPractice.xll*" })) {
        Remove-ItemProperty $opt $oldP.Name -ErrorAction SilentlyContinue
    }
    $props = @((Get-ItemProperty $opt).PSObject.Properties | Where-Object { $_.Name -match '^OPEN\d*$' })
    $existing = $props | Where-Object { "$($_.Value)" -like "*MosPractice.xll*" } | Select-Object -First 1
    if ($existing) { Set-ItemProperty $opt $existing.Name "/R `"$xll`"" }
    else {
        $n = 0; while ($props.Name -contains $(if ($n -eq 0) { "OPEN" } else { "OPEN$n" })) { $n++ }
        New-ItemProperty $opt $(if ($n -eq 0) { "OPEN" } else { "OPEN$n" }) -Value "/R `"$xll`"" -PropertyType String -Force | Out-Null
    }
    # Trusted Location moi + don Trusted Location cu
    Remove-Item "HKCU:\Software\Microsoft\Office\$ver\Excel\Security\Trusted Locations\LocationExcelPractice" -Recurse -ErrorAction SilentlyContinue
    $tl = "HKCU:\Software\Microsoft\Office\$ver\Excel\Security\Trusted Locations\LocationMosPractice"
    New-Item -Path $tl -Force | Out-Null
    New-ItemProperty $tl "Path" -Value ($dest + "\") -PropertyType String -Force | Out-Null
    New-ItemProperty $tl "AllowSubFolders" -Value 1 -PropertyType DWord -Force | Out-Null
    New-ItemProperty $tl "Description" -Value "MosPractice" -PropertyType String -Force | Out-Null
    # Go khoi DisabledItems cho ca MosPractice va ExcelPractice
    $dis = "HKCU:\Software\Microsoft\Office\$ver\Excel\Resiliency\DisabledItems"
    if (Test-Path $dis) {
        try {
            $dProps = (Get-ItemProperty $dis).PSObject.Properties | Where-Object { $_.Name -notlike 'PS*' }
            foreach ($dp in $dProps) {
                if ($dp.Value -is [byte[]]) {
                    $txt = [Text.Encoding]::Unicode.GetString($dp.Value)
                    if ($txt -like "*MosPractice*" -or $txt -like "*ExcelPractice*") {
                        Remove-ItemProperty -Path $dis -Name $dp.Name -ErrorAction SilentlyContinue
                    }
                }
            }
        } catch { }
    }
    $registered = $true
}
if (-not $registered) { Write-Host "Không tìm thấy khoá cấu hình Excel (hãy mở Excel một lần rồi chạy lại)." -ForegroundColor Yellow }

# --- Dang ky .mospractice + .expractice (tuong thich nguoc) va mospractice:// + excelpractice:// ---
$cmd = if (Test-Path $desktopExe) {
    "`"$desktopExe`" `"%1`""
} else {
    "powershell.exe -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$launcher`" `"%1`""
}
$cls = "HKCU:\Software\Classes"
New-Item "$cls\.mospractice" -Force | Out-Null; Set-ItemProperty "$cls\.mospractice" "(default)" "MosPractice.Package"
New-Item "$cls\.expractice" -Force | Out-Null; Set-ItemProperty "$cls\.expractice" "(default)" "MosPractice.Package"
New-Item "$cls\MosPractice.Package\shell\open\command" -Force | Out-Null
Set-ItemProperty "$cls\MosPractice.Package" "(default)" "Bài tập MosPractice"
Set-ItemProperty "$cls\MosPractice.Package\shell\open\command" "(default)" $cmd
foreach ($scheme in @("mospractice", "excelpractice")) {
    New-Item "$cls\$scheme\shell\open\command" -Force | Out-Null
    Set-ItemProperty "$cls\$scheme" "(default)" "URL:MosPractice"
    New-ItemProperty "$cls\$scheme" "URL Protocol" -Value "" -PropertyType String -Force | Out-Null
    Set-ItemProperty "$cls\$scheme\shell\open\command" "(default)" $cmd
}

# --- Dia chi may chu ---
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
        $url = Normalize-ServerUrl (Read-Host "Nhập địa chỉ máy chủ (do giáo viên cung cấp), ví dụ https://ten-dich-vu.onrender.com")
    }
}
$verSrc = Join-Path $PSScriptRoot "version.txt"
if (Test-Path $verSrc) { Copy-Item $verSrc (Join-Path $dest "version.txt") -Force }
if ($url) {
    Set-Content -Path (Join-Path $dest "lms-server.txt") -Value $url -Encoding UTF8
    $healthy = $false
    try { $r = Invoke-RestMethod -Uri "$url/healthz" -TimeoutSec 45; $healthy = [bool]$r.ok } catch { }
    if ($healthy) { Write-Host "Đã kết nối máy chủ MosPractice." -ForegroundColor Green }
    else { Write-Host "Chưa kết nối được máy chủ (máy chủ có thể đang khởi động, thử mở lại sau 1 phút)." -ForegroundColor Yellow }
} else {
    Write-Host "Chưa có địa chỉ máy chủ. Bạn vẫn có thể luyện đề mẫu cục bộ hoặc đăng nhập sau trong MosPractice." -ForegroundColor Yellow
}
New-Item -ItemType Directory -Force (Join-Path $newRoot "Inbox") | Out-Null
# Dọn thư mục App cũ của ExcelPractice (giữ lại dữ liệu học tập cũ)
$oldAppDir = Join-Path $legacyRoot "App"
if (Test-Path $oldAppDir) { Remove-Item $oldAppDir -Recurse -Force -ErrorAction SilentlyContinue }
Write-Host ""
Write-Host "Cài đặt MosPractice hoàn tất (hỗ trợ Microsoft Word · Excel · PowerPoint)!" -ForegroundColor Green
Write-Host "• Mở lối tắt 'MosPractice' trên Desktop hoặc Start Menu để chọn môn (Word MO-110 / Excel MO-210 / PowerPoint MO-310)."
Write-Host "• Hoặc bấm 'Mở ngay trong MosPractice' trên Web LMS, hay bấm đúp tệp gói đề .mospractice."
