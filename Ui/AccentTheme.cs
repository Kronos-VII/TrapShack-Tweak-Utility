using System.Windows;
using System.Windows.Media;

namespace TrapShack.Ui;

/// <summary>
/// Changes the accent colour of the whole app while it is running. Every accent-coloured thing in the app reads one of the
/// keys set here through DynamicResource, so a single call recolours buttons, switches, glows, borders and backgrounds at once.
/// </summary>
public static class AccentTheme
{
    /// <summary>The quick colours: each one clearly different from the next.</summary>
    public static readonly (string Name, string Hex)[] Swatches =
    {
        ("Red", Core.Settings.DefaultAccent), ("Orange", "#F97316"), ("Gold", "#F2B90F"), ("Green", "#22C55E"), ("Cyan", "#0EB5D6"),
        ("Blue", "#3B82F6"), ("Violet", "#8B5CF6"), ("Pink", "#EC4899"), ("Silver", "#B4B9C4"),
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
    static double Lum(Color c)
    {
        static double Linear(double channel)
        {
            double x = channel / 255;
            return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
    }

    // Maintain readable labels even with user-defined accents near black or white.
    static Color VisibleColor(Color accent, bool light, bool text = false, bool raised = false)
    {
        var target = light ? Colors.Black : Colors.White;
        for (int i = 0; i < 20; i++)
        {
            var candidate = Mix(target, accent, i / 20.0);
            if (light ? Lum(candidate) <= (text ? 0.095 : 0.19)
                      : Lum(candidate) >= (raised ? text ? 0.30 : 0.16 : text ? 0.25 : 0.14)) return candidate;
        }
        return target;
    }

    static Color Mix(Color over, Color under, double amount) => Color.FromRgb(
        (byte)(under.R + (over.R - under.R) * amount),
        (byte)(under.G + (over.G - under.G) * amount),
        (byte)(under.B + (over.B - under.B) * amount));

    /// <summary>
    /// A filled button and the words on it. White reads best on a colour, so an accent that is only a little too light for it
    /// is drawn a touch deeper on buttons. One far too light (gold, green) keeps its own colour with black words.
    /// </summary>
    internal static (Color Fill, Color Words) Button(Color c)
    {
        for (var depth = 0; depth <= 14; depth++)
            if (Mix(Colors.Black, c, depth / 100.0) is var fill && Lum(fill) <= 0.183) return (fill, Colors.White);   // 4.5 to 1
        return (c, Colors.Black);
    }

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
    public static Color Current { get; private set; } = (Color)ColorConverter.ConvertFromString(Core.Settings.DefaultAccent);

    public static void Apply(Color c)
    {
        Current = c;
        var res = Application.Current.Resources;
        var light = ThemeMode.IsLight;
        // Keep the picker and saved hex exact. Adjust the rendered shade only
        // when controls would disappear against the active theme.
        var raised = !light && Grounds.Raised(ThemeMode.Ground);
        c = VisibleColor(c, light, raised: raised);
        ThemeMode.ShadeGreys(res, c);
        // the lighter accent also has to read well on a row under the mouse, which is a step lighter than the page
        var hot = VisibleColor(light ? Mix(c, Colors.Black, 0.82) : Brighter(c), light, text: true, raised);
        var page = light ? ThemeMode.Map(Color.FromRgb(0x08, 0x08, 0x08)) : Grounds.Shade(Color.FromRgb(0x08, 0x08, 0x08), ThemeMode.Ground, c);

        Put(res, "AccentColor", c);
        Put(res, "AccentHotColor", hot);
        Brush(res, "AccentBrush", c);
        Brush(res, "AccentHotBrush", hot);
        // the terminal is dark in both themes, so its accent is always the bright version
        var terminal = VisibleColor(Lighten(Current, 0.28), light: false, text: true);
        Put(res, "TermAccentColor", terminal);
        Brush(res, "TermAccentBrush", terminal);
        Put(res, "TermDeepColor", Mix(c, Color.FromRgb(0x09, 0x09, 0x0C), 0.14));
        Brush(res, "AccentSoftBrush", Color.FromArgb(0x33, c.R, c.G, c.B));
        Brush(res, "AccentEdgeBrush", Color.FromArgb(0x66, c.R, c.G, c.B));
        // the deeper lower parts of the T.T.U letters: the same accent, darker
        Brush(res, "AccentDeepBrush", Mix(c, Colors.Black, 0.58));

        // Dark tints of the accent: page glow, selected rows, borders of popups and hovered cards.
        Put(res, "AccentGlowFadeColor", Color.FromArgb(0x00, c.R, c.G, c.B));
        Put(res, "AccentHazeColor", Color.FromArgb(light ? (byte)0x09 : (byte)0x0E, c.R, c.G, c.B));
        Put(res, "AccentHazeFadeColor", Color.FromArgb(0x00, c.R, c.G, c.B));
        Brush(res, "AccentPanelBorderBrush", Mix(c, page, 0.30));
        Brush(res, "AccentHoverBorderBrush", Mix(c, page, 0.45));

        // Text and ticks that sit ON the accent: white, unless the accent is so light that white would vanish.
        Brush(res, "OnAccentBrush", Lum(c) > 0.179 ? Colors.Black : Colors.White);

        // ---- shared surface and control palette
        static Color W(double a) => Color.FromArgb((byte)(a * 255), 0xFF, 0xFF, 0xFF);
        static Color K(double a) => Color.FromArgb((byte)(a * 255), 0x10, 0x10, 0x18);
        Color Acc(double a) => Color.FromArgb((byte)(a * 255), c.R, c.G, c.B);
        res["ShadowStrength"] = light ? 0.28 : 1.0;   // a grey page needs far less shadow than a black one
        // one solid surface and one hairline for every box, menu and list, so no two ever look like a different grey
        Color Rgb(byte r, byte g, byte b) => light ? Color.FromRgb(r, g, b) : Grounds.Shade(Color.FromRgb(r, g, b), ThemeMode.Ground, c);
        var surface = light ? Rgb(0xF3, 0xF3, 0xF5) : Rgb(0x13, 0x13, 0x16);
        var hover = light ? Rgb(0xFC, 0xFC, 0xFD) : Rgb(0x1F, 0x1F, 0x23);
        var edge = light ? K(0.12) : Rgb(0x30, 0x30, 0x35);
        Brush(res, "CardFillBrush", surface);
        // lit from above: a card, a setting's row, and whatever is chosen (a dark wash of the accent)
        Point top = new(0, 0), down = new(0, 1);
        Gradient(res, "DashboardSurfaceBrush", top, down, (light ? Rgb(0xFA, 0xFA, 0xFB) : Rgb(0x17, 0x17, 0x1A), 0), (light ? surface : Rgb(0x11, 0x11, 0x14), 1));
        Gradient(res, "RowFillBrush", top, down, (light ? Rgb(0xFA, 0xFA, 0xFB) : Rgb(0x1B, 0x1B, 0x1E), 0), (light ? surface : Rgb(0x16, 0x16, 0x19), 1));
        // whatever is chosen, on every page: a quiet wash of the accent with a thin edge, and a short bar of the full accent at its left
        var picked = (Fill: light ? Mix(c, surface, 0.11) : Mix(c, Rgb(0x1B, 0x18, 0x1C), 0.065), Edge: light ? Mix(c, surface, 0.42) : Mix(c, Rgb(0x31, 0x31, 0x3A), 0.26));
        Brush(res, "SelectedSurfaceBrush", picked.Fill);
        Brush(res, "SelectedEdgeBrush", picked.Edge);
        res["PickedFillBrush"] = Barred(c, picked.Fill, 2.6);
        res["HeadOpenFillBrush"] = Barred(c, light ? Rgb(0xEC, 0xEC, 0xEE) : Rgb(0x19, 0x19, 0x1C), 2.6);
        Brush(res, "ListFillBrush", light ? Rgb(0xE6, 0xE6, 0xE9) : Rgb(0x10, 0x10, 0x12));   // the rows of an open section, a step under its header
        Gradient(res, "ContextFillBrush", new Point(1, 0), new Point(0.25, 1), (light ? Mix(c, surface, 0.10) : Mix(c, Rgb(0x19, 0x19, 0x1C), 0.10), 0), (light ? surface : Rgb(0x19, 0x19, 0x1C), 0.75));
        Gradient(res, "RaisedFillBrush", top, down, (light ? Rgb(0xFA, 0xFA, 0xFB) : Rgb(0x1D, 0x1D, 0x21), 0), (light ? surface : Rgb(0x17, 0x17, 0x1A), 1));
        Gradient(res, "GearBodyBrush", top, down, (light ? Rgb(0xFF, 0xFF, 0xFF) : Rgb(0x2A, 0x2A, 0x2F), 0), (light ? Rgb(0xDE, 0xDE, 0xE2) : Rgb(0x10, 0x10, 0x13), 1));   // the drawings of a mouse, a controller and a headset
        Gradient(res, "HwEdgeBrush", top, down, (c, 0), (c, 0.6), (Mix(c, surface, 0.45), 1));
        Gradient(res, "HwGlowBrush", new Point(0, 0), new Point(1, 0), (Acc(light ? 0.08 : 0.11), 0), (Acc(0), 1));
        Brush(res, "ListCardFillBrush", light ? Rgb(0xF6, 0xF6, 0xF8) : Rgb(0x13, 0x13, 0x16));
        Brush(res, "QuietEdgeBrush", light ? K(0.09) : Rgb(0x25, 0x25, 0x29));
        Brush(res, "SoftTextBrush", light ? Rgb(0x3C, 0x3C, 0x46) : Rgb(0xCF, 0xCF, 0xD2));   // descriptions: a step quieter than a title
        Brush(res, "IconBrush", light ? Rgb(0x2C, 0x2C, 0x34) : Rgb(0xD6, 0xD6, 0xD8));
        Brush(res, "SoftAccentBrush", light ? hot : Mix(c, Colors.White, 0.5));
        // the lit tile glows in from its edges
        var lit = new RadialGradientBrush { RadiusX = 0.75, RadiusY = 0.8 };
        lit.GradientStops.Add(new GradientStop(Acc(0.07), 0));
        lit.GradientStops.Add(new GradientStop(Acc(0.12), 0.55));
        lit.GradientStops.Add(new GradientStop(Acc(0.42), 1));
        lit.Freeze();
        res["LitFillBrush"] = lit;
        Brush(res, "OptimizedEdgeBrush", Acc(0.6));
        Brush(res, "InsetFillBrush", light ? Rgb(0xEC, 0xEC, 0xEF) : Rgb(0x0D, 0x0D, 0x0F));
        Brush(res, "IconTileBrush", Mix(c, light ? surface : Rgb(0x12, 0x12, 0x12), light ? 0.09 : 0.115));
        Brush(res, "IconTileEdgeBrush", Mix(c, light ? surface : Rgb(0x12, 0x12, 0x12), light ? 0.24 : 0.24));
        Brush(res, "RecPillBrush", Mix(c, light ? surface : Rgb(0x12, 0x12, 0x12), light ? 0.14 : 0.20));
        Brush(res, "BarTrackBrush", light ? K(0.14) : Rgb(0x30, 0x30, 0x35));
        res["BackdropStrength"] = light ? 0.42 : 1.0;
        Brush(res, "CardEdgeBrush", edge);
        Brush(res, "CardHoverFillBrush", hover);
        Brush(res, "PopupFillBrush", light ? Rgb(0xF6, 0xF6, 0xF8) : Rgb(0x17, 0x17, 0x19));
        Brush(res, "PopupEdgeBrush", light ? K(0.14) : W(0.11));
        Color Line(double a) => light ? K(a * 1.3) : W(a);
        Gradient(res, "FadeRuleH", new Point(0, 0), new Point(1, 0), (Line(0), 0), (Line(0.075), 0.03), (Line(0.075), 0.97), (Line(0), 1));
        var button = Button(c);
        Brush(res, "PrimaryFillBrush", button.Fill);   // accent buttons and ticks: one flat accent
        Brush(res, "OnFillBrush", button.Words);
        Gradient(res, "AccentBarBrush", new Point(0, 0), new Point(1, 0), (Mix(c, Colors.Black, light ? 0.85 : 0.65), 0), (Brighter(c), 1));
        Brush(res, "PrimaryEdgeBrush", Colors.Transparent);
        Brush(res, "AccentPillBrush", Acc(0.13));
        Brush(res, "AccentPillEdgeBrush", Acc(0.23));

        // a section and the rows in it: one panel, a header that is a touch lighter when it is open, a fine line above every row
        Brush(res, "PanelFillBrush", light ? Rgb(0xE0, 0xE0, 0xE3) : Rgb(0x13, 0x13, 0x16));
        Gradient(res, "PanelHeadBrush", top, down, (light ? Rgb(0xEE, 0xEE, 0xF0) : Rgb(0x1D, 0x1D, 0x21), 0), (light ? Rgb(0xE9, 0xE9, 0xEB) : Rgb(0x18, 0x18, 0x1B), 1));
        Brush(res, "PanelHeadOpenBrush", light ? Rgb(0xEC, 0xEC, 0xEE) : Rgb(0x19, 0x19, 0x1C));
        Brush(res, "PanelHeadHoverBrush", light ? Rgb(0xF2, 0xF2, 0xF4) : Rgb(0x22, 0x22, 0x26));
        Brush(res, "PanelEdgeBrush", light ? Rgb(0xC4, 0xC4, 0xC8) : Rgb(0x2B, 0x2B, 0x30));
        Brush(res, "WindowEdgeBrush", light ? Rgb(0xA8, 0xA8, 0xAE) : Rgb(0x30, 0x30, 0x34));   // the line round the window itself
        Brush(res, "PanelEdgeOpenBrush", picked.Edge);
        Brush(res, "PanelEdgeHoverBrush", light ? Rgb(0xAB, 0xAB, 0xB1) : Rgb(0x42, 0x42, 0x48));
        Brush(res, "PanelLineBrush", light ? Rgb(0xCA, 0xCA, 0xCD) : Rgb(0x25, 0x25, 0x29));
        Brush(res, "PanelLightBrush", W(light ? 0.55 : 0.035));   // the light along the top inside edge
        Brush(res, "PanelTrackBrush", light ? Rgb(0xBC, 0xBC, 0xC0) : Rgb(0x2A, 0x2A, 0x2D));
        Brush(res, "PanelLevelBrush", light ? Rgb(0x72, 0x72, 0x7C) : Rgb(0x8E, 0x8E, 0x97));   // how much is on, while the section is closed
        Brush(res, "AboutBrush", light ? Rgb(0x4D, 0x4D, 0x56) : Rgb(0xB4, 0xB4, 0xBC));
        // its icon: grey while it is closed, the accent once it is open
        Brush(res, "HeadTileBrush", light ? Rgb(0xDE, 0xDE, 0xE1) : Rgb(0x25, 0x25, 0x29));
        Brush(res, "HeadIconBrush", light ? Rgb(0x2F, 0x2F, 0x34) : Rgb(0xD6, 0xD6, 0xDA));
        var warm = Mix(c, light ? Rgb(0xEC, 0xEC, 0xED) : Rgb(0x0E, 0x0C, 0x0E), light ? 0.137 : 0.11);
        Brush(res, "HeadTileOpenBrush", warm);
        // "Apply 2 recommended" in an open section
        Brush(res, "ActFillBrush", light ? warm : Mix(c, Rgb(0x0E, 0x0C, 0x0E), 0.13));
        Brush(res, "ActEdgeBrush", light ? Mix(c, Rgb(0xD2, 0xD0, 0xD7), 0.27) : Mix(c, Rgb(0x19, 0x1B, 0x20), 0.33));
        Brush(res, "ActInkBrush", light ? Mix(c, Colors.Black, 0.62) : Colors.White);
        // a page's own icon, and the tab that is open
        Brush(res, "PageTileBrush", light ? warm : Mix(c, Rgb(0x0E, 0x0C, 0x0E), 0.085));
        Brush(res, "PageTileEdgeBrush", light ? Mix(c, Rgb(0xDC, 0xDC, 0xE0), 0.24) : Mix(c, Rgb(0x12, 0x12, 0x14), 0.2));
        Brush(res, "TabEdgeBrush", light ? Rgb(0xC0, 0xC0, 0xC3) : Rgb(0x30, 0x30, 0x35));
        Brush(res, "TabIconBrush", light ? Rgb(0x3A, 0x3A, 0x41) : Rgb(0xC9, 0xC9, 0xCF));
        // a row: its icon is bright while the setting is on and dim while it is off. Only its switch has the accent
        Brush(res, "RowIconBrush", light ? Rgb(0x1E, 0x1E, 0x24) : Rgb(0xE6, 0xE6, 0xEA));
        Brush(res, "RowTileBrush", Colors.Transparent);
        Brush(res, "OffIconBrush", light ? Rgb(0x84, 0x84, 0x8D) : Rgb(0x7C, 0x7C, 0x85));
        Brush(res, "OffTileBrush", Colors.Transparent);
        Brush(res, "RowHoverBrush", light ? Rgb(0xEA, 0xEA, 0xEC) : Rgb(0x19, 0x19, 0x1C));
        Brush(res, "SwitchOffBrush", light ? Rgb(0xAC, 0xAC, 0xB2) : Rgb(0x37, 0x37, 0x3B));
        Brush(res, "SwitchKnobBrush", light ? Colors.White : Rgb(0xC4, 0xC4, 0xCC));
        Brush(res, "TickEdgeBrush", light ? Rgb(0x88, 0x88, 0x91) : Rgb(0x55, 0x55, 0x5C));
        Brush(res, "PageKeyBrush", light ? Rgb(0xEC, 0xEC, 0xED) : Rgb(0x1C, 0x1C, 0x1F));   // the buttons and pickers on a page
        Brush(res, "PageKeyEdgeBrush", light ? Rgb(0xB7, 0xB7, 0xBC) : Rgb(0x36, 0x36, 0x3B));
        Brush(res, "PageScrollBrush", light ? Rgb(0xA9, 0xA9, 0xAE) : Rgb(0x3A, 0x3A, 0x3E));
        Brush(res, "FilterOnBrush", light ? Rgb(0xBC, 0xBC, 0xC0) : Rgb(0x2A, 0x2A, 0x2D));

        Brush(res, "KeyFillBrush", surface);
        Brush(res, "KeyHoverFillBrush", hover);
        Brush(res, "KeyEdgeBrush", edge);
        Brush(res, "KeyOnEdgeBrush", Acc(0.55));
        Brush(res, "KeyWashBrush", Acc(0.08));
    }

    /// <summary>A fill with a thin bar of the accent along its left edge. The bar is as wide on every element, whatever that one's width.</summary>
    static LinearGradientBrush Barred(Color bar, Color fill, double width)
    {
        var g = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(width, 0) };
        foreach (var (col, off) in new[] { (bar, 0.0), (bar, 0.96), (fill, 1.0) }) g.GradientStops.Add(new GradientStop(col, off));
        g.Freeze();
        return g;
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
