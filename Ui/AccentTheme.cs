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
        var page = light ? ThemeMode.Map(Color.FromRgb(0x05, 0x05, 0x07)) : Color.FromRgb(0x05, 0x05, 0x07);

        Put(res, "AccentColor", c);
        Put(res, "AccentHotColor", hot);
        Brush(res, "AccentBrush", c);
        Brush(res, "AccentHotBrush", hot);
        // the terminal is dark in both themes, so its accent is always the bright version
        Put(res, "TermAccentColor", Lighten(c, 0.28));
        Brush(res, "TermAccentBrush", Lighten(c, 0.28));
        Put(res, "TermDeepColor", Mix(c, Color.FromRgb(0x09, 0x09, 0x0C), 0.14));
        Brush(res, "AccentSoftBrush", Color.FromArgb(0x33, c.R, c.G, c.B));
        Brush(res, "AccentEdgeBrush", Color.FromArgb(0x66, c.R, c.G, c.B));

        // Dark tints of the accent: page glow, selected rows, borders of popups and hovered cards.
        Put(res, "AccentGlowFadeColor", Color.FromArgb(0x00, c.R, c.G, c.B));
        Put(res, "AccentHazeColor", Color.FromArgb(light ? (byte)0x0B : (byte)0x16, c.R, c.G, c.B));
        Put(res, "AccentHazeFadeColor", Color.FromArgb(0x00, c.R, c.G, c.B));
        Brush(res, "AccentPanelBorderBrush", Mix(c, page, 0.30));
        Brush(res, "AccentHoverBorderBrush", Mix(c, page, 0.45));

        // Text and ticks that sit ON the accent: white, unless the accent is so light that white would vanish.
        Brush(res, "OnAccentBrush", Lum(c) > 0.62 ? Color.FromRgb(0x10, 0x10, 0x14) : Colors.White);

        // ---- the glass finish: lit edges, see-through surfaces, glossy accent buttons and bars
        static Color W(double a) => Color.FromArgb((byte)(a * 255), 0xFF, 0xFF, 0xFF);
        static Color K(double a) => Color.FromArgb((byte)(a * 255), 0x10, 0x10, 0x18);
        Color Acc(double a) => Color.FromArgb((byte)(a * 255), c.R, c.G, c.B);
        res["ShadowStrength"] = light ? 0.28 : 1.0;   // a grey page needs far less shadow than a black one
        // the light falls from the top left; the far corner picks up the accent
        Point from = new(0, 0), to = new(1, 1);
        if (light)
        {
            Gradient(res, "GlassFillBrush", from, to, (W(0.80), 0), (W(0.52), 0.32), (W(0.44), 0.62), (Acc(0.26), 1));
            Gradient(res, "GlassEdgeBrush", from, to, (W(0.95), 0), (K(0.10), 0.4), (K(0.09), 0.66), (Acc(0.45), 1));
            Gradient(res, "CardFillBrush", from, to, (W(0.74), 0), (W(0.52), 0.45), (W(0.46), 1));
            Gradient(res, "CardEdgeBrush", from, to, (W(0.95), 0), (K(0.11), 0.5), (Acc(0.38), 1));
            Gradient(res, "CardHoverFillBrush", from, to, (W(0.92), 0), (W(0.72), 0.5), (W(0.62), 1));
            Gradient(res, "PopupFillBrush", new Point(0, 0), new Point(0, 1), (Color.FromRgb(0xF1, 0xF1, 0xF3), 0), (Color.FromRgb(0xE6, 0xE6, 0xEA), 1));
        }
        else
        {
            Gradient(res, "GlassFillBrush", from, to, (W(0.26), 0), (W(0.08), 0.32), (W(0.04), 0.62), (Acc(0.46), 1));
            Gradient(res, "GlassEdgeBrush", from, to, (W(0.30), 0), (W(0.09), 0.4), (W(0.07), 0.66), (Acc(0.40), 1));
            Gradient(res, "CardFillBrush", from, to, (W(0.125), 0), (W(0.066), 0.35), (W(0.042), 0.7), (Acc(0.11), 1));
            Gradient(res, "CardEdgeBrush", from, to, (W(0.22), 0), (W(0.07), 0.5), (Acc(0.35), 1));
            Gradient(res, "CardHoverFillBrush", from, to, (W(0.17), 0), (W(0.10), 0.4), (W(0.075), 0.7), (Acc(0.17), 1));
            Gradient(res, "PopupFillBrush", new Point(0, 0), new Point(0, 1), (Color.FromRgb(0x1C, 0x1C, 0x21), 0), (Color.FromRgb(0x11, 0x11, 0x15), 1));
        }
        Color Line(double a) => light ? K(a * 1.3) : W(a);
        Gradient(res, "FadeRuleV", new Point(0, 0), new Point(0, 1), (Line(0), 0), (Line(0.12), 0.5), (Line(0), 1));
        Gradient(res, "FadeRuleH", new Point(0, 0), new Point(1, 0), (Line(0), 0), (Line(0.12), 0.5), (Line(0), 1));
        Gradient(res, "PrimaryFillBrush", new Point(0, 0), new Point(0, 1), (Brighter(c), 0), (Mix(c, Colors.Black, 0.92), 0.55), (Mix(c, Colors.Black, 0.80), 1));
        Gradient(res, "AccentBarBrush", new Point(0, 0), new Point(1, 0), (Mix(c, Colors.Black, light ? 0.85 : 0.65), 0), (Brighter(c), 1));
        Brush(res, "PrimaryEdgeBrush", W(0.22));
        Brush(res, "AccentPillBrush", Acc(0.12));
        Brush(res, "AccentPillEdgeBrush", Acc(0.23));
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
