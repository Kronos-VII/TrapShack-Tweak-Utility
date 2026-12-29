using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using TrapShack.Core;
using TrapShack.Ui;

namespace TrapShack;

/// <summary>Finding your way in a long list of settings: showing only some of them, and the search page.</summary>
public partial class MainWindow
{
    const string ShowAll = "All", ShowOn = "On", ShowOff = "Off", ShowRecommended = "Recommended";
    string _show = ShowAll;

    /// <summary>Does this row belong in the list when only some are shown? What this PC doesn't have is only under All.</summary>
    internal static bool Fits(object row, string show) => show == ShowAll || row switch
    {
        TweakVM { T.OneShot: true } once => show == ShowRecommended && once.V.Fit == Fit.Recommended,   // neither on nor off
        TweakVM v => v.FitKind != nameof(Fit.Unavailable) && (show == ShowOn ? v.IsOn : show == ShowOff ? !v.IsOn : v.V.Fit == Fit.Recommended),
        ChoiceVM c => c.CanPick && (show == ShowOn ? c.IsChanged : show == ShowOff ? !c.IsChanged : c.Options.Any(o => o.Vm.V.Fit == Fit.Recommended)),
        _ => false,
    };

    /// <summary>The sections with only the rows that fit.</summary>
    static List<PaneGroup> Only(List<PaneGroup> groups, string show) => show == ShowAll ? groups
        : groups.Select(g => new PaneGroup(g.Tab, g.Title, g.Rows.Where(r => Fits(r, show)).ToList(), g.Rows)).Where(g => g.Rows.Count > 0).ToList();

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
    internal SectionDeck CheckDeck => _deck;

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
