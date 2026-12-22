using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ExamEngine;

/// <summary>
/// Deterministic seed-based exam variant generator (anti-cheat):
/// Given an Exam + studentSeed (e.g. MSSV / userId), applies a deterministic integer scale/offset
/// to numeric values in WorkbookSpec blocks and proportionally updates numeric `cellValue` checks
/// so each student gets unique numbers while grading remains 100% consistent.
/// </summary>
public static class SeedVariant
{
    public static int ComputeMultiplier(string seed)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(seed ?? "default"));
        // Deterministic integer multiplier in [2, 5] so sums/averages scale cleanly without rounding drift
        return 2 + (hash[0] % 4);
    }

    public static Exam ApplyToExam(Exam source, string studentSeed)
    {
        var mult = ComputeMultiplier(studentSeed);
        var json = JsonSerializer.Serialize(source, ExamJson.Write);
        var clone = JsonSerializer.Deserialize<Exam>(json, ExamJson.Read)!;
        clone.Id = $"{source.Id}__seed_{Sanitize(studentSeed)}";

        foreach (var proj in clone.Projects)
        {
            if (proj.Workbook != null)
            {
                foreach (var sh in proj.Workbook.Sheets)
                {
                    foreach (var blk in sh.Blocks)
                    {
                        for (int r = 0; r < blk.Rows.Count; r++)
                        {
                            for (int c = 0; c < blk.Rows[r].Count; c++)
                            {
                                var el = blk.Rows[r][c];
                                if (el.ValueKind == JsonValueKind.Number && el.TryGetDouble(out var num))
                                {
                                    var scaled = Math.Round(num * mult, 4);
                                    blk.Rows[r][c] = JsonSerializer.SerializeToElement(scaled);
                                }
                            }
                        }
                    }
                }
            }

            foreach (var task in proj.Tasks)
            {
                ScaleChecks(task.Checks, mult);
            }
        }
        return clone;
    }

    static void ScaleChecks(List<CheckDef>? checks, int mult)
    {
        if (checks == null) return;
        foreach (var c in checks)
        {
            if (c.Type == "cellValue" && double.TryParse(c.Expected, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var expectedNum))
            {
                c.Expected = Math.Round(expectedNum * mult, 4).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            if (c.Checks != null) ScaleChecks(c.Checks, mult);
        }
    }

    static string Sanitize(string s)
    {
        var clean = new string((s ?? "0").Where(char.IsLetterOrDigit).Take(10).ToArray());
        return string.IsNullOrEmpty(clean) ? "0" : clean.ToLowerInvariant();
    }
}
