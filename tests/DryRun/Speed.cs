using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using TrapShack.Core;

namespace TrapShack.DryRun;

/// <summary>
/// Times what you feel: how long each page takes to appear when you click its tab, and the longest pause between two
/// frames while it does. The window is drawn off the screen. It only reads this PC.
/// </summary>
static class Speed
{
    public static int Run()
    {
        Log.Dir = Directory.CreateTempSubdirectory("trapshack-speed-").FullName;
        System.Reflection.Assembly.SetEntryAssembly(typeof(App).Assembly);
        App.LayoutTest = true;
        MainWindow.CheckMode = MainWindow.CheckMotion = true;
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.InitializeComponent();
        app.Dispatcher.BeginInvoke(async () =>
        {
            try { await Measure(); }
            catch (Exception ex) { Console.WriteLine("stopped: " + ex); }
            app.Shutdown();
        });
        app.Run();
        return 0;
    }

    static async Task Measure()
    {
        var w = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -8000, Top = 0, Width = 1440, Height = 810, ShowActivated = false, ShowInTaskbar = false };
        w.Show();
        await w.CheckReady.Task;
        await Task.Delay(9000);   // lists fill in the background

        string[] pages = { "home", "gaming", "privacy", "customize", "debloat", "custom", "winapps", "cleaner", "drivers", "startup", "apps", "utilities", "restore", "temps", "system", "settings" };
        var known = MainWindow.CheckPages().Select(p => p.Key).ToHashSet();
        var results = new Dictionary<string, List<(double Ready, double Pause)>>();
        for (var round = 0; round < 4; round++)
            foreach (var key in pages.Where(p => known.Contains(p) || p == "settings"))
            {
                await w.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await Task.Delay(250);
                double last = 0, pause = 0;
                var clock = Stopwatch.StartNew();
                void Frame(object? s, EventArgs e) { pause = Math.Max(pause, clock.Elapsed.TotalMilliseconds - last); last = clock.Elapsed.TotalMilliseconds; }
                CompositionTarget.Rendering += Frame;
                w.CheckOpen(key);
                await w.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);   // laid out and drawn
                var ready = clock.Elapsed.TotalMilliseconds;
                await Task.Delay(500);
                CompositionTarget.Rendering -= Frame;
                if (!results.TryGetValue(key, out var list)) results[key] = list = new();
                list.Add((ready, pause));
            }
        Console.WriteLine($"{"page",-12}{"first open",12}{"after that",12}{"longest pause",15}   (ms)");
        foreach (var (key, list) in results)
            Console.WriteLine($"{key,-12}{list[0].Ready,12:0}{list.Skip(1).Average(x => x.Ready),12:0}{list.Skip(1).Max(x => x.Pause),15:0}");

        // at rest the app should do next to nothing
        w.CheckOpen("gaming");
        await Task.Delay(1500);
        var me = Process.GetCurrentProcess();
        foreach (var key in new[] { "home", "temps", "gaming" })
        {
            w.CheckOpen(key);
            await Task.Delay(1500);
            me.Refresh();
            var before = me.TotalProcessorTime; var at = Stopwatch.StartNew();
            await Task.Delay(6000);
            me.Refresh();
            Console.WriteLine($"processor use with {key} open: {(me.TotalProcessorTime - before).TotalMilliseconds / at.Elapsed.TotalMilliseconds * 100:0.0} % of one core");
        }
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        me.Refresh();
        Console.WriteLine($"memory: {me.PrivateMemorySize64 / 1048576} MB");

        // opening pages again and again must not pile anything up
        (long Kept, int Handles) Now() { for (var i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); } me.Refresh(); return (GC.GetTotalMemory(true) / 1024, me.HandleCount); }
        for (var set = 0; set < 4; set++)
        {
            for (var round = 0; round < 8; round++)
                foreach (var key in pages.Where(p => known.Contains(p) || p == "settings")) { w.CheckOpen(key); await w.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle); }
            await Task.Delay(1500);
            var (kept, handles) = Now();
            Console.WriteLine($"after opening every page {(set + 1) * 8} more times: {kept} KB kept, {handles} handles");
        }
        w.CheckClose();
    }
}
