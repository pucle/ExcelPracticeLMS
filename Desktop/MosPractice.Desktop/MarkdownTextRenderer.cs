using System.Globalization;
using System.Text.RegularExpressions;

namespace MosPractice.Desktop;

/// <summary>
/// Vấn đề 15: Bộ hiển thị Markdown an toàn dùng chung cho Desktop (thay thế Label thuần hiện **Operators** thô).
/// Hỗ trợ: **đậm**, *nghiêng*, `mã/ô/công thức` (Consolas nền nhạt), xuống dòng, danh sách gạch đầu dòng.
/// Đồng thời cung cấp hàm chuẩn hóa nhãn mục tiêu (MO-200 -> MO-210, tên tiếng Việt gọn + tooltip EN).
/// </summary>
public static class MarkdownTextRenderer
{
    private static readonly Regex TokenRx = new(
        @"(\*\*[^*\r\n]+\*\*|`[^`\r\n]+`|\*[^*\r\n]+\*)",
        RegexOptions.Compiled);

    public static void ApplyToRichTextBox(RichTextBox rtb, string raw, float basePt, Color fg, Color bg, Color codeBg, Color codeFg)
    {
        if (rtb.IsDisposed) return;
        var text = (raw ?? "").Replace("\r\n", "\n");
        try
        {
            rtb.BackColor = bg;
            rtb.ForeColor = fg;
            rtb.Clear();

            using var baseFont = new Font("Segoe UI", basePt, FontStyle.Regular);
            using var boldFont = new Font("Segoe UI", basePt, FontStyle.Bold);
            using var italicFont = new Font("Segoe UI", basePt, FontStyle.Italic);
            using var codeFont = new Font("Consolas", Math.Max(8.5f, basePt - 0.5f), FontStyle.Regular);

            int pos = 0;
            foreach (Match m in TokenRx.Matches(text))
            {
                if (m.Index > pos)
                    AppendSpan(rtb, text[pos..m.Index], baseFont, fg, bg);

                var tok = m.Value;
                if (tok.StartsWith("**") && tok.EndsWith("**") && tok.Length > 4)
                    AppendSpan(rtb, tok[2..^2], boldFont, fg, bg);
                else if (tok.StartsWith('`') && tok.EndsWith('`') && tok.Length > 2)
                    AppendSpan(rtb, tok[1..^1], codeFont, codeFg, codeBg);
                else if (tok.StartsWith('*') && tok.EndsWith('*') && tok.Length > 2)
                    AppendSpan(rtb, tok[1..^1], italicFont, fg, bg);
                else
                    AppendSpan(rtb, tok, baseFont, fg, bg);
                pos = m.Index + m.Length;
            }
            if (pos < text.Length)
                AppendSpan(rtb, text[pos..], baseFont, fg, bg);

            rtb.SelectionStart = 0;
            rtb.SelectionLength = 0;
            rtb.Invalidate();
            rtb.Update();
        }
        catch
        {
            // Bulletproof fallback: never leave question pane blank even if RichEdit fails formatting
            rtb.Text = text.Replace("**", "").Replace("`", "");
            rtb.ForeColor = fg;
            rtb.Invalidate();
        }
    }

    private static void AppendSpan(RichTextBox rtb, string segment, Font font, Color fg, Color bg)
    {
        int start = rtb.TextLength;
        rtb.AppendText(segment);
        rtb.Select(start, segment.Length);
        rtb.SelectionFont = font;
        rtb.SelectionColor = fg;
        rtb.SelectionBackColor = bg;
    }

    /// <summary>Kiểm tra còn token Markdown thô (** / ``) sau khi phân tích hay không (dùng cho test tự động).</summary>
    public static bool ContainsRawMarkdownTokens(string renderedPlainText) =>
        !string.IsNullOrEmpty(renderedPlainText) &&
        (renderedPlainText.Contains("**", StringComparison.Ordinal) || renderedPlainText.Contains('`'));
}

public static class ObjectiveBadgeHelper
{
    private static readonly Dictionary<string, string> KnownVi = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Perform operations by using formulas and functions"] = "Thực hiện phép tính bằng công thức và hàm",
        ["Manage worksheets and workbooks"] = "Quản lý trang tính và sổ làm việc",
        ["Manage data cells and ranges"] = "Quản lý ô và vùng dữ liệu",
        ["Manage tables and table data"] = "Quản lý bảng dữ liệu (Tables)",
        ["Manage charts"] = "Quản lý biểu đồ",
        ["Format text and paragraphs"] = "Định dạng văn bản và đoạn văn",
        ["Insert and format tables and lists"] = "Chèn và định dạng bảng, danh sách",
        ["Manage presentations"] = "Quản lý bài thuyết trình",
        ["Manage slides"] = "Quản lý trang chiếu",
        ["Apply transitions and animations"] = "Hiệu ứng chuyển cảnh và hoạt ảnh",
    };

    /// <summary>Chuẩn hóa mã kỳ thi cũ (MO-200 -> MO-210, MO-100 -> MO-110, MO-300 -> MO-310) & định dạng chip gọn.</summary>
    public static (string ChipText, string TooltipText) FormatChip(string? raw, string appKind, bool isEnglish)
    {
        if (string.IsNullOrWhiteSpace(raw)) return ("", "");
        var normalized = raw.Trim()
            .Replace("MO-200", "MO-210", StringComparison.OrdinalIgnoreCase)
            .Replace("MO200", "MO210", StringComparison.OrdinalIgnoreCase)
            .Replace("MO-100", "MO-110", StringComparison.OrdinalIgnoreCase)
            .Replace("MO100", "MO110", StringComparison.OrdinalIgnoreCase)
            .Replace("MO-300", "MO-310", StringComparison.OrdinalIgnoreCase)
            .Replace("MO300", "MO310", StringComparison.OrdinalIgnoreCase);

        var parts = normalized.Split('|', 2);
        var code = parts[0].Trim();
        var name = parts.Length > 1 ? parts[1].Trim() : "";
        if (string.IsNullOrEmpty(name))
            return (code, code);

        if (!isEnglish)
        {
            foreach (var kv in KnownVi)
            {
                if (name.Contains(kv.Key, StringComparison.OrdinalIgnoreCase))
                    return ($"{code} · {kv.Value}", $"{code} — {name}");
            }
        }
        return ($"{code} · {name}", $"{code} — {name}");
    }

    public static string FormatScoreNumber(double value, bool isEnglish)
    {
        var culture = isEnglish ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo("vi-VN");
        return value.ToString("0.##", culture);
    }

    public static string FormatTaskResultBadge(double earned, double max, bool fullyCorrect, bool isEnglish, long? elapsedMsDiag = null)
    {
        var eStr = FormatScoreNumber(earned, isEnglish);
        var mStr = FormatScoreNumber(max, isEnglish);
        string unit = isEnglish ? "pts" : "điểm";
        string text;
        if (fullyCorrect)
            text = isEnglish ? $"✓ Passed ({eStr}/{mStr} {unit})" : $"✓ Đạt ({eStr}/{mStr} {unit})";
        else if (earned > 0)
            text = isEnglish ? $"◐ Partial ({eStr}/{mStr} {unit})" : $"◐ Đạt một phần ({eStr}/{mStr} {unit})";
        else
            text = isEnglish ? $"✗ Not passed ({eStr}/{mStr} {unit})" : $"✗ Chưa đạt ({eStr}/{mStr} {unit})";

        if (elapsedMsDiag.HasValue && DockDiagLogger.Enabled)
            text += $" · {elapsedMsDiag.Value} ms";
        return text;
    }
}
