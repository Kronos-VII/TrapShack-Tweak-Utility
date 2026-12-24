using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using TrapShack.Core;
using TrapShack.Tweaks;
using Row = TrapShack.Ui.FullTest.Row;

namespace TrapShack.Ui;

/// <summary>
/// The parts of the Sandbox test that install and remove programs for real, and that put the app in a tight spot on purpose:
/// PowerShell blocked, the hosts file held open by something else. Only inside Windows Sandbox; every way in checks it again.
/// </summary>
static class SandboxApps
{
    const string P = "Uninstalling programs, for real", W = "Installing and removing apps with winget, for real", G = "When things go wrong";

    static void OnlyInSandbox() { if (!SelfTest.Allowed) throw new InvalidOperationException("Only inside Windows Sandbox."); }

    public static void Winget(Action<string, Action> step, Action<Row> add)
    {
        OnlyInSandbox();
        step("Getting winget from Microsoft", () => GetWinget(add));
    }

    public static void Steps(Action<string, Action> step, Action<Row> add, Func<string, Tweak?> setting)
    {
        OnlyInSandbox();
        step("Uninstall: one program and what it left", () => OneProgram(add));
        step("Uninstall: several programs", () => SeveralPrograms(add));
        step("Uninstall: Stop", () => StopUninstalling(add));
        step("Install apps with winget", () => WithWinget(add));
        step("PowerShell blocked", () => Blocked(add));
        step("Letters outside English", () => Letters(add));
        if (setting("clean.adobe-block") is { } hosts) step("Notes in the hosts file", () => HostsNotes(add, hosts));
    }

    // ------------------------------------------------------------------ stand-in programs
    static readonly string Order = @"C:\Users\Public\TrapShack test order.txt";
    static string Folder(Environment.SpecialFolder f) => Environment.GetFolderPath(f);

    /// <summary>How a stand-in program's own uninstaller behaves.</summary>
    enum Kind { Ordinary, HandsToHelper, GivesUp }

    /// <summary>Puts a small program on this throwaway Windows, listed like any other, with a real uninstaller.</summary>
    static Core.Program Put(string name, Kind kind = Kind.Ordinary, bool personal = false, string? into = null, int seconds = 2)
    {
        OnlyInSandbox();
        var folder = into ?? Path.Combine(personal ? Path.Combine(Folder(Environment.SpecialFolder.LocalApplicationData), "Programs") : Folder(Environment.SpecialFolder.ProgramFiles), name);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "program.txt"), new string('x', 5000));
        var hive = personal ? RegistryHive.CurrentUser : RegistryHive.LocalMachine;
        var key = $@"{(personal ? "HKCU" : "HKLM")}\{Programs.Root}\{name}";
        var remove = $"@echo off\r\nset __COMPAT_LAYER=\r\n>>\"{Order}\" echo begin {name}\r\nping -n {seconds + 1} 127.0.0.1 >nul\r\nreg delete \"{key}\" /f /reg:64 >nul\r\n>>\"{Order}\" echo end {name}\r\n";
        var file = Path.Combine(folder, "uninstall.cmd");
        switch (kind)
        {
            case Kind.Ordinary: File.WriteAllText(file, remove); break;
            // many real ones start a copy of themselves and end at once
            case Kind.HandsToHelper:
                File.WriteAllText(Path.Combine(folder, "helper.cmd"), remove);
                File.WriteAllText(file, "@echo off\r\nstart \"\" /b cmd.exe /d /c \"\"%~dp0helper.cmd\"\"\r\nexit /b 0\r\n");
                break;
            case Kind.GivesUp: File.WriteAllText(file, $"@echo off\r\n>>\"{Order}\" echo begin {name}\r\n>>\"{Order}\" echo end {name}\r\nexit /b 1\r\n"); break;
        }
        using (var b = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
        using (var k = b.CreateSubKey(Programs.Root + "\\" + name))
        {
            k.SetValue("DisplayName", name); k.SetValue("Publisher", "TrapShack test"); k.SetValue("DisplayVersion", "1.0");
            k.SetValue("InstallLocation", folder); k.SetValue("UninstallString", $"\"{file}\"");
        }
        return Programs.List().FirstOrDefault(p => p.Name == name) ?? throw new InvalidOperationException($"{name} was put on this Windows, but the app's own list doesn't show it");
    }

    static List<string> Lines() { try { return File.ReadAllLines(Order).Select(l => l.Trim()).ToList(); } catch (FileNotFoundException) { return new(); } }
    /// <summary>True when no uninstaller began before the one before it had ended.</summary>
    static bool OneAtATime(List<string> lines) =>
        lines.Count % 2 == 0 && Enumerable.Range(0, lines.Count / 2).All(i => lines[2 * i].StartsWith("begin ") && lines[2 * i + 1] == "end " + lines[2 * i][6..]);

    static T OnOwnThread<T>(Func<T> work)
    {
        T? r = default; Exception? bad = null;
        var t = new Thread(() => { try { r = work(); } catch (Exception ex) { bad = ex; } });
        t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
        return bad == null ? r! : throw bad;
    }

    /// <summary>True when the Recycle Bin holds what was at this path, so it can be put back.</summary>
    static bool InRecycleBin(string path)
    {
        var sid = System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
        var bin = Path.Combine(Path.GetPathRoot(path)!, "$Recycle.Bin", sid);
        return Directory.Exists(bin) && Directory.GetFiles(bin, "$I*").Any(f => Encoding.Unicode.GetString(File.ReadAllBytes(f)).Contains(path, StringComparison.OrdinalIgnoreCase)
            && Path.Combine(bin, "$R" + Path.GetFileName(f)[2..]) is var kept && (Directory.Exists(kept) || File.Exists(kept)));
    }

    static void OneProgram(Action<Row> add)
    {
        File.Delete(Order);
        var one = Put("TrapShack Dummy Solo");
        var settings = Path.Combine(Folder(Environment.SpecialFolder.ApplicationData), one.Name);
        Directory.CreateDirectory(settings); File.WriteAllText(Path.Combine(settings, "settings.txt"), "x");
        // a program that lives in the other one's folder: then that folder must stay
        var host = Put("TrapShack Dummy Host");
        var guest = Put("TrapShack Dummy Guest", into: Path.Combine(host.Folder!, "Guest"));

        var end = ProgramRemoval.RunAllAsync(new[] { one }, CancellationToken.None).GetAwaiter().GetResult();
        add(new(P, "One program: its own uninstaller runs and it is gone", end[0].End == ProgramRemoval.End.Gone && !Programs.StillThere(one) && Lines().Count == 2 ? "PASS" : "FAIL", ProgramRemoval.Sum(end)));

        var others = Programs.List();
        var left = Leftovers.FindAll(new[] { one }, others).Select(f => f.Left.Path).ToList();
        var both = left.Count == 2 && left.Contains(one.Folder!, StringComparer.OrdinalIgnoreCase) && left.Contains(settings, StringComparer.OrdinalIgnoreCase);
        add(new(P, "One program: the folders it left are found", both ? "PASS" : "FAIL", left.Count == 0 ? "none found" : string.Join("\n", left)));
        var moved = left.Where(l => OnOwnThread(() => Leftovers.Recycle(l, others, IntPtr.Zero))).ToList();
        var lost = left.Where(l => !InRecycleBin(l)).ToList();
        add(new(P, "One program: its folders go to the Recycle Bin", both && moved.Count == 2 && lost.Count == 0 && !left.Any(Directory.Exists) ? "PASS" : "FAIL",
            $"{moved.Count} of {left.Count} moved" + (lost.Count > 0 ? "; not in the Recycle Bin: " + string.Join(", ", lost) : ", and both can be put back from there")));

        end = ProgramRemoval.RunAllAsync(new[] { host }, CancellationToken.None).GetAwaiter().GetResult();
        others = Programs.List();
        var offered = Leftovers.FindAll(new[] { host }, others).Any(f => f.Left.Path.Equals(host.Folder, StringComparison.OrdinalIgnoreCase));
        var forced = OnOwnThread(() => Leftovers.Recycle(host.Folder!, others, IntPtr.Zero));
        add(new(P, "A folder another program lives in stays", end[0].Gone && !offered && !forced && Directory.Exists(guest.Folder) ? "PASS" : "FAIL", offered ? "it was offered" : forced ? "it was moved" : "not offered, and refused when asked for anyway"));
        ProgramRemoval.RunAllAsync(new[] { guest }, CancellationToken.None).GetAwaiter().GetResult();
    }

    static void SeveralPrograms(Action<Row> add)
    {
        File.Delete(Order);
        var gone = new[] { Put("TrapShack Dummy First"), Put("TrapShack Dummy Helper", Kind.HandsToHelper), Put("TrapShack Dummy Personal", personal: true) };
        var stays = Put("TrapShack Dummy Stubborn", Kind.GivesUp);
        // the one that gives up is in the middle: the ones after it must still go
        var results = ProgramRemoval.RunAllAsync(ProgramRemoval.InOrder(new[] { gone[0], stays, gone[1], gone[2] }), CancellationToken.None).GetAwaiter().GetResult();
        var still = gone.Where(Programs.StillThere).Select(p => p.Name).ToList();
        add(new(P, "Several programs: every one that can go is gone, one that gives up doesn't stop the rest",
            still.Count == 0 && results.Count(r => r.Gone) == 3 && Programs.StillThere(stays) && results.First(r => r.Program == stays).End == ProgramRemoval.End.Cancelled ? "PASS" : "FAIL",
            ProgramRemoval.Sum(results) + "\n" + string.Join("\n", results.Select(r => $"{r.Program.Name}: {r.End}"))));
        var lines = Lines();
        add(new(P, "Several programs: strictly one at a time", lines.Count == 8 && OneAtATime(lines) ? "PASS" : "FAIL", string.Join(", ", lines)));
        var left = Leftovers.FindAll(gone, Programs.List()).Select(f => f.Left.Path).ToList();
        add(new(P, "Several programs: what each left is found, nothing of the one still installed", left.Count == 3 && gone.All(p => left.Contains(p.Folder!, StringComparer.OrdinalIgnoreCase)) ? "PASS" : "FAIL", string.Join("\n", left)));
    }

    static void StopUninstalling(Action<Row> add)
    {
        File.Delete(Order);
        var a = Put("TrapShack Dummy Slow", seconds: 8);
        var b = Put("TrapShack Dummy Next");
        using var stop = new CancellationTokenSource();
        var results = ProgramRemoval.RunAllAsync(new[] { a, b }, stop.Token, begun: _ => stop.CancelAfter(2500)).GetAwaiter().GetResult();
        var began = Lines();
        for (var i = 0; i < 40 && Programs.StillThere(a); i++) Thread.Sleep(500);
        Thread.Sleep(1500);
        var ok = results[0].End == ProgramRemoval.End.StoppedWaiting && results[1].End == null && began.Count == 1 && !Programs.StillThere(a) && Programs.StillThere(b);
        add(new(P, "Stop: the one under way finishes, the next never starts", ok ? "PASS" : "FAIL", ProgramRemoval.Sum(results) + "\nafterwards: " + string.Join(", ", Lines())));
        ProgramRemoval.RunAllAsync(new[] { b }, CancellationToken.None).GetAwaiter().GetResult();
    }

    // ------------------------------------------------------------------ winget
    static void GetWinget(Action<Row> add)
    {
        OnlyInSandbox();
        const string what = "winget: put on this Windows (Microsoft's own steps for the Sandbox)";
        if (WingetService.Available) { add(new(W, what, "PASS", "it was already here")); return; }
        // https://learn.microsoft.com/windows/package-manager/winget/#install-winget-on-windows-sandbox
        const string script = @"
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
Install-PackageProvider -Name NuGet -Force | Out-Null
Install-Module -Name Microsoft.WinGet.Client -Force -Repository PSGallery | Out-Null
Repair-WinGetPackageManager -AllUsers
";
        var said = "";
        for (var attempt = 1; attempt <= 2 && !WingetService.Available; attempt++)
        {
            var r = Shell.PowerShell(script, 600_000);
            said = (r.Error + r.Output).Trim();
            WingetService.LookAgain();
        }
        // without the internet this can't work, and that says nothing about the app
        add(new(W, what, WingetService.Available ? "PASS" : "SKIP", WingetService.Available ? WingetService.Exe : "it couldn't be fetched, so installing apps wasn't tried here: " + said));
        if (WingetService.Available) WingetService.RefreshSources();
    }

    sealed class Hear(Action<DlProgress> on) : IProgress<DlProgress> { public void Report(DlProgress p) => on(p); }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr FindWindowW(string kind, string title);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetDlgItem(IntPtr window, int id);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PostMessageW(IntPtr window, uint message, IntPtr w, IntPtr l);

    static void WithWinget(Action<Row> add)
    {
        OnlyInSandbox();
        if (!WingetService.Available) { add(new(W, "Install, Stop and uninstall", "SKIP", "winget couldn't be fetched (see above)")); return; }
        AppDef App(string id) => AppCatalog.All.First(a => a.Id == id);
        var zip = App("rarlab-winrar"); var notes = App("notepad-notepad"); var keys = App("autohotkey-autohotkey"); var big = App("obsproject-obsstudio");
        InstallResult Install(AppDef a, Action<DlProgress> on, CancellationToken stop) => WingetService.InstallAsync(a, new Hear(on), stop).GetAwaiter().GetResult();
        string Is(AppDef a) => a.Name + (WingetService.IsInstalled(a) ? " is installed" : " isn't installed");

        foreach (var a in new[] { zip, notes })
        {
            var phases = new List<string>();
            var r = Install(a, p => { if (!phases.Contains(p.Phase)) phases.Add(p.Phase); }, CancellationToken.None);
            add(new(W, "Install " + a.Name, r.Ok && WingetService.IsInstalled(a) ? "PASS" : "FAIL", $"{r.Message}; {Is(a)}; shown on the way: {string.Join(", ", phases)}"));
        }
        var seen = WingetService.DetectInstalled();
        add(new(W, "The list shows both as installed", seen.Contains(zip.Id) && seen.Contains(notes.Id) ? "PASS" : "FAIL", string.Join(", ", seen)));

        // its setup refuses administrator rights. The Sandbox gives everything those unless User Account Control was switched on in it
        var music = App("spotify-spotify");
        var refused = Install(music, _ => { }, CancellationToken.None);
        // what is in force now, not the setting: another step here puts that back on, which only counts after a restart
        var control = Privileges.HasUserAccountControl();
        add(new(W, "Install an app whose setup refuses administrator rights", refused.Ok ? WingetService.IsInstalled(music) ? "PASS" : "FAIL" : control ? "FAIL" : refused.Message.Contains("administrator rights") ? "PASS" : "FAIL",
            $"{refused.Message}; {Is(music)}{(control ? "" : "; everything here runs as administrator, so it can only say why")}"));
        // no longer in Windows' package list: says so
        var gone = Install(App("rustdesk-rustdesk"), _ => { }, CancellationToken.None);
        add(new(W, "Install an app Windows' package list doesn't have", gone.Ok ? "INFO" : gone.Message == WingetService.NotListed ? "PASS" : "FAIL", gone.Ok ? "it is in the list again" : gone.Message));

        // Stop while it downloads: ends at once, nothing is installed
        using (var stop = new CancellationTokenSource())
        {
            var clock = new System.Diagnostics.Stopwatch();
            string? at = null;
            // newer versions of winget show no sizes to other programs, so the start of the download counts
            var r = Install(big, p => { if (at == null && p.Phase.StartsWith("Downloading")) { at = "the start of its download"; clock.Start(); stop.Cancel(); } }, stop.Token);
            clock.Stop();
            Thread.Sleep(3000);
            var ok = r.Cancelled && clock.Elapsed.TotalSeconds < 10 && !WingetService.IsInstalled(big);
            add(new(W, "Stop while an app downloads", at == null ? "INFO" : ok ? "PASS" : "FAIL",
                at == null ? $"its download wasn't seen to start: {r.Message}" : $"stopped at {at}, over after {clock.Elapsed.TotalSeconds:0.0} s: {r.Message}; {Is(big)}"));
        }
        // Stop while its setup runs: the setup is left to finish
        using (var stop = new CancellationTokenSource())
        {
            string? at = null;
            var r = Install(keys, p => { if (at == null && p.Phase == "Installing") { at = p.Phase; stop.Cancel(); } }, stop.Token);
            var there = WingetService.IsInstalled(keys);
            add(new(W, "Stop while an app's setup runs", at == null ? "INFO" : !r.Cancelled && r.Ok && there ? "PASS" : "FAIL",
                (at == null ? "the start of the setup wasn't seen, so it wasn't stopped" : "the setup was left to finish") + $": {r.Message}; {Is(keys)}"));
            if (!there) Install(keys, _ => { }, CancellationToken.None);
        }

        // several at once, stopped during the first one: that one goes, the next never starts
        using (var stop = new CancellationTokenSource())
        {
            var r = WingetService.UninstallAllAsync(new[] { keys, zip }, stop.Token, begun: _ => stop.Cancel()).GetAwaiter().GetResult();
            var ok = r[0].Gone && !WingetService.IsInstalled(keys) && r[1].Result == null && WingetService.IsInstalled(zip);
            add(new(W, "Uninstall several, Stop during the first", ok ? "PASS" : "FAIL", $"{keys.Name}: {r[0].Result?.Message ?? "not started"}; {zip.Name}: {r[1].Result?.Message ?? "not started"}; {Is(keys)}, {Is(zip)}"));
        }
        // WinRAR has no silent way: its uninstaller asks "Continue?" in a window, and somebody has to click Yes
        var asked = 0; string front = "";
        var answer = new Hear(p =>
        {
            if (p.Phase != WingetService.OwnWindowOpen) return;
            var question = FindWindowW("#32770", "Uninstall WinRAR");
            if (question == IntPtr.Zero) return;
            asked++;
            front = GetForegroundWindow() == question ? "it was brought to the front" : "it couldn't be brought to the front";
            PostMessageW(GetDlgItem(question, 6), 0x00F5, IntPtr.Zero, IntPtr.Zero);   // Yes
        });
        var all = WingetService.UninstallAllAsync(new[] { zip, notes }, CancellationToken.None, progress: answer).GetAwaiter().GetResult();
        add(new(W, "An uninstaller that waits for a click is noticed", asked == 1 ? "PASS" : asked == 0 && all[0].Gone ? "INFO" : "FAIL", asked == 0 ? "it didn't ask anything this time" : $"noticed {asked} time(s); {front}"));
        add(new(W, "Uninstall several at once", all.All(r => r.Gone) && !WingetService.IsInstalled(zip) && !WingetService.IsInstalled(notes) ? "PASS" : "FAIL",
            string.Join("\n", all.Select(r => $"{r.App.Name}: {r.Result?.Message ?? "not started"}; {Is(r.App)}"))));
        var again = WingetService.UninstallAsync(zip, new Hear(_ => { }), CancellationToken.None).GetAwaiter().GetResult();
        add(new(W, "Uninstalling an app that is already gone", again.Ok ? "PASS" : "FAIL", again.Message));
    }

    // ------------------------------------------------------------------ in a tight spot
    /// <summary>Runs <paramref name="work"/> while Windows won't start PowerShell, as on a locked-down PC, and puts it back.</summary>
    static async Task WithoutPowerShell(Func<bool, Task> work)
    {
        OnlyInSandbox();
        var file = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        Shell.Run("takeown.exe", $"/f \"{file}\" /a", 30_000);
        Shell.Run("icacls.exe", $"\"{file}\" /grant *S-1-5-32-544:(F)", 30_000);
        Shell.Run("icacls.exe", $"\"{file}\" /deny *S-1-1-0:(X)", 30_000);
        try
        {
            var blocked = false;
            try { Shell.PowerShell("exit 0", 30_000); } catch (Win32Exception) { blocked = true; }
            await work(blocked);
        }
        finally
        {
            Shell.Run("icacls.exe", $"\"{file}\" /remove:d *S-1-1-0", 30_000);
            Shell.Run("icacls.exe", $"\"{file}\" /setowner \"NT SERVICE\\TrustedInstaller\"", 30_000);
        }
    }

    static void Blocked(Action<Row> add) => WithoutPowerShell(blocked =>
    {
        const string what = "PowerShell is blocked: restore points say so instead of stopping";
        if (!blocked) { add(new(G, what, "INFO", "PowerShell couldn't be blocked here")); return Task.CompletedTask; }
        try
        {
            var made = RestorePoint.Create();
            var on = RestorePoints.Enable();
            var list = RestorePoints.List();
            add(new(G, what, !made.Ok && made.Message.Length > 0 && !on.Ok ? "PASS" : "FAIL", $"create: {made.Message}\nturn on: {on.Message}\nlist: {list.Count}"));
        }
        catch (Exception ex) { add(new(G, what, "FAIL", ex.GetType().Name + ": " + ex.Message)); }
        return Task.CompletedTask;
    }).GetAwaiter().GetResult();

    static void Letters(Action<Row> add)
    {
        const string text = "Zürich Ærø čeština Привет 日本語";
        var said = Shell.PowerShell($"Write-Output '{text}'", 60_000).Output.Trim();
        add(new(G, "Letters outside English come through from PowerShell", said == text ? "PASS" : "FAIL", said));
        var folder = Directory.CreateTempSubdirectory("Größe é ").FullName;
        try
        {
            var old = Shell.Run("icacls.exe", $"\"{folder}\"", 30_000).Output;
            add(new(G, "Letters outside English come through from Windows' older tools", old.Contains("Größe é") ? "PASS" : "FAIL", old.Split('\n')[0].Trim()));
        }
        finally { Directory.Delete(folder); }
    }

    static void HostsNotes(Action<Row> add, Tweak block)
    {
        OnlyInSandbox();
        var hosts = Path.Combine(Environment.SystemDirectory, "drivers", "etc", "hosts");
        var kept = File.Exists(hosts) ? File.ReadAllBytes(hosts) : null;
        try
        {
            // one note in UTF-8 and one in an old code page: whichever way somebody saved it, it must come back byte for byte
            var mine = Encoding.UTF8.GetBytes("127.0.0.1 localhost\r\n# meine Größe, čeština\r\n").Concat(Encoding.Latin1.GetBytes("# Zürich à\r\n10.0.0.5 nas\r\n")).ToArray();
            File.WriteAllBytes(hosts, mine);
            var engine = new TweakEngine();
            engine.Apply(block);
            var on = engine.IsApplied(block);
            var during = File.ReadAllBytes(hosts);
            engine.Revert(block);
            var after = File.ReadAllBytes(hosts);
            add(new(G, "Block Adobe: your own notes in the hosts file stay as they are", on && during.AsSpan().IndexOf(mine.AsSpan(0, mine.Length - 2)) >= 0 && after.AsSpan().SequenceEqual(mine) ? "PASS" : "FAIL",
                $"on: {on}; {during.Length} bytes with the list, {after.Length} after switching off, {mine.Length} before"));
            using (new FileStream(hosts, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                string? bad = null; var reads = true;
                try { reads = engine.IsApplied(block); } catch (Exception ex) { bad = ex.Message; }
                add(new(G, "A setting that can't be read shows as off instead of stopping the page", bad == null && !reads ? "PASS" : "FAIL", bad ?? "the hosts file was held open by another program; it reads as " + (reads ? "on" : "off")));
            }
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException) { add(new(G, "Block Adobe: your own notes in the hosts file", "SKIP", "the block list couldn't be downloaded: " + ex.Message)); }
        finally { if (kept != null) File.WriteAllBytes(hosts, kept); else File.Delete(hosts); }
    }

    // ------------------------------------------------------------------ the real window
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>The same, seen from the app's own window: it must stay usable, and only one job may run at a time.</summary>
    public static async Task<List<Row>> Window(MainWindow w)
    {
        OnlyInSandbox();
        var rows = new List<Row>();
        IPageHost host = w;
        async Task Settle() { await w.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle); await Task.Delay(700); }
        void Press(object on, string button) => on.GetType().GetMethod(button, Any)!.Invoke(on, new object[] { w, new RoutedEventArgs() });

        const string stuck = "PowerShell is blocked: the window stays usable after Create restore point";
        await WithoutPowerShell(async blocked =>
        {
            if (!blocked) { rows.Add(new(G, stuck, "INFO", "PowerShell couldn't be blocked here")); return; }
            Press(w, "OnRestorePoint");
            for (var i = 0; i < 30; i++) { await Settle(); if (!host.Busy) break; }
            var covered = w.BusyOverlay.Visibility == Visibility.Visible;
            rows.Add(new(G, stuck, !host.Busy && !covered ? "PASS" : "FAIL", host.Busy ? "the app still says it is busy" : covered ? "its cover is still over the window" : "everything can be clicked again"));
        });

        w.CheckOpen("drivers"); await Settle();
        var drivers = typeof(MainWindow).GetProperty("DriversPanel", Any)!.GetValue(w)!;
        var installing = drivers.GetType().GetProperty("IsInstalling")!;
        installing.SetValue(drivers, true);
        var during = host.Busy;
        installing.SetValue(drivers, false);
        rows.Add(new(G, "Only one job at a time: nothing else starts while drivers are being installed", during && !host.Busy ? "PASS" : "FAIL", $"busy during: {during}, afterwards: {host.Busy}"));
        return rows;
    }
}
