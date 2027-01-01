using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace TrapShack.Ui;

/// <summary>
/// The app's icons, drawn as bold shapes on one 24-unit grid so they stay sharp at any size and all have the same weight.
/// An icon is asked for by its icon-font code, or by a name for the few that have no code of their own ("chip", "broom").
/// One that isn't drawn here comes from the icon font, thickened to match.
/// </summary>
public sealed class SectionIcon : FrameworkElement
{
    const double Grid = 24;
    static readonly Typeface Fallback = new(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
        FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(nameof(Glyph), typeof(string),
        typeof(SectionIcon), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>The filled version of the icon, where it has one.</summary>
    public static readonly DependencyProperty SolidProperty = DependencyProperty.Register(nameof(Solid), typeof(bool),
        typeof(SectionIcon), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(SectionIcon),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public string Glyph { get => (string)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }
    public bool Solid { get => (bool)GetValue(SolidProperty); set => SetValue(SolidProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    public SectionIcon() => IsHitTestVisible = false;

    protected override void OnRender(DrawingContext drawing)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0 || string.IsNullOrEmpty(Glyph)) return;
        Draw(drawing, Glyph, Foreground, new Point(ActualWidth / 2, ActualHeight / 2), size, Solid);
    }

    /// <summary>A shape: what is drawn as a line, what is filled, and how thick the line is.</summary>
    sealed record Shape(Geometry? Line, Geometry? Fill, double Weight);

    internal static void Draw(DrawingContext drawing, string glyph, Brush brush, Point center, double size, bool solid = false)
    {
        if (!(solid && Filled.TryGetValue(glyph, out var shape)) && !Outlined.TryGetValue(glyph, out shape))
            Outlined[glyph] = shape = FromFont(glyph);
        var scale = size / Grid;
        drawing.PushTransform(new MatrixTransform(scale, 0, 0, scale, center.X - size / 2, center.Y - size / 2));
        if (shape.Line != null)
            drawing.DrawGeometry(null, new Pen(brush, shape.Weight) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, shape.Line);
        if (shape.Fill != null)
            drawing.DrawGeometry(brush, shape.Line == null && shape.Weight > 0 ? new Pen(brush, shape.Weight) : null, shape.Fill);
        drawing.Pop();
    }

    static Shape FromFont(string glyph)
    {
        var text = new FormattedText(glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Fallback, 19.5, Brushes.Black, 1);
        var shape = text.BuildGeometry(new Point(0, 0));
        var b = shape.Bounds;
        var placed = b.IsEmpty ? shape : Geometry.Combine(shape, Geometry.Empty, GeometryCombineMode.Union, new TranslateTransform(Grid / 2 - b.X - b.Width / 2, Grid / 2 - b.Y - b.Height / 2));
        placed.Freeze();
        return new Shape(null, placed, 0.55);
    }

    const string Pad = "M7.1,5.3 C8.3,5.3 8.6,6.3 9.8,6.3 H14.2 C15.4,6.3 15.7,5.3 16.9,5.3 C19,5.3 20.1,6.8 20.7,9.2 L22.3,15.7 C22.8,17.9 21.8,19.2 20.2,19.2 C18.4,19.2 17.6,17.3 16.7,16 C16.2,15.3 15.7,15 14.9,15 H9.1 C8.3,15 7.8,15.3 7.3,16 C6.4,17.3 5.6,19.2 3.8,19.2 C2.2,19.2 1.2,17.9 1.7,15.7 L3.3,9.2 C3.9,6.8 5,5.3 7.1,5.3 Z";
    const string PadCross = "M7.3,8.3 H8.7 V9.7 H10.1 V11.1 H8.7 V12.5 H7.3 V11.1 H5.9 V9.7 H7.3 Z";
    static readonly string PadDots = Dot(16.1, 8.7, 0.85) + Dot(16.1, 12.1, 0.85) + Dot(14.4, 10.4, 0.85) + Dot(17.8, 10.4, 0.85);
    const string Bolt = "M12.6,1.2 H18 L14.8,9 H20.6 L8,22.8 L10.6,13.2 H4 Z";
    const string ClockBack = "M4.6,7.2 A9,9 0 1 1 3,12.6 M12.2,7.2 V12.6 L15.6,14.6";
    const string ClockBackTip = "M2,3.2 L3.2,9.8 L9.4,7.4 Z";

    static string Dot(double x, double y, double r) => FormattableString.Invariant($"M{x - r},{y} A{r},{r} 0 1 1 {x + r},{y} A{r},{r} 0 1 1 {x - r},{y} Z ");

    /// <summary>A rounded box.</summary>
    static string Box(double x, double y, double w, double h, double r) => FormattableString.Invariant(
        $"M{x + r},{y} H{x + w - r} A{r},{r} 0 0 1 {x + w},{y + r} V{y + h - r} A{r},{r} 0 0 1 {x + w - r},{y + h} H{x + r} A{r},{r} 0 0 1 {x},{y + h - r} V{y + r} A{r},{r} 0 0 1 {x + r},{y} Z ");

    /// <summary>A four-pointed spark.</summary>
    static string Spark(double x, double y, double r) => FormattableString.Invariant(
        $"M{x},{y - r} Q{x + r * 0.14},{y - r * 0.14} {x + r},{y} Q{x + r * 0.14},{y + r * 0.14} {x},{y + r} Q{x - r * 0.14},{y + r * 0.14} {x - r},{y} Q{x - r * 0.14},{y - r * 0.14} {x},{y - r} Z ");

    /// <summary>A cogwheel's outline: eight teeth.</summary>
    static string Gear(double outer, double inner)
    {
        var at = new List<string>();
        for (var i = 0; i < 8; i++)
            foreach (var (off, r) in new[] { (-14.0, inner), (-9.5, outer), (9.5, outer), (14.0, inner) })
            {
                var a = (i * 45 + off) * Math.PI / 180;
                at.Add(FormattableString.Invariant($"{12 + r * Math.Sin(a):0.###},{12 - r * Math.Cos(a):0.###}"));
            }
        return "M" + string.Join(" L", at) + " Z ";
    }

    static string Pins()
    {
        var s = "";
        foreach (var at in new[] { 7.2, 10.4, 13.6, 16.8 })
            s += FormattableString.Invariant($"M{at},1.6 V4.4 M{at},19.6 V22.4 M1.6,{at} H4.4 M19.6,{at} H22.4 ");
        return s;
    }

    /// <summary>True for an icon that is drawn here, so no font is needed for it.</summary>
    internal static bool Draws(string glyph) => Outlined.TryGetValue(glyph, out var s) && (glyph.Length > 1 || s.Line != null) || Filled.ContainsKey(glyph);

    static readonly Dictionary<string, Shape> Outlined = new(StringComparer.Ordinal);
    static readonly Dictionary<string, Shape> Filled = new(StringComparer.Ordinal);

    static SectionIcon()
    {
        static Geometry? Make(string? data)
        {
            if (data == null) return null;
            var g = Geometry.Parse(data); g.Freeze(); return g;
        }
        void Line(string names, string? line, string? fill = null, double weight = 1.9)
        {
            var shape = new Shape(Make(line), Make(fill), line == null ? 0 : weight);
            foreach (var name in names.Split('|')) Outlined[name] = shape;
        }
        void Full(string names, string fill, string? line = null, double weight = 1.9)
        {
            var shape = new Shape(Make(line), Make(fill), line == null ? 0 : weight);
            foreach (var name in names.Split('|')) Filled[name] = shape;
        }

        Line("\uEC4A", "M4.6,18.6 A10,10 0 1 1 19.4,18.6 M12.9,12.6 L16.4,8.4", Dot(12, 13.8, 1.7));
        Line("\uE962", Box(6, 2.2, 12, 19.6, 6) + "M12,6.2 V10");
        Line("\uE80F", "M2.4,11.8 L12,2.8 L21.6,11.8 M5,9.6 V21 H9.6 V14.8 H14.4 V21 H19 V9.6");
        Line("\uE945", null, Bolt);
        Line("\uE74D", "M3.2,6 H20.8 M5.2,6 L6,21.4 H18 L18.8,6 M8.6,5.6 V2.6 H15.4 V5.6 M10,10 V17.4 M14,10 V17.4");
        Full("\uE74D", "F0 M4.6,7.6 H19.4 L18.4,21 Q18.2,22.6 16.6,22.6 H7.4 Q5.8,22.6 5.6,21 Z M8.6,10.4 L9,19.4 H15 L15.4,10.4 H13.2 V16.4 H10.8 V10.4 Z M2.6,3.6 H8.4 V1.4 H15.6 V3.6 H21.4 V6.2 H2.6 Z");
        Line("\uE90F", "M12,2 L21.8,7 L12,12 L2.2,7 Z M2.2,12 L12,17 L21.8,12 M2.2,16.8 L12,21.8 L21.8,16.8");
        Line("\uE950|chip", Box(5, 5, 14, 14, 1) + Pins(), weight: 1.9);
        Line("\uE9CA", "M9.2,13.6 V4.8 A2.8,2.8 0 0 1 14.8,4.8 V13.6 A5,5 0 1 1 9.2,13.6 Z M12,8.6 V16", Dot(12, 17.6, 2));
        Line("\uE7FC", Pad, PadCross + PadDots, 1.8);
        Full("\uE7FC", "F0 " + Pad + PadCross + PadDots, Pad, 0.6);
        Line("\uE72E", Box(4.4, 10.2, 15.2, 12, 1.6) + "M7.4,10 V6.8 A4.6,4.6 0 0 1 16.6,6.8 V10", Dot(12, 15, 1.5) + "M11.2,15.6 H12.8 L13.2,18.6 H10.8 Z");
        Full("\uE72E", "F0 " + Box(3.6, 9.6, 16.8, 12.8, 1.8) + Dot(12, 14.8, 1.8) + "M11.2,15.4 H12.8 L13.4,19.2 H10.6 Z", "M7.4,10 V6.8 A4.6,4.6 0 0 1 16.6,6.8 V10", 2.4);
        Line("\uE77B", "M16.2,7.4 A4.2,4.2 0 1 1 7.8,7.4 A4.2,4.2 0 1 1 16.2,7.4 M3.6,21.4 C3.6,16.6 7,14.6 12,14.6 C17,14.6 20.4,16.6 20.4,21.4 Z");
        Line("\uE7F4|\uE770|monitor", Box(2, 3.4, 20, 13.8, 1.4) + "M12,17.2 V20.8 M7.4,20.8 H16.6");
        Line("gpu", Box(1.8, 3.4, 20.4, 14, 1) + "M12,17.4 V20.8 M7.2,20.8 H16.8 M12,7.9 L14.5,10.4 L12,12.9 L9.5,10.4 Z M7.4,10.4 H9.2",
             Dot(16.6, 8.9, 0.65) + Dot(16.6, 11.9, 0.65) + Dot(18.6, 7.6, 0.65) + Dot(18.6, 10.4, 0.65) + Dot(18.6, 13.2, 0.65), 1.6);
        Line("\uE964|ram", Box(1.8, 4.6, 20.4, 11.8, 1) + "M3.6,16.4 V19.6 H20.4 V16.4 M6.8,8.4 V12.4 M10.3,8.4 V12.4 M13.8,8.4 V12.4 M17.3,8.4 V12.4 M8.6,19.4 V17.6 M12,19.4 V17.6 M15.4,19.4 V17.6", weight: 1.8);
        Line("\uEDA2|drive", "M6,4.2 H18 L22,13.2 V18.4 Q22,20 20.4,20 H3.6 Q2,20 2,18.4 V13.2 Z M2,13.2 H22", Dot(15.2, 16.6, 0.95) + Dot(18.4, 16.6, 0.95));
        Line("\uE965|board", Box(2, 2, 20, 20, 1.6) + Box(6, 6, 7, 7, 0.8) + "M17,6 V13 M6,17.6 H13 M17,17.6 H18", weight: 2);
        Line("wrench", "M14.4,6.4 A5.4,5.4 0 0 1 21.2,3.6 L17.8,7 L18.6,9.4 L21,10.2 L22,6.6 A5.4,5.4 0 0 1 14.8,13 L6.6,21.2 A2.3,2.3 0 0 1 3.2,17.8 L11.4,9.6 A5.4,5.4 0 0 1 14.4,6.4", weight: 1.9);
        Line("windows", null, "M1.5,4.4 L10.4,3 V11.4 H1.5 Z M11.6,2.8 L22.5,1.2 V11.4 H11.6 Z M1.5,12.6 H10.4 V21 L1.5,19.6 Z M11.6,12.6 H22.5 V22.8 L11.6,21.2 Z");
        Line("\uE8B7|\uEC50", "M2.2,19.4 V5.6 Q2.2,4.2 3.6,4.2 H8.6 L11.2,7 H20.4 Q21.8,7 21.8,8.4 V19.4 Q21.8,20.8 20.4,20.8 H3.6 Q2.2,20.8 2.2,19.4 Z M2.2,10.8 H21.8");
        Line("\uEA18|shield", "M12,2 C14.4,4 17.4,5 20.6,5.2 V11.4 C20.6,16.6 17.2,20.2 12,22.2 C6.8,20.2 3.4,16.6 3.4,11.4 V5.2 C6.6,5 9.6,4 12,2 Z M8,12 L11,15 L16.2,9.4", weight: 2);
        Line("\uE774|globe", "M21.8,12 A9.8,9.8 0 1 1 2.2,12 A9.8,9.8 0 0 1 21.8,12 Z M2.6,9 H21.4 M2.6,15 H21.4 M12,2.2 C7.4,7.4 7.4,16.6 12,21.8 C16.6,16.6 16.6,7.4 12,2.2 Z", weight: 1.8);
        Line("\uE701|\uE839", "M2,9.4 C7.6,3.8 16.4,3.8 22,9.4 M5.2,13 C9,9.4 15,9.4 18.8,13 M8.5,16.4 C10.5,14.6 13.5,14.6 15.5,16.4", Dot(12, 19.8, 1.7), 2.2);
        Line("\uE8FD|list", "M8.8,5 H21.4 M8.8,12 H21.4 M8.8,19 H21.4", Dot(3.6, 5, 1.8) + Dot(3.6, 12, 1.8) + Dot(3.6, 19, 1.8), 3);
        Line("\uE9D9|bars", null, Box(2.2, 14.4, 5, 7.6, 1.8) + Box(9.5, 8.6, 5, 13.4, 1.8) + Box(16.8, 2, 5, 20, 1.8));
        Line("\uE9D5", "M22,12 A10,10 0 1 1 2,12 A10,10 0 0 1 22,12 Z M7.2,12.4 L10.6,15.8 L16.8,8.8", weight: 2.2);
        // for "Recommended": a tick would say it is already done
        Line("pick", null, "M12,2 L14.9,8.6 L22,9.3 L16.6,14 L18.2,21 L12,17.3 L5.8,21 L7.4,14 L2,9.3 L9.1,8.6 Z");
        Line("off", "M21.4,12 A9.4,9.4 0 1 1 2.6,12 A9.4,9.4 0 0 1 21.4,12 Z M5.4,5.4 L18.6,18.6", weight: 2.2);
        Line("drop", "M12,2.8 C12,2.8 4.9,10.2 4.9,14.7 A7.1,7.1 0 0 0 19.1,14.7 C19.1,10.2 12,2.8 12,2.8 Z");
        Line("halves", "M12,3 A9,9 0 1 1 12,21 A9,9 0 1 1 12,3 Z", "M12,3 A9,9 0 0 1 12,21 Z");
        Line("\uE73E|tick", "M3.8,12.6 L9.4,18.2 L20.6,6.2", weight: 3.5);
        Line("\uE777|\uE895|\uE72C|update", "M4,9.6 A8.6,8.6 0 0 1 19,7.2 M20,14.4 A8.6,8.6 0 0 1 5,16.8 M19.6,2.8 V7.6 H14.8 M4.4,21.2 V16.4 H9.2", Dot(12, 12, 2), 2);
        Line("restart", "M3.6,10.6 A8.8,8.8 0 0 1 18.4,6 M20.4,13.4 A8.8,8.8 0 0 1 5.6,18", "M22,2.8 L21.4,10 L15,6.8 Z M2,21.2 L2.6,14 L9,17.2 Z", 2.7);
        Line("again", "M4.8,7.6 A8.8,8.8 0 1 1 3.2,12.8 M4.2,2.8 V8 H9.4");
        Line("\uE81C|history", ClockBack, ClockBackTip, 2.1);
        Line("\uE7E8", "M12,2.4 V11.6 M7,5.4 A8.8,8.8 0 1 0 17,5.4", weight: 2.2);
        Line("\uE962", Box(5.8, 1.8, 12.4, 20.4, 6.2) + "M5.8,10 H18.2 M12,5.4 V8");
        Line("\uE71D|start", null, "F0 " + Box(2, 2, 9, 9, 2) + Box(5.6, 5.6, 1.8, 1.8, 0.5) + Box(13, 2, 9, 9, 2) + Box(16.6, 5.6, 1.8, 1.8, 0.5) + Box(2, 13, 9, 9, 2) + Box(5.6, 16.6, 1.8, 1.8, 0.5) + Box(13, 13, 9, 9, 2) + Box(16.6, 16.6, 1.8, 1.8, 0.5));
        Line("\uE771|\uE7C4|\uE7B8|apps", Box(2.8, 2.8, 7, 7, 1) + Box(14.2, 2.8, 7, 7, 1) + Box(2.8, 14.2, 7, 7, 1) + Box(14.2, 14.2, 7, 7, 1), weight: 2.3);
        Line("\uE721", "M17,10 A7,7 0 1 1 3,10 A7,7 0 0 1 17,10 Z M15.2,15.2 L21.4,21.4", weight: 2);
        Line("\uE75B", Box(2, 4, 20, 16, 1.4) + "M2,15 H22 M5.4,17.5 H7 M9.4,17.5 H11", weight: 2);
        Line("\uE794|\uE945ai|sparks", null, Spark(9.6, 8, 7) + Spark(5.6, 18.6, 3.8) + Spark(17.4, 17.4, 5));
        Line("\uE7E7|\uEA8F", "M4.4,17.2 L6.6,14 V9 A5.4,5.4 0 0 1 17.4,9 V14 L19.6,17.2 Z M9.8,20.4 Q12,22.6 14.2,20.4");
        Line("\uE767", "M2.6,9 H6.8 L12,4.2 V19.8 L6.8,15 H2.6 Z M15.4,8.6 Q18.4,12 15.4,15.4 M18.4,5.6 Q23.4,12 18.4,18.4");
        Line("\uE713|gear", Gear(10.2, 7.8) + Dot(12, 12, 2.9), weight: 2.3);
        Full("\uE713|gear", "F0 " + Gear(11.2, 8.4) + Dot(12, 12, 5.2) + Dot(12, 12, 2.4));
        Line("rocket", null, "F0 M21.8,2.2 C15.8,1.8 11,4.2 8,9 L4,9.6 L1.8,13.4 L6.2,13.2 L10.8,17.8 L10.6,22.2 L14.4,20 L15,16 C19.8,13 22.2,8.2 21.8,2.2 Z "
             + Dot(15.6, 8.4, 2.1) + "M5.2,15.6 L8.4,18.8 C6.8,21 4.6,21.8 2.2,21.8 C2.2,19.4 3,17.2 5.2,15.6 Z");
        Line("broom|\uEA99", null, "M20.4,1.4 L22.6,3.2 L16.2,11 L14,9.2 Z M12.4,9.4 L17.4,13.6 L16.2,15.2 L11,10.8 Z M10,11.6 L15.4,16.2 L14.2,22.8 L11.8,21.8 L12.4,18.4 L9.8,20.8 L7.6,19.4 L9.6,16.2 L5.6,18 L1.4,14.6 C4.8,14.6 7.8,13.6 10,11.6 Z");
        Line("\uE946|info", "M21.4,12 A9.4,9.4 0 1 1 2.6,12 A9.4,9.4 0 0 1 21.4,12 Z M12,11 V16.6", Dot(12, 7.6, 1.2), 2);
        Line("\uE7BA|warn", "M12,3 L22,20.6 H2 Z M12,9.6 V14.6", Dot(12, 17.4, 1), 2);
        Line("eye", "M2.4,12 C5.2,7.4 8.4,5.4 12,5.4 C15.6,5.4 18.8,7.4 21.6,12 C18.8,16.6 15.6,18.6 12,18.6 C8.4,18.6 5.2,16.6 2.4,12 Z M15,12 A3,3 0 1 1 9,12 A3,3 0 0 1 15,12 Z", weight: 1.9);
        Line("help", "M21.4,12 A9.4,9.4 0 1 1 2.6,12 A9.4,9.4 0 0 1 21.4,12 Z M9.2,9.6 A2.8,2.8 0 1 1 13.4,12 Q12,12.8 12,14.2", Dot(12, 17.2, 1.1), 1.9);
        Line("bulb", "M8.8,16.6 C8.8,14.6 5.6,13 5.6,8.8 A6.4,6.4 0 0 1 18.4,8.8 C18.4,13 15.2,14.6 15.2,16.6 Z M9.2,19.6 H14.8 M10.4,22 H13.6", weight: 1.9);
        Line("play", "M6.4,3.6 L19.6,12 L6.4,20.4 Z", weight: 2);
        Line("down", "M12,3 V15.4 M6.8,10.4 L12,15.6 L17.2,10.4 M4,20.6 H20", weight: 2);
        Line("pane", Box(2, 3.4, 20, 17.2, 1.8) + "M9.6,3.4 V20.6 M5,8 H6.6 M5,12 H6.6 M5,16 H6.6", weight: 2);
        Line("box", Box(2.2, 3.4, 19.6, 5.4, 1.2) + "M4,8.8 V19.2 Q4,20.6 5.4,20.6 H18.6 Q20,20.6 20,19.2 V8.8 M9.4,12.8 H14.6", weight: 2);
        Line("more", null, Dot(4.6, 12, 2) + Dot(12, 12, 2) + Dot(19.4, 12, 2));
        Line("next", "M8.4,4 L16.4,12 L8.4,20", weight: 2);
        Line("\uE83F", Box(1.8, 6.6, 18, 10.8, 2.2) + "M22.2,10.2 V13.8", Box(4.8, 9.6, 8.6, 4.8, 0.8), 2);
        Line("\uE990", Box(1.8, 6.8, 20.4, 10.4, 2) + "M5.6,12 H12.6 M5,20 H19", Dot(18, 12, 1.4), 1.9);
        Line("\uE992", "M4.6,9 H8.8 L14,4.2 V19.8 L8.8,15 H4.6 Z M17.6,9 Q20,12 17.6,15");
        Line("undo", "M8.6,4 L3.6,9 L8.6,14 M3.8,9 H14.4 A5.6,5.6 0 0 1 14.4,20.2 H8", weight: 2.2);
    }
}
