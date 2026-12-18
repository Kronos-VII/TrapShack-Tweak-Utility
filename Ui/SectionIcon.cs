using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace TrapShack.Ui;

/// <summary>Draws the app's section symbols on a common 24-unit grid.</summary>
public sealed class SectionIcon : FrameworkElement
{
    const double IconGrid = 24;
    static readonly Typeface Fallback = new(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
        FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(nameof(Glyph), typeof(string),
        typeof(SectionIcon), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(SectionIcon),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public string Glyph { get => (string)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    protected override void OnRender(DrawingContext drawing)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0 || string.IsNullOrEmpty(Glyph)) return;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        if (Draw(drawing, Glyph, Foreground, center, size)) return;

        var text = new FormattedText(Glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            Fallback, size * 0.82, Foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        drawing.DrawText(text, new Point(center.X - text.WidthIncludingTrailingWhitespace / 2, center.Y - text.Height / 2));
    }

    internal static bool Draw(DrawingContext drawing, string glyph, Brush brush, Point center, double size)
    {
        if (!Symbols.TryGetValue(glyph, out var symbol)) return false;

        double scale = size / IconGrid;
        drawing.PushTransform(new MatrixTransform(scale, 0, 0, scale, center.X - size / 2, center.Y - size / 2));
        var pen = symbol.Solid ? null : new Pen(brush, 1.8)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        drawing.DrawGeometry(symbol.Solid ? brush : null, pen, symbol.Shape);
        drawing.Pop();
        return true;
    }

    static Dictionary<string, (Geometry Shape, bool Solid)> MakeSymbols()
    {
        var icons = new Dictionary<string, (Geometry, bool)>(StringComparer.Ordinal);
        void Add(string glyphs, string figures, bool solid = false)
        {
            var geometry = Geometry.Parse(figures);
            geometry.Freeze();
            foreach (char glyph in glyphs) icons.Add(glyph.ToString(), (geometry, solid));
        }

        Add("\uE80F", "M2 11 L12 2 22 11 M5 9 V21 H10 V15 H14 V21 H19 V9");
        Add("\uE945", "M13 1 L3 14 H10 L8 23 21 9 H14 L16 1 Z", true);
        Add("\uE74D", "M3 6 H21 M5 6 L6 21 H18 L19 6 M8 6 V3 H16 V6 M10 9 V18 M14 9 V18");
        Add("\uE90F", "M2 8 L12 3 22 8 12 13 Z M2 12 L12 17 22 12 M2 16 L12 21 22 16");
        Add("\uE950", "M6 6 H18 V18 H6 Z M9 9 H15 V15 H9 Z M8 3 V6 M12 3 V6 M16 3 V6 M8 18 V21 M12 18 V21 M16 18 V21 M3 8 H6 M3 12 H6 M3 16 H6 M18 8 H21 M18 12 H21 M18 16 H21");
        Add("\uE9CA", "M9 14 V5 A3 3 0 0 1 15 5 V14 A5 5 0 1 1 9 14 Z M12 8 V17 M12 17 A1 1 0 1 1 11.99 17 Z");
        Add("\uE7FC", "M7 6 H17 Q20 6 21 11 L22 15 Q23 20 19 19 L15 15 H9 L5 19 Q1 20 2 15 L3 11 Q4 6 7 6 Z M5 11 H11 M8 8 V14 M16 10 H16.2 M19 12 H19.2");
        Add("\uE72E\uE77B\uEA18", "M6 10 V7 A6 6 0 0 1 18 7 V10 M4 10 H20 V22 H4 Z M12 14 V18");
        Add("\uE7F4\uE770", "M2 4 H22 V17 H2 Z M12 17 V21 M7 21 H17");
        Add("\uE8B7\uEC50", "M2 6 H9 L12 9 H22 V20 H2 Z");
        Add("\uE701\uE839", "M2 8 Q12 -1 22 8 M5 12 Q12 6 19 12 M8 16 Q12 13 16 16 M12 20 H12.2");
        Add("\uE8FD", "M8 5 H22 M8 12 H22 M8 19 H22 M3 5 H3.2 M3 12 H3.2 M3 19 H3.2");
        Add("\uE9D9", "M3 14 H6 V21 H3 Z M10 9 H13 V21 H10 Z M17 3 H20 V21 H17 Z", true);
        Add("\uE9D5", "M22 12 A10 10 0 1 1 2 12 A10 10 0 0 1 22 12 Z M7 12 L10 15 17 8");
        Add("\uE777\uE895", "M4 8 A9 9 0 1 1 4 16 M4 3 V8 H9");
        Add("\uE81C", "M3 8 A10 10 0 1 1 3 17 M3 3 V8 H8 M12 6 V12 L16 14");
        Add("\uE7E8", "M12 2 V12 M7 5 A9 9 0 1 0 17 5");
        Add("\uE962", "M6 8 A6 6 0 0 1 18 8 V16 A6 6 0 0 1 6 16 Z M6 10 H18 M12 3 V8");
        Add("\uE71D\uE771\uE7C4\uE774\uE7B8", "M3 3 H10 V10 H3 Z M14 3 H21 V10 H14 Z M3 14 H10 V21 H3 Z M14 14 H21 V21 H14 Z");
        Add("\uE721", "M15 10 A6 6 0 1 1 3 10 A6 6 0 1 1 15 10 M14 14 L21 21");
        Add("\uE964", "M2 6 H22 V17 H2 Z M6 8 V14 M10 8 V14 M14 8 V14 M18 8 V14 M6 18 V20 M10 18 V20 M14 18 V20 M18 18 V20");
        Add("\uEDA2", "M6 4 H18 L22 14 V20 H2 V14 Z M2 14 H22 M16 17 H19");
        Add("\uE75B", "M2 4 H22 V20 H2 Z M2 15 H22 M5 17.5 H7 M10 17.5 H12 M17 17.5 H19");
        Add("\uE794", "M12 2 Q12 10 20 10 Q12 10 12 18 Q12 10 4 10 Q12 10 12 2 Z M20 15 Q20 19 24 19 Q20 19 20 23 Q20 19 16 19 Q20 19 20 15 Z");
        Add("\uE7E7\uEA8F", "M19 16 H5 L7 13 V8 A5 5 0 0 1 17 8 V13 Z M10 20 Q12 23 14 20");
        Add("\uE767", "M3 9 H7 L12 4 V20 L7 15 H3 Z M16 8 Q21 12 16 16 M19 5 Q26 12 19 19");
        Add("\uE713", "M10 2 H14 L15 5 18 6 21 5 23 9 21 11 V13 L23 15 21 19 18 18 15 19 14 22 H10 L9 19 6 18 3 19 1 15 3 13 V11 L1 9 3 5 6 6 9 5 Z M15 12 A3 3 0 1 1 9 12 A3 3 0 0 1 15 12 Z");
        Add("cleanup", "M20 3 L12 13 M8 9 L16 17 M10 11 L3 17 9 22 15 15 M6 15 L10 19");
        return icons;
    }

    static readonly Dictionary<string, (Geometry Shape, bool Solid)> Symbols = MakeSymbols();
}
