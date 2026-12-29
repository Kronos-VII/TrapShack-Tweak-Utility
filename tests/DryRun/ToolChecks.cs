using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using TrapShack.Core;
using TrapShack.Tweaks;
using TrapShack.Ui;
using End = TrapShack.Core.ProgramRemoval.End;
using Entry = TrapShack.Core.Program;

namespace TrapShack.DryRun;

/// <summary>Uninstalling, drive space, Wi-Fi, heat, app lists, battery and the graphics card per game. Everything on pretend folders, programs and hardware.</summary>
static class ToolChecks
{
    static Entry P(string name, string maker = "Acme Ltd", string? folder = null, string command = @"C:\Windows\System32\cmd.exe /c exit", bool msi = false, string? icon = null, RegistryHive hive = RegistryHive.LocalMachine) =>
        new(hive, RegistryView.Registry64, name, name, maker, "1.0", 0, null, folder, icon, command, msi);

    static string Folder() { var d = Path.Combine(AppContext.BaseDirectory, "pretend-" + Guid.NewGuid().ToString("N")[..8]); Directory.CreateDirectory(d); return d; }

    static void Cmd(string args) { using var p = Process.Start(new ProcessStartInfo("cmd.exe", "/d /c " + args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!; p.WaitForExit(20_000); }

    // ------------------------------------------------------------------ the list of programs
    public static void List(Action<bool, string> check)
    {
        const string guid = "{11111111-2222-3333-4444-555555555555}";
        Entry? Read(string key, params (string, object)[] values) => Programs.Read(RegistryHive.LocalMachine, RegistryView.Registry64, key, n => values.FirstOrDefault(v => v.Item1 == n).Item2);
        (string, object) N = ("DisplayName", "Tool"), U = ("UninstallString", @"""C:\Program Files\Tool\unins000.exe"" /x");
        check(Read("Tool", N, U) is { Name: "Tool", Msi: false, Bytes: 0 }, "an ordinary program isn't listed");
        check(Read("Tool", U) == null && Read("Tool", N) == null, "an entry without a name or without an uninstaller is listed");
        foreach (var (name, value) in new (string, object)[] { ("SystemComponent", 1), ("NoRemove", 1), ("ParentKeyName", "Office"), ("ParentDisplayName", "Office"), ("ReleaseType", "Security Update"), ("ReleaseType", "Hotfix") })
            check(Read("Tool", N, U, (name, value)) == null, $"an entry with {name} = {value} is listed");
        check(Read("Tool", N, U, ("SystemComponent", 0)) != null, "SystemComponent 0 hides a program");
        check(Read(guid, N, ("WindowsInstaller", 1), ("UninstallString", "MsiExec.exe /I" + guid)) is { Msi: true, Command: "msiexec.exe /x " + guid + " /norestart" }, "Windows Installer is told to change a program instead of removing it");
        check(Read("Tool & del", N, ("WindowsInstaller", 1)) == null, "something that isn't a product code goes to msiexec");
        check(Read("Tool", N, U, ("EstimatedSize", 2048), ("InstallDate", "20260102")) is { Bytes: 2048 * 1024, Installed: { Year: 2026, Month: 1, Day: 2 } }, "size or date is read wrong");
        check(Read("Tool", N, U, ("InstallDate", "20991231"))!.Installed == null && Read("Tool", N, U, ("InstallDate", "1/2/2020"))!.Installed == null, "an impossible date is shown");
        check(Read("Tool", ("DisplayName", "To\u202Eol\r\n"), U)!.Name == "Tool", "invisible letters stay in a name");
        check(Read("Tool", N, ("UninstallString", @"C:\Windows\System32\cmd.exe /c x"))!.Folder == null, "Windows' own folder counts as a program's folder");

        // where the path ends
        bool Has(string f) => f is @"C:\Program Files\My App\un inst.exe" or @"C:\App\u.exe" or @"C:\App\setup.exe.exe";
        check(Programs.Split(@"C:\Program Files\My App\un inst.exe /S", Has) == (@"C:\Program Files\My App\un inst.exe", "/S"), "a path with spaces and no quotes");
        check(Programs.Split("\"C:\\Program Files\\My App\\un inst.exe\" \"a b\"", Has) == (@"C:\Program Files\My App\un inst.exe", "\"a b\""), "a path in quotes");
        check(Programs.Split(@"C:/App/u.exe", Has) == (@"C:\App\u.exe", "") && Programs.Split(@"C:\App\u /x", Has) == (@"C:\App\u.exe", "/x"), "slashes, or no ending");
        check(Programs.Split(@"C:\Program Files\Gone\u.exe", Has) == null && Programs.Split(@"C:\Program.exe Files\My App\x.exe", Has) == null && Programs.Split("", Has) == null && Programs.Split("\"", Has) == null, "a missing uninstaller is started");
        check(Programs.Split("evil.exe /x", Has) == null && Programs.Split(@"..\evil.exe", Has) == null, "a program without a folder is looked for");
        check(Programs.Split("MsiExec.exe /X{1}", Has) is { Args: "/X{1}" } m && m.File.EndsWith(@"\msiexec.exe", StringComparison.OrdinalIgnoreCase) && m.File.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase), "Windows Installer isn't taken from Windows' folder");

        foreach (var (name, kind) in new[] { ("Microsoft Visual C++ 2015-2022 Redistributable (x64)", ProgramKind.Runtime), ("NVIDIA Graphics Driver 581.1", ProgramKind.Driver), ("Malwarebytes version 5", ProgramKind.Security), ("Discord", ProgramKind.Ordinary), ("Display Driver Uninstaller", ProgramKind.Ordinary), ("Riot Vanguard", ProgramKind.Runtime) })
            check(Programs.KindOf(name, "") == kind, $"{name} counts as {Programs.KindOf(name, "")}");
        check(Programs.Caution(ProgramKind.Ordinary) == "" && new[] { ProgramKind.Runtime, ProgramKind.Driver, ProgramKind.Security }.All(k => Programs.Caution(k).Length > 20), "the warnings");
    }

    // ------------------------------------------------------------------ waiting for an uninstaller
    public static void Removing(Action<bool, string> check)
    {
        var closed = 0;
        // busy for so many looks, gone from Windows' list after so many looks (-1: never), and how it ended
        End Run(Entry p, int busy, int goneAfter, int? code = 0, int stopAfterMs = 0, Exception? fails = null)
        {
            int looks = 0, asked = 0;
            using var cts = new CancellationTokenSource();
            if (stopAfterMs > 0) cts.CancelAfter(stopAfterMs);
            return Task.Run(() => ProgramRemoval.RunAsync(p, cts.Token, _ => fails != null ? throw fails : new(() => looks++ < busy, () => looks > busy ? code : null, () => closed++),
                _ => goneAfter < 0 || asked++ < goneAfter, tick: stopAfterMs > 0 ? 20 : 200)).GetAwaiter().GetResult();
        }
        var app = P("App"); var msi = P("App", command: "msiexec.exe /x {1}", msi: true);
        check(Run(app, 5, 3) == End.Gone, "a program that is gone isn't seen");
        check(Run(app, 5, 15) == End.Gone, "an uninstaller that goes on in a copy of itself isn't waited for");
        check(Run(msi, 5, 3, 3010) == End.Restart && Run(app, 5, 3, 3010) == End.Gone, "Windows Installer's request for a restart");
        check(Run(msi, 2, -1, 1602) == End.Cancelled, "cancelling in Windows Installer");
        check(Run(app, int.MaxValue, -1, null, 120) == End.StoppedWaiting, "stopping the wait");
        var before = closed;
        check(Run(app, 0, -1, fails: new Win32Exception(1223)) == End.Cancelled && Run(app, 0, -1, fails: new Win32Exception(5)) == End.NotAllowed && Run(app, 0, -1, fails: new IOException("x")) == End.Failed && closed == before, "an uninstaller that can't start");
        check(before == 6, $"handles are let go {before} times instead of 6");
        check(Run(P("App", command: @"C:\nowhere\u.exe"), 0, -1) == End.NoUninstaller, "a missing uninstaller");
        check(ProgramRemoval.HandsOver("steam://uninstall/440") && !ProgramRemoval.HandsOver(@"/S C:\x"), "a launcher's own uninstall");
        foreach (var e in Enum.GetValues<End>()) check(ProgramRemoval.Say(e, "App").Contains("App"), $"no words for {e}");
        check(Run(app, 1, -1) == End.Cancelled, "a program that is still there counts as removed");
        check(Run(msi, 1, -1, 1603) == End.StillThere, "a failed Windows Installer run");

        // a real process that does nothing: its exit code, and the copy it leaves running
        var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var r = ProgramRemoval.Start(cmd, "/d /c exit 7", false);
        var clock = Stopwatch.StartNew();
        while (r.Busy() && clock.ElapsedMilliseconds < 10_000) Thread.Sleep(20);
        check(r.Code() == 7, "the exit code is lost"); r.Close();
        var folder = Folder();
        try
        {
            Directory.CreateDirectory(folder + @"\with space");
            var bat = folder + @"\with space\un & inst.bat";
            File.WriteAllText(bat, "@start \"\" /b ping -n 3 127.0.0.1 >nul\r\n@echo %~1>\"%~dp0ran.txt\"\r\n");
            r = ProgramRemoval.Start(bat, "\"hello there\"", false);
            clock.Restart();
            var parentEnded = -1L;
            while (r.Busy() && clock.ElapsedMilliseconds < 15_000) { if (parentEnded < 0 && r.Code() != null) parentEnded = clock.ElapsedMilliseconds; Thread.Sleep(20); }
            check(File.Exists(folder + @"\with space\ran.txt") && File.ReadAllText(folder + @"\with space\ran.txt").Trim() == "hello there", "a batch file with spaces and & in its path doesn't run");
            check(clock.ElapsedMilliseconds is > 1200 and < 14_000 && parentEnded < clock.ElapsedMilliseconds - 500, $"what an uninstaller started isn't waited for ({parentEnded} of {clock.ElapsedMilliseconds} ms)");
            r.Close();
            try { ProgramRemoval.Start(folder + @"\none.exe", "", false); check(false, "a missing file starts"); } catch (Win32Exception ex) { check(ex.NativeErrorCode == 2, "the reason it can't start: " + ex.NativeErrorCode); }
        }
        finally { Directory.Delete(folder, true); }
    }

    // ------------------------------------------------------------------ several at once
    // ------------------------------------------------------------------ ticked apps on Install apps
    public static void Ticked(Action<bool, string> check)
    {
        // an uninstaller that opens a window waits for a click: it is noticed, also when another program started it. Off the screen, and it closes itself
        var title = "TrapShackDryRun " + Guid.NewGuid().ToString("N");
        var script = $"Add-Type -AssemblyName System.Windows.Forms; $f = New-Object System.Windows.Forms.Form; $f.Text = '{title}'; $f.StartPosition = 'Manual'; $f.Location = '-6000,-6000'; $f.ShowInTaskbar = $false; "
            + "$t = New-Object System.Windows.Forms.Timer; $t.Interval = 3000; $t.Add_Tick({ $f.Close() }); $t.Start(); [void]$f.ShowDialog()";
        var coded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
        using (var parent = Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c ping -n 2 127.0.0.1 >nul & powershell.exe -NoProfile -EncodedCommand {coded}") { UseShellExecute = false, CreateNoWindow = true })!)
        {
            var family = new OwnWindow(parent.Id);
            check(family.Find() == IntPtr.Zero, "a window is noticed before there is one");
            var saw = IntPtr.Zero;
            for (var i = 0; i < 100 && saw == IntPtr.Zero && !parent.HasExited; i++) { Thread.Sleep(150); saw = family.Find(); }
            check(saw != IntPtr.Zero, "an uninstaller's own window isn't noticed");
            check(new OwnWindow(Environment.ProcessId).Find() == IntPtr.Zero, "a program that was already open counts as one this started");
            parent.WaitForExit(20_000);
            check(parent.HasExited && family.Find() == IntPtr.Zero, "a window that closed still counts as open");
        }

        static AppDef A(string name, bool runtime = false) => new(name, name, "", "Utilities", "Acme." + name, false, runtime, null, Array.Empty<string>());
        var all = new[] { A("One"), A("Two"), A("Three"), A("Four") };
        (List<WingetService.Removal> R, List<string> Seen, int Most) Go(Func<AppDef, InstallResult> how, string? stopAt = null, int busyLooks = 0)
        {
            using var cts = new CancellationTokenSource();
            var seen = new List<string>(); int now = 0, most = 0;
            var r = Task.Run(() => WingetService.UninstallAllAsync(all, cts.Token, i => { lock (seen) seen.Add("begin " + all[i].Name); }, (i, x) => { lock (seen) seen.Add($"end {all[i].Name} {x.Ok}"); }, async a =>
            {
                most = Math.Max(most, Interlocked.Increment(ref now));
                await Task.Delay(20);
                Interlocked.Decrement(ref now);
                if (a.Name == stopAt) cts.Cancel();
                return how(a);
            }, () => busyLooks-- > 0, 10)).GetAwaiter().GetResult();
            return (r, seen, most);
        }
        var (fine, order, most) = Go(_ => new(true, ""));
        check(fine.Count == 4 && fine.All(r => r.Gone) && most == 1 && order.SequenceEqual(all.SelectMany(a => new[] { "begin " + a.Name, $"end {a.Name} True" })), "ticked apps aren't uninstalled strictly one by one, in order");
        check(AppsPage.RemoveOutcome(fine) == ("Uninstalled", "4 of 4 apps uninstalled."), "all gone: " + AppsPage.RemoveOutcome(fine));
        var (mixed, _, _) = Go(a => a.Name == "Two" ? new(false, "In use") : a.Name == "Three" ? throw new IOException("broken") : new(true, ""));
        check(mixed.Select(r => r.Gone).SequenceEqual(new[] { true, false, false, true }), "one that fails or crashes stops the rest");
        var said = AppsPage.RemoveOutcome(mixed);
        check(said.Title == "2 of 4 apps uninstalled" && said.Note == "2 of 4 apps uninstalled. Still installed: Two, Three.", "failures: " + said);
        var (cut, ran, _) = Go(_ => new(true, ""), "Two");
        check(cut.Count(r => r.Gone) == 2 && cut.Skip(2).All(r => r.Result == null) && ran.Count == 4, "Stop starts more, or cuts off the one under way");
        check(AppsPage.RemoveOutcome(cut) == ("Stopped", "2 of 4 apps uninstalled. Not started, and still ticked: Three, Four."), "stopped: " + AppsPage.RemoveOutcome(cut));
        check(Go(_ => new(true, ""), busyLooks: 3).R.All(r => r.Gone), "waiting for Windows Installer ends the run");
        var no = AppsPage.RemoveOutcome(new[] { new WingetService.Removal(all[0], new(false, "In use")) });
        check(no.Title == "Couldn't uninstall it" && no.Note.Contains("still installed") && no.Note.Contains("In use"), "a single failure doesn't say so");
        check(AppsPage.RemoveQuestion("One").Contains("One will be uninstalled"), "the question doesn't name the app");

        // what a tick means: install when it isn't here, uninstall when it is, and never one after the other
        var vm = new AppCardVM(all[0]);
        vm.Selected = true; vm.Installed = true;
        check(!vm.Selected && vm.CanSelect && vm.CanUninstall, "an app that just got installed stays ticked, and would be uninstalled");
        vm.Selected = true;
        check(vm.Selected, "an installed app can't be ticked");
        vm.Installed = false;
        check(!vm.Selected, "an app that was just uninstalled stays ticked, and would be installed again");
        vm.Busy = true;
        check(!vm.CanSelect, "an app can be ticked while it is being worked on");
        var runtime = new AppCardVM(A("Runtime", true)) { Installed = true };
        runtime.Selected = true;
        check(!runtime.Selected && !runtime.CanSelect && !runtime.ShowTick && !runtime.CanUninstall, "a runtime games need can be uninstalled in bulk");
    }

    // ------------------------------------------------------------------ the same words everywhere
    public static void SameWords(Action<bool, string> check)
    {
        var turnsOff = new System.Text.RegularExpressions.Regex("^(Turn off|Stop|Block|Hide|Remove|Disable|Don't) ");
        var says = new System.Text.RegularExpressions.Regex("^(Allows?|Enables?|Shows?|Displays?|Turn on|Plays?|Controls|Choose|Use) ");
        foreach (var t in Catalog.Build())
        {
            check(!(turnsOff.IsMatch(t.Title) && says.IsMatch(t.Summary)), $"{t.Id}: \"{t.Title}\" is described as the opposite: {t.Summary}");
            check(!(turnsOff.IsMatch(t.Title) && t.Detail != null && says.IsMatch(t.Detail)), $"{t.Id}: its longer text says the opposite: {t.Detail}");
            check(t.Summary.EndsWith('.') || t.Summary.EndsWith('!') || t.Summary.EndsWith('?') || t.Summary.EndsWith(')'), $"{t.Id}: the description stops without a full stop: {t.Summary}");
        }
        // the longer text starts with what you notice: the raw values are listed under it, and searching for one finds the setting
        var raw = new System.Text.RegularExpressions.Regex(@"\b[A-Z][a-z]+[A-Z]\w*\b.*?(=| to )\s?\d|\b0x[0-9A-F]+\b");
        foreach (var t in Catalog.Build())
        {
            var names = t.Actions.OfType<RegistryAction>().Select(a => a.ValueName).Where(n => n.Length > 7 && n.Skip(1).Any(char.IsUpper)).ToList();
            check(t.Detail == null || !raw.IsMatch(t.Detail) && !names.Any(n => t.Detail.Contains(n)), $"{t.Id}: its longer text names a raw registry value: {t.Detail}");
            check(names.All(n => Ui.SettingSearch.Rank(new Ui.TweakVM(t, Verdict.Rec()), n) < 4), $"{t.Id}: searching for the value it sets doesn't find it");
        }
        // one way to name a setting that turns something off, and the names they used to have still find them
        var all = Catalog.Build();
        foreach (var t in all.Where(t => t.ChoiceGroup == null))
            check(!System.Text.RegularExpressions.Regex.IsMatch(t.Title, "^(Disable|No) | off$|^Set .+ to Disabled$"), $"{t.Id}: \"{t.Title}\" should start with \"Turn off\"");
        foreach (var twice in all.GroupBy(t => t.Title, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1)) check(false, $"two settings are called \"{twice.Key}\"");
        foreach (var (id, old) in new[]
        {
            ("debloat.no-suggestions", "Tips, tricks and suggestions off"),
            ("debloat.no-lock-screen-hints", "Lock screen tips off"),
            ("debloat.no-find-my-device", "Find My Device off"),
            ("ai.copilot", "Disable Windows Copilot"),
            ("ai.recall-feature", "Disable the Recall Windows feature"),
            ("debloat.no-click-to-do", "Click to Do off"),
            ("debloat.no-windows-ai-service", "Windows AI service off"),
            ("debloat.no-ai-features-google-chrome", "AI features in Google Chrome off"),
            ("debloat.no-bing-copilot-windows-search", "Bing and Copilot in Windows Search off"),
            ("debloat.no-resume-phone", "Resume from phone off"),
            ("debloat.no-network-asleep", "No network while asleep"),
            ("perf.search-indexing", "Disable Windows Search indexing"),
            ("advanced.notification-center", "Disable the notification centre and toasts"),
            ("debloat.no-game-bar-pop-ups", "Game Bar pop-ups off"),
            ("debloat.no-edge-ads-suggestions-news-feed", "Edge ads, suggestions and news feed off"),
            ("advanced.teredo", "Disable Teredo tunnelling"),
            ("advanced.disable-ipv6", "Disable IPv6"),
            ("updates.no-auto-restart", "No automatic restarts while you're signed in"),
            ("opt.no-suggested-apps-sharing", "No suggested apps when sharing"),
            ("privacy.telemetry-tasks", "Disable telemetry scheduled tasks"),
            ("updates.disable-all", "Disable Windows Update completely"),
            ("opt.no-retail-demo-service", "Set Retail Demo Service to Disabled"),
            ("opt.no-windows-insider-service", "Set Windows Insider Service to Disabled"),
            ("opt.no-phone-service", "Set Phone Service to Disabled"),
            ("opt.no-wallet-service", "Set Wallet Service to Disabled"),
            ("opt.no-windows-media-player-network-sharing", "Set Windows Media Player Network Sharing Service to Disabled"),
            ("opt.no-windows-mobile-hotspot-service", "Set Windows Mobile Hotspot Service to Disabled"),
            ("opt.no-microsoft-windows-sms-router-service", "Set Microsoft Windows SMS Router Service to Disabled"),
            ("opt.no-parental-controls-service", "Set Parental Controls Service to Disabled"),
            ("opt.no-payments-nfc-se-manager", "Set Payments and NFC/SE Manager to Disabled"),
            ("opt.no-spot-verifier-service", "Set Spot Verifier Service to Disabled"),
            ("opt.no-remote-access-connection-manager", "Set Remote Access Connection Manager to Disabled"),
            ("opt.no-remote-access-auto-connection-manager", "Set Remote Access Auto Connection Manager to Disabled"),
            ("opt.no-remote-desktop-services", "Set Remote Desktop Services to Disabled"),
            ("opt.no-remote-desktop-configuration", "Set Remote Desktop Configuration to Disabled"),
            ("opt.no-remote-desktop-services-usermode-port", "Set Remote Desktop Services UserMode Port Redirector to Disabled"),
            ("opt.no-xbox-live-auth-manager", "Set Xbox Live Auth Manager to Disabled"),
            ("opt.no-xbox-live-game-save", "Set Xbox Live Game Save to Disabled"),
            ("opt.no-xbox-live-networking-service", "Set Xbox Live Networking Service to Disabled"),
            ("opt.no-windows-biometric-service", "Set Windows Biometric Service to Disabled"),
            ("opt.no-touch-keyboard-handwriting-panel-service", "Set Touch Keyboard and Handwriting Panel Service to Disabled"),
            ("opt.no-telephony-service", "Set Telephony Service to Disabled"),
            ("opt.no-sensor-monitoring-service", "Set Sensor Monitoring Service to Disabled"),
            ("opt.no-sensor-data-service", "Set Sensor Data Service to Disabled"),
            ("debloat.no-phone-link-panel-start", "Phone Link panel in Start off"),
            ("debloat.no-app-suggestions-snapping", "No app suggestions when snapping"),
            ("debloat.no-snap-layout-pop-up", "Snap layout pop-up off"),
        })
        {
            var now = all.First(t => t.Id == id);
            check(now.Title.StartsWith("Turn off ") && SettingSearch.Rank(new TweakVM(now, Verdict.Rec()), old) <= 1, $"searching for \"{old}\" doesn't find \"{now.Title}\"");
        }
        check(HardwareInfo.SecureBoot("unknown") == "Couldn't check" && HardwareInfo.SecureBoot("unsupported") == "Not supported here" && HardwareInfo.SecureBoot("True") == "On" && HardwareInfo.SecureBoot("False") == "Off", "Secure Boot");
        check(HardwareInfo.NoTpm("none") == "Not found" && HardwareInfo.NoTpm("") == "Couldn't check", "a TPM that couldn't be read counts as missing");
        check(Words.Line("One sentence") == "One sentence." && Words.Line("Two. Sentences.") == "Two. Sentences." && Words.Line("Why (this)") == "Why (this)." && Words.Line("Reading…") == "Reading…" && Words.Line("") == "", "the line under a title");
        var at = new DateTime(2026, 1, 3, 14, 5, 0);
        // the app's dates and numbers on a PC in another language, with the clock that PC uses
        var before = System.Globalization.CultureInfo.CurrentCulture;
        var always = System.Globalization.CultureInfo.DefaultThreadCurrentCulture;
        try
        {
            foreach (var (language, clock) in new[] { ("de-DE", "14:05"), ("th-TH", "14:05"), ("ar-SA", "2:05 PM"), ("da-DK", "14:05"), ("tr-TR", "14:05"), ("en-US", "2:05 PM"), ("en-GB", "14:05") })
            {
                System.Globalization.CultureInfo.CurrentCulture = new(language, false);
                AppCulture.Use();
                var said = $"{Words.Moment(at)} {at:yyyy-MM-dd HH:mm:ss} {1.5:0.0} {-1}";
                check(said == $"3 Jan 2026, {clock} 2026-01-03 14:05:00 1.5 -1", $"dates and numbers on a PC in {language}: {said}");
            }
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; System.Globalization.CultureInfo.DefaultThreadCurrentCulture = always; }
        check(Words.Moment(at) == "3 " + at.ToString("MMM") + " 2026, " + at.ToString("t"), "a date with its time: " + Words.Moment(at));
        check(CleanScan.Format(17L << 30) == 17.0.ToString("0.0") + " GB" && CleanScan.Format(150L << 30) == "150 GB" && CleanScan.Format(5L << 20) == 5.0.ToString("0.0") + " MB", "sizes: " + CleanScan.Format(17L << 30));
    }

    public static void Several(Action<bool, string> check)
    {
        Entry[] all = { P("One"), P("Two"), P("Three"), P("Four") };
        // plays the uninstallers: what each one does, and what was seen on the way
        (List<ProgramRemoval.Result> Results, List<string> Seen) Run(Func<string, End> how, Entry[]? list = null, Func<string, bool>? there = null, string? stopAt = null, Func<bool>? busy = null, int stopAfterMs = 0)
        {
            var seen = new List<string>(); var open = 0;
            using var cts = new CancellationTokenSource();
            if (stopAfterMs > 0) cts.CancelAfter(stopAfterMs);
            var r = Task.Run(() => ProgramRemoval.RunAllAsync(list ?? all, cts.Token, i => seen.Add("begin " + (list ?? all)[i].Name), (i, e) => seen.Add($"end {(list ?? all)[i].Name} {e}"), async (p, t) =>
            {
                if (Interlocked.Increment(ref open) > 1) seen.Add("TWO AT ONCE");
                await Task.Delay(5, CancellationToken.None);
                Interlocked.Decrement(ref open);
                if (p.Name == stopAt) { cts.Cancel(); return End.StoppedWaiting; }
                return how(p.Name);
            }, p => there?.Invoke(p.Name) ?? true, busy ?? (() => false), 5)).GetAwaiter().GetResult();
            return (r, seen);
        }
        string Ends(List<ProgramRemoval.Result> r) => string.Join(",", r.Select(x => x.End?.ToString() ?? "-"));

        var ok = Run(_ => End.Gone);
        check(ok.Results.All(r => r.Gone) && ok.Seen.SequenceEqual(all.SelectMany(p => new[] { "begin " + p.Name, $"end {p.Name} Gone" })), "not one after another: " + string.Join(", ", ok.Seen));
        var mixed = Run(n => n switch { "One" => End.Cancelled, "Two" => throw new InvalidOperationException("x"), "Three" => End.Restart, _ => End.Gone });
        check(Ends(mixed.Results) == "Cancelled,Failed,Restart,Gone", "one that is cancelled or fails stops the rest: " + Ends(mixed.Results));
        var stopped = Run(_ => End.Gone, stopAt: "Two");
        check(Ends(stopped.Results) == "Gone,StoppedWaiting,-,-" && !stopped.Seen.Contains("begin Three"), "after Stop another one starts: " + Ends(stopped.Results));
        var along = Run(n => n == "Two" ? throw new InvalidOperationException("started") : End.Gone, there: n => n != "Two");
        check(Ends(along.Results) == "Gone,Gone,Gone,Gone", "a program another one took along is started anyway");
        var looks = 0;
        check(Ends(Run(_ => looks >= 3 ? End.Gone : End.Failed, new[] { all[0] }, busy: () => ++looks < 3).Results) == "Gone", "Windows Installer isn't waited for");
        check(Ends(Run(_ => End.Gone, busy: () => true, stopAfterMs: 60).Results) == "-,-,-,-", "Stop doesn't work while Windows Installer is busy");
        check(Run(_ => End.Gone, Array.Empty<Entry>()).Results.Count == 0, "nothing at all");

        // the order: what others need goes last
        var order = ProgramRemoval.InOrder(new[] { P("NVIDIA Graphics Driver 581.1"), P("Microsoft Visual C++ 2015-2022 Redistributable (x64)"), P("Steam"), P("Malwarebytes"), P("A Game", command: @"""C:\Steam\steam.exe"" steam://uninstall/1"), P("Steam") }).Select(p => p.Name).ToList();
        check(order.SequenceEqual(new[] { "A Game", "Steam", "Malwarebytes", "Microsoft Visual C++ 2015-2022 Redistributable (x64)", "NVIDIA Graphics Driver 581.1" }), "the order: " + string.Join(", ", order));

        // the words
        check(ProgramRemoval.Sum(ok.Results) == "4 of 4 programs uninstalled." && ProgramRemoval.Sum(mixed.Results) == "2 of 4 programs uninstalled. Restart the PC to finish Three. Still installed: One, Two.", ProgramRemoval.Sum(mixed.Results));
        check(ProgramRemoval.Sum(stopped.Results) == "1 of 4 programs uninstalled. May still be open: Two. Not started: Three, Four.", ProgramRemoval.Sum(stopped.Results));
        check(ProgramRemoval.Sum(new[] { new ProgramRemoval.Result(all[0], End.Gone) }) == ProgramRemoval.Say(End.Gone, "One"), "one program");
        var q = AppsPage.Question(P("NVIDIA Graphics Driver 581.1"), new[] { "Lost" });   // several are listed: LookChecks.Picks
        check(q.Contains(Programs.Caution(ProgramKind.Driver)) && q.Contains("missing: Lost."), "the question: " + q);
        check(!AppsPage.Question(P("Tool"), Array.Empty<string>()).Contains("one after another"), "the question for one program");

        // what they left, together: on this test's own folders, only looked at
        var root = Folder();
        try
        {
            string Pf = root + @"\PF", Data = root + @"\Data";
            void Make(string d) { Directory.CreateDirectory(d); File.WriteAllText(d + @"\x.txt", "x"); }
            Make(Pf + @"\Suite One"); Make(Pf + @"\Suite One\Part Two"); Make(Data + @"\Part Two"); Make(Pf + @"\Kept Tool");
            var places = new (string, bool)[] { (Pf, true), (Data, false) };
            Entry suite = P("Suite One", folder: Pf + @"\Suite One"), part = P("Part Two", folder: Pf + @"\Suite One\Part Two"), kept = P("Kept Tool", folder: Pf + @"\Kept Tool");
            foreach (var pair in new[] { new[] { suite, part }, new[] { part, suite } })
            {
                var left = Leftovers.FindAll(pair, new[] { kept }, places).Select(l => l.Of.Name + "=" + l.Left.Path[(root.Length + 1)..]).OrderBy(x => x).ToList();
                check(left.SequenceEqual(new[] { @"Part Two=Data\Part Two", @"Suite One=PF\Suite One" }), "a folder is listed twice, or inside another: " + string.Join(", ", left));
            }
            // one of them still needs a restart: nothing with it inside is offered
            check(!Leftovers.FindAll(new[] { suite }, new[] { part }, places).Any(), "a folder is offered while a program in it waits for a restart");
        }
        finally { Directory.Delete(root, true); }
    }

    // ------------------------------------------------------------------ what is left behind
    public static void LeftBehind(Action<bool, string> check)
    {
        foreach (var (name, plain) in new[] { ("Tool 1.2.3 (x64)", "Tool"), ("VLC media player", "VLC media player"), ("Photo Editor 2024", "Photo Editor 2024"), ("Git version 2.5.1", "Git"), ("App (64-bit)", "App"), ("1.2.3", "1.2.3") })
            check(Leftovers.PlainName(name) == plain, $"{name} becomes \"{Leftovers.PlainName(name)}\"");
        check(!Leftovers.NamesOf(P("Adobe")).Any() && !Leftovers.NamesOf(P("Temp 1.0")).Contains("Temp") && !Leftovers.NamesOf(P("Go")).Any() && !Leftovers.NamesOf(P("Acme", "Acme")).Any() && !Leftovers.NamesOf(P("a/b*c")).Any(), "a shared, short or impossible folder name is looked for");

        var root = Folder();
        try
        {
            string Pf = root + @"\PF", Data = root + @"\Data", Roam = root + @"\Roam";
            var places = new (string, bool)[] { (Pf, true), (Data, false), (Roam, false) };
            string Make(string path, string file = "x.txt", int size = 100) { Directory.CreateDirectory(path); File.WriteAllBytes(Path.Combine(path, file), new byte[size]); return path; }
            foreach (var d in new[] { Pf, Data, Roam }) Directory.CreateDirectory(d);
            Make(Pf + @"\Old Tool"); Make(Pf + @"\Old Tool\sub", size: 50); Make(Roam + @"\Old Tool", "save.dat"); Make(Data + @"\Acme Ltd\OldTool"); Make(Data + @"\Acme Ltd\Other"); Make(Pf + @"\Old Tool 2"); Make(Pf + @"\Common Files\Old Tool");
            var old = P("Old Tool 3.1 (x64)", folder: Pf + @"\Old Tool");
            List<string> Find(Entry p, params Entry[] others) => Leftovers.Find(p, others, places).Select(f => f.Path[(root.Length + 1)..]).OrderBy(x => x).ToList();
            var hits = Leftovers.Find(old, Array.Empty<Entry>(), places);
            check(Find(old).SequenceEqual(new[] { @"Data\Acme Ltd\OldTool", @"PF\Old Tool", @"Roam\Old Tool" }), "found: " + string.Join(", ", Find(old)));
            check(hits[0] is { OwnFolder: true, Files: 2, Bytes: 150 } && hits.Skip(1).All(h => !h.OwnFolder), "size, or which one is the program's own folder");
            check(new LeftoverVM(hits[0]).Picked && !new LeftoverVM(hits[1]).Picked, "folders with settings are ticked from the start");

            // somebody else still uses it
            check(!Find(old, P("New Tool", folder: Pf + @"\Old Tool\sub")).Contains(@"PF\Old Tool"), "a folder with another program in it is offered");
            check(!Find(old, P("New Tool", command: $"\"{Pf}\\Old Tool\\x.txt\" /u")).Contains(@"PF\Old Tool"), "a folder with another program's uninstaller is offered");
            check(!Find(old, P("New Tool", icon: Pf + @"\Old Tool\x.txt")).Contains(@"PF\Old Tool"), "a folder with another program's icon is offered");
            check(Find(old, P("Old Tool 4.0 (x64)")).SequenceEqual(new[] { @"PF\Old Tool" }), "settings are offered while another version is still installed");
            check(!Find(old, P("Suite", folder: Pf)).Any(f => f.StartsWith("PF")), "a part of another program is offered");

            // places that never go
            check(!Leftovers.MayGo(Pf + @"\Common Files\Old Tool", Array.Empty<Entry>(), places), "something inside Common Files may go");
            foreach (var never in new[] { Pf, Data, root, Path.GetPathRoot(root)!, Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.SystemDirectory, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                         Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                         Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games"), Log.Dir, AppContext.BaseDirectory.TrimEnd('\\'), @"\\server\share\x", @"relative\x", Pf + @"\..\PF\Old Tool", "" })
            {
                check(!Leftovers.MayGo(never, Array.Empty<Entry>(), places), never + " may go");
            }
            // the same with no places at all, and for somebody else's account: only asked, never moved
            foreach (var never in new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.UserProfile }
                         .Select(Environment.GetFolderPath).Concat(new[] { "", @"\AppData", @"\AppData\Local", @"\AppData\LocalLow", @"\AppData\Roaming", @"\AppData\Local\Programs" }.Select(x => @"C:\Users\Somebody" + x)).Append(@"C:\Users"))
                check(!Leftovers.MayGo(never, Array.Empty<Entry>(), Array.Empty<(string, bool)>()) && !Leftovers.MayGo(never + "\\", Array.Empty<Entry>(), places), never + " may go when it isn't among the places");
            // the move itself is only ever tried on this test's own made-up folders
            foreach (var never in new[] { Pf, Data, Roam, Pf + @"\Common Files\Old Tool" })
                check(never.StartsWith(root + "\\") && !Leftovers.Recycle(never, Array.Empty<Entry>(), IntPtr.Zero, places) && Directory.Exists(never), never + " is moved");
            check(Directory.Exists(Pf + @"\Old Tool") && Directory.Exists(Data), "a refused folder is gone");

            // through a link: the folder it points to belongs to somebody else
            Make(root + @"\Precious", "photo.jpg");
            Cmd($"mklink /J \"{Pf}\\Linked App\" \"{root}\\Precious\"");
            check(Directory.Exists(Pf + @"\Linked App"), "the test's link couldn't be made");
            check(!Find(P("Linked App", folder: Pf + @"\Linked App")).Any(), "a linked folder is offered");
            Directory.Delete(Pf + @"\Linked App");
            check(File.Exists(root + @"\Precious\photo.jpg"), "the linked folder's files are gone");

            // a folder people keep several games in
            Make(root + @"\Games"); Make(root + @"\Games\Racer");
            check(!Find(P("Racer", folder: root + @"\Games")).Contains("Games") && Find(P("Racer", folder: root + @"\Games\Racer")).Contains(@"Games\Racer"), "a folder with everybody's games is offered, or the game's own isn't");
            check(!Find(P("Racer", folder: root + @"\Precious")).Any(), "a folder with another name, outside the usual places, is offered");
        }
        finally { Directory.Delete(root, true); }
    }

    // ------------------------------------------------------------------ drive space
    public static void Drive(Action<bool, string> check)
    {
        var root = Folder();
        try
        {
            void Make(string path, int size) { Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllBytes(path, new byte[size]); }
            const int Mb = 1 << 20;
            Make(root + @"\A\big.bin", 5 * Mb); Make(root + @"\A\deep\er\two.bin", 3 * Mb); Make(root + @"\B\small.txt", 9000); Make(root + @"\right here.bin", 2 * Mb); Make(root + @"\ünï çode\文件.bin", 4 * Mb);
            Directory.CreateDirectory(root + @"\Empty");
            for (var i = 0; i < 900; i++) Make(root + $@"\Many\a file with quite a long name so that one read isn't enough {i:0000}.txt", 5000);
            Cmd($"mklink /J \"{root}\\Link\" \"{root}\\A\"");
            Cmd($"mklink /H \"{root}\\A\\again.bin\" \"{root}\\A\\big.bin\"");
            var meter = new DriveUse.Meter();
            var use = DriveUse.Look(root, meter, CancellationToken.None);
            check(File.Exists(root + @"\A\again.bin") && Directory.Exists(root + @"\Link"), "the test's links couldn't be made");
            var a = use.Top.Kids.FirstOrDefault(k => k.Name == "A");
            check(a != null && a.Bytes == 8 * Mb && a.Files == 2, $"A is {a?.Bytes} bytes in {a?.Files} files: a second name of a file counts twice, or a folder is missed");
            check(use.Top.Kids.All(k => k.Name != "Link"), "a link is followed");
            check(use.Top.Files == 905 && use.Top.Kids.First(k => k.Name == "Many").Files == 900, $"{use.Top.Files} files instead of 905");
            check(use.Top.Kids[0].Name == "A" && use.Top.Kids[1].Name == "Many" == use.Top.Kids[1].Bytes > 4 * Mb && use.Top.Kids.Any(k => k.Name == "ünï çode" && k.Bytes == 4 * Mb), "the order, or a name with other letters");
            check(use.Top.OwnFiles == 1 && use.Top.OwnBytes == 2 * Mb && use.Top.SmallCount == 2, $"files right in the folder, or small folders ({use.Top.SmallCount})");
            check(use.Top.Bytes == use.Top.OwnBytes + use.Top.SmallBytes + use.Top.Kids.Sum(k => k.Bytes) && meter.Bytes == use.Top.Bytes && meter.Files == use.Top.Files, "the parts don't add up");
            check(use.Biggest.Count == DriveUse.Most && use.Biggest[0].Bytes == 5 * Mb && Path.GetFileName(use.Biggest[1].Path) == "文件.bin" && use.Biggest.Zip(use.Biggest.Skip(1)).All(z => z.First.Bytes >= z.Second.Bytes), "the biggest files");
            check(a!.Kids[0].Path == root + @"\A\deep" && use.Closed == 0, "a folder's path");
            using var stop = new CancellationTokenSource(); stop.Cancel();
            try { DriveUse.Look(root, new(), stop.Token); check(false, "it can't be stopped"); } catch (OperationCanceledException) { check(true, ""); }
            check(DriveUse.Look(root + @"\Nothing", new(), CancellationToken.None) is { Closed: 1, Top.Files: 0 }, "a missing folder isn't counted as closed");
        }
        finally { if (Directory.Exists(root + @"\Link")) Directory.Delete(root + @"\Link"); Directory.Delete(root, true); }
        check(DriveUse.About(@"C:\Windows\WinSxS").Contains("Never delete") && DriveUse.About(@"D:\SteamLibrary\steamapps\common").Contains("Steam") && DriveUse.About(@"C:\Windows\WinSxS\x") == "" && DriveUse.About(@"C:\pagefile.sys") != "" && DriveUse.About(@"C:\Users\me\Downloads") != "", "what a place is");
    }

    public static void BootAndSystem(Action<bool, string> check)
    {
        var (was, said) = (Shell.DryRunner, "");
        Shell.DryRunner = (file, args) => { said = file + " " + args; return new(0, "", ""); };
        try { Restarting.Now("finishing your changes"); } finally { Shell.DryRunner = was; }
        check(said.Contains("shutdown") && said.Contains($"/r /t {Restarting.Seconds} ") && Restarting.SaveFirst.Contains($"{Restarting.Seconds} seconds") && Restarting.SaveFirst.Contains("unsaved is lost"), "restarting: what is said and what is done differ: " + said);
        if (RegUtil.DryRunRoot == null) { check(false, "the pretend registry is off, so this wasn't tried"); return; }
        const string id = "{36af37d2-ffde-11f1-8e8d-00155ded54ed}", at = @"BCD00000000\Objects\" + id + @"\Elements\";
        var shell = Shell.DryRunner;
        using var root = RegUtil.Base(RegistryHive.LocalMachine);
        try
        {
            // Windows in a language nobody thought of: its word for "no" isn't known, the 0 or 1 behind it is
            Shell.DryRunner = (_, _) => new(0, $"x\r\n---\r\nqwerty   {id}\r\ntestsigning   blah\r\nuseplatformclock   blub\r\nnx   OptIn\r\n", "");
            using (var k = root.CreateSubKey(at + "16000049")) k.SetValue("Element", new byte[] { 0 });
            using (var k = root.CreateSubKey(at + "260000a2")) k.SetValue("Element", new byte[] { 1 });
            check(TweakDoctor.ShippedMode("AppXSvc", "demand", 26200, 7462) == "auto" && TweakDoctor.ShippedMode("AppXSvc", "demand", 26300, 1) == "auto"
                  && TweakDoctor.ShippedMode("AppXSvc", "demand", 26100, 7019) == "demand" && TweakDoctor.ShippedMode("AppXSvc", "demand", 22631, 9999) == "demand"
                  && TweakDoctor.ShippedMode("BITS", "demand", 26200, 9000) == "demand", "Repair harmful tweaks puts the AppX service back to the wrong startup type for this Windows version");
            var b = TweakDoctor.ReadBoot();
            check(!TweakDoctor.BootOn(b, "testsigning"), "a boot setting that is off is reported as on in another language");
            check(TweakDoctor.BootOn(b, "useplatformclock") && b["nx"] == "OptIn" && !TweakDoctor.BootOn(b, "nointegritychecks"), "boot settings that are on, or not set");
            Shell.DryRunner = (_, _) => new(0, "identifier {current}\r\ntestsigning   Nein\r\nuseplatformclock   Yes\r\n", "");
            b = TweakDoctor.ReadBoot();
            check(!TweakDoctor.BootOn(b, "testsigning") && TweakDoctor.BootOn(b, "useplatformclock"), "without the number, the words decide");
        }
        finally { Shell.DryRunner = shell; root.DeleteSubKeyTree("BCD00000000", false); }

        check(HardwareInfo.Sticks(new[] { 16.0, 16 }) == "2 × 16 GB" && HardwareInfo.Sticks(new[] { 16.0 }) == "1 × 16 GB", "equal memory sticks: " + HardwareInfo.Sticks(new[] { 16.0, 16 }));
        check(HardwareInfo.Sticks(new[] { 8.0, 16 }) == "16 GB + 8 GB" && HardwareInfo.Sticks(new[] { 8.0, 16, 8, 16 }) == "2 × 16 GB + 2 × 8 GB", "different memory sticks: " + HardwareInfo.Sticks(new[] { 8.0, 16 }));
        var script = (string)typeof(HardwareInfo).GetField("Script", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        check(!System.Text.RegularExpressions.Regex.IsMatch(script, @"ToString\('yyyy[^)]*'\)") && script.Contains("$inv ="), "System info's dates follow the calendar of the PC's language");
        List<InfoSection> S(string v) => new() { new("Graphics", "gpu", new() { new("Driver", v) }) };
        check(HardwareInfo.Same(S("1"), S("1")) && !HardwareInfo.Same(S("1"), S("2")) && !HardwareInfo.Same(S("1"), new()), "a new reading of System info is compared wrongly");
    }

    // ------------------------------------------------------------------ Wi-Fi
    public static void Wifi(Action<bool, string> check)
    {
        check(WifiCheck.Decide(new() { ServiceOff = true }) is [{ Level: FoundLevel.Note } off] && !off.Title.Contains("no Wi-Fi") && off.Fix!.Contains("WLAN AutoConfig"), "a stopped Wi-Fi service reads as a PC without Wi-Fi");
        foreach (var (mhz, channel, band) in new[] { (2412, 1, "2.4"), (2437, 6, "2.4"), (2472, 13, "2.4"), (2484, 14, "2.4"), (5180, 36, "5"), (5825, 165, "5"), (5955, 1, "6"), (6115, 33, "6"), (7115, 233, "6"), (900, 0, "") })
            check(WifiCheck.ChannelOf(mhz) == (channel, band), $"{mhz} MHz is {WifiCheck.ChannelOf(mhz)}");
        NetDiagnosis.Pings Ping(int lost, params double[] ms) => new(ms.Length + lost, ms.ToList());
        var good = Ping(0, 3, 3, 4, 3, 4, 3, 4, 3, 3, 4); var far = Ping(0, 14, 15, 14, 15, 14, 15, 16, 14, 15, 14);
        WifiCheck.Facts F(int strength = -50, int mhz = 5180) => new() { HasWifi = true, Connected = true, Network = "Home", Station = "aa:bb:cc:dd:ee:01", Strength = strength, Mhz = mhz, Channel = WifiCheck.ChannelOf(mhz).Channel, Rate = 600, Router = good, Internet = far };
        WifiCheck.Seen Near(int mhz, int strength, int n) => new("Neighbour " + n, $"11:22:33:44:{n:x2}:01", strength, mhz);
        string All(WifiCheck.Facts f) => string.Join(" | ", WifiCheck.Decide(f).Select(x => $"{x.Level}: {x.Title}"));
        int Bad(WifiCheck.Facts f) => WifiCheck.Decide(f).Count(x => x.Level == FoundLevel.Problem);

        check(All(new()).Contains("no Wi-Fi") && All(new() { HasWifi = true, RadioOff = true }).Contains("switched off") && All(new() { HasWifi = true }).Contains("isn't connected"), "no, switched off or unused Wi-Fi");
        check(new[] { new WifiCheck.Facts(), new() { HasWifi = true }, F() }.All(f => Bad(f) == 0), "a healthy Wi-Fi has a problem: " + All(F()));
        check(All(F()).Contains("strong") && All(F()).Contains("both steady") && All(F(-65)).Contains("good enough") && All(F(-75)).Contains("is weak") && All(F(-85)).Contains("very weak"), "the signal");
        check(WifiCheck.Decide(F(0))[0].Level == FoundLevel.Unknown, "a missing signal reading counts as strong");
        // which side it is
        var slowWifi = F(-75); slowWifi.Router = Ping(0, 5, 90, 12, 150, 8, 60, 5, 120, 30, 70); slowWifi.Internet = Ping(0, 30, 120, 40, 180, 40, 90, 35, 150, 60, 100);
        check(All(slowWifi).Contains("problem is your Wi-Fi") && !All(slowWifi).Contains("behind your router"), "an uneven router isn't blamed on the Wi-Fi: " + All(slowWifi));
        var lossy = F(); lossy.Internet = Ping(6, 14, 15, 14, 15, 14, 15, 14); lossy.LossIsReal = true;
        check(All(lossy).Contains("behind your router"), "losses after the router are blamed on the Wi-Fi: " + All(lossy));
        lossy.LossIsReal = false;
        check(Bad(lossy) == 0, "answers that a server only leaves out count as losses: " + All(lossy));
        var dead = F(); dead.Internet = Ping(10); check(All(dead).Contains("internet doesn't answer"), "no internet");
        var none = F(); none.Internet = none.Router = Ping(10); check(All(none).Contains("Neither the router"), "nothing answers");
        var silent = F(); silent.Router = Ping(10); check(WifiCheck.Decide(silent).Last().Level == FoundLevel.Unknown && Bad(silent) == 0, "a router that never answers tests counts as a problem");
        var cable = F(); cable.OtherWay = "Ethernet"; check(All(cable).Contains("Ethernet") && !All(cable).Contains("steady"), "a cable is judged as Wi-Fi");
        var vpn = F(); vpn.Vpn = true; check(All(vpn).Contains("VPN"), "a VPN isn't mentioned");
        // crowding
        var full = F(-55, 2437);
        full.Nearby = new() { Near(2437, -50, 1), Near(2427, -60, 2), Near(2442, -62, 3), Near(2462, -90, 4), new("Home", "aa:bb:cc:dd:ee:09", -40, 2437), new("Home guest", "ab:bb:cc:dd:ee:02", -40, 2437) };
        check(WifiCheck.Sharing(full, 6).Count == 3, $"{WifiCheck.Sharing(full, 6).Count} networks share the channel instead of 3");
        check(WifiCheck.Decide(full).Any(x => x.Title.Contains("crowded: 3") && x.Fix!.Contains("channel to 11")), "the free channel isn't offered: " + string.Join(" | ", WifiCheck.Decide(full).Select(x => x.Fix)));
        var fast = F(-55, 5180); fast.Nearby = new() { Near(5180, -60, 1), Near(5200, -40, 2) };
        check(All(fast).Contains("Only 1 other network on your channel") && All(fast).Contains("fast 5 GHz"), "5 GHz: " + All(fast));
        var closed = F(); closed.Denied = true; closed.Mhz = 0; check(WifiCheck.Decide(closed).Any(x => x.Level == FoundLevel.Unknown && x.Detail!.Contains("Location")) && Bad(closed) == 0, "Windows' location question");
    }

    // ------------------------------------------------------------------ heat
    public static void Heat(Action<bool, string> check)
    {
        check(HeatWatch.CpuLimit("AMD Ryzen 7 5800X3D 8-Core Processor") == 88 && HeatWatch.CpuLimit("AMD Ryzen 7 7800X3D") == 88 && HeatWatch.CpuLimit("AMD Ryzen 7 9800X3D 8-Core Processor") == 95 && HeatWatch.CpuLimit("Intel(R) Core(TM) i9-14900K") == 95, "a processor's limit");
        check(HeatWatch.CpuLimit("AMD Ryzen 9 7950X3D 16-Core Processor") == 88 && HeatWatch.CpuLimit("AMD Ryzen 9 7945HX3D") == 88 && HeatWatch.CpuLimit("AMD Ryzen 9 9950X3D 16-Core Processor") == 95 && HeatWatch.CpuLimit("AMD Ryzen 9 7950X 16-Core Processor") == 95, "where the big X3D processors count as too hot");
        int Busy(string cpu, double at, double load)
        {
            var w = new HeatWatch(cpu); var n = 0;
            for (var s = 0; s <= 600; s += 2)
                if (w.Feed(new DateTime(2026, 1, 1).AddSeconds(s), new[] { new SensorReading("CPU temperature", "", false, Exact: at), new SensorReading("CPU load", "", false, load) }) != null) n++;
            return n;
        }
        const string Big = "AMD Ryzen 9 7950X 16-Core Processor";
        check(Busy(Big, 95.3, 100) == 0 && Busy(Big, 95.3, 20) == 1 && Busy(Big, 98, 100) == 1, "a Ryzen 7000 at its target warns, or one that is really too hot doesn't");
        check(Busy("AMD Ryzen 9 7950X3D 16-Core Processor", 89, 100) == 1 && Busy("Intel(R) Core(TM) i9-14900K", 96, 100) == 1 && Busy("AMD Ryzen 7 5800X 8-Core Processor", 96, 100) == 1, "other processors under load");
        // temperature by second, read every so many seconds; returns when it warned
        List<int> Warns(Func<int, double?> cpu, int seconds, int every = 2, string label = "CPU temperature")
        {
            var w = new HeatWatch("x"); var at = new List<int>(); var t0 = new DateTime(2026, 1, 1);
            for (var s = 0; s <= seconds; s += every)
                if (w.Feed(t0.AddSeconds(s), cpu(s) is { } t ? new[] { new SensorReading(label, "", false, Exact: t) } : Array.Empty<SensorReading>()) != null) at.Add(s);
            return at;
        }
        check(Warns(_ => 97, 600).SequenceEqual(new[] { 180 }), "three hot minutes: " + string.Join(",", Warns(_ => 97, 600)));
        check(Warns(_ => 94, 7200).Count == 0 && Warns(s => s % 120 < 100 ? 99 : 80, 7200).Count == 0, "short peaks or 94 °C count");
        check(Warns(s => s % 10 == 0 ? 93.5 : 96, 600).Count == 1, "a dip of a degree starts it over");
        check(Warns(_ => 97, 4 * 3600).Count == 1, "it warns again while it never cooled down");
        check(Warns(s => s % 3600 < 600 ? 97 : 60, 3 * 3600 - 1) is { Count: 3 } h && h[1] - h[0] >= 3600, "after cooling down it stays quiet for good, or not for an hour");
        check(Warns(s => s % 1200 < 600 ? 97 : 60, 3600 - 1).Count == 1, "twice within an hour");
        check(Warns(_ => 97, 600, 60).Count == 0, "a PC that slept counts as hot all the time");
        check(Warns(_ => 97, 600, 10).Count == 1, "reading every ten seconds isn't enough");
        check(Warns(_ => 90, 600, label: "GPU temperature").Count == 1 && Warns(_ => 90, 600, label: "GPU 2 temperature").Count == 1 && Warns(_ => 87, 600, label: "GPU temperature").Count == 0, "graphics cards");
        check(Warns(_ => 99, 600, label: "GPU load").Count == 0 && Warns(_ => 255, 600).Count == 0 && Warns(_ => null, 600).Count == 0 && Warns(_ => 99, 600, label: "Drive temperature").Count == 0, "a load, a broken sensor or a drive warns");
        var text = new HeatWatch("x"); (string Title, string Text)? said = null;
        for (var s = 0; s < 400; s += 2) said ??= text.Feed(new DateTime(2026, 1, 1).AddSeconds(s), new[] { new SensorReading("CPU temperature", "", false, Exact: 98) });
        check(said is { } x && x.Title.Length < 64 && x.Text.Length < 256 && x.Text.Contains("98"), "the notification's words don't fit");
    }

    // ------------------------------------------------------------------ app lists
    public static void Apps(Action<bool, string> check)
    {
        var made = AppList.Create(new[] { "Valve.Steam", "valve.steam", "Microsoft.VCRedist.2015+.x64", "9NBLGGH4NNS1", "bad id", "-e", "A.B & calc", "x", "Notepad++.Notepad++", "" });
        check(made.Apps.SequenceEqual(new[] { "9NBLGGH4NNS1", "Microsoft.VCRedist.2015+.x64", "Notepad++.Notepad++", "Valve.Steam" }), "saved: " + string.Join(", ", made.Apps));
        check(AppList.Parse(made.ToJson()).Apps.SequenceEqual(made.Apps) && !made.ToJson().Contains(Environment.MachineName, StringComparison.OrdinalIgnoreCase) && !made.ToJson().Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase), "it doesn't come back the same, or says whose PC it was");
        foreach (var bad in new[] { "", "{", "[]", "null", "{}", "{\"Apps\":null}", "{\"Apps\":[\"--override x\",\"a b\",\"..\\\\x\",\"A.B;C\",\"A.B\\nC.D\"]}", "{\"Apps\":[null]}", "{\"Apps\":5}" })
            try { AppList.Parse(bad); check(false, "accepted: " + bad); } catch (FormatException ex) { check(ex.Message.EndsWith('.') && !ex.Message.Contains("Exception"), "the message for " + bad); }
        check(AppList.Parse("{\"Apps\":[" + string.Join(",", Enumerable.Range(0, 900).Select(i => $"\"A.B{i}\"")) + "]}").Apps.Count == 500, "an endless list");
        check(AppList.ParseExport("{\"Sources\":[{\"Packages\":[{\"PackageIdentifier\":\"A.B\"},{}]},{}]}").SequenceEqual(new[] { "A.B" }) && AppList.ParseExport("{}").Count == 0, "winget's export");
        check(AppList.IsPart("Microsoft.UI.Xaml.2.8") && AppList.IsPart("microsoft.edge") && !AppList.IsPart("Microsoft.EdgeDriverX") && !AppList.IsPart("Microsoft.VisualStudioCode"), "what belongs to Windows");
        check(AppCatalog.All.All(a => AppList.Create(new[] { a.Winget }).Apps.Count == 1), "can't be saved: " + string.Join(", ", AppCatalog.All.Where(a => AppList.Create(new[] { a.Winget }).Apps.Count == 0).Select(a => a.Winget)));
    }

    // ------------------------------------------------------------------ battery
    /// <summary>The labels on the repair tools, the figures on the title cards, and the bars in the lists.</summary>
    public static void Details(Action<bool, string> check)
    {
        foreach (var t in UtilityCatalog.Tools)
        {
            var vm = new UtilVM(t);
            check(vm.Desc.Length > 15 && vm.Desc.EndsWith('.') && !vm.Desc.EndsWith("About."), $"{t.Title}: its description is cut wrongly: {vm.Desc}");
            if (vm.Fact == "Changes nothing") check(!t.Restart && t.Desc.Contains("hanges nothing"), $"{t.Title} is said to change nothing");
            if (vm.Fact.EndsWith("min")) check(t.Desc.Contains(vm.Fact.Replace(" min", " minutes")), $"{t.Title} shows another time than it has");
        }
        check(UtilityCatalog.Tools.Count(t => new UtilVM(t).HasFact) >= 4, "the repair tools lost their labels");
        var pill = new System.Windows.Controls.StackPanel(); var text = new System.Windows.Controls.TextBlock(); pill.Children.Add(text);
        Chapter.Count(text, 45, 77, "on");
        string Reads() => System.Windows.Automation.AutomationProperties.GetName(text);
        check(Reads() == "45 of 77 on" && text.Inlines.Count == 2 && Math.Abs(Chapter.GetLevel(pill) - 45 / 77.0) < 0.001, $"the count and its meter don't match: '{Reads()}' {Chapter.GetLevel(pill)}");
        Chapter.Total(text, 1, "tool", "tools");
        check(Reads() == "1 tool" && Chapter.GetLevel(pill) < 0, "a plain total still has a meter");
        Chapter.Count(text, 0, 0, "on"); check(Chapter.GetLevel(pill) < 0, "nothing of nothing has a meter");
        Chapter.Hide(text); check(pill.Visibility == System.Windows.Visibility.Collapsed, "an empty count still shows");
    }

    public static void Battery(Action<bool, string> check)
    {
        string Xml(params (int Design, int Full, int Cycles)[] b) => "<?xml version=\"1.0\"?><BatteryReport xmlns=\"http://schemas.microsoft.com/battery/2012\"><Batteries>" +
            string.Concat(b.Select(x => $"<Battery><Id>DELL</Id><DesignCapacity>{x.Design}</DesignCapacity><FullChargeCapacity>{x.Full}</FullChargeCapacity><CycleCount>{x.Cycles}</CycleCount></Battery>")) +
            "</Batteries><History><Battery><DesignCapacity>1</DesignCapacity><FullChargeCapacity>1</FullChargeCapacity></Battery></History></BatteryReport>";
        Found One(int design, int full, int cycles) => BatteryHealth.Judge(BatteryHealth.Parse(Xml((design, full, cycles)))).Single();
        check(One(50000, 45000, 120) is { Level: FoundLevel.Good } g && g.Title.Contains("90%") && g.Title.Contains("120 full charges"), "a good battery: " + One(50000, 45000, 120).Title);
        check(One(50000, 52000, 0) is { Level: FoundLevel.Good } n && n.Title.Contains("100%") && !n.Title.Contains("charges"), "a new battery holds more than all, or no count is called 0 charges");
        check(One(50000, 40000, 1).Level == FoundLevel.Good && One(50000, 39000, 1) is { Level: FoundLevel.Note, Key: "battery:0" } && One(50000, 25000, 9).Level == FoundLevel.Note && One(50000, 24000, 900) is { Level: FoundLevel.Problem, Serious: false }, "where worn begins");
        check(BatteryHealth.Judge(BatteryHealth.Parse(Xml((50000, 45000, 1), (30000, 9000, 1)))) is { Count: 2 } two && two[1].Title.StartsWith("Battery 2"), "two batteries");
        check(BatteryHealth.Parse(Xml((0, 45000, 1), (50000, 0, 1), (100, 90000, 1))).Count == 0 && BatteryHealth.Judge(new()).Single().Level == FoundLevel.Good, "figures that make no sense");
    }

    // ------------------------------------------------------------------ the graphics card each game uses
    public static void Games(Action<bool, string> check)
    {
        check(GameGpu.WithStronger("AppStatus=0;GpuPreference=1;") == "AppStatus=0;GpuPreference=2;" && GameGpu.WithStronger("") == "GpuPreference=2;" && GameGpu.WithStronger("GpuPreference=1; ") == "GpuPreference=2;", "the other choices for a game are lost");
        check(GameGpu.UsesWeaker("AppStatus=0;GpuPreference=1;") && !new[] { "", "GpuPreference=2;", "GpuPreference=0;", "GpuPreference=1073741824;", "SwapEffectUpgradeEnable=1;" }.Any(GameGpu.UsesWeaker), "which games use the weaker one");
        GameGpu.Chip rtx = new(1, "RTX", true), igpu = new(2, "Built-in", false);
        var slow = new GameGpu.Game("a", "Racer", "GpuPreference=1;"); var fine = new GameGpu.Game("b", "Shooter", "GpuPreference=2;");
        check(GameGpu.Judge(rtx, rtx, new() { slow }, false) == null && GameGpu.Judge(null, null, new() { slow }, false) == null, "a PC with one chip is judged");
        check(GameGpu.Judge(rtx, igpu, new() { fine }, false)!.Count == 0, "a PC that is fine");
        check(GameGpu.Judge(rtx, igpu, new() { slow, fine }, false) is [{ Key: "speed:games", Do.Kind: FixKind.Games } one] && one.Title.Contains("Racer"), "a game on the weaker chip");
        var wrong = (rtx with { MainScreen = false }, igpu with { MainScreen = true });
        check(GameGpu.Judge(wrong.Item1, wrong.Item2, new(), false) is [{ Key: "speed:screenchip", Do: null }] && GameGpu.Judge(wrong.Item1, wrong.Item2, new(), true)!.Count == 0, "the screen on the wrong chip, or a laptop is told so");

        // the fix, on the pretend registry only
        if (RegUtil.DryRunRoot == null) { check(false, "the pretend registry is off, so this wasn't tried"); return; }
        const string prefs = @"Software\Microsoft\DirectX\UserGpuPreferences", store = @"System\GameConfigStore\Children\";
        string game = Path.Combine(Environment.SystemDirectory, "cmd.exe"), other = Path.Combine(Environment.SystemDirectory, "ping.exe");
        using var b = RegUtil.Base(RegistryHive.CurrentUser);
        using (var k = b.CreateSubKey(store + "one")) k.SetValue("MatchedExeFullPath", game);
        using (var k = b.CreateSubKey(store + "two")) k.SetValue("MatchedExeFullPath", @"C:\gone\game.exe");
        b.CreateSubKey(store + "three").Dispose();
        using var p = b.CreateSubKey(prefs, true);
        p.SetValue(game, "AppStatus=0;GpuPreference=1;"); p.SetValue(other, "GpuPreference=1;"); p.SetValue(@"C:\gone\game.exe", "GpuPreference=1;"); p.SetValue("DirectXUserGlobalSettings", "X=1;");
        try
        {
            check(GameGpu.Games().Select(g => g.Exe).SequenceEqual(new[] { game }), "programs that aren't games, or games that are gone, are listed");
            check(GameGpu.Fix() == 1 && p.GetValue(game) as string == "AppStatus=0;GpuPreference=2;" && p.GetValue(other) as string == "GpuPreference=1;" && p.GetValue("DirectXUserGlobalSettings") as string == "X=1;", "the fix changes too much or too little");
            var backup = RegBackup.List().First();
            check(File.ReadAllText(backup.Path).Contains("AppStatus=0;GpuPreference=1;") && RegBackup.Title(backup.Name) == "Before games got the stronger graphics card" && RegBackup.Count(backup.Path) == 1, "the backup made before: " + backup.Name);
            check(GameGpu.Fix() == 0, "a second fix finds something");
        }
        finally { b.DeleteSubKeyTree(@"System\GameConfigStore", false); foreach (var n in new[] { game, other, @"C:\gone\game.exe", "DirectXUserGlobalSettings" }) p.DeleteValue(n, false); }
    }

    // ------------------------------------------------------------------ this PC, only read
    public static int Real(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Log.Dir = Directory.CreateTempSubdirectory("ts-tools-").FullName;
        SystemInfo.Current = new();
        var clock = Stopwatch.StartNew();
        var list = Programs.List();
        Console.WriteLine($"programs: {list.Count} in {clock.ElapsedMilliseconds} ms, {list.Count(p => p.Bytes > 0)} with a size, {list.Count(p => p.Installed != null)} with a date, {list.Count(p => p.Folder != null)} with a folder, {list.Count(p => p.Msi)} by Windows Installer, {list.Count(p => p.Personal)} for this person, {list.Count(p => Programs.Split(p.Command) == null)} without a working uninstaller");
        foreach (var g in list.GroupBy(p => p.Kind)) Console.WriteLine($"   {g.Key}: {g.Count()}");
        Console.WriteLine($"   all of them still there: {list.All(Programs.StillThere)}");
        clock.Restart();
        // as if each one had just gone: what would be offered. Nothing is touched
        var own = 0; var rest = 0;
        foreach (var p in list) foreach (var l in Leftovers.Find(p, list.Where(o => o != p).ToList())) { if (l.OwnFolder) own++; else rest++; if (args.Contains("--names")) Console.WriteLine($"   {p.Name} -> {l.Path}"); }
        Console.WriteLine($"   if they went without cleaning up: {own} own folders and {rest} others would be offered ({clock.ElapsedMilliseconds} ms)");
        var (strong, weak) = GameGpu.Chips();
        Console.WriteLine($"chips: strong {strong}, weak {weak}; games with a choice: {GameGpu.Games().Count}; {(GameGpu.Judge(strong, weak, GameGpu.Games(), false) is { } j ? j.Count + " findings" : "nothing to choose")}");
        Console.WriteLine("battery: " + string.Join(" / ", BatteryHealth.Judge(BatteryHealth.Read()).Select(f => f.Title)) + $"; report removed: {!File.Exists(Path.Combine(Log.Dir, "battery.xml"))}");
        clock.Restart();
        var f = WifiCheck.MeasureAsync(s => { }, CancellationToken.None).GetAwaiter().GetResult();
        Console.WriteLine($"wifi ({clock.ElapsedMilliseconds} ms): " + string.Join(" / ", WifiCheck.Decide(f).Select(x => x.Title)));
        var near = WifiCheck.Around();
        Console.WriteLine(near == null ? "   networks nearby: Windows doesn't allow it" : $"   networks nearby: {near.Count}; bands {string.Join(", ", near.GroupBy(n => WifiCheck.ChannelOf(n.Mhz).Band).Select(g => $"{g.Key}: {g.Count()}"))}; strengths {(near.Count > 0 ? $"{near.Min(n => n.Strength)} to {near.Max(n => n.Strength)}" : "-")}; names readable: {near.All(n => !n.Name.Contains('\uFFFD'))}");
        clock.Restart();
        var installed = AppList.Installed();
        Console.WriteLine($"app list ({clock.ElapsedMilliseconds} ms): {installed?.Count} apps, {installed?.Count(i => !AppList.IsPart(i))} worth saving, {AppList.Create(installed ?? new()).Apps.Count} valid");
        foreach (var d in DriveUse.Drives())
        {
            clock.Restart();
            var u = DriveUse.Look(d.Name, new(), CancellationToken.None);
            Console.WriteLine($"{u.Drive} {CleanScan.Format(u.Top.Bytes)} found of {CleanScan.Format(u.Used)} used, {u.Top.Files:N0} files, {u.Closed} closed, not visible {CleanScan.Format(u.Hidden)}, in {clock.Elapsed.TotalSeconds:0.0} s, memory {GC.GetTotalMemory(true) >> 20} MB");
        }
        try { Directory.Delete(Log.Dir, true); } catch (IOException) { }
        return 0;
    }
}
