using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using TrapShack.Core;
using TrapShack.Core.Drivers;
using TrapShack.Tweaks;
using TrapShack.Ui;
using TrapShack.Ui.Drivers;

namespace TrapShack.DryRun;

/// <summary>
/// What happens when something goes wrong or Windows speaks another language: a pretend winget, commands that can't start,
/// letters outside English. Only a throw-away folder is written to.
/// </summary>
static class DeepChecks
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    static object? Call(Type type, object? on, string method, params object?[] args) => type.GetMethod(method, Any)!.Invoke(on, args);
    static FieldInfo Field(Type type, string name) => type.GetField(name, Any)!;

    // ------------------------------------------------------------------ installing, stopping, uninstalling
    public static void Winget(Action<bool, string> check)
    {
        var folder = Directory.CreateTempSubdirectory("trapshack-winget-").FullName;
        var exe = Field(typeof(WingetService), "_exe");
        var (was, shell, person) = (exe.GetValue(null), Shell.DryRunner, WingetService.AsPerson);
        var app = new AppDef("nobody-nothing", "Nothing", "", "", "Nobody.Nothing", false, false, null, Array.Empty<string>());
        string Fake(string name, string body) { var f = Path.Combine(folder, name + ".cmd"); File.WriteAllText(f, "@echo off\r\n" + body + "\r\n"); return f; }
        (InstallResult R, double Seconds) Go(string fake, Func<CancellationToken, Task<InstallResult>> run, int? stopAfter = null)
        {
            exe.SetValue(null, fake);
            using var cts = new CancellationTokenSource();
            if (stopAfter is { } ms) cts.CancelAfter(ms);
            var clock = Stopwatch.StartNew();
            return (Task.Run(() => run(cts.Token)).Result, clock.Elapsed.TotalSeconds);
        }
        var quiet = new Progress<DlProgress>();
        try
        {
            // the uninstaller failed and winget can't say whether the app is still there
            var fails = Fake("fails", "echo Uninstall failed\r\nexit /b 5");
            var works = Fake("works", "echo Successfully uninstalled\r\nexit /b 0");
            const int NotThere = unchecked((int)0x8A150014);
            Shell.DryRunner = (_, _) => new(-1, "", "Timed out");
            check(!Go(fails, t => WingetService.UninstallAsync(app, quiet, t)).R.Ok, "a failed uninstall is called \"Uninstalled\" when winget didn't answer afterwards");
            check(Go(works, t => WingetService.UninstallAsync(app, quiet, t)).R.Ok, "an uninstall that worked is called failed when winget didn't answer afterwards");
            Shell.DryRunner = (_, _) => new(NotThere, "No installed package found matching input criteria.", "");
            check(Go(works, t => WingetService.UninstallAsync(app, quiet, t)).R.Ok, "an uninstall that worked is called failed");
            check(Go(fails, t => WingetService.UninstallAsync(app, quiet, t)).R.Ok, "an odd exit code counts for more than the app being gone");
            Shell.DryRunner = (_, _) => new(0, "Nothing  Nobody.Nothing  1.0", "");
            check(!Go(fails, t => WingetService.UninstallAsync(app, quiet, t)).R.Ok, "a failed uninstall is called \"Uninstalled\"");
            // it is here, but winget doesn't know it: its own uninstaller does it
            var (list, itself) = (WingetService.Installed, WingetService.ByItself);
            try
            {
                TrapShack.Core.Program Entry(string name) => new(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64, name, name, "", "", 0, null, null, null, "x.exe", false);
                var desk = AppCatalog.All.First(a => a.Id == "rustdesk-rustdesk");
                var stranger = Fake("stranger", "echo No installed package found\r\nexit /b -1978335212");
                Shell.DryRunner = (_, _) => new(0, "RustDesk  RustDesk.RustDesk  1.0", "");
                var ran = new List<string>(); var end = ProgramRemoval.End.Gone;
                WingetService.ByItself = p => { ran.Add(p.Name); return Task.FromResult(end); };
                WingetService.Installed = () => new() { Entry("Something else"), Entry("RustDesk") };
                check(Go(stranger, t => WingetService.UninstallAsync(desk, quiet, t)).R.Ok && ran.SequenceEqual(new[] { "RustDesk" }), "an app winget doesn't know isn't removed by its own uninstaller");
                end = ProgramRemoval.End.Cancelled;
                check(Go(stranger, t => WingetService.UninstallAsync(desk, quiet, t)).R is { Ok: false } no && no.Message.Contains("still installed"), "its own uninstaller was closed, and that isn't said");
                ran.Clear();
                Go(fails, t => WingetService.UninstallAsync(desk, quiet, t));
                check(ran.Count == 0, "a second uninstaller starts after one that failed for another reason");
                WingetService.Installed = () => new() { Entry("RustDesk"), Entry("rustdesk") };
                check(Go(stranger, t => WingetService.UninstallAsync(desk, quiet, t)).R is { Ok: false } two && two.Message.Contains("Uninstall") && ran.Count == 0, "it guesses which of two programs is meant");
            }
            finally { (WingetService.Installed, WingetService.ByItself) = (list, itself); }
            check(EdgeOps.ReinstallArgs.Contains("--source winget"), "putting Edge back fails while the Microsoft Store can't be reached");

            // what earlier versions of the app left in Temp
            var net = Path.Combine(folder, ".net", "App");
            foreach (var d in new[] { "now", "old1", "old2", "busy", "new" }) { Directory.CreateDirectory(Path.Combine(net, d)); File.WriteAllText(Path.Combine(net, d, "a.dll"), "x"); File.WriteAllText(Path.Combine(net, d, "b.dll"), "x"); }
            Directory.CreateDirectory(Path.Combine(folder, ".net", "Other", "old"));
            foreach (var d in new[] { "now", "old1", "old2", "busy" }) Directory.SetLastWriteTimeUtc(Path.Combine(net, d), DateTime.UtcNow.AddDays(-9));
            using (new FileStream(Path.Combine(net, "busy", "b.dll"), FileMode.Open, FileAccess.Read, FileShare.Read))
                check(Updater.RemoveOldCopies(Path.Combine(net, "now"), DateTime.UtcNow.AddDays(-1)) == 2, "the old copies of the app stay");
            check(Directory.GetFiles(net, "*", SearchOption.AllDirectories).Length == 6 && File.Exists(Path.Combine(net, "busy", "a.dll")) && Directory.Exists(Path.Combine(folder, ".net", "Other", "old")), "a copy that is in use, a new one or another program's lost files");
            check(Updater.RemoveOldCopies(null, DateTime.UtcNow) == 0 && Updater.RemoveOldCopies(folder, DateTime.UtcNow) == 0, "it cleans outside its own folder");

            // downloads: everything arrives, and a connection that goes quiet ends instead of hanging the window
            var whole = Enumerable.Range(0, 300_000).Select(i => (byte)i).ToArray();
            var got = new MemoryStream(); long last = 0;
            Downloads.CopyAsync(new MemoryStream(whole), got, d => last = d).GetAwaiter().GetResult();
            check(got.ToArray().SequenceEqual(whole) && last == whole.Length, "a download loses something");
            var pipe = new System.IO.Pipelines.Pipe();
            pipe.Writer.WriteAsync(new byte[1000]).AsTask().GetAwaiter().GetResult();   // then silence
            var silence = System.Diagnostics.Stopwatch.StartNew(); var gaveUp = "";
            try { Downloads.CopyAsync(pipe.Reader.AsStream(), new MemoryStream(), patience: TimeSpan.FromMilliseconds(400)).GetAwaiter().GetResult(); }
            catch (IOException ex) { gaveUp = ex.Message; }
            check(gaveUp.Contains("stopped half-way") && silence.Elapsed.TotalSeconds < 5, "a stalled download waits for ever");

            // the privacy tool's saved copy is only used again when it is the publisher's current one
            var kept = Path.Combine(folder, "kept.exe"); File.WriteAllBytes(kept, whole);
            check(PrivacyTool.IsSame(kept, 300_000, DateTimeOffset.UtcNow.AddDays(-2)) && !PrivacyTool.IsSame(kept, 300_001, DateTimeOffset.UtcNow.AddDays(-2))
                && !PrivacyTool.IsSame(kept, 300_000, DateTimeOffset.UtcNow.AddDays(1)) && !PrivacyTool.IsSame(kept, null, null) && !PrivacyTool.IsSame(kept + "x", 300_000, DateTimeOffset.UtcNow.AddDays(-2)), "an old copy counts as the current one");
            check(!PrivacyTool.IsSigned(kept, out var unsigned) && unsigned.Length > 0 && !PrivacyTool.IsSigned(Path.Combine(Environment.SystemDirectory, "notepad.exe"), out _), "a file that isn't the publisher's may run");

            // restore points straight from Windows
            check(RestorePoints.Made("20261224031500.000000-000").ToUniversalTime() == new DateTime(2026, 12, 24, 3, 15, 0, DateTimeKind.Utc) && RestorePoints.Made("nonsense") == DateTime.MinValue && RestorePoints.Made(null) == DateTime.MinValue, "a restore point gets the wrong time");
            if (new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator)) check(RestorePoints.Direct() != null,   // only an administrator may ask
                 "Windows doesn't answer about restore points");

            // DNS: only the adapters that go online, and "Automatic" puts every one of ours back
            foreach (var t in UtilityCatalog.Tools.Where(t => t.Section == "DNS" && t.Steps.Length > 0))
                check(t.Steps[0].Args.Contains("$_.HardwareInterface -or $way -contains $_.ifIndex") && !t.Steps[0].Args.Contains("Up' | ForEach-Object"), t.Id + " touches adapters that don't go online");

            // removing Windows apps
            var slow = AppxAction.Script(new[] { "Some.App", "It's*" }, true); var quick = AppxAction.Script(new[] { "Some.App" }, false);
            check(slow.Split("Get-AppxProvisionedPackage").Length == 2 && !quick.Contains("Get-AppxProvisionedPackage") && slow.Contains("'Some.App','It''s*'"), "the slow list is read more than once, or for nothing");
            check(AppxAction.WhyKept("HRESULT: 0x80073CFA error 0x80070032").Contains("part of this version") && !AppxAction.WhyKept("0x80073CFA").Contains("part of this version") && AppxAction.WhyKept("0x80073D02").Contains("open"), "why Windows kept an app");

            // Stop while its setup runs: a setup that is cut off leaves an app half installed
            Shell.DryRunner = (_, _) => new(NotThere, "", "");
            foreach (var (what, says) in new[] { ("in English", "echo Starting package install..."), ("in another language", "echo   100 MB / 100 MB\r\necho Paketinstallation wird gestartet..."),
                // winget 1.30 shows no sizes to other programs
                ("in another language, without sizes", "echo Wird heruntergeladen https://example.com/setup.exe\r\necho Der Installationshash wurde verifiziert\r\necho Paketinstallation wird gestartet...") })
            {
                var marker = Path.Combine(folder, "finished " + what + ".txt");
                var setup = Fake("setup " + what, says + "\r\nping -n 4 127.0.0.1 >nul\r\necho done > \"" + marker + "\"\r\nexit /b 0");
                var (r, _) = Go(setup, t => WingetService.InstallAsync(app, quiet, t), 1000);
                check(File.Exists(marker), $"Stop cuts off a setup that is under way ({what})");
                check(r.Ok, $"an app that did install is called stopped ({what})");
                File.Delete(marker);
                var u = new AppUpdate("Nobody.Nothing", "Nothing", "1", "2", "winget");
                var o = Go(setup, async t => { var x = await AppUpdates.UpdateAsync(u, quiet, t); return new(x.Ok, x.Message, x.Stopped); }, 1000).R;
                check(File.Exists(marker) && o.Ok, $"Stop cuts off an update that is under way ({what})");
            }
            // the Microsoft Store can't be reached: winget then installs nothing unless it is told where to look
            var asked = Path.Combine(folder, "asked.txt");
            var noStore = Fake("no store", $"echo %* >> \"{asked}\"\r\necho %* | findstr /c:\"--source winget\" >nul && exit /b 0\r\necho Please specify one of them using the --source option to proceed.\r\necho Nothing Nobody.Nothing winget\r\nexit /b -1978335173");
            check(Go(noStore, t => WingetService.InstallAsync(app, quiet, t)).R.Ok, "nothing can be installed while the Microsoft Store can't be reached");
            // a download without sizes stops at once too
            var never = Path.Combine(folder, "never.txt");
            var sizeless = Fake("sizeless", $"echo Downloading https://example.com/setup.exe\r\nping -n 6 127.0.0.1 >nul\r\necho x > \"{never}\"");
            var halted = Go(sizeless, t => WingetService.InstallAsync(app, quiet, t), 1000);
            check(halted.R.Cancelled && halted.Seconds < 4 && !File.Exists(never), "Stop doesn't end a download that shows no sizes");
            // but a download stops at once
            var late = Path.Combine(folder, "late.txt");
            var loading = Fake("loading", "echo   10.0 MB / 100 MB\r\nping -n 6 127.0.0.1 >nul\r\necho done > \"" + late + "\"");
            var (stopped, seconds) = Go(loading, t => WingetService.InstallAsync(app, quiet, t), 1000);
            check(stopped.Cancelled && seconds < 4 && !File.Exists(late), $"Stop doesn't stop a download ({seconds:0.0} s)");

            // a setup that refuses administrator rights (Spotify's) runs once more as the signed-in person
            var tries = Path.Combine(folder, "tries.txt");
            int Tries() => File.Exists(tries) ? File.ReadAllLines(tries).Length : 0;
            string Ends(int code) { File.Delete(tries); return Fake("ends", $"echo x>> \"{tries}\"\r\nexit /b {code}"); }
            var refuses = unchecked((int)0x8A150056);
            var starts = new List<(string File, string Args)>();
            void Person(int code, int after = 2) { starts.Clear(); var looks = 0; WingetService.AsPerson = (f, a) => { starts.Add((f, a)); return new(() => true, () => ++looks > after ? code : null, () => { }); }; }
            Person(0);
            var asked2 = Go(Ends(refuses), t => WingetService.InstallAsync(app, quiet, t)).R;
            check(asked2.Ok && Tries() == 1 && starts.Count == 1 && starts[0].Args.Contains("install --id Nobody.Nothing -e --source winget") && starts[0].Args.StartsWith("/d /s /c \"\""),
                $"a setup that refuses administrator rights isn't run as the signed-in person: {asked2.Message}");
            Person(0);
            var updated = Go(Ends(refuses), async t => { var x = await AppUpdates.UpdateAsync(new("Nobody.Nothing", "Nothing", "1", "2", "winget"), quiet, t); return new(x.Ok, x.Message); }).R;
            check(updated.Ok && starts.Count == 1 && starts[0].Args.Contains("upgrade --id Nobody.Nothing"), "an update that refuses administrator rights isn't run as the signed-in person");
            Person(refuses);
            var refused = Go(Ends(refuses), t => WingetService.InstallAsync(app, quiet, t)).R;
            check(!refused.Ok && starts.Count == 1 && Tries() == 1 && refused.Message.Contains("administrator rights"), $"a setup that refuses both ways: {refused.Message}");
            WingetService.AsPerson = (_, _) => throw new InvalidOperationException("no desktop");
            check(!Go(Ends(refuses), t => WingetService.InstallAsync(app, quiet, t)).R.Ok, "a second start that fails isn't told");
            Person(0);
            check(!Go(Ends(5), t => WingetService.InstallAsync(app, quiet, t)).R.Ok && starts.Count == 0 && Tries() == 2, "an ordinary failure is run as somebody else, or isn't tried twice");

            // why it didn't work, and a restart that is still needed
            var missing = Go(Ends(NotThere), t => WingetService.InstallAsync(app, quiet, t));
            check(!missing.R.Ok && missing.R.Message == WingetService.NotListed && Tries() == 1, $"an app that isn't in the list: {missing.R.Message}, tried {Tries()} times");
            var restart = Go(Ends(unchecked((int)0x8A150109)), t => WingetService.InstallAsync(app, quiet, t)).R;
            check(restart is { Ok: true, Restart: true }, "an app that needs a restart doesn't say so");
            foreach (var (code, word) in new[] { (0x8A150101u, "Close it"), (0x8A150107u, "internet"), (0x8A150105u, "full"), (0x8A150008u, "downloaded"), (0x8A150010u, "this PC"), (0x8A15010Au, "Restart"), (0x8A15003Au, "policy"), (0x8A150011u, "match"), (5u, "0x00000005") })
                check(WingetService.WhyNot(unchecked((int)code)).Contains(word) && !WingetService.WhyNot(unchecked((int)code)).Contains("pdate it"), $"0x{code:X8} is explained as: {WingetService.WhyNot(unchecked((int)code))}");
            check(WingetService.OwnPages.All(p => AppCatalog.All.Any(a => a.Id == p.Key) && p.Value.StartsWith("https://")), "an app's own page belongs to nothing");
        }
        finally { exe.SetValue(null, was); WingetService.AsPerson = person; Shell.DryRunner = shell; try { Directory.Delete(folder, true); } catch (IOException) { } }
    }

    // ------------------------------------------------------------------ letters outside English
    public static void Letters(Action<bool, string> check)
    {
        var shell = Shell.DryRunner;
        var culture = CultureInfo.CurrentCulture;
        var folder = Directory.CreateTempSubdirectory("trapshack-letters-").FullName;
        try
        {
            Shell.DryRunner = null;   // these really run; they only print, or touch the throw-away folder
            var said = Shell.PowerShell("Write-Output 'Grafikkarte für Jürgen, Čeština, 日本'").Output.Trim();
            check(said == "Grafikkarte für Jürgen, Čeština, 日本", $"PowerShell's answer loses its letters: {said}");

            // Windows prints in the system's own code page, whatever the region format is set to
            foreach (var name in new[] { culture.Name, "ru-RU", "ja-JP", "hi-IN" })
            {
                CultureInfo.CurrentCulture = new CultureInfo(name);
                var lines = new StringBuilder();
                CommandRunner.RunAsync("cmd.exe", "/d /c echo é ü █", null, (t, _, _) => { lock (lines) lines.Append(t); }, default).Wait();
                check(lines.ToString().Trim() == "é ü █", $"the terminal shows the wrong letters with the region set to {name}: {lines}");
            }
            CultureInfo.CurrentCulture = culture;

            // "Everyone" in Russian, the way icacls prints it there
            CommandRunner.Oem.GetString(Array.Empty<byte>());
            var russian = Encoding.GetEncoding(866).GetBytes("Все:(DENY)(W)");
            var blocked = Path.Combine(folder, "blocked"); var open = Path.Combine(folder, "open");
            Directory.CreateDirectory(blocked); Directory.CreateDirectory(open);
            Shell.Run("icacls.exe", $"\"{blocked}\" /deny \"*S-1-1-0:(W)\"");
            bool Denied(string p) => (bool)Call(typeof(Catalog), null, "IsDenied", p)!;
            check(Denied(blocked) && !Denied(open) && !Denied(Path.Combine(folder, "nowhere")), "a blocked folder isn't recognised");
            check(Catalog.ShowsDeny(Shell.Decode(russian, Encoding.GetEncoding(866)), "Все"), "a blocked folder isn't recognised on a Russian Windows");
            check(Shell.Run("cmd.exe", "/d /c echo é ü █").Output.Trim() == "é ü █", "an answer from one of Windows' older tools loses its letters");
            check(Shell.Decode(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("Čeština 日本")).ToArray(), Encoding.GetEncoding(866)) == "Čeština 日本", "an answer in UTF-8 loses its letters");
            Shell.Run("icacls.exe", $"\"{blocked}\" /remove:d \"*S-1-1-0\"");
            check(!Denied(blocked), "a folder that was unblocked still counts as blocked");

            // the hosts file: somebody's own notes in an older encoding stay exactly as they are
            var hosts = Path.Combine(folder, "hosts");
            foreach (var own in new[] { Encoding.Latin1.GetBytes("# für Jürgen\r\n127.0.0.1 server\r\n"), Encoding.UTF8.GetBytes("127.0.0.1 server # Čeština, voilà"), Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("# à")).ToArray() })
            {
                File.WriteAllBytes(hosts, own);
                var (text, letters) = Catalog.ReadHosts(hosts);
                SafeFile.Write(hosts, text, letters);
                check(File.ReadAllBytes(hosts).SequenceEqual(own), "changing the hosts file damages accented letters that were in it");
            }
            File.WriteAllText(hosts, "127.0.0.1 server", Encoding.Unicode);
            check(Catalog.ReadHosts(hosts).Text == "127.0.0.1 server", "a hosts file in UTF-16 isn't read");
        }
        finally { CultureInfo.CurrentCulture = culture; Shell.DryRunner = shell; try { Directory.Delete(folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }

    // ------------------------------------------------------------------ Windows refuses to start something
    static Shell.Result Blocked(string file, string args) => throw new Win32Exception(1260);   // "blocked by group policy"

    public static void Refused(Action<bool, string> check)
    {
        var shell = Shell.DryRunner;
        Shell.DryRunner = Blocked;
        try
        {
            void Calm(string what, Action run) { try { run(); check(true, what); } catch (Exception ex) { check(false, $"{what} crashes when Windows won't start its tool: {ex.GetType().Name}"); } }
            Calm("creating a restore point", () => check(!RestorePoint.Create().Ok, "a restore point that wasn't made is called made"));
            Calm("turning System Restore on", () => check(!RestorePoints.Enable().Ok, "System Restore is called on"));
            Calm("listing restore points", () => RestorePoints.List());
            Calm("deleting a restore point", () => check(!RestorePoints.Delete(1).Ok, "a restore point is called deleted"));
            var file = Path.Combine(Log.Dir, "x.reg"); Directory.CreateDirectory(Log.Dir); File.WriteAllText(file, "");
            Calm("putting a registry backup back", () => check(!RegBackup.Restore(file).Ok, "a backup is called restored"));
        }
        finally { Shell.DryRunner = shell; }

        var unreadable = Setting("deep.unreadable", () => throw new IOException("in use by another program"));
        bool? on = null;
        try { on = new TweakEngine().IsApplied(unreadable); } catch (IOException) { }
        check(on == false, "one setting that can't be read for a moment stops the whole run");
    }

    static Tweak Setting(string id, Func<bool> isOn)
    {
        var t = new Tweak { Id = id, Category = default, Title = "Example", Summary = "Example." };
        t.Actions.Add(new CustomAction("example", isOn, () => { }));
        return t;
    }

    // ------------------------------------------------------------------ in the real window
    public static int Window()
    {
        Log.Dir = Directory.CreateTempSubdirectory("trapshack-deep-").FullName;
        Assembly.SetEntryAssembly(typeof(App).Assembly);
        App.LayoutTest = true;
        MainWindow.CheckMode = true;
        var problems = new List<string>();
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.InitializeComponent();
        app.DispatcherUnhandledException += (_, e) => { problems.Add("crash: " + e.Exception.Message); e.Handled = true; };
        Dialogs.Intercept = (title, text) => Console.WriteLine($"   (says: {title})");
        app.Dispatcher.BeginInvoke(async () =>
        {
            try { await Walk((ok, what) => { if (!ok) problems.Add(what); }); }
            catch (Exception ex) { problems.Add("stopped: " + ex); }
            app.Shutdown();
        });
        app.Run();
        foreach (var p in problems) Console.WriteLine("  FAIL: " + p);
        Console.WriteLine(problems.Count == 0 ? "PASSED: the window stays usable when things go wrong" : $"FAILED: {problems.Count}");
        Environment.Exit(Math.Min(problems.Count, 100));
        return 0;
    }

    static async Task Walk(Action<bool, string> check)
    {
        var w = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -8000, Top = 0, Width = 1440, Height = 900, ShowActivated = false, ShowInTaskbar = false };
        w.Show();
        await w.CheckReady.Task;
        await Task.Delay(5000);
        IPageHost host = w;
        var busy = Field(typeof(MainWindow), "_busy");
        async Task Settle() { await w.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle); await Task.Delay(700); }

        // Windows won't start PowerShell or reg.exe
        w.CheckOpen("restore"); await Settle();
        var restore = (RestorePage)typeof(MainWindow).GetProperty("RestorePanel", Any)!.GetValue(w)!;
        Shell.DryRunner = Blocked;
        Call(typeof(MainWindow), w, "OnRestorePoint", w, new RoutedEventArgs()); await Settle();
        check(!host.Busy, "Create restore point: the app stays busy forever");
        check(w.BusyOverlay.Visibility != Visibility.Visible, "Create restore point: its cover stays over the whole window");
        busy.SetValue(w, false); w.BusyOverlay.Visibility = Visibility.Collapsed;
        Call(typeof(RestorePage), restore, "OnCreate", w, new RoutedEventArgs()); await Settle();
        check(!host.Busy, "Restore points, Create: the app stays busy forever");
        busy.SetValue(w, false); Field(typeof(RestorePage), "_working").SetValue(restore, false);
        Call(typeof(RestorePage), restore, "OnTurnOn", w, new RoutedEventArgs()); await Settle();
        check(Field(typeof(RestorePage), "_working").GetValue(restore) is false, "Restore points, Turn on: the page stays stuck");
        Shell.DryRunner = null;

        // a setting that can't be read back after it was switched
        Privileges.DryRunAdmin = true;   // the app itself always runs as administrator
        var reads = 0;
        var vm = new TweakVM(Setting("deep.locks", () => ++reads == 1 ? false : throw new IOException("in use by another program")), Verdict.Opt());
        await (Task)Call(typeof(MainWindow), w, "ToggleAsync", vm, true)!;
        check(vm.CanToggle && !host.Busy, "a switch stays grey after something went wrong");
        busy.SetValue(w, false);

        // drivers are installing: nothing else may start, and the other way round
        w.CheckOpen("drivers"); await Settle();
        var drivers = (DriversPage)typeof(MainWindow).GetProperty("DriversPanel", Any)!.GetValue(w)!;
        var installing = typeof(DriversPage).GetProperty("IsInstalling")!;
        installing.SetValue(drivers, true);
        check(host.Busy, "uninstalling, cleaning and repairs can start while drivers are being installed");
        installing.SetValue(drivers, false);
        check(!host.Busy, "the app stays busy after the drivers are done");
        busy.SetValue(w, true);
        Field(typeof(DriversPage), "_savedPc").SetValue(drivers, new PcProfile());
        var row = new SavedVM(new("none.inf", DateTime.Now, "Example", "X", "1.0", null, ""), null);
        Call(typeof(DriversPage), drivers, "OnPutBack", new Button { Tag = row }, new RoutedEventArgs()); await Settle();
        check(!drivers.IsInstalling, "a driver change can start while the app is changing something else");
        (Field(typeof(DriversPage), "_decision").GetValue(drivers) as TaskCompletionSource<bool>)?.TrySetResult(false); await Settle();
        busy.SetValue(w, false);
        w.CheckClose();
    }
}
