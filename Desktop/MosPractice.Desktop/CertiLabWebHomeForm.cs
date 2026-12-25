using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using ExamEngine;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace MosPractice.Desktop;

/// <summary>
/// Màn hình chính CertiLab mới chạy bằng WebView2 (HTML/CSS/JS) nhúng trong app .NET 8.
/// C# giữ toàn bộ logic dữ liệu, catalog đề, xác thực và mở Office COM.
/// Nếu máy thiếu WebView2 Runtime, Program.cs tự fallback về DesktopHomeForm.
/// </summary>
public sealed class CertiLabWebHomeForm : Form
{
    public string? LaunchExamPath { get; private set; }
    public string LaunchApp { get; private set; } = "excel";
    public string LaunchMode { get; private set; } = "training";
    public string? LaunchUri { get; private set; }
    public LoadedExamPackage? LaunchPackage { get; private set; }
    public bool LaunchDark { get; private set; }

    private readonly WebView2 _web = new() { Dock = DockStyle.Fill };
    private readonly string _serverUrl;
    private SavedAuthSession _auth;
    private bool _webReady;
    private bool _isDark;

    private static string HistoryPath => Path.Combine(AppBrand.DataDir, "history.jsonl");
    private static string SavedSessionPath => Path.Combine(AppBrand.DataDir, "saved-session.json");
    private static string UserExamsDir => Path.Combine(AppBrand.DataDir, "Exams");

    public CertiLabWebHomeForm(bool isDark = false)
    {
        _isDark = isDark;
        LaunchDark = isDark;
        _serverUrl = SecureAuthStore.ResolveDefaultServerUrl();
        _auth = SecureAuthStore.Load();

        Text = $"{AppBrand.Name} v{UpdateService.CurrentVersion} — {AppBrand.TaglineVi}";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(960, 640);
        Size = new Size(1180, 740);
        BackColor = CertiLabTheme.BgLight;

        Controls.Add(_web);

        Shown += async (_, _) =>
        {
            ApiClient.Shared.WakeStatusChanged += OnWakeStatusChanged;
            await InitWebViewAsync();
        };
        FormClosed += (_, _) => ApiClient.Shared.WakeStatusChanged -= OnWakeStatusChanged;
    }

    private async Task InitWebViewAsync()
    {
        var userDataDir = Path.Combine(AppBrand.DataDir, "WebView2Cache");
        Directory.CreateDirectory(userDataDir);
        var env = await CoreWebView2Environment.CreateAsync(null, userDataDir);
        await _web.EnsureCoreWebView2Async(env);
        _web.CoreWebView2.Settings.AreDevToolsEnabled = false;
        _web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
        _web.CoreWebView2.WebMessageReceived += OnWebMessage;

        var htmlPath = Path.Combine(AppContext.BaseDirectory, "ui", "index.html");
        if (!File.Exists(htmlPath))
        {
            var probe = AppContext.BaseDirectory;
            for (int i = 0; i < 6; i++)
            {
                var p = Directory.GetParent(probe);
                if (p == null) break;
                probe = p.FullName;
                var cand = Path.Combine(probe, "Desktop", "MosPractice.Desktop", "ui", "index.html");
                if (File.Exists(cand)) { htmlPath = cand; break; }
            }
        }
        _web.CoreWebView2.Navigate(new Uri(htmlPath).AbsoluteUri);
    }

    private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var doc = JsonDocument.Parse(e.TryGetWebMessageAsString());
            var r = doc.RootElement;
            var action = r.TryGetProperty("action", out var a) ? (a.GetString() ?? "") : "";
            switch (action)
            {
                case "ready":
                    _webReady = true;
                    PushState();
                    break;
                case "startExam":
                    LaunchExamPath = r.TryGetProperty("path", out var ep) ? ep.GetString() : null;
                    LaunchApp = r.TryGetProperty("app", out var ap) ? SubjectTheme.NormalizeApp(ap.GetString()) : "excel";
                    LaunchMode = r.TryGetProperty("mode", out var mp) ? (mp.GetString() ?? "training") : "training";
                    LaunchDark = _isDark;
                    DialogResult = DialogResult.OK;
                    Close();
                    break;
                case "resumeExam":
                    if (TryLoadSavedSession(out var sp, out var sa, out var sm))
                    {
                        LaunchExamPath = sp;
                        LaunchApp = sa;
                        LaunchMode = sm;
                        LaunchDark = _isDark;
                        DialogResult = DialogResult.OK;
                        Close();
                    }
                    break;
                case "openLogin":
                    OpenLoginDialog();
                    break;
                case "openLibrary":
                    ImportExamFile();
                    PushState();
                    break;
                case "openResults":
                    OpenWebUrl("/ho-so");
                    break;
                case "openPin":
                    OpenWebUrl("/thi-dau");
                    break;
                case "openSettings":
                    using (var about = new AboutDiagnosticsDialog(_serverUrl, null, () => { }))
                        about.ShowDialog(this);
                    break;
                case "openHelp":
                    using (var g = new PerAppGuideDialog("excel"))
                        g.ShowDialog(this);
                    break;
                case "setTheme":
                    _isDark = r.TryGetProperty("dark", out var dk) && dk.GetBoolean();
                    LaunchDark = _isDark;
                    break;
                case "setLang":
                    DesktopStrings.IsEnglish = r.TryGetProperty("lang", out var lg) && lg.GetString() == "en";
                    break;
                case "useOffline":
                    ApiClient.Shared.OfflineMode = true;
                    SendJson(new { type = "wake", isOffline = true, isAwake = false });
                    break;
                case "retryWake":
                    ApiClient.Shared.OfflineMode = false;
                    ApiClient.Shared.WarmUpInBackground(_serverUrl);
                    break;
            }
        }
        catch { }
    }

    private void OnWakeStatusChanged(BackendWakeStatus st)
    {
        if (!_webReady || IsDisposed || !IsHandleCreated) return;
        BeginInvoke(() => SendJson(new
        {
            type = "wake",
            isAwake = st.IsAwake,
            isOffline = st.IsOffline,
            failed = st.Failed,
            message = st.Message
        }));
    }

    private void SendJson(object obj)
    {
        if (!_webReady || _web.CoreWebView2 == null) return;
        var json = JsonSerializer.Serialize(obj);
        _web.CoreWebView2.ExecuteScriptAsync($"window.certilabReceive && window.certilabReceive({json});");
    }

    private void PushState()
    {
        bool hasSaved = TryLoadSavedSession(out var savedPath, out var savedApp, out var savedMode);
        var payload = new
        {
            userName = _auth.IsSignedIn ? _auth.DisplayName : "Đăng nhập",
            dark = _isDark,
            hasSavedSession = hasSaved,
            savedSessionLabel = hasSaved ? $"{Path.GetFileNameWithoutExtension(savedPath)} · {savedApp.ToUpperInvariant()} · {savedMode}" : "",
            exams = LoadCatalog(),
            history = LoadRecentHistory()
        };
        SendJson(new { type = "state", payload });
    }

    private void OpenLoginDialog()
    {
        using var dlg = new LoginMyItemsDialog(_auth);
        if (dlg.ShowDialog(this) == DialogResult.OK && dlg.SelectedPackage != null)
        {
            LaunchPackage = dlg.SelectedPackage;
            LaunchApp = dlg.SelectedPackage.AppKind;
            LaunchMode = dlg.SelectedPackage.Mode;
            LaunchDark = _isDark;
            DialogResult = DialogResult.OK;
            Close();
            return;
        }
        _auth = SecureAuthStore.Load();
        PushState();
    }

    private void ImportExamFile()
    {
        using var ofd = new OpenFileDialog
        {
            Title = "Nhập đề thi vào CertiLab",
            Filter = "Gói đề CertiLab (*.certilab;*.mospractice;*.expractice;*.json)|*.certilab;*.mospractice;*.expractice;*.json"
        };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            Directory.CreateDirectory(UserExamsDir);
            var dest = Path.Combine(UserExamsDir, Path.GetFileName(ofd.FileName));
            File.WriteAllBytes(dest, File.ReadAllBytes(ofd.FileName));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Lỗi nhập đề", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static bool TryLoadSavedSession(out string path, out string app, out string mode)
    {
        path = ""; app = "excel"; mode = "training";
        try
        {
            if (!File.Exists(SavedSessionPath)) return false;
            using var d = JsonDocument.Parse(File.ReadAllText(SavedSessionPath));
            var r = d.RootElement;
            path = r.TryGetProperty("examPath", out var p) ? (p.GetString() ?? "") : "";
            mode = r.TryGetProperty("mode", out var m) ? (m.GetString() ?? "training") : "training";
            app = path.Contains("mo110", StringComparison.OrdinalIgnoreCase) ? "word"
                : path.Contains("mo310", StringComparison.OrdinalIgnoreCase) ? "powerpoint" : "excel";
            return !string.IsNullOrWhiteSpace(path) && File.Exists(path);
        }
        catch { return false; }
    }

    private static List<object> LoadCatalog()
    {
        var list = new List<object>();
        var dirs = new List<string> { UserExamsDir };
        foreach (var rel in new[] { Path.Combine("Exams", "Samples"), "Samples", "Exams" })
        {
            var d = Path.Combine(AppContext.BaseDirectory, rel);
            if (Directory.Exists(d)) dirs.Add(d);
        }
        var probe = AppContext.BaseDirectory;
        for (int i = 0; i < 6; i++)
        {
            var p = Directory.GetParent(probe);
            if (p == null) break;
            probe = p.FullName;
            var s1 = Path.Combine(probe, "AddIn", "Exams", "Samples");
            if (Directory.Exists(s1)) dirs.Add(s1);
            var s2 = Path.Combine(probe, "AddIn", "Examples");
            if (Directory.Exists(s2)) dirs.Add(s2);
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in dirs)
        {
            if (!Directory.Exists(dir)) continue;
            var files = Directory.EnumerateFiles(dir, "*.json")
                .Concat(Directory.EnumerateFiles(dir, "*.certilab"))
                .Concat(Directory.EnumerateFiles(dir, "*.mospractice"))
                .Concat(Directory.EnumerateFiles(dir, "*.expractice"));
            foreach (var f in files)
            {
                var full = Path.GetFullPath(f);
                if (!seen.Add(full)) continue;
                try
                {
                    string jsonText;
                    if (full.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                        jsonText = File.ReadAllText(full);
                    else
                    {
                        using var zip = ZipFile.OpenRead(full);
                        var entry = zip.GetEntry("exam.json") ?? zip.Entries.FirstOrDefault(x => x.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase));
                        if (entry == null) continue;
                        using var sr = new StreamReader(entry.Open());
                        jsonText = sr.ReadToEnd();
                    }
                    using var doc = JsonDocument.Parse(jsonText);
                    var r = doc.RootElement;
                    if (!r.TryGetProperty("projects", out var projs) || projs.ValueKind != JsonValueKind.Array) continue;
                    string app = r.TryGetProperty("app", out var a) ? SubjectTheme.NormalizeApp(a.GetString()) : "excel";
                    string title = r.TryGetProperty("title", out var t) ? (t.GetString() ?? Path.GetFileNameWithoutExtension(full)) : Path.GetFileNameWithoutExtension(full);
                    int dur = r.TryGetProperty("durationMinutes", out var dm) && dm.ValueKind == JsonValueKind.Number
                        ? dm.GetInt32()
                        : (r.TryGetProperty("timeLimitMinutes", out var tl) && tl.ValueKind == JsonValueKind.Number ? tl.GetInt32() : 50);
                    int tasks = 0;
                    foreach (var pr in projs.EnumerateArray())
                        if (pr.TryGetProperty("tasks", out var ts) && ts.ValueKind == JsonValueKind.Array)
                            tasks += ts.GetArrayLength();
                    list.Add(new { path = full, app, title, projects = projs.GetArrayLength(), tasks, durationMinutes = dur });
                }
                catch { }
            }
        }
        return list;
    }

    private static List<object> LoadRecentHistory()
    {
        var list = new List<object>();
        try
        {
            if (!File.Exists(HistoryPath)) return list;
            foreach (var line in File.ReadAllLines(HistoryPath).Reverse().Take(5))
            {
                using var d = JsonDocument.Parse(line);
                var r = d.RootElement;
                list.Add(new
                {
                    at = r.TryGetProperty("at", out var a) ? (a.GetString() ?? "") : "",
                    app = r.TryGetProperty("app", out var ap) ? SubjectTheme.NormalizeApp(ap.GetString()) : "excel",
                    title = r.TryGetProperty("title", out var t) ? (t.GetString() ?? "") : "",
                    mode = r.TryGetProperty("mode", out var m) ? (m.GetString() ?? "training") : "training",
                    score1000 = r.TryGetProperty("score1000", out var sc) ? sc.GetInt32() : 0,
                    passed = r.TryGetProperty("passed", out var pa) && pa.GetBoolean()
                });
            }
        }
        catch { }
        return list;
    }

    private void OpenWebUrl(string path)
    {
        var url = AppBrand.ResolveWebBaseUrl() + path;
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(this, $"Không mở được {url}\n{ex.Message}", AppBrand.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
}
