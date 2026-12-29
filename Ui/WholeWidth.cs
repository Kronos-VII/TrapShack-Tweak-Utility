using System.Windows;
using System.Windows.Controls;

namespace TrapShack.Ui;

/// <summary>
/// Keeps a page's list exactly as wide as its place. Rows with a fraction in their margins ask for one unit more than they are
/// given, so an open card stuck out one pixel past a closed one. Measured one unit narrower, that unit is there for them.
/// </summary>
public sealed class WholeWidth : Decorator
{
    static double Whole(double w) => double.IsInfinity(w) ? w : Math.Floor(w + 0.001);

    protected override Size MeasureOverride(Size room)
    {
        if (Child == null) return default;
        Child.Measure(new Size(Math.Max(0, Whole(room.Width) - 1), room.Height));
        return Child.DesiredSize;
    }

    protected override Size ArrangeOverride(Size size)
    {
        Child?.Arrange(new Rect(0, 0, Whole(size.Width), size.Height));
        return size;
    }
}
