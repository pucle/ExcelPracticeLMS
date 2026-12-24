using System.Runtime.InteropServices;

namespace MosPractice.Desktop;

/// <summary>
/// Late-bound Office COM host for Excel, Word, and PowerPoint (no Office PIA DLLs required).
/// Opens the active project's starter file inside the real desktop Office app and creates
/// safe grading snapshots via SaveCopyAs / Save+Copy.
/// </summary>
public sealed class OfficeComHost : IDisposable
{
    private dynamic? _app;
    private dynamic? _doc;
    private string _appKind = "";
    private string _currentPath = "";

    public string CurrentApp => _appKind;
    public string CurrentPath => _currentPath;
    public bool IsOpen => _doc != null && File.Exists(_currentPath);

    public static bool IsOfficeInstalled(string appKind)
    {
        var progId = ProgIdFor(appKind);
        return Type.GetTypeFromProgID(progId) != null;
    }

    public static string ProgIdFor(string appKind) => appKind.ToLowerInvariant() switch
    {
        "word" => "Word.Application",
        "powerpoint" => "PowerPoint.Application",
        _ => "Excel.Application"
    };

    public void OpenDocument(string appKind, string filePath, int sidePaneWidthPx)
    {
        CloseDocument();
        _appKind = appKind.ToLowerInvariant();
        _currentPath = Path.GetFullPath(filePath);

        var progId = ProgIdFor(_appKind);
        var type = Type.GetTypeFromProgID(progId)
            ?? throw new InvalidOperationException($"Không tìm thấy {progId} trên máy tính này. Vui lòng cài đặt Microsoft Office.");

        try
        {
            _app = Activator.CreateInstance(type)
                ?? throw new InvalidOperationException($"Không thể khởi chạy {progId}.");

            try { _app.Visible = true; } catch { }

            if (_appKind == "excel")
            {
                try { _app.DisplayAlerts = false; } catch { }
                _doc = _app.Workbooks.Open(_currentPath);
                TryPositionOfficeWindow(sidePaneWidthPx);
            }
            else if (_appKind == "word")
            {
                _doc = _app.Documents.Open(_currentPath);
                TryPositionOfficeWindow(sidePaneWidthPx);
            }
            else if (_appKind == "powerpoint")
            {
                // msoTrue = -1
                _doc = _app.Presentations.Open(_currentPath, 0, 0, -1);
                TryPositionOfficeWindow(sidePaneWidthPx);
            }
        }
        catch (COMException)
        {
            // Graceful fallback: open the file directly with the OS-registered Office app
            CloseDocument();
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = _currentPath,
                UseShellExecute = true
            });
            throw;
        }
    }

    /// <summary>
    /// Creates an unlocked snapshot copy of the currently open Office file for ExamEngine.Core OOXML grading.
    /// </summary>
    public string SaveSnapshot(string destinationPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
        if (File.Exists(destinationPath)) File.Delete(destinationPath);

        if (_doc == null)
        {
            if (string.IsNullOrWhiteSpace(_currentPath) || !File.Exists(_currentPath))
                throw new InvalidOperationException("Chưa có tài liệu Office nào đang mở.");
            using var src = new FileStream(_currentPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var dst = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
            src.CopyTo(dst);
            return destinationPath;
        }

        if (_appKind == "excel")
        {
            _doc.SaveCopyAs(destinationPath);
        }
        else if (_appKind == "powerpoint")
        {
            _doc.SaveCopyAs(destinationPath);
        }
        else
        {
            // Word COM does not expose SaveCopyAs; save then copy with ReadWrite share
            _doc.Save();
            using var src = new FileStream(_currentPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var dst = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
            src.CopyTo(dst);
        }
        return destinationPath;
    }

    public void CloseDocument()
    {
        if (_doc != null)
        {
            try
            {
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

    private void TryPositionOfficeWindow(int sidePaneWidthPx)
    {
        try
        {
            var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1440, 900);
            // Office COM coordinates are in points (72 pt = 96 px at 100% DPI -> 0.75)
            double ptScale = 72.0 / 96.0;
            double widthPt = Math.Max(640, wa.Width - sidePaneWidthPx) * ptScale;
            double heightPt = wa.Height * ptScale;

            if (_appKind == "excel")
            {
                _app!.WindowState = -4143; // xlNormal
                _app.Left = 0;
                _app.Top = 0;
                _app.Width = widthPt;
                _app.Height = heightPt;
            }
            else if (_appKind == "word")
            {
                _app!.WindowState = 0; // wdWindowStateNormal
                _app.Left = 0;
                _app.Top = 0;
                _app.Width = (int)widthPt;
                _app.Height = (int)heightPt;
            }
            else if (_appKind == "powerpoint")
            {
                _app!.WindowState = 1; // ppWindowNormal
                _app.Left = 0;
                _app.Top = 0;
                _app.Width = (float)widthPt;
                _app.Height = (float)heightPt;
            }
        }
        catch { /* non-fatal if Office refuses window resize */ }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool MoveWindow(IntPtr hWnd, int x, int y, int width, int height, bool repaint);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private const int SW_RESTORE = 9;

    public bool IsAppResponsive()
    {
        if (_app == null || _doc == null) return false;
        try { _ = (string)_doc!.Name; return true; }
        catch { return false; }
    }

    public IntPtr GetOfficeHwnd()
    {
        if (_app == null) return IntPtr.Zero;
        try
        {
            if (_appKind == "excel") return new IntPtr((int)_app.Hwnd);
            if (_appKind == "powerpoint") return new IntPtr((int)_app.HWND);
        }
        catch { }

        var procName = _appKind == "word" ? "WINWORD" : _appKind == "powerpoint" ? "POWERPNT" : "EXCEL";
        var p = System.Diagnostics.Process.GetProcessesByName(procName)
            .FirstOrDefault(x => x.MainWindowHandle != IntPtr.Zero);
        return p?.MainWindowHandle ?? IntPtr.Zero;
    }

    public static string ExeNameFor(string appKind) => appKind.ToLowerInvariant() switch
    {
        "word" => "WINWORD.EXE",
        "powerpoint" => "POWERPNT.EXE",
        _ => "EXCEL.EXE"
    };

    /// <summary>
    /// Detects if WPS Office / Kingsoft has hijacked the Word.Application / Excel.Application / PowerPoint.Application COM ProgID.
    /// </summary>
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

    public void OpenDocumentBottomDocked(string appKind, string filePath, Size? simViewport, int bottomBarHeightPx, Rectangle? targetWorkArea = null)
    {
        CloseDocument();
        _appKind = appKind.ToLowerInvariant();
        _currentPath = Path.GetFullPath(filePath);

        var progId = ProgIdFor(_appKind);
        bool hijacked = IsComProgIdHijackedByThirdParty(progId);

        if (hijacked)
        {
            // WPS/Kingsoft hijacked COM ProgID -> launch genuine Microsoft Office EXE directly (NEVER trigger WPS!)
            if (LaunchGenuineMicrosoftOfficeExe(_appKind, _currentPath))
            {
                Thread.Sleep(1500);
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
                        if (_appKind == "powerpoint")
                            _app.Visible = -1; // MsoTriState.msoTrue (required by PowerPoint COM)
                        else
                            _app.Visible = true;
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
                    RefitOfficeAboveBottomBar(simViewport, bottomBarHeightPx, targetWorkArea);
                    return;
                }
            }
            catch
            {
                CloseDocument();
            }
        }

        // Fallback: ALWAYS launch genuine Microsoft Office EXE (WINWORD.EXE / EXCEL.EXE / POWERPNT.EXE), NEVER UseShellExecute on .docx (which triggers WPS!)
        if (!LaunchGenuineMicrosoftOfficeExe(_appKind, _currentPath))
            throw new InvalidOperationException($"Không tìm thấy {ExeNameFor(_appKind)} (Microsoft Office) trên máy tính này.");

        Thread.Sleep(1500);
        RefitOfficeAboveBottomBar(simViewport, bottomBarHeightPx, targetWorkArea);
    }

    /// <summary>
    /// Explicitly fits the Office window cleanly into the upper region above the bottom exam bar
    /// so Ribbon, Formula Bar, and Sheet Tabs are 100% visible (even if Shell rejects AppBar).
    /// </summary>
    public void RefitOfficeAboveBottomBar(Size? simViewport, int bottomBarHeightPx, Rectangle? targetWorkArea = null)
    {
        try
        {
            var wa = simViewport.HasValue
                ? new Rectangle(0, 0, simViewport.Value.Width, simViewport.Value.Height)
                : (targetWorkArea ?? Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1020));

            int officeH = Math.Max(360, wa.Height - bottomBarHeightPx);

            // Prefer Win32 MoveWindow on physical pixels (immune to DPI point conversion drift!)
            var hwnd = GetOfficeHwnd();
            if (hwnd != IntPtr.Zero)
            {
                ShowWindow(hwnd, SW_RESTORE);
                if (MoveWindow(hwnd, wa.Left, wa.Top, wa.Width, officeH, true))
                    return;
            }

            // Fallback via COM points
            double ptScale = 72.0 / 96.0;
            double widthPt = wa.Width * ptScale;
            double heightPt = officeH * ptScale;
            if (_appKind == "excel")
            {
                _app!.WindowState = -4143;
                _app.Left = wa.Left * ptScale; _app.Top = wa.Top * ptScale; _app.Width = widthPt; _app.Height = heightPt;
            }
            else if (_appKind == "word")
            {
                _app!.WindowState = 0;
                _app.Left = (int)(wa.Left * ptScale); _app.Top = (int)(wa.Top * ptScale); _app.Width = (int)widthPt; _app.Height = (int)heightPt;
            }
            else if (_appKind == "powerpoint")
            {
                _app!.WindowState = 1;
                _app.Left = (float)(wa.Left * ptScale); _app.Top = (float)(wa.Top * ptScale); _app.Width = (float)widthPt; _app.Height = (float)heightPt;
            }
        }
        catch { }
    }

    public void Dispose() => CloseDocument();
}
