<# Được gọi khi học viên bấm đúp file .mospractice/.expractice hoặc bấm link mospractice:// (hoặc excelpractice:// cũ) trên LMS.
   Việc của script: đưa gói bài tập vào thư mục Inbox rồi mở Excel; add-in thấy gói trong Inbox sẽ tự mở bài. #>
param([string]$Arg)
$ErrorActionPreference = "Stop"

function Test-PackageUrlAllowed([string]$PackageUrl, [string]$ServerFile) {
    if (-not (Test-Path $ServerFile)) { return $false }
    try {
        $srv = [Uri]((Get-Content $ServerFile -Raw).Trim().TrimEnd('/'))
        $pkg = [Uri]$PackageUrl
        return (($pkg.Scheme -eq 'https') -or ($pkg.Scheme -eq 'http')) -and ($pkg.Host -ieq $srv.Host) -and ($pkg.Port -eq $srv.Port)
    } catch { return $false }
}
Add-Type -AssemblyName System.Web
$inbox = Join-Path $env:LOCALAPPDATA "MosPractice\Inbox"
New-Item -ItemType Directory -Force $inbox | Out-Null
try {
    if ($Arg -like "mospractice://*" -or $Arg -like "excelpractice://*") {
        $uri = [System.Uri]$Arg
        $q = [System.Web.HttpUtility]::ParseQueryString($uri.Query)
        $pkg = $q["package"]; $tok = $q["token"]
        if (-not $pkg) { throw "Link thiếu tham số package" }
        if (-not (Test-PackageUrlAllowed $pkg (Join-Path $PSScriptRoot "lms-server.txt"))) { throw "Từ chối: link trỏ tới máy chủ khác máy chủ LMS đã cấu hình cho add-in này ($pkg)." }
        $headers = @{}; if ($tok) { $headers["Authorization"] = "Bearer $tok" }
        $dest = Join-Path $inbox ("dl_" + [guid]::NewGuid().ToString("N").Substring(0, 8) + ".mospractice")
        Invoke-WebRequest -Uri $pkg -Headers $headers -OutFile $dest -UseBasicParsing
    }
    elseif ($Arg -and (Test-Path $Arg)) {
        Copy-Item $Arg (Join-Path $inbox ([guid]::NewGuid().ToString("N").Substring(0, 6) + "_" + [IO.Path]::GetFileName($Arg))) -Force
    }
    else { throw "Không hiểu tham số: $Arg" }
}
catch {
    Add-Type -AssemblyName PresentationFramework
    [System.Windows.MessageBox]::Show("Không mở được bài tập: " + $_.Exception.Message, "MosPractice") | Out-Null
    exit 1
}
if (-not (Get-Process excel -ErrorAction SilentlyContinue)) { Start-Process "excel.exe" }
