using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TrapShack.Ui;

/// <summary>
/// What a list shows when there is nothing in it, or while it loads: an icon and one line, in the same card style on
/// every page.
/// </summary>
public sealed class EmptyNote : Border
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(EmptyNote),
        new PropertyMetadata("", (d, e) => ((EmptyNote)d)._text.Text = (string)e.NewValue));
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(nameof(Glyph), typeof(string), typeof(EmptyNote),
        new PropertyMetadata("", (d, e) => ((EmptyNote)d)._glyph.Text = (string)e.NewValue));

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public string Glyph { get => (string)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }

    readonly TextBlock _text = new() { FontSize = 14, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
    readonly TextBlock _glyph = new() { FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

    public EmptyNote()
    {
        CornerRadius = new CornerRadius(22);
        BorderThickness = new Thickness(1);
        Padding = new Thickness(24, 34, 24, 34);
        Margin = new Thickness(0, 4, 0, 10);
        SetResourceReference(BackgroundProperty, "CardFillBrush");
        SetResourceReference(BorderBrushProperty, "CardEdgeBrush");

        var pill = new Border
        {
            Width = 52, Height = 52, CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center, Child = _glyph,
        };
        pill.SetResourceReference(BackgroundProperty, "AccentPillBrush");
        pill.SetResourceReference(BorderBrushProperty, "AccentPillEdgeBrush");
        _glyph.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        _glyph.SetResourceReference(TextBlock.ForegroundProperty, "AccentHotBrush");
        _text.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        Child = new StackPanel { Children = { pill, _text } };
    }
}

/// <summary>The last minute of readings as a line, drawn at the size it has on screen so the line is never stretched.</summary>
public sealed class HistoryGraph : FrameworkElement
{
    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(nameof(Points), typeof(PointCollection), typeof(HistoryGraph),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(nameof(Stroke), typeof(Brush), typeof(HistoryGraph),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Each point from 0 to 1 across and down; 0,0 is the top left.</summary>
    public PointCollection? Points { get => (PointCollection?)GetValue(PointsProperty); set => SetValue(PointsProperty, value); }
    public Brush? Stroke { get => (Brush?)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        if (Points is not { Count: > 1 } points || ActualWidth < 1 || ActualHeight < 6) return;
        double w = ActualWidth, h = ActualHeight;
        // a little room at the top and bottom, so a line at either end isn't cut in half
        var at = points.Select(p => new Point(p.X * w, 2 + p.Y * (h - 4))).ToList();

        var area = new StreamGeometry();
        using (var c = area.Open())
        {
            c.BeginFigure(new Point(at[0].X, h), true, true);
            c.LineTo(at[0], false, false);
            Curve(c);
            c.LineTo(new Point(at[^1].X, h), true, false);
        }
        area.Freeze();
        var line = new StreamGeometry();
        using (var c = line.Open())
        {
            c.BeginFigure(at[0], false, false);
            Curve(c);
        }
        line.Freeze();

        // a smooth curve through every reading, like the graphs on Home
        void Curve(StreamGeometryContext c)
        {
            for (var i = 0; i < at.Count - 1; i++)
            {
                Point p0 = at[Math.Max(0, i - 1)], p1 = at[i], p2 = at[i + 1], p3 = at[Math.Min(at.Count - 1, i + 2)];
                c.BezierTo(p1 + (p2 - p0) / 6, p2 - (p3 - p1) / 6, p2, true, true);
            }
        }

        var col = (Stroke as SolidColorBrush)?.Color ?? Colors.Gray;
        var fill = new LinearGradientBrush(Color.FromArgb(0x60, col.R, col.G, col.B), Color.FromArgb(0, col.R, col.G, col.B), 90);
        fill.Freeze();
        dc.DrawGeometry(fill, null, area);
        dc.DrawGeometry(null, new Pen(Stroke, 1.8) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, line);
    }
}
