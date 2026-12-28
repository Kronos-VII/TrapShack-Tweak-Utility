using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using TrapShack.Core;
using TrapShack.Ui;

namespace TrapShack;

/// <summary>Finding your way in a long list of settings: jump straight to one of its groups, or show only some of the settings.</summary>
public partial class MainWindow
{
    /// <summary>One group of the open list, as a button above it.</summary>
    public sealed class JumpItem : Notify
    {
        public string Title { get; init; } = "";
        /// <summary>The long headings in short, so all of them fit on one line. The list itself keeps the whole name.</summary>
        public string Short => Title switch
        {
            "Taskbar & clock" => "Taskbar", "Desktop & lock screen" => "Desktop", "Right-click menu" => "Right-click", "Navigation pane & This PC" => "Side pane",
            "Tracking, ads & suggestions" when Narrow => "Tracking & ads", "Search, Start & taskbar" when Narrow => "Search & Start", "Speed, network & updates" when Narrow => "Speed", "One-time clean-ups" when Narrow => "Clean-ups",
            "Windows & snapping" => "Snapping", "Mouse, keyboard & accessibility" => "Mouse & keyboard", "Starting up & devices" => "Startup", _ => Title,
        };
        public string? Tip => Short == Title ? null : Title;
        public int Index { get; init; }
        public int Count { get; init; }
        bool _narrow;
        /// <summary>In a small window a few more names are shortened.</summary>
        public bool Narrow { get => _narrow; set { if (Set(ref _narrow, value)) { Raise(nameof(Short)); Raise(nameof(Tip)); } } }
        bool _here;
        /// <summary>The group that is in view.</summary>
        public bool Here { get => _here; set => Set(ref _here, value); }
    }

    const string ShowAll = "All", ShowOn = "On", ShowOff = "Off", ShowRecommended = "Recommended";
    string _show = ShowAll;
    ItemsControl? _shownList;
    List<JumpItem> _jumps = new();
    double _heldAt = -1;   // where a jump ended; the group you picked stays marked until you scroll

    /// <summary>Does this row belong in the list when only some are shown? What this PC doesn't have is only under All.</summary>
    internal static bool Fits(object row, string show) => show == ShowAll || row switch
    {
        TweakVM v => !v.T.OneShot && v.FitKind != nameof(Fit.Unavailable) && (show == ShowOn ? v.IsOn : show == ShowOff ? !v.IsOn : v.V.Fit == Fit.Recommended),
        ChoiceVM c => c.CanPick && (show == ShowOn ? c.IsChanged : show == ShowOff ? !c.IsChanged : c.Options.Any(o => o.Vm.V.Fit == Fit.Recommended)),
        _ => false,
    };

    /// <summary>The sections with only the rows that fit. They all start open, and folding one here isn't remembered.</summary>
    static List<PaneGroup> Only(List<PaneGroup> groups, string show) => show == ShowAll ? groups
        : groups.Select(g => new PaneGroup(g.Title, g.Rows.Where(r => Fits(r, show)).ToList(), g.Rows)).Where(g => g.Rows.Count > 0).ToList();

    void ShowJumps(ItemsControl list, List<PaneGroup> groups)
    {
        _shownList = list;
        _heldAt = -1;
        _jumps = _searching || groups.Count < 2 ? new() : groups.Select((g, i) => new JumpItem { Title = g.Title, Index = i, Count = g.Rows.Count, Narrow = ShellGrid.ActualWidth < 1480, Here = i == 0 }).ToList();
        JumpList.ItemsSource = _jumps;
        foreach (var b in ShowBox.Children.OfType<RadioButton>()) b.IsChecked = (string)b.Content == _show;
    }

    void OnShowOnly(object sender, RoutedEventArgs e)
    {
        ShowOnly((string)((RadioButton)sender).Content);
    }

    void OnShowRecommended(object sender, RoutedEventArgs e)
    {
        QuickPop.IsOpen = false;
        if (_searching) SearchBox.Text = "";
        ShowOnly(ShowRecommended);
    }

    void OnPanelEmptyAct(object sender, RoutedEventArgs e) { if (SearchBox.Text.Length > 0) SearchBox.Text = ""; else ShowOnly(ShowAll); }
    void OnClearSearchAll(object sender, RoutedEventArgs e) { SearchAllBox.Text = ""; SearchAllBox.Focus(); }

    void ShowOnly(string show)
    {
        if (show == _show) return;
        _show = show;
        ApplyPageView();
        TweakScroll.ScrollToTop();
        Fx.Appear(TweakScroll);
    }

    FrameworkElement? GroupAt(int i) => _shownList?.ItemContainerGenerator.ContainerFromIndex(i) as FrameworkElement;

    double TopOf(FrameworkElement group) => group.TranslatePoint(new Point(0, 0), (UIElement)TweakScroll.Content).Y;

    void OnJump(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is JumpItem j) JumpTo(j.Title);
    }

    void JumpTo(string title)
    {
        if (_jumps.FirstOrDefault(x => x.Title == title) is not { } j || GroupAt(j.Index) is not { } group) return;
        if (_groups[j.Index] is { Open: false } closed) { closed.Open = true; TweakScroll.UpdateLayout(); }   // one you closed opens again
        TweakScroll.ScrollToVerticalOffset(j.Index == 0 ? 0 : TopOf(group));
        TweakScroll.UpdateLayout();
        _heldAt = TweakScroll.VerticalOffset;
        foreach (var o in _jumps) o.Here = o == j;
    }

    /// <summary>The group in view is marked as you scroll.</summary>
    void OnTweakScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (_jumps.Count == 0 || !TweakPanel.IsVisible || _heldAt >= 0 && Math.Abs(TweakScroll.VerticalOffset - _heldAt) < 1) return;
        _heldAt = -1;
        var here = 0;
        for (var i = 1; i < _jumps.Count; i++)
            if (GroupAt(i) is { } g && TopOf(g) <= TweakScroll.VerticalOffset + 60) here = i; else break;
        if (TweakScroll.ScrollableHeight > 0 && TweakScroll.VerticalOffset >= TweakScroll.ScrollableHeight - 1) here = _jumps.Count - 1;
        foreach (var j in _jumps) j.Here = j.Index == here;
    }

    // ------------------------------------------------------------------ the search page: your last searches

    const int MostSearches = 6;

    /// <summary>Keeps what you searched for when you leave the page, if it found something. It stays on this PC.</summary>
    void RememberSearch()
    {
        var q = SearchAllBox.Text.Trim();
        if (CheckMode || q.Length < 2 || q.Length > 60 || q == _justSetting || SearchAllList.Items.Count == 0) return;
        _settings.RecentSearches = WithNewest(_settings.RecentSearches, q, MostSearches);
        _settings.Save();
    }

    /// <summary>The list with this one on top, once, and no longer than it may be.</summary>
    internal static List<string> WithNewest(List<string> list, string newest, int most) =>
        list.Where(x => !x.Equals(newest, StringComparison.OrdinalIgnoreCase)).Prepend(newest).Take(most).ToList();

    void ShowSearches(bool empty)
    {
        var past = CheckMode ? new() { "drivers", "game mode", "DNS", "taskbar" } : _settings.RecentSearches;
        SearchPast.ItemsSource = empty ? past.ToList() : null;
        SearchPastPart.Visibility = empty && past.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnSearchAgain(object sender, RoutedEventArgs e)
    {
        SearchAllBox.Text = (string)((FrameworkElement)sender).DataContext;
        SearchAllBox.Focus();
        SearchAllBox.CaretIndex = SearchAllBox.Text.Length;
    }

    void OnForgetSearches(object sender, RoutedEventArgs e)
    {
        if (CheckMode) return;
        _settings.RecentSearches.Clear();
        _settings.Save();
        ShowSearches(true);
        SearchAllBox.Focus();
    }

    // ------------------------------------------------------------------ the search page: one kind of result at a time

    string _searchKind = ShowAll;

    void ShowSearchKinds(List<Place> places, int settings)
    {
        var kinds = new[] { PlaceSearch.Settings, PlaceSearch.Pages, PlaceSearch.ToolsPart, PlaceSearch.AppsPart }
            .Select(k => (Kind: k, Count: k == PlaceSearch.Settings ? settings : places.Count(p => PlaceSearch.Part(p.Kind) == k))).Where(k => k.Count > 0).ToList();
        if (_searchKind != ShowAll && kinds.All(k => k.Kind != _searchKind)) _searchKind = ShowAll;
        SearchKindBar.Visibility = kinds.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        SearchKinds.Children.Clear();
        foreach (var (kind, count) in kinds.Prepend((ShowAll, 0)))
        {
            var b = new RadioButton { Style = (Style)FindResource("FilterKey"), GroupName = "searchkind", Content = count > 0 ? $"{kind} {count}" : kind, Tag = kind, IsChecked = kind == _searchKind };
            b.Click += (_, _) => { if (_searchKind == (string)b.Tag) return; _searchKind = (string)b.Tag; RunGlobalSearch(); };
            SearchKinds.Children.Add(b);
        }
    }

    // for the tests
    internal List<object> CheckRows => _rows;
    internal double CheckTopOf(int i) => GroupAt(i) is { } g ? TopOf(g) - TweakScroll.VerticalOffset : double.NaN;

    static T? Find<T>(DependencyObject at) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++)
        {
            var child = VisualTreeHelper.GetChild(at, i);
            if (child is T hit) return hit;
            if (Find<T>(child) is { } deeper) return deeper;
        }
        return null;
    }
}
