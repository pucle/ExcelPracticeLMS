using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MosPractice.Desktop;

public sealed record UpdateManifestInfo(
    string LatestVersion,
    string MinSupportedVersion,
    string ReleaseDate,
    string[] ReleaseNotes,
    string SetupExeUrl,
    string DownloadUrl,
    string Sha256,
    string SetupSha256,
    long Size,
    bool Required,
    string Channel = "stable");

/// <summary>
/// Single-source-of-truth 4-part SemVer Update Service:
/// - Reads full Major.Minor.Build.Revision from AssemblyInformationalVersion / AssemblyVersion (NEVER truncating Revision!).
/// - Logs all checks, downloads, SHA-256 verifications, and updater launches to %LOCALAPPDATA%\MosPractice\logs\update.log.
/// - Supports 1-day snooze, mandatory minSupportedVersion check, cache-busted downloads, and safe Updater Helper handoff.
/// </summary>
public static class UpdateService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    public static string AppDataDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MosPractice");

    public static string ExpectedInstallDir => Path.Combine(AppDataDir, "App");
    public static string LogsDir => Path.Combine(AppDataDir, "logs");
    public static string UpdateLogPath => Path.Combine(LogsDir, "update.log");
    public static string PendingExcelRestartFlagPath => Path.Combine(AppDataDir, "pending-excel-restart.flag");
    private static string UpdatePrefsPath => Path.Combine(AppDataDir, "update-prefs.json");

    public static string RunningExePath => Environment.ProcessPath ?? AppContext.BaseDirectory;

    public static bool IsRunningFromExpectedInstallDir =>
        Path.GetFullPath(RunningExePath).StartsWith(Path.GetFullPath(ExpectedInstallDir), StringComparison.OrdinalIgnoreCase);

    public static bool HasLegacyExcelPracticeDir =>
        Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ExcelPractice", "App"));

    public static bool IsPendingExcelRestart => File.Exists(PendingExcelRestartFlagPath);

    public static string CurrentVersion
    {
        get
        {
            var asm = Assembly.GetExecutingAssembly();
            var infoAttr = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(infoAttr))
            {
                var clean = infoAttr.Split('+')[0].Trim().TrimStart('v', 'V');
                var parsed = ParseVersion4(clean);
                if (parsed.Major > 0 || parsed.Minor > 0)
                    return FormatVersion(parsed);
            }
            var v = asm.GetName().Version;
            if (v != null)
                return FormatVersion(new Version(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build), Math.Max(0, v.Revision)));
            return "2.0.0";
        }
    }

    public static string BuildCommit =>
        Assembly.GetExecutingAssembly()
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "GitCommit")?.Value ?? "local-dev";

    public static string BuildTimeUtc =>
        Assembly.GetExecutingAssembly()
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "BuildTimeUtc")?.Value
        ?? File.GetLastWriteTimeUtc(RunningExePath).ToString("yyyy-MM-ddTHH:mm:ssZ");

    public static Version ParseVersion4(string? s)
    {
        var clean = (s ?? "").Trim().TrimStart('v', 'V').Split('-', '+')[0];
        var parts = clean.Split('.', StringSplitOptions.RemoveEmptyEntries);
        int p0 = parts.Length > 0 && int.TryParse(parts[0], out var v0) ? v0 : 0;
        int p1 = parts.Length > 1 && int.TryParse(parts[1], out var v1) ? v1 : 0;
        int p2 = parts.Length > 2 && int.TryParse(parts[2], out var v2) ? v2 : 0;
        int p3 = parts.Length > 3 && int.TryParse(parts[3], out var v3) ? v3 : 0;
        return new Version(p0, p1, p2, p3);
    }

    public static string FormatVersion(Version v) =>
        v.Revision > 0 ? $"{v.Major}.{v.Minor}.{v.Build}.{v.Revision}" : $"{v.Major}.{v.Minor}.{v.Build}";

    public static bool IsNewer(string latest, string current) =>
        ParseVersion4(latest) > ParseVersion4(current);

    public static bool IsBelowMinSupported(string current, string minSupported) =>
        !string.IsNullOrWhiteSpace(minSupported) && ParseVersion4(current) < ParseVersion4(minSupported);

    public static void LogUpdate(string message)
    {
        try
        {
            Directory.CreateDirectory(LogsDir);
            var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [v{CurrentVersion}] [PID={Environment.ProcessId}] {message}{Environment.NewLine}";
            File.AppendAllText(UpdateLogPath, line, Encoding.UTF8);
        }
        catch { }
    }

    public static void SnoozeVersionForOneDay(string version)
    {
        try
        {
            Directory.CreateDirectory(AppDataDir);
            var payload = new { snoozedVersion = version, snoozeUntilUtc = DateTime.UtcNow.AddDays(1).ToString("O") };
            File.WriteAllText(UpdatePrefsPath, JsonSerializer.Serialize(payload));
            LogUpdate($"User snoozed v{version} for 24h.");
        }
        catch { }
    }

    public static bool IsSnoozed(string version)
    {
        try
        {
            if (!File.Exists(UpdatePrefsPath)) return false;
            using var doc = JsonDocument.Parse(File.ReadAllText(UpdatePrefsPath));
            var r = doc.RootElement;
            var sv = r.TryGetProperty("snoozedVersion", out var svp) ? svp.GetString() : "";
            var untilStr = r.TryGetProperty("snoozeUntilUtc", out var up) ? up.GetString() : "";
            if (sv == version && DateTime.TryParse(untilStr, out var untilUtc))
                return DateTime.UtcNow < untilUtc.ToUniversalTime();
        }
        catch { }
        return false;
    }

    public static async Task<UpdateManifestInfo?> CheckAsync(string serverUrl)
    {
        if (string.IsNullOrWhiteSpace(serverUrl)) return null;
        try
        {
            // Cache-busted manifest query
            var url = $"{serverUrl.TrimEnd('/')}/api/addin/update-manifest?cv={Uri.EscapeDataString(CurrentVersion)}&t={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
            using var resp = await Http.GetAsync(url);
            if (!resp.IsSuccessStatusCode)
            {
                LogUpdate($"CheckAsync HTTP {(int)resp.StatusCode} from {serverUrl}");
                return null;
            }
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var r = doc.RootElement;
            var notes = r.TryGetProperty("releaseNotes", out var np) && np.ValueKind == JsonValueKind.Array
                ? np.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToArray()
                : Array.Empty<string>();
            var latest = r.TryGetProperty("latestVersion", out var lv) ? lv.GetString() ?? CurrentVersion : CurrentVersion;
            var minSup = r.TryGetProperty("minSupportedVersion", out var mv) ? mv.GetString() ?? "1.0.0" : "1.0.0";
            bool required = (r.TryGetProperty("required", out var rq) && rq.ValueKind == JsonValueKind.True) || IsBelowMinSupported(CurrentVersion, minSup);
            var info = new UpdateManifestInfo(
                LatestVersion: latest,
                MinSupportedVersion: minSup,
                ReleaseDate: r.TryGetProperty("releaseDate", out var rd) ? rd.GetString() ?? "" : "",
                ReleaseNotes: notes,
                SetupExeUrl: r.TryGetProperty("setupExeUrl", out var su) ? su.GetString() ?? "" : "",
                DownloadUrl: r.TryGetProperty("downloadUrl", out var du) ? du.GetString() ?? "" : "",
                Sha256: r.TryGetProperty("sha256", out var sh) ? sh.GetString() ?? "" : "",
                SetupSha256: r.TryGetProperty("setupSha256", out var ssh) ? ssh.GetString() ?? "" : "",
                Size: r.TryGetProperty("size", out var sz) && sz.TryGetInt64(out var l) ? l : 0,
                Required: required,
                Channel: r.TryGetProperty("channel", out var ch) ? ch.GetString() ?? "stable" : "stable");
            LogUpdate($"CheckAsync OK: current=v{CurrentVersion}, latest=v{info.LatestVersion}, isNewer={IsNewer(info.LatestVersion, CurrentVersion)}, required={info.Required}");
            return info;
        }
        catch (Exception ex)
        {
            LogUpdate($"CheckAsync error: {ex.Message}");
            return null;
        }
    }

    public static async Task<string> DownloadAndVerifyAsync(string url, string expectedSha256, string targetVersion, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        var cacheBustedUrl = url.Contains('?') ? $"{url}&v={Uri.EscapeDataString(targetVersion)}" : $"{url}?v={Uri.EscapeDataString(targetVersion)}";
        LogUpdate($"Downloading update v{targetVersion} from {cacheBustedUrl}");
        using var dl = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        using var resp = await dl.GetAsync(cacheBustedUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        var total = resp.Content.Headers.ContentLength ?? 0;
        var ext = url.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? ".exe" : ".zip";
        var dest = Path.Combine(Path.GetTempPath(), $"MosPractice-Update-v{targetVersion}-{DateTime.Now:yyyyMMddHHmmss}{ext}");

        try
        {
            await using (var src = await resp.Content.ReadAsStreamAsync(ct))
            await using (var dst = File.Create(dest))
            {
                var buf = new byte[65536];
                long readTotal = 0;
                int n;
                while ((n = await src.ReadAsync(buf, ct)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct);
                    readTotal += n;
                    if (total > 0) progress?.Report((int)Math.Min(100, readTotal * 100 / total));
                }
            }

            // Verify SHA-256 for BOTH .exe and .zip when provided
            await using var fs = File.OpenRead(dest);
            var actual = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct)).ToLowerInvariant();
            LogUpdate($"Downloaded {dest} ({new FileInfo(dest).Length} bytes, sha256={actual})");
            if (!string.IsNullOrWhiteSpace(expectedSha256))
            {
                if (!actual.Equals(expectedSha256.Trim().ToLowerInvariant(), StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(dest); } catch { }
                    LogUpdate($"SHA-256 MISMATCH! expected={expectedSha256}, actual={actual}");
                    throw new InvalidDataException("Mã kiểm tra SHA-256 của gói cập nhật không khớp. Đã hủy cài đặt để đảm bảo an toàn.");
                }
                LogUpdate("SHA-256 verification PASSED.");
            }
            return dest;
        }
        catch
        {
            try { if (File.Exists(dest)) File.Delete(dest); } catch { }
            throw;
        }
    }

    /// <summary>
    /// Launches MosPractice-Setup.exe in Updater Helper mode (--update-from parentPid expectedVersion)
    /// so it cleanly closes this Desktop process, swaps files atomically with rollback, and relaunches + verifies version.
    /// </summary>
    public static void LaunchUpdaterHelper(string installerPath, string expectedVersion)
    {
        var args = installerPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? $"--update-from {Environment.ProcessId} {expectedVersion}"
            : "";
        LogUpdate($"Launching updater helper: {installerPath} {args}");
        Process.Start(new ProcessStartInfo { FileName = installerPath, Arguments = args, UseShellExecute = true });
    }
}
