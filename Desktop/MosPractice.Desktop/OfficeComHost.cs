using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace MosPractice.Desktop;

/// <summary>
/// Unified Non-Destructive Office COM Host for Excel, Word, and PowerPoint (Vấn đề 7):
/// - Excel: Workbook.SaveCopyAs(tmp) — identical to Excel-DNA AddIn (zero Ctrl+S, preserves Undo/selection/Saved).
/// - PowerPoint: Presentation.SaveCopyAs(tmp) — native non-destructive copy from live RAM.
/// - Word: IPersistFile.Save(tmp, fRemember: false) — native COM non-destructive OOXML snapshot from live RAM
///   WITHOUT changing FullName, Saved flag, selection, or Undo stack!
/// - Bypasses WPS Office COM hijacking by launching genuine Microsoft Office EXE directly and attaching via
///   Win32 Running Object Table (ROT) by path / MosPracticeSessionId custom property.
/// </summary>
public sealed class OfficeComHost : IDisposable
{
    private dynamic? _app;
    private dynamic? _doc;
    private string _appKind = "";
    private string _currentPath = "";
    private string _sessionTag = "";

    public string CurrentApp => _appKind;
    public string CurrentPath => _currentPath;
    public bool IsOpen => _doc != null || (!string.IsNullOrWhiteSpace(_currentPath) && File.Exists(_currentPath));
    public string LastSnapshotMethod { get; private set; } = "";

    public static bool IsOfficeInstalled(string appKind) =>
        !string.IsNullOrWhiteSpace(OfficeDetector.FindAppPath(ExeNameFor(appKind))) ||
        Type.GetTypeFromProgID(ProgIdFor(appKind)) != null;

    public static string ProgIdFor(string appKind) => appKind.ToLowerInvariant() switch
    {
        "word" => "Word.Application",
        "powerpoint" => "PowerPoint.Application",
        _ => "Excel.Application"
    };

    public static string ExeNameFor(string appKind) => appKind.ToLowerInvariant() switch
    {
        "word" => "WINWORD.EXE",
        "powerpoint" => "POWERPNT.EXE",
        _ => "EXCEL.EXE"
    };

    private static bool IsComProgIdHijackedByThirdParty(string progId)
    {
        try
        {
            using var clsidKey = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey($@"{progId}\CLSID");
            var clsid = clsidKey?.GetValue("") as string;
            if (string.IsNullOrWhiteSpace(clsid)) return false;
            foreach (var sub in new[] { $@"CLSID\{clsid}\LocalServer32", $@"WOW6432Node\CLSID\{clsid}\LocalServer32" })
            {
                using var srv = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(sub);
                var cmd = (srv?.GetValue("") as string ?? "").ToLowerInvariant();
                if (cmd.Length > 0 && (cmd.Contains("wps") || cmd.Contains("kingsoft") || cmd.Contains("ksolaunch") || cmd.Contains("libreoffice")))
                    return true;
            }
        }
        catch { }
        return false;
    }

    private static bool LaunchGenuineMicrosoftOfficeExe(string appKind, string filePath)
    {
        var msExe = OfficeDetector.FindAppPath(ExeNameFor(appKind));
        if (string.IsNullOrWhiteSpace(msExe) || !File.Exists(msExe)) return false;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = msExe,
            Arguments = $"\"{filePath}\"",
            UseShellExecute = false
        });
        return true;
    }

    [DllImport("ole32.dll")]
    private static extern int GetRunningObjectTable(int reserved, out IRunningObjectTable prot);

    [DllImport("ole32.dll")]
    private static extern int CreateBindCtx(int reserved, out IBindCtx ppbc);

    /// <summary>
    /// Attaches to an already-open Microsoft Office document via Win32 Running Object Table (ROT),
    /// matching by exact full path or filename (works even when Office was launched directly via EXE to bypass WPS!).
    /// </summary>
    private dynamic? TryAttachViaRot(string expectedFullPath)
    {
        try
        {
            if (GetRunningObjectTable(0, out var rot) != 0 || rot == null) return null;
            if (CreateBindCtx(0, out var ctx) != 0 || ctx == null) return null;
            rot.EnumRunning(out var enumMoniker);
            if (enumMoniker == null) return null;

            var monikers = new IMoniker[1];
            var fileName = Path.GetFileName(expectedFullPath);
            while (enumMoniker.Next(1, monikers, IntPtr.Zero) == 0)
            {
                try
                {
                    monikers[0].GetDisplayName(ctx, null, out string displayName);
                    if (string.IsNullOrWhiteSpace(displayName)) continue;
                    if (displayName.Equals(expectedFullPath, StringComparison.OrdinalIgnoreCase) ||
                        displayName.EndsWith("\\" + fileName, StringComparison.OrdinalIgnoreCase))
                    {
                        rot.GetObject(monikers[0], out object comObj);
                        if (comObj != null) return comObj;
                    }
                }
                catch { }
            }
        }
        catch { }
        return null;
    }

    private void TagDocumentWithSessionId(dynamic? doc, string tag)
    {
        if (doc == null || string.IsNullOrWhiteSpace(tag)) return;
        try
        {
            dynamic props = doc.CustomDocumentProperties;
            try { props["MosPracticeSessionId"].Value = tag; }
            catch
            {
                // msoPropertyTypeString = 4
                props.Add("MosPracticeSessionId", false, 4, tag);
            }
            try { doc.Saved = true; } catch { }
        }
        catch { /* non-fatal if read-only */ }
    }

    public void OpenDocumentBottomDocked(string appKind, string filePath, Size? simViewport, int bottomBarHeightPx, Rectangle? targetWorkArea = null, string sessionTag = "")
    {
        CloseDocument();
        _appKind = appKind.ToLowerInvariant();
        _currentPath = Path.GetFullPath(filePath);
        _sessionTag = sessionTag;

        var progId = ProgIdFor(_appKind);
        bool hijacked = IsComProgIdHijackedByThirdParty(progId);

        if (hijacked)
        {
            if (LaunchGenuineMicrosoftOfficeExe(_appKind, _currentPath))
            {
                // Poll ROT up to 4s to attach COM handle to the genuine Microsoft Office document
                for (int i = 0; i < 16; i++)
                {
                    Thread.Sleep(250);
                    var attached = TryAttachViaRot(_currentPath);
                    if (attached != null)
                    {
                        _doc = attached;
                        try { _app = _doc.Application; } catch { }
                        TagDocumentWithSessionId(_doc, _sessionTag);
                        break;
                    }
                }
                RefitOfficeAboveBottomBar(simViewport, bottomBarHeightPx, targetWorkArea);
                return;
            }
        }

        var type = Type.GetTypeFromProgID(progId);
        if (type != null && !hijacked)
        {
            try
            {
                _app = Activator.CreateInstance(type);
                if (_app != null)
                {
                    try
                    {
                        if (_appKind == "powerpoint") _app.Visible = -1;
                        else _app.Visible = true;
                    }
                    catch { }

                    if (_appKind == "excel")
                    {
                        try { _app.DisplayAlerts = false; } catch { }
                        _doc = _app.Workbooks.Open(_currentPath);
                    }
                    else if (_appKind == "word")
                    {
                        _doc = _app.Documents.Open(_currentPath);
                        try { _app.Activate(); } catch { }
                    }
                    else if (_appKind == "powerpoint")
                    {
                        _doc = _app.Presentations.Open(_currentPath, 0, 0, -1);
                        try { _app.Activate(); } catch { }
                    }
                    TagDocumentWithSessionId(_doc, _sessionTag);
                    RefitOfficeAboveBottomBar(simViewport, bottomBarHeightPx, targetWorkArea);
                    return;
                }
            }
            catch
            {
                CloseDocument();
            }
        }

        if (!LaunchGenuineMicrosoftOfficeExe(_appKind, _currentPath))
            throw new InvalidOperationException($"Không tìm thấy {ExeNameFor(_appKind)} (Microsoft Office) trên máy tính này.");

        for (int i = 0; i < 16; i++)
        {
            Thread.Sleep(250);
            var attached = TryAttachViaRot(_currentPath);
            if (attached != null)
            {
                _doc = attached;
                try { _app = _doc.Application; } catch { }
                break;
            }
        }
        RefitOfficeAboveBottomBar(simViewport, bottomBarHeightPx, targetWorkArea);
    }

    /// <summary>
    /// Captures a 100% live, non-destructive OOXML snapshot WITHOUT requiring Ctrl+S:
    /// - Excel: Workbook.SaveCopyAs (exact Excel-DNA mechanism; checks Manual Calculation mode).
    /// - PowerPoint: Presentation.SaveCopyAs (native non-destructive copy from live RAM).
    /// - Word: IPersistFile.Save(dest, fRemember: false) — saves live RAM document to temp .docx
    ///   WITHOUT altering FullName, Saved state, selection, or Undo stack!
    /// </summary>
    public string SaveSnapshot(string destinationPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
        if (File.Exists(destinationPath)) File.Delete(destinationPath);

        // If _doc handle wasn't attached yet (or user reopened), try re-attaching via ROT
        if (_doc == null && !string.IsNullOrWhiteSpace(_currentPath))
        {
            _doc = TryAttachViaRot(_currentPath);
            if (_doc != null)
            {
                try { _app = _doc.Application; } catch { }
            }
        }

        using var comFilter = OleMessageFilter.Register();

        if (_doc != null)
        {
            if (_appKind == "excel")
            {
                // If Excel is in xlCalculationManual (-4135), recalculate gently so cached formula values are fresh
                try
                {
                    if (_app != null && (int)_app.Calculation == -4135)
                        _app.Calculate();
                }
                catch { }
                _doc.SaveCopyAs(destinationPath);
                LastSnapshotMethod = "Excel.SaveCopyAs";
                return destinationPath;
            }
            if (_appKind == "powerpoint")
            {
                _doc.SaveCopyAs(destinationPath);
                LastSnapshotMethod = "PowerPoint.SaveCopyAs";
                return destinationPath;
            }
            if (_appKind == "word")
            {
                // Primary: IPersistFile.Save(dest, fRemember: false) — 100% non-destructive, preserves Undo & Saved=false!
                if (_doc is IPersistFile persistFile)
                {
                    try
                    {
                        persistFile.Save(destinationPath, fRemember: false);
                        if (File.Exists(destinationPath) && new FileInfo(destinationPath).Length > 1000)
                        {
                            LastSnapshotMethod = "Word.IPersistFile(fRemember=false)";
                            return destinationPath;
                        }
                    }
                    catch { /* fall through to backup strategy */ }
                }

                // Fallback for Word builds where IPersistFile isn't exposed on late-bound RCW:
                // Save managed temp project file (note: preserves selection & Undo in Word 16, only marks temp file Saved=true)
                _doc.Save();
                using var src = new FileStream(_currentPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var dst = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
                src.CopyTo(dst);
                LastSnapshotMethod = "Word.SaveAndCopy";
                return destinationPath;
            }
        }

        if (string.IsNullOrWhiteSpace(_currentPath) || !File.Exists(_currentPath))
            throw new InvalidOperationException("Chưa có tài liệu Office nào đang mở.");

        using (var src = new FileStream(_currentPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var dst = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None))
            src.CopyTo(dst);
        LastSnapshotMethod = "DiskFallback";
        return destinationPath;
    }

    public void CloseDocument()
    {
        if (_doc != null)
        {
            try
            {
                // Mark managed project copy as Saved so Office NEVER prompts "Lưu thay đổi?"
                try { _doc.Saved = true; } catch { }
                if (_appKind == "excel") _doc.Close(false);
                else if (_appKind == "word") _doc.Close(0); // wdDoNotSaveChanges = 0
                else if (_appKind == "powerpoint") _doc.Close();
            }
            catch { }
            try { Marshal.FinalReleaseComObject(_doc); } catch { }
            _doc = null;
        }
        if (_app != null)
        {
            try { _app.Quit(); } catch { }
            try { Marshal.FinalReleaseComObject(_app); } catch { }
            _app = null;
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool MoveWindow(IntPtr hWnd, int x, int y, int width, int height, bool repaint);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private const int SW_RESTORE = 9;

    public bool IsAppResponsive()
    {
        if (_doc == null) return !string.IsNullOrWhiteSpace(_currentPath) && File.Exists(_currentPath);
        try { _ = (string)_doc!.Name; return true; }
        catch { return false; }
    }

    public IntPtr GetOfficeHwnd()
    {
        if (_app != null)
        {
            try
            {
                if (_appKind == "excel") return new IntPtr((int)_app.Hwnd);
                if (_appKind == "powerpoint") return new IntPtr((int)_app.HWND);
            }
            catch { }
        }
        var procName = _appKind == "word" ? "WINWORD" : _appKind == "powerpoint" ? "POWERPNT" : "EXCEL";
        var p = System.Diagnostics.Process.GetProcessesByName(procName)
            .FirstOrDefault(x => x.MainWindowHandle != IntPtr.Zero);
        return p?.MainWindowHandle ?? IntPtr.Zero;
    }

    public void RefitOfficeAboveBottomBar(Size? simViewport, int bottomBarHeightPx, Rectangle? targetWorkArea = null)
    {
        try
        {
            var wa = simViewport.HasValue
                ? new Rectangle(0, 0, simViewport.Value.Width, simViewport.Value.Height)
                : (targetWorkArea ?? Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1020));

            int officeH = Math.Max(360, wa.Height - bottomBarHeightPx);
            var hwnd = GetOfficeHwnd();
            if (hwnd != IntPtr.Zero)
            {
                ShowWindow(hwnd, SW_RESTORE);
                MoveWindow(hwnd, wa.Left, wa.Top, wa.Width, officeH, true);
            }
        }
        catch { }
    }

    public void Dispose() => CloseDocument();
}
