namespace ExamEngine;

/// <summary>Ngôn ngữ giao diện/đề: "vi" hoặc "en". Nội dung đề có thể khai báo bản dịch trong trường "i18n".</summary>
public static class Loc
{
    public static string Lang => ExamLibrary.GetLanguage();
    public static bool English => Lang == "en";

    static bool Has(string? s) => !string.IsNullOrWhiteSpace(s);

    static bool TryGet<T>(Dictionary<string, T>? map, string lang, out T? val)
    {
        val = default;
        if (map == null || map.Count == 0) return false;
        if (map.TryGetValue(lang, out val)) return true;
        foreach (var kv in map)
        {
            if (string.Equals(kv.Key, lang, StringComparison.OrdinalIgnoreCase))
            {
                val = kv.Value;
                return true;
            }
        }
        return false;
    }

    public static string TitleL(this Exam e) => TryGet(e.I18n, Lang, out var t) && t != null && Has(t.Title) ? t.Title! : e.Title;

    public static string TitleL(this ProjectDef p) => TryGet(p.I18n, Lang, out var t) && t != null && Has(t.Title) ? t.Title! : p.Title;
    public static string OverviewL(this ProjectDef p) => TryGet(p.I18n, Lang, out var t) && t != null && Has(t.Overview) ? t.Overview! : p.Overview;

    public static string TextL(this TaskDef t) => TryGet(t.I18n, Lang, out var x) && x != null && Has(x.Text) ? x.Text! : t.Text;
    public static string? SolutionL(this TaskDef t) => TryGet(t.I18n, Lang, out var x) && x != null && Has(x.Solution) ? x.Solution : t.Solution;
    public static List<string>? HintsL(this TaskDef t) => TryGet(t.I18n, Lang, out var x) && x != null && x.Hints is { Count: > 0 } ? x.Hints : t.Hints;
}
