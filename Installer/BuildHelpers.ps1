# Ham dung chung cho Build-Release.ps1 (ASCII de khong loi font tren PowerShell 5.1)

function Enable-Tls12 {
    # Windows PowerShell 5.1 mac dinh co the khong bat TLS 1.2 => Invoke-RestMethod toi Render/Vercel loi "Could not create SSL/TLS secure channel"
    try { [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12 } catch { }
}

function Normalize-ServerUrl([string]$u) {
    $u = "$u".Trim().Trim('"').TrimEnd('/')
    if ($u -match '/api$') { $u = $u.Substring(0, $u.Length - 4).TrimEnd('/') }
    if ($u -and $u -notmatch '^https?://') { $u = "https://$u" }
    return $u
}

# Tra ve @{ Ok = $true/$false; Reason = "..." }. Reason la ly do THAT (loi mang, HTML thay vi JSON, ...), khong doan mo.
function Test-ApiServer([string]$Url, [int]$Attempts = 6, [int]$TimeoutSec = 30, [int]$WaitSec = 5) {
    Enable-Tls12
    $reason = ""
    for ($i = 1; $i -le $Attempts; $i++) {
        try {
            $r = Invoke-RestMethod -Uri "$Url/healthz" -TimeoutSec $TimeoutSec -ErrorAction Stop
            if ($r -is [string] -or $null -eq $r.ok) {
                $head = "$r".Trim(); if ($head.Length -gt 80) { $head = $head.Substring(0, 80) }
                return @{ Ok = $false; Reason = "Dia chi tra ve noi dung khong phai JSON cua may chu API (bat dau bang: '$head'). Day thuong la dia chi TRANG WEB (Vercel), khong phai may chu API (Render)." }
            }
            if ($r.ok) { return @{ Ok = $true; Reason = "" } }
            $reason = "may chu tra ve ok=false"
        } catch {
            $reason = $_.Exception.Message
            if ($_.Exception.Response -and [int]$_.Exception.Response.StatusCode -eq 404) {
                return @{ Ok = $false; Reason = "Dia chi tra ve 404 cho /healthz. Day khong phai may chu API (co the la dia chi trang web Vercel)." }
            }
        }
        if ($i -lt $Attempts) { Start-Sleep -Seconds $WaitSec }
    }
    return @{ Ok = $false; Reason = "Khong ket noi duoc sau $Attempts lan thu. Loi cuoi: $reason" }
}

# Kiem tra da chep DU file nguon truoc khi build (thieu file => hang tram loi bien dich kho hieu).
function Assert-SourceComplete([string]$Root) {
    $need = @(
        @{ File = "AddIn\KahootControls.cs";      Why = "dinh nghia KButton/KTile/KPlate/KBadge/KLeaderboard" },
        @{ File = "AddIn\ServerAddressForm.cs";   Why = "hop hoi dia chi may chu" },
        @{ File = "AddIn\LivePaneControl.cs";     Why = "giao dien phong thi dau" },
        @{ File = "AddIn\LmsForm.cs";             Why = "cua so bai tap LMS" },
        @{ File = "Core\ExamLibrary.cs";          Why = "FindWorkingServerAsync / NormalizeServerUrl" },
        @{ File = "Core\LiveClient.cs";           Why = "CheckServerAsync" },
        @{ File = "Core\LmsClient.cs";            Why = "LoginStudent / StudentSession" }
    )
    $missing = @()
    foreach ($n in $need) { if (-not (Test-Path (Join-Path $Root $n.File))) { $missing += "  - $($n.File)  ($($n.Why))" } }
    if ($missing.Count -gt 0) { throw "Thieu file nguon (chep du bo addin-tron-bo vao thu muc du an):`n$($missing -join "`n")" }

    $lex = Get-Content (Join-Path $Root "Core\ExamLibrary.cs") -Raw
    if ($lex -notmatch 'FindWorkingServerAsync') { throw "Core\ExamLibrary.cs la ban CU (thieu FindWorkingServerAsync). Chep de file moi tu addin-tron-bo." }

    # Moi kieu chi duoc dinh nghia MOT lan (neu chep trung file o 2 thu muc se bao loi CS0101 hang loat)
    $types = @("KButton", "KTile", "KPlate", "KCard", "KBadge", "KLeaderboard", "ServerAddressForm", "KStyle")
    $files = Get-ChildItem (Join-Path $Root "AddIn"), (Join-Path $Root "Core") -Recurse -File -Filter *.cs |
        Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' }
    foreach ($t in $types) {
        $hits = @($files | Select-String -Pattern "\b(class|struct|record)\s+$t\b" | ForEach-Object { $_.Path } | Sort-Object -Unique)
        if ($hits.Count -gt 1) { throw "Kieu '$t' bi dinh nghia $($hits.Count) lan:`n  $($hits -join "`n  ")`nXoa ban trung roi build lai." }
    }
}

# Chay dotnet, ghi log day du ra file, neu loi thi in ra ~15 dong loi dau tien (khong bat nguoi dung lan tim trong hang tram dong).
function Invoke-DotnetLogged([string]$Title, [string[]]$DotnetArgs, [string]$Log) {
    Write-Host $Title
    $old = $ErrorActionPreference
    $ErrorActionPreference = "Continue"      # tranh PowerShell 5.1 bien dong stderr cua dotnet thanh loi ket thuc
    try { & dotnet @DotnetArgs 2>&1 | ForEach-Object { "$_" } | Tee-Object -FilePath $Log | Out-Host }
    finally { $ErrorActionPreference = $old }
    if ($LASTEXITCODE -ne 0) {
        Write-Host ""
        Write-Host "==== CAC LOI DAU TIEN ====" -ForegroundColor Red
        $errs = @(Select-String -Path $Log -Pattern ': error ' | ForEach-Object { $_.Line.Trim() } | Select-Object -Unique | Select-Object -First 15)
        if ($errs.Count -eq 0) { $errs = @(Get-Content $Log -Tail 15) }
        $errs | ForEach-Object { Write-Host $_ -ForegroundColor Red }
        throw "$Title THAT BAI. Gui cho nguoi ho tro file log day du: $Log"
    }
}


# Tim file .xll cua add-in sau khi publish. ExcelDna 1.8 ghi file dong goi (-packed.xll) vao <bin>\Release\net8.0-windows\publish\,
# KHONG nhat thiet nam trong thu muc -o cua "dotnet publish". Chi nhan file moi tao trong lan build nay (tranh dung nham file cu).
# Tra ve @{ Path; Packed; Dir } hoac throw voi danh sach nhung gi da tim.
function Find-AddInXll([string]$Root, [string]$OutDir, [datetime]$Since) {
    $bin = Join-Path $Root "AddIn\bin\Release\net8.0-windows"
    $dirs = @((Join-Path $OutDir "_publish"), (Join-Path $bin "publish"), $bin)
    foreach ($d in $dirs) {
        if (-not (Test-Path $d)) { continue }
        $f = Get-ChildItem $d -Filter "*AddIn64-packed.xll" -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -ge $Since } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if ($f) { return @{ Path = $f.FullName; Packed = $true; Dir = $d } }
    }
    foreach ($d in $dirs) {
        if (-not (Test-Path $d)) { continue }
        $f = Get-ChildItem $d -Filter "*AddIn64.xll" -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -ge $Since } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if ($f) { return @{ Path = $f.FullName; Packed = $false; Dir = $d } }
    }
    $seen = @()
    foreach ($d in $dirs) { if (Test-Path $d) { $seen += Get-ChildItem $d -Filter "*.xll" -ErrorAction SilentlyContinue | ForEach-Object { "  - $($_.FullName)  ($($_.LastWriteTime))" } } }
    $msg = "Khong tim thay file .xll moi tao sau khi publish.`nDa tim trong:`n  - " + ($dirs -join "`n  - ")
    if ($seen.Count -gt 0) { $msg += "`nCac file .xll dang co (co the la ban cu):`n" + ($seen -join "`n") } else { $msg += "`n(khong co file .xll nao)" }
    throw $msg
}
