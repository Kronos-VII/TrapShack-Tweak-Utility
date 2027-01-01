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
            // which apps can't be had: only from a whole list, and never because the internet was gone
            {
                var two = AppCatalog.All.Where(a => a.Winget.Contains('.')).Take(6).ToList();
                var store = app with { Winget = "9ABCDEFGHIJK" };
                var lots = string.Join("\n", Enumerable.Range(0, 6000).Select(i => $"App {i}   Maker.App{i}   1.0"));
                string All(IEnumerable<AppDef> there) => lots + "\n" + string.Join("\n", there.Select(a => $"{a.Name}   {a.Winget}   1.0"));
                exe.SetValue(null, works);
                HashSet<string>? Ask(string list, int code, int storeCode)
                {
                    Shell.DryRunner = (_, a) => a.StartsWith("search") ? new(code, list, "") : new(storeCode, "", "");
                    try { return WingetService.NotOffered(two.Append(store).ToList()); } finally { Shell.DryRunner = shell; }
                }
                check(Ask(All(two), 0, 0) is { Count: 0 }, "an app that is offered counts as gone");
                check(Ask(All(two.Skip(1)), 0, NotThere) is { Count: 2 } g && g.Contains(two[0].Winget) && g.Contains(store.Winget), "an app that is gone isn't noticed");
                check(Ask(All(two), 0, 5) is { Count: 0 }, "a Store that can't be reached makes its app look gone");
                check(Ask("", 0, 0) == null && Ask(All(two), 1, 0) == null && Ask("Name Id Version\n" + two[0].Winget, 0, 0) == null && Ask(lots, 0, 0) == null, "half a list or an error counts as an answer");

                var card = new AppCardVM(AppCatalog.All.First(a => WingetService.OwnPages.ContainsKey(a.Id))) { Selected = true };
                card.Missing = true;
                check(!card.Selected && !card.CanSelect && !card.ShowTick && card.HasPage && card.Desc.Contains("website"), "an app that is gone can still be ticked");
                card.Selected = true; check(!card.Selected, "an app that is gone is ticked by a list");
                card.Installed = true; check(card.ShowTick && card.CanSelect && !card.HasPage && card.Desc == Words.Line(card.Def.Desc), "an app you have looks unavailable");
                card.Installed = false; card.Missing = false; card.Selected = true; check(card.Selected && card.ShowTick, "an app that is back can't be ticked");
            }
            // searching the whole list: table, hostile ids, order, half a list
            {
                var head = "Name                 Id                     Version\n" + new string('-', 51) + "\n";
                string Row(string n, string i, string v) => n.PadRight(21) + i.PadRight(23) + v;
                var some = string.Join("\n", new[] { Row("GIMP", "GIMP.GIMP", "3.0.4"), Row("GIMP Nightly", "GIMP.GIMP.Nightly", "3.1"), Row("Plug-ins for GIMP", "Somebody.Plugins", "1.0"),
                    Row("Two words", "Evil.App --force", "1.0"), Row("Quote", "Evil.\"App", "1.0"), Row("Dash", "-e.App", "1.0"), "\u5FAE\u4FE1\u8F93\u5165\u6CD5          Tencent.WeType         1.4.2", "broken" });
                var read = PackageList.Parse(head + some);
                check(string.Join(",", read.Select(p => p.Id)) == "GIMP.GIMP,GIMP.GIMP.Nightly,Somebody.Plugins,Tencent.WeType", "the package list is read as: " + string.Join(",", read.Select(p => p.Id)));
                check(read[0] is { Name: "GIMP", Version: "3.0.4" } && read[^1].Version == "1.4.2", "a package has the wrong name or version");
                check(PackageList.Parse("").Count == 0 && PackageList.Parse("No package found").Count == 0, "an error is read as packages");
                check(PackageList.Find(read.AsEnumerable().Reverse().ToList(), " gimp ").Select(p => p.Id).SequenceEqual(new[] { "GIMP.GIMP", "GIMP.GIMP.Nightly", "Somebody.Plugins" }), "the exact name doesn't come first");
                check(PackageList.Find(read, "nightly gimp").Count == 1 && PackageList.Find(read, "g").Count == 0 && PackageList.Find(read, "zzz").Count == 0, "searching for two words, one letter or nothing");
                exe.SetValue(null, works);
                List<PackageList.Package>? Asked(string list, int code) { Shell.DryRunner = (_, _) => new(code, list, ""); try { return PackageList.Read(); } finally { Shell.DryRunner = shell; } }
                var full = head + string.Join("\n", Enumerable.Range(0, 1500).Select(i => Row("App " + i, "Maker.App" + i, "1.0")));
                check(Asked(full, 0) is { Count: 1500 } && Asked(full, 1) == null && Asked(head + some, 0) == null && Asked("", 0) == null, "half a list or an error counts as the package list");
            }
            // the last changes, each with its own way back
            {
                var at = new DateTime(2026, 5, 1, 12, 0, 0);
                Journal.Entry Did(int day, string title, params string[] ids) => new(at.AddDays(day), Journal.Change, title, null, null, ids.Length == 0 ? null : ids.ToList());
                var on = new HashSet<string> { "a", "b", "c", "e" };
                var rows = LastChangeVM.From(new[] { Did(1, "first", "a", "b", "d"), Did(2, "apps installed"), Did(3, "again", "b"), Did(4, "undone already", "d"), Did(5, "newest", "c") }, id => on.Contains(id) ? "Setting " + id : null);
                check(string.Join("|", rows.Select(r => r.Title + ":" + string.Join(",", r.Left.Select(l => l.Id)))) == "Setting c:c|Setting b:b|first:a", "the last changes are " + string.Join("|", rows.Select(r => r.Title + ":" + r.Left.Count)));
                check(rows[0].Button == "Undo" && rows[0].Sub.StartsWith("Turned on ") && rows[2].Sub.Contains("1 of 3"), "a change that is partly undone doesn't say so");
                check(LastChangeVM.From(Enumerable.Range(1, 9).Select(i => Did(i, "x" + i, "a" + i)), id => id).Count == 3, "more than three last changes");
            }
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

    static Tweak Setting(string id, Func<bool> isOn, Action? apply = null, Action? undo = null)
    {
        var t = new Tweak { Id = id, Category = default, Title = "Example " + id, Summary = "Example." };
        t.Actions.Add(new CustomAction("example", isOn, apply ?? (() => { }), undo == null ? null : _ => undo()));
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

    static IEnumerable<T> Under<T>(DependencyObject at) where T : DependencyObject
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(at); i++)
        {
            var c = System.Windows.Media.VisualTreeHelper.GetChild(at, i);
            if (c is T t) yield return t;
            foreach (var x in Under<T>(c)) yield return x;
        }
    }

    delegate bool EachWindow(IntPtr window, IntPtr extra);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool EnumThreadWindows(uint thread, EachWindow each, IntPtr extra);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessageW(IntPtr window, int msg, IntPtr w, IntPtr l);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern bool ShutdownBlockReasonQuery(IntPtr window, System.Text.StringBuilder why, ref uint room);

    /// <summary>Only for Windows Sandbox: the window is busy for 40 seconds and notes every second that it is still there, while somebody signs out.</summary>
    public static int SignOut(string file)
    {
        Log.Dir = Directory.CreateTempSubdirectory("trapshack-deep-").FullName;
        Assembly.SetEntryAssembly(typeof(App).Assembly);
        App.LayoutTest = true; MainWindow.CheckMode = true;
        var app = new App();
        app.InitializeComponent();
        app.Dispatcher.BeginInvoke(async () =>
        {
            var w = new MainWindow(); w.Show(); await w.CheckReady.Task;
            for (var i = 0; i < 90; i++) { Field(typeof(MainWindow), "_busy").SetValue(w, i < 40); File.AppendAllText(file, $"{DateTime.Now:HH:mm:ss} {(i < 40 ? "busy" : "idle")}\r\n"); await Task.Delay(1000); }
        });
        app.Run();
        File.AppendAllText(file, $"{DateTime.Now:HH:mm:ss} closed\r\n");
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

        // Resizable BAR was off, was turned on in the BIOS, and the PC restarted: the old finding may not come back as if it were new
        var cfg = (Settings)Field(typeof(MainWindow), "_settings").GetValue(w)!;
        void Said(DateTime at) => (cfg.FpsCount, cfg.FpsNames, cfg.FpsAt, cfg.HealthScore, cfg.HealthAt) = (1, new() { "Resizable BAR" }, at, 61, at);
        void Show() { MainWindow.CheckMode = false; Call(typeof(MainWindow), w, "ShowFpsTab"); Call(typeof(MainWindow), w, "ShowHealthTab"); MainWindow.CheckMode = true; }
        Said(DateTime.Now.AddMilliseconds(-Environment.TickCount64).AddMinutes(-5)); Show();
        check(w.HomeFpsValue.Text == "Check" && !w.HomeFpsText.Text.Contains("Resizable"), $"the Dashboard still names what was wrong before the restart: {w.HomeFpsValue.Text}, {w.HomeFpsText.Text}");
        check(w.HomeHealthValue.Text == "Check", "PC Health's score from before the restart is still shown");
        Said(DateTime.Now); Show();
        check(w.HomeFpsValue.Text == "1 to fix" && w.HomeFpsText.Text.Contains("Resizable BAR") && w.HomeHealthValue.Text == "61 / 100", "what was found just now isn't shown");

        // a setting that can't be read back after it was switched
        Privileges.DryRunAdmin = true;   // the app itself always runs as administrator
        var reads = 0;
        var vm = new TweakVM(Setting("deep.locks", () => ++reads == 1 ? false : throw new IOException("in use by another program")), Verdict.Opt());
        await (Task)Call(typeof(MainWindow), w, "ToggleAsync", vm, true)!;
        check(vm.CanToggle && !host.Busy, "a switch stays grey after something went wrong");
        busy.SetValue(w, false);

        await HuntWindow.Run(w, check);

        // looking for a program that isn't there is no error in the console
        var said = new List<string>(); void Hear(string line) => said.Add(line);
        Log.Console += Hear;
        Shell.Ask("cmd.exe", "/c echo No installed package found& exit /b -1978335212", 20_000);
        check(!said.Any(l => l.Contains("exit code")), "the console shows an error code when a program simply isn't installed: " + string.Join(" / ", said));
        said.Clear(); Shell.Ask("cmd.exe", "/c exit /b 5", 20_000);
        check(said.Any(l => l.Contains("exit code 5")), "the console no longer shows a lookup that really failed");
        Log.Console -= Hear;

        // several settings in one go: what counts is how they are at the end, not right after each one
        var last = ""; var ready = false;
        TweakVM Shares(string id) => new(Setting(id, () => last == id, () => last = id), Verdict.Rec());
        var (firstOne, secondOne) = (Shares("deep.first"), Shares("deep.second"));
        var late = new TweakVM(Setting("deep.late", () => ready), Verdict.Rec()); var helper = new TweakVM(Setting("deep.helper", () => ready, () => ready = true), Verdict.Rec());
        var clash = (Dictionary<string, List<TweakVM>>)Field(typeof(MainWindow), "_clash").GetValue(w)!;
        clash["deep.first"] = new() { secondOne }; clash["deep.second"] = new() { firstOne };
        var run = (Task)Call(typeof(MainWindow), w, "ApplyCoreAsync", null, new List<TweakVM> { firstOne, secondOne }, false, "Example", false, null)!;
        await run; await Settle();
        var told = ((TextBlock)host.Dock.FindName("SubText")).Text;
        check(!firstOne.IsOn && secondOne.IsOn && told.StartsWith("1 changed, 1 couldn't be applied") && !told.Contains("Every change was read back"), "a setting another one switched off again is counted as applied: " + told);
        check(told.Contains(secondOne.T.Title), "it doesn't say which setting got in the way: " + told);
        check(firstOne.V.Fit == Fit.Recommended && !told.Contains("work on this PC"), "a setting another one switched off is taken for one this PC can't use");
        host.Dock.Dismiss();
        await (Task)Call(typeof(MainWindow), w, "ApplyCoreAsync", null, new List<TweakVM> { late, helper }, false, "Example", false, null)!; await Settle();
        told = ((TextBlock)host.Dock.FindName("SubText")).Text;
        check(late.IsOn && told.StartsWith("2 changed.") && told.Contains("Every change was read back"), "a setting that Windows reports a moment later is counted as failed: " + told);
        // a profile turns on what another setting, on now and not in the profile, has set differently: that switch may not stay on
        host.Dock.Dismiss(); busy.SetValue(w, false);
        check(secondOne.IsOn && !firstOne.IsOn, "the start of the profile check");
        await (Task)Call(typeof(MainWindow), w, "ApplyCoreAsync", null, new List<TweakVM> { firstOne }, false, "Example", false, null)!; await Settle();
        check(firstOne.IsOn && last == "deep.first", "a profile's setting isn't on");
        check(!secondOne.IsOn, "after a profile, a switch still shows on although another setting replaced it");
        clash.Remove("deep.first"); clash.Remove("deep.second"); host.Dock.Dismiss(); busy.SetValue(w, false);

        // a drop-down: another option that asks something first, or fails, may not cost you the one you have
        var chosen = "";
        TweakVM Option(string id, Action act) { var o = new TweakVM(Setting(id, () => chosen == id, act, () => { if (chosen == id) chosen = ""; }), Verdict.Opt()); (o.T.ChoiceGroup, o.T.ChoiceLabel) = ("deep.group", id); return o; }
        var mineNow = Option("deep.mine", () => chosen = "deep.mine");
        var asks = Option("deep.asks", () => chosen = "deep.asks"); asks.SetVerdict(new Verdict(Fit.Caution, "Example question."));
        var fails = Option("deep.fails", () => throw new IOException("in use"));
        var works = Option("deep.works", () => chosen = "deep.works");
        var vms = (List<TweakVM>)Field(typeof(MainWindow), "_vms").GetValue(w)!;
        var fake = new[] { mineNow, asks, fails, works };
        vms.AddRange(fake);
        await (Task)Call(typeof(MainWindow), w, "ToggleAsync", mineNow, true)!;
        var drop = new ChoiceVM("Example", fake);
        async Task Pick(TweakVM v) { Call(typeof(MainWindow), w, "OnChoicePick", new Border { DataContext = drop.Options.Single(o => o.Vm == v) }, new RoutedEventArgs()); await Settle(); }
        check(mineNow.IsOn, "the start of the drop-down check");
        await Pick(asks);
        check(chosen == "deep.mine" && mineNow.IsOn && !asks.IsOn, "saying no to another option of a drop-down switches off the one you had");
        if (chosen == "") await (Task)Call(typeof(MainWindow), w, "ToggleAsync", mineNow, true)!;
        await Pick(fails);
        check(chosen == "deep.mine" && mineNow.IsOn && !fails.IsOn, "an option of a drop-down that can't be set costs you the one you had");
        if (chosen == "") await (Task)Call(typeof(MainWindow), w, "ToggleAsync", mineNow, true)!;
        await Pick(works);
        check(chosen == "deep.works" && works.IsOn && !mineNow.IsOn, "another option of a drop-down doesn't take the place of the first");
        vms.RemoveAll(fake.Contains); busy.SetValue(w, false);

        // signing out: Windows asks every window of the app, the hidden one WPF makes too
        var mine = new List<IntPtr>();
        EnumThreadWindows(GetCurrentThreadId(), (h, _) => { mine.Add(h); return true; }, IntPtr.Zero);
        var main = new System.Windows.Interop.WindowInteropHelper(w).Handle;
        busy.SetValue(w, true);
        var ended = false; Application.Current.Exit += (_, _) => ended = true;
        var no = mine.Count(h => SendMessageW(h, 0x11, IntPtr.Zero, new IntPtr(unchecked((int)0x80000000))) == IntPtr.Zero);
        check(no >= 2, $"signing out in the middle of a change isn't held back ({no} of {mine.Count} windows said no)");
        await Settle();
        check(!ended && w.IsVisible, "signing out in the middle of a change closes the app");
        var why = new System.Text.StringBuilder(256); var room = (uint)why.Capacity;
        check(ShutdownBlockReasonQuery(main, why, ref room) && why.ToString().Contains("still making changes"), "Windows can't say why signing out has to wait");
        busy.SetValue(w, false); await Task.Delay(5600); room = 256;
        check(!ShutdownBlockReasonQuery(main, why, ref room), "signing out is still held back after the change is done");
        check(SendMessageW(main, 0x11, IntPtr.Zero, IntPtr.Zero) != IntPtr.Zero, "signing out is held back with nothing running");
        Field(typeof(MainWindow), "_closeConfirmed").SetValue(w, false);

        // drivers are installing: nothing else may start, and the other way round
        w.CheckOpen("drivers"); await Settle();
        var drivers = (DriversPage)typeof(MainWindow).GetProperty("DriversPanel", Any)!.GetValue(w)!;
        var installing = typeof(DriversPage).GetProperty("IsInstalling")!;
        installing.SetValue(drivers, true);
        check(host.Busy, "uninstalling, cleaning and repairs can start while drivers are being installed");
        // a restart with a countdown closes programs by force, so it would cut the install in half
        var ran = new List<string>();
        Shell.DryRunner = (file, args) => { ran.Add(file + " " + args); return new(0, "", ""); };
        var armed = Field(typeof(MainWindow), "_restartArmed");
        Call(typeof(MainWindow), w, "OnHomeRestart", w, new RoutedEventArgs()); await Settle();
        check(w.RestartBar.Visibility != Visibility.Visible && armed.GetValue(w) is false, "the Dashboard offers a restart while drivers are being installed");
        armed.SetValue(w, true);
        Call(typeof(MainWindow), w, "OnRestartNow", w, new RoutedEventArgs()); await Settle();
        check(!ran.Any(r => r.Contains("shutdown")), "Windows can be restarted while drivers are being installed");
        armed.SetValue(w, false); w.RestartBar.Visibility = Visibility.Collapsed; Shell.DryRunner = null;
        // with the keyboard alone: a question in the panel has the keyboard, and Tab stays in it
        Call(typeof(DriversPage), drivers, "OpenPanel", "Example", "Example"); 
        var asked = (Task<bool>)Call(typeof(DriversPage), drivers, "Ask", "Restart later", "Restart now")!; await Settle();
        var overlay = (FrameworkElement)drivers.FindName("Overlay");
        check(System.Windows.Input.FocusManager.GetFocusedElement(w) is Button { Content: "Restart later" }, "a question on the Drivers page can't be answered with the keyboard right away");
        check(System.Windows.Input.KeyboardNavigation.GetTabNavigation(overlay) == System.Windows.Input.KeyboardNavigationMode.Cycle, "Tab leaves the question for the page it covers");
        Call(typeof(DriversPage), drivers, "OnPanelSecondary", w, new RoutedEventArgs()); await asked; overlay.Visibility = Visibility.Collapsed;
        w.CheckOpen("cleaner:drive"); await Settle(); await Settle();
        var cleaner = (FrameworkElement)typeof(MainWindow).GetField("_cleanerPage", Any)!.GetValue(w)!;
        var openers = Under<Button>((ItemsControl)cleaner.FindName("DriveRows")).Where(b => b.IsVisible && System.Windows.Automation.AutomationProperties.GetName(b).StartsWith("Open ")).ToList();
        check(openers.Count > 0 && openers.All(b => b.Focusable && b.IsTabStop && b.FocusVisualStyle != null), "a folder on the drive can only be opened with the mouse");
        // the card at the right is about a row that is in the list, also after the list turned into another one
        var beside = (Workspace)cleaner.FindName("Work"); var listed = (ItemsControl)cleaner.FindName("DriveRows");
        foreach (var turn in new[] { "the biggest files", "the folders again" })
        {
            if (listed.Items.Count > 0) beside.Take((IDetails)listed.Items[listed.Items.Count - 1]);
            ((Button)cleaner.FindName("DriveFilesBtn")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); await Settle();
            check(beside.Picked is not DriveRowVM driveRow || listed.Items.Contains(driveRow), $"with {turn} listed, the card still tells about {(beside.Picked as DriveRowVM)?.Name}");
        }
        foreach (var drive in Under<RadioButton>((Panel)cleaner.FindName("DriveTabs")).Reverse().ToList())
        {
            if (listed.Items.Count > 0) beside.Take((IDetails)listed.Items[0]);
            drive.IsChecked = true; await Settle();
            check(beside.Picked is not DriveRowVM driveRow || listed.Items.Contains(driveRow), $"with {drive.Tag} picked, the card still tells about {(beside.Picked as DriveRowVM)?.Name} on the other drive");
        }
        openers = Under<Button>(listed).Where(b => b.IsVisible && System.Windows.Automation.AutomationProperties.GetName(b).StartsWith("Open ")).ToList();
        if (openers.Count > 0)
        {
            var node = Field(typeof(CleanerPage), "_node"); var was = node.GetValue(cleaner);
            openers[0].Focus(); openers[0].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); await Settle();
            check(node.GetValue(cleaner) != was, "Enter on a folder doesn't open it");
            check(System.Windows.Input.FocusManager.GetFocusedElement(w) is Button { Name: "DriveUp" }, "the keyboard loses its place when a folder opens");
            ((Button)cleaner.FindName("DriveUp")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); await Settle();
            check(node.GetValue(cleaner) == was && System.Windows.Input.FocusManager.GetFocusedElement(w) is Button { IsVisible: true }, $"the keyboard loses its place when you go back (same folder {node.GetValue(cleaner) == was}, on {System.Windows.Input.FocusManager.GetFocusedElement(w)} {(System.Windows.Input.FocusManager.GetFocusedElement(w) as FrameworkElement)?.Name} {(System.Windows.Input.FocusManager.GetFocusedElement(w) as UIElement)?.IsVisible})");
        }
        w.CheckOpen("drivers"); await Settle();

        // a warning about a startup program is about that program, not about letters that happen to be in its path
        string? Warns(string name, string publisher, string command) => (string?)Call(typeof(StartupPage), null, "StartupWarning", new StartupVM(new StartupEntry { Name = name, Publisher = publisher, Command = command }));
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var (name, publisher, command) in new[] { ("Notes", "Somebody", @"C:\Users\melanie\AppData\Local\Notes\Notes.exe"), ("Notes", "Somebody", @"C:\Notes\Notes.exe --open-at-login"), ("Notes", "Somebody", @"C:\Notes\bin\amd64\Notes.exe"),
                     ("Freelance Timer", "Somebody", @"C:\Timer\Timer.exe"), ("IntelliNotes", "Somebody", @"C:\Notes\Notes.exe"), ("Notes", "Somebody", @"C:\Notes\Notes.exe --reset"), ("Notes", "Somebody", home + @"\Razer files\Notes.exe") })
            check(Warns(name, publisher, command) == null, $"{name} ({command}) gets the warning of something else: {Warns(name, publisher, command)}");
        foreach (var (name, publisher, command, word) in new[] { ("Bitdefender Agent", "Bitdefender", @"C:\Program Files\Bitdefender\bdagent.exe", "security software"), ("Windows Security notification icon", "Microsoft Corporation", @"C:\Windows\System32\SecurityHealthSystray.exe", "Windows Security's"),
                     ("egui", "ESET", @"C:\Program Files\ESET\ESET Security\ecmds.exe", "security software"), ("Realtek HD Audio Universal Service", "Realtek Semiconductor", @"C:\Windows\System32\RtkAudUService64.exe", "sound"),
                     ("Logitech G HUB", "Logitech, Inc.", @"C:\Program Files\LGHUB\system_tray\lghub_system_tray.exe", "mouse"), ("LogiOptions", "", @"C:\Program Files\LogiOptionsPlus\logioptionsplus.exe", "mouse"), ("Elan touch", "ELAN Microelectronics", @"C:\Program Files\Elantech\ETDCtrl.exe", "touchpad"),
                     ("AMDNoiseSuppression", "Advanced Micro Devices", @"C:\Windows\System32\AMD\ANR\AMDNoiseSuppression.exe", "graphics"), ("igfxTray", "Intel Corporation", @"C:\Windows\System32\igfxTray.exe", "graphics"), ("iCUE", "Corsair", @"C:\Program Files\Corsair\iCUE.exe", "mouse"),
                     ("OneDrive", "Microsoft Corporation", home + @"\AppData\Local\Microsoft\OneDrive\OneDrive.exe", "syncing"), ("WavesSvc", "Waves Audio Ltd.", @"C:\Windows\System32\WavesSvc64.exe", "sound"), ("Synaptics TouchPad", "Synaptics", @"C:\Program Files\Synaptics\SynTPEnh.exe", "touchpad"),
                     ("Malwarebytes", "Malwarebytes", @"C:\Program Files\Malwarebytes\mbamtray.exe", "security software"), ("Razer Synapse", "Razer Inc.", @"C:\Program Files\Razer\Synapse.exe", "mouse"), ("Avast Antivirus", "AVAST Software", @"C:\Program Files\Avast\AvLaunch.exe", "security software") })
            check(Warns(name, publisher, command)?.Contains(word) == true, $"{name} gets the wrong warning, or none: {Warns(name, publisher, command)}");

        // an entry removed while the icons are still coming in
        var startup = new StartupPage(); Task? second = null; var counted = 0;
        startup.Counted += () =>
        {
            if (counted++ > 0) return;
            File.WriteAllText(Path.Combine(Log.Dir, "startup-removed.json"), System.Text.Json.JsonSerializer.Serialize(new[] { new RemovedStartup { Name = "Old program", Command = @"C:\gone.exe", When = DateTime.Now } }));
            second = startup.LoadAsync();
        };
        await startup.LoadAsync(); if (second != null) await second;
        check(((System.Collections.ICollection)Field(typeof(StartupPage), "_removed").GetValue(startup)!).Count == 1, "a startup entry removed while the page still loads stays on the page");
        File.Delete(Path.Combine(Log.Dir, "startup-removed.json"));

        // a graphics card that stops answering (its driver was replaced, a laptop switched it off)
        var temps = new MonitorPage(); var parts = (List<MonitorDeviceVM>)Field(typeof(MonitorPage), "_devices").GetValue(temps)!;
        SensorReading At(string part, double v) => new(part + " temperature", $"{v:0} °C", false, Exact: v);
        Call(typeof(MonitorPage), temps, "Apply", new List<SensorReading> { At("CPU", 50), At("GPU", 81) }, 1.0);
        Call(typeof(MonitorPage), temps, "Apply", new List<SensorReading> { At("CPU", 51) }, 2.0);
        check(parts.First(p => p.Key == "CPU").Big == "51" && parts.First(p => p.Key == "GPU") is { Big: "—", Level: "none" }, "a graphics card that no longer answers keeps showing its last temperature: " + parts.First(p => p.Key == "GPU").Big);

        // switching between dark and light: nothing keeps the colours of the other look
        System.Windows.Media.Color Now(string key) => ((System.Windows.Media.SolidColorBrush)Application.Current.Resources[key]).Color;
        static System.Windows.Media.Color? Of(object? brush) => (brush as System.Windows.Media.SolidColorBrush)?.Color;
        var icon = new System.Windows.Media.Imaging.WriteableBitmap(4, 4, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null); icon.Freeze();
        w.CheckOpen("apps"); await Settle(); w.CheckOpen("winapps"); await Settle();
        var appsPage = (AppsPage)Field(typeof(MainWindow), "_appsPage").GetValue(w)!; appsPage.ShowUninstall(); await Settle();
        var lettered = ((List<ProgramVM>)Field(typeof(AppsPage), "_programs").GetValue(appsPage)!).First(a => a.Art.NeedsRealIcon);
        lettered.Art.UseRealIcon(icon);
        var winApps = (List<WinAppVM>)Field(typeof(DebloatAppsPage), "_all").GetValue(Field(typeof(MainWindow), "_debloatAppsPage").GetValue(w))!;
        var winApp = new WinAppVM(WinAppCatalog.All[0]) { Photo = icon }; winApps.Add(winApp);
        var toldTile = false; winApp.PropertyChanged += (_, e) => toldTile |= e.PropertyName == nameof(WinAppVM.TileBg);
        var dock = ((IPageHost)w).Dock; dock.Begin("Example", new[] { ("One", ""), ("Two", "") }, true); dock.StartStep(0);
        Call(typeof(ProgressDock), dock, "OnCancel", w, new RoutedEventArgs()); dock.SetStepProgress(0.5, "40%");
        check(((TextBlock)dock.FindName("SubText")).Text.StartsWith("Stopping"), "after Stop, the progress panel goes back to saying it is busy with the step");
        dock.Finish("Example", "Example", 1, 1, false); await Settle();
        var amberBefore = Now("AmberBrush");
        var wasLight = TrapShack.Ui.ThemeMode.IsLight; TrapShack.Ui.ThemeMode.Apply(!wasLight); await Settle();
        check(Of(lettered.Art.Tile) == Now("CardHoverBrush"), "Uninstall: the tile behind a program's own icon keeps the colour of the other look");
        check(toldTile && Of(winApp.TileBg) == Now("CardHoverBrush"), "Debloat apps: the tile behind an app's icon keeps the colour of the other look");
        var (figure, sign) = (Of(((TextBlock)dock.FindName("PercentText")).Foreground), Of(((WorkMark)dock.FindName("Mark")).Children.OfType<SectionIcon>().Single(g => g.Visibility == Visibility.Visible).Foreground));
        check(Now("AmberBrush") != amberBefore && figure == Now("AmberBrush") && sign == Now("AmberBrush"), $"the result in the progress panel keeps the colours of the other look (figure {figure}, sign {sign}, amber was {amberBefore}, is {Now("AmberBrush")})");
        TrapShack.Ui.ThemeMode.Apply(wasLight); winApps.Remove(winApp); dock.Dismiss(); await Settle();

        // memory and drives went quiet too; and a part that comes back shows its figures again
        Call(typeof(MonitorPage), temps, "Apply", new List<SensorReading> { At("GPU", 60), new("RAM used", "15.1 / 31.6 GB", false, 48) }, 3.0);
        check(parts.First(p => p.Key == "GPU").Big == "60" && parts.First(p => p.Key == "CPU").Level == "none" && parts.First(p => p.Key == "RAM").Level == "ok", "a part that answers again, or one that stopped");

        // done, and the panel waits for its button: closing the app or signing out is fine again
        var answer = Field(typeof(DriversPage), "_decision");
        string? Waits() => (string?)Call(typeof(MainWindow), w, "WaitWhy");
        bool Stays() { var e = new System.ComponentModel.CancelEventArgs(); Call(typeof(MainWindow), w, "OnWindowClosing", w, e); return e.Cancel; }
        check(Waits() != null && Stays(), "the app can be closed while drivers are being installed");
        answer.SetValue(drivers, new TaskCompletionSource<bool>());
        check(Waits() == null && !Stays(), "the app says drivers are installing when it only waits for a button");
        answer.SetValue(drivers, null);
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
