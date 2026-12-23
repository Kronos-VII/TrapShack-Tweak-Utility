using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using TrapShack.Core;
using TrapShack.Tweaks;
using TrapShack.Ui;

namespace TrapShack.DryRun;

/// <summary>The latency settings against pretend screens, graphics drivers and network cards.</summary>
static class LatencyChecks
{
    sealed class Pretend : DeviceSwitch
    {
        public Dictionary<string, int> Now = new();
        public const int On = 1, Default = 0;
        public bool Refuses, Locked;
        public override Dictionary<string, int> Read() => new(Now);
        public override bool Wanted(string device, int value) => value == On;
        public override void SwitchOn()
        {
            if (Locked) throw new TweakException("locked");
            foreach (var k in Now.Keys.ToList()) { Now[k] = On; if (Refuses) throw new TweakException("refused"); }
        }
        public override void PutBack(Dictionary<string, int>? original)
        {
            if (Locked) throw new TweakException("locked");
            foreach (var k in Now.Keys.ToList()) if (original == null) Now[k] = Default; else if (original.TryGetValue(k, out var v)) Now[k] = v;
        }
    }

    static readonly (string Name, string Id)[] Parts =
    {
        ("screens", "gaming.refresh-rate"), ("nvidia", "gaming.nvidia-low-latency"), ("amd", "gaming.amd-anti-lag"), ("intel", "gaming.intel-low-latency"),
    };

    public static void Run(Action<bool, string> check, Action<string, Action> safely, Func<string, string, bool, SystemInfo> pc)
    {
        try
        {
            foreach (var (name, id) in Parts)
                safely(id, () =>
                {
                    Sandbox.Reset();
                    var gear = new Pretend { Now = { ["a"] = 0, ["b"] = 3 } };
                    Latency.DryRun = n => n == name ? gear : new Pretend();
                    var built = Catalog.Build();
                    var t = built.First(x => x.Id == id);
                    var engine = new TweakEngine();
                    foreach (var other in Parts.Where(p => p.Id != id))
                        check(!engine.IsAvailable(built.First(x => x.Id == other.Id)), $"{other.Id} is offered without its hardware");
                    check(engine.IsAvailable(t) && !engine.IsApplied(t), $"{id}: isn't offered, or reads as on when it is off");
                    engine.Apply(t);
                    check(engine.IsApplied(t) && gear.Now.Values.All(v => v == 1), $"{id}: not on after applying");
                    engine.Apply(t);
                    engine.Revert(t);
                    check(gear.Now["a"] == 0 && gear.Now["b"] == 3, $"{id}: undo didn't give each device its own original back");

                    // a driver that refuses every write: nothing changed, so nothing may stay behind and undo has nothing to do
                    gear.Locked = true;
                    try { engine.Apply(t); check(false, $"{id}: a refused change reads as applied"); } catch (TweakException) { }
                    check(!engine.HasBackup(t), $"{id}: a refused change leaves a backup behind");
                    engine.Revert(t);
                    gear.Locked = false;

                    gear.Now["a"] = 1; gear.Now["b"] = 1;
                    engine.Apply(t);
                    engine.Revert(t);
                    check(gear.Now.Values.All(v => v == 1), $"{id}: undo changed something that was on before TrapShack");

                    gear.Now["a"] = 0; gear.Now["b"] = 3; gear.Refuses = true;
                    try { engine.Apply(t); check(false, $"{id}: a refusal wasn't noticed"); } catch (TweakException) { }
                    check(gear.Now["a"] == 0 && gear.Now["b"] == 3 && !engine.HasBackup(t), $"{id}: left half-changed after a refusal");
                });

            Sandbox.Reset();
            Latency.DryRun = null;
            var all = Catalog.Build();
            foreach (var (_, id) in Parts) check(!new TweakEngine().IsAvailable(all.First(t => t.Id == id)), $"{id}: the tests reach real hardware");

            const string ryzen = "AMD Ryzen 7 7700X";
            Fit On(string id, string gpu, bool laptop = false) => Recommended.Judge(all.First(t => t.Id == id), pc(ryzen, gpu, laptop)).Fit;
            const string rtx = "NVIDIA GeForce RTX 5080", rx = "AMD Radeon RX 7800 XT", arc = "Intel(R) Arc(TM) B580";
            check(On("gaming.nvidia-low-latency", rtx) == Fit.Recommended && On("gaming.nvidia-low-latency", rx) == Fit.Unavailable && On("gaming.nvidia-low-latency", arc) == Fit.Unavailable, "NVIDIA low latency is offered on the wrong card");
            check(On("gaming.amd-anti-lag", rx) == Fit.Optional && On("gaming.amd-anti-lag", rtx) == Fit.Unavailable, "Anti-Lag is offered on the wrong card, or applied by a button");
            check(On("gaming.intel-low-latency", arc) == Fit.Optional && On("gaming.intel-low-latency", rtx) == Fit.Unavailable && On("gaming.intel-low-latency", rx) == Fit.Unavailable, "Intel low latency is offered on the wrong card, or applied by a button");
            check(On("gaming.refresh-rate", rtx) == Fit.Recommended && On("gaming.refresh-rate", rtx, true) == Fit.Optional, "the refresh rate is applied by a button on a laptop");
            check(On("gaming.interrupt-moderation", rtx) == Fit.Optional, "interrupt moderation is applied by a button");

            safely("network cards", () => Cards(check));

            var plain = pc(ryzen, rtx, false);
            foreach (var (id, set) in new (string, Action<SystemInfo, bool>)[] { ("browsers.edge-background", (s, on) => s.EdgeInstalled = on), ("browsers.chrome-background", (s, on) => s.ChromeInstalled = on) })
            {
                var t = all.First(x => x.Id == id);
                set(plain, false); check(Recommended.Judge(t, plain).Fit == Fit.Unavailable, $"{id} is offered without the browser");
                set(plain, true); check(Recommended.Judge(t, plain).Fit == Fit.Recommended, $"{id} isn't recommended with the browser");
            }
            var resume = all.First(x => x.Id == "debloat.no-resume-phone");
            plain.Build = 26100; check(Recommended.Judge(resume, plain).Fit == Fit.Recommended, "Resume isn't recommended on 24H2");
            plain.Build = 22631; check(Recommended.Judge(resume, plain).Fit == Fit.Unavailable, "Resume is offered on a Windows without it");
        }
        finally { Latency.DryRun = null; Sandbox.Reset(); }
    }

    const string Class = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}\";

    static void Cards(Action<bool, string> check)
    {
        void Card(string key, string id, int media, int kind, string? value, bool hasSetting)
        {
            using var b = RegUtil.Base(RegistryHive.LocalMachine);
            using var k = b.CreateSubKey(Class + key);
            k.SetValue("NetCfgInstanceId", id); k.SetValue("*IfType", media == 9 ? 71 : 6); k.SetValue("*PhysicalMediaType", media); k.SetValue("Characteristics", kind);
            if (value != null) k.SetValue("*InterruptModeration", value);
            if (!hasSetting) return;
            using var p = k.CreateSubKey(@"Ndi\Params\*InterruptModeration"); p.SetValue("default", "1");
            using var e = p.CreateSubKey("enum"); e.SetValue("0", "Disabled"); e.SetValue("1", "Enabled");
        }
        Sandbox.Reset();
        var engine = new TweakEngine();
        Card("0001", "wifi", 9, 0x84, "1", true);       // Wi-Fi
        Card("0002", "virtual", 14, 0x29, "1", true);   // virtual switch, VPN
        Card("0003", "plain", 14, 0x84, null, false);   // a driver without the setting
        var none = Catalog.Build().First(t => t.Id == "gaming.interrupt-moderation");
        check(!engine.IsAvailable(none), "interrupt moderation is offered for Wi-Fi, a virtual card or a driver without it");

        Card("0004", "wired", 14, 0x84, "1", true);
        Card("0005", "second", 14, 0x84, null, true);
        var t = Catalog.Build().First(x => x.Id == "gaming.interrupt-moderation");
        var before = Sandbox.Snapshot();
        check(engine.IsAvailable(t) && !engine.IsApplied(t), "interrupt moderation isn't offered for a wired card");
        engine.Apply(t);
        string? V(string key) => RegUtil.Read(RegistryHive.LocalMachine, Class + key, "*InterruptModeration") as string;
        check(engine.IsApplied(t) && V("0004") == "0" && V("0005") == "0" && V("0001") == "1" && V("0002") == "1" && V("0003") == null, "interrupt moderation changed the wrong card, or not the right one");
        engine.Revert(t);
        check(Sandbox.Difference(before, Sandbox.Snapshot()) is null, "interrupt moderation: undo isn't exact");
    }

    /// <summary>What this PC answers. Asks and tests only; nothing is saved to a driver, a screen or the registry.</summary>
    public static void Real()
    {
        Log.Dir = Directory.CreateTempSubdirectory("trapshack-latency-").FullName;
        foreach (var line in ScreenRefresh.Probe()) Console.WriteLine("screen:  " + line);
        Console.WriteLine("nvidia:  " + new NvidiaLowLatency().Probe());
        foreach (var (name, s) in new (string, DeviceSwitch)[] { ("screen", new ScreenRefresh()), ("nvidia", new NvidiaLowLatency()), ("amd", new AmdAntiLag()), ("intel", new IntelLowLatency()), ("network", new InterruptModeration()) })
        {
            var w = Stopwatch.StartNew();
            var a = s.Action("x");
            Console.WriteLine($"{name}: offered {a.IsApplicable()}, on {a.IsApplied()}, values {string.Join(",", s.Read().Values)}, {w.ElapsedMilliseconds} ms");
        }
    }
}
