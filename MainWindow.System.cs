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
        ShowSpecStats(info);
        FitSpecs();
    }

    /// <summary>The parts people ask about, on top. One that couldn't be read is left out.</summary>
    void ShowSpecStats(List<InfoSection> info)
    {
        string Row(string title, params string[] labels) => info.FirstOrDefault(s => s.Title.StartsWith(title)) is { } s
            ? string.Join(", ", labels.Select(l => s.Rows.FirstOrDefault(r => r.Label == l)?.Value.Split('\n')[0] ?? "").Where(v => v.Length > 0)) : "";
        void Card(StatCard card, string title, string says)
        {
            card.Figure = _specs.FirstOrDefault(s => s.Title.StartsWith(title))?.Figure ?? "";
            card.Says = says;
            card.Visibility = card.Figure.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        Card(StatCpu, "Processor", Row("Processor", "Cores"));
        Card(StatGpu, "Graphics", Row("Graphics", "VRAM") is { Length: > 0 } vram ? vram + " of memory" : "");
        Card(StatRam, "Memory", Row("Memory", "Speed"));
        Card(StatDisk, "Storage", info.FirstOrDefault(s => s.Title == "Storage")?.Sub ?? "");
        Card(StatOs, "Operating system", Row("Operating system", "Version") is { Length: > 0 } v ? "Version " + v : "");
    }

    void FitSpecs()
    {
        var q = SysSearch.Text.Trim();
        SysSearchHint.Visibility = SysSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        bool Hit(string text) => text.Contains(q, StringComparison.OrdinalIgnoreCase);
        var shown = q.Length == 0 ? _specs : _specs
            .Select(s => Hit(s.Title) || Hit(s.About) || Hit(s.Figure) ? s : new SectionVM(s.Title, s.Items.Where(r => r is IFindable f && Hit(f.Words)).ToList(), s.Glyph, s.About) { Figure = s.Figure, Across = s.Across })
            .Where(s => s.Items.Count > 0).ToList();
        SysNone.Visibility = _specs.Count > 0 && shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SpecList.ItemsSource = shown;
        SysStats.Visibility = q.Length == 0 && _specs.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        _sysDeck.Use("", shown, q.Length > 0);
    }

    void OnSysSearch(object sender, TextChangedEventArgs e) { if (_sysDeck == null) return; FitSpecs(); SysScroll.ScrollToTop(); }
    void OnSysSearchClear(object sender, RoutedEventArgs e) => SysSearch.Text = "";
}
