using System.Windows;
using TrapShack.Core;
using TrapShack.Ui;

namespace TrapShack;

/// <summary>Custom setup, opened from the Dashboard: what it lists, and how what is ticked there is applied.</summary>
public partial class MainWindow
{
    void OnHomeCustom(object sender, RoutedEventArgs e) => SelectNav("custom");

    void OnHomeCardsSized(object sender, SizeChangedEventArgs e) { if (e.WidthChanged) ShowCustomWord(); }

    /// <summary>On a small window with settings left to apply, the Dashboard's card has room for the button's star only.</summary>
    void ShowCustomWord()
    {
        var tight = ApplyAllButton.Visibility == Visibility.Visible && HomeCards.ActualWidth is > 0 and < 1510;
        HomeCustomWord.Visibility = tight ? Visibility.Collapsed : Visibility.Visible;
        HomeCustomBtn.Padding = new Thickness(tight ? 10 : 16, 0, tight ? 10 : 16, 0);
    }

    void SetUpCustom(CustomPage page)
    {
        page.Init(new(Shares, ApplyCustomAsync, ticked => SaveTicks(this, ticked), ((IPageHost)this).GoTo));
        Activated += (_, _) => { if (_open == "custom" && page.Waits && !_busy) _ = page.LookAsync(true); };   // back from OneDrive's settings, or a new browser
        DebloatAppsPanel.Counted += _ => { if (_open == "custom" && !page.HasApps(DebloatAppsPanel.SafeToRemove)) page.Fill(CustomRows()); };   // the apps are read after the page opened
    }

    void FillCustom()
    {
        CustomPanel.Fill(CustomRows());
        _ = CustomPanel.LookAsync();
        _ = DebloatAppsPanel.LoadAsync();
    }

    /// <summary>
    /// What Custom setup offers: everything recommended that is still to do, on every page and Customization too; the optional
    /// settings that are off; and the Windows apps that are safe to remove. What has a downside
    /// is there too, says so, and is never ticked by a button. What this PC can't use is left out.
    /// </summary>
    /// <param name="fresh">For the pictures and tests: as on a PC where nothing was done yet.</param>
    internal List<CustomRowVM> CustomRows(bool fresh = false)
    {
        static bool Default(TweakVM v) => v.T.ChoiceLabel is { } label && label.Contains("default", StringComparison.OrdinalIgnoreCase);
        // the drop-down a setting is an option of, as its own page has it
        var groups = _vms.Where(v => v.T.ChoiceGroup != null).GroupBy(v => v.T.ChoiceGroup!).ToDictionary(g => g.Key, g => new ChoiceVM(g.Key, g));
        return _vms.Where(v => (fresh || !v.IsOn && v.CanToggle) && (v.V.Fit == Fit.Recommended ? fresh || !(v.T.OneShot && CleanUpDone(v.T)) : v.V.Fit is Fit.Optional or Fit.Caution && !v.T.OneShot && (!Default(v) || v.T.ChoiceGroup != null)))
            .Select(v => new CustomRowVM(v, v.T.Id == "clean.bitlocker" ? "Without BitLocker, anyone who gets hold of the drive can read what is on it."
                : v.V.Fit != Fit.Recommended || v.T.Confirm != null ? Downside(v) : TakesPlace(v), v.T.ChoiceGroup is { } of ? groups[of] : null, Careful(v)))
            // Windows' own choice is a way back in a drop-down that has something else to offer, never a row by itself
            .GroupBy(r => (object?)r.Choice ?? r).Where(g => g.Key is not ChoiceVM || g.Any(r => !Default(r.Setting!))).SelectMany(g => g)
            .Concat((fresh ? (IEnumerable<WinAppVM>)WinAppCatalog.All.Select(d => new WinAppVM(d)).Where(DebloatAppsPage.IsSafe).OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase) : DebloatAppsPanel.SafeToRemove).Select(a => new CustomRowVM(a))).ToList();
    }

    /// <summary>It has a real downside: it lowers protection, removes a program, or doesn't suit most PCs.</summary>
    static bool Careful(TweakVM v) => v.V.Fit != Fit.Recommended && (v.V.Fit == Fit.Caution || v.T.Confirm != null || PickList.Shelf(v) is PickList.Security or PickList.Removes);

    string Downside(TweakVM v) => string.Join(" ", new[] { AskFirst(v), v.V.Fit == Fit.Optional && v.NoteWarns && v.V.Note is { } note ? Words.Line(note) : "" }.Where(s => s.Length > 0));

    /// <summary>The settings first, with their backup; then the apps, unless it was stopped.</summary>
    async Task ApplyCustomAsync(List<TweakVM> settings, List<WinAppVM> apps)
    {
        if (_busy || DriversInstalling()) return;
        // one question for all that has a downside, whatever the number; its row said what it is when it was ticked
        var careful = settings.Where(Careful).ToList();
        if (careful.Count > 0 && !Dialogs.Confirm(this, careful.Count == 1 ? careful[0].Title + "?" : $"Apply {careful.Count} bigger changes?", CarefulText(careful), "Apply")) return;
        // the settings were read through on the page; an app that goes is asked about once more, before anything changes
        if (apps.Count > 0)
        {
            if (DebloatAppsPanel.AskRemove(apps) is not { } go) return;
            apps = go;
        }
        if (settings.Count > 0)
        {
            var started = _applies;
            await ApplyRecommendedAsync(null, ticked: settings);
            if (_applies == started || Apply.CancelRequested) return;   // no backup, no changes; and Stop means stop
        }
        if (apps.Count > 0) await DebloatAppsPanel.RemoveAsync(apps);
        FillCustom();
    }

    string CarefulText(List<TweakVM> careful) => careful.Count == 1 ? string.Join("\n\n", new[] { PcFacts.Now.About(careful[0].T.Id)?.Says ?? "", Downside(careful[0]) }.Where(s => s.Length > 0))
        : "These have a downside. Point at the triangle on a row to read it.\n\n" + string.Join("\n", careful.Take(8).Select(v => "\u2022 " + v.Title)) + (careful.Count > 8 ? $"\n\u2022 and {careful.Count - 8} more" : "");

    // for the tests
    internal CustomPage CheckCustom => CustomPanel;
    internal TweakVM? CheckSetting(string id) => _vms.FirstOrDefault(v => v.T.Id == id);
    internal IEnumerable<string> CheckBeside => _beside.Keys;
    internal bool CheckShares(TweakVM a, TweakVM b) => Shares(a, b);

    /// <summary>How many times an apply got as far as changing something.</summary>
    int _applies;
}
