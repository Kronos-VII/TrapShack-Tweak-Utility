using System.Xml.Linq;
using Microsoft.Win32;
using TrapShack.Core;
using TrapShack.Ui;
using TrapShack.Ui.Drivers;

namespace TrapShack.DryRun;

/// <summary>Startup apps' extra kinds, the longer temperature history, drive temperatures, the DNS speed test and the Drivers header.</summary>
static class UpgradeChecks
{
    public static void Startup(Action<bool, string> check)
    {
        check(StartupMore.StoreState(0) == (false, false) && StartupMore.StoreState(1) == (false, false) && StartupMore.StoreState(2) == (true, false)
              && StartupMore.StoreState(3) == (false, true) && StartupMore.StoreState(4) == (true, true), "a Store app's state is read wrong");
        check(StartupMore.StoreState(null) == null && StartupMore.StoreState(9) == null && StartupMore.StoreState("2") == null, "an unknown state should be left out");
        check(StartupMore.Family("SpotifyAB.SpotifyMusic_1.2.3.0_x64__zpdnekdrzrea0") == "SpotifyAB.SpotifyMusic_zpdnekdrzrea0", "family name");
        check(StartupMore.Family("App_1.0.0.0_neutral_split.scale-150_abc") == null && StartupMore.Family("nonsense") == null, "a resource part isn't an app");
        var doc = XDocument.Parse("<P xmlns:u='x'><u:StartupTask TaskId='One' Enabled='true' DisplayName='My app'/><u:StartupTask TaskId='Two' DisplayName='ms-resource:Name'/><u:StartupTask/></P>");
        check(StartupMore.StoreTasks(doc).SequenceEqual(new[] { ("One", "My app"), ("Two", "") }), "startup tasks out of a manifest");
        check(StartupMore.IsWindowsTask(@"\Microsoft\Windows\Defrag\ScheduledDefrag") && !StartupMore.IsWindowsTask(@"\MicrosoftEdgeUpdateTaskMachineCore") && !StartupMore.IsWindowsTask(@"\ASUS\Thing"), "Windows' own tasks");
        check(StartupMore.SetTask(@"\Microsoft\Windows\Defrag\ScheduledDefrag", false) != null, "Windows' own task could be switched");

        check(StartupMore.Sources("ms-resource:AppTitle", "A.B_1_x64__p").First() == "@{A.B_1_x64__p?ms-resource://A.B/Resources/AppTitle}", "where an app keeps its name");
        check(StartupMore.Sources("Plain name", "A.B_1_x64__p").Any() == false, "a plain name needs no looking up");
        check(StartupApps.IsGone(@"""C:\no such folder\x.exe"" -a") && !StartupApps.IsGone("notepad.exe") && !StartupApps.IsGone(Environment.SystemDirectory + @"\notepad.exe /x") && !StartupApps.IsGone(@"\\server\x.exe"), "a program that is gone");

        // a shortcut in the Startup folder: which program it starts, also when that program is gone
        var made = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "TrapShackDryRun " + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(made);
        try
        {
            string Link(string name, string target)
            {
                var file = System.IO.Path.Combine(made, name + ".lnk");
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
                dynamic link = shell.CreateShortcut(file);
                link.TargetPath = target;
                link.Save();
                return file;
            }
            var notepad = System.IO.Path.Combine(Environment.SystemDirectory, "notepad.exe");
            check(string.Equals(ShortcutTarget.Of(Link("here", notepad)), notepad, StringComparison.OrdinalIgnoreCase), "a shortcut's program isn't read");
            check(ShortcutTarget.Of(Link("gone", @"C:\no such folder\old.exe")) == @"C:\no such folder\old.exe", "a shortcut to a program that is gone isn't read");
            check(System.Threading.Tasks.Task.Run(() => ShortcutTarget.Of(System.IO.Path.Combine(made, "here.lnk"))).Result != null, "a shortcut isn't read in the background");
            System.IO.File.WriteAllText(System.IO.Path.Combine(made, "broken.lnk"), "not a shortcut");
            check(ShortcutTarget.Of(System.IO.Path.Combine(made, "broken.lnk")) == null && ShortcutTarget.Of(notepad) == null, "something that isn't a shortcut was read as one");
        }
        finally { System.IO.Directory.Delete(made, true); }

        // removing a leftover entry and putting it back, on a pretend key of our own
        const string own = @"Software\TrapShackDryRun\Leftover", ownRun = own + @"\Run", ownFlags = own + @"\Approved";
        try
        {
            StartupEntry Pretend(string command, bool leftover = true) => new() { Name = "Old thing", Command = command, ApprovedName = "Old", ApprovedSub = ownFlags, RunKey = ownRun, Saveable = true, Leftover = leftover };
            object? Get(string key) { using var k = Registry.CurrentUser.OpenSubKey(key); return k?.GetValue("Old", null, RegistryValueOptions.DoNotExpandEnvironmentNames); }
            const string gone = @"""%SystemDrive%\no such folder\old.exe"" -tray";
            var flag = new byte[] { 3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 };
            using (var k = Registry.CurrentUser.CreateSubKey(ownRun)) k.SetValue("Old", gone, RegistryValueKind.ExpandString);
            using (var k = Registry.CurrentUser.CreateSubKey(ownFlags)) k.SetValue("Old", flag, RegistryValueKind.Binary);
            check(StartupRemoval.Remove(Pretend(gone, false)) != null && Get(ownRun) != null, "an entry that isn't a leftover was removed");
            check(StartupRemoval.Remove(Pretend(gone)) == null && Get(ownRun) == null && Get(ownFlags) == null, "removing a leftover entry");
            var saved = StartupRemoval.All().Single(r => r.Name == "Old thing");
            using (var k = Registry.CurrentUser.CreateSubKey(ownRun)) k.SetValue("Old", "newer.exe");
            check(StartupRemoval.PutBack(saved) != null && (string?)Get(ownRun) == "newer.exe" && StartupRemoval.All().Count == 1, "putting back wrote over a newer entry");
            using (var k = Registry.CurrentUser.CreateSubKey(ownRun)) k.DeleteValue("Old");
            check(StartupRemoval.PutBack(saved) == null && StartupRemoval.All().Count == 0, "putting it back");
            using (var k = Registry.CurrentUser.OpenSubKey(ownRun)) check((string?)Get(ownRun) == gone && k!.GetValueKind("Old") == RegistryValueKind.ExpandString, "the entry came back different");
            check(Get(ownFlags) is byte[] now && now.SequenceEqual(flag), "its on/off switch came back different");
            check(StartupRemoval.PutBack(saved) != null, "one entry was put back twice");
            // the program came back in the meantime
            using (var k = Registry.CurrentUser.CreateSubKey(ownRun)) k.SetValue("Old", Environment.SystemDirectory + @"\notepad.exe");
            check(StartupRemoval.Remove(Pretend(gone)) != null && Get(ownRun) != null, "an entry whose program exists was removed");
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(own, false); try { Registry.CurrentUser.DeleteSubKey(@"Software\TrapShackDryRun", false); } catch { } }
        check(StartupMore.CopyTask(@"\Microsoft\Windows\Defrag\ScheduledDefrag") == null, "Windows' own task could be removed");

        // the switch itself, on a pretend app of our own
        const string pretend = @"Software\TrapShackDryRun\PretendStartup";
        try
        {
            void Put(int state) { using var k = Registry.CurrentUser.CreateSubKey(pretend); k.SetValue("State", state, RegistryValueKind.DWord); }
            int Is() { using var k = Registry.CurrentUser.OpenSubKey(pretend); return (int)k!.GetValue("State")!; }
            Put(2);
            check(StartupMore.SetStore(pretend, false) == null && Is() == 1, "switching a Store app off");
            check(StartupMore.SetStore(pretend, true) == null && Is() == 2, "switching it back on");
            Put(0);
            check(StartupMore.SetStore(pretend, false) == null && Is() == 0, "one that is already off should be left as it was");
            Put(4);
            check(StartupMore.SetStore(pretend, false) != null && Is() == 4, "one your organisation set must stay");
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(pretend, false); try { Registry.CurrentUser.DeleteSubKey(@"Software\TrapShackDryRun", false); } catch { } }
        check(StartupMore.SetStore(pretend, true) != null, "an app that is gone can't be switched on");

        var list = StartupApps.Read();
        Console.WriteLine($"   here: {list.Count(e => e.Kind == StartupKind.Program)} programs, {list.Count(e => e.Kind == StartupKind.Store)} Store, {list.Count(e => e.Kind == StartupKind.Task)} scheduled, {list.Count(e => e.Enabled)} on");
        foreach (var e in list) Console.WriteLine($"     {(e.Enabled ? "on " : "off")} {e.Name}  |  {e.Publisher}  |  {e.Where}  |  icon {(e.FilePath == null ? "none" : System.IO.Path.GetFileName(e.FilePath))}");
        check(list.All(e => e.Name.Trim().Length > 0 && e.Where.Length > 0), "an entry has no name");
        check(list.Where(e => e.Kind == StartupKind.Task).All(e => !StartupMore.IsWindowsTask(e.ApprovedName)), "a task of Windows itself is listed");
        check(list.Select(e => (e.Kind, e.ApprovedRoot.Name, e.ApprovedSub, e.ApprovedName)).Distinct().Count() == list.Count, "an entry is listed twice");
    }

    public static void Temperatures(Action<bool, string> check)
    {
        var hot = new ReadingHistory(true);
        var load = new ReadingHistory(false);
        for (var t = 0; t <= 5000; t++) { hot.Add(t, t == 2003 ? 91 : 50); load.Add(t, t % 2 == 0 ? 20 : 40); }
        check(hot.For(60).Count is > 60 and < 90, $"the minute keeps {hot.For(60).Count} readings");
        var hour = hot.For(3600);
        check(hour.Count is > 355 and < 385 && hour[0].At is > 1290 and < 1320, $"the hour keeps {hour.Count} points from {hour[0].At}");
        check(hour.Any(p => p.Value == 91), "a short hot moment is lost from the hour");
        check(hour.Zip(hour.Skip(1)).All(p => p.Second.At > p.First.At && p.Second.At - p.First.At <= 10), "the hour isn't in order or has holes");
        check(load.For(600).SkipLast(12).All(p => Math.Abs(p.Value - 30) < 0.01), "load should be the average");
        var gap = new ReadingHistory(true);
        gap.Add(0, 40); gap.Add(5, null); gap.Add(500, 45);
        check(gap.For(3600).Count == 2 && gap.For(60).Count == 1, "missing readings must stay missing");
        var part = new MonitorDeviceVM("cpu", "Processor", "", "cpu", true, default);
        part.Update(1, 60, 50, "60 °C", "ok", new()); part.ShowNow(false);
        check(part.Now == "60 °C" && part.Gauge == 0.5, $"a reading of 60 shows {part.Now}, bar {part.Gauge}");
        part.Update(2, null, 50, "– °C", "none", new()); part.ShowNow(false);
        check(part.Now == "—" && part.Gauge == 0 && part.Peak == "Peak 60 °C", $"a lost reading still shows {part.Now}, bar {part.Gauge}");

        var answer = new byte[40];
        BitConverter.GetBytes((short)95).CopyTo(answer, 8); BitConverter.GetBytes((short)82).CopyTo(answer, 10); answer[12] = 1; BitConverter.GetBytes((short)47).CopyTo(answer, 26);
        check(DriveTemps.Parse(answer, 40) == (47, 82), "a drive's temperature is read wrong");
        check(DriveTemps.Parse(answer, 20) == null, "a short answer should be left out");
        BitConverter.GetBytes((short)-32768).CopyTo(answer, 26);
        check(DriveTemps.Parse(answer, 40) == null, "no reading should be left out");
        answer[12] = 0;
        check(DriveTemps.Parse(answer, 40) == null, "a drive without sensors should be left out");
        check(DriveTemps.HotFor(false, 82) == 82 && DriveTemps.HotFor(false, 0) == 70 && DriveTemps.HotFor(true, -1) == 55, "hot limits");
        DriveTemps.Watched = true;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var drives = DriveTemps.Read();
        Console.WriteLine($"   here ({clock.ElapsedMilliseconds} ms): " + (drives.Count == 0 ? "no drive reports a temperature" : string.Join(", ", drives.Select(d => $"{d.Letters} {d.Name} {d.Celsius} °C (hot from {d.Hot})"))));
        DriveTemps.Watched = false;
    }

    /// <summary>An NVMe drive that only tells its temperature in its health log.</summary>
    public static void HealthLog(Action<bool, string> check)
    {
        byte[] Log(int kelvin) { var b = new byte[560]; BitConverter.GetBytes((ushort)kelvin).CopyTo(b, 49); return b; }
        check(DriveTemps.ParseHealth(Log(306), 560) == 33 && DriveTemps.ParseHealth(Log(0), 560) == null && DriveTemps.ParseHealth(Log(273), 560) == null
              && DriveTemps.ParseHealth(Log(500), 560) == null && DriveTemps.ParseHealth(Log(306), 48) == null, "the health log is read wrong");
    }

    public static void Dns(Action<bool, string> check)
    {
        check(DnsSpeed.First("192.168.1.1 8.8.8.8") == "192.168.1.1" && DnsSpeed.First("1.1.1.1,1.0.0.1") == "1.1.1.1" && DnsSpeed.First("") == null && DnsSpeed.First(null) == null && DnsSpeed.First("2606:4700::1111") == null, "the first server of a list");
        check(DnsSpeed.ToolInUse(new(null, "192.168.1.1")) == "dns-auto" && DnsSpeed.ToolInUse(new("8.8.4.4", "192.168.1.1")) == "dns-google" && DnsSpeed.ToolInUse(new("192.168.1.9", null)) == DnsSpeed.Custom, "which server is in use");
        var q = DnsSpeed.Question("a.bc", 0x1234);
        check(q.SequenceEqual(new byte[] { 0x12, 0x34, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0, 1, 97, 2, 98, 99, 0, 0, 1, 0, 1 }), "the question");
        byte[] good = { 0x12, 0x34, 0x81, 0x80, 0, 1, 0, 1, 0, 0, 0, 0 };
        check(DnsSpeed.Answers(good, q), "a good answer");
        foreach (var (at, value) in new[] { (0, 9), (2, 1), (3, 0x83), (7, 0) })
        {
            var bad = good.ToArray(); bad[at] = (byte)value;
            check(!DnsSpeed.Answers(bad, q), $"a wrong answer counted (byte {at})");
        }
        check(DnsSpeed.Middle(new() { 9, 1, 5 }) == 5 && DnsSpeed.Middle(new() { 1, 3 }) == 2, "the middle value");
        var t = new Dictionary<string, double?> { ["dns-cloudflare"] = 8, ["dns-google"] = 14, ["dns-quad9"] = null, ["dns-auto"] = 23 };
        check(DnsSpeed.Verdict(t, "dns-auto", null).StartsWith("Cloudflare answers fastest: 8 ms, against 23 ms now."), "verdict: faster");
        t["dns-auto"] = 10;
        check(DnsSpeed.Verdict(t, "dns-auto", null).StartsWith("What you use now is about as fast"), "verdict: a tie is no reason to switch");
        check(DnsSpeed.Verdict(t, DnsSpeed.Custom, 40).Contains("against 40 ms now"), "verdict: a server of your own");
        check(DnsSpeed.Verdict(new Dictionary<string, double?> { ["dns-auto"] = null }, "dns-auto", null).StartsWith("No server answered"), "verdict: offline");
        foreach (var s in DnsSpeed.Servers) check(UtilityCatalog.Tools.Any(u => u.Id == s.Tool && u.Steps[0].Args.Contains(s.Server)), $"{s.Tool} doesn't set {s.Server}");

        var now = DnsSpeed.Now();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var times = Task.Run(() => DnsSpeed.MeasureAsync(DnsSpeed.Servers.Select(s => s.Server).Concat(new[] { now.Network, now.Set }.OfType<string>()).Append("192.0.2.1"))).Result;
        Console.WriteLine($"   here ({clock.Elapsed.TotalSeconds:0.0} s, in use: {DnsSpeed.ToolInUse(now)}): " + string.Join(", ", times.Select((x, i) => $"{(DnsSpeed.Servers.Any(s => s.Server == x.Key) ? x.Key : "server " + (i + 1))} {(x.Value is { } ms ? $"{ms:0.0} ms" : "no answer")}")));
        check(times["192.0.2.1"] == null, "a server that doesn't exist answered");
        check(clock.Elapsed.TotalSeconds < 25, "the DNS test takes too long");
    }

    public static void Drivers(Action<bool, string> check)
    {
        var pc = DriversPage.FromSystem(SystemInfo.Detect());
        Console.WriteLine($"   here: {pc.PcName} | {pc.Cpu} | {string.Join(" + ", pc.Gpus)} | {pc.Windows} | {pc.WindowsBuild}");
        check(pc.PcName.Length > 0 && pc.Cpu.Length > 0 && pc.Windows.StartsWith("Windows"), "the PC's parts are blank");
    }
}
