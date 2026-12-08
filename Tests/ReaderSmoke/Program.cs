using ExamEngine;

// Kiểm thử trình đọc OOXML (XBook) và so khớp định dạng số theo loại (FormatClass). Chạy: dotnet run
int bad = 0;
void Shift(string f, int dr, int dc, string exp) { var r = XBook.ShiftFormula(f, dr, dc); if (r != exp) { bad++; Console.WriteLine($"BAD shift {f} ({dr},{dc}) -> {r}, expected {exp}"); } }
void Fmt(string code, string token, bool exp) { var r = FormatClass.Matches(code, token); if (r != exp) { bad++; Console.WriteLine($"BAD format {code} vs {token}: {r}, expected {exp}"); } }

// shared formula: dịch tham chiếu tương đối, giữ tuyệt đối, bỏ qua chuỗi và tham chiếu có cấu trúc
Shift("SUM(B2:D2)", 1, 0, "SUM(B3:D3)"); Shift("B2*$F$1", 3, 0, "B5*$F$1"); Shift("$A2*B$1", 1, 1, "$A3*C$1");
Shift("Data!B2+'My Sheet'!C3", 2, 1, "Data!C4+'My Sheet'!D5"); Shift("IF(B2>100,\"A1 big\",\"B2\")", 1, 0, "IF(B3>100,\"A1 big\",\"B2\")");
Shift("LOG10(B2)+ROUND(C2,1)", 1, 0, "LOG10(B3)+ROUND(C3,1)"); Shift("SUM(A:A)+SUM(1:1)", 1, 1, "SUM(B:B)+SUM(2:2)");
Shift("VLOOKUP(A2,$F$2:$G$9,2,FALSE)", 4, 0, "VLOOKUP(A6,$F$2:$G$9,2,FALSE)"); Shift("A1+Table1[Col2]", 1, 0, "A2+Table1[Col2]");

// định dạng số: các mã Excel thực tế sinh ra cho cùng một lựa chọn trên ribbon
foreach (var cur in new[] { "$#,##0.00", "\"$\"#,##0.00", "$#,##0.00_);($#,##0.00)", "[$$-409]#,##0.00", "_($* #,##0.00_);_($* (#,##0.00);_($* \"-\"??_);_(@_)" }) { Fmt(cur, "@currency", true); Fmt(cur, "@currency:2", true); Fmt(cur, "@percent", false); }
Fmt("0%", "@percent:0", true); Fmt("0.00%", "@percent:0", false); Fmt("0.0%", "@percent:1", true);
foreach (var d in new[] { "mm-dd-yy", "m/d/yyyy", "dd/mm/yyyy", "d-mmm-yy", "[$-409]d-mmm-yy;@", "dddd, mmmm d, yyyy", "yyyy-mm-dd" }) { Fmt(d, "@date", true); Fmt(d, "@currency", false); }
Fmt("#,##0", "@comma", true); Fmt("_(* #,##0.00_);_(* (#,##0.00);_(* \"-\"??_);_(@_)", "@comma", true); Fmt("0.00", "@number:2", true); Fmt("0.00", "@date", false); Fmt("General", "@date", false); Fmt("h:mm AM/PM", "@time", true);

Console.WriteLine(bad == 0 ? "ALL READER TESTS OK" : $"{bad} FAILED");
return bad;
