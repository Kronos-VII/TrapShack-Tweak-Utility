using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace TrapShack.Ui;

/// <summary>
/// What a list shows while it loads: soft empty cards with a light passing over them. The light only moves while the
/// element is on screen and the animated effects are on.
/// </summary>
public sealed class Shimmer : FrameworkElement
{
    public int Rows { get; set; } = 5;
    public int Columns { get; set; } = 2;
    public double RowHeight { get; set; } = 72;
    public double Gap { get; set; } = 12;
    public double MinItemWidth { get; set; } = 380;
    /// <summary>Only the lines, without a card around each row.</summary>
    public bool Bare { get; set; }

    static readonly DependencyProperty AtProperty = DependencyProperty.Register("At", typeof(double), typeof(Shimmer),
        new FrameworkPropertyMetadata(-0.4, FrameworkPropertyMetadataOptions.AffectsRender));

    public Shimmer()
    {
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible && Fx.On)
                BeginAnimation(AtProperty, new DoubleAnimation(-0.4, 1.4, TimeSpan.FromSeconds(1.5)) { RepeatBehavior = RepeatBehavior.Forever });
            else BeginAnimation(AtProperty, null);   // a hidden endless animation still costs frames
        };
    }

    protected override Size MeasureOverride(Size available) =>
        new(double.IsInfinity(available.Width) ? 400 : available.Width, Rows * RowHeight + (Rows - 1) * Gap + 10);

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        if (w < 40) return;
        var soft = ((SolidColorBrush)FindResource("Ink_0DFFFFFF")).Color;
        var lit = ((SolidColorBrush)FindResource("Ink_33FFFFFF")).Color;
        var at = (double)GetValue(AtProperty) * w;
        var light = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(at - 180, 0), EndPoint = new Point(at + 180, 60) };
        light.GradientStops.Add(new GradientStop(soft, 0));
        light.GradientStops.Add(new GradientStop(lit, 0.5));
        light.GradientStops.Add(new GradientStop(soft, 1));
        light.Freeze();
        var card = (Brush)FindResource("CardFillBrush");
        var edge = new Pen((Brush)FindResource("CardEdgeBrush"), 1);

        var cols = Math.Max(1, Math.Min(Columns, (int)((w + Gap) / (MinItemWidth + Gap))));
        var cell = (w - (cols - 1) * Gap) / cols;
        var icon = Math.Min(38, RowHeight * (Bare ? 0.45 : 0.6));
        for (var r = 0; r < Rows; r++)
            for (var c = 0; c < cols; c++)
            {
                double x = c * (cell + Gap), y = r * (RowHeight + Gap), top = RowHeight > 200 ? y + 24 : y + (RowHeight - icon) / 2, pad = Bare ? 12 : 18;
                if (!Bare) dc.DrawRoundedRectangle(card, edge, new Rect(x + 0.5, y + 0.5, cell - 1, RowHeight - 1), 20, 20);
                dc.DrawRoundedRectangle(light, null, new Rect(x + pad, top, icon, icon), icon * 0.32, icon * 0.32);
                var left = x + pad + icon + 14;
                var room = Math.Max(10, x + cell - left - pad);
                if (Bare) { dc.DrawRoundedRectangle(light, null, new Rect(left, y + RowHeight / 2 - 5, room * (0.5 + r % 3 * 0.14), 10), 5, 5); continue; }
                dc.DrawRoundedRectangle(light, null, new Rect(left, top + icon / 2 - 14, room * (0.34 + (r + c) % 3 * 0.08), 11), 5.5, 5.5);
                dc.DrawRoundedRectangle(light, null, new Rect(left, top + icon / 2 + 5, room * (0.58 + (r + c) % 2 * 0.12), 9), 4.5, 4.5);
                if (RowHeight <= 200) continue;
                // a tall card: the big figure and the graph
                dc.DrawRoundedRectangle(light, null, new Rect(x + pad, top + icon + 28, cell * 0.36, 44), 14, 14);
                dc.DrawRoundedRectangle(light, null, new Rect(x + pad, top + icon + 100, cell - pad * 2, RowHeight - icon - 160), 16, 16);
            }
    }
}
