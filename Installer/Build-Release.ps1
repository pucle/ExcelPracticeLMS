<# Giáo viên chạy MỘT LẦN để tạo gói cài đặt cho học viên (không cần học viên dùng terminal).
   Yêu cầu: .NET 8 SDK trên máy giáo viên.   Chạy:  powershell -ExecutionPolicy Bypass -File Installer\Build-Release.ps1 [-ServerUrl https://lms.truong.edu.vn]
   Kết quả: Release\ExcelPractice-Student.zip  (gửi cho học viên: giải nén, bấm đúp Install.cmd)
            Release\GradeCli\                  (công cụ dòng lệnh chấm bài / đóng gói, dùng cho giáo viên và server LMS) #>
param([string]$ServerUrl = "", [switch]$SkipCheck, [switch]$KeepBuildCache, [switch]$Base)
$ErrorActionPreference = "Stop"
if (-not $PSScriptRoot) { $PSScriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path }
if (-not (Test-Path (Join-Path $PSScriptRoot "BuildHelpers.ps1"))) { throw "Thieu file Installer\BuildHelpers.ps1 (di kem Build-Release.ps1). Chep du thu muc Installer tu goi addin-tron-bo." }
. (Join-Path $PSScriptRoot "BuildHelpers.ps1")
Write-Host "Build-Release.ps1 phien ban 4 (tim .xll trong bin\...\publish; -Base tao goi goc de LMS tu gan dia chi may chu)" -ForegroundColor Cyan

# -Base: tao goi GOC khong co dia chi may chu. LMS se tu gan dia chi dung vao goi moi khi hoc vien bam "Tai add-in",
# nen khong can build lai khi doi may chu. (Dung cho GitHub Actions hoac build mot lan roi tai len LMS.)
if ($Base) {
    Write-Host "Che do -Base: khong nhung dia chi may chu (LMS se gan khi hoc vien tai)." -ForegroundColor Cyan
} else {
    # --- 0. Dia chi MAY CHU API (Render): bat buoc, kiem tra that, neu khong hoc vien se bi loi 404 / khong ket noi ---
    $ServerUrl = Normalize-ServerUrl $ServerUrl
    if (-not $ServerUrl) {
        $ServerUrl = Normalize-ServerUrl (Read-Host "Nhap dia chi MAY CHU API (Render), vi du https://ten-dich-vu.onrender.com (KHONG phai dia chi Vercel)")
    }
    if (-not $ServerUrl) { throw "Can dia chi may chu API. Chay lai voi: -ServerUrl https://ten-dich-vu.onrender.com" }
    if (-not $SkipCheck) {
        if ($ServerUrl -match '://(localhost|127\.)') { throw "Khong dung localhost cho goi gui hoc vien. Dung dia chi Render (hoac them -SkipCheck neu chi thu tren may nay)." }
        Write-Host "Kiem tra $ServerUrl/healthz (may chu Render co the can ~40 giay de thuc day)..."
        $chk = Test-ApiServer $ServerUrl
        if (-not $chk.Ok) { throw "May chu $ServerUrl chua dung: $($chk.Reason)`nMo $ServerUrl/healthz tren trinh duyet: phai thay {""ok"":true,...}. Neu chi build thu tren may nay, them -SkipCheck." }
        Write-Host "May chu hoat dong: $ServerUrl" -ForegroundColor Green
    }
}

# --- 1. Kiem tra moi truong va du file nguon ---
$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$dotnetVer = ""
try { $dotnetVer = (& dotnet --version 2>$null | Select-Object -First 1) } catch { }
if (-not $dotnetVer) { throw "Khong tim thay dotnet. Cai .NET 8 SDK (https://dotnet.microsoft.com/download/dotnet/8.0) roi mo lai PowerShell." }
if ([int]($dotnetVer.Split('.')[0]) -lt 8) { throw "Can .NET SDK 8 tro len (dang co $dotnetVer)." }
Assert-SourceComplete $root
foreach ($f in @("Installer\launcher.ps1", "Installer\Install.cmd", "Installer\Install-MosPractice.ps1", "Installer\Install-ExcelPractice.ps1", "Installer\Uninstall-MosPractice.ps1", "Installer\Uninstall-ExcelPractice.ps1", "Installer\README-HocVien.txt", "AddIn\Exams")) {
    if (-not (Test-Path (Join-Path $root $f))) { throw "Thieu $f trong du an (can de dong goi cho hoc vien)." }
}

$out = Join-Path $root "Release"
try {
    if (Test-Path $out) { Remove-Item $out -Recurse -Force }
    New-Item -ItemType Directory $out | Out-Null
} catch {
    throw "Khong xoa/tao duoc thu muc $out ($($_.Exception.Message)). Dong Excel, Explorer, file zip dang mo trong thu muc Release roi chay lai."
}
$logDir = Join-Path $out "logs"
New-Item -ItemType Directory $logDir | Out-Null

if (-not $KeepBuildCache) {
    # bin/obj cu (tu lan chep file do dang) hay gay loi la: xoa de build sach
    foreach ($p in @("AddIn", "Core", "Tools\GradeCli")) {
        foreach ($d in @("bin", "obj")) { $x = Join-Path $root "$p\$d"; if (Test-Path $x) { Remove-Item $x -Recurse -Force -ErrorAction SilentlyContinue } }
    }
}

# Doc phien ban chuan SemVer tu file VERSION (vd: 1.2.0 -> 1.2.0.<run_number>)
$baseVer = "1.2.0"
$verFile = Join-Path $root "VERSION"
if (Test-Path $verFile) {
    $rawVer = (Get-Content $verFile -Raw).Trim()
    if ($rawVer -match '^\d+\.\d+\.\d+$') { $baseVer = $rawVer }
}
$buildNum = if ($env:GITHUB_RUN_NUMBER -and $env:GITHUB_RUN_NUMBER -match '^\d+$') { $env:GITHUB_RUN_NUMBER } else { "0" }
$ver = "$baseVer.$buildNum"
$gitCommit = if ($env:GITHUB_SHA) { $env:GITHUB_SHA.Substring(0, [Math]::Min(10, $env:GITHUB_SHA.Length)) } else {
    try { (& git rev-parse --short HEAD 2>$null | Select-Object -First 1).Trim() } catch { "local" }
}
$buildUtc = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")
Write-Host "Phien ban build (nguon su that duy nhat): v$ver (commit=$gitCommit, utc=$buildUtc)" -ForegroundColor Cyan

$verProps = @("-p:Version=$ver", "-p:AssemblyVersion=$ver", "-p:FileVersion=$ver", "-p:InformationalVersion=$ver", "-p:GitCommit=$gitCommit", "-p:BuildTimeUtc=$buildUtc", "-p:EnableSourceControlManagerQueries=false")
$buildStarted = (Get-Date).AddSeconds(-5)
Invoke-DotnetLogged "1/6 Build add-in (Release)..." (@("publish", "$root\AddIn\MosPractice.AddIn.csproj", "-c", "Release", "-o", "$out\_publish") + $verProps) (Join-Path $logDir "addin.log")
Invoke-DotnetLogged "2/6 Build cong cu dong lenh..." (@("publish", "$root\Tools\GradeCli\MosPractice.Cli.csproj", "-c", "Release", "-o", "$out\GradeCli") + $verProps) (Join-Path $logDir "gradecli.log")
Invoke-DotnetLogged "3/6 Build MosPractice Desktop self-contained (khong can cai .NET)..." (@("publish", "$root\Desktop\MosPractice.Desktop\MosPractice.Desktop.csproj", "-c", "Release", "-r", "win-x64", "--self-contained", "true", "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true", "-o", "$out\_desktop") + $verProps) (Join-Path $logDir "desktop.log")

# Dong goi Payload (Desktop.exe + Samples + version) nhung thang vao MosPractice-Setup.exe (1 file duy nhat!)
$payloadStage = Join-Path $out "_payload_stage"
New-Item -ItemType Directory -Force "$payloadStage\Exams" | Out-Null
if (Test-Path "$out\_desktop\MosPractice.Desktop.exe") {
    Copy-Item "$out\_desktop\MosPractice.Desktop.exe" $payloadStage -Force
}
if (Test-Path "$root\Desktop\MosPractice.Desktop\ui") {
    Copy-Item "$root\Desktop\MosPractice.Desktop\ui" "$payloadStage\ui" -Recurse -Force
}
Copy-Item "$root\AddIn\Exams\Samples" "$payloadStage\Exams\Samples" -Recurse -Force
Set-Content -Path "$payloadStage\version.txt" -Value $ver -Encoding ASCII
if (-not $Base -and $ServerUrl) {
    Set-Content -Path "$payloadStage\lms-server.txt" -Value $ServerUrl -Encoding UTF8
}
$embeddedZip = "$root\Desktop\MosPractice.Setup\MosPracticePayload.zip"
if (Test-Path $embeddedZip) { Remove-Item $embeddedZip -Force }
Compress-Archive -Path "$payloadStage\*" -DestinationPath $embeddedZip -Force

Invoke-DotnetLogged "4/6 Build trinh cai dat 1-Click MosPractice-Setup.exe..." (@("publish", "$root\Desktop\MosPractice.Setup\MosPractice.Setup.csproj", "-c", "Release", "-r", "win-x64", "--self-contained", "true", "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true", "-o", "$out\_setup") + $verProps) (Join-Path $logDir "setup.log")
if (Test-Path $embeddedZip) { Remove-Item $embeddedZip -Force }
Remove-Item $payloadStage -Recurse -Force -ErrorAction SilentlyContinue
if (Test-Path "$out\_setup\MosPractice-Setup.exe") {
    Copy-Item "$out\_setup\MosPractice-Setup.exe" "$out\MosPractice-Setup.exe" -Force
    $setupSha = (Get-FileHash "$out\MosPractice-Setup.exe" -Algorithm SHA256).Hash.ToLower()
    Set-Content -Path "$out\MosPractice-Setup.exe.sha256" -Value "$setupSha  MosPractice-Setup.exe" -Encoding ASCII
}

# --- CI Version Parity Check: bao loi ngay neu bat ky tep thuc thi nao lech phien ban ---
foreach ($binCheck in @("$out\_desktop\MosPractice.Desktop.exe", "$out\MosPractice-Setup.exe")) {
    if (Test-Path $binCheck) {
        $fvi = [Diagnostics.FileVersionInfo]::GetVersionInfo($binCheck)
        $actualVer = $fvi.FileVersion
        if ($actualVer -ne $ver) {
            throw "VERSION PARITY CHECK FAILED: $(Split-Path -Leaf $binCheck) co FileVersion='$actualVer', khac voi nguon su that '$ver'!"
        }
        Write-Host "[OK] Version parity verified: $(Split-Path -Leaf $binCheck) == v$actualVer" -ForegroundColor Green
    }
}

Write-Host "5/6 Gom gói học viên..."
$stu = Join-Path $out "MosPractice-Student"
$app = Join-Path $stu "app"
New-Item -ItemType Directory -Force $app | Out-Null
$xll = Find-AddInXll $root $out $buildStarted
if ($xll.Packed) {
    Copy-Item $xll.Path (Join-Path $app "MosPractice.xll")
    Copy-Item $xll.Path (Join-Path $app "MosPractice64.xll")
    # Kem them ban 32-bit (*AddIn-packed.xll) de Install-MosPractice.ps1 tu chon dung ban cho Excel 32-bit/64-bit
    $xll32 = Get-ChildItem $xll.Dir -Filter "*AddIn-packed.xll" -ErrorAction SilentlyContinue | Where-Object { $_.Name -notlike "*AddIn64*" } | Select-Object -First 1
    if ($xll32) {
        Copy-Item $xll32.FullName (Join-Path $app "MosPractice32.xll")
        Write-Host "Dung ca 2 ban dong goi: 64-bit + 32-bit ($($xll32.Name))"
    } else {
        Write-Host "Dung file add-in dong goi 64-bit: $($xll.Path)"
    }
} else {
    # Khong co ban "packed": chep ca thu muc build (xll + dna + dll) va doi ten CA BA file xll/dna/deps.json cung ten goc
    Write-Host "Khong co ban dong goi, dung ban roi: $($xll.Path)" -ForegroundColor Yellow
    Get-ChildItem $xll.Dir -Exclude "publish" | Copy-Item -Destination $app -Recurse -Force
    $base = [IO.Path]::GetFileNameWithoutExtension($xll.Path)
    foreach ($ext in @("xll", "dna")) {
        $f = Join-Path $app "$base.$ext"
        if (Test-Path $f) { Rename-Item $f "MosPractice.$ext" }
    }
    $deps = Join-Path $app "$base.deps.json"
    if (Test-Path $deps) { Rename-Item $deps "MosPractice.deps.json" }
}
Copy-Item "$root\AddIn\Exams" (Join-Path $app "Exams") -Recurse -Force
if (Test-Path "$root\OfficeAddin\manifest.xml") {
    New-Item -ItemType Directory -Force (Join-Path $app "OfficeAddin") | Out-Null
    Copy-Item "$root\OfficeAddin\manifest.xml" (Join-Path $app "OfficeAddin\manifest.xml") -Force
}
Copy-Item "$PSScriptRoot\launcher.ps1" $app
# Dong goi rieng MosPractice-Desktop-win-x64.zip (~65MB) de tai truc tiep tu GitHub CDN, giu goi Add-in (~4MB) sieu nhe cho Render!
if (Test-Path "$out\_desktop\MosPractice.Desktop.exe") {
    $deskStage = Join-Path $out "MosPractice-Desktop-win-x64"
    New-Item -ItemType Directory -Force $deskStage | Out-Null
    Copy-Item "$out\_desktop\MosPractice.Desktop.exe" $deskStage -Force
    Copy-Item "$root\AddIn\Exams\Samples" (Join-Path $deskStage "Samples") -Recurse -Force
    Compress-Archive -Path "$deskStage\*" -DestinationPath "$out\MosPractice-Desktop-win-x64.zip" -Force
}
Copy-Item "$PSScriptRoot\Install.cmd", "$PSScriptRoot\Install-MosPractice.ps1", "$PSScriptRoot\Install-ExcelPractice.ps1", "$PSScriptRoot\Uninstall-MosPractice.ps1", "$PSScriptRoot\Uninstall-ExcelPractice.ps1", "$PSScriptRoot\README-HocVien.txt" $stu
# Ghi dia chi may chu vao CA goi cai dat va thu muc app (add-in doc file nay canh file .xll)
if (-not $Base) {
    Set-Content -Path (Join-Path $stu "lms-server.txt") -Value $ServerUrl -Encoding UTF8
    Set-Content -Path (Join-Path $app "lms-server.txt") -Value $ServerUrl -Encoding UTF8
    Write-Host "Da nhung dia chi may chu vao goi: $ServerUrl"
}
# Ghi phien ban vao CA thu muc cai dat va thu muc app (de add-in doc duoc phien ban hien tai khi kiem tra cap nhat)
Set-Content -Path (Join-Path $stu "version.txt") -Value $ver -Encoding ASCII
Set-Content -Path (Join-Path $app "version.txt") -Value $ver -Encoding ASCII
if ($env:GITHUB_REPOSITORY) {
    Set-Content -Path (Join-Path $app "github-repo.txt") -Value $env:GITHUB_REPOSITORY.Trim() -Encoding ASCII
}

Write-Host "6/6 Nén..."
$zipName = if ($Base) { "MosPractice-Student-base.zip" } else { "MosPractice-Student.zip" }
Compress-Archive -Path "$stu\*" -DestinationPath "$out\$zipName" -Force
Remove-Item "$out\_publish", "$out\_desktop", "$out\_setup" -Recurse -Force -ErrorAction SilentlyContinue
$sha = (Get-FileHash "$out\$zipName" -Algorithm SHA256).Hash.ToLower()
Set-Content -Path "$out\$zipName.sha256" -Value "$sha  $zipName" -Encoding ASCII
Write-Host "XONG: $out\$zipName  (SHA-256: $sha)"
