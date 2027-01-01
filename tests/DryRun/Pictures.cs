using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TrapShack.Core;
using Ui = TrapShack.Ui;

namespace TrapShack.DryRun;

/// <summary>
/// Opens every page at the sizes a maximised window has on a 1920x1080 screen at 100%, 125% and 150% scaling, and at
/// the app's smallest size, and looks for text and buttons that are cut off. Takes a picture of each page.
/// The window stays off the screen. It only reads this PC.
/// </summary>
static class Pictures
{
    static readonly (string Name, double W, double H, double Scale)[] Sizes =
    {
        ("100", 1920, 1032, 1.0), ("125", 1536, 824, 1.25), ("150", 1280, 680, 1.5), ("smallest", 980, 640, 1.0),
        ("mockup", 1672, 941, 1.0), ("design", 1440, 900, 1.0), ("window", 1220, 800, 1.0), ("1440p 125", 2048, 1104, 1.25), ("4K 150", 2560, 1392, 1.5), ("4K 200", 1920, 1032, 2.0),
    };

    // a quick look while working on the visuals: a few pages in two looks (--quick)
    static bool _quick;
    static readonly string[] QuickPages = Environment.GetEnvironmentVariable("TS_PAGES")?.Split(';') ?? new[] { "home", "gaming", "debloat", "temps", "drivers", "settings:Appearance" };
    static readonly string[] QuickSizes = Environment.GetEnvironmentVariable("TS_SIZES")?.Split(',') ?? new[] { "design", "window", "100", "150", "4K 150", "smallest" };

    static readonly (string Name, bool Light, string Accent)[] Looks =
    {
        ("dark red", false, TrapShack.Core.Settings.DefaultAccent), ("light red", true, TrapShack.Core.Settings.DefaultAccent), ("dark blue", false, "#3B82F6"),
        ("light blue", true, "#3B82F6"), ("dark amber", false, "#F5A524"), ("light amber", true, "#F5A524"),
    };

    public static int Take(string folder, bool quick = false)
    {
        _quick = quick;
        Directory.CreateDirectory(folder);
        Log.Dir = Directory.CreateTempSubdirectory("trapshack-layout-").FullName;
        System.Reflection.Assembly.SetEntryAssembly(typeof(App).Assembly);   // so its pictures and styles are found
        App.LayoutTest = true;
        MainWindow.CheckMode = true;
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.InitializeComponent();
        var problems = new SortedSet<string>();
        app.DispatcherUnhandledException += (_, e) => { problems.Add("crash: " + e.Exception.Message); e.Handled = true; };
        app.Dispatcher.BeginInvoke(async () =>
        {
            try { await Run(folder, problems); }
            catch (Exception ex) { problems.Add("stopped: " + ex); }
            app.Shutdown();
        });
        app.Run();
        foreach (var p in problems) Console.WriteLine("  CUT OFF: " + p);
        Console.WriteLine(problems.Count == 0 ? "PASSED: nothing is cut off at any size" : $"FAILED: {problems.Count} things");
        Environment.Exit(Math.Min(problems.Count, 100));
        return 0;
    }

    static void VerifyPalette(MainWindow window, SortedSet<string> problems)
    {
        static double Luminance(Color c) => 0.2126 * c.ScR + 0.7152 * c.ScG + 0.0722 * c.ScB;
        double Contrast(string a, string b)
        {
            var x = Luminance(((SolidColorBrush)window.FindResource(a)).Color);
            var y = Luminance(((SolidColorBrush)window.FindResource(b)).Color);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        var backdrop = (Ui.Backdrop)window.FindName("PageBackdrop");
        foreach (var (light, ground) in Ui.Grounds.All.Select(g => (false, g.Key)).Append((true, "tint")).Append((true, "")))
        {
            Ui.ThemeMode.SetGround(ground);
            Ui.ThemeMode.Apply(light);
            foreach (var hex in Ui.AccentTheme.Swatches.Select(s => s.Hex).Concat(new[] { "#000000", "#FFFFFF", "#808080" }))
            {
                var selected = (Color)ColorConverter.ConvertFromString(hex);
                Ui.AccentTheme.Apply(selected);
                if (backdrop.Accent != (Color)window.FindResource("AccentColor") || Ui.AccentTheme.Current != selected)
                    problems.Add($"Accent did not follow picker: {hex}, light={light}");
                if (Contrast("OnFillBrush", "PrimaryFillBrush") < 4.5 ||
                    Contrast("OnAccentBrush", "AccentBrush") < 4.5 ||
                    Contrast("AccentHotBrush", "BgBrush") < 4.5 ||
                    Contrast("AccentHotBrush", "CardHoverFillBrush") < 4.5 ||
                    Contrast("AccentBrush", "BgBrush") < 3)
                    problems.Add($"Low contrast: {hex}, light={light}, background \"{ground}\"");
                foreach (var ink in new[] { "TextBrush", "SoftTextBrush", "MutedBrush", "FaintBrush" })
                    foreach (var on in new[] { "BgBrush", "CardFillBrush", "PopupFillBrush", "CardHoverFillBrush" })
                        if (Contrast(ink, on) < (ink == "FaintBrush" ? 4 : 4.5)) problems.Add($"Low contrast: {ink} on {on} is {Contrast(ink, on):0.00}, {hex}, light={light}, background \"{ground}\"");
            }
        }
    }

    // Hosted Windows workers can cap a window to their 1024 x 768 desktop.
    // A Canvas measures its child independently, so we can render the actual
    // page at the requested logical size even on that small desktop.
    static FrameworkElement Surface(MainWindow window) => (FrameworkElement)((Canvas)window.Content).Children[0];

    static void SizeSurface(MainWindow window, double width, double height)
    {
        var root = Surface(window);
        root.Width = width;
        root.Height = height;
    }

    static async Task Run(string folder, SortedSet<string> problems)
    {
        var w = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -8000, Top = 0, ShowActivated = false, ShowInTaskbar = false };
        var content = (FrameworkElement)w.Content;
        w.Content = null;
        w.Content = new Canvas { Children = { content } };
        SizeSurface(w, 1440, 900);
        if (_quick && QuickPages.Contains("startscreen"))
        {
            // a real start, filmed as it happens
            MainWindow.SplashPictures = true;
            w.Show();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Directory.CreateDirectory(folder);
            for (var next = 100; next < 4200; next += 400)
            {
                while (clock.ElapsedMilliseconds < next) await Task.Delay(15);
                Picture(Surface(w), 0.5, Path.Combine(folder, $"Real start {clock.ElapsedMilliseconds:0000} ms.png"));
            }
            MainWindow.SplashPictures = false;
        }
        else w.Show();
        if (await Task.WhenAny(w.CheckReady.Task, Task.Delay(TimeSpan.FromMinutes(3))) != w.CheckReady.Task) { problems.Add("the app didn't start"); return; }
        await Task.Delay(9000);   // lists fill in the background
        VerifyPalette(w, problems);
        Ui.ThemeMode.SetGround(Environment.GetEnvironmentVariable("TS_GROUND"));
        var slowest = new List<(string Name, double Ms)>();
        foreach (var (look, light, accent) in Looks)
        {
            if (_quick && !(Environment.GetEnvironmentVariable("TS_LOOKS") is { Length: > 0 } only ? only.Split(',').Contains(look) : look is "dark red" or "light red" or "dark blue")) continue;
            w.CheckLook(light, (Color)ColorConverter.ConvertFromString(accent));
            var into = Path.Combine(folder, look);
            Directory.CreateDirectory(into);
            // "drivers>Up to date" isn't in the list of pages: that page with one section open
            foreach (var (key, name) in MainWindow.CheckPages().Where(p => !_quick || QuickPages.Contains("*") || QuickPages.Contains(p.Key))
                                                  .Concat(_quick ? QuickPages.Where(k => k.Contains('>')).Select(k => (k, k.Replace('>', '+').Replace('*', 'x').Replace(':', '-').Replace('?', ' '))) : Array.Empty<(string, string)>()).ToList())
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                w.CheckOpen(key);
                if (key == "settings:Appearance" &&
                    (((TextBox)w.FindName("AccentHex")).Text != accent ||
                     ((ToggleButton)w.FindName("LightCheck")).IsChecked != light))
                    problems.Add($"Appearance controls do not match {look}");
                await w.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);   // laid out and drawn
                slowest.Add(($"{name} ({look})", clock.Elapsed.TotalMilliseconds));
                await Task.Delay(700);
                foreach (var s in Sizes)
                {
                    if (_quick && !QuickSizes.Contains(s.Name)) continue;
                    SizeSurface(w, s.W, s.H);
                    await Task.Delay(300);
                    await w.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    var root = Surface(w);
                    if (Math.Abs(root.ActualWidth - s.W) > 1 || Math.Abs(root.ActualHeight - s.H) > 1)
                        problems.Add($"{name} {s.Name}: expected {s.W}x{s.H}, rendered {root.ActualWidth}x{root.ActualHeight}");
                    if (key == "home" && s.Name == "mockup")
                    {
                        var panels = (FrameworkElement)w.FindName("HomeCards");
                        var viewport = (ScrollViewer)w.FindName("HomePanel");
                        var bottom = panels.TranslatePoint(new Point(0, panels.ActualHeight), viewport).Y;
                        if (viewport.ScrollableHeight > 0) problems.Add($"Dashboard needs a scroll bar ({viewport.ScrollableHeight:0.#} px) in {look}");
                        if (bottom > viewport.ViewportHeight + 1)
                            problems.Add($"Dashboard panel bottom is {bottom - viewport.ViewportHeight:0.#} px below the viewport in {look}");
                    }
                    CheckPageBackdrop(w, key is "home" or "home:pending", $"{name} @ {s.Name} {look}", problems);
                    Look(root, root, $"{name} @ {s.Name} {look}", problems);
                    Picture(root, s.Scale, Path.Combine(into, $"{name.Replace(" - ", " ")} {s.Name}.png"));
                    if (Environment.GetEnvironmentVariable("TS_MEASURE") == "1") File.WriteAllLines(Path.Combine(into, $"{name.Replace(" - ", " ")} {s.Name}.txt"), Places(root, root));
                }
                if (key == "system")
                {
                    // the PC card: its panel, and the picture as it is saved
                    if (w.CheckCard() is not { } card) { problems.Add("the PC card has nothing to show"); continue; }
                    File.WriteAllBytes(Path.Combine(into, "Z PC card.png"), card.Png);
                    var host = new Border { Child = card.Panel, Width = 660 };
                    host.Measure(new Size(660, 2000)); host.Arrange(new Rect(host.DesiredSize)); host.UpdateLayout();
                    Look(host, host, $"PC card {look}", problems);
                    Picture(host, 1, Path.Combine(into, "Z PC card panel.png"));
                    host.Child = null; w.CheckCardDone();
                }
            }
        }
        if (!_quick || QuickPages.Contains("floats"))
            foreach (var (look, light, accent) in Looks.Take(2))
            {
                w.CheckLook(light, (Color)ColorConverter.ConvertFromString(accent));
                await Floats(w, Path.Combine(folder, look), look, problems);
            }
        if (!_quick || QuickPages.Contains("marks"))
            foreach (var (look, light, accent) in Looks.Take(4))
            {
                // the boxes that open over the marks, one of each kind
                w.CheckLook(light, (Color)ColorConverter.ConvertFromString(accent));
                var all = new WrapPanel { Width = 1120, Margin = new(20) };
                foreach (var (kind, glyph, word, says, more) in new[]
                {
                    ("warn", "", "Less protection", "You have Riot Vanguard, which can ask for this. Its games may not start without it.", "VBS keeps Windows' secrets in a walled-off part of memory. Without it, malware has an easier time."),
                    ("info", "again", "Needs a restart", "Needs a restart after you turn it on.", ""), ("good", "", "Fine here", "You have Firefox. WebView2 stays, so your apps keep working.", ""),
                    ("goes", "", "Will be removed", "It goes when you press Remove apps.", ""), ("info", "", "Not ticked for you", "Games build it again, and may stutter for a while until they have.", ""),
                })
                {
                    new TrapShack.Ui.RowMark { Kind = kind, Glyph = glyph, Word = word, Says = says, More = more }.Fill();
                    var box = (UIElement)TrapShack.Ui.RowMark.Box.Content; TrapShack.Ui.RowMark.Box.Content = null;
                    var around = new Border { Child = box, BorderThickness = new(1), CornerRadius = new(8), Padding = new(12, 8, 12, 8), Margin = new(10), VerticalAlignment = VerticalAlignment.Top };
                    around.SetResourceReference(Border.BackgroundProperty, "PopupFillBrush"); around.SetResourceReference(Border.BorderBrushProperty, "PopupEdgeBrush");
                    System.Windows.Documents.TextElement.SetFontFamily(around, w.FontFamily);
                    all.Children.Add(around);
                }
                // a drop-down's open list, with the option that is recommended
                foreach (var choice in w.CheckVms.Where(v => v.T.ChoiceGroup != null).GroupBy(v => v.T.ChoiceGroup!).Where(g => g.Any(v => v.IsPick)).Take(2))
                {
                    var list = new StackPanel { MinWidth = 250 };
                    foreach (var o in new TrapShack.Ui.ChoiceVM(choice.Key, choice).Options) list.Children.Add(new Button { Style = (Style)w.FindResource("ChoiceOption"), DataContext = o });
                    var drop = new Border { Child = list, BorderThickness = new(1), CornerRadius = new(10), Padding = new(6), Margin = new(10), VerticalAlignment = VerticalAlignment.Top };
                    drop.SetResourceReference(Border.BackgroundProperty, "PopupFillBrush"); drop.SetResourceReference(Border.BorderBrushProperty, "PopupEdgeBrush");
                    System.Windows.Documents.TextElement.SetFontFamily(drop, w.FontFamily);
                    all.Children.Add(drop);
                }
                var page = new Border { Child = all }; page.SetResourceReference(Border.BackgroundProperty, "BgBrush");
                page.Measure(new Size(1160, 2000)); page.Arrange(new Rect(page.DesiredSize)); page.UpdateLayout();
                Directory.CreateDirectory(Path.Combine(folder, look));
                Picture(page, 1, Path.Combine(folder, look, "Z Marks.png"));
            }
        if (!_quick || QuickPages.Contains("startscreen")) await StartScreen(w, folder);
        Console.WriteLine("Slowest pages to open: " + string.Join(", ", slowest.OrderByDescending(x => x.Ms).Take(10).Select(x => $"{x.Name} {x.Ms:0} ms")));
        w.CheckClose();
    }

    /// <summary>The startup screen at set moments, from dark to Home.</summary>
    static async Task StartScreen(MainWindow w, string folder)
    {
        foreach (var (look, light, accent) in Looks.Take(2))
        {
            w.CheckLook(light, (Color)ColorConverter.ConvertFromString(accent));
            SizeSurface(w, 1440, 900);
            w.CheckOpen("home");
            await Task.Delay(800);
            MainWindow.SplashPictures = true;
            var root = Surface(w);
            void Shot(string at) { Directory.CreateDirectory(Path.Combine(folder, look)); Picture(root, 1, Path.Combine(folder, look, $"Start {at}.png")); }
            ((UIElement)w.FindName("Splash")).Visibility = Visibility.Visible;
            // a fast PC: the checks are done after a third of a second
            var clock = System.Diagnostics.Stopwatch.StartNew();
            w.PlaySplash(); w.SetSplash("Detecting your hardware", 0.14);
            async Task Run()
            {
                await Task.Delay(130); w.SetSplash("Scanning apps, services and scheduled tasks", 0.45);
                await Task.Delay(200); w.SetSplash("Reading what is already applied", 0.9);
                await Task.Delay(40); await w.FinishSplashAsync();
                Console.WriteLine($"Startup screen on a fast PC: {clock.ElapsedMilliseconds} ms before it opens into Home");
                w.FadeOutSplash();
            }
            var run = Run();
            foreach (var at in new[] { 250, 600, 1000, 1500, 1950, 2200, 2500, 2700, 3400 })
            {
                while (clock.ElapsedMilliseconds < at) await Task.Delay(10);
                Shot($"{clock.ElapsedMilliseconds:0000} ms");
            }
            await run;
            MainWindow.SplashPictures = false;
        }
    }

    /// <summary>The splash, the apply panel, the questions and the terminal, with example text.</summary>
    static async Task Floats(MainWindow w, string into, string look, SortedSet<string> problems)
    {
        Directory.CreateDirectory(into);
        if (Environment.GetEnvironmentVariable("TS_FLOATS") == "lists")   // only the lists with ticks
        {
            await Windows(w.CheckPicks().Select(p => ((Window)p.Window, p.Name)));
            return;
        }
        foreach (var small in new[] { true, false })
        foreach (var (part, page) in new[] { ("recommendations", "home"), ("picked", "apps"), ("loading", "startup"), ("removed", "startup"), ("scanning", "drivers"), ("drivers", "drivers"), ("splash", "home"), ("apply", "gaming"), ("apply done", "gaming"), ("restart", "gaming"), ("busy", "restore"), ("install", "drivers") })
        {
            SizeSurface(w, small ? 980 : 1440, small ? 640 : 900);
            w.CheckOpen(page);
            w.CheckFloat(part);
            await Task.Delay(1500);
            if (part is "loading" or "removed") { w.CheckFloat(part); await Task.Delay(400); }   // the page filled its list in the meantime
            Look(Surface(w), Surface(w), $"{part} {(small ? "smallest " : "")}{look}", problems);
            Picture(Surface(w), 1, Path.Combine(into, $"Z {part}{(small ? " smallest" : "")}.png"));
        }
        w.CheckFloat(null);
        var outline = new List<string>();
        foreach (var area in new[] { "gaming", "privacy", "notifications", "power", "sound", "updates", "customize", "debloat:Safe", "debloat:Advanced" })
        {
            w.CheckOpen(area);
            await Task.Delay(300);
            outline.Add(area);
            outline.AddRange(w.CheckOutline());
        }
        File.WriteAllLines(Path.Combine(into, "Z outline.txt"), outline);
        // the menus and panels that open from a button, on the two pages with settings
        SizeSurface(w, 1440, 900);
        foreach (var page in new[] { "gaming", "debloat", "customize" })
        {
            w.CheckOpen(page);
            await Task.Delay(600);
            foreach (var (name, panel) in w.CheckPanels())
            {
                System.Windows.Documents.TextElement.SetFontFamily(panel, w.FontFamily); System.Windows.Documents.TextElement.SetForeground(panel, w.Foreground);   // as it has them in the window
                panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                panel.Arrange(new Rect(panel.DesiredSize));
                panel.UpdateLayout();
                Picture(panel, 1.5, Path.Combine(into, $"Z {page} {name}.png"));
            }
            w.CheckPanelsDone();
        }
        var ask = new Ui.DialogWindow("Create a restore point first?", "Windows can then go back to exactly how it was. It takes about half a minute.\n\nTrapShack also saves the original value of everything it changes.", "Create and continue", "Continue without");
        // the refresh rate question really counts down, and answers "go back" when nobody does
        var keep = new Ui.DialogWindow("Keep this refresh rate?", "Your screen now runs at its highest refresh rate. If the picture looks wrong, go back.", "Keep it", "Go back")
            { WindowStartupLocation = WindowStartupLocation.Manual, Left = -8000, Top = 0, ShowActivated = false };
        keep.AnswerAfter(3);
        async void Film() { await Task.Delay(700); Picture((FrameworkElement)keep.Content, 1, Path.Combine(into, "Keep refresh rate.png")); }
        Film();
        var waited = System.Diagnostics.Stopwatch.StartNew();
        if (keep.ShowDialog() != false || waited.ElapsedMilliseconds is < 2000 or > 6000) problems.Add("the refresh rate question didn't answer itself");

        const string sample = "Checking\r\n-              \r\\              \rComplete";
        var line = new Ui.TermLine { Text = sample };
        if (line.DisplayText != "Checking\nComplete" || line.Text != sample)
            problems.Add("Console progress overwrote output or changed the copied text");

        await Windows(new (Window, string)[] { (ask, "question"), (Ui.UtilitiesPage.RunExample("now"), "run"), (Ui.UtilitiesPage.RunExample("done"), "run done"),
                     (Ui.UtilitiesPage.RunExample("bad"), "run problem"), (Ui.UtilitiesPage.RunExample("found"), "run found"), (Ui.UtilitiesPage.RunExample("details"), "run details") }.Concat(w.CheckPicks().Select(p => ((Window)p.Window, p.Name))));

        async Task Windows(IEnumerable<(Window, string)> all) { foreach (var (win, name) in all)
        {
            win.WindowStartupLocation = WindowStartupLocation.Manual; win.Left = -8000; win.Top = 0; win.ShowActivated = false;
            win.Show();
            await Task.Delay(500);
            Look((FrameworkElement)win.Content, (FrameworkElement)win.Content, $"{name} {look}", problems);
            if (win is Ui.PickWindow { } pick && name == "choose longest")
            {
                // the most settings a section can have still open at once
                pick.CheckMore[0].Open = false;
                var most = pick.CheckMore.MaxBy(g => g.Rows.Count)!;
                win.UpdateLayout();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                most.Open = true;
                win.UpdateLayout();
                Console.WriteLine($"The longest section ({most.Rows.Count} settings) opened in {clock.ElapsedMilliseconds} ms");
                if (clock.ElapsedMilliseconds > 900) problems.Add($"the longest section took {clock.ElapsedMilliseconds} ms to open");
                pick.Scroll.ScrollToEnd();
                await Task.Delay(400);
            }
            Picture((FrameworkElement)VisualTreeHelper.GetChild(win, 0), 1, Path.Combine(into, $"Z {name}.png"));   // with the space around the panel, so none of it is cut off
            (win as Ui.RunWindow)?.Finish("", "", true, true);   // it can't be closed while something runs
            win.Close();
        } }
    }

    /// <summary>Where every text, button and panel sits, to compare one page with another (TS_MEASURE=1).</summary>
    static IEnumerable<string> Places(DependencyObject at, FrameworkElement root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++)
        {
            if (VisualTreeHelper.GetChild(at, i) is not UIElement { IsVisible: true } c) continue;
            if (c is FrameworkElement { ActualWidth: > 0, ActualHeight: > 0 } f && (f is TextBlock { Text.Length: > 0 } or Control or Ui.SectionIcon or Border { ActualWidth: > 20, BorderBrush: not null }))
            {
                var r = f.TransformToAncestor(root).TransformBounds(new Rect(f.RenderSize));
                if (r.Top < root.ActualHeight && r.Bottom > 0)
                    yield return string.Join("\t", f.GetType().Name, r.Left.ToString("0.0"), r.Right.ToString("0.0"), r.Top.ToString("0.0"), r.Bottom.ToString("0.0"), (f as TextBlock)?.FontSize.ToString("0.0") ?? "", f.Name, (f as TextBlock)?.Text ?? "");
            }
            foreach (var x in Places(c, root)) yield return x;
        }
    }

    /// <summary>Finds elements Windows had to cut because their place is too small.</summary>
    static void CheckPageBackdrop(MainWindow window, bool home, string where, SortedSet<string> problems)
    {
        if (window.FindName("PageBackdrop") is not Ui.Backdrop backdrop ||
            backdrop.Home != home || backdrop.IsHitTestVisible)
            problems.Add($"{where}: the wrong page backdrop is showing or intercepts input");
    }

    static void Look(DependencyObject at, FrameworkElement root, string where, SortedSet<string> problems)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++)
        {
            var child = VisualTreeHelper.GetChild(at, i);
            if (child is UIElement { IsVisible: false } or UIElement { Opacity: 0 }) continue;
            if (child is FrameworkElement f)
            {
                // Tab only ever stops where there is something to do
                if (f is Control { IsTabStop: true, Focusable: true, IsEnabled: true } stop and not (ButtonBase or System.Windows.Controls.Primitives.TextBoxBase or ComboBox or Slider or ListBoxItem))
                    problems.Add($"EMPTY TAB STOP {where.Split('@')[0].Trim()}: {stop.GetType().Name} {stop.Name}");
                // what a screen reader says for it: never nothing, an icon's code, or a class name
                if (f is ButtonBase { IsEnabled: true } and not RepeatButton or TextBox { IsReadOnly: false })
                {
                    var said = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(f)?.GetName() ?? "";
                    if (!said.Any(char.IsLetter) || said.Any(c => c >= '\uE000' && c <= '\uF8FF') || said.Contains("TrapShack.") || said.Contains("System."))
                        problems.Add($"NO NAME {where.Split('@')[0].Trim()}: {f.GetType().Name} {f.Name} {f.ToolTip as string} in {(f.DataContext?.GetType().Name)}");
                }
                var text = f switch
                {
                    TextBlock { TextTrimming: TextTrimming.None } t => t.Text,
                    ButtonBase b => b.Content as string ?? b.Name,
                    _ => null,
                };
                if (!string.IsNullOrWhiteSpace(text) && text.Any(char.IsLetter) && f.ActualWidth > 0)
                {
                    var clip = LayoutInformation.GetLayoutClip(f);
                    if (clip != null && (clip.Bounds.Width < f.ActualWidth - 1.5 || clip.Bounds.Height < f.ActualHeight - 1.5))
                        problems.Add($"{where}: \"{Short(text)}\" is cut");
                    else if (HiddenByParent(f)) problems.Add($"{where}: \"{Short(text)}\" is cut by the panel around it");
                    else if (!InScroller(f))
                    {
                        var r = f.TransformToAncestor(root).TransformBounds(new Rect(0, 0, f.ActualWidth, f.ActualHeight));
                        if (r.Right > root.ActualWidth + 2 || r.Bottom > root.ActualHeight + 2 || r.Left < -2) problems.Add($"{where}: \"{Short(text)}\" is outside the window");
                    }
                }
            }
            Look(child, root, where, problems);
        }
    }

    /// <summary>True when something around it is too narrow or too low for it (a scrolling list doesn't count).</summary>
    static bool HiddenByParent(FrameworkElement f)
    {
        for (var p = VisualTreeHelper.GetParent(f); p != null && p is not ScrollContentPresenter; p = VisualTreeHelper.GetParent(p))
            if (p is FrameworkElement e && LayoutInformation.GetLayoutClip(e) is { } clip)
            {
                var r = f.TransformToAncestor(e).TransformBounds(new Rect(0, 0, f.ActualWidth, f.ActualHeight));
                if (r.Right > clip.Bounds.Right + 1.5 || r.Bottom > clip.Bounds.Bottom + 1.5) return true;
            }
        return false;
    }

    static bool InScroller(DependencyObject o)
    {
        for (var p = VisualTreeHelper.GetParent(o); p != null; p = VisualTreeHelper.GetParent(p))
            if (p is ScrollViewer) return true;
        return false;
    }

    static string Short(string s)
    {
        s = s.ReplaceLineEndings(" ").Trim();
        return s.Length > 50 ? s[..50] + "…" : s;
    }

    static void Picture(FrameworkElement root, double scale, string file)
    {
        var bmp = new RenderTargetBitmap((int)(root.ActualWidth * scale), (int)(root.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bmp.Render(root);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using var f = File.Create(file);
        png.Save(f);
    }
}
