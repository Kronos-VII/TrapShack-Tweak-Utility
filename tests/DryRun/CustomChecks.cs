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
            Is(v.V.Fit is Fit.Recommended or Fit.Optional or Fit.Caution, $"lists {v.Title}, which is {v.V.Fit} here");
            if (v.V.Fit == Fit.Recommended) continue;
            var big = v.V.Fit == Fit.Caution || v.T.Confirm != null || PickList.Shelf(v) is PickList.Security or PickList.Removes;
            Is(!v.T.OneShot, $"lists {v.Title}, which is a tool");
            Is(big == (r.Kind == CustomRowVM.Why.Careful) && (!big || r.Warn.Length > 20 && r.Tag.Length > 2), $"{v.Title}: its downside isn't said");
            Is(!(big || v.NoteWarns) || !r.IsBest && r.Warn.Length > 0, $"a button ticks {v.Title}, which has a downside");
        }
        Is(rows.All(r => r.App == null || !r.IsBest), "a button ticks an app");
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
        var went = "";
        page.Init(new(w.CheckShares, (s, a) => { sent = (s, a); return Task.CompletedTask; }, _ => null, p => went = p));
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
            var own = s.Items.SelectMany(i => i is CustomChoiceVM c ? c.Rows : i is CustomRowVM r ? new List<CustomRowVM> { r } : new()).Where(r => r.IsBest).ToHashSet();
            if (own.Count == 0) { Is(s.Act == "", $"{s.Title} offers to tick nothing"); continue; }
            page.CheckSection(s); Is(Ticked().SetEquals(own) && s.Act == "Untick all", $"{s.Title}: its button ticks {Ticked().Count} instead of {own.Count}");
            page.CheckSection(s); Is(Ticked().Count == 0, $"{s.Title}: its button doesn't untick");
        }
        // both together, and the button gets exactly those
        if (page.RecCard.IsEnabled) Press(page.RecCard);
        if (page.ExtraCard.IsEnabled) Press(page.ExtraCard);
        await Settle(w);
        var both = Ticked();
        Is(both.SetEquals(rows.Where(r => r.IsBest)), "the two cards take each other's ticks away");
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
        var clash = mine.Where(r => r.IsBest).ToList();
        Is(!clash.Any(a => clash.Any(b => a != b && w.CheckShares(a.Setting!, b.Setting!))), "the cards tick two settings for the same thing");

        // each part shows only its own, and searching finds a row
        foreach (var area in new[] { CustomPage.Debloat, CustomPage.Apps, CustomPage.Tweaks, CustomPage.Look })
        {
            page.Open(area); await Settle(w);
            var here = page.CheckLaid;
            Is(here.Count == rows.Count(r => CustomPage.AreaOf(r) == area) && here.All(r => CustomPage.AreaOf(r) == area), $"{area} shows {here.Count} rows");
            Is(page.Deck.Sections.Count(s => s.Shown) < 2 || page.Deck.Sections.All(s => !s.Open), $"{area} starts with a section open");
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
        await w.DebloatAppsPanel.LoadAsync(); await Settle(w);   // once the PC's own apps are read the page lists those, and would do away with the example
        page.Fill(w.CustomRows(true)); await Settle(w);
        rows = page.CheckRows;
        var free = rows.Where(r => r.App != null).ToList();
        Is(free.Count > 10 && free.All(r => r.Details.Shown.Count > 0 && r.Sub.Length > 0), $"a fresh PC lists {free.Count} apps");
        var offered = rows.Where(r => r.Setting != null).Select(r => r.Setting!).ToHashSet();
        var lost = Recommended.BestExtras.Where(id => !offered.Any(v => v.T.Id == id) && w.CheckSetting(id) is { V.Fit: Fit.Optional }).ToList();
        Is(lost.Count == 0, "best extras that are never offered: " + string.Join(", ", lost));
        // the big ones are on top, all of them that this PC can use
        var top = (SectionVM)page.Deck.Sections[0];
        var missing = Recommended.Popular.Where(id => w.CheckSetting(id) is not { } v || v.V.Fit is Fit.Optional or Fit.Caution && !offered.Contains(v)).ToList();
        Is(missing.Count == 0, "most wanted, but not there: " + string.Join(", ", missing));
        Is(top.Title == CustomPage.MostWanted && top.Items.OfType<CustomRowVM>().Select(r => r.Setting!.T.Id).SequenceEqual(Recommended.Popular.Where(id => offered.Any(v => v.T.Id == id))), "Most wanted has something else in it");
        foreach (var id in new[] { "browsers.edge-remove", "opt.no-virtualization-based-security", "opt.no-memory-integrity" }) Is(rows.Any(r => r.Setting?.T.Id == id && r.Kind == CustomRowVM.Why.Careful), $"{id} isn't offered with its warning");
        // what was found on the PC: the made-up one has its folders in OneDrive, another browser, and no printer
        CustomRowVM Row(string id) => rows.Single(r => r.Setting?.T.Id == id);
        var drive = Row("debloat.onedrive");
        drive.Ticked = true;
        Is(!drive.Ticked && drive.Blocked && drive.Step == "Check again" && drive.FoundSays.Contains("Documents"), "OneDrive can be ticked while folders are inside it");
        Is(Row("browsers.edge-remove").Tag == "Fine here" && Row("browsers.edge-remove").FoundSays.Contains("Firefox"), "Edge doesn't say which browser is left");
        Is(Row("opt.no-memory-integrity").Found is { How: Suits.Costs, Says: var mi } && mi.Contains("Vanguard"), "Memory Integrity doesn't name the anti-cheat");
        foreach (var r in rows.Where(r => r.Found != null)) Is(r.FoundSays.Length is > 15 and < 190 && (r.Found!.How != Suits.Fine || r.Setting!.T.Id is not ("opt.no-memory-integrity" or "opt.no-virtualization-based-security")), $"{r.Title}: {r.FoundSays}");
        foreach (var id in Noticed.Ids) Is(w.CheckSetting(id) != null, $"what you would notice names {id}, which isn't there");
        // nothing found and nothing known claims nothing; no other browser sends you to get one
        Is(w.CheckSetting("browsers.edge-remove") is { } ed && new PcFacts().About(ed.T.Id) == null && new PcFacts { Browsers = new() }.About(ed.T.Id) is { Blocks: true, Go: "apps" }, "Edge without another browser");
        Is(new PcFacts { InOneDrive = new(), OneDriveSignedIn = false }.About("debloat.onedrive") is { How: Suits.Fine } && new PcFacts { InOneDrive = new() }.About("debloat.onedrive") == null, "OneDrive that nobody uses");
        Is(PcFacts.Within(@"C:\Users\a\OneDrive\Documents", @"C:\Users\a\OneDrive") && !PcFacts.Within(@"C:\Users\a\OneDrive old\Documents", @"C:\Users\a\OneDrive"), "a folder beside OneDrive counts as inside it");
        Row("browsers.edge-remove").Ticked = true; await Settle(w);
        Is(page.Notice.IsVisible && page.NoticeList.Items.Cast<string>().First().Contains("Edge"), "ticking Edge doesn't say what you would notice");
        Row("browsers.edge-remove").Ticked = false; await Settle(w);
        Is(!page.Notice.IsVisible, "what you would notice stays with nothing ticked");
        PcFacts.Now = PcFacts.Example with { InOneDrive = new(), Browsers = new() };
        Row("browsers.edge-remove").Ticked = true;
        await page.LookAsync(true); await Settle(w);
        Is(drive.CanTick && !Row("browsers.edge-remove").Ticked && Row("browsers.edge-remove").Blocked, "a new look at the PC changes nothing");
        PcFacts.Now = PcFacts.Example; await page.LookAsync(true); await Settle(w);
        Console.WriteLine("  labels: " + string.Join("; ", rows.Where(r => r.Tag.Length > 0).Select(r => $"{r.Title} = {r.Tag}")));
        Is(FullSpeed.Integrity(true, new()) is { Result: null, Reading: "On" } && FullSpeed.Integrity(false, new() { "Riot Vanguard" }) is { Result.Count: 0 } off && off.Good.Contains("Vanguard"), "the FPS check reads Memory Integrity wrong");
        Is(w.CheckSetting("opt.no-memory-integrity")!.Title == FpsPage.MemoryIntegrity, "the FPS check leads to a setting that isn't there");
        var wanted = rows.Where(r => r.IsBest).ToList();
        Press(page.RecCard); Press(page.ExtraCard); await Settle(w);
        var dropped = wanted.Where(r => !r.Ticked).Select(r => r.Title).ToList();
        Is(dropped.Count == 0, "on a fresh PC the cards untick " + string.Join(", ", dropped));
        sent = null; Press(page.ApplyBtn); await Settle(w);
        Is(sent is { } s2 && s2.Apps.Count == 0 && s2.Settings.Count == wanted.Count, "on a fresh PC the button applies something else than what is ticked");
        Is(page.Tabs.Items.OfType<MainWindow.RailItem>().Single(r => r.Key == CustomPage.Apps).Figure == $"{free.Count} to pick from", "the Windows apps tab counts wrong");
        _ = went;
        Console.WriteLine($"  fresh PC: {rows.Count} listed, {rows.Count(r => r.IsRecommended)} recommended, {wanted.Count - rows.Count(r => r.IsRecommended)} extras, {rows.Count(r => r.Kind == CustomRowVM.Why.Careful)} bigger changes, {free.Count} apps");
        w.CheckClose();
    }
}
