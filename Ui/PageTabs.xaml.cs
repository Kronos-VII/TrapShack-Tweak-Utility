using System.Windows;
using System.Windows.Controls;

namespace TrapShack.Ui;

/// <summary>A page's tabs, all equally wide: one <see cref="MainWindow.RailItem"/> each, and a setting for a tool with its own Run button.</summary>
public partial class PageTabs : ItemsControl
{
    public PageTabs() => InitializeComponent();

    static int _made;
    /// <summary>Keeps this row's choice apart from the rows on other pages.</summary>
    public string Group { get; } = "tabs" + ++_made;

    public event Action<MainWindow.RailItem>? Picked;
    public event RoutedEventHandler? ToolRun;

    /// <summary>Shows these tabs. Someone going through them with the keyboard stays on the one that is picked.</summary>
    public void Show(System.Collections.IEnumerable tabs)
    {
        var byKey = IsKeyboardFocusWithin;
        ItemsSource = tabs;
        if (byKey) FocusPicked();
    }

    public void FocusPicked() => Dispatcher.BeginInvoke(() =>
    {
        if (Items.OfType<MainWindow.RailItem>().FirstOrDefault(r => r.Selected) is not { } r || ItemContainerGenerator.ContainerFromItem(r) is not ContentPresenter at) return;
        at.ApplyTemplate();
        if (System.Windows.Media.VisualTreeHelper.GetChildrenCount(at) > 0) (System.Windows.Media.VisualTreeHelper.GetChild(at, 0) as RadioButton)?.Focus();
    }, System.Windows.Threading.DispatcherPriority.Input);

    void OnChecked(object sender, RoutedEventArgs e)
    {
        // also raised when the page itself marks a tab; that one is already Selected
        if (((FrameworkElement)sender).DataContext is MainWindow.RailItem { Selected: false } r) Picked?.Invoke(r);
    }

    void OnTool(object sender, RoutedEventArgs e) => ToolRun?.Invoke(sender, e);
}

/// <summary>
/// Everything in it is as wide as its neighbours. In a small window, or when the widest one doesn't fit, each is as wide as its
/// own words. Then they move closer together in steps, so they stay on one line; only when that isn't enough do they go back to
/// their usual size on two lines, in columns as wide as each other. Nothing is ever cut.
/// </summary>
public sealed class EqualRow : Panel
{
    public double Gap { get; set; } = 9.4;
    double GapNow => PageFit.GetTight(this) == 3 ? Gap * 0.5 : PageFit.GetSmall(this) || PageFit.GetTight(this) > 0 ? Gap * 0.7 : Gap;

    List<UIElement> Shown => InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToList();

    /// <summary>Do they fit beside each other, all as wide as the widest one?</summary>
    internal static bool Equal(int count, double widest, double room, double gap) => count * widest + (count - 1) * gap <= room + 0.5;

    /// <summary>Which line each one goes on, when each is as wide as it needs.</summary>
    internal static List<int> Lines(IReadOnlyList<double> widths, double room, double gap)
    {
        var on = new List<int>();
        double x = 0; var line = 0;
        foreach (var w in widths)
        {
            if (x > 0 && x + w > room + 0.5) { line++; x = 0; }
            on.Add(line);
            x += w + gap;
        }
        return on;
    }

    /// <summary>How many go beside each other when they need more than one line: shared out evenly, all as wide as each other. 0 when the widest one is too wide for that.</summary>
    internal static int Columns(IReadOnlyList<double> widths, double room, double gap)
    {
        var lines = Lines(widths, room, gap)[^1] + 1;
        if (lines == 1) return 0;
        var across = (widths.Count + lines - 1) / lines;
        return Equal(across, widths.Max(), room, gap) ? across : 0;
    }

    int _columns;
    List<double> _widths = new();
    bool _equal;

    /// <summary>Measures them this close together: are they on one line?</summary>
    bool Fits(int tight, IReadOnlyList<UIElement> all, double room)
    {
        if (PageFit.GetTight(this) != tight)
        {
            PageFit.SetTight(this, tight);
            foreach (var c in all) Again(c);
        }
        foreach (var c in all) c.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _widths = all.Select(c => c.DesiredSize.Width).ToList();
        return Lines(_widths, room, GapNow)[^1] == 0;
    }

    /// <summary>What changed deep inside a tab is only measured with it when everything above that is measured again too.</summary>
    static void Again(DependencyObject at)
    {
        (at as UIElement)?.InvalidateMeasure();
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(at); i++) Again(System.Windows.Media.VisualTreeHelper.GetChild(at, i));
    }

    /// <summary>How often it was measured, for the check that it comes to rest.</summary>
    internal int Measured { get; private set; }

    protected override Size MeasureOverride(Size room)
    {
        Measured++;
        var all = Shown;
        if (all.Count == 0) { _widths = new(); return new Size(0, 0); }
        if (!Fits(0, all, room.Width) && !Fits(1, all, room.Width) && !Fits(2, all, room.Width) && !Fits(3, all, room.Width)) Fits(0, all, room.Width);
        var gap = GapNow;
        var endless = double.IsInfinity(room.Width);
        _equal = endless || !PageFit.GetSmall(this) && Equal(all.Count, _widths.Max(), room.Width, gap);
        var high = all.Max(c => c.DesiredSize.Height);
        if (!_equal && Lines(_widths, room.Width, gap)[^1] == 0)
        {
            // one line with some room left: shared out, so the last one ends where the page does
            var more = (room.Width - _widths.Sum() - (all.Count - 1) * gap) / all.Count;
            if (more > 0) _widths = _widths.Select(w => w + more).ToList();
        }
        _columns = _equal ? 0 : Columns(_widths, room.Width, gap);
        if (_columns > 0) return new Size(room.Width, (all.Count + _columns - 1) / _columns * (high + gap) - gap);
        if (_equal) return new Size(endless ? all.Count * _widths.Max() + (all.Count - 1) * gap : room.Width, high);
        return new Size(room.Width, (Lines(_widths, room.Width, gap)[^1] + 1) * (high + gap) - gap);
    }

    protected override Size ArrangeOverride(Size size)
    {
        var all = Shown;
        if (all.Count == 0) return size;
        double gap = GapNow, high = all.Max(c => c.DesiredSize.Height), each = Math.Max(0, (size.Width - (all.Count - 1) * gap) / all.Count), x = 0;
        if (_columns > 0)
        {
            var wide = (size.Width - (_columns - 1) * gap) / _columns;
            for (var i = 0; i < all.Count; i++) all[i].Arrange(new Rect(i % _columns * (wide + gap), i / _columns * (high + gap), wide, high));
            return size;
        }
        var lines = _equal ? null : Lines(_widths, size.Width, gap);
        for (var i = 0; i < all.Count; i++)
        {
            if (lines != null && i > 0 && lines[i] != lines[i - 1]) x = 0;
            var w = _equal ? each : _widths[i];
            all[i].Arrange(new Rect(x, (lines?[i] ?? 0) * (high + gap), w, high));
            x += w + gap;
        }
        return size;
    }
}
