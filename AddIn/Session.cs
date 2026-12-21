using System.Text.Json;
using ExamEngine;
using ExcelDna.Integration;

namespace ExcelPractice;

/// <summary>
/// Một lượt thi gồm nhiều project (mỗi project một workbook): mở/đổi project, timer, chấm project/task,
/// thống kê, lưu lịch sử và lưu trạng thái để làm tiếp sau khi đóng Excel.
/// </summary>
public class Session
{
    /// <summary>Lượt thi đang chạy (khung đề được tạo lại ở cửa sổ mới vẫn nối tiếp được).</summary>
    public static Session? Active;

    public Exam Exam { get; private set; } = null!;
    public bool TestMode { get; private set; }
    /// <summary>Chế độ Bài tập: không gợi ý/lời giải/kiểm tra từng task (như Test) nhưng không giới hạn thời gian, chấm lại được và nộp bài (.zip gồm output + điểm).</summary>
    public bool Assignment { get; private set; }
    public StudentInfo Student { get; private set; } = new();
    /// <summary>Thông tin LMS của bài (nơi nộp bài). Có khi bài được mở từ gói giao bài.</summary>
    public LmsInfo? Lms { get; set; }
    /// <summary>Mã phiên thi trên server (chế độ Thi khi có kết nối LMS).</summary>
    public string ServerSessionId { get; set; } = "";
    /// <summary>Cảnh báo mất focus khi làm bài Thi.</summary>
    public List<FocusWarning> FocusWarnings { get; } = new();
    public DateTime StartedAt { get; private set; } = DateTime.Now;
    public DateTime FinishedAt { get; private set; }
    public ExamResult? LastResult { get; private set; }
    /// <summary>Test khóa project sau khi chấm; Bài tập thì không khóa.</summary>
    public bool Locking => TestMode && !Assignment;
    public double ActiveSeconds => _active;
    double _active;
    readonly string?[] _submitPath = new string?[64];     // bản cuối của từng project để đóng gói nộp bài (không đổi đường dẫn file đang mở)
    /// <summary>Lỗi khi chấm (nếu có) - hiển thị trong báo cáo để không bị nhầm thành 0 điểm vô cớ.</summary>
    public List<string> GradeErrors { get; } = new();
    public DateTime EndTime { get; private set; }
    public int ProjectIndex { get; private set; }
    /// <summary>-1 = tab Overview, &gt;= 0 = chỉ số task.</summary>
    public int TaskIndex { get; set; } = -1;
    public ProjectResult?[] Results { get; private set; } = Array.Empty<ProjectResult?>();
    /// <summary>Task được đánh dấu "Mark for review".</summary>
    public HashSet<string> Flagged { get; private set; } = new();
    /// <summary>Task được đánh dấu "Mark Completed".</summary>
    public HashSet<string> Completed { get; private set; } = new();
    /// <summary>Thời gian (giây) đã ở trên từng task.</summary>
    public Dictionary<string, double> TaskSeconds { get; private set; } = new();
    /// <summary>Số lần mở gợi ý/lời giải cho từng task.</summary>
    public Dictionary<string, int> HintsUsed { get; private set; } = new();

    public ProjectDef Project => Exam.Projects[ProjectIndex];
    public TaskDef? CurrentTask => TaskIndex >= 0 && TaskIndex < Project.Tasks.Count ? Project.Tasks[TaskIndex] : null;
    public TimeSpan Remaining => EndTime - DateTime.Now;
    /// <summary>Test mode: project hiện tại đã chấm nên không được sửa/chấm lại.</summary>
    public bool IsLocked => Locking && Results[ProjectIndex] != null;

    string _examDir = "";
    string _stem = "";
    string[] _openPath = Array.Empty<string>();
    readonly string?[] _autoPath = new string?[64];
    int _ver;
    DateTime _lastTick = DateTime.Now;
    DateTime _lastState = DateTime.MinValue;
    readonly Dictionary<string, double> _statSeconds = new();
    readonly Dictionary<string, int> _statHints = new();

    static dynamic App => ExcelDnaUtil.Application;
    static string DataDir => ExamLibrary.DataDir;
    static string SessionsDir => Path.Combine(DataDir, "sessions");

    /// <summary>Thư mục chứa đề: cạnh file .xll, hoặc %LOCALAPPDATA%\ExcelPractice\Exams.</summary>
    public static string ExamsDir()
    {
        var xllDir = Path.GetDirectoryName(ExcelDnaUtil.XllPath) ?? "";
        var a = Path.Combine(xllDir, "Exams");
        return Directory.Exists(a) ? a : Path.Combine(DataDir, "Exams");
    }

    // ------------------------------------------------------------------ khởi tạo
    public Session(string examJsonPath, bool testMode, bool assignment = false, StudentInfo? student = null)
        : this(Exam.Load(examJsonPath), Path.GetDirectoryName(Path.GetFullPath(examJsonPath))!, testMode, assignment, student) { }

    /// <summary>Tạo lượt thi từ một đề trong bộ nhớ (đề thường hoặc đề ôn tập ghép từ nhiều đề).</summary>
    public Session(Exam exam, string examDir, bool testMode, bool assignment = false, StudentInfo? student = null)
    {
        if (exam.Projects.Count == 0) throw new InvalidDataException("Đề không có project nào.");
        Exam = exam;
        Assignment = assignment;
        TestMode = testMode || assignment;
        Student = student ?? new StudentInfo();
        StartedAt = DateTime.Now;
        _examDir = examDir;
        foreach (var p in exam.Projects) { p.BaseDir ??= examDir; p.SourceExamId ??= exam.Id; }

        Directory.CreateDirectory(SessionsDir);
        _stem = $"{ExamLibrary.Sanitize(exam.Id)}_{DateTime.Now:yyyyMMdd_HHmmss}";
        Results = new ProjectResult?[exam.Projects.Count];
        _openPath = new string[exam.Projects.Count];
        for (int i = 0; i < exam.Projects.Count; i++)
        {
            _openPath[i] = NewPath(i);
            CreateWorkbookFile(i, _openPath[i]);
        }
        // Nếu đề có tệp CSV/TXT đính kèm, cho phép người dùng chọn thư mục lưu thay vì ép lưu vào Documents
        var hasCsvData = exam.Projects.Any(pr => (pr.Files ?? Enumerable.Empty<FileSpec>()).Any(f =>
            !string.IsNullOrWhiteSpace(f.Name) &&
            (f.Name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) ||
             f.Name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ||
             f.Name.EndsWith(".tsv", StringComparison.OrdinalIgnoreCase))));
        if (hasCsvData)
        {
            Directory.CreateDirectory(ExamPaths.DefaultFilesDir);
            using var fb = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = "Chọn thư mục lưu file dữ liệu (.csv / .txt) của đề thi.\n(Bấm Cancel để dùng mặc định: Documents\\ExcelPracticeFiles)",
                SelectedPath = ExamPaths.FilesDir,
                UseDescriptionForTitle = true,
            };
            ExamPaths.CustomFilesDir = fb.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(fb.SelectedPath)
                ? fb.SelectedPath
                : null;
        }
        else
        {
            ExamPaths.CustomFilesDir = null;
        }
        foreach (var pr in exam.Projects) ExamPaths.WriteFiles(pr.Files);   // tệp đính kèm (vd Accessories.csv) vào thư mục đã chọn (hoặc mặc định)
        EndTime = assignment ? DateTime.Now.AddYears(5) : DateTime.Now.AddMinutes(exam.DurationMinutes);   // bài tập không giới hạn thời gian
        ProjectIndex = 0;
        App.Workbooks.Open(_openPath[0]);
        _lastTick = DateTime.Now;
        SaveState(true);
    }

    /// <summary>Khôi phục lượt thi dở từ trạng thái đã lưu.</summary>
    public static Session Resume(SessionState st) => new(st);

    Session(SessionState st)
    {
        Exam = JsonSerializer.Deserialize<Exam>(st.ExamData, ExamJson.Read) ?? throw new InvalidDataException("Không đọc được đề đã lưu.");
        TestMode = st.TestMode;
        Assignment = st.Assignment;
        Student = st.Student ?? new StudentInfo();
        Lms = st.Lms;
        ServerSessionId = st.ServerSessionId ?? "";
        if (st.FocusWarnings != null) FocusWarnings.AddRange(st.FocusWarnings);
        StartedAt = st.StartedAt == default ? DateTime.Now : st.StartedAt;
        _active = st.ActiveSeconds;
        _examDir = st.ExamDir;
        for (int i = 0; i < Exam.Projects.Count; i++)
        {
            Exam.Projects[i].BaseDir = i < st.BaseDirs.Count ? st.BaseDirs[i] : _examDir;
            Exam.Projects[i].SourceExamId = i < st.SourceIds.Count ? st.SourceIds[i] : Exam.Id;
        }
        Directory.CreateDirectory(SessionsDir);
        _stem = $"resume_{ExamLibrary.Sanitize(Exam.Id)}_{DateTime.Now:yyyyMMdd_HHmmss}";
        _openPath = st.OpenPaths.ToArray();
        Results = new ProjectResult?[Exam.Projects.Count];
        for (int i = 0; i < Results.Length && i < st.Results.Count; i++)
            Results[i] = FromDto(Exam.Projects[i], st.Results[i]);
        Completed = new HashSet<string>(st.Completed);
        Flagged = new HashSet<string>(st.Flagged);
        TaskSeconds = new Dictionary<string, double>(st.TaskSeconds);
        HintsUsed = new Dictionary<string, int>(st.HintsUsed);
        foreach (var kv in TaskSeconds) _statSeconds[kv.Key] = kv.Value;     // đã ghi thống kê (nếu có) tới thời điểm này
        foreach (var kv in HintsUsed) _statHints[kv.Key] = kv.Value;
        ProjectIndex = Math.Clamp(st.ProjectIndex, 0, Exam.Projects.Count - 1);
        TaskIndex = st.TaskIndex;
        EndTime = Assignment ? DateTime.Now.AddYears(5) : DateTime.Now.AddSeconds(Math.Max(5, st.RemainingSeconds));

        // chọn bản mới nhất của project đang làm (bản tự lưu nếu mới hơn)
        var cur = _openPath[ProjectIndex];
        var auto = ProjectIndex < st.AutoPaths.Count ? st.AutoPaths[ProjectIndex] : null;
        if (auto != null && File.Exists(auto) && (!File.Exists(cur) || File.GetLastWriteTime(auto) > File.GetLastWriteTime(cur)))
        {
            var np = NewPath(ProjectIndex);
            File.Copy(auto, np, true);
            _openPath[ProjectIndex] = np;
        }
        if (!File.Exists(_openPath[ProjectIndex])) CreateWorkbookFile(ProjectIndex, _openPath[ProjectIndex]);
        foreach (var pr in Exam.Projects) ExamPaths.WriteFiles(pr.Files);
        if (TryFindWorkbook(ProjectIndex) is { } open) { try { ((dynamic)open).Activate(); } catch { } }
        else App.Workbooks.Open(_openPath[ProjectIndex]);
        _lastTick = DateTime.Now;
        SaveState(true);
    }

    // ------------------------------------------------------------------ file
    /// <summary>Đuôi file làm bài: .xlsx cho đề dựng từ "workbook"; còn lại theo file mẫu (.xlsx hoặc .xlsm cho đề có macro).</summary>
    string Ext(int i)
    {
        var p = Exam.Projects[i];
        if (p.Workbook != null) return ".xlsx";
        var e = Path.GetExtension(p.Template ?? "").ToLowerInvariant();
        return e is ".xlsm" or ".xlsb" or ".xlsx" ? e : ".xlsx";
    }

    string NewPath(int i) => Path.Combine(SessionsDir, $"{_stem}_p{i + 1}_v{++_ver}{Ext(i)}");
    string AutoPathFor(int i) => Path.Combine(SessionsDir, $"{_stem}_p{i + 1}_auto{Ext(i)}");

    /// <summary>Tạo file làm bài của project: dựng từ "workbook" trong đề, hoặc copy file mẫu.</summary>
    void CreateWorkbookFile(int i, string path)
    {
        var p = Exam.Projects[i];
        if (p.Workbook != null) WorkbookBuilder.Build(p.Workbook, path, p.Files);
        else File.WriteAllBytes(path, File.ReadAllBytes(TemplatePath(i)));   // copy bằng byte để không kéo theo dấu "Downloaded from Internet"
    }

    string TemplatePath(int i)
    {
        var p = Exam.Projects[i];
        var path = Path.Combine(p.BaseDir ?? _examDir, p.Template);
        if (!File.Exists(path)) throw new FileNotFoundException("Không thấy file mẫu của project: " + path);
        return path;
    }

    // ------------------------------------------------------------------ Excel
    object? TryFindWorkbook(int project)
    {
        dynamic app = ExcelDnaUtil.Application;
        foreach (dynamic wb in app.Workbooks)
        {
            string full = wb.FullName;
            if (string.Equals(full, _openPath[project], StringComparison.OrdinalIgnoreCase)) return wb;
        }
        return null;
    }

    dynamic FindWorkbook(int project) =>
        TryFindWorkbook(project) ?? throw new InvalidOperationException("Không thấy workbook của project (có thể đã bị đóng): " + _openPath[project]);

    /// <summary>
    /// Chuyển sang project khác (hoặc làm lại project hiện tại nếu fresh = true).
    /// Lưu bản sao workbook cũ, mở workbook mới; trả về workbook cũ để caller đóng sau khi đã tạo khung đề mới.
    /// </summary>
    public object? SwitchTo(int target, bool fresh)
    {
        if (Locking && Results[target] != null)
            throw new InvalidOperationException("Project đã được chấm; trong chế độ Test không thể quay lại hoặc làm lại.");
        var old = TryFindWorkbook(ProjectIndex);
        if (old != null && !fresh)
        {
            var cp = NewPath(ProjectIndex);
            ((dynamic)old).SaveCopyAs(cp);
            _openPath[ProjectIndex] = cp;
        }
        if (fresh)
        {
            var np = NewPath(target);
            CreateWorkbookFile(target, np);
            ExamPaths.WriteFiles(Exam.Projects[target].Files);   // khôi phục tệp đính kèm gốc
            _openPath[target] = np;
            Results[target] = null;
        }
        App.Workbooks.Open(_openPath[target]);
        ProjectIndex = target;
        TaskIndex = -1;
        SaveState(true);
        return old;
    }

    public static void CloseWorkbook(object? wb)
    {
        if (wb == null) return;
        try { ((dynamic)wb).Close(false); } catch { }
    }

    /// <summary>Lưu project hiện tại. Trả về thông báo cho người dùng.</summary>
    public string SaveProject()
    {
        var wb = FindWorkbook(ProjectIndex);
        try
        {
            wb.Save();
            SaveState(true);
            return L.T("Đã lưu project.");
        }
        catch
        {
            var cp = NewPath(ProjectIndex);
            wb.SaveCopyAs(cp);
            return "Excel không cho lưu trực tiếp; đã lưu bản sao tại:\n" + cp;
        }
    }

    /// <summary>SaveCopyAs workbook hiện tại ra file tạm (gồm cả thay đổi chưa lưu) để chấm.</summary>
    string Snapshot()
    {
        var wb = FindWorkbook(ProjectIndex);
        var tmp = Path.Combine(Path.GetTempPath(), $"grade_{Guid.NewGuid():N}{Path.GetExtension(_openPath[ProjectIndex])}");
        try { wb.SaveCopyAs(tmp); }
        catch (Exception ex) { throw new InvalidOperationException("SaveCopyAs thất bại: " + ex.Message, ex); }
        try { if (ImageExporter.HasImageChecks(Project)) ImageExporter.ExportFor(wb, Project, tmp); }   // ảnh chuẩn bị cho check imageMatch
        catch { }
        return tmp;
    }

    // ------------------------------------------------------------------ thời gian, gợi ý, tự lưu
    /// <summary>Gọi mỗi nhịp timer: cộng thời gian vào task đang xem.</summary>
    public void AccumulateTime(bool onTask)
    {
        var now = DateTime.Now;
        var dt = (now - _lastTick).TotalSeconds;
        _lastTick = now;
        if (dt <= 0 || dt > 5) return;     // bỏ khoảng trống dài (máy ngủ, khung đề bị ẩn)
        _active += dt;
        var t = CurrentTask;
        if (onTask && t != null) TaskSeconds[t.Id] = TaskSeconds.GetValueOrDefault(t.Id) + dt;
    }

    public void UseHint(string taskId) => HintsUsed[taskId] = HintsUsed.GetValueOrDefault(taskId) + 1;

    /// <summary>Lưu bản sao workbook hiện tại + trạng thái, để mở lại Excel vẫn làm tiếp.</summary>
    public void Autosave()
    {
        try
        {
            var wb = TryFindWorkbook(ProjectIndex);
            if (wb != null)
            {
                var path = AutoPathFor(ProjectIndex);
                ((dynamic)wb).SaveCopyAs(path);
                _autoPath[ProjectIndex] = path;
            }
        }
        catch { /* tự lưu là cố gắng tốt nhất */ }
        SaveState(true);
    }

    public void SaveState(bool force = false)
    {
        if (!force && (DateTime.Now - _lastState).TotalSeconds < 3) return;
        _lastState = DateTime.Now;
        try
        {
            var st = new SessionState
            {
                Title = Exam.TitleL(),
                ExamData = JsonSerializer.Serialize(Exam, ExamJson.Write),
                ExamDir = _examDir,
                BaseDirs = Exam.Projects.Select(p => p.BaseDir).ToList(),
                SourceIds = Exam.Projects.Select(p => p.SourceExamId).ToList(),
                AutoPaths = Enumerable.Range(0, Exam.Projects.Count).Select(i => _autoPath[i]).ToList(),
                TestMode = TestMode,
                Assignment = Assignment,
                Student = Student,
                Lms = Lms,
                ServerSessionId = ServerSessionId,
                FocusWarnings = FocusWarnings.ToList(),
                StartedAt = StartedAt,
                ActiveSeconds = _active,
                RemainingSeconds = Math.Max(0, Remaining.TotalSeconds),
                ProjectIndex = ProjectIndex,
                TaskIndex = TaskIndex,
                OpenPaths = _openPath.ToList(),
                Completed = Completed.ToList(),
                Flagged = Flagged.ToList(),
                Results = Results.Select(ToDto).ToList(),
                TaskSeconds = new Dictionary<string, double>(TaskSeconds),
                HintsUsed = new Dictionary<string, int>(HintsUsed),
                Saved = DateTime.Now
            };
            st.Save();
        }
        catch { /* không để lỗi lưu trạng thái làm gián đoạn bài thi */ }
    }

    static ProjectResultDto? ToDto(ProjectResult? r) =>
        r == null ? null : new ProjectResultDto
        {
            Graded = r.Graded,
            Tasks = r.Tasks.Select(t => t.Checks.Select(c => new CheckDto { Passed = c.Passed, Message = c.Message, Earned = c.Earned }).ToList()).ToList()
        };

    static ProjectResult? FromDto(ProjectDef p, ProjectResultDto? dto)
    {
        if (dto == null) return null;
        var pr = new ProjectResult { Project = p, Graded = dto.Graded };
        for (int i = 0; i < p.Tasks.Count && i < dto.Tasks.Count; i++)
        {
            var t = p.Tasks[i];
            var tr = new TaskResult { Task = t };
            for (int k = 0; k < t.Checks.Count && k < dto.Tasks[i].Count; k++)
                tr.Checks.Add(new CheckResult(t.Checks[k], dto.Tasks[i][k].Passed, dto.Tasks[i][k].Message, dto.Tasks[i][k].Earned));
            pr.Tasks.Add(tr);
        }
        return pr;
    }

    // ------------------------------------------------------------------ chấm điểm
    /// <summary>Chế độ Practice: chấm riêng task đang chọn.</summary>
    public TaskResult GradeCurrentTask()
    {
        if (TestMode) throw new InvalidOperationException("Chế độ Test không có Check Task.");
        var task = CurrentTask ?? throw new InvalidOperationException("Chưa chọn task.");
        var tmp = Snapshot();
        try { return Grader.GradeTask(tmp, task); }
        finally { ImageExporter.Cleanup(tmp); }
    }

    /// <summary>Chấm project hiện tại (nút Grade Project).</summary>
    public ProjectResult GradeCurrentProject()
    {
        if (IsLocked) throw new InvalidOperationException("Project đã được chấm; trong chế độ Test không thể chấm lại.");
        var tmp = Snapshot();
        try
        {
            var r = Grader.GradeProject(tmp, Project);
            Results[ProjectIndex] = r;
            RecordStats(ProjectIndex);
            SaveState(true);
            return r;
        }
        finally { ImageExporter.Cleanup(tmp); }
    }

    void RecordStats(int i)
    {
        var r = Results[i];
        if (r == null || !r.Graded) return;
        var src = Exam.Projects[i].SourceExamId ?? Exam.Id;
        foreach (var tr in r.Tasks)
        {
            var id = tr.Task.Id;
            var secs = TaskSeconds.GetValueOrDefault(id) - _statSeconds.GetValueOrDefault(id);
            var hints = HintsUsed.GetValueOrDefault(id) - _statHints.GetValueOrDefault(id);
            try { StatsStore.Record(src, tr.Task, tr.FullyCorrect, Math.Max(0, secs), Math.Max(0, hints)); } catch { }
            _statSeconds[id] = TaskSeconds.GetValueOrDefault(id);
            _statHints[id] = HintsUsed.GetValueOrDefault(id);
        }
    }

    public void SyncServerEndTime(int durationSeconds)
    {
        if (durationSeconds > 0) EndTime = DateTime.Now.AddSeconds(durationSeconds);
        SaveState(true);
    }

    public void RecordFocusLoss(int durationSeconds)
    {
        FocusWarnings.Add(new FocusWarning
        {
            Timestamp = DateTime.UtcNow.ToString("o"),
            DurationSeconds = durationSeconds,
            Reason = "lost_focus"
        });
        SaveState(true);
    }

    /// <summary>Kết thúc bài thi: chấm các project chưa chấm, tính tổng, lưu lịch sử.</summary>
    public ExamResult FinishExam()
    {
        if (Assignment || TestMode)
        {
            // giữ bản cuối của project đang mở để đưa vào gói nộp bài. KHÔNG đổi _openPath: đường dẫn đó dùng để tìm đúng workbook đang mở khi chấm.
            try
            {
                var open = TryFindWorkbook(ProjectIndex);
                if (open != null) { var cp = NewPath(ProjectIndex); ((dynamic)open).SaveCopyAs(cp); _submitPath[ProjectIndex] = cp; }
            }
            catch (Exception ex) { GradeErrors.Add("Không lưu được bản cuối để nộp: " + ex.Message); }
        }
        for (int i = 0; i < Results.Length; i++)
        {
            if (Results[i] != null) continue;
            try
            {
                if (i == ProjectIndex)
                {
                    try { GradeCurrentProject(); }
                    catch (Exception ex) when (TryFindWorkbook(i) == null)
                    {
                        // workbook đã bị đóng: chấm file đã lưu trên đĩa (bản tự lưu mới nhất nếu có)
                        var path = _autoPath[i] is { } a && File.Exists(a) ? a : _openPath[i];
                        GradeErrors.Add($"{Exam.Projects[i].TitleL()}: workbook đã bị đóng nên chấm theo bản đã lưu trên đĩa ({ex.Message})");
                        Results[i] = Grader.GradeProject(path, Exam.Projects[i]);
                        _submitPath[i] ??= path;
                        RecordStats(i);
                    }
                }
                else { Results[i] = Grader.GradeProject(_openPath[i], Exam.Projects[i]); RecordStats(i); }
            }
            catch (Exception ex)
            {
                GradeErrors.Add($"{Exam.Projects[i].TitleL()}: không chấm được: {ex.Message}");
                Results[i] = Grader.Ungraded(Exam.Projects[i], "Could not grade: " + ex.Message);
            }
        }

        var result = new ExamResult();
        foreach (var r in Results) result.Projects.Add(r!);
        FinishedAt = DateTime.Now;
        LastResult = result;
        try { SaveHistory(result); } catch { /* lịch sử lỗi không làm hỏng kết quả */ }
        SessionState.Delete();
        Active = null;
        return result;
    }

    /// <summary>Đóng gói bài nộp: các file output của mọi project, điểm từng task, thông tin người làm, báo cáo HTML và mã băm kiểm tra.</summary>
    public SubmissionMeta ExportSubmission(string zipPath)
    {
        var r = LastResult ?? throw new InvalidOperationException("Chưa kết thúc bài nên chưa có điểm để nộp.");
        var meta = new SubmissionMeta
        {
            ExamId = Exam.Id, ExamTitle = Exam.TitleL(), Student = Student, StartedAt = StartedAt, FinishedAt = FinishedAt,
            ElapsedSeconds = Math.Round(_active), Score1000 = r.Score1000, Earned = r.Earned, Max = r.Max
        };
        var sources = new List<string>();
        for (int i = 0; i < Exam.Projects.Count; i++)
        {
            var p = Exam.Projects[i];
            var pr = r.Projects[i];
            meta.Files.Add(new SubmissionFile
            {
                Project = p.Id, Title = p.Title, File = $"p{i + 1}_{ExamLibrary.Sanitize(p.Id)}{Path.GetExtension(_submitPath[i] ?? _openPath[i])}",
                Earned = pr.Earned, Max = pr.Max, Graded = pr.Graded
            });
            sources.Add(_submitPath[i] ?? _openPath[i]);
            foreach (var t in pr.Tasks)
                meta.Tasks.Add(new SubmissionTask { Project = p.Id, Task = t.Task.Id, Earned = t.Earned, Max = t.Max, Correct = t.FullyCorrect, Seconds = Math.Round(SecondsFor(t.Task.Id)) });
        }
        var tmp = Path.Combine(Path.GetTempPath(), "report_" + Guid.NewGuid().ToString("N") + ".html");
        string html;
        try { ReportWriter.WriteHtml(tmp, ReportData.Build(this, r)); html = File.ReadAllText(tmp); }
        finally { try { File.Delete(tmp); } catch { } }
        SubmissionPackage.Write(zipPath, meta, sources, html);
        return meta;
    }

    public double SecondsFor(string taskId) => TaskSeconds.GetValueOrDefault(taskId);

    void SaveHistory(ExamResult r)
    {
        Directory.CreateDirectory(DataDir);
        var line = JsonSerializer.Serialize(new
        {
            time = DateTime.Now,
            exam = Exam.Id,
            title = Exam.TitleL(),
            mode = Assignment ? "assignment" : TestMode ? "test" : "practice",
            score = r.Score1000,
            earned = r.Earned,
            max = r.Max,
            file = _openPath.Length > 0 ? _openPath[0] : "",
            objectives = Reporting.ByObjective(r).Select(o => new { objective = o.Objective, earned = o.Earned, max = o.Max, tasks = o.Tasks, correct = o.Correct }),
            projects = r.Projects.Select(p => new
            {
                id = p.Project.Id,
                earned = p.Earned,
                max = p.Max,
                graded = p.Graded,
                tasks = p.Tasks.Select(t => new { id = t.Task.Id, earned = t.Earned, max = t.Max, objective = t.Task.Objective, seconds = Math.Round(SecondsFor(t.Task.Id)), hints = HintsUsed.GetValueOrDefault(t.Task.Id) })
            })
        });
        File.AppendAllText(Path.Combine(DataDir, "history.jsonl"), line + Environment.NewLine);
    }
}
