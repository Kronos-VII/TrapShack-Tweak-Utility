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

/// <summary>Everything in it is as wide as its neighbours. When the widest one doesn't fit, the row becomes two.</summary>
public sealed class EqualRow : Panel
{
    public double Gap { get; set; } = 9;

    List<UIElement> Shown => InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToList();

    /// <summary>How many go beside each other, given what the widest one needs.</summary>
    internal static int Across(int count, double widest, double room, double gap)
    {
        if (count == 0) return 1;
        for (var n = count; n > 1; n = (n + 1) / 2)
            if (double.IsInfinity(room) || n * widest + (n - 1) * gap <= room + 0.5) return n;
        return 1;
    }

    double _widest;

    protected override Size MeasureOverride(Size room)
    {
        var all = Shown;
        foreach (var c in all) c.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _widest = all.Count == 0 ? 0 : all.Max(c => c.DesiredSize.Width);
        var across = Across(all.Count, _widest, room.Width, Gap);
        var width = double.IsInfinity(room.Width) ? across * _widest + (across - 1) * Gap : room.Width;
        var each = Math.Max(0, (width - (across - 1) * Gap) / across);
        foreach (var c in all) c.Measure(new Size(each, double.PositiveInfinity));
        var lines = (all.Count + across - 1) / across;
        return new Size(width, all.Count == 0 ? 0 : lines * all.Max(c => c.DesiredSize.Height) + (lines - 1) * Gap);
    }

    protected override Size ArrangeOverride(Size size)
    {
        var all = Shown;
        if (all.Count == 0) return size;
        var across = Across(all.Count, _widest, size.Width, Gap);
        double each = Math.Max(0, (size.Width - (across - 1) * Gap) / across), height = all.Max(c => c.DesiredSize.Height);
        for (var i = 0; i < all.Count; i++) all[i].Arrange(new Rect(i % across * (each + Gap), i / across * (height + Gap), each, height));
        return size;
    }
}
