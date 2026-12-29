using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace TrapShack.Ui;

/// <summary>
/// What a list shows while it loads: grey shapes of its rows, as high as the real ones and in the same panel, with a light
/// passing over them. The light only moves while the element is on screen.
/// </summary>
public sealed class Shimmer : FrameworkElement
{
    public int Rows { get; set; } = 5;
    /// <summary>More than one: cards beside each other instead of the rows of a panel.</summary>
    public int Columns { get; set; } = 1;
    public double RowHeight { get; set; } = 58.5;
    public double Gap { get; set; } = 12;
    public double MinItemWidth { get; set; } = 380;
    /// <summary>Closed sections, one under the other, instead of the rows of a panel.</summary>
    public bool Closed { get; set; }
    /// <summary>Only the lines, without a card around each row.</summary>
    public bool Bare { get; set; }

    static readonly DependencyProperty AtProperty = DependencyProperty.Register("At", typeof(double), typeof(Shimmer),
        new FrameworkPropertyMetadata(-0.4, FrameworkPropertyMetadataOptions.AffectsRender));

    public Shimmer()
    {
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible && SystemParameters.ClientAreaAnimation)
                BeginAnimation(AtProperty, new DoubleAnimation(-0.4, 1.4, TimeSpan.FromSeconds(1.5)) { RepeatBehavior = RepeatBehavior.Forever });
            else BeginAnimation(AtProperty, null);   // a hidden endless animation still costs frames
        };
    }

    protected override Size MeasureOverride(Size available) =>
        new(double.IsInfinity(available.Width) ? 400 : available.Width, InPanel ? Rows * RowHeight + 1 : Rows * RowHeight + (Rows - 1) * Gap + 10);

    bool InPanel => !Bare && !Closed && Columns == 1;

    /// <summary>The rows of one panel. Its tiles, words and switches are where the real ones will be.</summary>
    void DrawPanel(DrawingContext dc, double w, Brush light)
    {
        var joined = Pane.GetJoined(this);   // a strip above it is the top of the panel
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, ActualHeight)));
        dc.DrawRoundedRectangle((Brush)FindResource("PanelFillBrush"), new Pen((Brush)FindResource("PanelEdgeBrush"), 1),
            new Rect(0.5, joined ? -30 : 0.5, w - 1, joined ? ActualHeight + 29.5 : ActualHeight - 1), 13, 13);
        var line = (Brush)FindResource("PanelLineBrush");
        for (var r = 0; r < Rows; r++)
        {
            double y = r * RowHeight, mid = y + RowHeight / 2, room = Math.Max(60, w - 74.5 - 260);
            if (r > 0 || joined) dc.DrawRectangle(line, null, new Rect(1, y, w - 2, 1));
            dc.DrawRoundedRectangle(light, null, new Rect(21, mid - 18.8, 37.6, 37.6), 9, 9);
            dc.DrawRoundedRectangle(light, null, new Rect(75.5, mid - 14, room * (0.22 + r % 3 * 0.05), 11), 5.5, 5.5);
            dc.DrawRoundedRectangle(light, null, new Rect(75.5, mid + 5, room * (0.44 + r % 2 * 0.12), 9), 4.5, 4.5);
            dc.DrawRoundedRectangle(light, null, new Rect(w - 21 - 52, mid - 13, 52, 26), 13, 13);
        }
        dc.Pop();
    }

    /// <summary>The headers of sections, with everything where it will be.</summary>
    void DrawClosed(DrawingContext dc, double w, Brush light)
    {
        var fill = (Brush)FindResource("PanelFillBrush");
        var edge = new Pen((Brush)FindResource("PanelEdgeBrush"), 1);
        for (var r = 0; r < Rows; r++)
        {
            double y = r * (RowHeight + Gap), mid = y + RowHeight / 2;
            dc.DrawRoundedRectangle(fill, edge, new Rect(0.5, y + 0.5, w - 1, RowHeight - 1), 13, 13);
            dc.DrawRoundedRectangle(light, null, new Rect(17.9, mid - 22.6, 45.2, 45.2), 11, 11);
            dc.DrawRoundedRectangle(light, null, new Rect(80, mid - 15, 130 + r % 3 * 34, 12), 6, 6);
            dc.DrawRoundedRectangle(light, null, new Rect(80, mid + 5, 240 + r % 2 * 60, 9), 4.5, 4.5);
            if (w > 640) dc.DrawRoundedRectangle(light, null, new Rect(w - 60 - 92, mid - 5, 92, 10), 5, 5);
        }
    }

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
        if (InPanel) { DrawPanel(dc, w, light); return; }
        if (Closed) { DrawClosed(dc, w, light); return; }
        var card = (Brush)FindResource("PanelFillBrush");
        var edge = new Pen((Brush)FindResource("PanelEdgeBrush"), 1);

        var cols = Math.Max(1, Math.Min(Columns, (int)((w + Gap) / (MinItemWidth + Gap))));
        var cell = (w - (cols - 1) * Gap) / cols;
        var icon = Math.Min(38, RowHeight * (Bare ? 0.45 : 0.6));
        for (var r = 0; r < Rows; r++)
            for (var c = 0; c < cols; c++)
            {
                double x = c * (cell + Gap), y = r * (RowHeight + Gap), top = RowHeight > 200 ? y + 24 : y + (RowHeight - icon) / 2, pad = Bare ? 12 : 18;
                if (!Bare) dc.DrawRoundedRectangle(card, edge, new Rect(x + 0.5, y + 0.5, cell - 1, RowHeight - 1), 13, 13);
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
