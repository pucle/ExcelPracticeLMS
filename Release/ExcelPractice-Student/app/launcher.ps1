<# Được gọi khi học viên bấm đúp file .expractice hoặc bấm link excelpractice://open?package=<url>&token=<token> trên LMS.
   Việc của script: đưa gói bài tập vào thư mục Inbox rồi mở Excel; add-in thấy gói trong Inbox sẽ tự mở bài. #>
param([string]$Arg)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Web
$inbox = Join-Path $env:LOCALAPPDATA "ExcelPractice\Inbox"
New-Item -ItemType Directory -Force $inbox | Out-Null
try {
    if ($Arg -like "excelpractice://*") {
        $uri = [System.Uri]$Arg
        $q = [System.Web.HttpUtility]::ParseQueryString($uri.Query)
        $pkg = $q["package"]; $tok = $q["token"]
        if (-not $pkg) { throw "Link thiếu tham số package" }
        $headers = @{}; if ($tok) { $headers["Authorization"] = "Bearer $tok" }
        $dest = Join-Path $inbox ("dl_" + [guid]::NewGuid().ToString("N").Substring(0, 8) + ".expractice")
        Invoke-WebRequest -Uri $pkg -Headers $headers -OutFile $dest -UseBasicParsing
    }
    elseif ($Arg -and (Test-Path $Arg)) {
        Copy-Item $Arg (Join-Path $inbox ([guid]::NewGuid().ToString("N").Substring(0, 6) + "_" + [IO.Path]::GetFileName($Arg))) -Force
    }
    else { throw "Không hiểu tham số: $Arg" }
}
catch {
    Add-Type -AssemblyName PresentationFramework
    [System.Windows.MessageBox]::Show("Không mở được bài tập: " + $_.Exception.Message, "Excel Practice") | Out-Null
    exit 1
}
if (-not (Get-Process excel -ErrorAction SilentlyContinue)) { Start-Process "excel.exe" }
