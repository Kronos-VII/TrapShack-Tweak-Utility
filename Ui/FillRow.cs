using System.Windows;
using System.Windows.Controls;

namespace TrapShack.Ui;

/// <summary>
/// A row that fills its width: every child gets at least what it needs, and the space left over is shared out evenly,
/// so the row runs edge to edge with no gap at its end. Used for the keys in the top bar.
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
        var need = shown.Sum(c => c.DesiredSize.Width);
        var extra = shown.Count == 0 ? 0 : Math.Max(0, final.Width - need) / shown.Count;
        double x = 0;
        foreach (var c in shown)
        {
            var w = c.DesiredSize.Width + extra;
            c.Arrange(new Rect(x, 0, w, final.Height));
            x += w;
        }
        return final;
    }
}

/// <summary>Use the full width for a single strip of categories. Wrap normally when the window is narrower.</summary>
public sealed class FillCategoryRow : WrapPanel
{
    protected override Size ArrangeOverride(Size final)
    {
        var children = InternalChildren.Cast<UIElement>().Where(child => child.Visibility != Visibility.Collapsed).ToList();
        var requiredWidth = children.Sum(child => child.DesiredSize.Width);
        if (children.Count < 4 || requiredWidth > final.Width)
            return base.ArrangeOverride(final);

        var extraWidth = (final.Width - requiredWidth) / children.Count;
        double x = 0;
        foreach (var child in children)
        {
            var width = child.DesiredSize.Width + extraWidth;
            child.Arrange(new Rect(x, 0, width, final.Height));
            x += width;
        }
        return final;
    }
}
