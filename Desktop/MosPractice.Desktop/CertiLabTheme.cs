using System.Drawing.Drawing2D;

namespace MosPractice.Desktop;

/// <summary>
/// Hệ thống thiết kế tập trung "Phòng lab luyện thi" cho CertiLab:
/// - Màu thương hiệu cố định: Xanh mực #14213D (không đổi cả header theo môn)
/// - Nền sáng: #F5F7FA · Chữ chính: #1B1F27
/// - Màu môn chỉ làm điểm nhấn: Excel #107C41 · Word #185ABD · PowerPoint #C43E1C
/// - Font: Segoe UI Variable (dự phòng Segoe UI)
/// - Thang khoảng cách 8px
/// </summary>
public static class CertiLabTheme
{
    // --- Brand & Neutral Palette ---
    public static readonly Color BrandInk = Color.FromArgb(0x14, 0x21, 0x3D);       // #14213D
    public static readonly Color BrandInkHover = Color.FromArgb(0x1E, 0x2F, 0x54);
    public static readonly Color BrandAccent = Color.FromArgb(0x25, 0x63, 0xEB);

    public static readonly Color BgLight = Color.FromArgb(0xF5, 0xF7, 0xFA);        // #F5F7FA
    public static readonly Color SurfaceLight = Color.White;
    public static readonly Color SurfaceAltLight = Color.FromArgb(0xEE, 0xF2, 0xF6);
    public static readonly Color BorderLight = Color.FromArgb(0xD8, 0xDF, 0xE8);
    public static readonly Color TextLight = Color.FromArgb(0x1B, 0x1F, 0x27);      // #1B1F27
    public static readonly Color MutedLight = Color.FromArgb(0x52, 0x60, 0x71);

    public static readonly Color BgDark = Color.FromArgb(0x0F, 0x16, 0x24);
    public static readonly Color SurfaceDark = Color.FromArgb(0x17, 0x20, 0x33);
    public static readonly Color SurfaceAltDark = Color.FromArgb(0x1F, 0x2A, 0x40);
    public static readonly Color BorderDark = Color.FromArgb(0x2E, 0x3B, 0x54);
    public static readonly Color TextDark = Color.FromArgb(0xF1, 0xF5, 0xF9);
    public static readonly Color MutedDark = Color.FromArgb(0x94, 0xA3, 0xB8);

    // --- Subject Accent Colors (chỉ dùng làm điểm nhấn) ---
    public static readonly Color Excel = Color.FromArgb(0x10, 0x7C, 0x41);          // #107C41
    public static readonly Color Word = Color.FromArgb(0x18, 0x5A, 0xBD);           // #185ABD
    public static readonly Color PowerPoint = Color.FromArgb(0xC4, 0x3E, 0x1C);     // #C43E1C

    // --- Status Colors ---
    public static readonly Color Pass = Color.FromArgb(0x10, 0x7C, 0x41);
    public static readonly Color Fail = Color.FromArgb(0xC5, 0x0F, 0x1F);
    public static readonly Color Warn = Color.FromArgb(0xB4, 0x53, 0x09);

    // --- 8px Spacing Scale ---
    public const int S1 = 8;
    public const int S2 = 16;
    public const int S3 = 24;
    public const int S4 = 32;

    private static string? _resolvedFontFamily;

    public static string FontFamilyName
    {
        get
        {
            if (_resolvedFontFamily != null) return _resolvedFontFamily;
            try
            {
                using var test = new Font("Segoe UI Variable Text", 9.5f);
                _resolvedFontFamily = test.Name.StartsWith("Segoe UI Variable", StringComparison.OrdinalIgnoreCase)
                    ? test.Name
                    : "Segoe UI";
            }
            catch
            {
                _resolvedFontFamily = "Segoe UI";
            }
            return _resolvedFontFamily;
        }
    }

    public static Font MakeFont(float sizePt, FontStyle style = FontStyle.Regular)
        => new(FontFamilyName, sizePt, style);

    public static Color SubjectAccent(string? app) => (app ?? "").Trim().ToLowerInvariant() switch
    {
        "excel" => Excel,
        "word" => Word,
        "powerpoint" or "ppt" or "pptx" => PowerPoint,
        _ => BrandInk
    };

    public static SurfaceTokens GetSurfaceTokens(string? app, bool isDark)
    {
        var accent = SubjectAccent(app);
        if (isDark)
        {
            return new SurfaceTokens(
                IsDark: true,
                Bg: BgDark,
                Surface: SurfaceDark,
                SurfaceAlt: SurfaceAltDark,
                Text: TextDark,
                Muted: MutedDark,
                Border: BorderDark,
                HeaderBg: BrandInk, // Header luôn giữ xanh mực #14213D
                Accent: accent == BrandInk ? Color.FromArgb(0x60, 0xA5, 0xFA) : accent,
                StatusOk: Color.FromArgb(0x34, 0xD3, 0x99),
                StatusWarn: Color.FromArgb(0xFB, 0xBF, 0x24),
                StatusErr: Color.FromArgb(0xF8, 0x71, 0x71));
        }

        return new SurfaceTokens(
            IsDark: false,
            Bg: BgLight,
            Surface: SurfaceLight,
            SurfaceAlt: SurfaceAltLight,
            Text: TextLight,
            Muted: MutedLight,
            Border: BorderLight,
            HeaderBg: BrandInk, // Header luôn giữ xanh mực #14213D
            Accent: accent,
            StatusOk: Pass,
            StatusWarn: Warn,
            StatusErr: Fail);
    }

    /// <summary>
    /// Vẽ icon vector đồng nhất 16x16 cho sidebar/header (không dùng emoji).
    /// </summary>
    public static Bitmap CreateVectorIcon(string kind, Color color, int size = 16)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(color, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var brush = new SolidBrush(color);

        float m = size * 0.16f;
        float w = size - m * 2;
        switch (kind)
        {
            case "home":
                g.DrawLines(pen, new[] { new PointF(m, size * 0.48f), new PointF(size / 2f, m), new PointF(size - m, size * 0.48f) });
                g.DrawRectangle(pen, m + 1.5f, size * 0.48f, w - 3f, size * 0.36f);
                break;
            case "exams":
                g.DrawRectangle(pen, m + 1f, m, w - 2f, w);
                g.DrawLine(pen, m + 3.5f, m + 4f, size - m - 3.5f, m + 4f);
                g.DrawLine(pen, m + 3.5f, m + 7.5f, size - m - 3.5f, m + 7.5f);
                break;
            case "myitems":
                g.DrawRectangle(pen, m, m + 2.5f, w, w - 2.5f);
                g.DrawLine(pen, m, m + 2.5f, m + 4.5f, m + 0.5f);
                g.DrawLine(pen, m + 4.5f, m + 0.5f, m + 6.5f, m + 2.5f);
                break;
            case "studyguide":
                g.DrawEllipse(pen, m, m, w, w);
                g.DrawEllipse(pen, size * 0.36f, size * 0.36f, size * 0.28f, size * 0.28f);
                break;
            case "progress":
                g.DrawLines(pen, new[]
                {
                    new PointF(m, size - m),
                    new PointF(size * 0.40f, size * 0.58f),
                    new PointF(size * 0.62f, size * 0.70f),
                    new PointF(size - m, m + 1f)
                });
                break;
            case "live":
                g.DrawPolygon(pen, new[]
                {
                    new PointF(size * 0.56f, m),
                    new PointF(m + 1f, size * 0.54f),
                    new PointF(size * 0.48f, size * 0.54f),
                    new PointF(size * 0.42f, size - m),
                    new PointF(size - m - 1f, size * 0.44f),
                    new PointF(size * 0.52f, size * 0.44f)
                });
                break;
            case "library":
                g.DrawRectangle(pen, m, m, w * 0.44f, w * 0.44f);
                g.DrawRectangle(pen, size * 0.54f, m, w * 0.44f, w * 0.44f);
                g.DrawRectangle(pen, m, size * 0.54f, w * 0.44f, w * 0.44f);
                g.DrawRectangle(pen, size * 0.54f, size * 0.54f, w * 0.44f, w * 0.44f);
                break;
            case "settings":
                g.DrawEllipse(pen, size * 0.32f, size * 0.32f, size * 0.36f, size * 0.36f);
                g.DrawEllipse(pen, m, m, w, w);
                break;
            case "help":
                g.DrawEllipse(pen, m, m, w, w);
                using (var f = MakeFont(8f, FontStyle.Bold))
                    TextRenderer.DrawText(g, "?", f, new Rectangle(0, 0, size, size), color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                break;
            default:
                g.FillEllipse(brush, size * 0.35f, size * 0.35f, size * 0.3f, size * 0.3f);
                break;
        }
        return bmp;
    }
}
