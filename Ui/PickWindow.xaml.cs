using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace TrapShack.Ui;

/// <summary>What a question with a list says. Act is the word on its button: "Apply" gives "Apply 12".</summary>
/// <param name="CanForget">Offers to stop recommending what you untick.</param>
/// <param name="Note">What to know about one of the listed settings, or nothing.</param>
public sealed record PickText(string Title, string Intro, string Foot, string Act, bool CanForget = false, Func<TweakVM, string>? Note = null);

/// <summary>What can be added to the list, and what a search should know about the rest.</summary>
/// <param name="Optional">Off, possible on this PC, and not recommended for everyone.</param>
/// <param name="Warn">What its switch would ask first, or nothing.</param>
/// <param name="Shares">Only one of the two can be on.</param>
/// <param name="FromFile">A profile file: Optional holds the ones in it to read first, and On and NotHere are the rest of the file.</param>
/// <param name="Save">Saves what is ticked as a profile and says how that went; null when it was called off.</param>
public sealed record PickShelf(IReadOnlyList<TweakVM> Optional, Func<TweakVM, string> Warn, Func<TweakVM, TweakVM, bool> Shares, IReadOnlyList<TweakVM> On, IReadOnlyList<TweakVM> NotHere,
    Func<Window, IReadOnlyList<TweakVM>, string?>? Save = null, bool FromFile = false);

/// <summary>What you chose: the settings that are ticked, the unticked ones that shouldn't be recommended again, and which ones you added.</summary>
public sealed record Picked(List<TweakVM> Settings, List<TweakVM> Forget, List<TweakVM> Added);

/// <summary>The question before several settings change at once: all of them by section, each with a tick, and more to add if you like.</summary>
public partial class PickWindow : Window
{
    const int MostFound = 60;

    readonly PickText _text;
    readonly PickShelf? _shelf;
    readonly List<PickRow> _rows, _extras;
    readonly List<PickGroup> _groups, _more;
    List<PickGroup> _shown = new();
    bool _many;   // a whole section is being ticked: count once, at the end

    public PickWindow(PickText text, IReadOnlyList<TweakVM> settings, PickShelf? shelf = null) : this(text, settings.Select(v => new PickRow(v, warn: text.Note?.Invoke(v) ?? "")).ToList(), null, shelf) { }

    /// <summary>A list that has its own sections: apps and programs.</summary>
    public PickWindow(PickText text, List<PickGroup> groups) : this(text, groups.SelectMany(g => g.Rows).ToList(), groups, null) { }

    PickWindow(PickText text, List<PickRow> rows, List<PickGroup>? groups, PickShelf? shelf)
    {
        InitializeComponent();
        (_text, _shelf) = (text, shelf is { Optional.Count: > 0 } || shelf is { FromFile: true } && rows.Count > PickList.Short ? shelf : null);
        TitleText.Text = Title = text.Title;
        IntroText.Text = text.Intro;
        TitleIcon.Glyph = Dialogs.Glyph(text.Act);
        FootText.Text = text.Foot;
        _rows = rows;
        _extras = _shelf?.Optional.Select(v => new PickRow(v, true, _shelf.Warn(v))).ToList() ?? new();
        _groups = groups ?? PickList.Of(_rows);
        _more = PickList.Extras(_extras, FromFile);
        foreach (var r in _rows.Concat(_extras)) r.Changed = OnTick;
        foreach (var g in _groups.Concat(_more)) Watch(g);

        // as tall as its list; with more to choose from it keeps one size, so nothing jumps while you look around
        var most = SystemParameters.WorkArea.Height;
        MaxHeight = Math.Min(MaxHeight, most);
        if (_shelf != null) { SizeToContent = SizeToContent.Manual; Height = MaxHeight; }
        else TabRow.Visibility = Visibility.Collapsed;
        if (FromFile)
        {
            FindHint.Text = "Search this profile";
            System.Windows.Automation.AutomationProperties.SetName(FindBox, "Search this profile");
            MoreKey.ToolTip = "Each of these asks before its own switch turns it on, so none is ticked for you";
            if (_extras.Count == 0) { Tabs.Visibility = Visibility.Collapsed; FindPart.Margin = new Thickness(); }
        }
        ShowList();
        if (_rows.Count == 0) MoreKey.IsChecked = true;   // nothing recommended is left: straight to what can be added
        Count();
        Loaded += (_, _) => { if (_rows.Count == 0) FindBox.Focus(); else PrimaryButton.Focus(); };
    }

    bool FromFile => _shelf?.FromFile == true;

    // for the tests
    internal List<PickGroup> CheckGroups => _groups;
    internal List<PickGroup> CheckMore => _more;
    internal List<PickGroup> CheckShown => _shown;

    void Watch(PickGroup g) => g.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(PickGroup.Open)) OpenWords(); };

    /// <summary>In the order they were given, which is the order they are applied in; what you added goes after it.</summary>
    public Picked Result()
    {
        var added = _extras.Where(r => r.Picked).Select(r => r.Vm).ToList();
        return new(_rows.Where(r => r.Picked).Select(r => r.Vm).Concat(added).ToList(),
            ForgetBox.Visibility == Visibility.Visible && ForgetBox.IsChecked == true ? _rows.Where(r => !r.Picked).Select(r => r.Vm).ToList() : new(), added);
    }

    /// <summary>The apps or programs that are still ticked.</summary>
    public List<T> Chosen<T>() => _rows.Where(r => r.Picked).Select(r => r.Item).OfType<T>().ToList();

    /// <summary>Nothing is applied, and the list stays open.</summary>
    void OnSave(object sender, RoutedEventArgs e)
    {
        if (_shelf?.Save?.Invoke(this, Result().Settings) is { } says) CountText.Text = says;
    }

    // ------------------------------------------------------------------ ticking

    void OnTick(PickRow r)
    {
        r.Instead = "";
        // two settings for the same thing: the one you tick now counts
        if (r.Picked && _shelf != null)
        {
            var loses = _rows.Concat(_extras).Where(o => o != r && o.Picked && _shelf.Shares(r.Vm, o.Vm)).ToList();
            var was = _many;
            _many = true;
            foreach (var o in loses) o.Picked = false;
            _many = was;
            if (loses.Count > 0) r.Instead = $"Takes the place of {Words.Names(loses.Select(o => $"\u201c{o.Title}\u201d"))}, which is unticked now.";
        }
        if (!_many) Count();
    }

    void Count()
    {
        var more = MoreKey.IsChecked == true;
        int all = _rows.Count, kept = _rows.Count(r => r.Picked), off = all - kept, added = _extras.Count(r => r.Picked), on = kept + added;
        foreach (var g in _groups.Concat(_more).Concat(_shown)) g.Refresh();
        ListKey.Content = FromFile ? $"To turn on {on}" : $"To apply {on}";
        MoreKey.Content = FromFile ? $"Read first {_extras.Count}" : $"Optional {_extras.Count}";
        CountText.Text = Finding ? CountText.Text
            : more ? added == 0 ? "Tick what you want to add" : $"{added} added"
            : (off == 0 ? all > 0 ? $"All {all} ticked" : "" : $"{kept} of {all} ticked") + (added > 0 ? (all > 0 ? ", " : "") + $"{added} added by you" : "");
        AllBtn.Content = (more ? !FromFile || added == _extras.Count : off == 0) ? "Untick all" : "Tick all";
        AllBtn.Visibility = !Finding && (more ? added > 0 || FromFile && _extras.Count > 1 : all > 1) ? Visibility.Visible : Visibility.Collapsed;
        SaveBtn.Visibility = !Finding && _shelf?.Save != null && _rows.Concat(_extras).Any(r => r.Picked && !r.Once) ? Visibility.Visible : Visibility.Collapsed;
        // clean-ups are run, settings are applied
        var frees = _rows.Where(r => r.Picked).Sum(r => r.Bytes);
        PrimaryButton.Content = frees > 0 ? $"{_text.Act} {Core.CleanScan.Format(frees)}" : $"{(on > 0 && _rows.Concat(_extras).Where(r => r.Picked).All(r => r.Once) ? "Run" : _text.Act)}{(on > 0 ? $" {on}" : "")}";
        PrimaryButton.IsEnabled = on > 0;
        ForgetBox.Content = off == 1 ? "Stop recommending the one I unticked" : $"Stop recommending the {off} I unticked";
        ForgetBox.Visibility = _text.CanForget && off > 0 && on > 0 ? Visibility.Visible : Visibility.Hidden;
    }

    /// <summary>On the list: everything in it. Under Optional it only takes back what you added; nothing there is ticked all at once, except in a profile, where they were chosen together.</summary>
    void OnAll(object sender, RoutedEventArgs e)
    {
        var rows = MoreKey.IsChecked == true ? _extras : _rows;
        var on = (rows == _rows || FromFile) && rows.Any(r => !r.Picked);
        if (on && rows == _extras) foreach (var g in _more) g.Open = true;   // each with what to read
        _many = true;
        foreach (var r in rows) r.Picked = on;
        _many = false;
        Count();
    }

    // ------------------------------------------------------------------ which list shows

    bool Finding => FindBox.Text.Trim().Length > 1;

    void OnTab(object sender, RoutedEventArgs e) { if (IsInitialized && _groups != null) { ShowList(); Count(); } }

    void ShowList()
    {
        if (Finding) return;
        var more = MoreKey.IsChecked == true;
        var list = more ? _more : _groups;
        // what you added is on top of the list, whichever section it came from
        if (!more && _extras.Where(r => r.Picked).ToList() is { Count: > 0 } mine)
        {
            var g = new PickGroup(PickList.Added, "\uE710", FromFile ? "The ones to read first that you ticked" : "Optional settings you ticked", mine, false) { Open = true, Heads = false };
            Watch(g);
            list = list.Prepend(g).ToList();
        }
        Show(list);
        EmptyText.Text = FromFile ? "Nothing here yet. Tick what you want under Read first." : "Nothing here yet. Add what you want from Optional, or search for it.";
        EmptyText.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void Show(List<PickGroup> list)
    {
        _shown = list;
        for (var i = 0; i < list.Count; i++) list[i].First = i == 0;
        foreach (var g in list) foreach (var r in g.Rows) r.HeadShown = g.Heads;
        Groups.ItemsSource = list;
        Scroll.ScrollToTop();
        OpenBtn.Visibility = list.Count > 1 && !Finding ? Visibility.Visible : Visibility.Collapsed;
        OpenWords();
    }

    void OpenWords() => OpenBtn.Content = _shown.All(g => g.Open) ? "Close all" : "Open all";

    void OnOpenAll(object sender, RoutedEventArgs e)
    {
        var open = _shown.Any(g => !g.Open);
        foreach (var g in _shown) g.Open = open;
    }

    // ------------------------------------------------------------------ search: the list and everything that can be added

    void OnFind(object sender, TextChangedEventArgs e)
    {
        if (_groups == null) return;
        FindHint.Visibility = FindBox.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
        Tabs.IsEnabled = !Finding;
        Tabs.Opacity = Finding ? 0.45 : 1;
        if (!Finding) { ShowList(); Count(); return; }

        var q = FindBox.Text.Trim();
        List<PickRow> Hits(List<PickRow> rows) => rows.Select(r => (Row: r, Rank: SettingSearch.Rank(r.Vm, q))).Where(x => x.Rank < 4).OrderBy(x => x.Rank).Select(x => x.Row).ToList();
        var (mine, more) = (Hits(_rows), Hits(_extras));
        var list = new List<PickGroup>();
        void Add(string title, string glyph, string about, List<PickRow> rows)
        {
            if (rows.Count > 0) list.Add(new PickGroup(title, glyph, rows.Count > MostFound ? $"The best {MostFound} matches. Type more to narrow it down" : about, rows.Take(MostFound).ToList(), false) { Open = true, Heads = false });
        }
        Add(FromFile ? "Read first" : "Optional", "\uE710", "Tick one to add it", more);
        Add(FromFile ? "In the profile" : "Recommended", "pick", FromFile ? "Untick what you don't want" : "In the list already", mine);
        Show(list);
        Count();
        CountText.Text = mine.Count + more.Count == 0 ? "" : $"{Words.Count(mine.Count + more.Count, "setting")} found";
        // what you look for may be done already, or not be for this PC: say so instead of finding nothing
        string Those(string says, IReadOnlyList<TweakVM> all) => all.Where(v => SettingSearch.Rank(v, q) < 2).Select(v => v.Title).ToList() is { Count: > 0 } names ? $"{says}: {Words.Names(names)}." : "";
        var rest = string.Join("\n", new[] { Those("Already on", _shelf!.On), Those("Not for this PC", _shelf.NotHere) }.Where(s => s.Length > 0));
        EmptyText.Text = (list.Count == 0 && rest == "" ? $"Nothing matches \u201c{q}\u201d. Try another word." : rest);
        EmptyText.Visibility = EmptyText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var g in list) g.Refresh();
    }

    /// <summary>Enter in the search box goes to what it found. It never presses Apply.</summary>
    void OnFindKey(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Down)) return;
        e.Handled = true;
        if (_shown.Count > 0) FindBox.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && _shelf != null) { FindBox.Focus(); FindBox.SelectAll(); e.Handled = true; }
        base.OnPreviewKeyDown(e);
    }

    void OnRowDown(object sender, MouseButtonEventArgs e) => e.Handled = true;   // a click on a row doesn't drag the window
    void OnRow(object sender, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is PickRow r) { r.Picked = !r.Picked; e.Handled = true; }
    }

    void OnDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    void OnPrimary(object sender, RoutedEventArgs e) => DialogResult = true;
    void OnSecondary(object sender, RoutedEventArgs e) => DialogResult = false;
}
