using System.Text.RegularExpressions;

namespace ExamEngine;

/// <summary>
/// So khớp định dạng số theo LOẠI thay vì từng ký tự. Excel tạo ra nhiều mã khác nhau cho cùng một lựa chọn trên ribbon
/// (Currency có thể là "$"#,##0.00 hoặc $#,##0.00_);($#,##0.00) hoặc [$$-409]#,##0.00...). Dùng token bắt đầu bằng '@' trong Accept/Format/Value:
/// @currency, @accounting, @percent, @comma, @number, @date, @time, @text, @scientific, @fraction, @general; thêm ":n" để buộc số chữ số thập phân, vd @currency:2, @percent:0.
/// </summary>
public static class FormatClass
{
    public static bool IsToken(string? s) => !string.IsNullOrEmpty(s) && s![0] == '@' && s.Length > 1;

    static string FirstSection(string code)
    {
        bool quoted = false;
        for (int i = 0; i < code.Length; i++)
        {
            if (code[i] == '"') quoted = !quoted;
            else if (code[i] == ';' && !quoted) return code.Substring(0, i);
        }
        return code;
    }

    /// <summary>Bỏ chuỗi trong "...", ký tự thoát \x, _x, *x và nhóm [..] để chỉ còn các ký tự định dạng.</summary>
    static string Strip(string s)
    {
        s = Regex.Replace(s, "\"[^\"]*\"", "");
        s = Regex.Replace(s, @"\[[^\]]*\]", "");
        s = Regex.Replace(s, @"[\\_\*].", "");
        return s;
    }

    public static int Decimals(string code)
    {
        var m = Regex.Match(Strip(FirstSection(code)), @"\.([0#?]+)");
        return m.Success ? m.Groups[1].Length : 0;
    }

    public static bool Matches(string? code, string token)
    {
        code ??= "General";
        var spec = token.TrimStart('@');
        int? dec = null;
        var colon = spec.IndexOf(':');
        if (colon >= 0) { if (int.TryParse(spec.Substring(colon + 1), out var d)) dec = d; spec = spec.Substring(0, colon); }
        var first = FirstSection(code);
        var s = Strip(first);
        bool hasCur = Regex.IsMatch(first, @"[$€£¥₫]|\[\$[^\]]*\]");
        bool hasPct = s.Contains('%');
        bool isText = s.Trim() == "@";
        bool isSci = Regex.IsMatch(s, @"E[+-]", RegexOptions.IgnoreCase);
        bool isTime = Regex.IsMatch(s, @"[hs]|AM/PM|A/P", RegexOptions.IgnoreCase) && !isSci;
        bool isDate = Regex.IsMatch(s, @"[dy]", RegexOptions.IgnoreCase) && !isText;
        bool isFrac = s.Contains("?/");
        bool numeric = !isDate && !isTime && !isText && Regex.IsMatch(s, @"[0#?]");
        bool thousands = Regex.IsMatch(s, @"[#0?],[#0?]");
        bool acc = Regex.IsMatch(first, @"_\(|\* ") && numeric;
        bool ok = spec.ToLowerInvariant() switch
        {
            "percent" => hasPct,
            "currency" => hasCur && numeric,
            "accounting" => hasCur && acc,
            "comma" => numeric && thousands && !hasPct,
            "number" => numeric && !hasPct && !hasCur && !isSci && !isFrac,
            "date" => isDate,
            "time" => isTime,
            "text" => isText,
            "scientific" => isSci,
            "fraction" => isFrac,
            "general" => code.Equals("General", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
        if (ok && dec != null) ok = Decimals(code) == dec.Value;
        return ok;
    }

    /// <summary>code có khớp một trong các mục chấp nhận không (mục '@...' là loại, mục khác so sánh nguyên văn không phân biệt hoa thường).</summary>
    public static bool AnyMatch(string? code, IEnumerable<string> accepted) =>
        accepted.Any(a => IsToken(a) ? Matches(code, a) : string.Equals(a, code, StringComparison.OrdinalIgnoreCase));
}
