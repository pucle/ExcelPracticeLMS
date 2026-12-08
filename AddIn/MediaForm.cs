using System.Drawing;
using System.Windows.Forms;
using ExamEngine;

namespace ExcelPractice;

/// <summary>"Show me how": hiện ảnh / GIF minh họa của task (tệp nằm trong thư mục ExcelPracticeFiles).</summary>
sealed class MediaForm : Form
{
    readonly List<string> _files;
    readonly PictureBox _pic = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.White };
    readonly Label _caption = new() { Dock = DockStyle.Bottom, Height = 26, TextAlign = ContentAlignment.MiddleCenter };
    int _i;

    public MediaForm(IEnumerable<string> names)
    {
        Text = "Show me how";
        Width = 900;
        Height = 620;
        StartPosition = FormStartPosition.CenterScreen;
        _files = names.Select(n => Path.Combine(ExamPaths.FilesDir, Path.GetFileName(n))).Where(File.Exists).ToList();
        var prev = new Button { Text = "◀", AutoSize = true };
        var next = new Button { Text = "▶", AutoSize = true };
        prev.Click += (s, e) => Show(_i - 1);
        next.Click += (s, e) => Show(_i + 1);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 36, FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(8, 3, 0, 0) };
        bar.Controls.AddRange(new Control[] { prev, next });
        Controls.Add(_pic);
        Controls.Add(_caption);
        Controls.Add(bar);
        Load += (s, e) => Show(0);
    }

    void Show(int i)
    {
        if (_files.Count == 0) { _caption.Text = L.P("Chưa có ảnh/GIF minh họa.", "No pictures or GIFs available."); return; }
        _i = (i % _files.Count + _files.Count) % _files.Count;
        try
        {
            var old = _pic.Image;
            using var fs = new FileStream(_files[_i], FileMode.Open, FileAccess.Read, FileShare.Read);
            var ms = new MemoryStream();
            fs.CopyTo(ms);
            ms.Position = 0;
            _pic.Image = Image.FromStream(ms);      // GIF động chạy tự nhiên trong PictureBox
            old?.Dispose();
            _caption.Text = $"{_i + 1} / {_files.Count}   {Path.GetFileName(_files[_i])}";
        }
        catch (Exception ex) { _caption.Text = ex.Message; }
    }
}
