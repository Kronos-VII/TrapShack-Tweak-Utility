using System.Windows;
using System.Windows.Controls;
using TrapShack.Core;
using TrapShack.Ui;

namespace TrapShack;

/// <summary>System info: a section for each part of the PC.</summary>
public partial class MainWindow
{
    SectionDeck _sysDeck = null!, _setDeck = null!;
    List<SectionVM> _specs = new();
    List<InfoSection>? _specsOf;

    static string UpNow => FormatUptime(TimeSpan.FromMilliseconds(Environment.TickCount64));

    /// <summary>Shows what was read. The same reading again only moves the time since the last restart along.</summary>
    void ShowSpecs(List<InfoSection> info)
    {
        SysLoading.Visibility = Visibility.Collapsed;
        PcCardBtn.IsEnabled = CopySpecsBtn.IsEnabled = info.Count > 1;
        if (ReferenceEquals(info, _specsOf))
        {
            foreach (var r in _specs.SelectMany(s => s.Items).OfType<SpecRow>().Where(r => r.Label.StartsWith(SpecSections.RestartLabel))) r.Label = $"{SpecSections.RestartLabel}, {UpNow} ago";
            return;
        }
        _specsOf = info;
        _specs = SpecSections.From(info, _sys, CheckMode ? "GAMING-PC" : Environment.MachineName, UpNow);
        FitSpecs();
    }

    void FitSpecs()
    {
        var q = SysSearch.Text.Trim();
        SysSearchHint.Visibility = SysSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        bool Hit(string text) => text.Contains(q, StringComparison.OrdinalIgnoreCase);
        var shown = q.Length == 0 ? _specs : _specs
            .Select(s => Hit(s.Title) || Hit(s.About) || Hit(s.Figure) ? s : new SectionVM(s.Title, s.Items.Where(r => r is IFindable f && Hit(f.Words)).ToList(), s.Glyph, s.About) { Figure = s.Figure })
            .Where(s => s.Items.Count > 0).ToList();
        SysNone.Visibility = _specs.Count > 0 && shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SpecList.ItemsSource = shown;
        _sysDeck.Use("", shown, q.Length > 0);
    }

    void OnSysSearch(object sender, TextChangedEventArgs e) { if (_sysDeck == null) return; FitSpecs(); SysScroll.ScrollToTop(); }
    void OnSysSearchClear(object sender, RoutedEventArgs e) => SysSearch.Text = "";
}
