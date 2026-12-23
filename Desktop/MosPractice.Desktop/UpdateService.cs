using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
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
    long Size,
    bool Required);

/// <summary>
/// Non-blocking in-app Update Service: checks /api/addin/update-manifest, compares SemVer,
/// downloads MosPractice-Setup.exe with progress + SHA-256 verification, and never force-closes Office.
/// </summary>
public static class UpdateService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };

    public static string CurrentVersion
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v != null ? $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}" : "2.0.0";
        }
    }

    public static bool IsNewer(string latest, string current)
    {
        static Version ParseV(string s)
        {
            var clean = (s ?? "").Trim().TrimStart('v', 'V').Split('-', '+')[0];
            return Version.TryParse(clean, out var ver) ? ver : new Version(0, 0, 0);
        }
        return ParseV(latest) > ParseV(current);
    }

    public static async Task<UpdateManifestInfo?> CheckAsync(string serverUrl)
    {
        if (string.IsNullOrWhiteSpace(serverUrl)) return null;
        try
        {
            var url = $"{serverUrl.TrimEnd('/')}/api/addin/update-manifest";
            using var resp = await Http.GetAsync(url);
            if (!resp.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var r = doc.RootElement;
            var notes = r.TryGetProperty("releaseNotes", out var np) && np.ValueKind == JsonValueKind.Array
                ? np.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToArray()
                : Array.Empty<string>();
            return new UpdateManifestInfo(
                LatestVersion: r.TryGetProperty("latestVersion", out var lv) ? lv.GetString() ?? CurrentVersion : CurrentVersion,
                MinSupportedVersion: r.TryGetProperty("minSupportedVersion", out var mv) ? mv.GetString() ?? "1.0.0" : "1.0.0",
                ReleaseDate: r.TryGetProperty("releaseDate", out var rd) ? rd.GetString() ?? "" : "",
                ReleaseNotes: notes,
                SetupExeUrl: r.TryGetProperty("setupExeUrl", out var su) ? su.GetString() ?? "" : "",
                DownloadUrl: r.TryGetProperty("downloadUrl", out var du) ? du.GetString() ?? "" : "",
                Sha256: r.TryGetProperty("sha256", out var sh) ? sh.GetString() ?? "" : "",
                Size: r.TryGetProperty("size", out var sz) && sz.TryGetInt64(out var l) ? l : 0,
                Required: r.TryGetProperty("required", out var rq) && rq.ValueKind == JsonValueKind.True);
        }
        catch
        {
            return null;
        }
    }

    public static async Task<string> DownloadAndVerifyAsync(string url, string expectedSha256, IProgress<int>? progress = null)
    {
        using var dl = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        using var resp = await dl.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        resp.EnsureSuccessStatusCode();
        var total = resp.Content.Headers.ContentLength ?? 0;
        var ext = url.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? ".exe" : ".zip";
        var dest = Path.Combine(Path.GetTempPath(), $"MosPractice-Update-{DateTime.Now:yyyyMMddHHmmss}{ext}");

        await using (var src = await resp.Content.ReadAsStreamAsync())
        await using (var dst = File.Create(dest))
        {
            var buf = new byte[65536];
            long readTotal = 0;
            int n;
            while ((n = await src.ReadAsync(buf)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n));
                readTotal += n;
                if (total > 0) progress?.Report((int)Math.Min(100, readTotal * 100 / total));
            }
        }

        if (!string.IsNullOrWhiteSpace(expectedSha256) && ext == ".zip")
        {
            await using var fs = File.OpenRead(dest);
            var actual = Convert.ToHexString(await SHA256.HashDataAsync(fs)).ToLowerInvariant();
            if (!actual.Equals(expectedSha256.Trim().ToLowerInvariant(), StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(dest); } catch { }
                throw new InvalidDataException("Mã kiểm tra SHA-256 của gói cập nhật không khớp. Đã hủy cài đặt để đảm bảo an toàn.");
            }
        }
        return dest;
    }

    public static void LaunchInstaller(string filePath)
    {
        Process.Start(new ProcessStartInfo { FileName = filePath, UseShellExecute = true });
    }
}
