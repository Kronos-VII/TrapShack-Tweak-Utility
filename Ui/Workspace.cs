using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace TrapShack.Ui;

/// <summary>One part of what there is to know about a row: a few words over it, a text, and lines of technical detail.</summary>
public sealed record DetailPart(string Head, string Text, bool Warn = false, IReadOnlyList<string>? Lines = null)
{
    public bool HasText => Text.Length > 0;
    public bool HasLines => Lines is { Count: > 0 };
    /// <summary>A long list starts with its first few lines; a button shows the rest. One or two over is no reason to hide them.</summary>
    internal const int Few = 4, Long = 6;
    public bool HasMore => !Folded && Lines is { Count: > Long };
    /// <summary>Technical, so only its heading shows until someone opens it.</summary>
    public bool Folded { get; init; }
    public bool Plain => !Folded;
    /// <summary>It is about what is recommended: the T.T.U mark stands in place of an icon, lit once it is on.</summary>
    public bool Pick => !Warn && Head == "Recommended for this PC";
    public bool PickOn { get; init; }
    /// <summary>A path, a package name, registry lines: a quiet line at the bottom that opens them.</summary>
    public static DetailPart Technical(string head, IReadOnlyList<string>? lines) => new(head, "", false, lines) { Folded = true };
    public IEnumerable<string> FirstLines => HasMore ? Lines!.Take(Few) : Lines ?? [];
    public IEnumerable<string> MoreLines => HasMore ? Lines!.Skip(Few) : [];
    public string AllText => $"Show all {Lines?.Count ?? 0}";
    /// <summary>The small icon before those words: the same kind of information looks the same on every page.</summary>
    public string Glyph => Warn ? "warn" : Head switch
    {
        "Right now" or "In use" or "In use now" or "On this PC" or "You have" or "Chosen now" or "Measured" => "\uE9D5",
        "Restore" or "Putting it back" or "Going back to it" => "undo",
        "What it changes" or "What is in it" or "Settings" or "What you can choose" or "Windows calls it" or "Found" => "list",
        "Needed afterwards" or "Restart" => "restart",
        "What to do" or "Trying it" => "wrench",
        "The button" => "play",
        "Good to know" or "How it works" or "What the setting does" => "bulb",
        "Startup time" or "When" or "Last time" or "Age" or "Released" => "history",
        "Where it comes from" or "Made by" or "From the maker" or "Opens" => "globe",
        "Version" or "New version" or "Update" => "update",
        "What starts it" => "play",
        "Safe to remove" or "Your files" or "Checked by" => "shield",
        "What kind of tool" or "Uninstalling" => "wrench",
        "Size" => "bars",
        "Where" or "Folder" => "\uE8B7",
        "Will it be cleaned?" => "broom",
        "Leftover" or "If you remove it" => "\uE74D",
        _ => "info",
    };
}

/// <summary>What the panel beside a list says about the row that is picked.</summary>
public sealed record Details(string Title, string Text, params DetailPart[] Parts)
{
    public bool HasText => Text.Length > 0;
    /// <summary>Only the parts that say something, the technical ones last.</summary>
    public IReadOnlyList<DetailPart> Shown => Parts.Where(p => p.HasText || p.HasLines).OrderBy(p => p.Folded).ToList();
}

/// <summary>A row that can be picked, to read more about it. Picking one never changes anything on the PC.</summary>
public interface IDetails
{
    bool Picked { get; set; }
    Details Details { get; }
}

/// <summary>A row's model that can be picked.</summary>
public abstract class DetailRow : Notify, IDetails
{
    bool _picked;
    public bool Picked { get => _picked; set => Set(ref _picked, value); }
    public abstract Details Details { get; }
}

/// <summary>Marks the row that is picked. What is in the row takes it over, so its icon can follow.</summary>
public static class Pick
{
    public static readonly DependencyProperty OnProperty =
        DependencyProperty.RegisterAttached("On", typeof(bool), typeof(Pick), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));
    public static bool GetOn(DependencyObject o) => (bool)o.GetValue(OnProperty);
    public static void SetOn(DependencyObject o, bool value) => o.SetValue(OnProperty, value);

    /// <summary>A row follows what it stands for: when that can be picked, it shows whether it is.</summary>
    public static readonly DependencyProperty RowProperty = DependencyProperty.RegisterAttached("Row", typeof(bool), typeof(Pick), new PropertyMetadata(false, (d, e) =>
    {
        if (d is not FrameworkElement row) return;
        row.DataContextChanged -= Bind;
        if (e.NewValue is not true) { row.ClearValue(OnProperty); return; }
        row.DataContextChanged += Bind;
        Bind(row, default);
    }));
    public static bool GetRow(DependencyObject o) => (bool)o.GetValue(RowProperty);
    public static void SetRow(DependencyObject o, bool value) => o.SetValue(RowProperty, value);
    static void Bind(object sender, DependencyPropertyChangedEventArgs e)
    {
        var row = (FrameworkElement)sender;
        if (row.DataContext is IDetails) row.SetBinding(OnProperty, new System.Windows.Data.Binding(nameof(IDetails.Picked)));
        else row.ClearValue(OnProperty);
    }
}

/// <summary>
/// The frame of every page but the Dashboard: the section's pages at the left, the work in the middle, and at the right what is
/// worth knowing beside it. In a small window that last part folds away behind a "Details" button. Its look is in Theme.xaml, once.
/// </summary>
[ContentProperty(nameof(Content))]
public sealed class Workspace : ContentControl
{
    /// <summary>From this width on there is room for the panel at the right.</summary>
    public const double WideFrom = 1280;

    static DependencyProperty Reg(string name, Type type, object? start, PropertyChangedCallback? changed = null) =>
        DependencyProperty.Register(name, type, typeof(Workspace), new FrameworkPropertyMetadata(start, changed));
    static void Part(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var w = (Workspace)d;
        if (e.OldValue != null) w.RemoveLogicalChild(e.OldValue);
        if (e.NewValue != null) w.AddLogicalChild(e.NewValue);
        w.Fit();
    }

    public static readonly DependencyProperty SideProperty = Reg(nameof(Side), typeof(UIElement), null, Part);
    public static readonly DependencyProperty SideTitleProperty = Reg(nameof(SideTitle), typeof(string), "");
    public static readonly DependencyProperty TitleProperty = Reg(nameof(Title), typeof(string), "");
    public static readonly DependencyProperty BarProperty = Reg(nameof(Bar), typeof(UIElement), null, Part);
    public static readonly DependencyProperty ContextProperty = Reg(nameof(Context), typeof(UIElement), null, Part);
    public static readonly DependencyProperty PickedProperty = Reg(nameof(Picked), typeof(object), null);
    public static readonly DependencyProperty WideProperty = Reg(nameof(Wide), typeof(bool), true);
    public static readonly DependencyProperty FoldsProperty = Reg(nameof(Folds), typeof(bool), false);
    public static readonly DependencyProperty DrawerProperty = DependencyProperty.Register(nameof(Drawer), typeof(bool), typeof(Workspace),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => { var w = (Workspace)d; w.Reads = w.ShowsDetails; w.RoomChanged?.Invoke(); }));

    public static readonly DependencyProperty ReadsProperty = Reg(nameof(Reads), typeof(bool), false);
    /// <summary>The same as <see cref="ShowsDetails"/>, for the rows to follow.</summary>
    public bool Reads { get => (bool)GetValue(ReadsProperty); private set => SetValue(ReadsProperty, value); }

    /// <summary>The section's pages.</summary>
    public UIElement? Side { get => (UIElement?)GetValue(SideProperty); set => SetValue(SideProperty, value); }
    public string SideTitle { get => (string)GetValue(SideTitleProperty); set => SetValue(SideTitleProperty, value); }
    /// <summary>What the panel in the middle holds.</summary>
    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    /// <summary>The line over the list: its filter, and opening every section.</summary>
    public UIElement? Bar { get => (UIElement?)GetValue(BarProperty); set => SetValue(BarProperty, value); }
    /// <summary>What is worth knowing beside the list.</summary>
    public UIElement? Context { get => (UIElement?)GetValue(ContextProperty); set => SetValue(ContextProperty, value); }
    /// <summary>The row that is picked.</summary>
    public object? Picked { get => GetValue(PickedProperty); private set => SetValue(PickedProperty, value); }
    /// <summary>There is room for the panel at the right.</summary>
    public bool Wide { get => (bool)GetValue(WideProperty); private set => SetValue(WideProperty, value); }
    /// <summary>There is such a panel and no room for it, so a button opens it.</summary>
    public bool Folds { get => (bool)GetValue(FoldsProperty); private set => SetValue(FoldsProperty, value); }
    /// <summary>The panel is open over the list.</summary>
    public bool Drawer { get => (bool)GetValue(DrawerProperty); set => SetValue(DrawerProperty, value); }

    public Workspace()
    {
        SetResourceReference(StyleProperty, "Workspace");
        Focusable = false;
        // also after a press on the row's own switch or button: what you just used is what you read about
        AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler((_, e) => PickFrom(e.OriginalSource as DependencyObject)), true);
        AddHandler(Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((_, e) =>
        {
            if (InputManager.Current.MostRecentInputDevice is KeyboardDevice) PickFrom(e.NewFocus as DependencyObject);
        }), true);
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && Drawer) { Drawer = false; e.Handled = true; } };
        SizeChanged += (_, _) => Fit();
    }

    protected override System.Collections.IEnumerator LogicalChildren =>
        new[] { Side, Bar, Content, Context }.Where(x => x != null).GetEnumerator();

    /// <summary>The panel at the right came, went, opened or closed.</summary>
    public event Action? RoomChanged;

    void Fit()
    {
        var was = ShowsDetails;
        Wide = ActualWidth <= 0 || ActualWidth >= WideFrom;
        Folds = !Wide && Context != null;
        if (!Folds) Drawer = false;
        Reads = ShowsDetails;
        if (was != ShowsDetails) RoomChanged?.Invoke();
    }

    SectionDeck? _deck;
    /// <summary>Keeps a row of an open section picked while there is a panel that says more about it.</summary>
    public void Follow(SectionDeck deck)
    {
        _deck = deck;
        deck.Changed += Refollow;
        RoomChanged += Refollow;
    }
    /// <summary>A list in an open section was filled again: what is told beside it is about a row that is still there.</summary>
    public void Refollow()
    {
        if (_deck == null) return;
        if (ShowsDetails) { Show(_deck.OpenRows()); return; }
        // nothing shows what was picked, so no row is marked for no reason
        if (Picked is IDetails row && !_deck.OpenRows().Contains(row)) Take(null);
    }

    /// <summary>What a row says is on the screen, so its own details button need not open a box of its own.</summary>
    public bool ShowsDetails => Context != null && Context.Visibility == Visibility.Visible && (Wide || Drawer);

    /// <summary>The workspace something is in.</summary>
    public static Workspace? Of(DependencyObject? at)
    {
        for (; at != null; at = Up(at)) if (at is Workspace w) return w;
        return null;
    }
    static DependencyObject? Up(DependencyObject at) => at is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(at) ?? LogicalTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at);

    void PickFrom(DependencyObject? at)
    {
        for (; at != null && at != this; at = Up(at))
            if (at is FrameworkElement { DataContext: IDetails row }) { Take(row); return; }
    }

    /// <summary>Picks a row: the others let go. Nothing on the PC changes.</summary>
    public void Take(IDetails? row)
    {
        if (ReferenceEquals(Picked, row)) return;
        if (Picked is IDetails old) old.Picked = false;
        Picked = row;
        if (row != null) row.Picked = true;
    }

    /// <summary>What the picked row says has changed: it is read again.</summary>
    public void Refresh() { if (Picked is IDetails row) { Take(null); Take(row); } }

    /// <summary>These rows show now. The picked one stays when it is still among them; otherwise the first one is picked.</summary>
    public void Show(IEnumerable<object> rows)
    {
        IDetails? first = null;
        foreach (var r in rows.OfType<IDetails>())
        {
            if (ReferenceEquals(r, Picked)) return;
            first ??= r;
        }
        Take(first);
    }
}

/// <summary>
/// The round "i" on a row. Where the panel at the right shows, it picks the row, which is read there; in a small window it opens
/// the row's own box instead.
/// </summary>
public sealed class InfoButton : ToggleButton
{
    protected override void OnToggle()
    {
        if (IsChecked != true && DataContext is IDetails row && Workspace.Of(this) is { ShowsDetails: true } work) { work.Take(row); return; }
        base.OnToggle();
    }
}

/// <summary>One line of a breakdown: a name, a figure, and how much of the whole it is.</summary>
public sealed record ShareLine(string Name, string Figure, double Share);

/// <summary>A card at the right: a heading, a large figure, a line that fills up, and what there is to say about it.</summary>
public sealed class FigureCard : ContentControl
{
    static DependencyProperty Reg(string name, Type type, object? start) => DependencyProperty.Register(name, type, typeof(FigureCard), new FrameworkPropertyMetadata(start));
    public static readonly DependencyProperty GlyphProperty = Reg(nameof(Glyph), typeof(string), "bars");
    public string Glyph { get => (string)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }
    public static readonly DependencyProperty HeadProperty = Reg(nameof(Head), typeof(string), "");
    public static readonly DependencyProperty FigureProperty = Reg(nameof(Figure), typeof(string), "");
    public static readonly DependencyProperty LevelProperty = Reg(nameof(Level), typeof(double), -1.0);
    public static readonly DependencyProperty SaysProperty = Reg(nameof(Says), typeof(string), "");
    public static readonly DependencyProperty MarkProperty = Reg(nameof(Mark), typeof(string), "");
    public static readonly DependencyProperty LinesProperty = Reg(nameof(Lines), typeof(System.Collections.IEnumerable), null);
    public string Head { get => (string)GetValue(HeadProperty); set => SetValue(HeadProperty, value); }
    public string Figure { get => (string)GetValue(FigureProperty); set => SetValue(FigureProperty, value); }
    /// <summary>How full the line is, 0 to 1. Below 0 there is none.</summary>
    public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public string Says { get => (string)GetValue(SaysProperty); set => SetValue(SaysProperty, value); }
    /// <summary>The small icon before those words.</summary>
    public string Mark { get => (string)GetValue(MarkProperty); set => SetValue(MarkProperty, value); }
    /// <summary>What the figure is made of.</summary>
    public System.Collections.IEnumerable? Lines { get => (System.Collections.IEnumerable?)GetValue(LinesProperty); set => SetValue(LinesProperty, value); }
    public FigureCard() { Focusable = false; SetResourceReference(StyleProperty, "FigureCard"); }
}

/// <summary>A card at the right with a heading and a text, and what you can press under it.</summary>
public sealed class NoteCard : HeaderedContentControl
{
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(nameof(Glyph), typeof(string), typeof(NoteCard), new FrameworkPropertyMetadata("info"));
    public string Glyph { get => (string)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(NoteCard), new FrameworkPropertyMetadata(""));
    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public NoteCard() { Focusable = false; SetResourceReference(StyleProperty, "NoteCard"); }
}

/// <summary>The card that says more about the picked row.</summary>
public sealed class DetailCard : Control
{
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(nameof(Glyph), typeof(string), typeof(DetailCard), new FrameworkPropertyMetadata("list"));
    public string Glyph { get => (string)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }
    public static readonly DependencyProperty HeadProperty = DependencyProperty.Register(nameof(Head), typeof(string), typeof(DetailCard), new FrameworkPropertyMetadata("Details"));
    public static readonly DependencyProperty HintProperty = DependencyProperty.Register(nameof(Hint), typeof(string), typeof(DetailCard), new FrameworkPropertyMetadata("Pick a row to read more about it."));
    public string Head { get => (string)GetValue(HeadProperty); set => SetValue(HeadProperty, value); }
    /// <summary>What it says while nothing is picked.</summary>
    public string Hint { get => (string)GetValue(HintProperty); set => SetValue(HintProperty, value); }
    public DetailCard() { Focusable = false; SetResourceReference(StyleProperty, "DetailCard"); }
}

/// <summary>One of the few figures on top of a page: an icon, what it is, the figure, and a line about it.</summary>
public sealed class StatCard : Control
{
    static DependencyProperty Reg(string name) => DependencyProperty.Register(name, typeof(string), typeof(StatCard), new FrameworkPropertyMetadata(""));
    public static readonly DependencyProperty GlyphProperty = Reg(nameof(Glyph)), HeadProperty = Reg(nameof(Head)), FigureProperty = Reg(nameof(Figure)), SaysProperty = Reg(nameof(Says));
    public string Glyph { get => (string)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }
    public string Head { get => (string)GetValue(HeadProperty); set => SetValue(HeadProperty, value); }
    public string Figure { get => (string)GetValue(FigureProperty); set => SetValue(FigureProperty, value); }
    public string Says { get => (string)GetValue(SaysProperty); set => SetValue(SaysProperty, value); }
    public StatCard() { Focusable = false; SetResourceReference(StyleProperty, "StatCard"); }
}

/// <summary>The figures on top of a page: side by side and equally wide, or two by two where there is no room for that.</summary>
public sealed class StatRow : Panel
{
    const double Gap = 10, Least = 168;

    static int Across(double width, int n)
    {
        if (n <= 1 || double.IsInfinity(width) || (width - (n - 1) * Gap) / n >= Least) return Math.Max(1, n);
        return n is 3 or > 4 ? 3 : 2;
    }

    List<UIElement> Shown => InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToList();
    double _high;

    protected override Size MeasureOverride(Size room)
    {
        var all = Shown;
        if (all.Count == 0) return default;
        var across = Across(room.Width, all.Count);
        var wide = double.IsInfinity(room.Width) ? 220 : (room.Width - (across - 1) * Gap) / across;
        foreach (var c in all) c.Measure(new Size(wide, double.PositiveInfinity));
        _high = all.Max(c => c.DesiredSize.Height);
        var rows = (all.Count + across - 1) / across;
        return new Size(across * wide + (across - 1) * Gap, rows * (_high + Gap));   // the space under it is part of it
    }

    protected override Size ArrangeOverride(Size size)
    {
        var all = Shown;
        var across = Across(size.Width, all.Count);
        var wide = (size.Width - (across - 1) * Gap) / across;
        for (var i = 0; i < all.Count; i++)
        {
            // the last row fills the width too, so nothing is left hanging
            var inRow = Math.Min(across, all.Count - i / across * across);
            var own = inRow == across ? wide : (size.Width - (inRow - 1) * Gap) / inRow;
            all[i].Arrange(new Rect(i % across * (own + Gap), i / across * (_high + Gap), own, _high));
        }
        return size;
    }
}
