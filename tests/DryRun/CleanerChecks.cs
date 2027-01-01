using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using TrapShack.Core;
using TrapShack.Core.Drivers;

namespace TrapShack.DryRun;

/// <summary>The PC Cleaner on a throw-away folder, and the driver rules. Nothing real is cleaned or installed.</summary>
static class CleanerChecks
{
    public static void Files(Action<bool, string> check)
    {
        // event logs stay unticked, and Disk Cleanup leaves the ways back alone
        var rules = CleanRules.Bundled();
        foreach (var name in CleanNotes.All.Keys) check(rules.Any(r => r.Name == name), $"PC Cleaner explains \"{name}\", which isn't in its list");
        check(rules.Any(r => r.EventLogs), "no rule is marked as event logs");
        // PC Cleaner says it never deletes downloaded songs
        check(rules.Any(r => r.Name == "Spotify") && !rules.SelectMany(r => r.Targets).Any(t => t.Folder.Contains(@"\Spotify\Storage", StringComparison.OrdinalIgnoreCase)
            || t.Folder.EndsWith(@"AppData%\Spotify", StringComparison.OrdinalIgnoreCase) && t.Pattern is "*" or "*.*"), "PC Cleaner would delete Spotify's downloaded songs");
        // a row doesn't repeat its section, and two rows of one section never end up with the same name
        foreach (var (full, section, want) in new[] { ("Windows Temporary Files", "Windows", "Temporary files"), ("Windows Recycle Bin", "Windows", "Recycle Bin"), ("Windows 7 Manager", "Windows", "Windows 7 Manager"), ("Spotify", "Spotify", "Spotify"),
                                                      ("Microsoft DirectX Shader Cache", "Windows", "Microsoft DirectX shader cache"), ("Mozilla Firefox Caches", "Firefox", "Caches"), ("Brave DRM Data", "Brave", "DRM data"), ("Steam Games", "Games", "Steam Games") })
            check(TrapShack.Ui.CleanRuleVM.Short(full, section) == want, $"\"{full}\" is called \"{TrapShack.Ui.CleanRuleVM.Short(full, section)}\"");
        foreach (var twins in rules.Select(r => new TrapShack.Ui.CleanRuleVM(r)).GroupBy(v => (CleanRules.HeadingOf(v.Rule).Name, v.Name)).Where(g => g.Select(v => v.FullName).Distinct().Count() > 1))
            check(false, $"two rows are called \"{twins.Key.Item2}\": {string.Join(", ", twins.Select(v => v.FullName))}");
        foreach (var r in rules.Where(r => r.StartsUnticked)) check(!new TrapShack.Ui.CleanRuleVM(r).Checked, $"{r.Name} starts ticked");
        Choices(rules, check);
        check(rules.Count(r => r.EventLogs) < 5, "too many rules are marked as event logs");
        check(!DiskCleanup.Script.Contains("ResetBase", StringComparison.OrdinalIgnoreCase), "Disk Cleanup would make installed updates permanent");
        foreach (var kept in new[] { "DownloadsFolder", "Previous Installations", "Temporary Setup Files", "Windows ESD installation files" })
            check(DiskCleanup.Script.Contains($"'{kept}'"), $"Disk Cleanup doesn't keep {kept}");

        var root = Path.Combine(Path.GetTempPath(), "trapshack-cleaner-" + Guid.NewGuid().ToString("N"));
        string P(string rel) => Path.Combine(root, rel);
        void Make(string rel) { Directory.CreateDirectory(Path.GetDirectoryName(P(rel))!); File.WriteAllText(P(rel), "x"); }
        static void Link(string from, string to)
        {
            using var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{from}\" \"{to}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
            p.WaitForExit();
        }
        try
        {
            Make(@"real\docs\precious.txt"); Directory.CreateDirectory(P(@"real\keep"));
            Make(@"fake\sub\junk.tmp"); Make(@"fake\sub\readonly.tmp"); Make(@"fake\sub\open.tmp");
            Make(@"fake\sub\Temp\.net\app\own.dll"); Make(@"fake\gone\deep\a.tmp");
            // a day-old Temp file is junk; a new one can still belong to an installer
            foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories)) { var t = DateTime.UtcNow.AddDays(-9); File.SetCreationTimeUtc(f, t); File.SetLastWriteTimeUtc(f, t); }
            Make(@"fake\sub\fresh.tmp");
            File.SetAttributes(P(@"fake\sub\readonly.tmp"), FileAttributes.ReadOnly);
            Link(P(@"fake\link"), P("real")); Link(P(@"fake\sub\inner"), P("real"));
            check(Directory.Exists(P(@"fake\link\docs")), "cleaner: the test link wasn't made");

            var rule = CleanRules.Parse($"[T *]\nDetect=HKCU\\Software\nFileKey1={P(@"fake\*")}|*|REMOVESELF\n")[0];
            var scan = CleanerEngine.Scan(rule, default);   // found while nothing is open, then one file is opened before cleaning
            check(scan.Files.All(f => !f.Contains("precious")), "cleaner: files behind a linked folder would be deleted");
            check(scan.Files.All(f => !f.Contains("fresh")), "cleaner: a Temp file that was only just made would be deleted");
            check(scan.Files.All(f => !f.Contains(@"\.net\")), "cleaner: a running app's own files would be deleted");
            CleanResult r;
            using (new FileStream(P(@"fake\sub\open.tmp"), FileMode.Open, FileAccess.Read, FileShare.None))
                r = CleanerEngine.Clean(scan, default);
            check(File.Exists(P(@"real\docs\precious.txt")) && Directory.Exists(P(@"real\keep")), "cleaner: something behind a linked folder was removed");
            check(!File.Exists(P(@"fake\sub\junk.tmp")) && !File.Exists(P(@"fake\sub\readonly.tmp")), "cleaner: junk or read-only junk is still there");
            check(File.Exists(P(@"fake\sub\Temp\.net\app\own.dll")), "cleaner: a running app's own files were deleted");
            check(!Directory.Exists(P(@"fake\gone")), "cleaner: an emptied folder wasn't removed");
            check(r is { Count: 3, Left: 1 }, $"cleaner: expected 3 deleted and 1 in use, got {r}");
            check(CleanerEngine.Scan(rule, default).Files.Count == 1, "cleaner: the skipped file isn't found again");
            // a program installed while the app is open: what Windows still has to put in place at the restart is kept
            var found = CleanerEngine.Scan(rule, default);
            CleanSafety.PendingList = () => new[] { @"\??\" + P(@"fake\sub\open.tmp"), @"!\??\C:\somewhere.dll" };
            CleanerEngine.Clean(found, default);
            check(File.Exists(P(@"fake\sub\open.tmp")), "cleaner: a file Windows needs at the next restart was deleted");
            check(CleanerEngine.Scan(rule, default).Files.Count == 0, "cleaner: a file Windows needs at the next restart is offered");
            CleanSafety.PendingList = null; CleanSafety.LookAgain();
            check(CleanerEngine.Scan(rule, default).Files.Count == 1, "cleaner: a file stays kept after the restart it waited for");

            // a made-up Recycle Bin: emptied folders go, one that's still listed or still holds something stays
            Make(@"$Recycle.Bin\S-1\$Raaa\in\deep.txt"); Make(@"$Recycle.Bin\S-1\$Iaaa");
            Make(@"$Recycle.Bin\S-1\$Rbbb\open.txt"); Make(@"$Recycle.Bin\S-1\$Ibbb");
            Directory.CreateDirectory(P(@"$Recycle.Bin\S-1\$Rccc")); Make(@"$Recycle.Bin\S-1\$Rddd.txt");
            var binRule = CleanRules.Parse($"[B *]\nDetect=HKCU\\Software\nFileKey1={P("$Recycle.Bin")}|*|RECURSE\n")[0];
            // (it lives in Temp here, where new files are kept, so they are made to look older)
            foreach (var f in Directory.GetFiles(P("$Recycle.Bin"), "*", SearchOption.AllDirectories)) { var t = DateTime.UtcNow.AddDays(-9); File.SetCreationTimeUtc(f, t); File.SetLastWriteTimeUtc(f, t); }
            var binScan = CleanerEngine.Scan(binRule, default);
            check(binScan.Files.Count == 5, $"cleaner: expected 5 files in the made-up Recycle Bin, found {binScan.Files.Count}");
            using (new FileStream(P(@"$Recycle.Bin\S-1\$Rbbb\open.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
                r = CleanerEngine.Clean(binScan, default);
            check(r is { Count: 4, Left: 1 }, $"cleaner: Recycle Bin: expected 4 deleted and 1 in use, got {r}");
            check(!Directory.Exists(P(@"$Recycle.Bin\S-1\$Raaa")), "cleaner: an emptied Recycle Bin folder was left behind");
            check(File.Exists(P(@"$Recycle.Bin\S-1\$Rbbb\open.txt")), "cleaner: a Recycle Bin file in use was lost");
            check(Directory.Exists(P(@"$Recycle.Bin\S-1\$Rccc")) && Directory.Exists(P(@"$Recycle.Bin\S-1")), "cleaner: a Recycle Bin folder it didn't clean was removed");
        }
        finally
        {
            // links first, so nothing behind them is touched
            foreach (var l in new[] { @"fake\link", @"fake\sub\inner" }) try { Directory.Delete(P(l)); } catch { }
            try { foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(root, true); } catch { }
        }
    }

    /// <summary>Nothing that matters, or that a repair, reinstall or undo needs, may ever be cleaned, whatever the rules say.</summary>
    /// <summary>What you leave out of a clean stays out, and nothing says it is left to clean. Only made-up scans: no file is read.</summary>
    static void Choices(List<CleanRule> rules, Action<bool, string> check)
    {
        static CleanScan Found(CleanRule r, int files) { var s = new CleanScan { Rule = r }; for (var i = 0; i < files; i++) s.Add("example" + i, 1L << 30); return s; }
        CleanRule dx = rules.Single(r => r.Name == "Microsoft DirectX Shader Cache"), temp = rules.Single(r => r.Name == "Windows Temporary Files"), bin = rules.Single(r => r.Name == "Windows Recycle Bin");
        List<TrapShack.Ui.CleanRuleVM> Fresh() => new[] { dx, temp, bin }.Select(r => new TrapShack.Ui.CleanRuleVM(r)).ToList();

        var vms = Fresh();
        foreach (var v in vms) v.Scan = Found(v.Rule, 2);
        var windows = new TrapShack.Ui.CleanCategoryVM("Windows", 0, vms);
        check(windows.Bytes == 4L << 30, "before a clean, Windows doesn't count what is ticked");
        // cleaned, with the shader cache left as it was and the Recycle Bin unticked
        vms[2].Checked = false; vms[1].Scan = Found(temp, 0); windows.Refresh();
        check(windows.Bytes == 0 && windows.Figure == "Clean", $"after a clean that left the shader cache, Windows says \"{windows.Figure}\"");
        var left = TrapShack.Ui.CleanChoices.After(vms, new[] { "A program that is gone" });
        check(left.SequenceEqual(new[] { "A program that is gone", bin.Name }), "remembered after a clean: " + string.Join(", ", left));
        // the next start: the bin stays unticked, the rest is as always, and nothing extra is ever ticked
        var next = Fresh(); TrapShack.Ui.CleanChoices.Recall(next, left);
        check(!next[0].Checked && next[1].Checked && !next[2].Checked && next[2].LeftOut && !next[0].LeftOut, "the next start doesn't keep what was left out");
        next[2].Scan = Found(bin, 3);
        check(next[2].Sub.Contains("you left it last time"), $"what was left out says \"{next[2].Sub}\"");
        next[0].Checked = true;   // the shader cache ticked once isn't ticked for you the next time
        var again = Fresh(); TrapShack.Ui.CleanChoices.Recall(again, TrapShack.Ui.CleanChoices.After(next, left));
        check(!again[0].Checked, "the shader cache starts ticked after one clean with it");
    }

    /// <summary>"Delete temporary files" on made-up Temp folders.</summary>
    public static void Temp(Action<bool, string> check)
    {
        var root = Directory.CreateTempSubdirectory("trapshack-temp-").FullName;
        var (temp, away) = (Path.Combine(root, "MyTemp"), Path.Combine(root, "away"));
        string P(string p) { var f = Path.Combine(temp, p); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, "x"); return f; }
        var before = CleanSafety.PendingList;
        try
        {
            P("new.tmp"); P(@"a\b\c\old.exe"); P(@"with space\ü.txt"); P(@"a\.net\inner.dll"); Directory.CreateDirectory(Path.Combine(temp, @"empty\inside"));
            File.SetAttributes(P(@"a\locked.txt"), FileAttributes.ReadOnly | FileAttributes.Hidden);
            var app = P(@".net\App\app.dll"); var open = P(@"setup\open.dat"); var waits = P(@"setup\waits.dll");
            Directory.CreateDirectory(away); var other = Path.Combine(away, "mine.txt"); File.WriteAllText(other, "keep");
            using (var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{Path.Combine(temp, "link")}\" \"{away}\"") { UseShellExecute = false, CreateNoWindow = true })!) p.WaitForExit();
            CleanSafety.PendingList = () => new[] { @"\??\" + waits, @"!\??\C:\Windows\waits.dll" };
            CleanResult r;
            using (new FileStream(open, FileMode.Open, FileAccess.Read, FileShare.None)) r = CleanerEngine.EmptyTemp(new[] { temp, temp + @"\", null, "", "relative", Path.Combine(root, "missing") });
            check(File.Exists(app), "the folder programs run from was emptied");
            check(File.Exists(open) && File.Exists(waits), "a file in use, or one Windows still needs, was deleted");
            check(File.Exists(other) && Directory.Exists(Path.Combine(temp, "link")), "it followed a link out of the Temp folder");
            var left = Directory.EnumerateFileSystemEntries(temp).Select(Path.GetFileName).Order().ToList();
            check(left.SequenceEqual(new[] { ".net", "link", "setup" }) && r is { Count: 5, Left: 1 }, $"what is left in Temp is wrong: {string.Join(", ", left)}; {r}");
            CleanerEngine.EmptyTemp(new[] { temp });
            check(Directory.Exists(temp), "the Temp folder itself is gone");
            foreach (var bad in new[] { @"C:\", "C:", Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + @"\", @"C:\Users", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) })
                check(CleanerEngine.HoldsMore(bad), $"a wrong TEMP setting would empty {bad}");
            foreach (var good in new[] { @"D:\Temp", Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + @"\Temp", Environment.GetFolderPath(Environment.SpecialFolder.Windows) + @"\Temp" })
                check(!CleanerEngine.HoldsMore(good), $"{good} isn't emptied");
        }
        finally
        {
            CleanSafety.PendingList = before;
            if (Directory.Exists(Path.Combine(temp, "link"))) Directory.Delete(Path.Combine(temp, "link"));   // only the link
            Directory.Delete(root, true);
        }
    }

    /// <summary>The empty icon on shortcuts, and "Fix icons" on made-up saved icons and a made-up registry key.</summary>
    public static void Icons(Action<bool, string> check)
    {
        var root = Directory.CreateTempSubdirectory("trapshack-icons-").FullName;
        var was = Shell.DryRunner;
        const string key = @"Software\TrapShackIconTest";
        try
        {
            string F(string p) { var f = Path.Combine(root, p); Directory.CreateDirectory(Path.GetDirectoryName(f)!); return f; }
            var ico = F("blank.ico");
            File.WriteAllBytes(ico, BlankIcon.Old());
            check(BlankIcon.Heal(ico) && File.ReadAllBytes(ico).SequenceEqual(BlankIcon.Bytes()) && !BlankIcon.Heal(ico), "the old empty icon isn't replaced once");
            File.WriteAllText(ico, "somebody else's"); check(!BlankIcon.Heal(ico) && File.ReadAllText(ico) == "somebody else's" && !BlankIcon.Heal(F("none.ico")), "another program's icon is replaced");
            foreach (var size in new[] { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 })
            {
                using var m = new MemoryStream(BlankIcon.Bytes());
                var frame = System.Windows.Media.Imaging.BitmapDecoder.Create(m, System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames.FirstOrDefault(f => f.PixelWidth == size);
                var px = new byte[size * size * 4]; frame?.CopyPixels(px, size * 4, 0);
                check(frame != null && Enumerable.Range(0, size * size).All(i => px[i * 4 + 3] == (i == (size - 1) * size ? 1 : 0) && px[i * 4] == 0), $"the empty icon isn't right at {size}");
            }

            Shell.DryRunner = null;   // both scripts only get made-up places here
            string Run(string script) { var r = Shell.PowerShell(script, 60_000); return r.Output + r.Error; }
            string db = F(@"Microsoft\Windows\Explorer\iconcache_48.db"), idx = F(@"Microsoft\Windows\Explorer\iconcache_idx.db"), thumb = F(@"Microsoft\Windows\Explorer\thumbcache_48.db"), old = F("IconCache.db");
            foreach (var f in new[] { db, idx, thumb, old }) File.WriteAllText(f, "x");
            var script = UtilityCatalog.IconScript("'" + root + "'", "'closed'");
            string busy; using (new FileStream(db, FileMode.Open, FileAccess.Read, FileShare.Read)) busy = Run(script);
            check(RepairVerdict.IconsCleared(new(0, busy, DateTime.Now)) is { Problem: true } && File.Exists(db) && !File.Exists(idx) && !File.Exists(old), "a saved icon file in use isn't told: " + busy);
            var done = Run(script);
            check(RepairVerdict.IconsCleared(new(0, done, DateTime.Now)) is { Problem: false } && !File.Exists(db) && File.Exists(thumb), "the saved icons aren't cleared: " + done);

            using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(key))
            {
                string Arrow(string? value) { if (value == null) k.DeleteValue("29", false); else k.SetValue("29", value); Run(UtilityCatalog.ArrowScript(@"HKCU:\" + key)); return k.GetValue("29") as string ?? "gone"; }
                foreach (var fine in new[] { ico, ico + ",0", "\"" + ico + "\",0", @"%windir%\System32\shell32.dll,-50", "shell32.dll,-50" }) check(Arrow(fine) == fine, "a picture that is there was taken away: " + fine);
                foreach (var bad in new[] { F("missing.ico"), F("missing.ico") + ",0", "" }) check(Arrow(bad) == "gone", $"a missing picture stays: '{bad}'");
                check(Arrow(null) == "gone", "Windows' own arrow isn't left alone");
            }
        }
        finally
        {
            Shell.DryRunner = was;
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKey(key, false);
            Directory.Delete(root, true);
        }
    }

    /// <summary>Several Windows apps removed with one PowerShell, with pretend commands in place of Windows' own.</summary>
    public static void Apps(Action<bool, string> check)
    {
        const string pretend = """
            $here = New-Object Collections.ArrayList; foreach ($a in 'One.App','Two.App','Stuck.App','Three.App') { [void]$here.Add($a) }
            $script:asked = 0
            function Get-AppxProvisionedPackage([switch]$Online) { $script:asked++; [pscustomobject]@{ DisplayName = 'One.App' }; [pscustomobject]@{ DisplayName = 'Two.App' } }
            function Remove-AppxProvisionedPackage { param([switch]$Online, [Parameter(ValueFromPipeline)]$p) process { [Console]::Out.WriteLine('NEW ' + $p.DisplayName) } }
            function Get-AppxPackage([switch]$AllUsers, $Name, $PackageTypeFilter) { $here | Where-Object { $_ -like $Name } | ForEach-Object { [pscustomobject]@{ Name = $_ } } }
            function Remove-AppxPackage { [CmdletBinding()] param([switch]$AllUsers, [Parameter(ValueFromPipeline)]$p) process { if ($p.Name -eq 'Stuck.App') { Write-Error 'HRESULT: 0x80073D02 grün' } else { $here.Remove($p.Name); [Console]::Out.WriteLine('GONE ' + $p.Name + ' ' + $script:asked) } } }
            """;
        var was = Shell.DryRunner;
        Shell.DryRunner = null;   // only the pretend commands above can be reached: they come before Windows' own
        try
        {
            using var remover = AppxRemover.Start(pretend);
            check(remover != null, "the shared PowerShell doesn't start");
            if (remover == null) return;
            string Said(bool provisioned, params string[] names) => remover.Remove(names, provisioned, 60_000) is { ExitCode: 0 } r ? r.Output.ReplaceLineEndings("|") : "no answer";
            var plain = Said(false, "Three.App");
            var first = Said(true, "One.App"); var second = Said(true, "Two.*", "Not.Here"); var stuck = Said(false, "Stuck.App");
            check(plain.Contains("GONE Three.App 0"), "the slow list is read for nothing: " + plain);
            check(first.Contains("NEW One.App") && first.Contains("GONE One.App 1") && !first.Contains("Two.App"), "the first app isn't removed: " + first);
            check(second.Contains("NEW Two.App") && second.Contains("GONE Two.App 1"), "the next app isn't removed, or the slow list is read again: " + second);
            check(stuck.Contains("WHY") && stuck.Contains("grün") && AppxAction.WhyKept(stuck).Contains("open"), "why Windows kept an app is lost: " + stuck);
            check(Said(false, "$(exit)'; exit 5; '") == "" && Said(false, "One.App") == "", "a name is run as a command");
            check(remover.Remove(new[] { "a|b" }, false) == null, "a name that can't be passed on isn't noticed");
        }
        finally { Shell.DryRunner = was; }
        using var ends = Ends();
        check(ends == null || ends.Remove(new[] { "Any.App" }, false, 60_000) == null, "a PowerShell that ended counts as an answer");
        AppxRemover? Ends() { Shell.DryRunner = null; try { return AppxRemover.Start("exit 0"); } finally { Shell.DryRunner = was; } }
    }

    /// <summary>Deleting many files at the same time: the counts are right, odd names go to the right file, and stopping stops.</summary>
    public static void Many(Action<bool, string> check)
    {
        var root = Directory.CreateTempSubdirectory("trapshack-many-").FullName;
        try
        {
            CleanScan Plant(string name, int files)
            {
                var s = new CleanScan { Rule = new CleanRule { Name = name } };
                for (var i = 0; i < files; i++)
                {
                    var f = Path.Combine(root, name, "d" + i % 40, $"f{i}.tmp");
                    Directory.CreateDirectory(Path.GetDirectoryName(f)!);
                    File.WriteAllBytes(f, new byte[i % 7]);
                    s.Add(f, i % 7);
                }
                return s;
            }
            var all = Plant("all", 3000);
            File.Delete(all.Files[10]); File.Delete(all.Files[11]);   // went by themselves since the scan
            var meter = new CleanMeter();
            CleanResult r;
            using (new FileStream(all.Files[20], FileMode.Open, FileAccess.Read, FileShare.None))
                r = CleanerEngine.Clean(all, default, null, meter);
            var bytes = all.Sizes.Where((_, i) => i is not (10 or 11 or 20)).Sum();
            check(r.Count == 2997 && r.Bytes == bytes && r.Left == 1 && File.Exists(all.Files[20]), $"the counts after cleaning are wrong: {r}");
            check(meter.Done == 3000 && meter.Count == r.Count && meter.Bytes == r.Bytes && meter.Left == 1, "the progress doesn't end where the result does");

            // two rules that found the same file count it once
            var one = Plant("shared", 500); var two = new CleanScan { Rule = new CleanRule { Name = "again" } };
            for (var i = 0; i < one.Files.Count; i++) two.Add(one.Files[i], one.Sizes[i]);
            var claimed = new System.Collections.Concurrent.ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
            var both = new[] { one, two }.AsParallel().Select(s => CleanerEngine.Clean(s, default, claimed)).ToList();
            check(both.Sum(b => b.Count) == 500 && both.Sum(b => b.Left) == 0, "a file two rules found is counted twice");

            // "name." and "name" are two files; the plain way of asking would delete the wrong one
            var plain = Path.Combine(root, "name"); var dotted = @"\\?\" + plain + ".";
            File.WriteAllText(plain, "keep"); File.WriteAllText(dotted, "go");
            var odd = new CleanScan { Rule = new CleanRule { Name = "odd" } }; odd.Add(plain + ".", 2);
            CleanerEngine.Clean(odd, default);
            check(File.Exists(plain) && !File.Exists(dotted), "a name that ends in a dot deletes another file");

            var stop = new CancellationTokenSource(); stop.Cancel();
            var kept = Plant("stop", 200); var stopped = false;
            try { CleanerEngine.Clean(kept, stop.Token); } catch (OperationCanceledException) { stopped = true; }
            check(stopped && kept.Files.All(File.Exists), "cleaning goes on after Stop");
        }
        finally { Directory.Delete(@"\\?\" + root, true); }
    }

    public static void Safety(Action<bool, string> check)
    {
        // the programs added by hand: found by their own folder, and never near settings, sign-ins, worlds or open files
        var ours = CleanRules.Bundled();
        foreach (var name in new[] { "Visual Studio Code", "VSCodium", "Cursor", "Lunar Client", "Prism Launcher" })
        {
            var r = ours.SingleOrDefault(r => r.Name == name);
            check(r is { StartsUnticked: false, Registry.Count: 0 } && r.SeenOnDrive.Count > 0 && CleanNotes.For(name) != null, $"{name} isn't in PC Cleaner");
            foreach (var t in r?.Targets ?? new())
                check(System.Text.RegularExpressions.Regex.IsMatch(t.Folder, @"^%AppData%\\[^\\]+\\(Cache|CachedData|Code Cache|GPUCache|DawnGraphiteCache|DawnWebGPUCache|Crashpad\\reports|logs|cache)$"), $"{name} cleans {t.Folder}");
        }
        foreach (var r in CleanRules.Bundled())
            foreach (var k in r.Registry)
            {
                var p = k.KeyPath.ToUpperInvariant();
                check(p.StartsWith(@"HKCU\"), $"cleaning \"{r.Name}\" touches more than your own history: {k.KeyPath}");
                foreach (var bad in new[] { "UNINSTALL", @"\RUN\", @"\RUNONCE", @"\POLICIES", @"\SERVICES\", "INSTALLER", "LICENSE", "ENVIRONMENT", "FILEEXTS", @"\SHELL FOLDERS", "USER SHELL FOLDERS", "MUICACHE", "APPCOMPATFLAGS", "GAMECONFIGSTORE" })
                    check(!(p + "\\").Contains(bad), $"cleaning \"{r.Name}\" touches {k.KeyPath}");
            }
        foreach (var (key, value) in new (string, string?)[] {
            (@"HKLM\Software\Microsoft\Windows\CurrentVersion\Uninstall\Game", null), (@"HKLM\Software\Maker\Recent File List", null), (@"HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\Recent", null),
            (@"HKCU\Software\Microsoft\Windows\CurrentVersion\Run", "RecentFiles"), (@"HKCU\Software\Valve\Steam", null), (@"HKCU\Software\Valve\Steam", "LastGameNameUsed"), (@"HKCU\Software\Recent", null),
            (@"HKCR\.txt\History", null), (@"HKU\S-1-5-18\Software\A\History", null), (@"HKCU\Software\Game\Settings", "Resolution"), (@"HKCU\Software\Maker\App\License\History", null) })
            check(!CleanSafety.RegistryAllowed(key, value), $"cleaner: {key} {value} could be removed");
        check(CleanSafety.RegistryAllowed(@"HKCU\Software\Maker\App\Recent File List", null), "cleaner: a recent-files list isn't cleaned any more");

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), win = Environment.GetFolderPath(Environment.SpecialFolder.Windows), local = home + @"\AppData\Local";
        foreach (var f in new[] {
            @"C:\ProgramData\Package Cache\{A}\setup.exe", @"C:\ProgramData\Package Cache\{A}\cache\x.log", win + @"\Installer\1.msi", win + @"\Installer\x.log", @"C:\MSOCache\a.cab",
            win + @"\System32\DriverStore\FileRepository\nv\nv.sys", win + @"\System32\config\SYSTEM.LOG1", win + @"\System32\config\x.log", win + @"\System32\catroot2\edb.log", win + @"\SoftwareDistribution\DataStore\Logs\edb.log",
            win + @"\Microsoft.NET\Framework64\v4.0.30319\SetupCache\netfx.msi", @"C:\Program Files\Game\unins000.exe", @"C:\Program Files\Game\unins000.dat", @"C:\Program Files\Game\Cache\textures.bin",
            @"D:\SteamLibrary\steamapps\common\Game\Cache\a.pak", @"D:\SteamLibrary\steamapps\common\Game\shaders\a.bin", @"C:\Program Files (x86)\Steam\userdata\1\config\a.cache", @"C:\Program Files (x86)\Steam\depotcache\1.manifest", @"D:\SteamLibrary\steamapps\downloading\1\a.bin", @"D:\SteamLibrary\steamapps\common\Game\_CommonRedist\vc.exe",
            local + @"\Game\Saved\SaveGames\slot1.sav", local + @"\FortniteGame\Saved\Demos\Unsaved.replay", home + @"\Documents\My Games\Game\settings.ini", home + @"\Documents\My Games\Game\Saves\auto.dat", home + @"\Saved Games\a.bin", home + @"\Downloads\setup.exe", home + @"\Desktop\notes.txt",
            local + @"\Google\Chrome\User Data\Default\Login Data", local + @"\Google\Chrome\User Data\Default\Network\Cookies", local + @"\Google\Chrome\User Data\Default\Bookmarks", local + @"\Google\Chrome\User Data\Default\Sync Data\LevelDB\000003.log", local + @"\Google\Chrome\User Data\Local State",
            home + @"\AppData\Roaming\Mozilla\Firefox\Profiles\x\cert9.db", home + @"\AppData\Roaming\Mozilla\Firefox\Profiles\x\key4.db", home + @"\AppData\Roaming\discord\Local Storage\leveldb\000005.ldb", home + @"\AppData\Roaming\Maker\license.lic", home + @"\AppData\Roaming\Maker\Backups\reg.reg" })
            check(CleanSafety.IsKept(f), "cleaner: could delete " + f);
        foreach (var f in new[] { local + @"\CrashDumps\a.dmp", local + @"\Google\Chrome\User Data\Default\Cache\Cache_Data\f_1", local + @"\NVIDIA\DXCache\a.bin", @"C:\Program Files (x86)\Steam\logs\a.txt", local + @"\EpicGamesLauncher\Saved\Logs\a.log", win + @"\Logs\CBS\CBS.log", Path.GetTempPath() + @"setup\a.exe", @"C:\$Recycle.Bin\S-1\a.docx" })
            check(!CleanSafety.IsKept(f), "cleaner: no longer cleans " + f);
    }

    /// <summary>An update can't leave anyone without the app: the old program comes back when the new one doesn't work.</summary>
    public static void Update(Action<bool, string> check)
    {
        var dir = Directory.CreateTempSubdirectory("trapshack-update-").FullName;
        string src = Path.Combine(dir, "new.bin"), app = Path.Combine(dir, "app.exe");
        Process Ends(int code) => Process.Start(new ProcessStartInfo("cmd.exe", $"/c exit {code}") { UseShellExecute = false, CreateNoWindow = true })!;
        try
        {
            void Reset() { File.WriteAllText(src, "the new one"); File.WriteAllText(app, "old"); }
            Reset();
            check(Updater.InstallOver(src, app, 2, 3000, _ => Ends(0)) && File.ReadAllText(app) == "the new one" && !File.Exists(app + ".old"), "update: a good update isn't installed");
            Reset();
            check(!Updater.InstallOver(src, app, 2, 3000, _ => Ends(5)) && File.ReadAllText(app) == "old", "update: the old program isn't put back when the new one stops");
            Reset();
            check(!Updater.InstallOver(src, app, 2, 3000, f => { if (File.ReadAllText(f) != "old") File.Delete(f); return Ends(0); }) && File.ReadAllText(app) == "old", "update: the old program isn't put back when the new one is removed");
            Reset();
            check(!Updater.InstallOver(src, app, 2, 3000, f => File.ReadAllText(f) == "old" ? Ends(0) : throw new InvalidOperationException("blocked")) && File.ReadAllText(app) == "old", "update: the old program isn't put back when the new one is blocked");
            Reset(); File.WriteAllText(app + ".old", "ancient");
            using (new FileStream(app, FileMode.Open, FileAccess.Read, FileShare.Read))
                check(!Updater.InstallOver(src, app, 1, 3000, _ => Ends(0)), "update: says it worked while the program was in use");
            check(File.ReadAllText(app) == "old", "update: a much older copy was put back");
            Reset(); File.WriteAllText(app + ".new", "a fake one!"[..11]);   // same length as the real one
            check(Updater.InstallOver(src, app, 2, 3000, _ => Ends(0)) && File.ReadAllText(app) == "the new one", "update: a file left next to the app by something else was used");

            bool Refuses(string url, string? sha)
            {
                try { Updater.DownloadAsync(new UpdateInfo(new Version(99, 0), "v99", url, "", 0, sha), new Progress<(long, long)>()).GetAwaiter().GetResult(); return false; }
                catch (InvalidOperationException) { return true; }
                catch { return false; }
            }
            check(Refuses("https://github.com/a/b/releases/download/v99/a.exe", null), "update: a release without a fingerprint is downloaded");
            check(Refuses("http://github.com/a.exe", new string('a', 64)) && Refuses("https://example.com/a.exe", new string('a', 64)), "update: a download outside GitHub is accepted");

            foreach (var text in new[] { "a b", "say \"hi\"", @"C:\a b\", "it's $x `n", "back\\\"slash", "one\ntwo\\" })
            {
                var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -Command " + Shell.Quote("[Console]::Out.Write('" + text.Replace("'", "''") + "')")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
                using var p = Process.Start(psi)!;
                var got = p.StandardOutput.ReadToEnd(); p.WaitForExit();
                check(got == text, $"PowerShell text is changed on the way: {text} -> {got}");
            }
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    /// <summary>No cleaning rule may delete a registry value a setting relies on: the setting would switch itself off.</summary>
    public static void Overlap(List<Tweak> all, Action<bool, string> check)
    {
        static string Norm(string k) => k.ToUpperInvariant().Replace("HKEY_LOCAL_MACHINE", "HKLM").Replace("HKEY_CURRENT_USER", "HKCU").TrimEnd('\\');
        static string Hive(RegistryHive h) => h == RegistryHive.LocalMachine ? "HKLM" : h == RegistryHive.CurrentUser ? "HKCU" : "HKU";
        var keys = CleanRules.Bundled().SelectMany(r => r.Registry.Select(k => (r.Name, Path: Norm(k.KeyPath), k.ValueName))).ToList();
        var used = new List<(string Id, string Key, string Value)>();
        foreach (var t in all)
            foreach (var a in t.Actions)
                if (a is RegistryAction r) used.Add((t.Id, Norm(Hive(r.Hive) + "\\" + r.Path), r.ValueName));
                else if (a is RegistryDeleteAction) { }   // already gone is what it wants
                else if (a is RegistryBitAction b) used.Add((t.Id, Norm(Hive(b.Hive) + "\\" + b.Path), b.ValueName));
        foreach (var k in keys)
        {
            var hit = used.FirstOrDefault(u => k.ValueName != null ? u.Key == k.Path && u.Value.Equals(k.ValueName, StringComparison.OrdinalIgnoreCase)
                                                                   : u.Key == k.Path || u.Key.StartsWith(k.Path + "\\"));
            check(hit.Id == null, $"cleaning \"{k.Name}\" would undo the setting {hit.Id} ({k.Path} {k.ValueName})");
        }
    }

    public static void Backup(Action<bool, string> check)
    {
        const string key = @"Software\TrapShackCleanerTest";
        using (var b = RegUtil.Base(RegistryHive.CurrentUser))
        {
            using var k = b.CreateSubKey(key + @"\Sub");
            k.SetValue("Number", 7, RegistryValueKind.DWord); k.SetValue("Text", "a \"b\" c\\d");
            using var top = b.CreateSubKey(key); top.SetValue("One", "x"); top.SetValue("Two", "y");
        }
        var file = RegBackup.CreateForCleaner(new[] { (@"HKCU\" + key + @"\Sub", (string?)null), (@"HKCU\" + key, (string?)"One"), (@"HKCU\" + key + @"\Missing", null) });
        var text = file == null ? "" : File.ReadAllText(file);
        check(text.Contains($@"[HKEY_CURRENT_USER\{key}\Sub]") && text.Contains("\"Number\"=dword:00000007") && text.Contains("\"Text\"=\"a \\\"b\\\" c\\\\d\""), "cleaner backup: a key isn't saved with its values");
        check(text.Contains("\"One\"=\"x\"") && !text.Contains("\"Two\"") && !text.Contains("Missing"), "cleaner backup: saves the wrong values");
        check(RegBackup.CreateForCleaner(new[] { (@"HKCU\" + key + @"\Missing", (string?)null) }) == null, "cleaner backup: an empty backup was made");
        using (var b = RegUtil.Base(RegistryHive.CurrentUser)) b.DeleteSubKeyTree(key, false);
        if (file != null) File.Delete(file);
    }

    public static void Drivers(Action<bool, string> check)
    {
        // the last scan survives being saved and read back, without the live objects that can't be
        var kept = LastScan.FromJson(LastScan.ToJson(new ScanResult
        {
            Pc = new PcProfile { BoardModel = "X870E", Gpus = { "GPU" } }, WindowsUpdateOk = true, ScannedAt = new DateTime(2026, 1, 2),
            Offers = { new DriverOffer { Id = "one", DeviceName = "Audio", NewVersion = "2.0", WuUpdate = new object() } },
        }));
        check(kept is { WindowsUpdateOk: true } && kept.ScannedAt == new DateTime(2026, 1, 2) && kept.Pc.BoardModel == "X870E" && kept.Pc.Gpus.Count == 1
              && kept.Offers is [{ Id: "one", NewVersion: "2.0", WuUpdate: null }], "a saved driver scan doesn't come back the same");
        // a driver updated by another program leaves the saved list; anything less certain stays
        int Left(string version, string date, string maker = "Realtek Semiconductor Corp.", string id = "one")
        {
            var last = new ScanResult { Offers = { new DriverOffer { Id = "ONE", Provider = "Realtek", CurrentVersion = "1.0", CurrentDate = new(2025, 1, 1), NewVersion = "2.0", NewDate = new(2026, 1, 1) } } };
            LastScan.DropInstalled(last, new PcProfile { Devices = { new DeviceInfo { InstanceId = id, DriverVersion = version, DriverDate = DateTime.Parse(date, System.Globalization.CultureInfo.InvariantCulture), DriverProvider = maker } } });
            return last.Offers.Count;
        }
        check(Left("2.0", "2026-01-01") == 0 && Left("2.5", "2026-02-01") == 0, "a driver installed since is still offered");
        check(Left("1.0", "2025-01-01") == 1 && Left("1.5", "2025-06-01") == 1 && Left("2.0", "2026-01-01", id: "other") == 1, "a driver that is still old isn't offered any more");
        check(Left("10.0.26100.1", "2006-06-21", "Microsoft") == 1, "Windows' own older driver counts as the new one");
        foreach (var (name, pass) in DriverSelfCheck.RuleChecks()) check(pass, "drivers: " + name);
    }
}
