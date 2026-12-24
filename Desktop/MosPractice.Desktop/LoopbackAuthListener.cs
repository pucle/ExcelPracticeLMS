using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MosPractice.Desktop;

/// <summary>
/// PKCE (S256) + Loopback HTTP Listener (http://127.0.0.1:<port>/callback) + 8-char Device Code helper
/// for seamless Google Login from MosPractice.Desktop via system browser (never embedded WebView).
/// </summary>
public sealed class LoopbackAuthListener : IDisposable
{
    private readonly HttpListener _listener = new();
    public int Port { get; }
    public string State { get; }
    public string CodeVerifier { get; }
    public string CodeChallenge { get; }

    public LoopbackAuthListener()
    {
        Port = FindFreeLoopbackPort();
        State = Base64Url(RandomNumberGenerator.GetBytes(16));
        CodeVerifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        CodeChallenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(CodeVerifier)));
        _listener.Prefixes.Add($"http://127.0.0.1:{Port}/callback/");
    }

    public static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static int FindFreeLoopbackPort()
    {
        var tcp = new TcpListener(IPAddress.Loopback, 0);
        tcp.Start();
        int port = ((IPEndPoint)tcp.LocalEndpoint).Port;
        tcp.Stop();
        return port;
    }

    public void Start() => _listener.Start();

    /// <summary>Waits for the system browser to redirect to http://127.0.0.1:<port>/callback/?code=...&state=...</summary>
    public async Task<string?> WaitForCodeAsync(CancellationToken ct)
    {
        using var reg = ct.Register(() => { try { _listener.Stop(); } catch { } });
        try
        {
            var ctx = await _listener.GetContextAsync();
            var req = ctx.Request;
            var code = req.QueryString["code"] ?? "";
            var state = req.QueryString["state"] ?? "";

            bool ok = !string.IsNullOrWhiteSpace(code) && state == State;
            var html = ok
                ? "<!doctype html><meta charset='utf-8'><title>MosPractice</title><body style='font-family:Segoe UI,sans-serif;text-align:center;padding:48px'><h2>✓ Đã đăng nhập thành công!</h2><p>Bạn có thể đóng tab trình duyệt này và quay lại ứng dụng MosPractice.</p></body>"
                : "<!doctype html><meta charset='utf-8'><title>MosPractice</title><body style='font-family:Segoe UI,sans-serif;text-align:center;padding:48px'><h2>Phiên xác thực không hợp lệ hoặc đã hủy.</h2></body>";
            var bytes = Encoding.UTF8.GetBytes(html);
            ctx.Response.ContentType = "text/html; charset=utf-8";
            ctx.Response.ContentLength64 = bytes.Length;
            await ctx.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length, ct);
            ctx.Response.Close();
            return ok ? code : null;
        }
        catch
        {
            return null;
        }
    }

    public static async Task<SavedAuthSession> ExchangePkceCodeAsync(string serverUrl, string code, string codeVerifier)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        var body = JsonSerializer.Serialize(new
        {
            code,
            codeVerifier,
            deviceName = Environment.MachineName
        });
        using var resp = await http.PostAsync(
            $"{serverUrl.TrimEnd('/')}/api/auth/app-exchange",
            new StringContent(body, Encoding.UTF8, "application/json"));
        var raw = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"Không thể hoàn tất đăng nhập ({(int)resp.StatusCode}). Vui lòng thử lại.");

        using var doc = JsonDocument.Parse(raw);
        var root = doc.RootElement;
        var u = root.GetProperty("user");
        var session = new SavedAuthSession
        {
            ServerUrl = serverUrl.TrimEnd('/'),
            Token = root.GetProperty("token").GetString() ?? "",
            UserId = u.TryGetProperty("id", out var idp) ? idp.GetString() ?? "" : "",
            DisplayName = u.TryGetProperty("displayName", out var dnp) ? dnp.GetString() ?? "Học viên" : "Học viên",
            Role = u.TryGetProperty("role", out var rp) ? rp.GetString() ?? "student" : "student",
            StudentCode = u.TryGetProperty("studentCode", out var scp) ? scp.GetString() ?? "" : ""
        };
        SecureAuthStore.Save(session);
        return session;
    }

    public void Dispose()
    {
        try { _listener.Stop(); _listener.Close(); } catch { }
    }
}
