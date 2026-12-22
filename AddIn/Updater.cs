using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Forms;
using ExamEngine;
using ExcelDna.Integration;

namespace MosPractice;

/// <summary>
/// Kiểm tra và cập nhật Add-in trực tiếp trong Excel (đồng bộ bản mới nhất từ LMS / GitHub Release).
/// </summary>
static class Updater
{
    sealed class AddinInfoDto
    {
        public bool Available { get; set; }
        public string? Version { get; set; }
        public string? DownloadPath { get; set; }
        public string? Sha256 { get; set; }
        public string? BaseSha256 { get; set; }
    }

    static bool _running;

    static string ResolveAppDir()
    {
        try
        {
            var xll = ExcelDnaUtil.XllPath;
            if (!string.IsNullOrWhiteSpace(xll))
            {
                var d = Path.GetDirectoryName(xll);
                if (!string.IsNullOrWhiteSpace(d)) return d;
            }
        }
        catch { }
        return AppContext.BaseDirectory;
    }

    public static string CurrentVersion()
    {
        try
        {
            var vf = Path.Combine(ResolveAppDir(), "version.txt");
            if (File.Exists(vf))
            {
                var t = File.ReadAllText(vf).Trim();
                if (!string.IsNullOrWhiteSpace(t)) return t;
            }
        }
        catch { }
        var v = Assembly.GetExecutingAssembly().GetName().Version;
        return v != null ? $"{v.Major}.{v.Minor}.{v.Build}.{v.Revision}" : "1.2.0.0";
    }

    static string NormalizeVer(string? v)
    {
        if (string.IsNullOrWhiteSpace(v)) return "";
        var s = v.Trim().TrimStart('v', 'V');
        var plus = s.IndexOf('+');
        if (plus >= 0) s = s[..plus];
        var dash = s.IndexOf('-');
        if (dash >= 0) s = s[..dash];
        return s.Trim();
    }

    static bool IsRemoteNewer(string localVer, string remoteVer)
    {
        var l = NormalizeVer(localVer);
        var r = NormalizeVer(remoteVer);
        if (string.IsNullOrWhiteSpace(r)) return false;
        if (Version.TryParse(l, out var lv) && Version.TryParse(r, out var rv))
            return rv > lv;
        return !string.Equals(l, r, StringComparison.OrdinalIgnoreCase);
    }

    public static void CheckAndUpdate()
    {
        if (_running) return;
        _running = true;
        _ = Task.Run(async () =>
        {
            try { await CheckAndUpdateCoreAsync(); }
            catch (Exception ex)
            {
                MessageBox.Show("Không thể kiểm tra cập nhật lúc này.\n" + ex.Message, "Cập nhật MosPractice", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally { _running = false; }
        });
    }

    static async Task CheckAndUpdateCoreAsync()
    {
        var appDir = ResolveAppDir();
        var curVer = CurrentVersion();
        var (srv, problem) = await ExamLibrary.FindWorkingServerAsync(appDir, ExamLibrary.ResolveServerUrl(appDir));
        if (string.IsNullOrWhiteSpace(srv))
        {
            MessageBox.Show(problem ?? "Không kết nối được máy chủ để kiểm tra cập nhật. Vui lòng kiểm tra mạng và thử lại.", "Cập nhật MosPractice", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        var infoJson = await http.GetStringAsync($"{srv.TrimEnd('/')}/api/addin/info?refresh=1");
        var info = JsonSerializer.Deserialize<AddinInfoDto>(infoJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (info == null || !info.Available)
        {
            MessageBox.Show($"Hiện chưa có gói cập nhật trên máy chủ.\nPhiên bản hiện tại: v{curVer}", "Cập nhật MosPractice", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var remoteVer = (info.Version ?? "").Trim();
        var newer = IsRemoteNewer(curVer, remoteVer);
        if (!newer)
        {
            MessageBox.Show($"Bạn đang dùng phiên bản mới nhất (v{curVer}).", "Cập nhật MosPractice", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var ask = MessageBox.Show(
            $"Đã có bản cập nhật mới từ hệ thống!\n\n" +
            $"• Phiên bản hiện tại: v{curVer}\n" +
            $"• Phiên bản mới nhất: v{remoteVer}\n\n" +
            $"Bấm Yes để tải và cài đặt tự động. Excel sẽ đóng trong vài giây rồi tự mở lại.",
            "Cập nhật MosPractice",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (ask != DialogResult.Yes) return;

        var dlPath = string.IsNullOrWhiteSpace(info.DownloadPath) ? "/api/addin/download" : info.DownloadPath;
        var dlUrl = dlPath.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? dlPath : $"{srv.TrimEnd('/')}{dlPath}";
        var bytes = await http.GetByteArrayAsync(dlUrl);
        if (!string.IsNullOrWhiteSpace(info.Sha256))
        {
            var gotSha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            if (!string.Equals(gotSha, info.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Gói tải về không khớp mã kiểm tra toàn vẹn SHA-256.");
        }

        var tmpRoot = Path.Combine(Path.GetTempPath(), "MosPractice-Update-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tmpRoot);
        var zipFile = Path.Combine(tmpRoot, "update.zip");
        var extractDir = Path.Combine(tmpRoot, "pkg");
        File.WriteAllBytes(zipFile, bytes);
        ZipFile.ExtractToDirectory(zipFile, extractDir, overwriteFiles: true);

        var installPs1 = Path.Combine(extractDir, "Install-MosPractice.ps1");
        if (!File.Exists(installPs1)) installPs1 = Path.Combine(extractDir, "Install-ExcelPractice.ps1");
        if (!File.Exists(installPs1))
            throw new InvalidOperationException("Gói cập nhật thiếu Install-MosPractice.ps1.");

        var excelPid = Process.GetCurrentProcess().Id;
        var scriptPath = Path.Combine(tmpRoot, "apply-update.ps1");
        var script = $@"
$ErrorActionPreference = 'Continue'
$pidToWait = {excelPid}
for ($i = 0; $i -lt 40; $i++) {{
    if (-not (Get-Process -Id $pidToWait -ErrorAction SilentlyContinue)) {{ break }}
    Start-Sleep -Milliseconds 500
}}
Start-Sleep -Milliseconds 600
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File ""{installPs1}"" -Quiet
Start-Sleep -Milliseconds 500
try {{ Start-Process 'excel.exe' }} catch {{ }}
try {{ Remove-Item ""{tmpRoot}"" -Recurse -Force -ErrorAction SilentlyContinue }} catch {{ }}
";
        File.WriteAllText(scriptPath, script, new System.Text.UTF8Encoding(false));

        Process.Start(new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File \"{scriptPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
        });

        ExcelAsyncUtil.QueueAsMacro(() =>
        {
            try
            {
                dynamic app = ExcelDnaUtil.Application;
                app.Quit();
            }
            catch { }
        });
    }
}
