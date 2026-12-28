using System.Windows;
using System.Windows.Media;

namespace TrapShack.Ui;

/// <summary>
/// The backgrounds of the dark look. Near black is how the app was drawn; the others shift its dark greys (page, cards, menus, edges)
/// and leave text, icons and the accent alone, so everything keeps its place in front of the page.
/// </summary>
public static class Grounds
{
    public const string NearBlack = "", Black = "black", Charcoal = "charcoal", Tint = "tint";

    /// <summary>What is saved, what it is called, and the word for it under the Appearance tab.</summary>
    public static readonly (string Key, string Name, string Short)[] All =
        { (NearBlack, "Near black", "Dark"), (Black, "Pure black", "Black"), (Charcoal, "Charcoal", "Charcoal"), (Tint, "Accent tint", "Tinted") };

    /// <summary>A name from an edited or newer settings file means the normal look.</summary>
    public static string Known(string? key) => All.Any(g => g.Key == key) ? key! : NearBlack;

    /// <summary>These two are lighter than the page was drawn for, so quiet text is lifted a little on them.</summary>
    public static bool Raised(string ground) => ground is Charcoal or Tint;

    /// <summary>One of the app's dark greys on this background. Text, icons and real colours come back as they are.</summary>
    public static Color Shade(Color c, string ground, Color accent)
    {
        int max = Math.Max(c.R, Math.Max(c.G, c.B)), min = Math.Min(c.R, Math.Min(c.G, c.B));
        if (ground == NearBlack || max > 0x60 || max - min > 0x14) return c;
        Color Each(Func<double, double> f) => Color.FromArgb(c.A, B(f(c.R)), B(f(c.G)), B(f(c.B)));
        return ground switch
        {
            // the page goes to 0, cards stay a step above it, and from 32 up nothing changes
            Black => Each(v => v <= 8 ? 0 : v >= 32 ? v : v - 8 * (32 - v) / 24),
            Charcoal => Each(v => v + 15 * Math.Max(0, 1 - v / 110)),
            Tint => Color.FromArgb(c.A, B(c.R + accent.R * 0.055), B(c.G + accent.G * 0.055), B(c.B + accent.B * 0.055)),
            _ => c,
        };
        static byte B(double v) => (byte)Math.Round(Math.Clamp(v, 0, 255));
    }
}

/// <summary>A small drawing of the app on one background, for the choices in Settings.</summary>
public sealed class GroundPreview : FrameworkElement
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(string), typeof(GroundPreview),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(nameof(Accent), typeof(Color), typeof(GroundPreview),
        new FrameworkPropertyMetadata(Colors.Red, FrameworkPropertyMetadataOptions.AffectsRender));
    public string Kind { get => (string)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public Color Accent { get => (Color)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }

    public GroundPreview() => SetResourceReference(AccentProperty, "AccentColor");

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 40 || h < 30) return;
        Brush Grey(byte v) => new SolidColorBrush(Grounds.Shade(Color.FromRgb(v, v, v), Kind ?? "", Accent));
        var edge = new Pen(Grey(0x2A), 1);
        dc.DrawRoundedRectangle(Grey(0x08), edge, new Rect(0.5, 0.5, w - 1, h - 1), 6, 6);
        // two rows as they look on a page: an icon, a line of text and a switch
        var row = (h - 24) / 2;
        for (var i = 0; i < 2; i++)
        {
            var y = 8 + i * (row + 8);
            dc.DrawRoundedRectangle(Grey(0x18), edge, new Rect(8.5, y + 0.5, w - 17, row - 1), 4, 4);
            dc.DrawRoundedRectangle(new SolidColorBrush(Accent), null, new Rect(15, y + row / 2 - 4, 8, 8), 2, 2);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0xA4, 0xA4, 0xAD)), null, new Rect(30, y + row / 2 - 1.5, Math.Max(8, w * 0.4), 3), 1.5, 1.5);
            dc.DrawRoundedRectangle(i == 0 ? new SolidColorBrush(Accent) : Grey(0x30), null, new Rect(w - 32, y + row / 2 - 4, 16, 8), 4, 4);
        }
    }
}
