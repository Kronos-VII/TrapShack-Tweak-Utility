using System.Windows;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>One line of the search for the setting behind a problem, with up to two buttons. The filled one is what to do next.</summary>
public sealed record HuntVM(string Title, string Sub, string Glyph) : IFindable
{
    public string First { get; init; } = "";
    public HuntDo FirstDo { get; init; }
    public string Main { get; init; } = "";
    public HuntDo MainDo { get; init; }
    /// <summary>Two answers are worth the same, so neither is filled.</summary>
    public bool Even { get; init; }
    public bool HasFirst => First != "";
    public bool HasMain => Main != "" && !Even;
    public bool HasSecond => Main != "" && Even;
    public string? Tip { get; init; }
    public string FirstName => $"{First}. {Title}";
    public string MainName => $"{Main}. {Title}";
    public bool Now { get; init; }
    string IFindable.Words => Title + "\n" + Sub;
}

/// <summary>A setting the search found, with a button that switches it on again.</summary>
public sealed class FoundVM(TweakVM setting, string sub, bool example = false) : Notify
{
    public TweakVM Setting { get; } = setting;
    public string Title => Setting.Title;
    public string Glyph => Setting.RowGlyph;
    bool IsOn => Setting.IsOn && !example;
    public string Sub => IsOn ? "It's back on, so the problem can come back too." : sub;
    public string Button => IsOn ? "Switch off" : "Switch back on";
    public void Refresh() { Raise(nameof(Sub)); Raise(nameof(Button)); }
}

/// <summary>"Find the setting that causes a problem" on the Repair tools page. The rounds are switched by MainWindow.Hunt.cs.</summary>
public partial class UtilitiesPage
{
    internal const string HuntKey = "Find the setting that causes a problem";
    /// <summary>For the pictures only: a search that isn't really running.</summary>
    CauseHunt? _huntExample;
    CauseHunt? Hunt => MainWindow.CheckMode ? _huntExample : _host!.Cfg.Hunt;

    string NameOf(string id) => _host!.AllSettings.FirstOrDefault(v => v.T.Id == id)?.Title ?? "A setting that is no longer in the app";

    List<object> HuntRows()
    {
        var rows = Hunt is not { } h ? HuntIdle() : h.Over && h.SetAt != null ? HuntResult(h) : HuntRound(h);
        var untested = Hunt?.Untested ?? (MainWindow.CheckMode ? new() : _host!.HuntSettings.Not.Select(v => v.T.Id).ToList());
        if (untested.Count > 0 && (Hunt is not { } now || !(now.Over && now.Next().Kind == HuntKind.Found)))
            rows.Add(new HuntVM($"{Words.Count(untested.Count, "setting")} can't be tested", $"Left on the whole time: {Words.Names(untested.Select(NameOf))}.", "\uE946")
                { Tip = string.Join("\n", untested.Select(NameOf)) });
        return rows;
    }

    List<object> HuntIdle()
    {
        if (MainWindow.CheckMode) return Idle(143, CauseHunt.Rounds(143));
        var test = _host!.HuntSettings.Test;
        return Idle(test.Count, CauseHunt.Rounds(CauseHunt.Start(test.Select(v => v.T), Array.Empty<string>()).Groups.Count));

        static List<object> Idle(int settings, int rounds) => settings == 0
            ? new() { new HuntVM("There is nothing to test", "TrapShack has no settings on that it changed and can switch off for a test.", "\uE946") }
            : new()
            {
                new HuntVM($"{Words.Count(settings, "setting")} to test", rounds == 1 ? "One round is enough. Start while the problem is there." : $"It takes about {rounds} rounds. Start while the problem is there.", "\uE721")
                    { Main = "Start", MainDo = HuntDo.Start },
                new HuntVM("How it works", "Your settings go off, you say whether the problem is gone, and each answer halves what is left. At the end only the one that causes it stays off.", "halves"),
            };
    }

    List<object> HuntRound(CauseHunt h)
    {
        var step = h.Next();
        var rows = new List<object>();
        var off = step.Off.Sum(i => h.Groups[i].Count);
        if (h.SetAt == null)
            rows.Add(new HuntVM(h.Note == null ? "This round wasn't finished" : "This round isn't ready", h.Note ?? "TrapShack or the PC stopped while settings were being switched.", "\uE7BA") { Main = "Try again", MainDo = HuntDo.Retry, Now = true });
        else if (h.WaitsForRestart())
            rows.Add(new HuntVM("Restart the PC for this round", "Some of these settings only count after a restart. Open TrapShack again afterwards and it carries on here.", "again")
                { First = "Already done", FirstDo = HuntDo.Restarted, Main = "Restart now", MainDo = HuntDo.Retry, Now = true });
        else
            rows.Add(new HuntVM("Is the problem gone?", h.Note ?? (step.Confirms ? $"Only {Words.Names(step.Off.SelectMany(i => h.Groups[i]).Select(NameOf), 2)} {(off == 1 ? "is" : "are")} off now. This round makes sure."
                    : h.Answers.Count == 0 ? $"All {off} tested settings are off. Use the PC until you know." : $"{Words.Count(off, "setting")} {(off == 1 ? "is" : "are")} off, the rest is on. Use the PC until you know."), "help")
                { First = "Still there", FirstDo = HuntDo.Still, Main = "It's gone", MainDo = HuntDo.Gone, Even = true, Now = true });

        if (h.Answers.Count > 0)
            rows.Add(new HuntVM("Not sure about your last answer?", $"You said the problem was {(h.Answers[^1] ? "gone" : "still there")}. This sets that round up again.", "\uE81C") { First = "Go back a round", FirstDo = HuntDo.Back });
        rows.Add(new HuntVM("Stop looking", "Puts every tested setting back on.", "off") { First = "Stop", FirstDo = HuntDo.Stop });

        var left = h.Groups.Skip(step.From).Take(step.To - step.From).SelectMany(g => g).ToList();
        if (h.Answers.Count > 0 && left.Count is > 1 and <= 8)
        {
            rows.Add(new RowHead("It can still be one of these"));
            rows.AddRange(left.Select(id => _host!.AllSettings.FirstOrDefault(v => v.T.Id == id)).OfType<TweakVM>().Select(v => new HuntVM(v.Title, v.Summary, v.RowGlyph)));
        }
        return rows;
    }

    List<object> HuntResult(CauseHunt h)
    {
        var step = h.Next();
        var tested = h.All().Count();
        if (step.Kind == HuntKind.Found)
        {
            var found = step.Off.SelectMany(i => h.Groups[i]).Select(id => _host!.AllSettings.FirstOrDefault(v => v.T.Id == id)).OfType<TweakVM>().ToList();
            var rows = new List<object> { new HuntVM(found.Count == 1 ? "Found it" : $"Found {found.Count} settings",
                (found.Count == 1 ? "With only this one off, the problem was gone." : step.Off.Count == 1 ? "They share something in Windows, so they only go off together. With them off, the problem was gone." : "The problem was only gone with all of these off.") +
                " Your other settings are back on.", "tick") { Main = "Done", MainDo = HuntDo.Stop, Now = true } };
            rows.AddRange(found.Select(v => new FoundVM(v, "It's off, and Apply recommended leaves it off.", MainWindow.CheckMode)));
            return rows;
        }
        var none = new List<object>
        {
            step.Kind == HuntKind.Unsure
                ? new HuntVM("The answers point to too many settings", "That happens when a problem comes and goes by itself. Everything is back on. Try again once you can bring the problem up every time.", "\uE946") { Main = "Done", MainDo = HuntDo.Stop, Now = true }
                : new HuntVM(tested == 1 ? "The tested setting doesn't cause it" : $"None of the {tested} tested settings causes it", "The problem was there with all of them off, so it comes from something else. Everything is back on.", "tick") { Main = "Done", MainDo = HuntDo.Stop, Now = true },
        };
        if (_all.FirstOrDefault(v => v.Tool.Id == "diagnose-pc") is { } next) { none.Add(new RowHead("What to try next")); none.Add(next); }
        return none;
    }

    /// <summary>The header says how far the search is, and it stays open while one runs.</summary>
    void HuntHeader()
    {
        if (SectionOf(HuntKey) is not { } s) return;
        var h = Hunt;
        var busy = h != null && !(h.Over && h.SetAt != null);
        s.Pinned = busy;
        s.Hot = h != null;
        s.Level = busy ? Math.Clamp((double)h!.Answers.Count / (h.Answers.Count + Math.Max(1, h.Next().RoundsLeft)), 0, 1) : -1;
        s.Figure = h == null ? "Not started" : !busy ? h.Next().Kind == HuntKind.Found ? "Found" : "Finished"
                 : h.Over ? "Last step" : h.Next().RoundsLeft <= 1 ? "Last round" : $"Round {h.Round} of about {h.Answers.Count + h.Next().RoundsLeft}";
    }

    public void OpenHunt()
    {
        if (Search.Text.Length > 0) Search.Text = ""; else Rebuild();
        SectionDeck.Mark(ToHunt());
    }

    /// <summary>Opens the section with its first row, the question, in full view.</summary>
    FrameworkElement? ToHunt() => Deck.GoTo(HuntKey, SectionOf(HuntKey)!.Items[0]);

    void OnHuntFirst(object sender, RoutedEventArgs e) { if (((FrameworkElement)sender).DataContext is HuntVM vm) HuntDoes(vm.FirstDo); }

    void OnHuntMain(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not HuntVM vm || _host == null) return;
        if (_host.Cfg.Hunt?.WaitsForRestart() != true || vm.MainDo != HuntDo.Retry) { HuntDoes(vm.MainDo); return; }
        if (_host.Busy || _running || MainWindow.CheckMode) return;
        if (Dialogs.Confirm(_host.Win, "Restart the PC now?", "Open TrapShack again afterwards and the search carries on.\n\n" + Restarting.SaveFirst, "Restart now", "Later"))
            Restarting.Now("testing which setting causes the problem");
    }

    async void HuntDoes(HuntDo what)
    {
        if (_host == null || _running || MainWindow.CheckMode || _host.Busy) return;
        await _host.HuntAsync(what);
        Rebuild();
        if (Hunt != null) ToHunt();
    }

    async void OnFound(object sender, RoutedEventArgs e)
    {
        if (_host == null || _running || MainWindow.CheckMode || _host.Busy || ((FrameworkElement)sender).DataContext is not FoundVM vm) return;
        await _host.SwitchAsync(vm.Setting, !vm.Setting.IsOn);
        vm.Refresh();
    }

    /// <summary>For the pictures: a search at a given point. Nothing is switched.</summary>
    internal void ShowHuntExample(string at)
    {
        var some = _host!.AllSettings.Where(v => CauseHunt.CanTest(v.T) && v.PageKey is "gaming" or "privacy").Take(143).Select(v => v.T).ToList();
        var h = CauseHunt.Start(some, new[] { "clean.bitlocker", "ai.recall-feature" });
        h.SetAt = DateTime.Now;
        void Answer(params bool[] a) => h.Answers.AddRange(a);
        switch (at)
        {
            case "round": Answer(true, false, true); break;
            case "restart": Answer(true); h.NeedsRestart = true; break;
            case "few": Answer(true); while (h.Next() is { } s && s.To - s.From > 5) Answer(s.From % 2 == 0); break;
            case "found": while (!h.Over) Answer(h.Answers.Count != 2); break;
            case "none": Answer(false); break;
            default: h = null!; break;
        }
        _huntExample = h;
        Rebuild();
        ToHunt();
    }
}
