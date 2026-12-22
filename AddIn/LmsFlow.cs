using System.Diagnostics;
using System.Windows.Forms;
using ExamEngine;
using ExcelDna.Integration;

namespace MosPractice;

/// <summary>Luồng "học viên nhận bài từ LMS": mở gói giao bài (xác thực chữ ký) -> hỏi thông tin -> làm bài -> nộp tự động lên LMS.</summary>
static class LmsFlow
{
    public static string InboxDir => Path.Combine(ExamLibrary.DataDir, "Inbox");
    public static string SubmissionsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MosPractice", "Submissions");
    public static string PendingExamsDir => Path.Combine(ExamLibrary.DataDir, "PendingExamSubmissions");

    /// <summary>
    /// Token dùng khi nói chuyện với LMS: token trong gói bài (giáo viên cấp) > token đã lưu > phiên đăng nhập theo MSSV.
    /// Nhờ vậy học viên không phải dán token.
    /// </summary>
    static string? Tok(string server, string? pkgToken, string? savedToken, string studentId)
    {
        if (!string.IsNullOrWhiteSpace(pkgToken)) return pkgToken;
        if (!string.IsNullOrWhiteSpace(savedToken)) return savedToken;
        return LmsClient.StudentSession(server, studentId);
    }

    /// <summary>Chế độ Thi (Exam): nếu có cấu hình LMS URL thì đăng ký phiên thi theo đồng hồ server. Trả về false nếu server từ chối (vd đã nộp 1 lần).</summary>
    public static bool TryStartExamOnServer(Session s, IWin32Window? owner)
    {
        var (url, token, _) = ExamLibrary.GetLms();
        var server = string.IsNullOrWhiteSpace(s.Lms?.ServerUrl) ? url : s.Lms!.ServerUrl;
        if (string.IsNullOrWhiteSpace(server)) return true; // offline fallback
        try
        {
            using var client = new LmsExamClient(server, Tok(server, s.Lms?.Token, token, s.Student.Id));
            var resp = client.StartExam(new ExamStartRequest
            {
                ExamId = s.Exam.Id,
                ExamTitle = s.Exam.TitleL(),
                StudentId = s.Student.Id,
                StudentName = s.Student.Name,
                ClassName = s.Student.ClassName,
                DurationMinutes = s.Exam.DurationMinutes,
                AssignmentId = s.Lms?.AssignmentId
            });
            s.ServerSessionId = resp.SessionId;
            if (resp.DurationSeconds > 0) s.SyncServerEndTime(resp.DurationSeconds);
            return true;
        }
        catch (HttpRequestException ex) when (ex.Message.Contains("403") || ex.Message.Contains("409"))
        {
            MessageBox.Show(owner, ex.Message, "MosPractice", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        catch
        {
            // Mất mạng hoặc server chưa bật: vẫn cho thi offline bình thường
            return true;
        }
    }

    /// <summary>Chế độ Thi (Exam): đóng gói output + điểm từng câu + cảnh báo focus và đẩy về LMS/admin nếu có cấu hình server.</summary>
    public static void SubmitExamResult(Session s, IWin32Window? owner)
    {
        var (url, token, _) = ExamLibrary.GetLms();
        var server = string.IsNullOrWhiteSpace(s.Lms?.ServerUrl) ? url : s.Lms!.ServerUrl;
        if (string.IsNullOrWhiteSpace(server) && string.IsNullOrWhiteSpace(s.ServerSessionId)) return;

        Directory.CreateDirectory(PendingExamsDir);
        var zipPath = Path.Combine(PendingExamsDir, $"exam_{ExamLibrary.Sanitize(s.Student.Id)}_{ExamLibrary.Sanitize(s.Exam.Id)}_{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        SubmissionMeta meta;
        try { meta = s.ExportSubmission(zipPath); }
        catch (Exception ex)
        {
            MessageBox.Show(owner, L.P("Không đóng gói được bài thi: ", "Could not package the exam: ") + ex.Message, "MosPractice", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (string.IsNullOrWhiteSpace(server)) return;
        try
        {
            using var client = new LmsExamClient(server, Tok(server, s.Lms?.Token, token, s.Student.Id));
            var res = client.SubmitExam(s.ServerSessionId, meta, s.FocusWarnings, zipPath, s.Lms?.AssignmentId);
            if (res.Ok)
            {
                try { File.Delete(zipPath); } catch { }
                MessageBox.Show(owner,
                    L.P($"Đã gửi kết quả thi về giáo viên/LMS.\nĐiểm ghi nhận: {res.Score} / 1000\n{res.Message}",
                        $"Exam result submitted to teacher/LMS.\nRecorded score: {res.Score} / 1000\n{res.Message}"),
                    "MosPractice", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                MessageBox.Show(owner,
                    L.P($"LMS chưa nhận bài thi: {res.Message}\n\nBản lưu dự phòng tại:\n{zipPath}",
                        $"LMS rejected exam submission: {res.Message}\n\nBackup saved at:\n{zipPath}"),
                    "MosPractice", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner,
                L.P($"Không kết nối được LMS để gửi kết quả thi ({ex.Message}).\nBản lưu dự phòng vẫn giữ tại:\n{zipPath}",
                    $"Could not reach LMS to submit exam ({ex.Message}).\nBackup kept at:\n{zipPath}"),
                "MosPractice", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>Mở gói .expractice: kiểm tra mã băm + chữ ký, đưa đề vào thư viện rồi bắt đầu làm bài tập.</summary>
    public static void ImportAndStart(string packagePath, IWin32Window? owner)
    {
        OpenedPackage pk;
        List<string> issues;
        try { pk = AssignmentPackage.Open(packagePath, Session.ExamsDir(), ExamLibrary.GetTrustedKeys(), out issues); }
        catch (Exception ex) { MessageBox.Show(owner, L.P("Gói bài tập không hợp lệ:\n", "Invalid assignment package:\n") + ex.Message, "MosPractice", MessageBoxButtons.OK, MessageBoxIcon.Error); return; }

        if (pk.Signed && !pk.Trusted)
        {
            if (MessageBox.Show(owner, L.P("Bài này có chữ ký nhưng KHÔNG khớp khoá tin cậy của bạn (có thể bị sửa hoặc do người lạ phát). Vẫn tiếp tục?", "This assignment is signed but the signature does not match any trusted key (it may be altered or from a stranger). Continue anyway?"),
                    "MosPractice", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        }
        else if (!pk.Signed && ExamLibrary.GetRequireSigned())
        {
            MessageBox.Show(owner, L.P("Cài đặt yêu cầu bài tập phải có chữ ký, nhưng gói này không được ký.", "Settings require signed assignments but this package is unsigned."), "MosPractice", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        StartAssignment(pk.ExamPath, pk.Manifest.Lms, owner);
    }

    /// <summary>Bắt đầu làm một bài ở chế độ Bài tập (hỏi họ tên/MSSV trước).</summary>
    public static void StartAssignment(string examPath, LmsInfo? lms, IWin32Window? owner)
    {
        if (SessionState.Exists && MessageBox.Show(owner, L.P("Đang có một bài làm dở. Bắt đầu bài mới sẽ thay thế nó. Tiếp tục?", "There is an unfinished exam. Starting a new one replaces it. Continue?"),
                "MosPractice", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        using var sf = new StudentForm(ExamLibrary.GetStudent());
        if (sf.ShowDialog(owner) != DialogResult.OK) return;
        ExamLibrary.SetStudent(sf.Result);
        try
        {
            var s = new Session(examPath, false, true, sf.Result) { Lms = lms };
            s.SaveState(true);
            Session.Active = s;
            PaneHost.Show();
        }
        catch (Exception ex) { MessageBox.Show(owner, ex.Message, "MosPractice", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    /// <summary>Đóng gói bài nộp và nộp lên LMS (nếu bài có địa chỉ nộp). Luôn giữ một bản .zip trong Documents\ExcelPractice\Submissions.</summary>
    public static void Submit(Session s, IWin32Window? owner)
    {
        Directory.CreateDirectory(SubmissionsDir);
        var local = Path.Combine(SubmissionsDir, $"submission_{ExamLibrary.Sanitize(s.Student.Id)}_{ExamLibrary.Sanitize(s.Exam.Id)}_{DateTime.Now:yyyyMMdd-HHmm}.zip");
        SubmissionMeta meta;
        try { meta = s.ExportSubmission(local); }
        catch (Exception ex) { MessageBox.Show(owner, L.P("Không tạo được gói nộp bài: ", "Could not create the submission: ") + ex.Message, "MosPractice", MessageBoxButtons.OK, MessageBoxIcon.Error); return; }

        var lms = s.Lms;
        if (lms == null || string.IsNullOrWhiteSpace(lms.SubmitUrl))
        {
            MessageBox.Show(owner, L.P($"Đã lưu bài nộp:\n{local}\n\nĐiểm: {meta.Score1000} / 1000. Hãy nộp file .zip này cho giáo viên (hoặc tải lên LMS).", $"Submission saved:\n{local}\n\nScore: {meta.Score1000} / 1000. Hand this .zip in to your teacher (or upload it to the LMS)."), "MosPractice");
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{local}\"") { UseShellExecute = true }); } catch { }
            return;
        }
        var (url, token, _) = ExamLibrary.GetLms();
        var server = string.IsNullOrWhiteSpace(lms.ServerUrl) ? url : lms.ServerUrl;
        var bearer = Tok(server, lms.Token, token, meta.Student.Id);
        try
        {
            Cursor.Current = Cursors.WaitCursor;
            using var client = new LmsClient(server, bearer);
            var r = client.Submit(lms.SubmitUrl, local, meta, lms.AssignmentId);
            Cursor.Current = Cursors.Default;
            MessageBox.Show(owner, r.Ok
                ? L.P($"Đã nộp lên LMS.\nĐiểm: {r.Score ?? meta.Score1000} / 1000 (lần nộp {r.Attempt}).\n{r.Message}\n\nBản lưu: {local}", $"Submitted to the LMS.\nScore: {r.Score ?? meta.Score1000} / 1000 (attempt {r.Attempt}).\n{r.Message}\n\nLocal copy: {local}")
                : L.P($"LMS không nhận bài:\n{r.Message}\n\nBài đã lưu ở:\n{local}\nBạn có thể bấm \"Nộp bài\" để thử lại hoặc nộp file .zip thủ công.", $"The LMS rejected the submission:\n{r.Message}\n\nSaved at:\n{local}\nYou can select Submit to retry or upload the .zip yourself."),
                "MosPractice", MessageBoxButtons.OK, r.Ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
        catch (Exception ex)
        {
            Cursor.Current = Cursors.Default;
            MessageBox.Show(owner, L.P($"Không kết nối được LMS: {ex.Message}\n\nBài đã lưu ở:\n{local}\nBạn có thể bấm \"Nộp bài\" để thử lại khi có mạng.", $"Could not reach the LMS: {ex.Message}\n\nSaved at:\n{local}\nSelect Submit to retry when you are online."),
                "MosPractice", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}

/// <summary>Theo dõi thư mục Inbox: gói .mospractice / .expractice mới (tải từ LMS, bấm đúp, hoặc link mospractice:// / excelpractice://) tự mở trong Excel.</summary>
static class PackageInbox
{
    static FileSystemWatcher? _watcher;
    static readonly HashSet<string> Busy = new(StringComparer.OrdinalIgnoreCase);

    public static void Start()
    {
        try
        {
            Directory.CreateDirectory(LmsFlow.InboxDir);
            foreach (var f in Directory.GetFiles(LmsFlow.InboxDir, "*.*").Where(AssignmentPackage.IsPackageFile)) Queue(f);
            _watcher = new FileSystemWatcher(LmsFlow.InboxDir, "*.*") { EnableRaisingEvents = true };
            _watcher.Created += (s, e) => { if (AssignmentPackage.IsPackageFile(e.FullPath)) Queue(e.FullPath); };
            _watcher.Renamed += (s, e) => { if (AssignmentPackage.IsPackageFile(e.FullPath)) Queue(e.FullPath); };
        }
        catch { /* inbox là tiện ích, lỗi không được làm hỏng add-in */ }
    }

    static void Queue(string path)
    {
        lock (Busy) { if (!Busy.Add(path)) return; }
        Task.Delay(1500).ContinueWith(_ => ExcelAsyncUtil.QueueAsMacro(() =>
        {
            try
            {
                if (!File.Exists(path)) return;
                var done = Path.Combine(LmsFlow.InboxDir, "done"); Directory.CreateDirectory(done);
                var moved = Path.Combine(done, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "_" + Path.GetFileName(path));
                File.Move(path, moved, true);
                LmsFlow.ImportAndStart(moved, null);
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "MosPractice"); }
            finally { lock (Busy) Busy.Remove(path); }
        }));
    }
}
