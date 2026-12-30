using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace TrapShack.Ui;

/// <summary>A row a page's search can find.</summary>
public interface IFindable
{
    /// <summary>Everything written on it.</summary>
    string Words { get; }
}

/// <summary>A page made of sections.</summary>
public interface ISectionPage
{
    SectionDeck Deck { get; }
    /// <summary>Ctrl+F: puts the cursor in the page's own search box.</summary>
    void FocusSearch();
}

/// <summary>
/// How the sections of a page behave, the same everywhere: the first one with something in it starts open, opening one closes the one that was open, "Expand all"
/// opens every one and from then on each stands on its own. What is open is remembered for each page and tab while the app is open.
/// A search opens everything it found, and clearing it brings back what was open before.
/// </summary>
public sealed class SectionDeck
{
    readonly ScrollViewer _scroll;
    readonly Button? _all;

    sealed class Place { public readonly HashSet<string> Open = new(); public bool Each, Met; }
    readonly Dictionary<string, Place> _places = new();
    Place _now = new();
    List<ISection> _sections = new();
    bool _found;

    public SectionDeck(ScrollViewer scroll, Button? openAll)
    {
        (_scroll, _all) = (scroll, openAll);
        scroll.AddHandler(Section.FoldedEvent, new RoutedEventHandler((_, e) => Folded((Section)e.OriginalSource)));
        scroll.ScrollChanged += (_, _) => HoldHeads();
        scroll.AddHandler(Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(Focused), true);
        if (openAll != null) openAll.Click += (_, _) => { if (_sections.Any(s => s.Shown && s.Open)) CloseAll(); else OpenAll(); };
        Say();
    }

    /// <summary>Which sections show, or are open, has changed.</summary>
    public event Action? Changed;
    /// <summary>The page is still looking: nothing opens by itself until it knows what it has.</summary>
    public bool Waits { get => _waits; set { if (_waits == value) return; _waits = value; if (!value) Again(); } }
    bool _waits;
    /// <summary>A page whose figures on top say it all starts with its sections closed.</summary>
    public bool StartsClosed { get; init; }

    /// <summary>What there is to pick in the sections that are open, in order.</summary>
    public IEnumerable<object> OpenRows() => _sections.Where(s => s.Shown && s.Open).SelectMany(s => s switch
    {
        SectionVM vm => vm.Laid,
        Section own => Lists(own).Where(l => l.Visibility == Visibility.Visible).SelectMany(l => l.Items.Cast<object>()),
        _ => Enumerable.Empty<object>(),
    });

    /// <summary>The first visit: the first section with something in it is open, so the page never starts as a list of closed boxes.</summary>
    void Meet()
    {
        if (StartsClosed || _found || _waits || _now.Met || _now.Open.Count > 0) return;
        var shown = _sections.Where(s => s.Shown).ToList();
        if (shown.Count == 0) return;
        _now.Met = true;
        if (shown.FirstOrDefault(s => s is not (SectionVM { Quiet: true } or Section { Quiet: true })) is { } first) _now.Open.Add(first.Key);
    }

    /// <summary>The sections that show now, in order.</summary>
    public IReadOnlyList<ISection> Sections => _sections;

    /// <summary>
    /// These are the sections of this page or tab now. <paramref name="found"/>: they are what a search or a filter left, so all of
    /// them are open and nothing about that is remembered.
    /// </summary>
    public void Use(string place, IEnumerable<ISection> sections, bool found = false)
    {
        if (!_places.TryGetValue(place, out var now)) _places[place] = now = new();
        (_now, _found, _sections) = (now, found, sections.ToList());
        Again();
    }

    /// <summary>A section came or went: the only one left needs no header.</summary>
    public void Again()
    {
        Meet();
        var one = !_found && _sections.Count(s => s.Shown) == 1;
        foreach (var s in _sections)
        {
            s.Solo = one && s.Shown;
            s.Open = s.Solo || _found || _now.Open.Contains(s.Key);
        }
        Say();
        Changed?.Invoke();
        _scroll.Dispatcher.BeginInvoke(HoldHeads, DispatcherPriority.Loaded);
    }

    // ---- a page whose sections are written in its XAML
    List<Section> _own = new();
    TextBox? _box;
    UIElement? _hint, _none;
    string Asked => _box?.Text.Trim() ?? "";

    /// <summary>
    /// The page's own sections, in order, and its search box. Searching leaves the rows that match and opens their sections;
    /// <paramref name="none"/> shows when nothing does.
    /// </summary>
    public void Keep(TextBox? box, UIElement? hint, EmptyNote? none, params Section[] sections)
    {
        (_box, _hint, _none, _own) = (box, hint, none, sections.ToList());
        if (box != null) box.TextChanged += (_, _) => { if (_hint != null) _hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; Fit(); _scroll.ScrollToTop(); };
        if (none != null && box != null) none.Acted += (_, _) => box.Text = "";
        Fit();
    }

    /// <summary>What the sections hold has changed: shows the ones with something in them, and only what the search asks for.</summary>
    public void Fit()
    {
        var q = Asked;
        bool Hit(string text) => text.Contains(q, StringComparison.OrdinalIgnoreCase);
        foreach (var s in _own)
        {
            var lists = Lists(s).ToList();
            // the rows written in the page: only the ones that match stay
            var lines = Lines(s).ToList();
            foreach (var l in lines) Leave(l, false);
            var inLines = lines.SelectMany(l => Texts(l, s)).ToHashSet();
            var whole = q.Length == 0 || Hit(s.Title) || Hit(s.About) || Hit(s.Figure) || Texts(s, s).Any(t => !inLines.Contains(t) && Hit(t.Text));
            var some = false;
            if (!whole) foreach (var l in lines) { var hit = Texts(l, s).Any(t => Hit(t.Text)); some |= hit; Leave(l, !hit); }
            foreach (var l in lists)
            {
                if (whole) { if (l.Items.Filter != null) l.Items.Filter = null; }
                else l.Items.Filter = o => o is IFindable f ? Hit(f.Words) : o is string t && Hit(t);
            }
            s.Visibility = s.Has && (whole || some || lists.Any(l => l.Visibility == Visibility.Visible && l.Items.Count > 0)) ? Visibility.Visible : Visibility.Collapsed;
        }
        if (_none != null) _none.Visibility = q.Length > 0 && _own.All(s => s.Visibility != Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;
        Use("", _own, q.Length > 0);
    }

    static IEnumerable<DependencyObject> Inside(DependencyObject at) =>
        LogicalTreeHelper.GetChildren(at).OfType<DependencyObject>().SelectMany(c => c is ItemsControl ? new[] { c } : Inside(c).Prepend(c));
    static IEnumerable<ItemsControl> Lists(Section s) => Inside(s).OfType<ItemsControl>().Where(l => l.ItemsSource != null);
    /// <summary>What is written on the rows that don't come from a list.</summary>
    static IEnumerable<TextBlock> Texts(DependencyObject at, Section s) => Inside(at).OfType<TextBlock>().Where(t => t.Style != null && t.Tag as string != "aside" && Seen(t, s));

    static IEnumerable<Border> Lines(Section s) => Inside(s).OfType<Border>().Where(b => b.Style != null && ReferenceEquals(b.Style, b.TryFindResource("PanelRow")) && b.TemplatedParent == null);
    static readonly DependencyProperty LeftOutProperty = DependencyProperty.RegisterAttached("LeftOut", typeof(bool), typeof(SectionDeck), new PropertyMetadata(false));
    /// <summary>Leaves a row out of what a search shows, or brings back one that was.</summary>
    static void Leave(Border row, bool isOut)
    {
        if ((bool)row.GetValue(LeftOutProperty) == isOut || isOut && row.Visibility != Visibility.Visible) return;
        row.SetValue(LeftOutProperty, isOut);
        row.Visibility = isOut ? Visibility.Collapsed : Visibility.Visible;
    }
    static bool Seen(DependencyObject at, Section s)
    {
        for (DependencyObject? p = at; p != null && p != s; p = LogicalTreeHelper.GetParent(p)) if (p is UIElement { Visibility: not Visibility.Visible }) return false;
        return true;
    }

    void Say()
    {
        if (_all == null) return;
        var shown = _sections.Where(s => s.Shown).ToList();
        _all.Content = shown.Any(s => s.Open) ? "Collapse all" : "Expand all";
        _all.Visibility = shown.Count > 1 ? Visibility.Visible : Visibility.Hidden;
    }

    public void OpenAll()
    {
        if (!_found) { _now.Each = true; foreach (var s in _sections) _now.Open.Add(s.Key); }
        foreach (var s in _sections) s.Open = true;
        Say();
        Changed?.Invoke();
    }

    public void CloseAll()
    {
        if (!_found) { _now.Each = false; _now.Open.Clear(); }
        _now.Met = true;
        foreach (var s in _sections) s.Open = s.Solo;
        Say();
        Changed?.Invoke();
        _scroll.ScrollToTop();
    }

    /// <summary>Opens or closes one the way its header does.</summary>
    void Set(ISection which, bool open)
    {
        _now.Met = true;
        if (!_found)
        {
            if (open && !_now.Each)
            {
                foreach (var s in _sections.Where(s => s is not SectionVM { Pinned: true })) { if (!ReferenceEquals(s, which) && !s.Solo) s.Open = false; _now.Open.Remove(s.Key); }
            }
            if (open) _now.Open.Add(which.Key); else _now.Open.Remove(which.Key);
            if (_now.Open.Count == 0) _now.Each = false;
        }
        which.Open = open || which.Solo;
        Say();
        Changed?.Invoke();
    }

    ISection? Of(Section shown) => _sections.FirstOrDefault(s => ReferenceEquals(s, shown) || ReferenceEquals(s, shown.DataContext));

    void Folded(Section shown)
    {
        if (Of(shown) is not { } which || _scroll.Content is not UIElement content) return;
        // the header stays under the mouse while the one above it closes
        var at = Math.Max(0, shown.Head!.TranslatePoint(default, _scroll).Y);
        Set(which, shown.Open);
        _scroll.UpdateLayout();
        var top = shown.TranslatePoint(default, content).Y;
        var to = top - at;
        if (shown.Open)
        {
            // opened at the bottom of the window: bring its rows up, as far as its header allows
            var view = _scroll.ViewportHeight;
            if (at + Math.Min(shown.ActualHeight, shown.HeadHeight * 2.6) > view) to = Math.Min(top, top + shown.ActualHeight - view);
            shown.Unfold();
        }
        _scroll.ScrollToVerticalOffset(Math.Max(0, to));
        _scroll.UpdateLayout();
        HoldHeads();
    }

    /// <summary>The section with this name or key on the page, if it has something in it.</summary>
    public ISection? Find(string key) => _sections.FirstOrDefault(s => s.Shown && s.Key == key);

    /// <summary>The control that shows a section. Null until its list has been laid out.</summary>
    public Section? Shown(ISection which) => which as Section ?? Under(_scroll, which);

    static Section? Under(DependencyObject at, ISection which)
    {
        if (at is Section s) return ReferenceEquals(s.DataContext, which) ? s : null;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++)
            if (VisualTreeHelper.GetChild(at, i) is var c && c is not UIElement { Visibility: Visibility.Collapsed } && Under(c, which) is { } found) return found;
        return null;
    }

    /// <summary>Something else in the app leads here: opens the section and puts it at the top of the list.</summary>
    public Section? GoTo(string key)
    {
        if (Find(key) is not { } which) return null;
        Set(which, true);
        _scroll.UpdateLayout();
        if (Shown(which) is not { } shown || _scroll.Content is not UIElement content) return null;
        _scroll.ScrollToVerticalOffset(_sections.First(s => s.Shown) == which ? 0 : shown.TranslatePoint(default, content).Y);
        _scroll.UpdateLayout();
        HoldHeads();
        return shown;
    }

    /// <summary>The same for one row: its section opens and the row is in view, clear of the header held at the top.</summary>
    public FrameworkElement? GoTo(string key, object item)
    {
        if (GoTo(key) is not { } shown || Pane.RowOf(shown, item) is not { } row) return null;
        Clear(row, shown, always: true);
        return row;
    }

    /// <summary>For the checks: a row as it stands on the screen, and how high the header above it is.</summary>
    internal FrameworkElement? RowShown(string key, object item) => Find(key) is { } s && Shown(s) is { } shown ? Pane.RowOf(shown, item) : null;
    internal double HeadOf(string key) => Find(key) is { } s && Shown(s) is { } shown ? shown.HeadHeight : 0;

    /// <summary>Points out the row a link led to: it glows in the accent for a moment.</summary>
    public static void Mark(FrameworkElement? row)
    {
        for (DependencyObject? at = row; at != null; at = VisualTreeHelper.GetChildrenCount(at) > 0 ? VisualTreeHelper.GetChild(at, 0) : null)
            if (at is Border { ActualWidth: > 200 } line)
            {
                if (line.TryFindResource("AccentColor") is not Color accent) return;
                var glow = new SolidColorBrush(Colors.Transparent);
                var was = line.Background;
                line.SetCurrentValue(Border.BackgroundProperty, glow);
                var fade = new ColorAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(2200) };
                fade.KeyFrames.Add(new DiscreteColorKeyFrame(Color.FromArgb(0x38, accent.R, accent.G, accent.B), KeyTime.FromPercent(0)));
                fade.KeyFrames.Add(new LinearColorKeyFrame(Color.FromArgb(0x38, accent.R, accent.G, accent.B), KeyTime.FromPercent(0.6)));
                fade.KeyFrames.Add(new LinearColorKeyFrame(Color.FromArgb(0, accent.R, accent.G, accent.B), KeyTime.FromPercent(1)));
                fade.Completed += (_, _) => { if (ReferenceEquals(line.Background, glow)) line.SetCurrentValue(Border.BackgroundProperty, was); };
                glow.BeginAnimation(SolidColorBrush.ColorProperty, fade);
                return;
            }
    }

    void Clear(FrameworkElement row, Section within, bool always = false)
    {
        var y = row.TranslatePoint(default, _scroll).Y;
        var head = within.Solo ? 0 : within.HeadHeight;
        if (y < head) _scroll.ScrollToVerticalOffset(_scroll.VerticalOffset + y - head);
        else if (always && y + row.ActualHeight > _scroll.ViewportHeight) _scroll.ScrollToVerticalOffset(_scroll.VerticalOffset + y + row.ActualHeight - _scroll.ViewportHeight + 12);
        _scroll.UpdateLayout();
        HoldHeads();
    }

    /// <summary>Someone going up through the rows with the keyboard always sees the one they are on, not the header over it.</summary>
    void Focused(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (e.NewFocus is not FrameworkElement f || f is SectionHead || !InputManager.Current.IsKeyboardUsed()) return;
        _scroll.Dispatcher.BeginInvoke(() =>
        {
            for (DependencyObject? p = f; p != null && p != _scroll; p = VisualTreeHelper.GetParent(p) ?? LogicalTreeHelper.GetParent(p))
                if (p is Section { Stuck: true } s && !(s.Template.FindName("PART_Top", s) as Visual)!.IsAncestorOf(f)) { Clear(f, s); return; }
        }, DispatcherPriority.Input);
    }

    /// <summary>While the rows of an open section go by, its header stays at the top of the list.</summary>
    void HoldHeads()
    {
        if (!_scroll.IsVisible) return;
        foreach (var s in _sections)
        {
            if (Shown(s) is not { } shown) continue;
            if (!s.Shown || !s.Open || s.Solo || !shown.IsVisible) { shown.Hold(0); continue; }
            var above = -shown.TranslatePoint(default, _scroll).Y - 1;   // its own edge goes out of sight with the rows
            var room = shown.ActualHeight - shown.HeadHeight - 14;   // it leaves with the last of its rows
            shown.Hold(Math.Round(Math.Clamp(above, 0, Math.Max(0, room)), 2));
        }
    }
}

file static class Keys
{
    public static bool IsKeyboardUsed(this InputManager input) => input.MostRecentInputDevice is KeyboardDevice;
}
