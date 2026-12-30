using System.Windows;
using System.Windows.Controls;

namespace TrapShack.Ui;

/// <summary>The pages of a section, in a list at the left: one <see cref="MainWindow.RailItem"/> each, and a setting for a tool with its own Run button.</summary>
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
/// The list at the left of a page: every place in it is as high as the others. In a low window they move closer together, so the
/// whole list always shows and never needs a scroll bar. What isn't a place to go to (a tool with a button) is as high as it needs.
/// </summary>
public sealed class SideColumn : Panel
{
    internal const double High = 56, Low = 37;
    const double Gap = 4;

    static bool IsPlace(UIElement c) => c is RadioButton || c is ContentPresenter { Content: MainWindow.RailItem };
    double _each = High;
    /// <summary>How often it was measured, so a check can see that it rests.</summary>
    internal int Measured;

    /// <summary>How high each place is, when this many share what is left of the height.</summary>
    internal static double Each(double room, double other, int places, double gaps) =>
        places == 0 ? High : double.IsInfinity(room) ? High : Math.Clamp((room - other - gaps) / places, Low, High);

    protected override Size MeasureOverride(Size room)
    {
        Measured++;
        var all = InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToList();
        double other = 0, wide = 0;
        foreach (var c in all.Where(c => !IsPlace(c))) { c.Measure(new Size(room.Width, double.PositiveInfinity)); other += c.DesiredSize.Height; wide = Math.Max(wide, c.DesiredSize.Width); }
        var gaps = Math.Max(0, all.Count - 1) * Gap;
        var places = all.Where(IsPlace).ToList();
        _each = Math.Floor(Each(room.Height, other, places.Count, gaps));
        foreach (var c in places) { c.Measure(new Size(room.Width, _each)); wide = Math.Max(wide, c.DesiredSize.Width); }
        return new Size(double.IsInfinity(room.Width) ? wide : room.Width, places.Count * _each + other + gaps);
    }

    protected override Size ArrangeOverride(Size size)
    {
        double y = 0;
        foreach (UIElement c in InternalChildren)
        {
            if (c.Visibility == Visibility.Collapsed) continue;
            var h = IsPlace(c) ? _each : c.DesiredSize.Height;
            c.Arrange(new Rect(0, y, size.Width, h));
            y += h + Gap;
        }
        return size;
    }
}
