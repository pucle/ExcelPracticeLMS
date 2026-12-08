using System.Drawing;
using System.Globalization;
using System.Text.Json;
using System.Windows.Forms;
using ExamEngine;

namespace ExcelPractice;

/// <summary>Trình soạn dữ liệu workbook dạng lưới (giống bảng tính): thêm/đổi tên/xóa sheet, gõ giá trị và công thức (=...), dán từ Excel.</summary>
sealed class WorkbookGridForm : Form
{
    readonly WorkbookSpec _spec;
    readonly ListBox _sheets = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersWidth = 56,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None, ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithoutHeaderText
    };
    int _cur = -1;
    int _cols = 26, _rows = 60;

    public WorkbookSpec Result => _spec;

    public WorkbookGridForm(WorkbookSpec source)
    {
        _spec = WorkbookSpec.FromJson(source.ToJson());      // làm việc trên bản sao
        if (_spec.Sheets.Count == 0) _spec.Sheets.Add(new SheetSpec { Name = "Sheet1" });
        Text = L.P("Soạn dữ liệu workbook", "Edit workbook data");
        Width = 1100;
        Height = 700;
        StartPosition = FormStartPosition.CenterScreen;

        var add = new Button { Text = "+ Sheet", AutoSize = true };
        var ren = new Button { Text = L.P("Đổi tên", "Rename"), AutoSize = true };
        var del = new Button { Text = L.P("Xóa", "Delete"), AutoSize = true };
        add.Click += (s, e) => AddSheet();
        ren.Click += (s, e) => RenameSheet();
        del.Click += (s, e) => DeleteSheet();
        var sheetButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 66, WrapContents = true };
        sheetButtons.Controls.AddRange(new Control[] { add, ren, del });
        var left = new Panel { Dock = DockStyle.Left, Width = 170 };
        left.Controls.Add(_sheets);
        left.Controls.Add(sheetButtons);

        var ok = new Button { Text = "OK", AutoSize = true, Margin = new Padding(8, 6, 4, 6) };
        var cancel = new Button { Text = L.P("Hủy", "Cancel"), AutoSize = true, Margin = new Padding(4, 6, 4, 6) };
        ok.Click += (s, e) => { SaveCurrent(); DialogResult = DialogResult.OK; };
        cancel.Click += (s, e) => DialogResult = DialogResult.Cancel;
        var hint = new Label
        {
            Text = L.P("Gõ giá trị hoặc công thức (bắt đầu bằng =). Ctrl+V dán từ Excel, Delete xóa ô. Style, độ rộng cột, table... giữ nguyên.",
                       "Type values or formulas (start with =). Ctrl+V pastes from Excel, Delete clears cells. Styles, column widths and tables are kept."),
            AutoSize = true, Margin = new Padding(12, 12, 0, 0)
        };
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.LeftToRight };
        bottom.Controls.AddRange(new Control[] { ok, cancel, hint });

        Controls.Add(_grid);
        Controls.Add(left);
        Controls.Add(bottom);

        _grid.KeyDown += (s, e) =>
        {
            if (e.Control && e.KeyCode == Keys.V) { Paste(); e.Handled = true; }
            else if (e.KeyCode == Keys.Delete) { foreach (DataGridViewCell c in _grid.SelectedCells) c.Value = null; e.Handled = true; }
        };
        _sheets.SelectedIndexChanged += (s, e) =>
        {
            if (_sheets.SelectedIndex < 0 || _sheets.SelectedIndex == _cur) return;
            SaveCurrent();
            LoadSheet(_sheets.SelectedIndex);
        };
        RefreshSheets(0);
    }

    void RefreshSheets(int select)
    {
        _cur = -1;
        _sheets.Items.Clear();
        foreach (var sh in _spec.Sheets) _sheets.Items.Add(sh.Name);
        _sheets.SelectedIndex = Math.Clamp(select, 0, _sheets.Items.Count - 1);
        LoadSheet(_sheets.SelectedIndex);
    }

    static string CellText(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString() ?? "",
        JsonValueKind.Number => v.GetDouble().ToString("R", CultureInfo.InvariantCulture),
        JsonValueKind.True => "TRUE",
        JsonValueKind.False => "FALSE",
        _ => ""
    };

    void LoadSheet(int idx)
    {
        _cur = idx;
        var sh = _spec.Sheets[idx];
        var cells = new Dictionary<(int r, int c), string>();
        int maxR = 0, maxC = 0;
        foreach (var b in sh.Blocks)
        {
            if (!Addr.TryParse(b.At, out var c0, out var r0)) continue;
            for (int r = 0; r < b.Rows.Count; r++)
                for (int c = 0; c < b.Rows[r].Count; c++)
                {
                    var t = CellText(b.Rows[r][c]);
                    if (t.Length == 0) continue;
                    cells[(r0 + r, c0 + c)] = t;
                    maxR = Math.Max(maxR, r0 + r); maxC = Math.Max(maxC, c0 + c);
                }
        }
        _rows = Math.Max(60, maxR + 20);
        _cols = Math.Max(26, maxC + 2);
        _grid.Columns.Clear();
        _grid.Rows.Clear();
        for (int c = 1; c <= _cols; c++)
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "c" + c, HeaderText = Addr.ColName(c), Width = 84, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.Rows.Add(_rows);
        for (int r = 1; r <= _rows; r++) _grid.Rows[r - 1].HeaderCell.Value = r.ToString();
        foreach (var kv in cells) _grid[kv.Key.c - 1, kv.Key.r - 1].Value = kv.Value;
    }

    static JsonElement ToElement(string text)
    {
        if (text.StartsWith("=") && text.Length > 1) return JsonSerializer.SerializeToElement(text);
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return JsonSerializer.SerializeToElement(d);
        if (text.Equals("TRUE", StringComparison.OrdinalIgnoreCase)) return JsonSerializer.SerializeToElement(true);
        if (text.Equals("FALSE", StringComparison.OrdinalIgnoreCase)) return JsonSerializer.SerializeToElement(false);
        return JsonSerializer.SerializeToElement(text);
    }

    void SaveCurrent()
    {
        if (_cur < 0 || _cur >= _spec.Sheets.Count) return;
        _grid.EndEdit();
        int maxR = 0, maxC = 0;
        for (int r = 0; r < _grid.RowCount; r++)
            for (int c = 0; c < _grid.ColumnCount; c++)
                if (!string.IsNullOrEmpty(_grid[c, r].Value?.ToString())) { maxR = Math.Max(maxR, r + 1); maxC = Math.Max(maxC, c + 1); }
        var sh = _spec.Sheets[_cur];
        sh.Blocks.Clear();
        if (maxR == 0) return;
        var rows = new List<List<JsonElement>>();
        var nullEl = JsonSerializer.SerializeToElement<object?>(null);
        for (int r = 0; r < maxR; r++)
        {
            var row = new List<JsonElement>();
            for (int c = 0; c < maxC; c++)
            {
                var t = _grid[c, r].Value?.ToString() ?? "";
                row.Add(t.Length == 0 ? nullEl : ToElement(t));
            }
            while (row.Count > 0 && row[^1].ValueKind == JsonValueKind.Null) row.RemoveAt(row.Count - 1);
            rows.Add(row);
        }
        sh.Blocks.Add(new BlockSpec { At = "A1", Rows = rows });
    }

    void Paste()
    {
        var cur = _grid.CurrentCell;
        if (cur == null || !Clipboard.ContainsText()) return;
        var lines = Clipboard.GetText().Replace("\r", "").TrimEnd('\n').Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            var parts = lines[i].Split('\t');
            for (int j = 0; j < parts.Length; j++)
            {
                int r = cur.RowIndex + i, c = cur.ColumnIndex + j;
                if (r < _grid.RowCount && c < _grid.ColumnCount) _grid[c, r].Value = parts[j];
            }
        }
    }

    static string? Ask(string title, string label, string initial)
    {
        using var f = new Form { Text = title, Width = 380, Height = 150, StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false };
        var tb = new TextBox { Left = 12, Top = 34, Width = 340, Text = initial };
        var ok = new Button { Text = "OK", Left = 190, Top = 68, Width = 80, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = L.P("Hủy", "Cancel"), Left = 272, Top = 68, Width = 80, DialogResult = DialogResult.Cancel };
        f.Controls.AddRange(new Control[] { new Label { Text = label, Left = 12, Top = 12, AutoSize = true }, tb, ok, cancel });
        f.AcceptButton = ok;
        f.CancelButton = cancel;
        return f.ShowDialog() == DialogResult.OK && tb.Text.Trim().Length > 0 ? tb.Text.Trim() : null;
    }

    static bool ValidName(string n) => n.Length <= 31 && n.IndexOfAny(new[] { '[', ']', ':', '*', '?', '/', '\\' }) < 0;

    void AddSheet()
    {
        SaveCurrent();
        var name = Ask(L.P("Thêm sheet", "Add sheet"), L.P("Tên sheet:", "Sheet name:"), $"Sheet{_spec.Sheets.Count + 1}");
        if (name == null) return;
        if (!ValidName(name) || _spec.Sheets.Any(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
        { MessageBox.Show(this, L.P("Tên sheet không hợp lệ hoặc bị trùng.", "Invalid or duplicate sheet name.")); return; }
        _spec.Sheets.Add(new SheetSpec { Name = name });
        RefreshSheets(_spec.Sheets.Count - 1);
    }

    void RenameSheet()
    {
        if (_cur < 0) return;
        SaveCurrent();
        var name = Ask(L.P("Đổi tên sheet", "Rename sheet"), L.P("Tên mới:", "New name:"), _spec.Sheets[_cur].Name);
        if (name == null) return;
        if (!ValidName(name) || _spec.Sheets.Where((s, i) => i != _cur).Any(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
        { MessageBox.Show(this, L.P("Tên sheet không hợp lệ hoặc bị trùng.", "Invalid or duplicate sheet name.")); return; }
        _spec.Sheets[_cur].Name = name;
        RefreshSheets(_cur);
    }

    void DeleteSheet()
    {
        if (_cur < 0 || _spec.Sheets.Count <= 1) { MessageBox.Show(this, L.P("Workbook cần ít nhất một sheet.", "A workbook needs at least one sheet.")); return; }
        if (MessageBox.Show(this, L.P("Xóa sheet này?", "Delete this sheet?"), Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        _spec.Sheets.RemoveAt(_cur);
        RefreshSheets(Math.Max(0, _cur - 1));
    }
}
