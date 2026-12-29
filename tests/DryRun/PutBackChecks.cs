using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using TrapShack.Core;
using TrapShack.Core.Drivers;
using TrapShack.Ui;
using TrapShack.Ui.Drivers;

namespace TrapShack.DryRun;

/// <summary>Saved drivers, removed apps, undoing one batch, and picking a registry backup. No driver, app or real setting is touched.</summary>
static class PutBackChecks
{
    const string Inf = "[Version]\r\nSignature=\"$Windows NT$\"\r\nProvider=%Maker%   ; who\r\nDriverVer = 02/09/2024,6.0.9618.1\r\n[Models]\r\n%Dev%=Install, HDAUDIO\\FUNC_01&VEN_10EC&DEV_0899&SUBSYS_10438797\r\n" +
                       "%Dev2%=Install,PCI\\VEN_10EC&DEV_8125\r\n[Strings]\r\nMaker = \"Realtek Semiconductor Corp.\"\r\n";

    public static void Drivers(Action<bool, string> check)
    {
        var f = SavedDrivers.Facts(Inf);
        check(f == ("6.0.9618.1", new DateTime(2024, 2, 9), "Realtek Semiconductor Corp."), $"read as {f}");
        check(SavedDrivers.Facts("Provider = \"Acme\"\nDriverVer=1/2/2020") == ("", new DateTime(2020, 1, 2), "Acme") && SavedDrivers.Facts("nonsense") == ("", null, ""), "a driver without a version");

        DeviceInfo Dev(string id, string hw, string version = "6.0.9743.1", int problem = 0) => new() { InstanceId = id, Name = id, HardwareIds = { hw }, DriverVersion = version, InfName = "oem7.inf", ProblemCode = problem };
        check(SavedDrivers.Find(Inf, "", new[] { Dev("other", @"PCI\VEN_10EC&DEV_81"), Dev("lan", @"pci\ven_10ec&dev_8125") }) is { } hit && hit.Device.InstanceId == "lan", "the device is found by its own ID only");
        check(SavedDrivers.Find(Inf, "", new[] { Dev("more", @"PCI\VEN_10EC&DEV_8125&SUBSYS_1"), Dev("less", @"HDAUDIO\FUNC_01&VEN_10EC&DEV_0899") }) == null, "a longer or shorter ID isn't the same device");
        check(SavedDrivers.Find(Inf, "second", new[] { Dev("first", @"PCI\VEN_10EC&DEV_8125"), Dev("second", @"PCI\VEN_10EC&DEV_8125") })?.Device.InstanceId == "second", "of two the same, the one it was saved from");
        check(SavedDrivers.SameVersion("1.2.3", "1.2.3.0") && !SavedDrivers.SameVersion("", "") && !SavedDrivers.SameVersion("1.2.3", "1.2.4"), "comparing versions");

        // two rounds before one restart: both are checked after it; what is from before the last restart isn't, and a device counts once
        DriverOffer Offer(string id, string to) => new() { Id = id, DeviceName = id, NewVersion = to };
        InstallHistory.Save(new[] { Offer("lan", "1.0"), Offer("audio", "2.0") });
        InstallHistory.Save(new[] { Offer("gpu", "3.0"), Offer("LAN", "1.1") });
        var kept = InstallHistory.Load();
        check(string.Join(" ", kept.Select(e => e.Id + e.To)) == "gpu3.0 LAN1.1 audio2.0", "installed in two rounds, remembered: " + string.Join(" ", kept.Select(e => e.Id + e.To)));
        check(InstallHistory.Joined(new() { kept[0] }, new() { kept[2] with { When = DateTime.Now.AddDays(-9) } }, DateTime.Now.AddDays(-1)).Count == 1, "a driver from before the last restart is still waited for");
        InstallHistory.Clear();

        // the copies on disk: a described one, one from before that existed, a repeat and a broken one
        var folder = Path.Combine(Log.Dir, "Drivers", "Backups");
        void Copy(string day, string oem, string inf) { var d = Path.Combine(folder, day, oem); Directory.CreateDirectory(d); File.WriteAllText(Path.Combine(d, "driver.inf"), inf); }
        try
        {
            check(SavedDrivers.List().Count == 0, "nothing saved yet");
            Copy("2026-01-05 10-00-00", "oem7", Inf);
            SavedDrivers.Describe(Path.Combine(folder, "2026-01-05 10-00-00"), "oem7.inf", "Realtek Audio", "lan", "6.0.9618.1", null, "Realtek");
            Copy("2026-03-05 10-00-00", "oem7", Inf);
            SavedDrivers.Describe(Path.Combine(folder, "2026-03-05 10-00-00"), "oem7.inf", "Realtek Audio", "lan", "6.0.9618.1", null, "Realtek");
            Copy("2025-03-05 10-00-00", "oem9", Inf.Replace("6.0.9618.1", "5.0.0.1"));
            Copy("2025-04-05 10-00-00", "oem3", "nothing useful");
            Directory.CreateDirectory(Path.Combine(folder, "2025-05-05 10-00-00", "oem1"));
            var list = SavedDrivers.List();
            check(list.Count == 2 && list[0] is { Device: "Realtek Audio", InstanceId: "lan" } && list[0].Saved == new DateTime(2026, 3, 5, 10, 0, 0) && list[1] is { Version: "5.0.0.1", Provider: "Realtek Semiconductor Corp.", Device: "" },
                "the list of saved drivers: " + string.Join(" / ", list));

            check(new SavedVM(list[0], Dev("lan", "x")).CanPutBack && new SavedVM(list[0], null).State == "Not connected" && new SavedVM(list[0], Dev("lan", "x", "6.0.9618.1")).State == "In use now", "what a row offers");
            check(new SavedVM(list[1], Dev("lan", "x")).Name == "lan" && new SavedVM(list[1], null).Name == "Realtek Semiconductor Corp. driver", "what a copy without a description is called");

            // putting one back, on a pretend PC
            (SavedDrivers.Outcome Result, List<string> Steps) Run(List<DeviceInfo> before, List<DeviceInfo> after, bool kept = true, bool ok = true, bool reboot = false, string error = "")
            {
                var steps = new List<string>(); var installed = false;
                var r = SavedDrivers.PutBack(list[0], (_, _) => { }, () => installed ? after : before, d => { steps.Add("keep " + d.InfName); return kept; },
                    (id, inf) => { installed = true; steps.Add("install " + id); return (ok, reboot, error); });
                return (r, steps);
            }
            const string Id = @"PCI\VEN_10EC&DEV_8125";
            var now = new List<DeviceInfo> { Dev("lan", Id) };
            var old = new List<DeviceInfo> { Dev("lan", Id, "6.0.9618.1") };
            var good = Run(now, old);
            check(good.Result is { Ok: true, Reboot: false } && good.Steps.SequenceEqual(new[] { "keep oem7.inf", "install " + Id }), "the driver in use is kept first, then the old one goes in: " + string.Join(", ", good.Steps));
            check(Run(now, now, kept: false) is { Result.Ok: false, Steps.Count: 1 }, "without a copy of the one in use nothing is installed");
            check(Run(new(), new()) is { Result.Ok: false, Steps.Count: 0 }, "a device that isn't there");
            check(Run(old, old) is { Result.Ok: true, Steps.Count: 0 }, "already in use");
            check(Run(now, now, ok: false, error: "No.") is { Result: { Ok: false, Message: "Windows kept version 6.0.9743.1. No." } }, "Windows refusing is said as it is");
            check(!Run(now, now).Result.Ok, "Windows saying yes while the new driver is still there isn't a success");
            check(Run(now, now, reboot: true).Result is { Ok: true, Reboot: true }, "finishing after a restart");
            check(Run(now, new() { Dev("lan", Id, "6.0.9618.1", 10) }).Result is { Ok: false } bad && bad.Message.Contains("code 10"), "a device that doesn't start with it");
            check(Run(now, new() { Dev("lan", Id, "6.0.9618.1", 14) }).Result is { Ok: true, Reboot: true }, "a device that needs a restart");
        }
        finally { Directory.Delete(folder, true); }

        check(SavedDrivers.Explain(1223) == "It was cancelled." && SavedDrivers.Explain(unchecked((int)0xE000024B)).Contains("signature") && SavedDrivers.Explain(unchecked((int)0xE0000248)).Contains("policy"), "Windows' reasons");
        check(SavedDrivers.Explain(unchecked((int)0xE0000247)) is var why && why.Contains("0xE0000247") && !why.StartsWith("Unknown"), "a setup code without its text: " + SavedDrivers.Explain(unchecked((int)0xE0000247)));
        check(NativeLibrary.TryLoad("newdev.dll", out var dll) && NativeLibrary.TryGetExport(dll, "UpdateDriverForPlugAndPlayDevicesW", out _), "Windows' own driver installer isn't there");

        // every driver on this PC: what is read from its file must be what Windows says, and it must find its own device
        var pc = Real(PcDetect.Read).Devices;
        int read = 0, foundOwn = 0; var wrong = new List<string>();
        foreach (var g in pc.Where(d => Regex.IsMatch(d.InfName, @"^oem\d+\.inf$", RegexOptions.IgnoreCase)).GroupBy(d => d.InfName, StringComparer.OrdinalIgnoreCase))
        {
            var text = File.ReadAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF", g.Key));
            var (version, date, _) = SavedDrivers.Facts(text);
            read++;
            if (!g.Any(d => SavedDrivers.SameVersion(d.DriverVersion, version)) || date?.Date is { } day && g.All(d => Math.Abs((d.DriverDate!.Value.Date - day).TotalDays) > 1)) wrong.Add($"{g.Key}: {version} {date:yyyy-MM-dd}, Windows says {g.First().DriverVersion} {g.First().DriverDate:yyyy-MM-dd}");
            if (g.All(d => SavedDrivers.Find(text, d.InstanceId, pc) is { } own && own.Device.InstanceId == d.InstanceId)) foundOwn++; else wrong.Add($"{g.Key} doesn't find {g.First().Name}");
        }
        Console.WriteLine($"   here: {read} drivers read, {foundOwn} find their own device");
        foreach (var w in wrong) check(false, w);
    }

    public static void Apps(Action<bool, string> check)
    {
        foreach (var d in WinAppCatalog.All)
        {
            check(d.Store == null || Regex.IsMatch(d.Store, "^(9[A-Z0-9]{11}|XP[A-Z0-9]{12})$"), $"{d.Name}: {d.Store} isn't a Store ID");
            var vm = new WinAppVM(d) { Removed = true };
            check(vm.CanGetBack == (d.Tier != RemoveTier.Perm) && vm.CanGetBack == (RemovedApps.StoreLink(d) != null) && vm.CanGetBack == (RemovedApps.WebLink(d) != null), $"{d.Name}: the button and the link don't agree");
            check(!vm.CanSelect && !vm.HasWarning && !vm.ShowTick && !vm.ShowLock && vm.ShowTag == !vm.CanGetBack, $"{d.Name}: how a removed app looks");
        }
        var ids = WinAppCatalog.All.Where(d => d.Store != null).Select(d => d.Store).ToList();
        check(ids.Distinct().Count() == ids.Count, "two apps share a Store page");
        Console.WriteLine($"   {WinAppCatalog.All.Count(d => d.Tier != RemoveTier.Perm && d.Store != null)} open their own Store page, {WinAppCatalog.All.Count(d => d.Tier != RemoveTier.Perm && d.Store == null)} are searched for, {WinAppCatalog.All.Count(d => d.Tier == RemoveTier.Perm)} can't come back");
        WinAppDef App(string name) => WinAppCatalog.All.First(d => d.Name == name);
        check(RemovedApps.StoreLink(App("Calculator")) == "ms-windows-store://pdp/?ProductId=9WZDNCRFHVN5" && RemovedApps.StoreLink(App("Maps")) == null && RemovedApps.StoreLink(App("Sling TV")) == "ms-windows-store://search/?query=Sling%20TV", "where the Store opens");
        check(WinAppCatalog.LossOf(App("Maps")) == null && WinAppCatalog.LossOf(App("Remote Desktop")) != null, "what is lost with an app that can't come back");

        var gone = RemovedApps.Pick(WinAppCatalog.All, new[] { "*SlingTV*", "nobody knows this" }, new[] { "Microsoft.WindowsCalculator", "Microsoft.Paint", "Some.Other" }, d => d.Name == "Paint").Select(d => d.Name).ToList();
        check(gone.Order().SequenceEqual(new[] { "Calculator", "Sling TV" }), "removed: " + string.Join(", ", gone));
        RemovedApps.Note(new[] { "*SlingTV*" }); RemovedApps.Note(new[] { "*TikTok*" });
        var noted = JsonSerializer.Deserialize<Dictionary<string, DateTime>>(File.ReadAllText(Path.Combine(Log.Dir, "removed-apps.json")))!;
        check(noted.Count == 2, "what was removed is remembered");
        File.WriteAllText(Path.Combine(Log.Dir, "removed-apps.json"), "{ broken");
        check(RemovedApps.List() != null, "a damaged file doesn't stop the list");
        File.Delete(Path.Combine(Log.Dir, "removed-apps.json"));
        Console.WriteLine("   removed here: " + string.Join(", ", Real(() => { Caches.RefreshAppx(); return RemovedApps.List(); }).Select(d => d.Name)));
    }

    public static void History(Action<bool, string> check)
    {
        var file = Path.Combine(Log.Dir, "history.json");
        File.WriteAllText(file, $"[{{\"At\":\"{DateTime.Now.AddDays(-1):o}\",\"Kind\":\"change\",\"Title\":\"TrapShack turned on 3 settings\",\"Detail\":\"x\",\"Key\":null}}]");
        Journal.Add(Journal.Change, "TrapShack turned on 2 settings", "y", ids: new[] { "one", "two" });
        var all = Journal.Read();
        check(all.Count == 2 && all[0].Ids == null && all[1].Ids!.SequenceEqual(new[] { "one", "two" }), "lines from before still load, and new ones keep their settings");
        var past = HealthHistory.Own(all).ToList();
        check(past[0].Ids == null && past[1].Ids!.Count == 2 && HealthHistory.Arrange(past, DateTime.Now.AddDays(-30))[0].Ids!.Count == 2, "the history passes them on");
        File.Delete(file);

        PastSetting On(string id) => new(id, id, "On", true);
        PastSetting Off(string id) => new(id, id, "Off now", false);
        check(!new PastRowVM(past[0]).CanOpen && !new PastRowVM(past[0]).CanUndo, "an old line has nothing to open");
        var some = new PastRowVM(past[1], new() { On("one"), Off("two") });
        check(some is { CanOpen: true, CanUndo: true, Still: "1 of 2 can still be undone", UndoText: "Undo these" } && some.StillOn.SequenceEqual(new[] { "one" }), some.Still);
        check(new PastRowVM(past[1], new() { On("one"), On("two") }).Still == "All 2 are still on" && new PastRowVM(past[1], new() { On("one") }) is { Still: "Still on", UndoText: "Undo this" }, "when all are on");
        check(new PastRowVM(past[1], new() { Off("one") }) is { CanUndo: false, CanOpen: true }, "when none are left");
    }

    public static void Registry(Action<bool, string> check)
    {
        const string Path1 = @"Software\TrapShackDryRun\PutBack";
        const string Full = @"HKEY_CURRENT_USER\" + Path1;
        var cu = Microsoft.Win32.Registry.CurrentUser;
        string Dump()
        {
            using var k = cu.OpenSubKey(Path1);
            string Of(RegistryKey r) => string.Join(";", r.GetValueNames().Order().Select(n => $"{n}={r.GetValueKind(n)}:{r.GetValue(n, null, RegistryValueOptions.DoNotExpandEnvironmentNames) switch { byte[] b => Convert.ToHexString(b), string[] s => string.Join("|", s), var o => o }}"))
                + string.Concat(r.GetSubKeyNames().Order().Select(s => { using var c = r.OpenSubKey(s); return $"[{s}]({Of(c!)})"; }));
            return k == null ? "none" : Of(k);
        }
        var made = new List<string>();
        try
        {
            using (var k = cu.CreateSubKey(Path1))
            {
                k.SetValue("", "default"); k.SetValue("Num", 5); k.SetValue("Big", 5L, RegistryValueKind.QWord); k.SetValue("A \"quoted\" \\ name", "C:\\x \"y\""); k.SetValue("Exp", "%TEMP%\\é", RegistryValueKind.ExpandString);
                k.SetValue("Bin", new byte[] { 1, 2, 255 }); k.SetValue("Many", new[] { "a", "b" });
                using var s = k.CreateSubKey("Sub"); s.SetValue("In", 1);
            }
            var now = Dump();
            // an older backup: other values, one that wasn't there yet, a value and a key it removes, and a key it brings back
            var old = System.IO.Path.Combine(RegBackup.Folder, "2026-01-01 10-00-00 before applying.reg");
            Directory.CreateDirectory(RegBackup.Folder);
            File.WriteAllText(old, $"Windows Registry Editor Version 5.00\r\n\r\n; note\r\n\r\n[{Full}]\r\n@=\"was\"\r\n\"Num\"=dword:00000009\r\n\"Big\"=-\r\n\"A \\\"quoted\\\" \\\\ name\"=\"old\"\r\n\"Exp\"=-\r\n\"Bin\"=hex:07,\\\r\n  08\r\n\"Many\"=-\r\n\"New\"=\"n\"\r\n" +
                $"\r\n[{Full}\\Back]\r\n\"B\"=\"b\"\r\n\r\n[-{Full}\\Sub]\r\n", System.Text.Encoding.Unicode);
            made.Add(old);
            var touches = RegBackup.Touches(File.ReadAllText(old));
            check(touches.Count == 10 && touches.Contains((Full, "")) && touches.Contains((Full, "A \"quoted\" \\ name")) && touches.Contains((Full + @"\Back", "B")) && touches.Contains((Full + @"\Sub", null)), "what a backup touches: " + touches.Count);
            check(RegBackup.Count(old) == 10 && RegBackup.Count(old + "x") == 0, "how many values");

            var undo = Real(() => RegBackup.CreateBefore(old)); made.Add(undo);
            check(Dump() == now, "saving how things are changes nothing");
            var r = Real(() => RegBackup.Restore(old));
            check(r.Ok, r.Message);
            check(Dump() == "=String:was;A \"quoted\" \\ name=String:old;Bin=Binary:0708;New=String:n;Num=DWord:9[Back](B=String:b)", "after going back: " + Dump());
            r = Real(() => RegBackup.Restore(undo));
            check(r.Ok && Dump() == now, "and undoing that: " + Dump() + " instead of " + now);

            var listed = new RegBackupVM(RegBackup.List().First(b => b.Path == old), 10);
            check(listed is { Title: "Before settings were applied", CanRestore: true } && listed.Sub.Contains("10 registry values") && new RegBackupVM(new("", DateTime.Now, "x"), 0) is { CanRestore: false, Title: "Registry backup" }, "how a backup is listed");
            check(RegBackup.Title(System.IO.Path.GetFileNameWithoutExtension(undo)) == "Before a backup was put back" && RegBackup.Title("2026 PC Cleaner") == "Before the PC Cleaner ran" && RegBackup.Title("2026 " + RegBackup.UndoLabel) == "Before settings were undone" && RegBackup.Title("2026 before turning back on") == "Before settings were turned back on", "what each backup is called");

            // going back many times never pushes out the backups made before settings
            for (var i = 0; i < 24; i++) { var f = System.IO.Path.Combine(RegBackup.Folder, $"2026-02-{i + 1:00} 10-00-00 before going back.reg"); File.WriteAllText(f, "x"); made.Add(f); }
            made.Add(RegBackup.CreateBefore(old));
            // two in the same second: both stay
            string one = RegBackup.CreateBefore(old), two = RegBackup.CreateBefore(old); made.Add(one); made.Add(two);
            check(one != two && File.Exists(one) && File.Exists(two), "a second backup in the same second replaced the first");
            check(File.Exists(old) && RegBackup.List().Count(b => b.Name.EndsWith("before going back")) == 20, "the older backup is still there after pruning");
            var odd = System.IO.Path.Combine(RegBackup.Folder, "odd.reg"); File.WriteAllText(odd, "[HKEY_NOWHERE\\x]\r\n\"a\"=\"b\"\r\n"); made.Add(odd);
            var refused = false; try { RegBackup.CreateBefore(odd); } catch (NotSupportedException) { refused = true; }
            check(refused, "a backup that can't be saved first is refused");
        }
        finally
        {
            foreach (var f in made) try { File.Delete(f); } catch { }
            cu.DeleteSubKeyTree(Path1, false); try { cu.DeleteSubKey(@"Software\TrapShackDryRun", false); } catch { }
        }
    }

    [System.Runtime.InteropServices.DllImport("advapi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int RegSetValueExW(Microsoft.Win32.SafeHandles.SafeRegistryHandle key, string name, int reserved, int kind, byte[] data, int size);

    /// <summary>Every kind of value Windows can hold comes back exactly as it was, also the odd ones.</summary>
    public static void AnyKind(Action<bool, string> check)
    {
        if (RegUtil.DryRunRoot == null) { check(false, "the pretend registry is off, so this wasn't tried"); return; }
        const string path = @"Software\TrapShackDryRunKinds";
        using var cu = RegUtil.Base(RegistryHive.CurrentUser);
        using var k = cu.CreateSubKey(path, true);
        // name, kind as Windows numbers it, bytes
        foreach (var (what, kind, data) in new (string, int, byte[])[]
        {
            ("no kind", 0, new byte[] { 1, 2, 3 }), ("no kind, empty", 0, Array.Empty<byte>()), ("text", 1, "a\0b\0\0\0"u8.ToArray()), ("bytes", 3, new byte[] { 9 }), ("number", 4, new byte[] { 255, 255, 255, 255 }),
            ("number of 8 bytes", 4, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }), ("empty list", 7, new byte[] { 0, 0 }), ("list", 7, "a\0\0\0b\0\0\0\0\0"u8.ToArray()), ("long number", 11, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }),
        })
        {
            RegSetValueExW(k.Handle, "v", 0, kind, data, data.Length);
            object before = k.GetValue("v")!;
            var a = new RegistryAction(RegistryHive.CurrentUser, path, "v", 77);
            string? wrong = null;
            try
            {
                var saved = a.Capture();
                a.Apply(); a.Revert(saved);
                var after = k.GetValue("v");
                static string Text(object? o) => o switch { byte[] x => "bytes " + Convert.ToHexString(x), string[] x => $"list of {x.Length}: " + string.Join("|", x), _ => o?.GetType().Name + " " + o };
                if (Text(before) != Text(after)) wrong = Text(before) + " became " + Text(after);
                var key = new RegistryKeyAction(RegistryHive.CurrentUser, path + @"\sub", false);
                using (var sub = cu.CreateSubKey(path + @"\sub", true)) RegSetValueExW(sub.Handle, "v", 0, kind, data, data.Length);
                saved = key.Capture(); key.Apply(); key.Revert(saved);
                using (var sub = cu.OpenSubKey(path + @"\sub")) if (Text(before) != Text(sub?.GetValue("v"))) wrong = "in a removed key: " + Text(before) + " became " + Text(sub?.GetValue("v"));
                var t = new Tweak { Id = "t", Title = "t", Summary = "", Category = default }; t.Actions.Add(a); RegBackup.Build(new[] { t });
            }
            catch (Exception ex) { wrong = ex.GetType().Name + ": " + ex.Message; }
            check(wrong == null, $"undo of a value ({what}): {wrong}");
        }
        k.Dispose();
        cu.DeleteSubKeyTree(path, false);

        var now = new DateTime(2026, 6, 1, 12, 0, 0);
        check(Age.Over(now.AddYears(3), TimeSpan.FromHours(20), now) && Age.Over(now.AddDays(-1), TimeSpan.FromHours(20), now) && !Age.Over(now.AddHours(-1), TimeSpan.FromHours(20), now), "a moment that still lies ahead stops the daily check");
        check(Age.Past(now.AddYears(3), now) == DateTime.MinValue && Age.Past(now.AddDays(-1), now) == now.AddDays(-1), "a problem marked as solved in the future stays hidden");
    }

    /// <summary>Asks the real Windows instead of the pretend one. Only for reading, and for the pretend key above.</summary>
    static T Real<T>(Func<T> run)
    {
        var (shell, root) = (Shell.DryRunner, RegUtil.DryRunRoot);
        Shell.DryRunner = null; RegUtil.DryRunRoot = null;
        try { return run(); } finally { Shell.DryRunner = shell; RegUtil.DryRunRoot = root; }
    }
}
