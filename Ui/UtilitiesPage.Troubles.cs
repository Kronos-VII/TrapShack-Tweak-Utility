using System.Windows;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>One thing that can stop working, as a row.</summary>
public sealed class TroubleVM
{
    public required Trouble Trouble { get; init; }
    public int On { get; init; }
    public string Title => Trouble.Title;
    public string Glyph => Trouble.Glyph;
    public string Sub => On == 0 ? "None of the settings you have on can cause this." : $"{Words.Count(On, "setting")} you have on can play a part.";
}

/// <summary>A setting that can be behind the problem, with one button that undoes it and puts it back.</summary>
public sealed class CauseVM : Notify
{
    readonly string _why;
    public CauseVM(TweakVM setting, string why, bool undone) { Setting = setting; _why = why; Undone = undone; }
    public TweakVM Setting { get; }
    public string Title => Setting.Title;
    public string Glyph => Setting.RowGlyph;
    /// <summary>It was on when you came looking, and you undid it here.</summary>
    public bool Undone { get; private set; }
    public string Sub => !Undone ? _why
        : NeedsRestart ? "Undone. Restart the PC, then try again. If it didn't help, put it back." : "Undone. Try again now. If it didn't help, put it back.";
    /// <summary>Removed Windows apps only come back from the Store.</summary>
    public string Button => Undone ? "Put it back" : Setting.T.StoreRestore ? "Open Store" : "Undo";
    bool NeedsRestart => Setting.T.RestartRequired || Setting.T.SignOutRequired || Setting.T.Actions.OfType<ServiceAction>().Any();
    public void Refresh() { Undone = !Setting.IsOn; Raise(nameof(Undone)); Raise(nameof(Sub)); Raise(nameof(Button)); }
}

/// <summary>A step that isn't a setting: Windows' own page for the thing.</summary>
public sealed record StepVM(string Title, string Sub, string Glyph, string Target);

/// <summary>A small title between rows.</summary>
public sealed record RowHead(string Text, string? Count = null);

/// <summary>The same with a few words on the right that say what the rows under it have in common.</summary>
public sealed record GroupHead(string Text, string Count, string About);

/// <summary>
/// "Something stopped working?" on the Repair tools page: pick what is wrong, see which of the settings you have on can
/// cause it, and undo one at a time. Undoing is the same as using the setting's own switch.
/// </summary>
public partial class UtilitiesPage
{
    const string TroubleKey = "Something stopped working?";
    Trouble? _trouble;

    /// <summary>Undone here within the last week, so it can be put back from here: many need a restart before you know whether it helped.</summary>
    bool UndoneHere(string id) => _host!.Cfg.TroubleUndone.TryGetValue(id, out var at) && !Age.Over(at, TimeSpan.FromDays(7));

    IEnumerable<(TweakVM Setting, Cause Cause)> CausesOf(Trouble t)
    {
        var all = _host!.AllSettings;
        foreach (var c in t.Causes)
            if (all.FirstOrDefault(v => v.T.Id == c.Id) is { } vm && !vm.T.OneShot && (vm.IsOn || UndoneHere(c.Id))) yield return (vm, c);
    }

    TroubleVM Row(Trouble t) => new() { Trouble = t, On = CausesOf(t).Count(c => c.Setting.IsOn) };

    static bool Matches(Trouble t, string q) => t.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || q.Length > 2 && t.Words.Contains(q, StringComparison.OrdinalIgnoreCase);

    /// <summary>The list of problems, or the one that was picked.</summary>
    void FillTroubles(List<object> rows)
    {
        PaneGlyph.Glyph = "\uE897";
        if (_trouble is not { } t)
        {
            PaneTitle.Text = TroubleKey;
            PaneDesc.Text = Words.Line("Pick what is wrong, to see whether one of your settings can cause it");
            foreach (var (title, keys) in Troubles.Parts)
            {
                rows.Add(new RowHead(title));
                rows.AddRange(keys.Select(k => Row(Troubles.All.First(p => p.Key == k))));
            }
            Chapter.Total(ChapterBig, Troubles.All.Length, "problem", "problems");
            return;
        }

        PaneGlyph.Glyph = t.Glyph;
        PaneTitle.Text = t.Title;
        var causes = CausesOf(t).ToList();
        var on = causes.Count(c => c.Setting.IsOn);
        PaneDesc.Text = Words.Line(causes.Count == 0 ? "None of the settings you have on can cause this. Try the steps below."
            : "Likeliest first. Undo one, try again, and put it back if it didn't help.");
        if (causes.Count > 0)
        {
            rows.Add(new RowHead("Settings that can play a part"));
            rows.AddRange(causes.Select(c => new CauseVM(c.Setting, c.Cause.Why, !c.Setting.IsOn)));
        }
        rows.Add(new RowHead(causes.Count > 0 ? "If that didn't help" : "What to try"));
        rows.AddRange(t.Tools.Select(id => _all.FirstOrDefault(v => v.Tool.Id == id)).Where(v => v != null)!);
        if (t.Open != null) rows.Add(new StepVM(t.OpenLabel, "Check that it is turned on and set up there.", "\uE713", t.Open));
        Chapter.Total(ChapterBig, on, "setting", "settings");
    }

    void OnPickTrouble(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is TroubleVM vm) OpenTrouble(vm.Trouble.Key);
    }

    public void OpenTrouble(string key)
    {
        _trouble = Troubles.All.First(t => t.Key == key);
        _key = TroubleKey;
        if (Search.Text.Length > 0) Search.Text = ""; else Rebuild();
        Scroller.ScrollToTop();
        Fx.Appear(Scroller);
    }

    void OnTroubleBack(object sender, RoutedEventArgs e)
    {
        _trouble = null;
        Rebuild();
        Scroller.ScrollToTop();
        Fx.Appear(Scroller);
    }

    async void OnCause(object sender, RoutedEventArgs e)
    {
        if (_host == null || _host.Busy || _running || MainWindow.CheckMode || ((FrameworkElement)sender).DataContext is not CauseVM vm) return;
        var wasOn = vm.Setting.IsOn;
        await _host.SwitchAsync(vm.Setting, !wasOn);
        if (vm.Setting.IsOn == wasOn) return;   // declined, or Windows kept it
        var undone = _host.Cfg.TroubleUndone;
        foreach (var old in undone.Keys.Where(id => !UndoneHere(id)).ToList()) undone.Remove(old);
        if (wasOn) undone[vm.Setting.T.Id] = DateTime.Now; else undone.Remove(vm.Setting.T.Id);
        _host.Cfg.Save();
        vm.Refresh();
        if (_trouble != null) Chapter.Total(ChapterBig, CausesOf(_trouble).Count(c => c.Setting.IsOn), "setting", "settings");
    }

    void OnStep(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is StepVM s && !CommandRunner.Open(s.Target) && _host != null)
            Dialogs.Info(_host.Win, s.Title, "Windows couldn't open this on this PC.");
    }

    /// <summary>The page is opened again: settings may have been switched elsewhere meanwhile.</summary>
    public void Reopened() { if (_key == TroubleKey && _host != null) Rebuild(); }

    /// <summary>For the pictures: the list, or one problem with the settings that can cause it, whatever this PC has on.</summary>
    internal void ShowTroubleExample(string? key)
    {
        _key = TroubleKey;
        _trouble = key == null ? null : Troubles.All.First(t => t.Key == key);
        Rebuild();
        if (_trouble is not { } t) return;
        var rows = new List<object> { new RowHead("Settings that can play a part") };
        rows.AddRange(t.Causes.Take(4).Select((c, i) => new CauseVM(_host!.AllSettings.First(v => v.T.Id == c.Id), c.Why, i == 1)));
        rows.Add(new RowHead("If that didn't help"));
        rows.AddRange(t.Tools.Select(id => _all.First(v => v.Tool.Id == id)));
        if (t.Open != null) rows.Add(new StepVM(t.OpenLabel, "Check that it is turned on and set up there.", "\uE713", t.Open));
        PaneDesc.Text = Words.Line("Likeliest first. Undo one, try again, and put it back if it didn't help.");
        Pane.Show(Rows, ListPart, PanelGroup.Of(rows));
        Chapter.Total(ChapterBig, 3, "setting", "settings");
    }
}
