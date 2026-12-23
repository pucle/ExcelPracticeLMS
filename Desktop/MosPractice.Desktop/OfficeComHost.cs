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
        if (_doc == null) throw new InvalidOperationException("Chưa có tài liệu Office nào đang mở.");
        Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
        if (File.Exists(destinationPath)) File.Delete(destinationPath);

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

    public void OpenDocumentBottomDocked(string appKind, string filePath, Size? simViewport, int bottomBarHeightPx)
    {
        CloseDocument();
        _appKind = appKind.ToLowerInvariant();
        _currentPath = Path.GetFullPath(filePath);

        var progId = ProgIdFor(_appKind);
        var type = Type.GetTypeFromProgID(progId)
            ?? throw new InvalidOperationException($"Không tìm thấy {progId} trên máy tính này.");

        _app = Activator.CreateInstance(type)
            ?? throw new InvalidOperationException($"Không thể khởi chạy {progId}.");

        try { _app.Visible = true; } catch { }

        if (_appKind == "excel")
        {
            try { _app.DisplayAlerts = false; } catch { }
            _doc = _app.Workbooks.Open(_currentPath);
        }
        else if (_appKind == "word")
        {
            _doc = _app.Documents.Open(_currentPath);
        }
        else if (_appKind == "powerpoint")
        {
            _doc = _app.Presentations.Open(_currentPath, 0, 0, -1);
        }

        TryPositionOfficeAboveBottomBar(simViewport, bottomBarHeightPx);
    }

    private void TryPositionOfficeAboveBottomBar(Size? simViewport, int bottomBarHeightPx)
    {
        try
        {
            if (!simViewport.HasValue)
            {
                // When AppBar is registered (ABE_BOTTOM), maximizing Office automatically fills
                // the remaining WorkingArea right above the bottom bar!
                if (_appKind == "excel") _app!.WindowState = -4137; // xlMaximized
                else if (_appKind == "word") _app!.WindowState = 1; // wdWindowStateMaximize
                else if (_appKind == "powerpoint") _app!.WindowState = 3; // ppWindowMaximized
                return;
            }

            // Simulated viewport (e.g. 1366x768) for Phase 2 spike verification
            double ptScale = 72.0 / 96.0;
            double widthPt = simViewport.Value.Width * ptScale;
            double heightPt = Math.Max(360, simViewport.Value.Height - bottomBarHeightPx) * ptScale;
            if (_appKind == "excel")
            {
                _app!.WindowState = -4143;
                _app.Left = 0; _app.Top = 0; _app.Width = widthPt; _app.Height = heightPt;
            }
            else if (_appKind == "word")
            {
                _app!.WindowState = 0;
                _app.Left = 0; _app.Top = 0; _app.Width = (int)widthPt; _app.Height = (int)heightPt;
            }
            else if (_appKind == "powerpoint")
            {
                _app!.WindowState = 1;
                _app.Left = 0; _app.Top = 0; _app.Width = (float)widthPt; _app.Height = (float)heightPt;
            }
        }
        catch { }
    }

    public void Dispose() => CloseDocument();
}
