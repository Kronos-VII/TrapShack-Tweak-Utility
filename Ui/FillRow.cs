using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TrapShack.Ui;

/// <summary>
/// A row where every child is exactly as wide as it needs. Used for the keys in the top bar.
/// </summary>
public sealed class FillRow : Panel
{
    protected override Size MeasureOverride(Size available)
    {
        double w = 0, h = 0;
        foreach (UIElement c in InternalChildren)
        {
            c.Measure(new Size(double.PositiveInfinity, available.Height));
            w += c.DesiredSize.Width;
            h = Math.Max(h, c.DesiredSize.Height);
        }
        return new Size(double.IsInfinity(available.Width) ? w : Math.Max(w, available.Width), h);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var shown = InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToList();
        double x = 0;
        foreach (var c in shown)
        {
            var w = c.DesiredSize.Width;
            c.Arrange(new Rect(x, 0, w, final.Height));
            x += w;
        }
        return final;
    }
}
