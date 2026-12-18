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

/// <summary>
/// A page's categories. They fill the width of the list under them, sit closer together when that keeps them on one line,
/// and go onto more lines when the window is too narrow for that.
/// </summary>
public sealed class FillCategoryRow : Panel
{
    const double LineGap = 12;
    double _full;   // how wide one line of them is with the normal spacing

    List<UIElement> Shown => InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToList();
    /// <summary>The space after a tab: set on the tab itself, inside the holder the list puts round it.</summary>
    static double Gap(UIElement c) => c is ContentPresenter && VisualTreeHelper.GetChildrenCount(c) > 0 && VisualTreeHelper.GetChild(c, 0) is FrameworkElement f ? f.Margin.Right : 0;

    double MeasureAll()
    {
        double w = 0;
        foreach (UIElement c in InternalChildren) { c.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); w += c.DesiredSize.Width; }
        return Shown is { Count: > 0 } all ? w - Gap(all[^1]) : 0;
    }

    protected override void OnVisualChildrenChanged(DependencyObject added, DependencyObject removed)
    {
        base.OnVisualChildrenChanged(added, removed);
        _full = 0;
    }

    protected override Size MeasureOverride(Size room)
    {
        // closer together only goes on or off when the room really changes, so the layout always settles
        if (!(Dest.GetTight(this) && _full > room.Width))
        {
            Dest.SetTight(this, false);
            _full = MeasureAll();
        }
        if (_full > room.Width) { Dest.SetTight(this, true); MeasureAll(); }
        var lines = Lines(room.Width);
        var height = lines.Sum(l => l.Max(c => c.DesiredSize.Height)) + Math.Max(0, lines.Count - 1) * LineGap;
        return new Size(double.IsInfinity(room.Width) ? _full : Math.Min(room.Width, lines.Count == 0 ? 0 : lines.Max(LineWidth)), height);
    }

    static double LineWidth(List<UIElement> line) => line.Sum(c => c.DesiredSize.Width) - Gap(line[^1]);

    List<List<UIElement>> Lines(double width)
    {
        var lines = new List<List<UIElement>>();
        foreach (var c in Shown)
        {
            if (lines.Count == 0 || LineWidth(lines[^1].Append(c).ToList()) > width + 0.5) lines.Add(new());
            lines[^1].Add(c);
        }
        return lines;
    }

    protected override Size ArrangeOverride(Size final)
    {
        double y = 0;
        var lines = Lines(final.Width);
        foreach (var line in lines)
        {
            var spare = final.Width - LineWidth(line);
            // a line that is nearly full is stretched to the edge; a few tabs stay as wide as they need
            var extra = spare > 0 && LineWidth(line) >= final.Width * 0.62 ? spare / line.Count : 0;
            double x = 0, h = line.Max(c => c.DesiredSize.Height);
            foreach (var c in line)
            {
                var w = c.DesiredSize.Width + extra;
                c.Arrange(new Rect(x, y, w, h));
                x += w;
            }
            y += h + LineGap;
        }
        return final;
    }
}
