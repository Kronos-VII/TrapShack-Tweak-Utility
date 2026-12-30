using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using TrapShack.Core;
using TrapShack.Ui;

namespace TrapShack.DryRun;

/// <summary>Turns the wheel over every page's list in the real window, drawn off the screen, and times each frame.</summary>
static class ScrollChecks
{
    public static void Sums(Action<bool, string> check)
    {
        check(Math.Abs(SmoothScroll.Distance(-120, 3, 800) - 96) < 0.01 && Math.Abs(SmoothScroll.Distance(120, 3, 800) + 96) < 0.01, "one notch of the wheel");
        check(Math.Abs(SmoothScroll.Distance(-12, 3, 800) - 9.6) < 0.01, "a touchpad's small step isn't a small distance");
        check(SmoothScroll.Distance(-120, -1, 800) == 720 && SmoothScroll.Distance(-120, 0, 800) == 0 && SmoothScroll.Distance(-120, 100, 800) == 720, "one screen at a time, no lines, or very many");
        // the same feel on every screen: after a tenth of a second it is at the same spot at 60, 165 and 360 Hz
        double After(int hz) { double at = 0; for (var i = 0; i < hz / 10; i++) at = SmoothScroll.Step(at, 96, 1.0 / hz, SmoothScroll.Ease); return at; }
        check(Math.Abs(After(60) - After(360)) < 0.01 && After(60) is > 78 and < 96, $"after 0.1 s: {After(60):0.0} at 60 Hz, {After(360):0.0} at 360 Hz");

        var screens = new List<WindowPlace.Box> { new(0, 0, 1920, 1040), new(-1920, 0, 1920, 1080), new(0, 1080, 2560, 720) };
        void Fit(WindowPlace.Box was, WindowPlace.Box? want, string what) => check(WindowPlace.Fit(was, screens) == want, $"window place, {what}: {WindowPlace.Fit(was, screens)}");
        Fit(new(100, 50, 1200, 800), new(100, 50, 1200, 800), "where it was"); Fit(new(-1700, 100, 1200, 800), new(-1700, 100, 1200, 800), "on the left screen");
        Fit(new(200, 1100, 1672, 941), new(200, 1080, 1672, 720), "a low screen"); Fit(new(5000, 100, 1200, 800), null, "a screen that is gone");
        Fit(new(1500, 700, 1200, 800), new(1360, 1080, 1200, 720), "between two screens"); Fit(new(1500, 100, 1200, 800), new(720, 100, 1200, 800), "partly off the screen"); Fit(new(100, 100, 50, 20), null, "a size that makes no sense"); Fit(new(-32000, -32000, 1200, 800), null, "saved while minimised");
        check(WindowPlace.Fit(new(0, 0, 800, 600), new List<WindowPlace.Box>()) == null, "no screens");
        var kept = System.Text.Json.JsonSerializer.Deserialize<Settings>(System.Text.Json.JsonSerializer.Serialize(new Settings { Window = new(1, -2, 3, 4, true), SmoothScrolling = false }))!;
        check(kept.Window == new SavedWindow(1, -2, 3, 4, true) && !kept.SmoothScrolling && new Settings() is { Window: null, SmoothScrolling: true }, "the window's place or the scrolling isn't kept");
    }

    public static int Run()
    {
        Log.Dir = Directory.CreateTempSubdirectory("trapshack-scroll-").FullName;
        System.Reflection.Assembly.SetEntryAssembly(typeof(App).Assembly);
        App.LayoutTest = true; MainWindow.CheckMode = true;
        var problems = new List<string>();
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.InitializeComponent();
        app.DispatcherUnhandledException += (_, e) => { problems.Add("crash: " + e.Exception.Message); e.Handled = true; };
        app.Dispatcher.BeginInvoke(async () =>
        {
            try { await Walk(problems); } catch (Exception ex) { problems.Add("stopped: " + ex); }
            app.Shutdown();
        });
        app.Run();
        foreach (var p in problems) Console.WriteLine("  FAIL: " + p);
        Console.WriteLine(problems.Count == 0 ? "PASSED: every list glides" : $"FAILED: {problems.Count}");
        Environment.Exit(Math.Min(problems.Count, 100));
        return 0;
    }

    static void Wheel(UIElement on, int delta) => on.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta) { RoutedEvent = UIElement.MouseWheelEvent });

    static IEnumerable<T> All<T>(DependencyObject o) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
        {
            var c = VisualTreeHelper.GetChild(o, i);
            if (c is T t) yield return t;
            foreach (var x in All<T>(c)) yield return x;
        }
    }

    static ScrollViewer? Find(MainWindow w) => All<ScrollViewer>(w).Where(s => s.IsVisible && !s.CanContentScroll && s.TemplatedParent is not System.Windows.Controls.Primitives.TextBoxBase && s.ScrollableHeight > 100).OrderByDescending(s => s.ActualHeight * s.ActualWidth).FirstOrDefault();

    static async Task Walk(List<string> problems)
    {
        var w = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -8000, Top = 0, Width = 1200, Height = 660, ShowActivated = false, ShowInTaskbar = false };
        w.Show(); await w.CheckReady.Task; await Task.Delay(14000);   // what the app reads after it starts is done by then
        Console.WriteLine($"graphics tier {RenderCapability.Tier >> 16}, wheel lines {SystemParameters.WheelScrollLines}");
        foreach (var page in new[] { "gaming", "privacy", "customize", "debloat:Safe", "custom", "cleaner", "apps", "winapps", "startup", "utilities", "restore", "health", "system", "settings:Appearance" })
        {
            w.CheckOpen(page);
            for (var i = 0; i < 12 && Find(w) == null; i++) await Task.Delay(400);
            await Task.Delay(700);
            var v = Find(w);
            if (v == null) { Console.WriteLine($"  {page}: fits, nothing to scroll"); continue; }
            var frames = new List<(double Ms, double At)>(); var clock = new Stopwatch(); TimeSpan last = default;
            void Frame(object? s, EventArgs e) { var t = ((RenderingEventArgs)e).RenderingTime; if (t == last) return; last = t; frames.Add((clock.Elapsed.TotalMilliseconds, v.VerticalOffset)); }
            v.ScrollToTop(); await Task.Delay(150);

            // one notch
            CompositionTarget.Rendering += Frame; clock.Restart(); Wheel(v, -120); await Task.Delay(500);
            var one = frames.ToList(); var first = one.FirstOrDefault(f => f.At > 0).Ms; var most = one.FirstOrDefault(f => f.At >= Math.Min(96, v.ScrollableHeight) * 0.9).Ms;
            if (Math.Abs(v.VerticalOffset - Math.Min(96, v.ScrollableHeight)) > 1) problems.Add($"{page}: one notch ends at {v.VerticalOffset:0.0}");
            if (SmoothScroll.Moving) problems.Add($"{page}: still working after it stopped");
            if (one.Zip(one.Skip(1)).Any(p => p.Second.At < p.First.At - 0.01)) problems.Add($"{page}: it goes back on itself");

            // a long fast spin, then the other way
            frames.Clear(); clock.Restart();
            for (var i = 0; i < 28; i++) { Wheel(v, i / 4 % 2 == 0 ? -120 : 120); await Task.Delay(35); }   // down and up, so a short page keeps moving
            var spin = frames.Zip(frames.Skip(1)).Where(p => p.First.At != p.Second.At).Select(p => p.Second.Ms - p.First.Ms).OrderBy(x => x).ToList();
            if (spin.Count < 30 || spin[(int)(spin.Count * 0.9)] > 20) problems.Add($"{page}: it stutters, {spin.Count} frames, slowest tenth {spin[(int)(spin.Count * 0.9)]:0.0} ms");
            v.ScrollToTop(); await Task.Delay(60); Wheel(v, -120); Wheel(v, -120); await Task.Delay(60);
            var before = v.VerticalOffset; Wheel(v, 120); await Task.Delay(90);
            if (before > 40 && v.VerticalOffset >= before) problems.Add($"{page}: turning back doesn't turn back at once ({before:0} to {v.VerticalOffset:0})");
            await Task.Delay(300);

            // the bar or a jump wins from a glide
            v.ScrollToTop(); await Task.Delay(60); Wheel(v, -120); await Task.Delay(30); v.ScrollToTop(); await Task.Delay(300);
            if (v.VerticalOffset > 1) problems.Add($"{page}: a jump during a glide ends at {v.VerticalOffset:0}");
            CompositionTarget.Rendering -= Frame;
            Console.WriteLine($"  {page,-20} moves after {first,4:0} ms, 90% there after {most,4:0} ms; fast spin: frame {spin[spin.Count / 2],4:0.0} ms, slowest 1% {spin[(int)(spin.Count * 0.99)],4:0.0} ms, {spin.Count} frames");
        }

        // off: the plain steps of before
        w.CheckOpen("privacy"); await Task.Delay(500);
        var list = (ScrollViewer)w.FindName("TweakScroll"); SmoothScroll.On = false; list.ScrollToTop(); await Task.Delay(100); Wheel(list, -120); await Task.Delay(50);
        Console.WriteLine($"  switched off: one notch goes {list.VerticalOffset:0}"); if (list.VerticalOffset < 20 || SmoothScroll.Moving) problems.Add("switched off, it doesn't scroll in plain steps");
        SmoothScroll.On = true; list.ScrollToTop(); await Task.Delay(100);
        for (var i = 0; i < 10; i++) { Wheel(list, -12); await Task.Delay(10); }
        await Task.Delay(250); if (Math.Abs(list.VerticalOffset - 96) > 1) problems.Add($"a touchpad's ten small steps go {list.VerticalOffset:0}, not 96");
        w.CheckClose();
    }
}
