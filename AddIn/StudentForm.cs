using System.Windows.Forms;
using ExamEngine;

namespace ExcelPractice;

/// <summary>Nhập họ tên, MSSV/ID và lớp trước khi làm bài tập (ghi vào gói nộp bài, nhớ cho lần sau).</summary>
sealed class StudentForm : Form
{
    readonly TextBox _name = new() { Width = 300 };
    readonly TextBox _id = new() { Width = 300 };
    readonly TextBox _class = new() { Width = 300 };

    public StudentInfo Result { get; private set; } = new();

    public StudentForm(StudentInfo initial, string? title = null, string? buttonText = null)
    {
        Text = title ?? L.P("Thông tin người làm bài", "Participant details");
        Width = 460;
        Height = 270;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        _name.Text = initial.Name; _id.Text = initial.Id; _class.Text = initial.ClassName;

        var grid = new TableLayoutPanel { Dock = DockStyle.Top, Height = 140, ColumnCount = 2, Padding = new Padding(12) };
        void Row(string label, Control c, int r)
        {
            grid.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 6, 8, 0) }, 0, r);
            grid.Controls.Add(c, 1, r);
        }
        Row(L.P("Họ và tên:", "Full name:"), _name, 0);
        Row(L.P("MSSV / ID:", "Student ID:"), _id, 1);
        Row(L.P("Lớp:", "Class:"), _class, 2);

        var ok = new Button { Text = buttonText ?? L.P("Bắt đầu làm bài", "Start"), AutoSize = true, Left = 12, Top = 160 };
        var cancel = new Button { Text = L.P("Hủy", "Cancel"), AutoSize = true, Left = 150, Top = 160, DialogResult = DialogResult.Cancel };
        ok.Click += (s, e) =>
        {
            if (string.IsNullOrWhiteSpace(_name.Text) || string.IsNullOrWhiteSpace(_id.Text))
            {
                MessageBox.Show(this, L.P("Hãy nhập họ tên và MSSV/ID để ghi vào bài nộp.", "Enter your name and student ID so they can be written to the submission."), Text);
                return;
            }
            Result = new StudentInfo { Name = _name.Text.Trim(), Id = _id.Text.Trim(), ClassName = _class.Text.Trim() };
            DialogResult = DialogResult.OK;
        };
        Controls.Add(grid);
        Controls.Add(ok);
        Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;
    }
}
