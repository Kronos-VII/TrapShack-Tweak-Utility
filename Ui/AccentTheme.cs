using System.Windows;
using System.Windows.Media;

namespace TrapShack.Ui;

/// <summary>
/// Changes the accent colour of the whole app while it is running. Every accent-coloured thing in the app reads one of the
/// keys set here through DynamicResource, so a single call recolours buttons, switches, glows, borders and backgrounds at once.
/// </summary>
public static class AccentTheme
{
    public static readonly (string Name, string Hex)[] Swatches =
    {
        ("Red", "#D3121F"), ("Bright red", "#FF2A40"), ("Crimson", "#C8102E"), ("Orange", "#F97316"), ("Amber", "#F5A524"),
        ("Green", "#22C55E"), ("Teal", "#14B8A6"), ("Blue", "#3B82F6"), ("Violet", "#8B5CF6"), ("Pink", "#EC4899"),
    };

    public static bool TryParse(string? hex, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex)) return false;
        var h = hex.Trim();
        if (!h.StartsWith('#')) h = "#" + h;
        if (h.Length != 7 && h.Length != 4 && h.Length != 9) return false;
        try { color = (Color)ColorConverter.ConvertFromString(h); color.A = 255; return true; }
        catch { return false; }
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    // ------------------------------------------------------------------------------------------ HSV helpers
    public static Color FromHsv(double h, double s, double v)
    {
        h = ((h % 360) + 360) % 360; s = Math.Clamp(s, 0, 1); v = Math.Clamp(v, 0, 1);
        var c = v * s; var x = c * (1 - Math.Abs(h / 60 % 2 - 1)); var m = v - c;
        double r, g, b;
        if (h < 60) (r, g, b) = (c, x, 0);
        else if (h < 120) (r, g, b) = (x, c, 0);
        else if (h < 180) (r, g, b) = (0, c, x);
        else if (h < 240) (r, g, b) = (0, x, c);
        else if (h < 300) (r, g, b) = (x, 0, c);
        else (r, g, b) = (c, 0, x);
        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    public static (double H, double S, double V) ToHsv(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b)); var min = Math.Min(r, Math.Min(g, b)); var d = max - min;
        double h = 0;
        if (d > 0)
        {
            if (max == r) h = 60 * (((g - b) / d) % 6);
            else if (max == g) h = 60 * ((b - r) / d + 2);
            else h = 60 * ((r - g) / d + 4);
        }
        if (h < 0) h += 360;
        return (h, max == 0 ? 0 : d / max, max);
    }

    // ------------------------------------------------------------------------------------------ apply
    static double Lum(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;

    static Color Mix(Color over, Color under, double amount) => Color.FromRgb(
        (byte)(under.R + (over.R - under.R) * amount),
        (byte)(under.G + (over.G - under.G) * amount),
        (byte)(under.B + (over.B - under.B) * amount));

    static Color Lighten(Color c, double amount) => Mix(Colors.White, c, amount);

    /// <summary>
    /// The lighter accent used for text and icons: the same colour, just brighter. Lifting the lightness (rather than
    /// mixing in white) keeps a red red instead of turning it pink.
    /// </summary>
    static Color Brighter(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), l = (max + min) / 2, d = max - min;
        if (d < 0.0001) return Lighten(c, 0.28);   // greys: the old way
        double s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
        double h = max == r ? (g - b) / d + (g < b ? 6 : 0) : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        h /= 6;
        if (l < 0.70) l += (0.70 - l) * 0.45;
        double q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
        static double Hue(double p, double q, double t)
        {
            if (t < 0) t += 1; if (t > 1) t -= 1;
            if (t < 1.0 / 6) return p + (q - p) * 6 * t;
            if (t < 0.5) return q;
            if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
            return p;
        }
        byte B(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
        return Color.FromRgb(B(Hue(p, q, h + 1.0 / 3)), B(Hue(p, q, h)), B(Hue(p, q, h - 1.0 / 3)));
    }

    /// <summary>The accent last applied, so switching between the dark and light themes can redo the tints.</summary>
    public static Color Current { get; private set; } = Color.FromRgb(0xD3, 0x12, 0x1F);

    public static void Apply(Color c)
    {
        Current = c;
        var res = Application.Current.Resources;
        var light = ThemeMode.IsLight;
        // on the light theme, accent text is a shade darker so it stays readable on grey
        var hot = light ? Mix(c, Colors.Black, 0.82) : Brighter(c);
        var page = light ? ThemeMode.Map(Color.FromRgb(0x0B, 0x0B, 0x0E)) : Color.FromRgb(0x0B, 0x0B, 0x0E);
        var side = light ? ThemeMode.Map(Color.FromRgb(0x08, 0x08, 0x0A)) : Color.FromRgb(0x08, 0x08, 0x0A);
        var card = light ? ThemeMode.Map(Color.FromRgb(0x14, 0x14, 0x18)) : Color.FromRgb(0x14, 0x14, 0x18);

        Put(res, "AccentColor", c);
        Put(res, "AccentHotColor", hot);
        Brush(res, "AccentBrush", c);
        Brush(res, "AccentHotBrush", hot);
        // the terminal is dark in both themes, so its accent is always the bright version
        Put(res, "TermAccentColor", Lighten(c, 0.28));
        Brush(res, "TermAccentBrush", Lighten(c, 0.28));
        Brush(res, "AccentSoftBrush", Color.FromArgb(0x33, c.R, c.G, c.B));
        Brush(res, "AccentEdgeBrush", Color.FromArgb(0x66, c.R, c.G, c.B));

        // Dark tints of the accent: page glow, selected rows, borders of popups and hovered cards.
        Put(res, "AccentDeepColor", Mix(c, page, 0.07));
        Put(res, "AccentDeeperColor", Mix(c, page, 0.05));
        Put(res, "AccentGlowColor", Color.FromArgb(light ? (byte)0x0A : (byte)0x12, c.R, c.G, c.B));
        Put(res, "AccentGlowFadeColor", Color.FromArgb(0x00, c.R, c.G, c.B));
        Put(res, "AccentHazeColor", Color.FromArgb(light ? (byte)0x0B : (byte)0x16, c.R, c.G, c.B));
        Put(res, "AccentHazeFadeColor", Color.FromArgb(0x00, c.R, c.G, c.B));
        Brush(res, "AccentWashBrush", Mix(c, side, 0.12));
        Brush(res, "AccentCardWashBrush", Mix(c, card, 0.10));
        Brush(res, "AccentPanelBorderBrush", Mix(c, page, 0.30));
        Brush(res, "AccentHoverBorderBrush", Mix(c, page, 0.45));

        // Text and ticks that sit ON the accent: white, unless the accent is so light that white would vanish.
        Brush(res, "OnAccentBrush", Lum(c) > 0.62 ? Color.FromRgb(0x10, 0x10, 0x14) : Colors.White);

        res["LogoBrush"] = new LinearGradientBrush(hot, Mix(c, Colors.Black, 0.7), new Point(0, 0), new Point(1, 1));

        // ---- the modern finish: lit card edges, soft card surfaces, glossy buttons, accent pills, the active menu item
        var cardC = (res["CardBrush"] as SolidColorBrush)?.Color ?? card;
        var edgeC = (res["BorderBrushSoft"] as SolidColorBrush)?.Color ?? Color.FromRgb(0x24, 0x24, 0x2B);
        Gradient(res, "CardFillBrush", new Point(0, 0), new Point(0, 1),
            (light ? Mix(Colors.White, cardC, 0.35) : Mix(Colors.White, cardC, 0.025), 0),
            (light ? cardC : Mix(Colors.Black, cardC, 0.16), 1));
        // a thin border that glows faintly in the accent at the top-left and fades to the normal edge
        Gradient(res, "CardEdgeBrush", new Point(0, 0), new Point(0.7, 1),
            (Color.FromArgb(light ? (byte)0x70 : (byte)0x66, c.R, c.G, c.B), 0),
            (light ? edgeC : Mix(Colors.White, edgeC, 0.06), 0.38),
            (edgeC, 1));
        Gradient(res, "PrimaryFillBrush", new Point(0, 0), new Point(0, 1), (Lighten(c, 0.10), 0), (Mix(c, Colors.Black, 0.88), 1));
        Brush(res, "PrimaryEdgeBrush", Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
        Brush(res, "AccentPillBrush", Color.FromArgb(0x1F, c.R, c.G, c.B));
        Brush(res, "AccentPillEdgeBrush", Color.FromArgb(0x3A, c.R, c.G, c.B));
        Gradient(res, "NavActiveBrush", new Point(0, 0), new Point(1, 0),
            (Color.FromArgb(light ? (byte)0x30 : (byte)0x2A, c.R, c.G, c.B), 0), (Color.FromArgb(0x05, c.R, c.G, c.B), 1));
        Brush(res, "NavActiveEdgeBrush", Color.FromArgb(0x2E, c.R, c.G, c.B));
    }

    static void Gradient(ResourceDictionary res, string key, Point start, Point end, params (Color Color, double Offset)[] stops)
    {
        var g = new LinearGradientBrush { StartPoint = start, EndPoint = end };
        foreach (var (col, off) in stops) g.GradientStops.Add(new GradientStop(col, off));
        g.Freeze();
        res[key] = g;
    }

    static void Put(ResourceDictionary r, string key, Color c) => r[key] = c;
    static void Brush(ResourceDictionary r, string key, Color c) => r[key] = new SolidColorBrush(c);
}
