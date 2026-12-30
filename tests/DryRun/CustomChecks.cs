using System.Windows;
using System.Windows.Threading;
using TrapShack.Core;
using TrapShack.Ui;

namespace TrapShack.DryRun;

/// <summary>Custom setup in the real window. What it would apply is only written down here: nothing is applied or removed.</summary>
public static class CustomChecks
{
    public static int Run()
    {
        Log.Dir = System.IO.Directory.CreateTempSubdirectory("trapshack-custom-").FullName;
        System.Reflection.Assembly.SetEntryAssembly(typeof(App).Assembly);
        App.LayoutTest = true;   // never the app's own start: it would meet the copy that is open
        MainWindow.CheckMode = true;
        var problems = new List<string>();
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.InitializeComponent();
        app.DispatcherUnhandledException += (_, e) => { problems.Add("crash: " + e.Exception.Message); e.Handled = true; };
        Dialogs.Intercept = (title, text) => problems.Add($"a pop-up: {title}: {text}");
        app.Dispatcher.BeginInvoke(async () =>
        {
            try { await Walk(problems); }
            catch (Exception ex) { problems.Add("stopped: " + ex); }
            app.Shutdown();
        });
        app.Run();
        foreach (var p in problems) Console.WriteLine("  FAIL: " + p);
        Console.WriteLine(problems.Count == 0 ? "PASSED" : $"FAILED: {problems.Count}");
        Environment.Exit(Math.Min(problems.Count, 100));
        return 0;
    }

    static async Task Settle(Window w)
    {
        await w.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        await Task.Delay(30);
    }

    static async Task Walk(List<string> problems)
    {
        var w = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -8000, Top = 0, Width = 1440, Height = 900, ShowActivated = false, ShowInTaskbar = false };
        w.Show();
        await w.CheckReady.Task;
        void Is(bool ok, string what) { if (!ok) problems.Add(what); }

        // the button on the Dashboard opens it, with nothing ticked and nothing to press
        w.CheckOpen("home"); await Settle(w);
        w.HomeCustomBtn.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); await Settle(w);
        var page = w.CheckCustom;
        Is(page.IsVisible, "the Dashboard's button doesn't open Custom setup");
        for (var i = 0; i < 40; i++) { await Task.Delay(50); await Settle(w); }   // the apps are read after it opened
        var rows = page.CheckRows;
        Is(rows.Count > 20 && rows.All(r => !r.Ticked) && !page.ApplyBtn.IsEnabled, $"it starts with {rows.Count(r => r.Ticked)} of {rows.Count} ticked");

        // only what is off, works here and is safe
        foreach (var r in rows.Where(r => r.Setting != null))
        {
            var v = r.Setting!;
            Is(!v.IsOn && v.CanToggle, $"lists {v.Title}, which is on or can't be used");
            Is(v.V.Fit is Fit.Recommended or Fit.Optional, $"lists {v.Title}, which is {v.V.Fit} here");
            if (v.V.Fit == Fit.Recommended) continue;
            Is(v.T.Confirm == null && !v.NoteWarns && !v.T.OneShot, $"lists {v.Title}, which asks or warns first");
            Is(PickList.Shelf(v) is not (PickList.Security or PickList.Removes), $"lists {v.Title}, which lowers protection or removes a program");
        }
        foreach (var r in rows.Where(r => r.App != null)) Is(WinAppCatalog.IsSafePick(r.App!.Def) && r.App.Def.Tier == RemoveTier.Ok && !r.App.HasWarning, $"lists the app {r.Title}, which isn't safe to remove");
        Is(rows.Where(r => r.Setting != null).Select(r => r.Setting).Distinct().Count() == rows.Count(r => r.Setting != null), "lists something twice");
        // everything recommended that the pages still ask for is here, Customization too
        var asked = w.StillToApply(null).Concat(w.StillToApply(v => v.PageKey == "customize")).Distinct().ToHashSet();
        Is(asked.All(v => rows.Any(r => r.Setting == v && r.IsRecommended)), "leaves out " + string.Join(", ", asked.Where(v => !rows.Any(r => r.Setting == v)).Select(v => v.Title)));
        Is(!rows.Any(r => r.IsRecommended && r.Setting!.T.Id == "cz.always-show-all-system-tray-icons"), "recommends laying out every tray icon");

        // every row has a name, a section, and something to read
        var laid = page.CheckLaid;
        Is(laid.Count == rows.Count && laid.Distinct().Count() == rows.Count, $"shows {laid.Count} of {rows.Count}");
        foreach (var r in rows) Is(r.Title.Length > 0 && r.Sub.Length > 0 && r.Details.Shown.Count > 0, $"{r.Title}: nothing to read");

        // it opens as a short overview, and a drop-down is one row
        Is(page.Deck.Sections.Count > 1 && page.Deck.Sections.All(s => !s.Open), "it doesn't open as an overview");
        var lines = page.Deck.Sections.Cast<SectionVM>().SelectMany(s => s.Items).ToList();
        Is(!lines.OfType<CustomRowVM>().Any(r => r.Setting?.T.ChoiceGroup != null), "an option of a drop-down has a row of its own");
        foreach (var c in lines.OfType<CustomChoiceVM>())
        {
            Is(c.SelectedLabel == CustomChoiceVM.Nothing && c.Options.Count == c.Rows.Count + 1 && c.Details.Shown.Count > 0, $"{c.Title}: the drop-down starts wrong");
            foreach (var o in c.Options.Skip(1)) { c.Choose(o.Row); Is(rows.Where(r => r.Ticked).SequenceEqual(new[] { o.Row! }) && c.SelectedLabel == o.Label && o.IsCurrent && o.Row!.Says == o.Row.Warn, $"{c.Title}: picking {o.Label} ticks something else"); }
            c.Choose(null);
            Is(!rows.Any(r => r.Ticked) && c.Options[0].IsCurrent, $"{c.Title}: No change leaves a tick");
        }

        // what it would apply is caught here
        (List<TweakVM> Settings, List<WinAppVM> Apps)? sent = null;
        page.Init(new(w.CheckShares, (s, a) => { sent = (s, a); return Task.CompletedTask; }, _ => null));
        void Press(System.Windows.Controls.Primitives.ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        HashSet<CustomRowVM> Ticked() => rows.Where(r => r.Ticked).ToHashSet();

        foreach (var (card, kind) in new[] { (page.RecCard, CustomRowVM.Why.Recommended), (page.ExtraCard, CustomRowVM.Why.Extra) })
        {
            var own = rows.Where(r => r.Kind == kind).ToHashSet();
            if (own.Count == 0) { Is(!card.IsEnabled, $"{card.Content} can be pressed with nothing in it"); continue; }
            Press(card); await Settle(w);
            Is(Ticked().SetEquals(own) && card.IsChecked == true, $"{card.Content} ticks {Ticked().Count} instead of {own.Count}");
            own.First().Ticked = false;
            Is(card.IsChecked == (own.Count == 1 ? false : null), $"{card.Content} doesn't show that some are ticked");
            own.First().Ticked = true;
            Press(card); await Settle(w);
            Is(Ticked().Count == 0 && card.IsChecked == false, $"{card.Content} doesn't untick");
        }
        // the same per section, and all of it with one button
        foreach (var s in page.Deck.Sections.Cast<SectionVM>())
        {
            var own = s.Items.SelectMany(i => i is CustomChoiceVM c ? c.Rows : i is CustomRowVM r ? new List<CustomRowVM> { r } : new()).Where(r => r.Kind != CustomRowVM.Why.Own).ToHashSet();
            if (own.Count == 0) { Is(s.Act == "", $"{s.Title} offers to tick nothing"); continue; }
            page.CheckSection(s); Is(Ticked().SetEquals(own) && s.Act == "Untick all", $"{s.Title}: its button ticks {Ticked().Count} instead of {own.Count}");
            page.CheckSection(s); Is(Ticked().Count == 0, $"{s.Title}: its button doesn't untick");
        }
        Press(page.BestBtn); await Settle(w);
        Is(Ticked().SetEquals(rows.Where(r => r.Kind != CustomRowVM.Why.Own)) && !page.BestBtn.IsEnabled, "Tick the best ticks something else");
        Press(page.ClearBtn); await Settle(w);
        // both together, and the button gets exactly those
        if (page.RecCard.IsEnabled) Press(page.RecCard);
        if (page.ExtraCard.IsEnabled) Press(page.ExtraCard);
        await Settle(w);
        var both = Ticked();
        Is(both.SetEquals(rows.Where(r => r.Kind != CustomRowVM.Why.Own)), "the two cards take each other's ticks away");
        Is((string)page.ApplyBtn.Content == $"Apply {both.Count}" && page.Chosen.Figure == both.Count.ToString(), $"the button says {page.ApplyBtn.Content} for {both.Count}");
        // ticks stay when the page is left and opened again
        w.CheckOpen("cleaner"); await Settle(w); w.CheckOpen("custom"); await Settle(w);
        rows = page.CheckRows;
        Is(Ticked().Select(r => r.Title).ToHashSet().SetEquals(both.Select(r => r.Title)), "the ticks are gone after leaving the page");
        Press(page.ApplyBtn); await Settle(w);
        Is(sent is { } s1 && s1.Settings.ToHashSet().SetEquals(Ticked().Where(r => r.Setting != null).Select(r => r.Setting!)) && s1.Apps.Count == Ticked().Count(r => r.App != null), "the button applies something else than what is ticked");
        Press(page.ClearBtn); await Settle(w);
        Is(Ticked().Count == 0 && !page.ApplyBtn.IsEnabled, "Untick all leaves some");

        // of two that change the same setting only the last one stays ticked, and it says so
        var mine = rows.Where(r => r.Setting != null).ToList();
        var pair = mine.SelectMany(a => mine.Where(b => b != a && (b.Choice == null || b.Choice != a.Choice) && w.CheckShares(a.Setting!, b.Setting!)).Take(1).Select(b => (a, b))).FirstOrDefault();
        if (pair.a != null)
        {
            pair.a.Ticked = true; pair.b.Ticked = true;
            Is(!pair.a.Ticked && pair.b.Ticked && pair.b.Says.Contains(pair.a.Title), $"{pair.a.Title} and {pair.b.Title} are both ticked");
            pair.b.Ticked = false;
        }
        var clash = mine.Where(r => r.Kind != CustomRowVM.Why.Own).ToList();
        Is(!clash.Any(a => clash.Any(b => a != b && w.CheckShares(a.Setting!, b.Setting!))), "the cards tick two settings for the same thing");

        // each part shows only its own, and searching finds a row
        foreach (var area in new[] { CustomPage.Debloat, CustomPage.Apps, CustomPage.Tweaks, CustomPage.Look })
        {
            page.Open(area); await Settle(w);
            var here = page.CheckLaid;
            Is(here.Count == rows.Count(r => CustomPage.AreaOf(r) == area) && here.All(r => CustomPage.AreaOf(r) == area), $"{area} shows {here.Count} rows");
            Is((here.Count == 0) == page.Empty.IsVisible, $"{area}: the empty note is wrong");
        }
        page.Open(CustomPage.Everything);
        page.Search.Text = mine[0].Title; await Settle(w);
        Is(page.CheckLaid.Contains(mine[0]), $"searching for {mine[0].Title} doesn't find it");
        page.Search.Text = "zzqx"; await Settle(w);
        Is(page.Empty.IsVisible, "a search that finds nothing says nothing");
        page.Search.Text = ""; await Settle(w);
        Is(page.CheckLaid.Count == rows.Count, "clearing the search doesn't bring everything back");
        // two amounts of diagnostic data that are both on together don't push each other out; what really fights still does
        Is(w.CheckBeside.OrderBy(x => x).SequenceEqual(new[] { "extra.telemetry", "opt.least-diagnostic-data" }), "on together: " + string.Join(", ", w.CheckBeside));
        Is(w.CheckShares(w.CheckSetting("network.prefer-ipv4")!, w.CheckSetting("advanced.disable-ipv6")!) && !w.CheckShares(w.CheckSetting("extra.telemetry")!, w.CheckSetting("opt.least-diagnostic-data")!), "the wrong settings make room for each other");
        // the same on a PC where nothing was done yet: apps too, and the cards never tick two settings for the same thing
        page.Fill(w.CustomRows(true)); await Settle(w);
        rows = page.CheckRows;
        var free = rows.Where(r => r.App != null).ToList();
        Is(free.Count > 10 && free.All(r => r.Details.Shown.Count > 0 && r.Sub.Length > 0), $"a fresh PC lists {free.Count} apps");
        var offered = rows.Where(r => r.Setting != null).Select(r => r.Setting!).ToHashSet();
        var lost = Recommended.BestExtras.Where(id => !offered.Any(v => v.T.Id == id) && w.CheckSetting(id) is { V.Fit: Fit.Optional }).ToList();
        Is(lost.Count == 0, "best extras that are never offered: " + string.Join(", ", lost));
        var wanted = rows.Where(r => r.Kind != CustomRowVM.Why.Own).ToList();
        Press(page.RecCard); Press(page.ExtraCard); await Settle(w);
        var dropped = wanted.Where(r => !r.Ticked).Select(r => r.Title).ToList();
        Is(dropped.Count == 0, "on a fresh PC the cards untick " + string.Join(", ", dropped));
        sent = null; Press(page.ApplyBtn); await Settle(w);
        Is(sent is { } s2 && s2.Apps.Count == free.Count && s2.Settings.Count + s2.Apps.Count == wanted.Count, "on a fresh PC the button applies something else than what is ticked");
        Is(page.Tabs.Items.OfType<MainWindow.RailItem>().Single(r => r.Key == CustomPage.Apps).Figure == $"{free.Count} of {free.Count} ticked", "the Windows apps tab counts wrong");
        Console.WriteLine($"  fresh PC: {rows.Count} listed, {rows.Count(r => r.IsRecommended)} recommended, {wanted.Count - rows.Count(r => r.IsRecommended)} extras with {free.Count} apps");
        w.CheckClose();
    }
}
