using System.Text.Json;
using ExamEngine;
using ExcelDna.Integration;

namespace ExcelPractice;

public sealed class SavedLiveState
{
    public string ServerUrl { get; set; } = "";
    public string RoomId { get; set; } = "";
    public string Pin { get; set; } = "";
    public string PlayerId { get; set; } = "";
    public string PlayerToken { get; set; } = "";
    public string Nickname { get; set; } = "";
    public LiveAvatar Avatar { get; set; } = new();
    public string WorkbookPath { get; set; } = "";
}

/// <summary>Manages an active Live Game session inside Excel: workbook download/activation, COM SaveCopyAs snapshot, server clock sync, and WebSocket reconnect.</summary>
public sealed class LiveSession : IDisposable
{
    public static LiveSession? Active { get; set; }

    public string ServerUrl { get; }
    public string RoomId { get; }
    public string Pin { get; }
    public string PlayerId { get; }
    public string PlayerToken { get; }
    public string Nickname { get; }
    public LiveAvatar Avatar { get; }
    public string WorkbookPath { get; private set; } = "";
    public LiveRoomState State { get; private set; }
    public LiveWsBridge Ws { get; }
    public string? LastSnapshotPath { get; private set; }

    static string LiveDir => Path.Combine(ExamLibrary.DataDir, "live");
    static string SavedFile => Path.Combine(ExamLibrary.DataDir, "live_session.json");

    public LiveSession(string serverUrl, LiveJoinResponse join)
    {
        ServerUrl = serverUrl.TrimEnd('/');
        RoomId = join.RoomId;
        Pin = join.Pin;
        PlayerId = join.PlayerId;
        PlayerToken = join.PlayerToken;
        Nickname = join.Player.Nickname;
        Avatar = join.Player.Avatar ?? new LiveAvatar();
        State = join.State;
        Ws = new LiveWsBridge(ServerUrl, RoomId, PlayerToken);
        Save();
    }

    public LiveSession(SavedLiveState saved, LiveRoomState state)
    {
        ServerUrl = saved.ServerUrl.TrimEnd('/');
        RoomId = saved.RoomId;
        Pin = saved.Pin;
        PlayerId = saved.PlayerId;
        PlayerToken = saved.PlayerToken;
        Nickname = saved.Nickname;
        Avatar = saved.Avatar ?? new LiveAvatar();
        WorkbookPath = saved.WorkbookPath;
        State = state;
        Ws = new LiveWsBridge(ServerUrl, RoomId, PlayerToken);
    }

    public static SavedLiveState? LoadSaved()
    {
        try
        {
            if (!File.Exists(SavedFile)) return null;
            return JsonSerializer.Deserialize<SavedLiveState>(File.ReadAllText(SavedFile), ExamJson.Read);
        }
        catch { return null; }
    }

    public static void ClearSaved()
    {
        try { if (File.Exists(SavedFile)) File.Delete(SavedFile); } catch { }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(ExamLibrary.DataDir);
            File.WriteAllText(SavedFile, JsonSerializer.Serialize(new SavedLiveState
            {
                ServerUrl = ServerUrl,
                RoomId = RoomId,
                Pin = Pin,
                PlayerId = PlayerId,
                PlayerToken = PlayerToken,
                Nickname = Nickname,
                Avatar = Avatar,
                WorkbookPath = WorkbookPath,
            }, ExamJson.Write));
        }
        catch { }
    }

    public void UpdateState(LiveRoomState next) => State = next;

    public DateTimeOffset ServerNowUtc() => DateTimeOffset.UtcNow.AddMilliseconds(Ws.ServerOffsetMs);

    public int RemainingSeconds()
    {
        if (State.Status != "question" || string.IsNullOrWhiteSpace(State.QuestionEndsAt)) return 0;
        if (!DateTimeOffset.TryParse(State.QuestionEndsAt, out var ends)) return 0;
        var left = (ends - ServerNowUtc()).TotalSeconds;
        return Math.Max(0, (int)Math.Ceiling(left));
    }

    /// <summary>Downloads the single contest workbook for this room (if needed), keeps an original backup, and opens/focuses target sheet.</summary>
    public async Task EnsureWorkbookOpenAsync(string? targetSheet = null)
    {
        if (!State.HasWorkbook) return;
        Directory.CreateDirectory(LiveDir);
        if (string.IsNullOrWhiteSpace(WorkbookPath) || !File.Exists(WorkbookPath))
        {
            WorkbookPath = Path.Combine(LiveDir, $"{ExamLibrary.Sanitize(RoomId)}_{ExamLibrary.Sanitize(Pin)}.xlsx");
            using var http = new LiveHttpClient(ServerUrl);
            await http.DownloadWorkbookAsync(RoomId, PlayerToken, WorkbookPath);
            try { File.Copy(WorkbookPath, WorkbookPath + ".orig.xlsx", overwrite: true); } catch { }
            Save();
        }
        await RunOnExcelAsync(() =>
        {
            dynamic app = ExcelDnaUtil.Application;
            bool prevUpdating = true;
            bool prevAlerts = true;
            try { prevUpdating = (bool)app.ScreenUpdating; } catch { }
            try { prevAlerts = (bool)app.DisplayAlerts; } catch { }
            try
            {
                try { app.ScreenUpdating = false; app.DisplayAlerts = false; } catch { }
                dynamic? prevWb = null;
                try { prevWb = app.ActiveWorkbook; } catch { }
                dynamic? wb = FindOpenWorkbook(app);
                if (wb == null) wb = app.Workbooks.Open(WorkbookPath);
                else if (prevWb == null || !object.ReferenceEquals(prevWb, wb)) wb.Activate();

                if (!string.IsNullOrWhiteSpace(targetSheet))
                {
                    string curSheetName = "";
                    try { curSheetName = (string)(wb.ActiveSheet?.Name ?? ""); } catch { }
                    if (!string.Equals(curSheetName, targetSheet, StringComparison.OrdinalIgnoreCase))
                    {
                        bool activated = false;
                        try { wb.Worksheets[targetSheet].Activate(); activated = true; } catch { }
                        if (!activated && File.Exists(WorkbookPath + ".orig.xlsx"))
                        {
                            dynamic? origWb = null;
                            try
                            {
                                origWb = app.Workbooks.Open(WorkbookPath + ".orig.xlsx", ReadOnly: true);
                                dynamic origSheet = origWb.Worksheets[targetSheet];
                                origSheet.Copy(After: wb.Worksheets[wb.Worksheets.Count]);
                                wb.Activate();
                                wb.Worksheets[targetSheet].Activate();
                            }
                            catch { }
                            finally
                            {
                                try { origWb?.Close(SaveChanges: false); } catch { }
                            }
                        }
                    }
                }
                PaneHost.EnsureAttachedToActiveWindow();
                try
                {
                    if (prevWb != null && !object.ReferenceEquals(prevWb, wb))
                    {
                        string prevPath = "";
                        int sheetCount = 0;
                        try { prevPath = prevWb.Path ?? ""; sheetCount = (int)prevWb.Worksheets.Count; } catch { }
                        if (string.IsNullOrEmpty(prevPath) && sheetCount <= 1)
                        {
                            try { prevWb.Saved = true; } catch { }
                            prevWb.Close(false);
                            wb?.Activate();
                        }
                    }
                }
                catch { }
            }
            finally
            {
                try { app.DisplayAlerts = prevAlerts; } catch { }
                try { app.ScreenUpdating = prevUpdating; } catch { }
            }
            return true;
        });
    }

    /// <summary>Takes a non-destructive SaveCopyAs snapshot of the open contest workbook for server grading.</summary>
    public async Task<string> CaptureSnapshotAsync()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"live_sub_{RoomId}_{Guid.NewGuid():N}.xlsx");
        await RunOnExcelAsync(() =>
        {
            dynamic app = ExcelDnaUtil.Application;
            dynamic? wb = FindOpenWorkbook(app);
            if (wb == null && !string.IsNullOrWhiteSpace(WorkbookPath) && File.Exists(WorkbookPath))
                wb = app.Workbooks.Open(WorkbookPath);
            wb ??= app.ActiveWorkbook;
            if (wb == null) throw new InvalidOperationException("Không tìm thấy workbook đang mở trong Excel.");
            wb.SaveCopyAs(tmp);
            return true;
        });
        LastSnapshotPath = tmp;
        return tmp;
    }

    dynamic? FindOpenWorkbook(dynamic app)
    {
        if (string.IsNullOrWhiteSpace(WorkbookPath)) return null;
        foreach (dynamic wb in app.Workbooks)
        {
            try
            {
                string full = wb.FullName;
                if (string.Equals(full, WorkbookPath, StringComparison.OrdinalIgnoreCase)) return wb;
            }
            catch { }
        }
        return null;
    }

    static Task<T> RunOnExcelAsync<T>(Func<T> action)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        ExcelAsyncUtil.QueueAsMacro(() =>
        {
            try { tcs.SetResult(action()); }
            catch (Exception ex) { tcs.SetException(ex); }
        });
        return tcs.Task;
    }

    public void Dispose() => Ws.Dispose();
}
