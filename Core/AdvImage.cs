namespace ExamEngine;

/// <summary>
/// Chấm bằng ảnh: add-in xuất ảnh chart/vùng ô ngay lúc chấm (thư mục "{file}.images") và so với ảnh chuẩn của đề.
/// Phần so sánh ảnh nằm ở add-in (System.Drawing) và được gắn vào đây qua <see cref="Similarity"/>.
/// </summary>
public static class ImageHooks
{
    /// <summary>(ảnh chuẩn, ảnh thực tế) -> độ giống 0..1. Add-in gán khi khởi động.</summary>
    public static Func<string, string, double>? Similarity { get; set; }

    public static string ImagesDirFor(string xlsxPath) => xlsxPath + ".images";

    public static string ImageFileName(string? sheet, string kind, string key)
    {
        var raw = $"{sheet}__{kind}__{key}";
        var bad = Path.GetInvalidFileNameChars();
        return new string(raw.Select(ch => bad.Contains(ch) || ch == ' ' || ch == ':' ? '_' : ch).ToArray()) + ".png";
    }
}

internal static partial class Adv
{
    /// <summary>
    /// imageMatch: Property = chart | range. chart: Target = số thứ tự chart trên sheet (mặc định 1). range: Range = vùng ô.
    /// Expected = tên tệp ảnh chuẩn (trong tệp đính kèm của project). Tolerance = độ giống tối thiểu (mặc định 0.90).
    /// </summary>
    public static CheckResult ImageMatch(string path, CheckDef c)
    {
        var kind = Prop(c);
        if (kind != "chart" && kind != "range") return R(c, false, $"Unknown imageMatch property '{c.Property}' (use chart or range)");
        var key = kind == "range" ? (c.Range ?? "") : (string.IsNullOrWhiteSpace(c.Target) ? "1" : c.Target!);
        var reference = ExamPaths.Resolve(c.Expected ?? "");
        if (!File.Exists(reference)) return R(c, false, $"Reference image not found: {reference}");
        var actual = Path.Combine(ImageHooks.ImagesDirFor(path), ImageHooks.ImageFileName(c.Sheet, kind, key));
        if (!File.Exists(actual)) return R(c, false, $"No picture of the {kind} {key} on '{c.Sheet}' could be rendered (is there a chart / is the range valid?)");
        var cmp = ImageHooks.Similarity;
        if (cmp == null) return R(c, false, "Image comparison is not available in this environment");
        double sim;
        try { sim = cmp(reference, actual); }
        catch (Exception ex) { return R(c, false, "Image comparison failed: " + ex.Message); }
        double min = c.Tolerance > 1e-6 ? c.Tolerance : 0.90;
        return R(c, sim >= min, $"picture similarity {sim:0.00} (needs at least {min:0.00})");
    }
}
