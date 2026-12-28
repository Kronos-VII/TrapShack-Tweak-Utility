using System.Windows;
using System.Windows.Controls;

namespace TrapShack.Ui;

/// <summary>Rows under one another. When there is more height than they need, each gets the same share of the rest, so cards side by side end level.</summary>
public sealed class SpreadPanel : Panel
{
    protected override Size MeasureOverride(Size space)
    {
        double width = 0, height = 0;
        foreach (UIElement e in InternalChildren)
        {
            e.Measure(new Size(space.Width, double.PositiveInfinity));
            width = Math.Max(width, e.DesiredSize.Width); height += e.DesiredSize.Height;
        }
        return new(double.IsInfinity(space.Width) ? width : Math.Min(width, space.Width), height);
    }

    protected override Size ArrangeOverride(Size space)
    {
        var need = InternalChildren.Cast<UIElement>().Sum(e => e.DesiredSize.Height);
        var more = InternalChildren.Count == 0 ? 0 : Math.Max(0, space.Height - need) / InternalChildren.Count;
        var y = 0.0;
        foreach (UIElement e in InternalChildren)
        {
            var h = e.DesiredSize.Height + more;
            e.Arrange(new Rect(0, y, space.Width, h));
            y += h;
        }
        return space;
    }
}
