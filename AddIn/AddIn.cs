using System.Runtime.InteropServices;
using System.Windows.Forms;
using ExcelDna.Integration;
using ExcelDna.Integration.CustomUI;

namespace MosPractice;

[ComVisible(true)]
public class PracticeRibbon : ExcelRibbon
{
    public override string GetCustomUI(string ribbonId) => @"
<customUI xmlns='http://schemas.microsoft.com/office/2009/07/customui'>
  <ribbon><tabs>
    <tab id='tabPractice' label='Practice'>
      <group id='grpExam' label='Luyện thi'>
        <button id='btnStart' label='Bắt đầu bài thi' size='large' onAction='OnStart'/>
        <button id='btnPane'  label='Hiện/ẩn khung đề' size='large' onAction='OnTogglePane'/>
        <button id='btnLive'  label='Thi đấu (PIN)' size='large' onAction='OnLive'/>
        <button id='btnUpdate' label='Cập nhật' size='large' onAction='OnUpdate'/>
      </group>
    </tab>
  </tabs></ribbon>
</customUI>";

    public void OnStart(IRibbonControl c) => PaneHost.Show();
    public void OnTogglePane(IRibbonControl c) => PaneHost.Toggle();
    public void OnLive(IRibbonControl c) => PaneHost.ShowLive();
    public void OnUpdate(IRibbonControl c) => Updater.CheckAndUpdate();
}

static class PaneHost
{
    static CustomTaskPane? _pane;
    static int _paneHwnd;

    public static void EnsureAttachedToActiveWindow()
    {
        try
        {
            dynamic app = ExcelDnaUtil.Application;
            int curHwnd = 0;
            try { curHwnd = Convert.ToInt32(app.ActiveWindow.Hwnd); } catch { }
            if (_pane == null || (curHwnd != 0 && curHwnd != _paneHwnd))
            {
                ShowLive();
            }
        }
        catch { }
    }

    /// <summary>Tạo (hoặc tạo lại) pane trong cửa sổ Excel đang active.</summary>
    public static void Show()
    {
        try
        {
            // Mutual exclusion: if MosPractice.Desktop bottom bar is already running, do not open a second bottom bar inside Excel
            if (System.Threading.Mutex.TryOpenExisting(@"Local\MosPractice_BottomBar_Active", out var activeDesktopMutex))
            {
                activeDesktopMutex.Dispose();
                MessageBox.Show(
                    "Bảng thi MosPractice Desktop đang hoạt động ở đáy màn hình.\nĐể tránh trùng 2 bảng thi cùng lúc, vui lòng làm bài trực tiếp trên thanh MosPractice Desktop (hoặc đóng Desktop nếu muốn dùng khung nội bộ Excel).",
                    "MosPractice đang chạy",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            var envDock = Environment.GetEnvironmentVariable("MOSPRACTICE_DOCK_MODE") ?? "";
            if (string.Equals(envDock.Trim(), "off", StringComparison.OrdinalIgnoreCase))
                return;

            dynamic app = ExcelDnaUtil.Application;
            if (app.Workbooks.Count == 0) app.Workbooks.Add();   // pane cần có cửa sổ workbook

            if (_pane != null) { try { _pane.Delete(); } catch { } _pane = null; }

            dynamic? activeWin = null;
            try { activeWin = app.ActiveWindow; } catch { }
            _pane = activeWin != null
                ? CustomTaskPaneFactory.CreateCustomTaskPane(typeof(ExamPane), "MosPractice", activeWin)
                : CustomTaskPaneFactory.CreateCustomTaskPane(typeof(ExamPane), "MosPractice");
            try { _paneHwnd = activeWin != null ? Convert.ToInt32(activeWin.Hwnd) : 0; } catch { _paneHwnd = 0; }
            if (LiveSession.Active != null)
            {
                _pane.DockPosition = MsoCTPDockPosition.msoCTPDockPositionRight;
                _pane.Width = 340;
            }
            else
            {
                _pane.DockPosition = MsoCTPDockPosition.msoCTPDockPositionBottom;
                _pane.Height = 290;
            }
            _pane.Visible = true;
        }
        catch (Exception)
        {
            MessageBox.Show("Không thể mở khung bài tập lúc này. Vui lòng thử lại hoặc khởi động lại Excel.", "MosPractice", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    public static void ShowLive()
    {
        Show();
        if (_pane?.ContentControl is ExamPane ep) ep.EnterLiveMode();
    }

    public static void DockRight(int width = 370)
    {
        if (_pane == null) return;
        _pane.DockPosition = MsoCTPDockPosition.msoCTPDockPositionRight;
        _pane.Width = width;
    }

    public static void DockBottom(int height = 290)
    {
        if (_pane == null) return;
        _pane.DockPosition = MsoCTPDockPosition.msoCTPDockPositionBottom;
        _pane.Height = height;
    }

    public static void SetHeight(int h)
    {
        if (_pane != null) _pane.Height = h;
    }

    public static void Toggle()
    {
        if (_pane == null) Show(); else _pane.Visible = !_pane.Visible;
    }
}
/// <summary>Phím tắt toàn cục trong Excel (không cần đặt con trỏ vào khung đề).</summary>
public static class PracticeCommands
{
    [ExcelCommand(ShortCut = "^+K")] public static void NextTask() => ExamPane.Hot("next");
    [ExcelCommand(ShortCut = "^+J")] public static void PrevTask() => ExamPane.Hot("prev");
    [ExcelCommand(ShortCut = "^+G")] public static void GradeProject() => ExamPane.Hot("grade");
    [ExcelCommand(ShortCut = "^+M")] public static void ToggleCompact() => ExamPane.Hot("compact");
}
