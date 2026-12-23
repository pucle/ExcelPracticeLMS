using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using ExamEngine;

namespace MosPractice.CrossPlatform;

/// <summary>
/// Zero-dependency cross-platform local MOS Exam Runner for macOS (Apple Silicon & Intel) and Linux.
/// Opens the starter .xlsx/.docx/.pptx in the user's native Office / LibreOffice app, watches file saves
/// (Cmd+S / Ctrl+S), grades instantly with ExamEngine.Core (OOXML), and serves a Fluent 2 local side-pane UI.
/// </summary>
public static class Program
{
    private static readonly JsonSerializerOptions JsonOut = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly string WorkRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "MosPracticeFiles", "Sessions");

    private static Exam? _exam;
    private static string _examBaseDir = "";
    private static string _appKind = "excel";
    private static string _sessionDir = "";
    private static readonly Dictionary<string, string> _workFiles = new();
    private static FileSystemWatcher? _watcher;
    private static long _lastSaveTick;

    public static async Task<int> Main(string[] args)
    {
        Directory.CreateDirectory(WorkRoot);
        string? initialExam = null;
        bool noBrowser = false;
        int port = 0;

        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--exam" && i + 1 < args.Length) initialExam = args[++i];
            else if (args[i] == "--port" && i + 1 < args.Length) int.TryParse(args[++i], out port);
            else if (args[i] == "--no-browser") noBrowser = true;
            else if (args[i] == "--self-test")
            {
                Console.WriteLine($"MosPractice.Runner OK ({RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture})");
                return 0;
            }
        }

        if (port <= 0) port = FindFreePort();
        var examsDir = ResolveExamsDir();
        if (!string.IsNullOrWhiteSpace(initialExam) && File.Exists(initialExam))
            LoadExam(initialExam);

        var url = $"http://127.0.0.1:{port}/";
        using var listener = new HttpListener();
        listener.Prefixes.Add(url);
        listener.Start();

        Console.WriteLine($"MosPractice Cross-Platform Runner đang chạy tại: {url}");
        Console.WriteLine("Nhấn Ctrl+C để dừng.");
        if (!noBrowser) OpenBottomBarWindow(url);

        while (true)
        {
            var ctx = await listener.GetContextAsync();
            _ = Task.Run(() => HandleRequest(ctx, examsDir));
        }
    }

    private static int FindFreePort()
    {
        using var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        return ((IPEndPoint)l.LocalEndpoint).Port;
    }

    private static string ResolveExamsDir()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Exams", "Samples"),
            Path.Combine(AppContext.BaseDirectory, "Samples"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "AddIn", "Exams", "Samples")),
        };
        return candidates.FirstOrDefault(Directory.Exists) ?? AppContext.BaseDirectory;
    }

    /// <summary>
    /// Opens the Companion Exam Bar in a compact bottom-docked app window on macOS & Linux
    /// (default bottom-bar layout), falling back to the default browser if Chromium/Chrome/Edge isn't found.
    /// </summary>
    private static void OpenBottomBarWindow(string url)
    {
        try
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                foreach (var app in new[] { "Google Chrome", "Microsoft Edge", "Brave Browser" })
                {
                    if (Directory.Exists($"/Applications/{app}.app"))
                    {
                        Process.Start(new ProcessStartInfo("open",
                            $"-na \"{app}\" --args --app=\"{url}\" --window-size=1440,210 --window-position=0,690")
                        { UseShellExecute = false });
                        return;
                    }
                }
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                foreach (var bin in new[] { "google-chrome", "chromium", "chromium-browser", "microsoft-edge" })
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo(bin,
                            $"--app=\"{url}\" --window-size=1366,210 --window-position=0,558")
                        { UseShellExecute = false });
                        return;
                    }
                    catch { }
                }
            }
        }
        catch { }

        OpenWithOs(url);
    }

    private static void OpenWithOs(string target)
    {
        try
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                Process.Start(new ProcessStartInfo("open", $"\"{target}\"") { UseShellExecute = false });
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                Process.Start(new ProcessStartInfo("xdg-open", $"\"{target}\"") { UseShellExecute = false });
            else
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch { }
    }

    private static void LoadExam(string path)
    {
        _exam = Exam.Load(path);
        _examBaseDir = Path.GetDirectoryName(Path.GetFullPath(path)) ?? "";
        _appKind = Grader.NormalizeApp(_exam.App, _exam.Projects.FirstOrDefault()?.Template);
        _sessionDir = Path.Combine(WorkRoot, $"{_exam.Id}_{DateTime.Now:yyyyMMdd_HHmmss}");
        Directory.CreateDirectory(_sessionDir);
        _workFiles.Clear();

        foreach (var p in _exam.Projects)
            PrepareStarterFile(p);

        _watcher?.Dispose();
        _watcher = new FileSystemWatcher(_sessionDir)
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
            EnableRaisingEvents = true
        };
        _watcher.Changed += (_, _) => Interlocked.Exchange(ref _lastSaveTick, DateTime.UtcNow.Ticks);
        _watcher.Created += (_, _) => Interlocked.Exchange(ref _lastSaveTick, DateTime.UtcNow.Ticks);
    }

    private static string PrepareStarterFile(ProjectDef proj)
    {
        var ext = _appKind == "word" ? ".docx" : _appKind == "powerpoint" ? ".pptx" : ".xlsx";
        var dest = Path.Combine(_sessionDir, $"{proj.Id}{ext}");
        if (proj.Workbook != null && _appKind == "excel")
            WorkbookBuilder.Build(proj.Workbook, dest, proj.Files);
        else if (!string.IsNullOrWhiteSpace(proj.Template))
        {
            var src = Path.Combine(_examBaseDir, proj.Template);
            File.Copy(src, dest, true);
        }
        _workFiles[proj.Id] = dest;
        return dest;
    }

    private static string SafeCopyForGrade(string workFile)
    {
        var snap = workFile + $".snap_{Guid.NewGuid():N}{Path.GetExtension(workFile)}";
        using var src = new FileStream(workFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var dst = new FileStream(snap, FileMode.Create, FileAccess.Write, FileShare.None);
        src.CopyTo(dst);
        return snap;
    }

    private static async Task HandleRequest(HttpListenerContext ctx, string examsDir)
    {
        var path = ctx.Request.Url?.AbsolutePath ?? "/";
        var qs = ctx.Request.QueryString;
        try
        {
            if (path == "/" || path == "/index.html")
            {
                await WriteText(ctx, BuildUiHtml(), "text/html; charset=utf-8");
                return;
            }
            if (path == "/api/exams")
            {
                var list = Directory.Exists(examsDir)
                    ? Directory.GetFiles(examsDir, "*.json").OrderBy(x => x).Select(f =>
                    {
                        var e = Exam.Load(f);
                        return new { file = f, id = e.Id, title = e.Title, app = Grader.NormalizeApp(e.App), durationMinutes = e.DurationMinutes, tasks = e.Projects.Sum(p => p.Tasks.Count) };
                    }).ToList()
                    : new();
                await WriteJson(ctx, new { os = RuntimeInformation.OSDescription, items = list });
                return;
            }
            if (path == "/api/load" && ctx.Request.HttpMethod == "POST")
            {
                using var sr = new StreamReader(ctx.Request.InputStream);
                var body = JsonSerializer.Deserialize<Dictionary<string, string>>(await sr.ReadToEndAsync()) ?? new();
                var file = body.GetValueOrDefault("file") ?? "";
                if (!File.Exists(file)) { ctx.Response.StatusCode = 404; await WriteJson(ctx, new { error = "Không tìm thấy file đề." }); return; }
                LoadExam(file);
                await WriteJson(ctx, StatePayload());
                return;
            }
            if (path == "/api/state")
            {
                await WriteJson(ctx, StatePayload());
                return;
            }
            if (path == "/api/open-project" && ctx.Request.HttpMethod == "POST")
            {
                var pid = qs["project"] ?? "";
                if (_exam == null || !_workFiles.TryGetValue(pid, out var wf)) { ctx.Response.StatusCode = 400; await WriteJson(ctx, new { error = "Project chưa sẵn sàng." }); return; }
                OpenWithOs(wf);
                await WriteJson(ctx, new { ok = true, file = wf });
                return;
            }
            if (path == "/api/reset-project" && ctx.Request.HttpMethod == "POST")
            {
                var pid = qs["project"] ?? "";
                var proj = _exam?.Projects.FirstOrDefault(p => p.Id == pid);
                if (proj == null) { ctx.Response.StatusCode = 404; await WriteJson(ctx, new { error = "Không tìm thấy project." }); return; }
                var wf = PrepareStarterFile(proj);
                await WriteJson(ctx, new { ok = true, file = wf });
                return;
            }
            if (path == "/api/grade-task" && ctx.Request.HttpMethod == "POST")
            {
                var pid = qs["project"] ?? "";
                var tid = qs["task"] ?? "";
                var proj = _exam?.Projects.FirstOrDefault(p => p.Id == pid);
                var task = proj?.Tasks.FirstOrDefault(t => t.Id == tid);
                if (proj == null || task == null || !_workFiles.TryGetValue(pid, out var wf))
                {
                    ctx.Response.StatusCode = 400; await WriteJson(ctx, new { error = "Thiếu project hoặc task." }); return;
                }
                var snap = SafeCopyForGrade(wf);
                try
                {
                    var tr = Grader.GradeTaskAuto(_appKind, snap, task);
                    await WriteJson(ctx, new
                    {
                        taskId = tr.Task.Id,
                        earned = tr.Earned,
                        max = tr.Max,
                        correct = tr.FullyCorrect,
                        checks = tr.Checks.Select(c => new { type = c.Def.Type, passed = c.Passed, message = c.Message })
                    });
                }
                finally { try { File.Delete(snap); } catch { } }
                return;
            }
            if (path == "/api/submit" && ctx.Request.HttpMethod == "POST")
            {
                if (_exam == null) { ctx.Response.StatusCode = 400; await WriteJson(ctx, new { error = "Chưa mở đề." }); return; }
                var res = new ExamResult();
                foreach (var p in _exam.Projects)
                {
                    if (_workFiles.TryGetValue(p.Id, out var wf) && File.Exists(wf))
                    {
                        var snap = SafeCopyForGrade(wf);
                        try { res.Projects.Add(Grader.GradeProjectAuto(_appKind, snap, p)); }
                        finally { try { File.Delete(snap); } catch { } }
                    }
                    else res.Projects.Add(Grader.Ungraded(p));
                }
                await WriteJson(ctx, new
                {
                    score1000 = res.Score1000,
                    passingScore = _exam.PassingScore,
                    passed = res.Score1000 >= _exam.PassingScore,
                    earned = res.Earned,
                    max = res.Max,
                    missed = res.Projects.SelectMany(pr => pr.Tasks.Where(t => !t.FullyCorrect).Select(t => new { project = pr.Project.Id, task = t.Task.Id, text = t.Task.Text }))
                });
                return;
            }
            ctx.Response.StatusCode = 404;
            await WriteJson(ctx, new { error = "Not found" });
        }
        catch (Exception ex)
        {
            ctx.Response.StatusCode = 500;
            await WriteJson(ctx, new { error = ex.Message });
        }
    }

    private static object StatePayload() => new
    {
        loaded = _exam != null,
        id = _exam?.Id ?? "",
        title = _exam?.Title ?? "",
        app = _appKind,
        durationMinutes = _exam?.DurationMinutes ?? 50,
        passingScore = _exam?.PassingScore ?? 700,
        lastSaveTick = Interlocked.Read(ref _lastSaveTick),
        projects = _exam?.Projects.Select(p => new
        {
            id = p.Id,
            title = p.Title,
            file = _workFiles.GetValueOrDefault(p.Id, ""),
            tasks = p.Tasks.Select(t => new { id = t.Id, text = t.Text, objective = t.Objective ?? "", hints = t.Hints ?? new(), solution = t.Solution ?? "" })
        })
    };

    private static async Task WriteJson(HttpListenerContext ctx, object payload)
        => await WriteText(ctx, JsonSerializer.Serialize(payload, JsonOut), "application/json; charset=utf-8");

    private static async Task WriteText(HttpListenerContext ctx, string text, string contentType)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        ctx.Response.ContentType = contentType;
        ctx.Response.ContentLength64 = bytes.Length;
        await ctx.Response.OutputStream.WriteAsync(bytes);
        ctx.Response.OutputStream.Close();
    }

    private static string BuildUiHtml() => """
<!doctype html>
<html lang="vi">
<head>
<meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>MosPractice Companion (macOS / Linux)</title>
<style>
  :root{--accent:#107C41;--bg:#f5f7fa;--card:#fff;--ink:#1b1f24;--muted:#5c6672;--bdr:#e1e6ed}
  body{margin:0;font-family:-apple-system,BlinkMacSystemFont,"Segoe UI",Inter,sans-serif;background:var(--bg);color:var(--ink)}
  header{background:var(--accent);color:#fff;padding:14px 18px;display:flex;justify-content:space-between;align-items:center;gap:12px}
  main{max-width:760px;margin:16px auto;padding:0 14px;display:grid;gap:14px}
  .card{background:var(--card);border:1px solid var(--bdr);border-radius:10px;padding:14px}
  .row{display:flex;gap:8px;flex-wrap:wrap;align-items:center}
  button,select{font:inherit;padding:7px 12px;border-radius:7px;border:1px solid var(--bdr);background:#fff;cursor:pointer}
  button.primary{background:var(--accent);border-color:var(--accent);color:#fff;font-weight:600}
  .muted{color:var(--muted);font-size:13px}
  .ok{color:#107C41;font-weight:600}.bad{color:#d13438;font-weight:600}
</style>
</head>
<body>
<header>
  <div><b id="brand">MosPractice Companion</b><div style="font-size:12px;opacity:.9" id="sub">macOS & Linux — Tự chấm ngay khi bấm Cmd+S / Ctrl+S</div></div>
  <div class="row"><select id="mode"><option value="training">Training</option><option value="testing">Testing (50p)</option></select><b id="timer">50:00</b></div>
</header>
<main>
  <div class="card row">
    <select id="examSel" style="flex:1"></select>
    <button class="primary" onclick="loadSelected()">Mở đề</button>
  </div>
  <div id="work" style="display:none;gap:14px" class="grid">
    <div class="card row" style="justify-content:space-between">
      <select id="projSel" onchange="selectProj(this.value)"></select>
      <div class="row">
        <button class="primary" onclick="openNative()">Mở trong Office / LibreOffice</button>
        <button onclick="resetProj()">Reset Project</button>
      </div>
    </div>
    <div class="card">
      <div class="row" style="justify-content:space-between"><b id="tHead"></b><span class="muted" id="tObj"></span></div>
      <p id="tText" style="font-size:15px;line-height:1.5"></p>
      <div class="row">
        <button onclick="move(-1)">← Trước</button>
        <button onclick="move(1)">Sau →</button>
        <button class="primary" id="btnCheck" onclick="gradeNow()">✓ Chấm câu này</button>
        <button id="btnHint" onclick="showHint()">Gợi ý</button>
        <button onclick="submitAll()" style="margin-left:auto">Nộp bài & Chấm điểm</button>
      </div>
      <div id="fb" style="margin-top:12px;font-size:13.5px;white-space:pre-wrap"></div>
    </div>
  </div>
</main>
<script>
const COLORS={excel:'#107C41',word:'#185ABD',powerpoint:'#C43E1C'};
let S=null,pi=0,ti=0,lastTick=0;
async function init(){
  const d=await (await fetch('/api/exams')).json();
  const sel=document.getElementById('examSel');
  sel.innerHTML=(d.items||[]).map(x=>`<option value="${x.file}">[${x.app.toUpperCase()}] ${x.title} (${x.tasks} câu)</option>`).join('');
  setInterval(pollSave,1500);
}
async function loadSelected(){
  const file=document.getElementById('examSel').value;
  S=await (await fetch('/api/load',{method:'POST',body:JSON.stringify({file})})).json();
  document.documentElement.style.setProperty('--accent',COLORS[S.app]||'#0F6CBD');
  document.getElementById('brand').textContent=`MosPractice · ${S.app.toUpperCase()}`;
  const ps=document.getElementById('projSel');
  ps.innerHTML=S.projects.map((p,i)=>`<option value="${i}">Project ${i+1}: ${p.title}</option>`).join('');
  pi=0;ti=0;lastTick=S.lastSaveTick||0;
  document.getElementById('work').style.display='grid';
  render();
}
function selectProj(v){pi=Number(v);ti=0;render();}
function render(){
  const p=S.projects[pi], t=p.tasks[ti];
  document.getElementById('tHead').textContent=`Project ${pi+1}/${S.projects.length} · Câu ${ti+1}/${p.tasks.length}`;
  document.getElementById('tObj').textContent=t.objective||'';
  document.getElementById('tText').textContent=t.text;
  const tr=document.getElementById('mode').value==='training';
  document.getElementById('btnCheck').style.display=tr?'':'none';
  document.getElementById('btnHint').style.display=tr?'':'none';
}
function move(d){const n=S.projects[pi].tasks.length;ti=Math.max(0,Math.min(n-1,ti+d));document.getElementById('fb').textContent='';render();}
async function openNative(){const p=S.projects[pi];await fetch(`/api/open-project?project=${encodeURIComponent(p.id)}`,{method:'POST'});}
async function resetProj(){const p=S.projects[pi];await fetch(`/api/reset-project?project=${encodeURIComponent(p.id)}`,{method:'POST'});document.getElementById('fb').textContent='Đã khôi phục file gốc.';}
function showHint(){const t=S.projects[pi].tasks[ti];document.getElementById('fb').textContent=(t.hints&&t.hints.length)?'Gợi ý: '+t.hints.join(' | '):'Chưa có gợi ý.';}
async function gradeNow(){
  const p=S.projects[pi],t=p.tasks[ti];
  const r=await (await fetch(`/api/grade-task?project=${encodeURIComponent(p.id)}&task=${encodeURIComponent(t.id)}`,{method:'POST'})).json();
  document.getElementById('fb').innerHTML=`<div class="${r.correct?'ok':'bad'}">${r.correct?'✓ ĐẠT':'✗ CHƯA ĐẠT'} (${r.earned}/${r.max})</div>`
    +(r.checks||[]).map(c=>`<div>${c.passed?'✓':'✗'} [${c.type}] ${c.message}</div>`).join('');
}
async function pollSave(){
  if(!S || document.getElementById('mode').value!=='training') return;
  const st=await (await fetch('/api/state')).json();
  if(st.lastSaveTick && st.lastSaveTick!==lastTick){lastTick=st.lastSaveTick;gradeNow();}
}
async function submitAll(){
  const r=await (await fetch('/api/submit',{method:'POST'})).json();
  alert(`Kết quả MOS: ${r.score1000}/1000 (${r.passed?'ĐẠT':'CHƯA ĐẠT'})\nCâu chưa đạt: ${(r.missed||[]).length}`);
}
init();
</script>
</body></html>
""";
}
