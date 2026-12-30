using System.Windows;
using System.Windows.Threading;
using TrapShack.Core;

// Windows' own libraries only ever come from System32, never from the folder the app happens to be in (often Downloads)
[assembly: System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]

namespace TrapShack;

public partial class App : Application
{
    static Mutex? _singleInstance;   // held for as long as the app runs, so a second copy can tell

    /// <summary>The layout test opens the windows itself. Always false in the app.</summary>
    internal static bool LayoutTest;

    /// <summary>How long Windows and .NET took before the app's own code started (for the "Opened" line in the log).</summary>
    public static long CodeStartedAfter { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        AppCulture.Use();
        Ui.InfoBoxes.SetUp();
        CodeStartedAfter = (long)(DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime).TotalMilliseconds;
        if (LayoutTest) { base.OnStartup(e); return; }
        // the second half of an update: puts the new version in place, without a window
        if (Updater.IsInstallRun(e.Args))
        {
            try { Updater.FinishInstall(e.Args); }
            catch (Exception ex) { Log.Error("Update: " + ex); }
            Shutdown();
            return;
        }
        // "--pcscan" is only used by Test everything.bat. It only reads; it never changes anything on the PC.
        if (e.Args.Any(a => a.Equals("--pcscan", StringComparison.OrdinalIgnoreCase)))
        {
            base.OnStartup(e);
            RunPcScan(e.Args);
            return;
        }

        // "--selftest" is only used by Test everything.bat (inside Windows Sandbox) and the GitHub build; a normal start never takes this path
        if (e.Args.Any(a => a.Equals("--selftest", StringComparison.OrdinalIgnoreCase)))
        {
            base.OnStartup(e);
            RunSelfTest(e.Args);
            return;
        }

        // Two copies changing the same settings at once could corrupt the saved originals.
        _singleInstance = new Mutex(true, @"Global\TrapShackTweakUtility", out var isFirst);
        if (!isFirst)
        {
            if (!OwnWindow.ShowOpenCopy()) new Ui.DialogWindow("Already running", "TrapShack Tweak Utility is already open. Look for it on the taskbar.", "OK", null)
                { WindowStartupLocation = WindowStartupLocation.CenterScreen, ShowInTaskbar = true }.ShowDialog();
            Shutdown();
            return;
        }

        StartClock.Reached("one copy only");
        // the saved originals are read back with administrator rights, so only administrators may change them
        try { Privileges.SecureFolder(Log.Dir); }
        catch (Exception ex) { Log.Error("Could not protect the data folder: " + ex.Message); }
        StartClock.Reached("data folder");

        try
        {
            var st = TrapShack.Core.Settings.Load();
            // one time only: the earlier default reds move to the new red (anyone can pick them again in Settings)
            if (!st.AccentRedUpdated)
            {
                if (st.Accent.Equals("#E5213B", StringComparison.OrdinalIgnoreCase) || st.Accent.Equals("#C8102E", StringComparison.OrdinalIgnoreCase))
                    st.Accent = TrapShack.Core.Settings.DefaultAccent;
                st.AccentRedUpdated = true;
                st.Save();
            }
            if (!st.AccentRedUpdated2)
            {
                if (st.Accent.Equals("#D3121F", StringComparison.OrdinalIgnoreCase)) st.Accent = TrapShack.Core.Settings.DefaultAccent;
                st.AccentRedUpdated2 = true;
                st.Save();
            }
            TrapShack.Ui.AccentTheme.Apply(TrapShack.Ui.AccentTheme.TryParse(st.Accent, out var accent) ? accent : TrapShack.Ui.AccentTheme.Current);
        }
        catch (Exception ex) { TrapShack.Core.Log.Error("Could not apply saved accent: " + ex.Message); }

        StartClock.Reached("accent");
        DispatcherUnhandledException += OnUnhandled;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Log.Error("Fatal: " + args.ExceptionObject);
        // if a driver install was cut off (power loss) while it had the Windows Update driver setting lifted, put it back
        try { TrapShack.Core.Drivers.WuDriverPolicy.RecoverIfNeeded(); }
        catch (Exception ex) { Log.Error("Driver policy check: " + ex.Message); }
        Task.Run(() => BlankIcon.Heal());
        Task.Delay(20_000).ContinueWith(_ => Updater.CleanUp());   // once the half that installed an update has closed
        base.OnStartup(e);
        StartClock.Reached("window starting");
        new MainWindow().Show();
    }

    static string OutDir(string[] args)
    {
        var at = Array.FindIndex(args, a => a.Equals("--out", StringComparison.OrdinalIgnoreCase));
        return at >= 0 && at + 1 < args.Length ? args[at + 1] : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    }

    /// <summary>
    /// The scan on your own PC (Test everything.bat). It only reads: every setting's state, the hardware, the sensors,
    /// what the cleaner would find, and every page opened once. Every value the app can change is read before and after,
    /// and the report shows they're identical. Nothing is switched, removed, cleaned or installed.
    /// </summary>
    async void RunPcScan(string[] args)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        _singleInstance = new Mutex(true, @"Global\TrapShackTweakUtility", out var isFirst);
        if (!isFirst)
        {
            MessageBox.Show("Close TrapShack Tweak Utility first, then run Test everything.bat again.", "TrapShack PC scan", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }
        DispatcherUnhandledException += (_, ev) => { Log.Error("PC scan: " + ev.Exception); ev.Handled = true; };

        var outDir = OutDir(args);
        System.IO.Directory.CreateDirectory(outDir);
        var window = TrapShack.Ui.SelfTest.MakeWindow(out var progress, out var done, heading: "TrapShack PC scan",
            runningNote: "This only reads. Nothing on your PC is switched on or off, removed, cleaned or installed. The app's window opens by itself to check every page, then closes. Please leave the PC alone for a few minutes.",
            doneNote: "Finished. This window closes by itself.");
        window.Show();
        var started = DateTime.Now;
        var scan = new TrapShack.Ui.FullTest.PcScan(outDir);
        int failures;
        try
        {
            await Task.Run(() => scan.ReadEverything(progress));
            var pages = await TrapShack.Ui.FullTest.RunPageCheck(System.IO.Path.Combine(outDir, "Pages"), progress);
            await Task.Run(() => scan.Finish(pages, progress));
            failures = scan.Failures;
            // the Drivers page's own read-only report: what it would offer on this PC (nothing is installed or changed)
            try { await TrapShack.Core.Drivers.DriverSelfCheck.WriteReportAsync(outDir); }
            catch (Exception ex) { Log.Error("Driver report: " + ex.Message); }
        }
        catch (Exception ex) { Log.Error("PC scan crashed: " + ex); failures = -1; }
        var summary = TrapShack.Ui.FullTest.WriteSummary(outDir, "this PC", started, new() { ("PC scan (reads only)", "TrapShack PC scan.txt", failures) });
        done(failures, summary);
        await Task.Delay(2500);
        Shutdown();
    }

    /// <summary>Runs TrapShack.Ui.SelfTest. Refuses to run anywhere but Windows Sandbox or a GitHub build machine.</summary>
    void RunSelfTest(string[] args)
    {
        if (!TrapShack.Ui.SelfTest.Allowed)
        {
            MessageBox.Show("The self-test only runs inside Windows Sandbox, so it can never change a real PC.\n\n" +
                            "Use \"Test everything.bat\" in the project folder instead.", "TrapShack self-test",
                            MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        var outDir = OutDir(args);
        var report = System.IO.Path.Combine(outDir, "TrapShack self-test.txt");

        if (args.Any(a => a.Equals("--headless", StringComparison.OrdinalIgnoreCase)))
        {
            // GitHub build machine: no window, the exit code says whether anything failed
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Task.Run(() =>
            {
                int failures;
                try { failures = TrapShack.Ui.SelfTest.Run(outDir); }
                catch (Exception ex) { Log.Error("Self-test crashed: " + ex); failures = -1; }
                Dispatcher.Invoke(() => Shutdown(failures == 0 ? 0 : 1));
            });
            return;
        }

        if (args.Any(a => a.Equals("--full", StringComparison.OrdinalIgnoreCase)))
        {
            // "--only apps": a quick run of just the installing, uninstalling and tight-spot steps
            var at = Array.FindIndex(args, a => a.Equals("--only", StringComparison.OrdinalIgnoreCase));
            RunFullSandbox(outDir, at >= 0 && at + 1 < args.Length ? args[at + 1] : null);
            return;
        }

        var window = TrapShack.Ui.SelfTest.MakeWindow(out var progress, out var done);
        window.Show();
        Task.Run(() =>
        {
            int failures;
            try { failures = TrapShack.Ui.SelfTest.Run(outDir, progress); }
            catch (Exception ex) { Log.Error("Self-test crashed: " + ex); failures = -1; }
            done(failures, report);
        });
    }

    /// <summary>
    /// Everything, inside Windows Sandbox: every page, every setting on and off, then every feature, utility, one-time
    /// action and removal for real. The summary is written last; Test everything.bat waits for it.
    /// </summary>
    async void RunFullSandbox(string outDir, string? only = null)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        DispatcherUnhandledException += (_, ev) => { Log.Error("Sandbox test: " + ev.Exception); ev.Handled = true; };
        System.IO.Directory.CreateDirectory(outDir);
        var window = TrapShack.Ui.SelfTest.MakeWindow(out var progress, out var done, heading: "TrapShack full test",
            runningNote: "Part 1: every page.  Part 2: Apply recommended for real, then everything undone and compared.  Part 3: every setting on, checked, off, checked.  Part 4: every feature, utility, one-time action and app removal, for real. " +
                         "This all happens inside the Sandbox, which is thrown away when it closes. It takes a while; you can leave it.",
            doneNote: "Finished. The results are already on your PC; the Sandbox can be closed.");
        window.Show();
        var started = DateTime.Now;
        var parts = new List<(string, string, int)>();

        int pageFails, applyFails; int? lookFails = null;
        try
        {
            var all = await TrapShack.Ui.FullTest.RunPageCheck(System.IO.Path.Combine(outDir, "Pages"), progress, only);
            static string Lines(IEnumerable<TrapShack.Ui.FullTest.Row> rows) =>
                string.Join("\n", rows.Select(r => $"[{r.Outcome}] {r.Name}" + (r.Detail != null ? "\n      " + r.Detail.Replace("\n", "\n      ") : "")));
            var looks = all.Where(r => r.Part == "How Windows looks").ToList();
            var pages = all.Where(r => r.Part != "Apply recommended" && r.Part != "How Windows looks").ToList();
            var apply = all.Where(r => r.Part == "Apply recommended").ToList();
            System.IO.File.WriteAllText(System.IO.Path.Combine(outDir, "TrapShack page check.txt"), Lines(pages));
            System.IO.File.WriteAllText(System.IO.Path.Combine(outDir, "TrapShack Apply recommended check.txt"),
                "Apply recommended, for real: everything applied together, the app restarted, applied again, everything undone, every value compared.\n" +
                "CHECK = a difference to look at (not counted as a failure).\n\n" + Lines(apply));
            if (looks.Count > 0)
            {
                System.IO.File.WriteAllText(System.IO.Path.Combine(outDir, "TrapShack Windows look check.txt"),
                    "What Windows looks like before, with everything applied, and after undo.\nCHECK = a difference to look at in the pictures (not counted as a failure).\n\n" + Lines(looks));
                lookFails = looks.Count(r => r.Outcome == "FAIL");
            }
            pageFails = pages.Count(r => r.Outcome == "FAIL");
            applyFails = apply.Count(r => r.Outcome == "FAIL");
        }
        catch (Exception ex) { Log.Error("Page check crashed: " + ex); pageFails = -1; applyFails = -1; }
        parts.Add(("Part 1: every page", "TrapShack page check.txt + Pages folder", pageFails));
        parts.Add(("Part 2: Apply recommended for real, undo, everything back exactly", "TrapShack Apply recommended check.txt", applyFails));

        var looked = lookFails is { } odd ? ("Part 2: how Windows looks", "TrapShack Windows look check.txt + Windows pictures folder", odd) : ((string, string, int)?)null;

        int settingFails = 0;
        try { if (only == null) settingFails = await Task.Run(() => TrapShack.Ui.SelfTest.Run(outDir, progress)); }
        catch (Exception ex) { Log.Error("Self-test crashed: " + ex); settingFails = -1; }
        parts.Add(("Part 3: every setting on and off, one by one", "TrapShack self-test.txt", settingFails));

        int extraFails;
        try { extraFails = await Task.Run(() => TrapShack.Ui.FullTest.RunSandboxExtras(outDir, progress, only)); }
        catch (Exception ex) { Log.Error("Features test crashed: " + ex); extraFails = -1; }
        if (only != null) parts.RemoveRange(1, 2);   // a quick run says nothing about what it left out
        parts.Add(("Part 4: features, utilities, one-time actions, removals", "TrapShack features and one-time actions.txt", extraFails));

        if (looked is { } l) parts.Insert(2, l);
        var summary = TrapShack.Ui.FullTest.WriteSummary(outDir, "Windows Sandbox", started, parts);
        var total = parts.Any(p => p.Item3 < 0) ? -1 : parts.Sum(p => p.Item3);
        done(total, summary);
    }

    static bool _telling;

    static void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Unhandled: " + e.Exception);
        e.Handled = true;
        if (_telling) return;   // the same fault again, from a timer say: one message is enough
        _telling = true;
        var says = "You can keep using TrapShack. If something looks wrong, close it and open it again.\n\n" + TrapShack.Core.PlainError.Say(e.Exception) + "\n\nThe details are in the log:\n" + Log.FilePath;
        const string title = "TrapShack ran into an error";
        try
        {
            // the app's own window; Windows' plain box only when there is nothing to show it over, or drawing it is what fails
            if (Current?.MainWindow is { IsLoaded: true, IsVisible: true } main) TrapShack.Ui.Dialogs.Info(main, title, says);
            else MessageBox.Show(says, title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            Log.Error("The error window: " + ex.Message);
            MessageBox.Show(says, title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { _telling = false; }
    }
}
