using System.Text;
using System.Text.Json;
using ExamEngine;

// mospractice-cli: công cụ dòng lệnh dùng chung (chạy được trên Windows/Linux/macOS, không cần Excel) cho LMS và giáo viên:
// chấm bài nộp, đóng gói bài giao, nhập/xuất đề CSV, in đề, dựng file Excel của project.
static string? Opt(string[] a, string name) { int i = Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
static bool Flag(string[] a, string name) => Array.IndexOf(a, name) >= 0;
static string Need(string[] a, string name) => Opt(a, name) ?? throw new ArgumentException($"Thiếu tham số {name}");

static Func<string, Exam?> ExamFinder(string path)
{
    var cache = new Dictionary<string, Exam?>();
    var files = Directory.Exists(path) ? Directory.GetFiles(path, "*.json").ToList() : new List<string> { path };
    foreach (var f in files) { try { var e = Exam.Load(f); cache[e.Id] = e; } catch { } }
    return id => cache.TryGetValue(id, out var e) ? e : null;
}

static void Usage()
{
    Console.WriteLine(@"mospractice-cli <lệnh> [tham số]
  grade           --submission x.zip --exams <thư mục|file.json> [--json]        chấm lại một bài nộp
  grade-task      (--exam exam.json --project p1 --task p1t1 | --spec task.json) --file f.xlsx [--json]  chấm 1 task trên file Excel
  grade-folder    --dir <thư mục zip> --exams <thư mục đề> [--csv out.csv] [--leaderboard]
  make-submission --exam exam.json --output p1=file.xlsx [--output p2=...] --student-id ID --student-name TEN [--class LOP] --out x.zip
  pack            --exam exam.json --out x.mospractice [--server URL --assignment ID --submit-url URL --token T --due ISO --version N --title T] [--key private.pem]
  verify          --package x.mospractice [--trust public.pem]
  keygen          --out <thư mục>                                                 tạo cặp khoá ký đề (private.pem / public.pem)
  csv-export      --exam exam.json --out exam.csv
  csv-import      --in exam.csv|exam.xlsx --out exam.json [--id ID --title T --minutes N]
  print           --exam exam.json --out exam.html [--solutions] [--lang vi|en]
  build-workbook  --exam exam.json --project p1 --out file.xlsx                   dựng file Excel ban đầu của project (cho học viên tải về)
  build-spec      --spec workbook.json --out file.xlsx                            dựng file Excel từ một WorkbookSpec
  validate        --exam <exam.json|thư mục> [--check-zero] [--json]              kiểm tra cấu trúc đề & xác nhận 0 điểm trên file gốc");
}

try
{
    if (args.Length == 0) { Usage(); return 1; }
    switch (args[0])
    {
        case "grade":
        {
            var row = SubmissionBatch.GradeOne(Need(args, "--submission"), ExamFinder(Need(args, "--exams")));
            if (Flag(args, "--json"))
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    file = row.File, examId = row.ExamId, studentId = row.StudentId, studentName = row.StudentName, className = row.ClassName, claimed = row.Claimed, regraded = row.Regraded,
                    match = row.Match, integrityOk = row.IntegrityOk, integrity = row.Integrity, error = row.Error, elapsedSeconds = row.ElapsedSeconds,
                    projects = row.Projects.Select(p => new { id = p.project, earned = p.earned, max = p.max }),
                    tasks = row.Tasks.Select(t => new { project = t.Project, id = t.Task, earned = t.Earned, max = t.Max, correct = t.Correct })
                }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
            else
                Console.WriteLine($"{row.StudentName} ({row.StudentId}) {row.ExamId}: báo {row.Claimed}, chấm lại {row.Regraded}, toàn vẹn {(row.IntegrityOk ? "OK" : "LỖI: " + row.Integrity)} {row.Error}");
            return row.Error == "" ? 0 : 2;
        }
        case "grade-task":
        {
            TaskDef task;
            var appKind = Opt(args, "--app");
            if (Opt(args, "--spec") is { } specPath)
            {
                task = JsonSerializer.Deserialize<TaskDef>(File.ReadAllText(specPath), ExamJson.Read)
                    ?? throw new InvalidDataException("Không đọc được task spec.");
            }
            else
            {
                var exam = Exam.Load(Need(args, "--exam"));
                appKind ??= exam.App;
                var pid = Need(args, "--project");
                var tid = Need(args, "--task");
                var proj = exam.Projects.FirstOrDefault(p => p.Id == pid) ?? throw new ArgumentException($"Không có project '{pid}'");
                task = proj.Tasks.FirstOrDefault(t => t.Id == tid) ?? throw new ArgumentException($"Không có task '{tid}'");
            }
            var tr = Grader.GradeTaskAuto(appKind, Need(args, "--file"), task);
            int passed = tr.Checks.Count(c => c.Passed);
            int total = tr.Checks.Count;
            if (Flag(args, "--json"))
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    taskId = tr.Task.Id,
                    earned = tr.Earned,
                    max = tr.Max,
                    correct = tr.FullyCorrect,
                    criteriaPassed = passed,
                    criteriaTotal = total,
                    checks = tr.Checks.Select(c => new { type = c.Def.Type, property = c.Def.Property, passed = c.Passed, message = c.Message, earned = c.Score, max = c.Def.Points })
                }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
            else
                Console.WriteLine($"Task {tr.Task.Id}: {tr.Earned}/{tr.Max} ({passed}/{total} tiêu chí) {(tr.FullyCorrect ? "ĐẠT" : "CHƯA ĐẠT")}");
            return 0;
        }
        case "grade-folder":
        {
            var rows = SubmissionBatch.GradeFolder(Need(args, "--dir"), ExamFinder(Need(args, "--exams")));
            if (Flag(args, "--leaderboard")) rows = SubmissionBatch.Leaderboard(rows);
            if (Opt(args, "--csv") is { } csv) { SubmissionBatch.WriteCsv(csv, rows); Console.WriteLine($"Đã ghi {rows.Count} dòng vào {csv}"); }
            foreach (var r in rows) Console.WriteLine($"{r.StudentId,-12} {r.StudentName,-24} {r.ExamId,-40} báo {r.Claimed,4}  chấm lại {r.Regraded,4}  {(r.IntegrityOk ? "" : "[TOÀN VẸN] ")}{r.Error}");
            return 0;
        }
        case "make-submission":
        {
            var exam = Exam.Load(Need(args, "--exam"));
            var outputs = new Dictionary<string, string>();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--output") { var kv = args[i + 1].Split('=', 2); outputs[kv[0]] = kv[1]; }
            var result = new ExamResult();
            foreach (var p in exam.Projects) result.Projects.Add(outputs.TryGetValue(p.Id, out var f) ? Grader.GradeProject(f, p) : Grader.Ungraded(p));
            var meta = new SubmissionMeta
            {
                ExamId = exam.Id, ExamTitle = exam.Title, Student = new StudentInfo { Id = Need(args, "--student-id"), Name = Need(args, "--student-name"), ClassName = Opt(args, "--class") ?? "" },
                StartedAt = DateTime.Now.AddMinutes(-20), FinishedAt = DateTime.Now, ElapsedSeconds = 1200, Score1000 = result.Score1000, Earned = result.Earned, Max = result.Max
            };
            var sources = new List<string>();
            foreach (var p in exam.Projects)
            {
                var pr = result.Projects[exam.Projects.IndexOf(p)];
                if (!outputs.TryGetValue(p.Id, out var src)) continue;
                meta.Files.Add(new SubmissionFile { Project = p.Id, Title = p.Title, File = $"{p.Id}{Path.GetExtension(src)}", Earned = pr.Earned, Max = pr.Max, Graded = true });
                sources.Add(src);
                foreach (var t in pr.Tasks) meta.Tasks.Add(new SubmissionTask { Project = p.Id, Task = t.Task.Id, Earned = t.Earned, Max = t.Max, Correct = t.FullyCorrect });
            }
            SubmissionPackage.Write(Need(args, "--out"), meta, sources, "<html><body>simulated submission</body></html>");
            Console.WriteLine($"Đã tạo {Opt(args, "--out")} (điểm {result.Score1000}/1000)");
            return 0;
        }
        case "pack":
        {
            LmsInfo? lms = null;
            if (Opt(args, "--assignment") != null || Opt(args, "--submit-url") != null)
                lms = new LmsInfo
                {
                    ServerUrl = Opt(args, "--server") ?? "", AssignmentId = Opt(args, "--assignment") ?? "", SubmitUrl = Opt(args, "--submit-url") ?? "", Token = Opt(args, "--token") ?? "",
                    Title = Opt(args, "--title") ?? "", DueAt = Opt(args, "--due") ?? "", Version = int.TryParse(Opt(args, "--version"), out var v) ? v : 1
                };
            var key = Opt(args, "--key") is { } kp ? File.ReadAllText(kp) : null;
            var m = AssignmentPackage.Create(Need(args, "--out"), Need(args, "--exam"), lms, key);
            Console.WriteLine($"Đã tạo {Opt(args, "--out")}: đề {m.ExamId}, {m.Files.Count} file, {(m.Signature != "" ? "đã ký (khoá " + m.KeyId + ")" : "không ký")}");
            return 0;
        }
        case "verify":
        {
            var keys = new List<string>();
            if (Opt(args, "--trust") is { } t) keys.Add(File.ReadAllText(t));
            var dest = Path.Combine(Path.GetTempPath(), "pkg_" + Guid.NewGuid().ToString("N"));
            try
            {
                var pk = AssignmentPackage.Open(Need(args, "--package"), dest, keys, out var issues);
                Console.WriteLine($"Đề: {pk.Manifest.ExamId} v{pk.Manifest.Version}; ký: {(pk.Signed ? "có" : "không")}; tin cậy: {(pk.Trusted ? "CÓ" : "không")}");
                foreach (var i in issues) Console.WriteLine("  ! " + i);
                return issues.Count == 0 ? 0 : 3;
            }
            finally { try { Directory.Delete(dest, true); } catch { } }
        }
        case "keygen":
        {
            var dir = Need(args, "--out"); Directory.CreateDirectory(dir);
            var (priv, pub) = AssignmentPackage.GenerateKeyPair();
            File.WriteAllText(Path.Combine(dir, "private.pem"), priv); File.WriteAllText(Path.Combine(dir, "public.pem"), pub);
            Console.WriteLine($"Đã tạo {dir}/private.pem (GIỮ BÍ MẬT) và public.pem (phát cho học viên/LMS). Key id: {AssignmentPackage.KeyIdOf(pub)}");
            return 0;
        }
        case "csv-export":
            File.WriteAllText(Need(args, "--out"), ExamCsv.Export(Exam.Load(Need(args, "--exam"))), new UTF8Encoding(true));
            Console.WriteLine("Đã xuất " + Opt(args, "--out")); return 0;
        case "csv-import":
        {
            var exam = ExamCsv.ImportFile(Need(args, "--in"), Opt(args, "--id"), Opt(args, "--title"), int.TryParse(Opt(args, "--minutes"), out var mm) ? mm : 30);
            var errs = ExamValidator.Validate(exam, Path.GetDirectoryName(Path.GetFullPath(Need(args, "--out"))));
            File.WriteAllText(Need(args, "--out"), JsonSerializer.Serialize(exam, ExamJson.Write), new UTF8Encoding(false));
            Console.WriteLine($"Đã nhập {exam.Projects.Sum(p => p.Tasks.Count)} task vào {Opt(args, "--out")}" + (errs.Count == 0 ? " (hợp lệ)" : $" - {errs.Count} điều cần bổ sung (thường là file mẫu/workbook của project):"));
            foreach (var e in errs.Take(20)) Console.WriteLine("  ! " + e);
            return 0;
        }
        case "print":
            File.WriteAllText(Need(args, "--out"), ExamPrint.ToHtml(Exam.Load(Need(args, "--exam")), Flag(args, "--solutions"), Opt(args, "--lang") ?? "en"), new UTF8Encoding(true));
            Console.WriteLine("Đã tạo " + Opt(args, "--out")); return 0;
        case "build-workbook":
        {
            var examPath = Need(args, "--exam");
            var exam = Exam.Load(examPath);
            var proj = exam.Projects.FirstOrDefault(p => p.Id == Need(args, "--project")) ?? throw new ArgumentException("Không có project này");
            if (proj.Workbook != null) WorkbookBuilder.Build(proj.Workbook, Need(args, "--out"), proj.Files);
            else File.Copy(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(examPath))!, proj.Template), Need(args, "--out"), true);
            Console.WriteLine("Đã tạo " + Opt(args, "--out")); return 0;
        }
        case "build-spec":
            WorkbookBuilder.Build(WorkbookSpec.FromJson(File.ReadAllText(Need(args, "--spec"))), Need(args, "--out"));
            Console.WriteLine("Đã tạo " + Opt(args, "--out")); return 0;
        case "validate":
        {
            var target = Need(args, "--exam");
            var checkZero = Flag(args, "--check-zero");
            var asJson = Flag(args, "--json");
            var files = Directory.Exists(target)
                ? Directory.GetFiles(target, "*.json", SearchOption.TopDirectoryOnly).OrderBy(x => x).ToList()
                : new List<string> { target };
            var reports = new List<object>();
            int totalErrors = 0;
            foreach (var f in files)
            {
                var exam = Exam.Load(f);
                var baseDir = Path.GetDirectoryName(Path.GetFullPath(f));
                var schemaErrs = ExamValidator.Validate(exam, baseDir);
                var zeroErrs = checkZero ? ExamValidator.ValidateStarterZeroScore(exam, baseDir) : new List<string>();
                var allErrs = schemaErrs.Concat(zeroErrs).ToList();
                totalErrors += allErrs.Count;
                reports.Add(new
                {
                    file = Path.GetFileName(f),
                    examId = exam.Id,
                    app = Grader.NormalizeApp(exam.App),
                    projects = exam.Projects.Count,
                    tasks = exam.Projects.Sum(p => p.Tasks.Count),
                    valid = allErrs.Count == 0,
                    errors = allErrs
                });
                if (!asJson)
                {
                    Console.WriteLine($"[{(allErrs.Count == 0 ? "PASS" : "FAIL")}] {exam.Id} ({Grader.NormalizeApp(exam.App)}, {exam.Projects.Count} project, {exam.Projects.Sum(p => p.Tasks.Count)} task)");
                    foreach (var e in allErrs) Console.WriteLine("  ! " + e);
                }
            }
            if (asJson)
                Console.WriteLine(JsonSerializer.Serialize(new { ok = totalErrors == 0, count = files.Count, reports }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true }));
            return totalErrors == 0 ? 0 : 2;
        }
        case "diff-suggest":
        {
            var checks = SolutionRecorder.SuggestChecks(Need(args, "--before"), Need(args, "--after"), Opt(args, "--app"));
            Console.WriteLine(JsonSerializer.Serialize(new { count = checks.Count, checks }, ExamJson.Write));
            return 0;
        }
        case "seed-variant":
        {
            var exam = Exam.Load(Need(args, "--exam"));
            var seed = Need(args, "--seed");
            var variant = SeedVariant.ApplyToExam(exam, seed);
            var outPath = Opt(args, "--out");
            var json = JsonSerializer.Serialize(variant, ExamJson.Write);
            if (!string.IsNullOrEmpty(outPath)) File.WriteAllText(outPath, json, new UTF8Encoding(false));
            else Console.WriteLine(json);
            return 0;
        }
        default: Usage(); return 1;
    }
}
catch (Exception ex) { Console.Error.WriteLine("Lỗi: " + ex.Message); return 1; }
