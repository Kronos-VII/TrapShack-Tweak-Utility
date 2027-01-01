using System.Windows;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>One thing that can stop working, as a row.</summary>
public sealed class TroubleVM : DetailRow
{
    public override Details Details => new(Title, Sub, new DetailPart("How it works", "Open it to see which of your settings can cause this, each with a button that undoes it and puts it back."));
    public required Trouble Trouble { get; init; }
    public int On { get; init; }
    public string Title => Trouble.Title;
    public string Glyph => Trouble.Glyph;
    public string Sub => On == 0 ? "None of the settings you have on can cause this." : $"{Words.Count(On, "setting")} you have on can play a part.";
}

/// <summary>A setting that can be behind the problem, with one button that undoes it and puts it back.</summary>
public sealed class CauseVM : DetailRow
{
    public override Details Details => new(Title, Sub, new("What the setting does", Setting.Summary), new("Trying it", Undone ? "Put it back if it wasn't this." : "Undo it, try again, and put it back if nothing changed."));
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
    bool NeedsRestart => CauseHunt.AsksRestart(Setting.T);
    public void Refresh() { Undone = !Setting.IsOn; Raise(nameof(Undone)); Raise(nameof(Sub)); Raise(nameof(Button)); Raise(nameof(Details)); }
}

/// <summary>A step that isn't a setting: Windows' own page for the thing.</summary>
public sealed record StepVM(string Title, string Sub, string Glyph, string Target);

/// <summary>The way to the search through all settings, for when none of the rows above was it.</summary>
public sealed record HuntLinkVM(string Title, string Sub, string Glyph);

/// <summary>The problem that was picked: its name, and what to do with the rows under it.</summary>
public sealed record PickedVM(string Title, string Sub, string Glyph);

/// <summary>A small title between rows. <paramref name="Lines"/>: the rows under it, so a search that leaves one of them leaves the title too.</summary>
public sealed record RowHead(string Text, string? Count = null, List<object>? Lines = null) : IFindable
{
    string IFindable.Words => Text + "\n" + string.Join("\n", (Lines ?? new()).OfType<IFindable>().Select(l => l.Words));
}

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
    List<object> TroubleRows()
    {
        var rows = new List<object>();
        if (_trouble is not { } t)
        {
            foreach (var (title, keys) in Troubles.Parts)
            {
                rows.Add(new RowHead(title));
                rows.AddRange(keys.Select(k => Row(Troubles.All.First(p => p.Key == k))));
            }
            return rows;
        }
        return Picked(t, CausesOf(t).Select(c => new CauseVM(c.Setting, c.Cause.Why, !c.Setting.IsOn)).ToList());
    }

    List<object> Picked(Trouble t, List<CauseVM> causes)
    {
        var rows = new List<object> { new PickedVM(t.Title, causes.Count == 0 ? "None of the settings you have on can cause this. Try the steps below." : "Likeliest first. Undo one, try again, and put it back if it didn't help.", t.Glyph) };
        if (causes.Count > 0)
        {
            rows.Add(new RowHead("Settings that can play a part"));
            rows.AddRange(causes);
        }
        rows.Add(new RowHead(causes.Count > 0 ? "If that didn't help" : "What to try"));
        rows.AddRange(t.Tools.Select(id => _all.FirstOrDefault(v => v.Tool.Id == id)).Where(v => v != null)!);
        if (t.Open != null) rows.Add(new StepVM(t.OpenLabel, "Check that it is turned on and set up there.", "\uE713", t.Open));
        rows.Add(new HuntLinkVM("Still not found?", "Test all of your settings and narrow it down to the one that causes it.", "\uE721"));
        return rows;
    }

    void OnTroubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => OnPickTrouble(sender, e);
    void OnPickTrouble(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is TroubleVM vm) OpenTrouble(vm.Trouble.Key);
    }

    public void OpenTrouble(string key)
    {
        _trouble = Troubles.All.First(t => t.Key == key);
        ShowPicked();
    }

    void OnHuntLink(object sender, RoutedEventArgs e) => OpenHunt();

    void OnTroubleBack(object sender, RoutedEventArgs e) { _trouble = null; ShowPicked(); }

    void ShowPicked()
    {
        if (Search.Text.Length > 0) Search.Text = ""; else Rebuild();
        if (Deck.GoTo(TroubleKey) is { } shown) Fx.Appear(shown);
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
    }

    void OnStep(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is StepVM s && !CommandRunner.Open(s.Target) && _host != null)
            Dialogs.Info(_host.Win, s.Title, "Windows couldn't open this on this PC.");
    }

    /// <summary>The page is opened again: settings may have been switched elsewhere meanwhile.</summary>
    public void Reopened() { if (_host != null) Rebuild(); }

    /// <summary>For the pictures: the list, or one problem with the settings that can cause it, whatever this PC has on.</summary>
    internal void ShowTroubleExample(string? key)
    {
        _trouble = key == null ? null : Troubles.All.First(t => t.Key == key);
        ShowPicked();
        if (_trouble is { } t) SectionOf(TroubleKey)!.Items = Picked(t, t.Causes.Take(4).Select((c, i) => new CauseVM(_host!.AllSettings.First(v => v.T.Id == c.Id), c.Why, i == 1)).ToList());
    }
}
