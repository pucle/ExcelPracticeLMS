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
<html lang="vi" data-subject="excel" data-theme="light">
<head>
<meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>MosPractice Companion (macOS / Linux)</title>
<style>
  :root{
    --accent:#107C41;--accent-h:#0c6233;--accent-soft:#e6f4ec;
    --bg:#f5f7fa;--surface:#ffffff;--surface-alt:#f0f3f7;--ink:#1b1f24;--muted:#57606a;--bdr:#d0d7de;
    --ok:#107c41;--warn:#9a5b00;--err:#c50f1f;
  }
  html[data-subject='word']{--accent:#185ABD;--accent-h:#124697;--accent-soft:#e8f0fc}
  html[data-subject='powerpoint']{--accent:#C43E1C;--accent-h:#9e3115;--accent-soft:#fcece7}
  html[data-theme='dark']{
    --bg:#14171c;--surface:#1e232b;--surface-alt:#252b35;--ink:#f3f5f8;--muted:#a7b1c2;--bdr:#343c49;
    --ok:#4cc38a;--warn:#f5b84c;--err:#f27474;
  }
  *{box-sizing:border-box}
  html,body{margin:0;height:100vh;width:100%;overflow:hidden;font-family:-apple-system,BlinkMacSystemFont,"Segoe UI",Roboto,sans-serif;background:var(--bg);color:var(--ink);display:flex;flex-direction:column}
  header{background:var(--accent);color:#fff;min-height:36px;padding:0 10px;display:flex;align-items:center;justify-content:space-between;gap:8px;flex-shrink:0}
  .hl,.hr{display:flex;align-items:center;gap:6px;min-width:0}
  .subj{font-weight:700;font-size:12px;white-space:nowrap}
  .sep{opacity:.45}
  .proj{font-size:12px;font-weight:600;white-space:nowrap}
  .mode-tag{font-size:11px;padding:1px 6px;border-radius:4px;background:rgba(255,255,255,.18);white-space:nowrap}
  .clock{font-family:ui-monospace,Consolas,monospace;font-size:12.5px;font-weight:700;padding:1px 6px;border-radius:4px;background:rgba(0,0,0,.22);white-space:nowrap}
  .hbtn{height:26px;padding:0 8px;border:0;border-radius:4px;background:rgba(255,255,255,.18);color:#fff;font-size:12px;font-weight:600;cursor:pointer;white-space:nowrap}
  .hbtn:hover{background:rgba(255,255,255,.28)}
  .hbtn.primary{background:rgba(0,0,0,.28);border:1px solid rgba(255,255,255,.45)}
  .menu-wrap{position:relative}
  .menu{position:absolute;right:0;top:30px;min-width:210px;background:var(--surface);color:var(--ink);border:1px solid var(--bdr);border-radius:6px;box-shadow:0 8px 24px rgba(0,0,0,.24);padding:4px;display:none;flex-direction:column;z-index:50}
  .menu.open{display:flex}
  .menu button{text-align:left;background:transparent;color:var(--ink);border:0;border-radius:4px;padding:7px 10px;font-size:12.5px;cursor:pointer}
  .menu button:hover{background:var(--surface-alt)}
  nav.tabs{display:flex;align-items:center;gap:2px;padding:3px 8px 0;background:var(--surface-alt);border-bottom:1px solid var(--bdr);overflow-x:auto;flex-shrink:0}
  .tab{height:28px;padding:0 10px;border:1px solid transparent;border-bottom:0;border-radius:5px 5px 0 0;background:transparent;color:var(--muted);font-size:12px;font-weight:600;cursor:pointer;white-space:nowrap;display:inline-flex;align-items:center;gap:4px}
  .tab.active{background:var(--surface);color:var(--accent);border-color:var(--bdr);box-shadow:inset 0 2px 0 var(--accent)}
  main{flex:1;min-height:0;overflow-y:auto;background:var(--surface);padding:8px 14px;display:flex;flex-direction:column;gap:6px}
  .meta{display:flex;justify-content:space-between;align-items:center;gap:8px;font-size:11.5px;color:var(--muted)}
  .obj{font-family:ui-monospace,Consolas,monospace;font-size:11px;padding:1px 6px;border-radius:4px;background:var(--surface-alt);border:1px solid var(--bdr)}
  .task-text{margin:0;line-height:1.45}
  details.hint{border:1px solid var(--bdr);border-radius:5px;background:var(--surface-alt);padding:4px 9px;font-size:12.5px}
  details.hint summary{cursor:pointer;font-weight:600;color:var(--accent)}
  footer.act{background:var(--surface-alt);border-top:1px solid var(--bdr);padding:4px 10px;display:flex;align-items:center;justify-content:space-between;gap:6px;min-height:36px;flex-shrink:0}
  .ag{display:flex;align-items:center;gap:4px;flex-wrap:wrap}
  .abtn{height:28px;padding:0 10px;border-radius:4px;border:1px solid var(--bdr);background:var(--surface);color:var(--ink);font-size:12px;font-weight:600;cursor:pointer;white-space:nowrap}
  .abtn:hover:not(:disabled){border-color:var(--accent)}
  .abtn:disabled{opacity:.45;cursor:not-allowed}
  .abtn.primary{background:var(--accent);border-color:var(--accent);color:#fff}
  .abtn.ok-on{border-color:var(--ok);color:var(--ok)}
  .abtn.warn-on{border-color:var(--warn);color:var(--warn)}
  .badge{font-size:12px;font-weight:700;margin-left:4px;white-space:nowrap}
  .badge.ok{color:var(--ok)}.badge.err{color:var(--err)}
  .picker{display:flex;flex-wrap:wrap;align-items:center;gap:8px}
  select{height:28px;padding:0 8px;border-radius:4px;border:1px solid var(--bdr);background:var(--surface);color:var(--ink);font-size:12.5px}
</style>
</head>
<body>
<header>
  <div class="hl">
    <span class="subj" id="brand">MOSPRACTICE · COMPANION</span>
    <span class="sep" id="s1" style="display:none">|</span>
    <span class="proj" id="projLbl" style="display:none"></span>
    <span class="mode-tag" id="modeLbl" style="display:none"></span>
    <span class="clock" id="clock" style="display:none">00:00</span>
    <span id="fontGrp" style="display:none;gap:2px">
      <button class="hbtn" onclick="adjFont(-1)" title="Thu nhỏ chữ">A-</button>
      <button class="hbtn" onclick="adjFont(0)" title="Cỡ chữ mặc định">A</button>
      <button class="hbtn" onclick="adjFont(1)" title="Phóng to chữ">A+</button>
    </span>
  </div>
  <div class="hr">
    <button class="hbtn" id="btnOpenOffice" style="display:none" onclick="openNative()">Mở trong Office</button>
    <button class="hbtn" id="btnReset" style="display:none" onclick="resetProj()">Làm lại project</button>
    <button class="hbtn primary" id="btnSubmit" style="display:none" onclick="submitProj()">Nộp project</button>
    <div class="menu-wrap">
      <button class="hbtn" onclick="toggleMenu()" title="Menu khác">⋯</button>
      <div class="menu" id="moreMenu">
        <button onclick="changeExam()">Đổi đề thi...</button>
        <button onclick="toggleTheme()">Chuyển giao diện Sáng / Tối</button>
        <button disabled style="opacity:.7">Phím tắt: Alt+←/→, Alt+F, Alt+D</button>
      </div>
    </div>
  </div>
</header>

<nav class="tabs" id="tabsBar" style="display:none"></nav>

<main id="bodyArea">
  <div id="pickerView" class="picker">
    <b>Chọn đề MOS (macOS / Linux):</b>
    <select id="examSel" style="flex:1;min-width:260px"></select>
    <select id="modeSel" aria-label="Chọn chế độ trước khi vào đề">
      <option value="training">Training Mode</option>
      <option value="testing">Testing Mode (50 phút)</option>
    </select>
    <button class="abtn primary" onclick="startExam()">Bắt đầu làm bài →</button>
  </div>
  <div id="examView" style="display:none;flex-direction:column;gap:6px">
    <div class="meta"><b id="tHead"></b><span class="obj" id="tObj"></span></div>
    <p class="task-text" id="tText"></p>
    <details class="hint" id="hintBox" style="display:none"><summary>Gợi ý</summary><div id="hintText" style="margin-top:4px"></div></details>
    <details class="hint" id="solBox" style="display:none"><summary>Xem cách làm</summary><div id="solText" style="margin-top:4px"></div></details>
  </div>
  <div id="reportView" style="display:none"></div>
</main>

<footer class="act" id="actBar" style="display:none">
  <div class="ag"><button class="abtn" id="btnPrev" onclick="move(-1)">← Câu trước</button></div>
  <div class="ag">
    <button class="abtn" id="btnFlag" onclick="toggleFlag()">⚑ Đánh dấu xem lại</button>
    <button class="abtn" id="btnDone" onclick="toggleDone()">✓ Đánh dấu hoàn thành</button>
    <button class="abtn primary" id="btnCheck" onclick="gradeNow()">Kiểm tra câu này</button>
    <span class="badge" id="inlineFb"></span>
  </div>
  <div class="ag"><button class="abtn" id="btnNext" onclick="move(1)">Câu sau →</button></div>
</footer>

<script>
const CODE={excel:'EXCEL · MO-210',word:'WORD · MO-110',powerpoint:'POWERPOINT · MO-310'};
let S=null,pi=0,tab=1,lockedMode='training',fontPx=14,elapsed=0,rem=3000,lastTick=0,timerId=null;
const flags={},dones={},grades={};

if(window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches){
  document.documentElement.setAttribute('data-theme','dark');
}

function fmt(s){s=Math.max(0,s|0);return String((s/60)|0).padStart(2,'0')+':'+String(s%60).padStart(2,'0');}
function toggleMenu(){document.getElementById('moreMenu').classList.toggle('open');}
function toggleTheme(){
  const cur=document.documentElement.getAttribute('data-theme');
  document.documentElement.setAttribute('data-theme',cur==='dark'?'light':'dark');
  document.getElementById('moreMenu').classList.remove('open');
}
function adjFont(d){fontPx=d===0?14:Math.max(11,Math.min(20,fontPx+d*1.5));document.getElementById('tText').style.fontSize=fontPx+'px';}

async function init(){
  const d=await (await fetch('/api/exams')).json();
  document.getElementById('examSel').innerHTML=(d.items||[]).map(x=>`<option value="${x.file}">[${x.app.toUpperCase()}] ${x.title} (${x.tasks} câu)</option>`).join('');
  setInterval(pollSave,1500);
}

async function startExam(){
  const file=document.getElementById('examSel').value;
  lockedMode=document.getElementById('modeSel').value;
  S=await (await fetch('/api/load',{method:'POST',body:JSON.stringify({file})})).json();
  document.documentElement.setAttribute('data-subject',S.app||'excel');
  document.getElementById('brand').textContent=CODE[S.app]||'EXCEL · MO-210';
  pi=0;tab=1;elapsed=0;rem=(S.durationMinutes||50)*60;lastTick=S.lastSaveTick||0;
  ['s1','projLbl','modeLbl','clock','btnOpenOffice','btnReset','btnSubmit','tabsBar','actBar'].forEach(id=>document.getElementById(id).style.display='');
  document.getElementById('fontGrp').style.display='inline-flex';
  document.getElementById('pickerView').style.display='none';
  document.getElementById('reportView').style.display='none';
  document.getElementById('examView').style.display='flex';
  document.getElementById('modeLbl').textContent=lockedMode==='testing'?'Testing':'Training';
  document.getElementById('clock').textContent=lockedMode==='testing'?fmt(rem):fmt(0);
  if(timerId) clearInterval(timerId);
  timerId=setInterval(()=>{
    elapsed++;
    if(lockedMode==='testing'){rem=Math.max(0,rem-1);document.getElementById('clock').textContent=fmt(rem);}
    else{document.getElementById('clock').textContent=fmt(elapsed);}
  },1000);
  render();
  openNative();
}

function changeExam(){
  document.getElementById('moreMenu').classList.remove('open');
  if(timerId) clearInterval(timerId);
  S=null;
  ['s1','projLbl','modeLbl','clock','fontGrp','btnOpenOffice','btnReset','btnSubmit','tabsBar','actBar'].forEach(id=>document.getElementById(id).style.display='none');
  document.getElementById('examView').style.display='none';
  document.getElementById('reportView').style.display='none';
  document.getElementById('pickerView').style.display='flex';
}

function keyOf(p,t){return p.id+':'+t.id;}

function render(){
  if(!S) return;
  const p=S.projects[pi];
  document.getElementById('projLbl').textContent=`Dự án ${pi+1}/${S.projects.length}`;
  const nav=document.getElementById('tabsBar');
  let html=`<button class="tab ${tab===0?'active':''}" onclick="setTab(0)">Tổng quan</button>`;
  p.tasks.forEach((t,i)=>{
    const k=keyOf(p,t);
    const marks=(dones[k]?'✓ ':'')+(flags[k]?'⚑ ':'');
    html+=`<button class="tab ${tab===i+1?'active':''}" onclick="setTab(${i+1})">${marks}Câu ${i+1}</button>`;
  });
  nav.innerHTML=html;

  const isTr=lockedMode==='training';
  document.getElementById('btnCheck').style.display=isTr?'':'none';
  document.getElementById('btnPrev').disabled=tab<=0;
  document.getElementById('btnNext').disabled=tab>=p.tasks.length;
  document.getElementById('btnFlag').disabled=tab===0;
  document.getElementById('btnDone').disabled=tab===0;
  document.getElementById('tText').style.fontSize=fontPx+'px';

  if(tab===0){
    const doneC=p.tasks.filter(t=>dones[keyOf(p,t)]).length;
    const flagC=p.tasks.filter(t=>flags[keyOf(p,t)]).length;
    document.getElementById('tHead').textContent=`Tổng quan · ${p.title}`;
    document.getElementById('tObj').textContent=`Hoàn thành ${doneC}/${p.tasks.length} · Đánh dấu ${flagC}`;
    document.getElementById('tText').textContent=`File thực hành: ${p.file}. Bấm "Mở trong Office" để làm bài, bấm Cmd+S / Ctrl+S để tự động chấm ở chế độ Training.`;
    document.getElementById('hintBox').style.display='none';
    document.getElementById('solBox').style.display='none';
    document.getElementById('inlineFb').textContent='';
  } else {
    const t=p.tasks[tab-1], k=keyOf(p,t);
    document.getElementById('tHead').textContent=`Câu ${tab}/${p.tasks.length}`;
    document.getElementById('tObj').textContent=t.objective||'';
    document.getElementById('tText').textContent=t.text;
    document.getElementById('btnFlag').className='abtn '+(flags[k]?'warn-on':'');
    document.getElementById('btnDone').className='abtn '+(dones[k]?'ok-on':'');
    document.getElementById('hintBox').style.display=(isTr&&t.hints&&t.hints.length)?'':'none';
    document.getElementById('hintBox').open=false;
    document.getElementById('hintText').textContent=(t.hints||[]).join(' · ');
    document.getElementById('solBox').style.display=(isTr&&t.solution)?'':'none';
    document.getElementById('solBox').open=false;
    document.getElementById('solText').textContent=t.solution||'';
    const g=grades[k];
    const fb=document.getElementById('inlineFb');
    if(isTr&&g){fb.className='badge '+(g.correct?'ok':'err');fb.textContent=(g.correct?'✓ Đạt':'✗ Chưa đạt')+` (${g.earned}/${g.max})`;}
    else{fb.textContent='';}
  }
}

function setTab(i){tab=i;render();}
function move(d){if(!S)return;tab=Math.max(0,Math.min(S.projects[pi].tasks.length,tab+d));render();}
function toggleFlag(){if(!S||tab===0)return;const k=keyOf(S.projects[pi],S.projects[pi].tasks[tab-1]);flags[k]=!flags[k];render();}
function toggleDone(){if(!S||tab===0)return;const k=keyOf(S.projects[pi],S.projects[pi].tasks[tab-1]);dones[k]=!dones[k];render();}
async function openNative(){if(!S)return;await fetch(`/api/open-project?project=${encodeURIComponent(S.projects[pi].id)}`,{method:'POST'});}
async function resetProj(){
  if(!S||!confirm('Khôi phục file của project này về trạng thái gốc?'))return;
  await fetch(`/api/reset-project?project=${encodeURIComponent(S.projects[pi].id)}`,{method:'POST'});
  openNative();
}
async function gradeNow(){
  if(!S||tab===0)return;
  const p=S.projects[pi],t=p.tasks[tab-1],k=keyOf(p,t);
  const r=await (await fetch(`/api/grade-task?project=${encodeURIComponent(p.id)}&task=${encodeURIComponent(t.id)}`,{method:'POST'})).json();
  grades[k]=r;if(r.correct)dones[k]=true;render();
}
async function pollSave(){
  if(!S||lockedMode!=='training'||tab===0)return;
  const st=await (await fetch('/api/state')).json();
  if(st.lastSaveTick&&st.lastSaveTick!==lastTick){lastTick=st.lastSaveTick;gradeNow();}
}
async function submitProj(){
  if(!S)return;
  const p=S.projects[pi];
  const doneC=p.tasks.filter(t=>dones[keyOf(p,t)]).length;
  if(!confirm(`Nộp Dự án ${pi+1}/${S.projects.length} (Đã hoàn thành ${doneC}/${p.tasks.length})?`))return;
  if(pi+1<S.projects.length){pi++;tab=1;render();openNative();return;}
  if(timerId) clearInterval(timerId);
  const r=await (await fetch('/api/submit',{method:'POST'})).json();
  document.getElementById('examView').style.display='none';
  document.getElementById('tabsBar').style.display='none';
  document.getElementById('actBar').style.display='none';
  const rv=document.getElementById('reportView');
  rv.style.display='block';
  rv.innerHTML=`<b>Kết quả bài thi: ${r.score1000}/1000 — ${r.passed?'ĐẠT':'CHƯA ĐẠT'}</b> (Mức đạt: ${r.passingScore}) · Thời gian: ${fmt(elapsed)} · Câu chưa đạt: ${(r.missed||[]).length} <button class="abtn" style="margin-left:8px" onclick="changeExam()">Chọn đề khác</button>`;
}
window.addEventListener('keydown',e=>{
  if(!e.altKey||!S)return;
  if(e.key==='ArrowLeft'){e.preventDefault();move(-1);}
  else if(e.key==='ArrowRight'){e.preventDefault();move(1);}
  else if(e.key.toLowerCase()==='f'){e.preventDefault();toggleFlag();}
  else if(e.key.toLowerCase()==='d'){e.preventDefault();toggleDone();}
});
init();
</script>
</body></html>
""";
}
