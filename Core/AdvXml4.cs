using System.Xml.Linq;

namespace ExamEngine;

internal static partial class Adv
{
    // =====================================================================
    //  macroProperty: đọc mã VBA (module, Sub/Function, nội dung, macro gán cho nút/hình)
    // =====================================================================
    static string? MacroAssignedText(Pkg pkg)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var part in pkg.PartNames.Where(n => n.StartsWith("xl/drawings/", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            var d = pkg.Xml(part);
            if (d == null) continue;
            foreach (var e in d.Descendants())
            {
                var m = e.A("macro");
                if (!string.IsNullOrWhiteSpace(m)) sb.Append(m).Append('\n');
            }
        }
        foreach (var part in pkg.PartNames.Where(n => n.Contains("vmlDrawing", StringComparison.OrdinalIgnoreCase)))
        {
            var t = pkg.Text(part);
            if (t == null) continue;
            int i = 0;
            while ((i = t.IndexOf("FmlaMacro", i, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                int s = t.IndexOf('>', i), e = s >= 0 ? t.IndexOf('<', s) : -1;
                if (s >= 0 && e > s) sb.Append(t, s + 1, e - s - 1).Append('\n');
                i = Math.Max(s, i) + 1;
            }
        }
        return sb.Length == 0 ? null : sb.ToString();
    }

    public static CheckResult MacroProperty(Pkg pkg, CheckDef c)
    {
        var p = Prop(c);
        var bin = pkg.Bytes("xl/vbaProject.bin");
        if (p == "macroassigned")
        {
            var t = MacroAssignedText(pkg) ?? "";
            bool ok = string.IsNullOrWhiteSpace(c.Value) ? t.Length > 0 : Contains(t, c.Value);
            return R(c, ok, t.Length == 0 ? "No macro is assigned to a button or shape" : "assigned macros: " + t.Replace("\n", ", ").Trim(' ', ','));
        }
        if (bin == null) return R(c, p == "hasmacros" && !Want(c), "The workbook contains no macros (no vbaProject.bin). Save it as .xlsm.");

        List<VbaModule> modules;
        try { modules = Vba.Read(bin); }
        catch (Exception ex) { return R(c, false, "Cannot read the VBA project: " + ex.Message); }
        var procs = Vba.Procedures(modules);
        var user = modules.Where(m => !m.IsDocument).ToList();
        switch (p)
        {
            case "hasmacros": return R(c, Bool(true, c), $"{modules.Count} VBA module(s)");
            case "modulecount": return R(c, NumNear(user.Count, c.Value, 0), $"standard modules: {user.Count}");
            case "moduleexists": return R(c, modules.Any(m => Same(m.Name, c.Value)), "modules: " + string.Join(", ", modules.Select(m => m.Name)));
            case "subexists": return R(c, procs.Any(x => x.Kind.Equals("Sub", StringComparison.OrdinalIgnoreCase) && Same(x.Name, c.Value)), "procedures: " + string.Join(", ", procs.Select(x => x.Name)));
            case "functionexists": return R(c, procs.Any(x => x.Kind.Equals("Function", StringComparison.OrdinalIgnoreCase) && Same(x.Name, c.Value)), "procedures: " + string.Join(", ", procs.Select(x => x.Name)));
            case "procedurecount": return R(c, NumNear(procs.Count, c.Value, 0), $"procedures: {procs.Count}");
            case "codecontains":
            {
                var tokens = Tokens(c).ToList();
                bool ok = modules.Any(m => tokens.Count > 0 && tokens.All(t => m.Code.Contains(t, StringComparison.OrdinalIgnoreCase)));
                return R(c, ok, ok ? "code contains the required text" : "required text not found in any module");
            }
            default: return R(c, false, $"Unknown macroProperty '{c.Property}'");
        }
    }

    // =====================================================================
    //  drawingProperty: hình, text box, ảnh, form control, alt text
    // =====================================================================
    public static CheckResult DrawingProperty(Pkg pkg, CheckDef c)
    {
        var p = Prop(c);
        var sheets = string.IsNullOrWhiteSpace(c.Sheet) ? pkg.Sheets : pkg.Sheets.Where(s => Same(s.Name, c.Sheet)).ToList();
        var shapes = new List<XElement>();
        var pics = new List<XElement>();
        foreach (var sh in sheets)
            foreach (var dr in pkg.Related(sh.Path, "/drawing"))
            {
                var d = pkg.Xml(dr);
                if (d == null) continue;
                shapes.AddRange(d.Desc("sp"));
                pics.AddRange(d.Desc("pic"));
            }
        var textBoxes = shapes.Where(s => s.First("cNvSpPr")?.A("txBox") == "1").ToList();
        string ShapeText(XElement s) => s.First("txBody")?.AllText() ?? "";

        var forms = new List<string>();
        foreach (var sh in sheets)
            foreach (var vml in pkg.Related(sh.Path, "/vmlDrawing"))
            {
                var t = pkg.Text(vml) ?? "";
                int i = 0;
                while ((i = t.IndexOf("ObjectType=\"", i, StringComparison.OrdinalIgnoreCase)) >= 0)
                {
                    i += 12;
                    int e = t.IndexOf('"', i);
                    if (e > i) forms.Add(t.Substring(i, e - i));
                    i = Math.Max(e, i);
                }
            }
        forms = forms.Where(x => !x.Equals("Note", StringComparison.OrdinalIgnoreCase)).ToList();

        switch (p)
        {
            case "shapecount": return R(c, NumNear(shapes.Count, c.Value, 0), $"shapes: {shapes.Count}");
            case "textboxcount": return R(c, NumNear(textBoxes.Count, c.Value, 0), $"text boxes: {textBoxes.Count}");
            case "picturecount": return R(c, NumNear(pics.Count, c.Value, 0), $"pictures: {pics.Count}");
            case "textcontains":
            {
                var texts = shapes.Select(ShapeText).ToList();
                return R(c, texts.Any(t => Contains(t, c.Value)), "shape text: " + string.Join(" | ", texts.Where(t => t.Length > 0).Take(5)));
            }
            case "shapetype":
            {
                var types = shapes.Select(s => s.First("prstGeom")?.A("prst") ?? "").Where(x => x.Length > 0).ToList();
                return R(c, types.Any(t => Same(t, c.Value)), "shape types: " + string.Join(", ", types));
            }
            case "alttext":
            {
                var alts = shapes.Concat(pics).Select(e => e.First("cNvPr")?.A("descr") ?? "").ToList();
                bool ok = string.IsNullOrWhiteSpace(c.Value) || c.Value.Equals("true", StringComparison.OrdinalIgnoreCase) ? alts.Any(a => a.Length > 0)
                        : alts.Any(a => Contains(a, c.Value));
                return R(c, ok, "alt text: " + string.Join(" | ", alts.Where(a => a.Length > 0)));
            }
            case "formcontrolcount": return R(c, NumNear(forms.Count, c.Value, 0), $"form controls: {forms.Count}");
            case "formcontrol": return R(c, forms.Any(f => Same(f, c.Value)), "form controls: " + string.Join(", ", forms));
            case "macroassigned":
            {
                var t = MacroAssignedText(pkg) ?? "";
                return R(c, string.IsNullOrWhiteSpace(c.Value) ? t.Length > 0 : Contains(t, c.Value), "assigned macros: " + t.Replace("\n", ", ").Trim(' ', ','));
            }
            default: return R(c, false, $"Unknown drawingProperty '{c.Property}'");
        }
    }
}
