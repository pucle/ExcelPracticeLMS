using System.Text.Json;
using ExamEngine;

// Chạy: python make_fixture.py   (cần: pip install openpyxl)  rồi:  dotnet run
// Chấm các check mẫu trên file test.xlsx và so với kết quả mong đợi (check có "hint": "FAIL" được mong đợi là SAI).
var dir = AppContext.BaseDirectory;
var work = Directory.GetCurrentDirectory();
var xlsx = Path.Combine(work, "test.xlsx");
if (!File.Exists(xlsx)) { Console.WriteLine("Chưa có test.xlsx - chạy: python make_fixture.py"); return 1; }

// check fileExists dùng {files} -> thư mục hiện tại
Environment.SetEnvironmentVariable("HOME", work);
int bad = 0, total = 0;
foreach (var file in new[] { "checks_xml.json", "checks_cells.json" })
{
    var checks = JsonSerializer.Deserialize<List<CheckDef>>(File.ReadAllText(Path.Combine(work, file)), ExamJson.Read)!;
    foreach (var c in checks)
    {
        if (c.Expected != null) c.Expected = c.Expected.Replace("{files}", work);
        var r = Grader.GradeCheck(xlsx, c);
        bool expectPass = c.Hint != "FAIL";
        bool good = r.Passed == expectPass;
        total++;
        if (!good) bad++;
        Console.WriteLine($"{(good ? "ok  " : "BAD ")} {c.Type}/{c.Property} -> {(r.Passed ? "PASS" : "fail")}: {r.Message}");
    }
}
// nhóm macro/hình/form control: cần macro.xlsm (python make_macro_fixture.py)
var macro = Path.Combine(work, "macro.xlsm");
if (File.Exists(macro))
    foreach (var c in JsonSerializer.Deserialize<List<CheckDef>>(File.ReadAllText(Path.Combine(work, "checks_macro.json")), ExamJson.Read)!)
    {
        var r = Grader.GradeCheck(macro, c);
        bool good = r.Passed == (c.Hint != "FAIL");
        total++;
        if (!good) bad++;
        Console.WriteLine($"{(good ? "ok  " : "BAD ")} {c.Type}/{c.Property} -> {(r.Passed ? "PASS" : "fail")}: {r.Message}");
    }
else Console.WriteLine("(bỏ qua nhóm macro - chạy: python make_macro_fixture.py)");

Console.WriteLine(bad == 0 ? $"TẤT CẢ {total} CHECK ĐÚNG NHƯ MONG ĐỢI" : $"{bad}/{total} check KHÔNG như mong đợi");
return bad == 0 ? 0 : 2;
