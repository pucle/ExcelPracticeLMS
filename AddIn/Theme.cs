using System.Drawing;
using ExamEngine;
using Microsoft.Win32;

namespace ExcelPractice;

/// <summary>Bảng màu LMS của khung đề. Hỗ trợ Sáng / Tối / Xanh MOS và chế độ Tự động theo Office/Windows.</summary>
sealed class Theme
{
    public string Id = "";
    public string Label = "";
    public string LabelEn = "";
    public Color Header, HeaderHover, HeaderBorder;
    public Color Bg, Surface, SurfaceAlt, Border;
    public Color Ink, Muted;
    public Color Tab, TabActive;
    public Color Accent, AccentHover;
    public Color Field, FieldText;
    public Color Teal, Orange, Blue, Danger;

    static Color C(int r, int g, int b) => Color.FromArgb(r, g, b);

    public static readonly Theme Light = new()
    {
        Id = "light", Label = "Sáng", LabelEn = "Light",
        Header = C(0xFF, 0xFF, 0xFF), HeaderHover = C(0xF1, 0xF5, 0xF9), HeaderBorder = C(0xE2, 0xE8, 0xF0),
        Bg = C(0xF8, 0xFA, 0xFC), Surface = C(0xFF, 0xFF, 0xFF), SurfaceAlt = C(0xF1, 0xF5, 0xF9), Border = C(0xE2, 0xE8, 0xF0),
        Ink = C(0x0F, 0x17, 0x2A), Muted = C(0x64, 0x74, 0x8B),
        Tab = C(0xE2, 0xE8, 0xF0), TabActive = C(0x10, 0x7C, 0x41),
        Accent = C(0x10, 0x7C, 0x41), AccentHover = C(0x0C, 0x62, 0x33),
        Field = C(0xFF, 0xFF, 0xFF), FieldText = C(0x0F, 0x17, 0x2A),
        Teal = C(0x0D, 0x94, 0x88), Orange = C(0xD9, 0x77, 0x06), Blue = C(0x25, 0x63, 0xEB), Danger = C(0xDC, 0x26, 0x26)
    };

    public static readonly Theme Dark = new()
    {
        Id = "dark", Label = "Tối", LabelEn = "Dark",
        Header = C(0x11, 0x18, 0x27), HeaderHover = C(0x1F, 0x29, 0x37), HeaderBorder = C(0x33, 0x41, 0x55),
        Bg = C(0x18, 0x20, 0x30), Surface = C(0x1E, 0x29, 0x3B), SurfaceAlt = C(0x27, 0x34, 0x49), Border = C(0x33, 0x41, 0x55),
        Ink = C(0xF1, 0xF5, 0xF9), Muted = C(0x94, 0xA3, 0xB8),
        Tab = C(0x33, 0x41, 0x55), TabActive = C(0x10, 0xB9, 0x81),
        Accent = C(0x10, 0xB9, 0x81), AccentHover = C(0x05, 0x96, 0x69),
        Field = C(0x0F, 0x17, 0x2A), FieldText = C(0xF8, 0xFA, 0xFC),
        Teal = C(0x14, 0xB8, 0xA6), Orange = C(0xF5, 0x9E, 0x0B), Blue = C(0x3B, 0x82, 0xF6), Danger = C(0xEF, 0x44, 0x44)
    };

    public static readonly Theme Green = new()
    {
        Id = "green", Label = "Xanh MOS", LabelEn = "MOS Green",
        Header = C(0x10, 0x7C, 0x41), HeaderHover = C(0x0C, 0x62, 0x33), HeaderBorder = C(0x0A, 0x52, 0x2B),
        Bg = C(0xF4, 0xF7, 0xF5), Surface = C(0xFF, 0xFF, 0xFF), SurfaceAlt = C(0xE8, 0xF1, 0xEC), Border = C(0xD1, 0xDF, 0xD7),
        Ink = C(0x11, 0x18, 0x27), Muted = C(0x4B, 0x55, 0x63),
        Tab = C(0xE2, 0xE8, 0xE4), TabActive = C(0x10, 0x7C, 0x41),
        Accent = C(0x10, 0x7C, 0x41), AccentHover = C(0x0C, 0x62, 0x33),
        Field = C(0xFF, 0xFF, 0xFF), FieldText = C(0x11, 0x18, 0x27),
        Teal = C(0x0D, 0x94, 0x88), Orange = C(0xD9, 0x77, 0x06), Blue = C(0x25, 0x63, 0xEB), Danger = C(0xDC, 0x26, 0x26)
    };

    public static readonly string[] Modes = { "auto", "light", "dark", "green" };

    public static Theme Current { get; private set; } = Resolve(ExamLibrary.GetTheme());

    public static string Mode => ExamLibrary.GetTheme();

    /// <summary>Chuyển sang chế độ màu kế tiếp: auto -> light -> dark -> green -> auto.</summary>
    public static string Cycle()
    {
        var i = Array.IndexOf(Modes, Mode);
        var next = Modes[(i + 1) % Modes.Length];
        ExamLibrary.SetTheme(next);
        Current = Resolve(next);
        return next;
    }

    public static string ModeLabel(string mode) => mode switch
    {
        "light" => L.P("Sáng", "Light"),
        "dark" => L.P("Tối", "Dark"),
        "green" => L.P("Xanh MOS", "MOS Green"),
        _ => L.P("Tự động", "Auto")
    };

    public static Theme Resolve(string mode) => mode switch
    {
        "light" => Light, "dark" => Dark, "green" => Green, _ => Detect()
    };

    static Theme Detect()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Office\16.0\Common");
            if (k?.GetValue("UI Theme") is int t)
            {
                if (t == 3 || t == 4) return Dark;
                if (t == 0) return Green;
                if (t == 5) return Light;
            }
            using var w = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (w?.GetValue("AppsUseLightTheme") is int a) return a == 0 ? Dark : Light;
        }
        catch { /* dùng mặc định */ }
        return Light;
    }

    /// <summary>Màu chữ dễ đọc trên nền back (tối trên nền sáng, trắng trên nền tối).</summary>
    public static Color TextOn(Color back) =>
        0.299 * back.R + 0.587 * back.G + 0.114 * back.B > 150 ? C(0x0F, 0x17, 0x2A) : Color.White;
}
