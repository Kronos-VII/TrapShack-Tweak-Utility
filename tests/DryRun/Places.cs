using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using TrapShack.Core;
using TrapShack.Ui;

namespace TrapShack.DryRun;

/// <summary>
/// Opens everything the search can find, in the real window, and checks that the thing you searched for is then on the screen.
/// The window is drawn off the screen. Windows' own tools aren't opened, and nothing is run or changed.
/// </summary>
static class Places
{
    public static int Run()
    {
        Log.Dir = Directory.CreateTempSubdirectory("trapshack-places-").FullName;
        System.Reflection.Assembly.SetEntryAssembly(typeof(App).Assembly);
        App.LayoutTest = true;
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
        Console.WriteLine(problems.Count == 0 ? "PASSED: every search result opens the right place" : $"FAILED: {problems.Count}");
        Environment.Exit(Math.Min(problems.Count, 100));
        return 0;
    }

    static async Task Walk(List<string> problems)
    {
        var w = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -8000, Top = 0, Width = 1440, Height = 900, ShowActivated = false, ShowInTaskbar = false };
        w.Show();
        await w.CheckReady.Task;
        await Task.Delay(9000);
        await LookChecks.Decks(w, problems, Settle);
        await LookChecks.Folds(w, problems, Settle);
        await LookChecks.Marks(w, problems, Settle);
        if (Environment.GetCommandLineArgs().Contains("--decks")) { w.CheckClose(); return; }   // only how the sections of every page behave
        var all = w.CheckPlaces();
        var count = 0;
        foreach (var p in all)
        {
            w.CheckOpen("search:" + p.Title);
            await Settle(w);
            if (!Texts(w).Contains(p.Title)) problems.Add($"{p.Title}: not among the results");
            if (p.Kind == PlaceSearch.WindowsTools) continue;
            ((IPageHost)w).GoTo(p.Key);
            await Settle(w);
            var want = p.Kind switch
            {
                PlaceSearch.Pages => p.Key switch
                {
                    "home" or "optimize" => "", "utilities" => "Repair tools", "debloat" => "Debloat", "apps:updates" => "Updates", "apps:list" => "Save my list", "settings:Appearance" => "Accent colour", "winapps:removed" => "Removed",
                    "settings:Safety" => "Restore point question", "settings:Updates" => "TrapShack updates", "health:history" => "What changed on this PC before a problem", "gear" => "Test my gear", "apps" => "Apps", _ => p.Title,
                },
                _ => p.Title,
            };
            var seen = Texts(w);
            if (want.Length > 0 && !seen.Any(t => t.Contains(want, StringComparison.OrdinalIgnoreCase) || p.Kind == PlaceSearch.Apps && t.Length > 3 && want.StartsWith(t))) problems.Add($"{p.Key}: \"{want}\" isn't on the screen");
            if (seen.Contains("Search everything…") && w.CheckOnSearch) problems.Add($"{p.Key}: still on the search page");
            count++;
        }
        // the cross in a search box empties it
        w.CheckOpen("search:dns");
        await Settle(w);
        var box = w.SearchAllBox;
        var cross = (System.Windows.Controls.Button)box.Template.FindName("Cross", box);
        if (cross.Visibility != Visibility.Visible) problems.Add("the search box has no cross while there is text in it");
        cross.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        await Settle(w);
        if (box.Text != "" || cross.Visibility == Visibility.Visible) problems.Add("the cross doesn't empty the search box");
        // the buttons on PC Health still get exactly the setting they ask for
        ((IPageHost)w).GoTo("find:" + FullSpeed.RefreshSwitch);
        await Settle(w);
        if (!Texts(w).Contains("1 setting, 0 on") && !Texts(w).Contains("1 setting, 1 on")) problems.Add("PC Health's button finds more than its setting");
        await LookChecks.Lists(w, problems, Settle);
        await LookChecks.Run(w, problems);
        Console.WriteLine($"   {all.Count} places searched for, {count} opened");
        w.CheckClose();
    }

    static async Task Settle(Window w)
    {
        await w.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        await Task.Delay(30);
    }

    /// <summary>Every text that is showing.</summary>
    static HashSet<string> Texts(DependencyObject root)
    {
        var found = new HashSet<string>();
        void Visit(DependencyObject at)
        {
            if (at is UIElement { IsVisible: false }) return;
            if (at is TextBlock { Text.Length: > 0 } t) found.Add(t.Text);
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++) Visit(VisualTreeHelper.GetChild(at, i));
        }
        Visit(root);
        return found;
    }
}
