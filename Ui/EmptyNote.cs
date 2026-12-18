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
        CornerRadius = new CornerRadius(12);
        BorderThickness = new Thickness(1);
        Padding = new Thickness(24, 34, 24, 34);
        Margin = new Thickness(0, 4, 0, 10);
        SetResourceReference(BackgroundProperty, "CardFillBrush");
        SetResourceReference(BorderBrushProperty, "CardEdgeBrush");

        var pill = new Border
        {
            Width = 52, Height = 52, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(0),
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

/// <summary>
/// The last minute of readings as a row of bars, each topped with the slanted cut of the T.T.U logo: the newest on the right at full
/// strength, older ones fading out to the left. Drawn at the size it has on screen, so nothing is stretched.
/// </summary>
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
        if (Points is not { Count: > 0 } points || ActualWidth < 1 || ActualHeight < 6) return;
        double w = ActualWidth, h = ActualHeight;
        // a fixed number of slots across, each showing the highest reading that falls in it, so the bars keep
        // their spacing however many readings there are so far; slots with no reading yet stay empty
        const int n = 40;
        var slot = new double?[n];
        foreach (var p in points)
        {
            int k = Math.Clamp((int)(p.X * n), 0, n - 1);
            slot[k] = slot[k] is double y ? Math.Min(y, p.Y) : p.Y;   // 0 is the top, so the smaller is the higher
        }
        double step = w / n, bw = Math.Max(2, step * 0.62), cut = bw * 0.84;   // the logo's slant across the top of each bar
        var col = (Stroke as SolidColorBrush)?.Color ?? Colors.Gray;
        for (int i = 0; i < n; i++)
        {
            if (slot[i] is not double py) continue;
            double x = i * step + (step - bw) / 2;
            double top = Math.Min(h - 3, 2 + cut + py * (h - 4 - cut));
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(x, h), true, true);
                c.LineTo(new Point(x + bw, h), false, false);
                c.LineTo(new Point(x + bw, top - cut), false, false);
                c.LineTo(new Point(x, top), false, false);
            }
            g.Freeze();
            byte alpha = (byte)(70 + 185 * Math.Pow((double)(i + 1) / n, 1.6));
            var b = new SolidColorBrush(Color.FromArgb(alpha, col.R, col.G, col.B));
            b.Freeze();
            dc.DrawGeometry(b, null, g);
        }
    }
}
