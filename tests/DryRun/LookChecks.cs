using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using TrapShack.Core;
using TrapShack.Core.Drivers;
using TrapShack.Core.Gear;
using TrapShack.Tweaks;
using TrapShack.Ui;
using TrapShack.Ui.Gear;

namespace TrapShack.DryRun;

/// <summary>The repair window, finding your way in long lists, and the short lines on the check pages.</summary>
static class LookChecks
{
    public static void GroundsAndCard(Action<bool, string> check)
    {
        var red = System.Windows.Media.Color.FromRgb(0xE5, 0x09, 0x20);
        System.Windows.Media.Color Grey(int v) => System.Windows.Media.Color.FromRgb((byte)v, (byte)v, (byte)v);
        for (var v = 0; v < 256; v++) check(Grounds.Shade(Grey(v), Grounds.NearBlack, red) == Grey(v), $"near black changes grey {v}");
        foreach (var (key, name, word) in Grounds.All)
        {
            check(Grounds.Known(key) == key && name.Length > 0 && word.Length > 0, $"background \"{key}\"");
            // a card never sinks into the page or changes places with another
            for (var v = 1; v <= 0x60; v++) check(Grounds.Shade(Grey(v), key, red).G >= Grounds.Shade(Grey(v - 1), key, red).G, $"{key}: grey {v} is darker than {v - 1}");
            check(Grounds.Shade(Grey(0x0F), key, red).G > Grounds.Shade(Grey(0x08), key, red).G + 5, $"{key}: a card can't be told from the page");
            foreach (var v in new[] { 0x85, 0xA4, 0xF5 }) check(Grounds.Shade(Grey(v), key, red) == Grey(v), $"{key} changes text");
            check(Grounds.Shade(red, key, red) == red, $"{key} changes the accent");
        }
        check(Grounds.Shade(Grey(8), Grounds.Black, red) == Grey(0), "pure black isn't black");
        check(Grounds.Known(null) == "" && Grounds.Known("purple") == "", "an unknown background is kept");
        check(System.Text.Json.JsonSerializer.Deserialize<Settings>("{}")!.Background == "", "older settings don't open near black");

        foreach (var (full, want) in new[]
        {
            ("AMD Ryzen 7 9800X3D 8-Core Processor", "AMD Ryzen 7 9800X3D"), ("13th Gen Intel(R) Core(TM) i7-13700K", "13th Gen Intel Core i7-13700K"), ("Intel(R) Core(TM) i5-8400 CPU @ 2.80GHz", "Intel Core i5-8400"),
            ("AMD Ryzen 7 7840HS w/ Radeon 780M Graphics", "AMD Ryzen 7 7840HS"), ("AMD Ryzen Threadripper 3990X 64-Core Processor", "AMD Ryzen Threadripper 3990X"), ("NVIDIA GeForce RTX 5080", "NVIDIA GeForce RTX 5080"),
            ("AMD Radeon(TM) Graphics", "AMD Radeon Graphics"), ("Intel(R) Core(TM) Ultra 7 265K", "Intel Core Ultra 7 265K"), ("", ""),
        }) check(PcCardFacts.ShortName(full) == want, $"\"{full}\" is shortened to \"{PcCardFacts.ShortName(full)}\"");

        // everything that must stay off the picture is in here
        var info = new List<InfoSection>
        {
            new("Operating system", "", new() { new("Domain", "SECRET") }, "Windows"), new("Processor", "", new() { new("Cores", "8 cores, 16 threads") }, "AMD Ryzen 7 9800X3D 8-Core Processor"),
            new("Graphics 1", "", new() { new("VRAM", $"{15.9:0.#} GB") }, "NVIDIA GeForce RTX 5080"), new("Graphics 2", "", new(), "AMD Radeon(TM) Graphics"),
            new("Screens", "", new() { new("Screen 1", "Side\n1920 × 1080 at 60 Hz"), new("Screen 2", "Main\n2560 × 1440 at 240 Hz, main screen") }), new("Memory", "", new() { new("Modules", "2 × 16 GB"), new("Part number", "SECRET") }),
            new("Motherboard", "", new() { new("Maker", "Gigabyte Technology Co., Ltd."), new("BIOS", "F13") }, "X870E"),
            new("Storage", "", Enumerable.Range(1, 6).Select(i => new InfoRow($"Drive {i}", $"Disk {i}\n1 TB SSD, NVMe, Healthy") { Full = 0.5, FullText = "SECRET" }).ToList(), "6 drives, 6 TB in total"),
            new("Network", "", new() { new("IPv4", "SECRET") }, "SECRET"), new("Security", "", new() { new("TPM", "SECRET") }, "SECRET"),
        };
        var facts = PcCardFacts.From(info, Program.Pc());
        var all = string.Join("|", facts.Select(f => f.Title + "|" + f.Name + "|" + string.Join("|", f.Lines)));
        check(!all.Contains("SECRET") && !all.Contains(Environment.MachineName, StringComparison.OrdinalIgnoreCase), "the PC card shows something private: " + all);
        check(facts.Select(f => f.Title).SequenceEqual(new[] { "Processor", "Graphics", "Memory", "Storage", "Screens", "Motherboard" }), "the PC card's boxes: " + all);
        check(facts.All(f => f.Lines.Count <= 3) && all.Contains("and 4 more") && all.Contains("|Main|2560") && all.Contains("Also AMD Radeon Graphics") && all.Contains("Gigabyte Technology|"), "the PC card's lines: " + all);
        check(all.Contains("|16 GB of video memory") && all.Contains("|Disk 1, 1 TB SSD"), "sizes on the PC card: " + all);
        info[7] = new("Storage", "", new() { new("Drive 1", "Samsung SSD 9100 PRO 1TB\n1 TB SSD, NVMe"), new("Drive 2", "Disk 11TB\n1 TB SSD, NVMe") }, "2 drives, 2 TB in total");
        check(PcCardFacts.From(info, Program.Pc()).First(f => f.Title == "Storage").Lines.SequenceEqual(new[] { "Samsung SSD 9100 PRO 1TB, SSD", "Disk 11TB, 1 TB SSD" }), "a drive's size is said twice, or left out");
        check(PcCardFacts.From(new() { new("This PC", "", new(), "") }, Program.Pc()).Count == 0, "the short version makes boxes");
    }

    public static void Words(Action<bool, string> check, List<Tweak> all)
    {
        // percentages as Windows' tools print them
        foreach (var (line, want) in new (string, double?)[] { ("[====   62.3%   ]", 62), ("Verification 45% complete.", 45), ("Stage: 44%; Total: 22%; ETA: 0:01", 22), ("[==100.0%==]", 100), ("no figure here", null), ("450% scale", null), ("50 %", 50) })
            check(RunWindow.ReadPercent(line) == want, $"\"{line}\" is read as {RunWindow.ReadPercent(line)}");
        check(UtilitiesPage.Named("Run Full system repair, then restart.")?.Id == "repair-system" && UtilitiesPage.Named("Restart the PC.") == null, "a tool named in a sentence isn't found");
        check(UtilitiesPage.Named("Run Full system repair.", "repair-system") == null, "a tool offers itself as its own fix");

        // every warning says what it costs, on every kind of PC
        var pcs = new[] { Program.Pc(), Program.Pc("Intel(R) Core(TM) i7-13700H", "Intel(R) UHD Graphics", true, 8), Program.Pc("Intel(R) Core(TM) i5-8400", "AMD Radeon RX 580", false, 8, false, 19045) };
        foreach (var t in all)
            foreach (var pc in pcs)
                if (Recommended.Judge(t, pc) is { Fit: Fit.Caution } v)
                {
                    var word = CautionWord.For(v.Note);
                    check(word != "Caution" && word.Length <= 22, $"{t.Id}: its warning is only called \"{word}\": {v.Note}");
                }

        // every setting on Debloat is under the heading it should be: heading, first and last setting
        foreach (var (list, parts) in new[]
        {
            (Catalog.DebloatSafe, new[]
            {
                ("Start here", "extra.restore-point", "extra.restore-point"), ("Tracking, ads & suggestions", "extra.telemetry", "extra.no-windows-consumer-features"), ("Windows AI", "ai.copilot", "ai.hide-settings-page"),
                ("Search, Start & taskbar", "debloat.no-bing-copilot-windows-search", "essential.end-task"), ("File Explorer", "custom.file-ext", "advanced.hide-gallery"), ("Browsers", "browsers.edge-debloat", "browsers.brave-debloat"),
                ("Speed, network & updates", "extra.services", "extra.stop-device-companion-apps-installing"), ("One-time clean-ups", "extra.delete-temp", "extra.disk-cleanup"),
            }),
            (Catalog.DebloatAdvanced, new[]
            {
                ("How Windows works", "essential.hibernation", "clean.reserved-storage"), ("Gaming", "gaming.ultimate-power", "debloat.no-game-bar-pop-ups"), ("Removes apps", "debloat.onedrive", "ai.recall-feature"),
                ("Turns features off", "extra.location", "clean.store-search"), ("Other makers' software", "clean.razer-block", "clean.adobe-block"), ("Network", "advanced.teredo", "advanced.disable-ipv6"),
                ("For a few people", "extra.no-warnings-unsigned-remote-desktop-files", "advanced.utc-clock"),
            }),
        })
            check(string.Join("|", list.GroupBy(Catalog.DebloatHeading).Select(g => (g.Key, g.First(), g.Last()))) == string.Join("|", parts), "Debloat's headings are " + string.Join(", ", list.GroupBy(Catalog.DebloatHeading).Select(g => (g.Key, g.First(), g.Last()))));

        // Debloat's headings are in the order of its lists, each in one piece
        foreach (var list in new[] { Catalog.DebloatSafe, Catalog.DebloatAdvanced })
        {
            var heads = list.Select(Catalog.DebloatHeading).ToList();
            var runs = heads.Where((h, i) => i == 0 || heads[i - 1] != h).ToList();
            check(runs.Distinct().Count() == runs.Count && runs.Count > 3 && !runs.Contains("More"), "a Debloat heading comes twice: " + string.Join(", ", runs));
        }
        check(!Catalog.DebloatSafe.Select(Catalog.DebloatHeading).Intersect(Catalog.DebloatAdvanced.Select(Catalog.DebloatHeading)).Any(), "Safe and Advanced share a heading");

        // the Notifications page isn't one bell after another
        var bells = all.Where(t => PageDefs.KeyOf(t) == "notifications").Select(TweakGlyph.For).ToList();
        check(bells.Count > 8 && bells.Distinct().Count() >= bells.Count - 2, $"only {bells.Distinct().Count()} icons for {bells.Count} notification settings");

        // one line, and nothing lost or said twice
        foreach (var f in new[]
        {
            Found.Problem("A", "This usually points at the driver. Last: 23 Dec, 8:59 PM.", "Update it."), Found.Note("B", null, "Restart the PC. Then look again."), Found.Note("C", "One sentence only"),
            Found.Good("D"), Found.Note("E", "Version 10.0.2 is old. Get 11."), Found.Problem("F", "Error 0x80070005. Tried 3 times.", null),
        })
        {
            var whole = string.Join(" ", new[] { f.Detail, f.Fix }.Where(x => !string.IsNullOrEmpty(x)));
            var shown = string.Join(" ", new[] { f.Line, f.Rest, f.Steps }.Where(x => x.Length > 0));
            check(whole == shown, $"\"{whole}\" became \"{shown}\"");
        }
        check(Found.Note("E", "Version 10.0.2 is old. Get 11.").Line == "Version 10.0.2 is old.", "a version number ends the line");

        // temperatures in one line
        var cool = MonitorPage.SayHeat(new() { ("Processor", "ok", 50), ("Drives", "ok", 61) }, true);
        check(cool.Title == "Everything is cool" && cool.Line.Contains("Drives, 61"), $"cool reads as {cool}");
        check(MonitorPage.SayHeat(new() { ("Graphics", "ok", 42) }, false).Title != "Everything is cool", "it says everything is cool without a reading of the processor");
        check(MonitorPage.SayHeat(new() { ("Processor", "hot", 91), ("Graphics", "warm", 70) }, true).Title == "Processor is hot", "a hot processor isn't named");
        check(MonitorPage.SayHeat(new() { ("Drives", "warm", 70) }, true).Title == "Drives are warm" && MonitorPage.SayHeat(new(), true).Title.StartsWith("No temp"), "warm drives, or no sensors, read wrong");

        // gear: an outcome only when there is one
        var fast = Enumerable.Repeat(1000.0, 40).ToList();
        check(GearPage.MouseWord(fast, 0) == "1000 Hz" && GearPage.MouseWord(fast, 1) == "Clicks double", "a good mouse, or a worn one, reads wrong");
        check(GearPage.MouseWord(fast.Take(20).ToList(), 0) == null && GearPage.MouseWord(new(), 0) == null, "a mouse that was hardly moved gets a verdict");
        check(GearPage.MouseWord(Enumerable.Range(0, 60).Select(i => i % 10 == 0 ? 1000.0 : 250.0).ToList(), 0) == null, "a mouse that was moved slowly gets a wrong rate");
        check(GearPage.DriftWord(new(0.03, 0.02), true) == "No drift" && GearPage.DriftWord(new(0.03, 0.3), true) == "Drifts" && GearPage.DriftWord(null, true) == null && GearPage.DriftWord(new(0.03, null), true) == null, "stick drift reads wrong");
        check(GearPage.MicWord(null, 0.6) == "Mic works" && GearPage.MicWord(null, 0) == "Mic is silent" && GearPage.MicWord("x", 0.6) == "Mic not working", "the microphone reads wrong");

        // the outcome of tools and tests survives a restart of the app, and an older settings file still opens
        var s = new Settings();
        s.ToolRuns["sfc"] = new(new DateTime(2026, 1, 2, 3, 4, 5), "Worked"); s.GearRuns["mouse"] = new(new DateTime(2026, 1, 2), "1000 Hz");
        var back = System.Text.Json.JsonSerializer.Deserialize<Settings>(System.Text.Json.JsonSerializer.Serialize(s))!;
        check(back.ToolRuns["sfc"] == s.ToolRuns["sfc"] && back.GearRuns["mouse"].How == "1000 Hz", "the last runs aren't kept");
        check(System.Text.Json.JsonSerializer.Deserialize<Settings>("{}") is { ToolRuns.Count: 0, GearRuns.Count: 0 }, "an older settings file has no list of runs");

        // the drivers shown while the first scan runs
        DeviceInfo D(string name, string cls, string version = "1.0", string by = "X") => new() { Name = name, Class = cls, DriverVersion = version, DriverProvider = by };
        var use = DriverScanner.InUse(new PcProfile { Devices = { D("Mouse", "hidclass"), D("Wi-Fi", "net"), D("Card", "display"), D("Card", "display"), D("No driver", "net", ""), D("Generic", "net", "1", "Microsoft") } });
        check(string.Join(",", use.Select(d => d.Name)) == "Card,Wi-Fi,Generic", "drivers in use: " + string.Join(",", use.Select(d => d.Name)));

        check(PlaceSearch.Part(PlaceSearch.WinApps) == PlaceSearch.AppsPart && PlaceSearch.Part(PlaceSearch.Troubles) == PlaceSearch.ToolsPart && PlaceSearch.Part(PlaceSearch.Pages) == PlaceSearch.Pages, "a search result is under the wrong kind");
    }

    /// <summary>The labels, icons and advice on the rows, the grouped problems, and what is known about an app update.</summary>
    public static void Rows(Action<bool, string> check, List<Tweak> all)
    {
        // "Recommended" and the restart words only where there is something left to do
        foreach (var t in all.Take(400))
        {
            var vm = new TweakVM(t, new Verdict(Fit.Recommended, ""));
            vm.SetOn(true);
            check(vm.Label != "Recommended" && !vm.AlsoRestart, $"{t.Id} is on and still says {vm.Label}");
            var after = t.RestartRequired ? "Needs a restart" : t.SignOutRequired ? "Sign out required" : "";
            var quiet = vm.LabelKind != "warn" && vm.FitKind != nameof(Fit.Unavailable);
            check(!quiet || after == "" || vm.Label == after, $"{t.Id} is on and says {vm.Label} instead of {after}");
            var off = new TweakVM(t, new Verdict(Fit.Recommended, ""));
            check(off.Label == "Recommended" && off.AlsoRestart == (after != "") && (after == "" || off.AlsoTip != ""), $"{t.Id} is off and recommended, and says {off.Label}{(off.AlsoRestart ? " with" : " without")} the restart mark");
        }

        // every icon belongs to a setting that exists, and Windows 10 and 11 both have it
        var names = all.Select(t => t.ChoiceGroup ?? t.Title).ToHashSet();
        var lost = TweakGlyph.Own.Keys.Where(k => !names.Contains(k)).ToList();
        check(lost.Count == 0, "icons for settings that don't exist: " + string.Join(", ", lost));
        System.Windows.Media.GlyphTypeface? Face(string family) => new System.Windows.Media.Typeface(family).TryGetGlyphTypeface(out var f) ? f : null;
        var fonts = new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" }.Select(Face).ToList();
        check(fonts.All(f => f != null), "an icon font isn't on this PC, so the icons can't be checked");
        foreach (var g in TweakGlyph.Own.Values.Distinct().Where(g => !SectionIcon.Draws(g)))
            check(g.Length == 1 && fonts.All(f => f!.CharacterToGlyphMap.ContainsKey(g[0])), $"icon {(int)g[0]:X} isn't in both icon fonts");
        foreach (var page in all.Where(t => PageDefs.KeyOf(t) != null).GroupBy(PageDefs.KeyOf))
        {
            var most = page.Select(t => (Name: t.ChoiceGroup ?? t.Title, Icon: TweakGlyph.For(t))).Distinct().GroupBy(x => x.Icon).OrderByDescending(g => g.Count()).First();
            check(most.Count() <= 5, $"{page.Key}: {most.Count()} settings share an icon ({string.Join(", ", most.Select(x => x.Name))})");
        }

        // Debloat apps: a reason instead of "Read first"
        foreach (var d in WinAppCatalog.All.Where(d => WinAppCatalog.WarningFor(d) != null && d.Tier is RemoveTier.Ok or RemoveTier.Optional))
            if (WinAppCatalog.WarningFor(d) != null) check(WinAppCatalog.ReasonFor(d) is { Length: > 3 and <= 24 } r && r != "Read first", $"{d.Name}: its reason is \"{WinAppCatalog.ReasonFor(d)}\"");

        // startup: only where it is certain
        string Say(string name, string command, string by = "") => StartupPage.AdviceFor(new StartupVM(new StartupEntry { Name = name, Command = command, Publisher = by, Enabled = true }));
        check(Say("Steam", @"""C:\Program Files (x86)\Steam\steam.exe"" -silent") == StartupPage.Safe && Say("Spotify", @"C:\Users\a\AppData\Roaming\Spotify\Spotify.exe --autostart") == StartupPage.Safe, "Steam or Spotify isn't called safe");
        check(Say("SecurityHealth", @"%windir%\system32\SecurityHealthSystray.exe") == StartupPage.Keep && Say("RtkAudUService", @"C:\Windows\System32\RtkAudUService64.exe") == StartupPage.Keep, "Windows Security or the sound driver isn't to be kept");
        check(Say("OneDrive", @"C:\Users\a\AppData\Local\Microsoft\OneDrive\OneDrive.exe") == "" && Say("Something", @"C:\Tools\something.exe") == "" && Say("Mine", @"C:\Users\steam\mine.exe") == "", "it gives advice it can't be sure of");
        check(new StartupVM(new StartupEntry { Name = "Steam", Command = @"C:\Steam\steam.exe", Enabled = false }).Advice == "", "advice for something that is already off");

        // every problem under exactly one heading
        var listed = Troubles.Parts.SelectMany(p => p.Keys).ToList();
        check(listed.Count == listed.Distinct().Count() && listed.OrderBy(x => x).SequenceEqual(Troubles.All.Select(t => t.Key).OrderBy(x => x)), "a problem is missing from the headings, or under two");

        // the driver is only offered when it is what is missing
        check(MonitorPage.NeedsDriver(true, false, false) && !MonitorPage.NeedsDriver(true, true, false) && !MonitorPage.NeedsDriver(true, false, true) && !MonitorPage.NeedsDriver(false, false, false), "the driver is offered at the wrong moment");

        // history: the three buttons together show everything, and nothing is in both halves
        check(Enum.GetValues<PastKind>().All(k => HealthPage.InPast("all", k) && HealthPage.InPast("problems", k) != HealthPage.InPast("changes", k)) && HealthPage.InPast("problems", PastKind.Solved), "the history buttons leave something out");

        // drives
        check(HardwareInfo.SpaceText(new() { "C:", "D:" }, 412.0 * (1 << 30), 931.0 * (1 << 30)) == "C:, D:  412 GB free of 931 GB" && HardwareInfo.SpaceText(new() { "E:" }, 5.0 * (1L << 30), 2.0 * (1L << 40)).EndsWith("of 2 TB"), "a drive's space reads wrong");
        check(!new InfoRow("a", "b").HasFull && new InfoRow("a", "b") { Full = 0 }.HasFull, "an unknown drive shows a bar, or an empty one doesn't");

        // what winget says about an app, in English and in German
        var english = "Found 7-Zip [7zip.7zip]\nVersion: 26.06\nPublisher: Igor Pavlov\nPublisher Url: https://www.7-zip.org/\nLicense Url: https://www.7-zip.org/license.txt\nRelease Notes Url: https://www.7-zip.org/history.txt\nDocumentation:\n  FAQ: https://www.7-zip.org/faq.html\nInstaller:\n  Installer Type: exe\n  Installer Url: https://www.7-zip.org/a/7z2606-x64.exe\n  Installer SHA256: 00\n";
        check(AppUpdates.ReadShow(english) == ("https://www.7-zip.org/history.txt", "https://www.7-zip.org/a/7z2606-x64.exe"), "winget's answer is read as " + AppUpdates.ReadShow(english));
        var german = english.Replace("Release Notes Url", "URL der Versionshinweise").Replace("Installer Url", "Installationsprogramm-URL");
        check(AppUpdates.ReadShow(german) == AppUpdates.ReadShow(english), "winget's answer in another language is read as " + AppUpdates.ReadShow(german));
        check(AppUpdates.ReadShow("Homepage: https://discord.com/\nInstaller:\n  Installer Url: http://example.com/a.exe\n") == (null, null), "a home page passes for release notes, or an address without https is used");
        check(AppUpdates.SizeText(0) == "" && AppUpdates.SizeText(1_620_000) == "2 MB" && AppUpdates.SizeText(96L << 20) == "96 MB" && AppUpdates.SizeText(3L << 30).EndsWith("GB"), "a size reads wrong");
    }

    /// <summary>Stick reach, what is in a registry backup, points per problem, screens, updates on app rows, and what was used last.</summary>
    public static void Latest(Action<bool, string> check, List<Tweak> all)
    {
        // a stick circled along the edge, at a given reach for each direction
        static StickReach Circle(Func<double, double> reach, double until = 360)
        {
            var s = new StickReach();
            for (var a = 0.0; a < until; a += 1) { var r = reach(a); s.Add(Math.Cos(a * Math.PI / 180) * r, Math.Sin(a * Math.PI / 180) * r); }
            return s;
        }
        check(new StickReach().Say() == "Circle it along the edge" && !new StickReach().Any, "a stick that wasn't moved says " + new StickReach().Say());
        check(Circle(_ => 1).Say() == "Reaches the edge all round", "a good stick: " + Circle(_ => 1).Say());
        check(Circle(_ => 1, 180) is { Round: false } half && half.Say().EndsWith("of the circle done"), "half a circle is judged already");
        check(Circle(_ => 0.3) is { Any: false }, "a stick near the middle counts as pushed to the edge");
        foreach (var (at, way) in new[] { (0, "right"), (90, "top"), (180, "left"), (270, "bottom"), (45, "upper right"), (225, "lower left"), (315, "lower right") })
        {
            var worn = Circle(a => Math.Abs((a - at + 540) % 360 - 180) < 20 ? 0.8 : 1);
            check(worn.Say() == $"Only 80% at the {way}", $"worn at {at} degrees: {worn.Say()}");
        }
        var again = Circle(_ => 1); again.Clear();
        check(!again.Any, "Start over keeps the trace");
        check(Circle(_ => 1.4)[3] <= 1, "a corner past the circle is drawn outside it");

        // the drawings: what they say and when they move
        check(MouseView.Say(0, 0) == "Not pressed yet" && MouseView.Say(1, 0) == "1 click" && MouseView.Say(14, 2) == "14 clicks, 2 double", "beside a mouse button: " + MouseView.Say(14, 2));
        check(HeadsetView.Waves(0) == 1 && HeadsetView.Waves(0.4) == 3 && HeadsetView.Waves(0.56) == 1 && HeadsetView.Waves(1) == 3 && HeadsetView.Waves(TestTone.Seconds) == 0 && HeadsetView.Waves(-1) == 0, "the sound waves don't follow the two notes");
        check(WaveStrip.Tall(0) == 0 && WaveStrip.Tall(2) == 1 && WaveStrip.Tall(0.3) < 0.1 && WaveStrip.Tall(0.7) > 0.4, "the wave shows a quiet room as loud, or speech as quiet");
        var tone = TestTone.Make(true, false);
        check(tone.Length == 44 + (int)(TestTone.Rate * TestTone.Seconds) * 4, "the test sound isn't as long as the drawing thinks");
        check(Enumerable.Range(0, (tone.Length - 44) / 4).All(i => BitConverter.ToInt16(tone, 46 + i * 4) == 0) && Enumerable.Range(0, (tone.Length - 44) / 4).Any(i => BitConverter.ToInt16(tone, 44 + i * 4) != 0), "the left sound also plays on the right");

        // grouped lists: everything is in exactly one group, and nothing is lost
        foreach (var section in UtilityCatalog.Sections.Select(s => s.Name))
        {
            var tools = UtilityCatalog.Tools.Where(t => t.Section == section).Select(t => new UtilVM(t)).ToList();
            var rows = UtilitiesPage.InParts(tools);
            check(rows.OfType<UtilVM>().ToHashSet().SetEquals(tools) && rows.OfType<UtilVM>().Count() == tools.Count, $"{section}: a tool is lost or doubled by its headings");
            check(rows.OfType<RowHead>().Sum(h => int.Parse(h.Count!)) == (rows.Any(r => r is RowHead) ? tools.Count : 0), $"{section}: the numbers beside the headings are wrong");
            check(tools.All(t => UtilityCatalog.PartOf(t.Tool.Id) == "") || rows[0] is RowHead, $"{section}: only some of its tools have a kind");
        }
        var apps = WinAppCatalog.All.Select(d => new WinAppVM(d)).ToList();
        var grouped = DebloatAppsPage.InGroups(apps, true);
        check(grouped.OfType<WinAppVM>().Count() == apps.Count && grouped.OfType<WinAppVM>().ToHashSet().SetEquals(apps), "an app is lost or doubled by its headings");
        check(grouped.OfType<RowHead>().Count() == 4 && grouped.OfType<RowHead>().Sum(h => int.Parse(h.Count!)) == apps.Count, "the app headings count wrong");
        var under = "";
        foreach (var row in grouped)
            if (row is RowHead h) under = h.Text;
            else if (row is WinAppVM a)
            {
                check((under == "Safe to remove") == WinAppCatalog.IsSafePick(a.Def), $"{a.Name} is under \"{under}\", but Tick the safe ones says otherwise");
                check((under == "Required by Windows") == a.Locked, $"{a.Name} is under \"{under}\"");
                check(a.Def.Tier != RemoveTier.Perm || a.ShowTag, $"{a.Name} no longer says it can't be reinstalled");
                check(!a.HasWarning || a.ShowTag || a.Def.Tier == RemoveTier.Core, $"{a.Name} lost its warning");
            }
        DebloatAppsPage.InGroups(apps, false);
        check(apps.All(a => a.ShowTag == (a.Def.Tier != RemoveTier.Ok || a.HasWarning)), "search results are missing their labels");

        check(HardwareInfo.SlotText(new("Card", 8, 16, 4)) == "8 of 16 lanes" && HardwareInfo.SlotText(default) == "", "the graphics card's slot reads wrong");
        check(FullSpeed.BarText(new("Card", 256UL << 20)) == "Off" && FullSpeed.BarText(new("Card", 16UL << 30)) == "On" && FullSpeed.BarText(new("Card", 0)) == "", "Resizable BAR reads wrong");

        // points: together they are what the score lost
        Found F(FoundLevel l, bool serious = false) => new(l, "same", "", "") { Serious = serious };
        foreach (var f in new[] { new[] { F(FoundLevel.Problem), F(FoundLevel.Note) }, new[] { F(FoundLevel.Problem, true), F(FoundLevel.Problem) }, Enumerable.Range(0, 5).Select(_ => F(FoundLevel.Note)).Append(F(FoundLevel.Unknown)).Append(F(FoundLevel.Good)).ToArray(), Array.Empty<Found>() })
            check(Health.Costs(f).Count == f.Length && 100 - Health.Costs(f).Values.Sum() == Health.Score(f), $"points add up to {Health.Costs(f).Values.Sum()}, the score is {Health.Score(f)}");
        check(new HealthRowVM { Found = F(FoundLevel.Problem), Cost = 15 }.CostText == "\u221215 points" && !new HealthRowVM { Found = F(FoundLevel.Good) }.HasCost, "the points on a row read wrong");

        // a backup of a setting names that setting, and says it is as it is now, because it was just made
        var held = 0;
        foreach (var t in all.Where((t, i) => i % 6 == 0 && !t.OneShot))
        {
            var lines = RegBackup.Lines(RegBackup.Build(new[] { t }));
            if (lines.Count == 0) continue;
            held++;
            var items = RegBackup.Contents(lines, all, (_, _, _) => false);
            check(items.Count > 0 && items.SelectMany(i => i.Places).Distinct().Count() == lines.Count, $"{t.Id}: {lines.Count} values, {items.SelectMany(i => i.Places).Distinct().Count()} listed");
            // another setting may change exactly the same values: then either name is right
            check(items.Any(i => i.Title == (t.ChoiceGroup ?? t.Title)) || items.Count == 1 && all.Any(o => (o.ChoiceGroup ?? o.Title) == items[0].Title), $"{t.Id}: its backup lists {string.Join(", ", items.Select(i => i.Title))}");
        }
        check(held > 40, $"only {held} settings had something to back up");
        var dir = Directory.CreateTempSubdirectory("tsbackup").FullName;
        var file = Path.Combine(dir, "a.reg");
        try
        {
            File.WriteAllText(file, RegBackup.Build(all.Where(t => !t.OneShot)), System.Text.Encoding.Unicode);
            var whole = RegBackup.Contents(file, all);
            check(whole.Count > 100 && whole.Count(i => i.Changes) <= 2, $"a backup made just now would change {whole.Count(i => i.Changes)} of {whole.Count}: {string.Join(", ", whole.Where(i => i.Changes).Take(5).Select(i => i.Title))}");
            var odd = new[] { @"[HKEY_CURRENT_USER\Software\TrapShackNoSuchKey\Deep\Er]", "\"Some \\\\ name\"=dword:00000001", "@=\"x\"", @"[-HKEY_CURRENT_USER\Software\TrapShackNoSuchKey]" };
            File.WriteAllText(file, string.Join("\r\n", odd), System.Text.Encoding.Unicode);
            var raw = RegBackup.Contents(file, all);
            check(raw.Count == 2 && raw[0] is { Title: @"Deep\Er", Changes: true } && raw[0].Places.Any(p => p.EndsWith(@"Some \ name")) && !raw[1].Changes, "unknown keys: " + string.Join("; ", raw.Select(i => i.Title + " " + i.Changes)));
        }
        finally { Directory.Delete(dir, true); }

        // what putting a backup back does to each setting: the values say so, whatever is set here now
        BackupItem Kept(string id, Func<string, string> data) =>
            RegBackup.Contents(RegBackup.Lines(RegBackup.Build(new[] { all.First(t => t.Id == id) })).Select(l => (l.Key, l.Value, data(l.Data))).ToList(), all, (_, _, _) => true)[0];
        string Went(string id, string data) => Kept(id, _ => data).Turn;
        var hides = all.First(t => t.Id == "cz.start-hide-pinned");
        var isOn = hides.Actions.All(a => a.IsApplied());
        check(Went(hides.Id, "-") == (isOn ? BackupItem.Off : BackupItem.Back) && Went(hides.Id, "dword:00000000") == (isOn ? BackupItem.Back : BackupItem.On), "a backup says the wrong way round what a setting does");
        check(Went("cz.start-size.small", "dword:00000001") == "Back to Small" && Went("cz.start-size.small", "dword:00000002") == "Back to Large" && Went("cz.start-size.large", "-") == "Back to Automatic", "a backup names the wrong option of a drop-down: " + Went("cz.start-size.large", "-"));
        check(RegBackup.Value("dword:0000000a") is 10 && RegBackup.Value("-") == null && RegBackup.Value("\"a\\\\b\\\"c\"") is "a\\b\"c" && RegBackup.Value("hex(2):41,00,00,00") is "A"
              && RegBackup.Value("hex(7):41,00,00,00,42,00,00,00,00,00") is string[] { Length: 2 } && RegBackup.Value("hex:01,02") is byte[] { Length: 2 } && RegBackup.Value("hex(b):05,00,00,00,00,00,00,00") is 5L, "a saved registry value is read back wrong");
        static Tweak Alone(TweakAction a) { var t = new Tweak { Id = "x", Title = "x", Summary = "x", Category = Category.Customize }; t.Actions.Add(a); return t; }
        var parts = 0;
        foreach (var a in all.SelectMany(t => t.Actions).OfType<RegistryAction>().Where(a => a.IsApplicable()).DistinctBy(a => a.ValueKey))
        {
            var line = RegBackup.Lines(RegBackup.Build(new[] { Alone(a) })).FirstOrDefault(l => l.Value != null);
            if (line.Data == null) continue;
            parts++;
            check(a.IsOnWith(RegBackup.Value(line.Data)) == a.IsApplied(), $"{a.ValueKey}: read from a backup it is {(a.IsApplied() ? "off" : "on")}, in Windows it isn't");
        }
        check(parts > 300, $"only {parts} values were compared with their backup");

        // startup programs under what to do with them
        StartupVM Prog(string name, string command, bool on = true, bool left = false) => new(new StartupEntry { Name = name, Command = command, Enabled = on, Where = "x", Leftover = left });
        var progs = new[] { Prog("Steam", "\"C:\\Steam\\steam.exe\" -silent"), Prog("SecurityHealth", "SecurityHealthSystray.exe"), Prog("My tool", "C:\\x\\tool.exe"), Prog("Discord", "C:\\x\\Discord.exe", false), Prog("Gone", "C:\\x\\gone.exe", true, true) }.ToList();
        var listed = StartupPage.InGroups(progs);
        check(string.Join("|", listed.Select(x => x is GroupHead h ? h.Text + h.Count : ((StartupVM)x).Name)) == "Safe to switch off1|Steam|Your choice1|My tool|Keep on1|SecurityHealth|Program is gone1|Gone|Switched off1|Discord", "startup groups: " + string.Join("|", listed.Select(x => x is GroupHead h ? h.Text + h.Count : ((StartupVM)x).Name)));
        check(listed.OfType<StartupVM>().Count() == progs.Count, "a startup program is missing from the groups, or in two of them");

        check(StartupPage.AdviceFor(Prog("Discord", "\"C:\\Users\\Someone\\AppData\\Local\\Discord\\Update.exe\" --processStart Discord.exe --process-start-args \"--start-inactive\"")) == "Safe to switch off", "Discord's own startup entry isn't recognised");
        check(StartupPage.AdviceFor(Prog("DiscordRamLimiter", "\"E:\\Apps\\DiscordRamLimiter.exe\" --minimized")) == "", "a program with a similar name is taken for Discord");

        // installed and not installed apart
        var shelf = AppCatalog.All.Take(4).Select(a => (object)new AppCardVM(a)).ToList();
        check(AppsPage.Split(shelf) == null, "a list with nothing installed is split");
        ((AppCardVM)shelf[1]).Installed = true;
        check(AppsPage.Split(shelf) is { Count: 2 } sp && sp[0].Items.Count == 3 && sp[1].Items.Single() == shelf[1], "installed apps aren't on their own");

        // how old a driver is
        var today = new DateTime(2026, 12, 25);
        string Old(string by, DateTime? d) => TrapShack.Ui.Drivers.DeviceVM.AgeOf(new TrapShack.Core.Drivers.DeviceInfo { DriverProvider = by, DriverDate = d }, today);
        check(Old("Intel", new DateTime(2026, 11, 3)).EndsWith("1 month old") && Old("Intel", new DateTime(2026, 12, 3)).EndsWith("new") && Old("Intel", new DateTime(2023, 1, 3)).EndsWith("3 years old")
              && Old("Microsoft", new DateTime(2006, 6, 21)) == "Comes with Windows" && Old("Intel", new DateTime(1968, 7, 18)) == "" && Old("x", null) == "" && !Old("x", new DateTime(2027, 2, 1)).Contains("old"), "a driver's age reads wrong");

        // the safety rows
        check(MainWindow.SayPoint(false, null, 0).Contains("off") && MainWindow.SayPoint(true, null, 0).StartsWith("None") && MainWindow.SayPoint(true, new(1, "Before", DateTime.UtcNow, "x"), 3).EndsWith("3 of them")
              && MainWindow.SayBackup(new(), 0).StartsWith("None") && MainWindow.SayBackup(new() { new("", DateTime.Now, "before applying") }, 12).Contains("12 registry values"), "the safety rows read wrong");

        // every option of a drawn drop-down has its own picture
        foreach (var g in all.Where(t => t.ChoiceGroup != null && ChoicePicture.Has(t.ChoiceGroup)).GroupBy(t => t.ChoiceGroup!))
        {
            var at = g.Select(t => ChoicePicture.IndexOf(g.Key, t.ChoiceLabel!)).ToList();
            check(at.All(i => i >= 0) && at.Distinct().Count() == at.Count, $"{g.Key}: pictures {string.Join(",", at)} for {string.Join(", ", g.Select(t => t.ChoiceLabel))}");
        }
        check(all.Select(t => t.ChoiceGroup).Where(g => g != null && ChoicePicture.Has(g)).Distinct().Count() == 10, "a drop-down with pictures was renamed");

        // the keyboards: no key twice, none on top of another, and every key a full keyboard has too
        var full = KeyboardView.Places("Full size").Select(k => k.Code).ToHashSet();
        foreach (var (size, count) in new[] { ("Full size", 104), ("No number pad", 87), ("75%", 84), ("65%", 68), ("60%", 61) })
        {
            var keys = KeyboardView.Places(size);
            check(keys.Count == count, $"{size}: {keys.Count} keys");
            check(keys.Select(k => k.Code).Distinct().Count() == keys.Count && keys.All(k => k.Code == -1 || full.Contains(k.Code)), $"{size}: a key is there twice, or unknown");
            foreach (var a in keys) foreach (var b in keys)
                if (a != b && System.Windows.Rect.Intersect(a.At, b.At) is { IsEmpty: false, Width: > 0.01, Height: > 0.01 }) check(false, $"{size}: keys {a.Code:X} and {b.Code:X} overlap");
        }

        // the map of screens
        var desk = new List<ScreenPlace> { new("1", "A", 165, true, new(0, 0, 2560, 1440)), new("2", "", 60, false, new(-1920, 260, 0, 1340)) };
        var spots = ScreenMap.Places(desk, new(800, 170));
        check(spots.Count == 2 && spots[1].Right < spots[0].Left && spots.All(r => r.Left >= 0 && r.Right <= 800 && r.Top >= 0 && r.Bottom <= 170) && desk[1].Title == "Screen" && desk[0].Title == "A, main", "the screens are drawn in the wrong place");
        var mine = ScreenMeter.All(d => ScreenRefresh.Names().GetValueOrDefault(d) ?? "");
        Console.WriteLine("    Screens on the map: " + string.Join("; ", mine.Select(s => $"{(s.Name.Length > 0 ? "named" : "no name")}, {s.Facts}{(s.Main ? ", main" : "")}")));
        check(mine.Count >= 1 && mine.Count(s => s.Main) == 1, "the map doesn't know the main screen");

        // links on one line
        check(OneLinePanel.GapFor(new double[] { 100, 100, 100 }, 1000, 26, 12) == 26 && OneLinePanel.GapFor(new double[] { 100, 100, 100 }, 340, 26, 12) == 20 && OneLinePanel.GapFor(new double[] { 100, 100, 100 }, 200, 26, 12) == 12, "the space between links is wrong");

        // screens
        var one = HardwareInfo.ScreenCard(new() { new("LG", 2560, 1440, 165, true) });
        var two = HardwareInfo.ScreenCard(new() { new("LG", 2560, 1440, 165, true), new("", 1920, 1080, 0, false) });
        check(one.Rows.Single() is { Label: "Screen", Value: "LG\n2560 × 1440 at 165 Hz" } && two.Rows[0].Value.EndsWith(", main screen") && two.Rows[1] is { Label: "Screen 2", Value: "1920 × 1080" }, "the screens read wrong");
        var here = ScreenRefresh.Now();
        Console.WriteLine("    Screens here: " + string.Join("; ", here.Select(s => $"{(s.Name.Length > 0 ? "named" : "no name")}, {s.Text}{(s.Main ? ", main" : "")}")));
        check(here.Count(s => s.Main) >= 1 && here.All(s => s.Width > 0 && s.Height > 0), "the screens on this PC can't be read");
        check(ScreenRefresh.Rates().All(r => here.Any(s => (s.Width, s.Height, s.Hz) == (r.Width, r.Height, r.Now))), "a screen the FPS check knows is missing here");

        // an update on the app's own row
        var card = new AppCardVM(AppCatalog.All.First(a => a.Winget == "Valve.Steam")) { Update = new("Valve.Steam", "Steam", "1", "2", "winget") };
        check(!card.HasUpdate, "an app that isn't installed offers an update");
        card.Installed = true;
        check(card.HasUpdate && !card.NoUpdate && card.UpdateTip == "1 to 2", "an installed app with an update doesn't offer it");
        card.Update = null;
        check(!card.HasUpdate, "the update stays after it was installed");

        // recent things: newest on top, each once, never too many; an older settings file still opens
        var list = new List<string> { "b", "A", "c" };
        check(MainWindow.WithNewest(list, "a", 3).SequenceEqual(new[] { "a", "b", "c" }) && MainWindow.WithNewest(list, "d", 3).SequenceEqual(new[] { "d", "b", "A" }), "the recent list keeps the wrong ones");
        check(System.Text.Json.JsonSerializer.Deserialize<Settings>("{}") is { RecentSearches.Count: 0, RecentProfiles.Count: 0 }, "an older settings file has no recent lists");
        check(new MainWindow.RecentProfile(@"C:\x\Docs\Mine - TrapShack profile.tsprofile", DateTime.Today) is { Name: "Mine" } p && p.Where.EndsWith("in Docs"), "a recent profile reads wrong");
        check(new MainWindow.RecentProfile(@"D:\Mine.tsprofile", DateTime.Today).Where.EndsWith(@"in D:\"), "a profile on the top of a drive has no place");
    }

    /// <summary>Everything at the right of a list ends on one line, in the same columns on every row, up to the page's buttons and tabs.</summary>
    static void Lined(MainWindow w, string key, Action<bool, string> Is)
    {
        foreach (var g in w.CheckGroups) g.Open = true;
        w.UpdateLayout();
        double Right(FrameworkElement e) => Math.Round(e.TranslatePoint(new Point(e.ActualWidth, 0), w.TweakPanel).X, 1);
        static IEnumerable<T> All<T>(DependencyObject at) where T : FrameworkElement
        {
            for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(at); i++)
            {
                var c = System.Windows.Media.VisualTreeHelper.GetChild(at, i);
                if (c is T { IsVisible: true } t) yield return t;
                foreach (var d in All<T>(c)) yield return d;
            }
        }
        var toggles = All<ToggleButton>(w.TweakScroll).Where(t => t.Name != "Fold").ToList();
        var info = toggles.Where(t => t.Name == "InfoBtn").Select(Right).Distinct().ToList();
        var controls = toggles.Where(t => t.Name != "InfoBtn").Concat<FrameworkElement>(All<Button>(w.TweakScroll).Where(b => b.Content is "Run")).Select(Right).Distinct().ToList();
        Is(info.Count <= 1, $"{key}: the info buttons sit in {info.Count} places");
        Is(controls.Count == 1, $"{key}: switches, buttons and drop-downs end in {controls.Count} places: {string.Join(", ", controls)}");
        var tabs = All<RadioButton>(w.PageTabs).Select(t => Math.Round(t.ActualWidth, 1)).Distinct().ToList();
        Is(tabs.Count == 1, $"{key}: the tabs are {string.Join(", ", tabs)} wide");
        double edge = Right(w.PageApplyBtn), list = All<ToggleButton>(w.TweakScroll).Where(t => t.Name == "Fold").Select(Right).First() + 1;
        Is(Math.Abs(edge - list) < 1 && Math.Abs(Right(w.PageTabs) - list) < 1 && Math.Abs(Right(w.FilterBox) - list) < 1, $"{key}: the list ends at {list}, its button at {edge}, the tabs at {Right(w.PageTabs)} and the filter at {Right(w.FilterBox)}");
    }

    /// <summary>The apply button covers the open tab and nothing else, and sections stay as you left them.</summary>
    static async Task Sections(MainWindow w, Action<bool, string> Is, Func<Window, Task> settle)
    {
        foreach (var key in PageDefs.AreaOrder.Concat(new[] { "debloat:Safe", "debloat:Advanced" }))
        {
            w.CheckOpen(key); await settle(w);
            var debloat = key.StartsWith("debloat:");
            var left = w.StillToApply(w.CheckTabScope);
            Is(left.All(v => debloat ? v.PageKey == "debloat" && Catalog.DebloatList(v.T.Id) == key["debloat:".Length..] : v.PageKey == key), $"{key}: its button would change another tab");
            Is((string)w.PageApplyBtn.Content == (left.Count > 0 ? $"Apply {left.Count} recommended" : w.RecommendedSet(w.CheckTabScope).Count > 0 ? "All recommended on" : "Nothing to recommend") && w.PageApplyBtn.IsEnabled == left.Count > 0, $"{key}: the button says {w.PageApplyBtn.Content} with {left.Count} left");
            Is(w.StillToApply(w.CheckPageScope).All(v => v.PageKey != "customize"), $"{key}: Quick actions would apply Customization");
            var tabs = w.PageTabs.Items.Cast<object>().Select(t => t is MainWindow.RailItem r ? r.Title : ((TweakVM)t).Title).ToList();
            Is(!debloat || tabs.Count == 4 && tabs[0] == "Safe" && tabs[1] == "Advanced" && tabs[2] == "Debloat apps" && tabs[3].Contains("ShutUp10"), $"{key}: the tabs are {string.Join(", ", tabs)}");
        }

        // two long lists start folded; what you fold stays folded, and a search or a link opens it
        w.CheckOpen("gaming"); await settle(w);
        MainWindow.PaneGroup G(string t) => w.CheckGroups.Single(g => g.Title == t);
        Is(string.Join(",", w.CheckGroups.Where(g => !g.Open).Select(g => g.Title)) == "Visual effects,System services", "these start folded: " + string.Join(",", w.CheckGroups.Where(g => !g.Open).Select(g => g.Title)));
        G("Graphics").Open = false;
        w.CheckOpen("power"); await settle(w); w.CheckOpen("gaming"); await settle(w);
        Is(!G("Graphics").Open && G("Gaming").Open, "a folded section doesn't stay folded");
        w.SearchBox.Text = "game"; await settle(w);
        Is(w.CheckGroups.Count > 0 && w.CheckGroups.All(g => g.Open) && w.FoundText.IsVisible && w.FoundText.Text.Contains("game") && !w.FilterBox.IsVisible, "a search leaves a section folded, or its result isn't said");
        w.SearchBox.Text = ""; await settle(w);
        Is(!G("Graphics").Open, "a search changes what is folded");
        w.CheckOpen("customize"); await settle(w); w.CheckOpen("gaming"); await settle(w);
        G("Graphics").Open = true;

        // the Debloat apps page has the same row of tabs, and it leads back
        w.CheckOpen("winapps"); await settle(w);
        var apps = LogicalOf<DebloatAppsPage>(w.PageHost)!;
        Is(apps.Tabs.Items.Count == 4 && apps.Tabs.Items.OfType<MainWindow.RailItem>().Single(r => r.Selected).Key == "winapps", "Debloat apps has other tabs");
        w.CheckPickTab(apps.Tabs.Items.OfType<MainWindow.RailItem>().Single(r => r.Key == "Advanced")); await settle(w);
        Is(w.TweakPanel.IsVisible && w.PageTabs.Items.OfType<MainWindow.RailItem>().Single(r => r.Selected).Key == "Advanced", "the Advanced tab on Debloat apps doesn't open Advanced");
        w.CheckPickTab(w.PageTabs.Items.OfType<MainWindow.RailItem>().Single(r => r.Key == "winapps")); await settle(w);
        Is(apps.IsVisible, "the Debloat apps tab doesn't open Debloat apps");
    }

    static T? LogicalOf<T>(DependencyObject at) where T : DependencyObject => at as T ?? LogicalTreeHelper.GetChildren(at).OfType<DependencyObject>().Select(LogicalOf<T>).FirstOrDefault(x => x != null);

    /// <summary>In the real window: the group buttons, the filter, and one kind of search result at a time.</summary>
    public static async Task Lists(MainWindow w, List<string> problems, Func<Window, Task> settle)
    {
        void Is(bool ok, string what) { if (!ok) problems.Add(what); }
        static void Click(ButtonBase b) { if (b is RadioButton r) r.IsChecked = true; b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }
        List<object> Rows() => w.CheckRows;
        async Task Show(string what) { Click(w.ShowBox.Children.OfType<RadioButton>().First(b => (string)b.Content == what)); await settle(w); }

        await Sections(w, Is, settle);
        foreach (var key in new[] { "gaming", "customize", "power", "notifications", "debloat:Safe", "debloat:Advanced" })
        {
            w.CheckOpen(key);
            await settle(w);
            var all = Rows();
            Lined(w, key, Is);
            var jumps = w.JumpList.Items.Cast<MainWindow.JumpItem>().ToList();
            var tops = jumps.Select(j => ((FrameworkElement)w.JumpList.ItemContainerGenerator.ContainerFromItem(j)).TranslatePoint(new Point(), w.JumpList).Y).Distinct().Count();
            Is(tops <= 1, $"{key}: the group buttons take {tops} lines at {w.ActualWidth:0} wide");
            Is(jumps.Select(j => j.Short).Distinct().Count() == jumps.Count, $"{key}: two group buttons have the same name");
            Is(key == "notifications" ? jumps.Count == 0 : jumps.Count > 2, $"{key}: {jumps.Count} group buttons");
            foreach (var j in jumps)
            {
                var button = LogicalChild<Button>(w.JumpList.ItemContainerGenerator.ContainerFromItem(j));
                Click(button!);
                await settle(w);
                var top = w.CheckTopOf(j.Index);
                var end = w.TweakScroll.VerticalOffset >= w.TweakScroll.ScrollableHeight - 1;
                Is(j.Index == 0 ? w.TweakScroll.VerticalOffset == 0 : Math.Abs(top) < 2 || end && top > 0 && top < w.TweakScroll.ViewportHeight, $"{key}: {j.Title} isn't in view after its button ({top:0})");
                Is(jumps.Single(x => x.Here) == j, $"{key}: {j.Title} isn't the marked one");
            }
            await Show("On");
            var on = Rows();
            Is(on.OfType<TweakVM>().All(v => v.IsOn) && on.OfType<ChoiceVM>().All(c => c.IsChanged), $"{key}: On shows something that is off");
            await Show("Off");
            var off = Rows();
            Is(off.OfType<TweakVM>().All(v => !v.IsOn && !v.T.OneShot) && off.OfType<ChoiceVM>().All(c => !c.IsChanged), $"{key}: Off shows something that is on");
            Is(!on.OfType<TweakVM>().Intersect(off.OfType<TweakVM>()).Any() && on.Count + off.Count == all.Count(r => MainWindow.Fits(r, "On") || MainWindow.Fits(r, "Off")), $"{key}: On and Off together aren't the list");
            Is(all.Where(r => !MainWindow.Fits(r, "On") && !MainWindow.Fits(r, "Off")).All(r => r is TweakVM v ? v.T.OneShot || v.V.Fit == Fit.Unavailable : r is ChoiceVM { CanPick: false }), $"{key}: a setting is under neither On nor Off");
            w.QuickShowBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await settle(w);
            Is(w.ShowBox.Children.OfType<RadioButton>().All(b => b.IsChecked != true), $"{key}: All, On or Off is marked while only the recommended ones show");
            Is(Rows().OfType<TweakVM>().All(v => v.V.Fit == Fit.Recommended), $"{key}: Recommended shows something that isn't");
            await Show("All");
            Is(Rows().Count == all.Count, $"{key}: All doesn't bring everything back");
        }
        // it doesn't follow you to another page
        await Show("On");
        w.CheckOpen("customize"); await settle(w);
        Is(w.ShowBox.Children.OfType<RadioButton>().Single(b => b.IsChecked == true).Content is "All", "the filter is still on after opening another page");

        // the 64 and 32-bit builds of a runtime share a row: a click ticks what is missing, and a second one unticks it
        w.CheckOpen("apps"); await settle(w);
        const System.Reflection.BindingFlags own = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var apps = typeof(MainWindow).GetField("_appsPage", own)!.GetValue(w)!;
        var pair = ((List<PairCardVM>)typeof(AppsPage).GetField("_pairs", own)!.GetValue(apps)!)[0];
        var (had64, had86) = (pair.X64.Installed, pair.X86.Installed);
        void Press() => typeof(AppsPage).GetMethod("OnPairClick", own)!.Invoke(apps, new object?[] { new Border { DataContext = pair }, null });
        foreach (var (in64, in86) in new[] { (false, false), (true, false), (true, true) })
        {
            (pair.X64.Installed, pair.X86.Installed) = (in64, in86);
            pair.X64.Selected = pair.X86.Selected = false;
            Press();
            Is(pair.X64.Selected == !in64 && pair.X86.Selected == !in86, $"a click on a paired row ticks the wrong builds (installed: {in64}, {in86})");
            Press();
            Is(!pair.X64.Selected && !pair.X86.Selected, "a second click on a paired row doesn't untick it");
        }
        (pair.X64.Installed, pair.X86.Installed) = (had64, had86);

        // PC Health: each button shows its own kind of lines
        w.CheckOpen("health:history"); await settle(w);
        var health = (HealthPage)typeof(MainWindow).GetField("_healthPage", own)!.GetValue(w)!;
        int Lines() => health.Sections.Items.Cast<object>().Sum(s => ((System.Collections.IEnumerable)s.GetType().GetProperty("Items")!.GetValue(s)!).Cast<object>().Count());
        var tabs = ((Panel)health.PastTabs.Child).Children.OfType<RadioButton>().ToList();
        var counts = new List<int>();
        foreach (var tab in tabs) { Click(tab); await settle(w); counts.Add(Lines()); }
        Is(health.PastTabs.IsVisible && counts[0] == counts[1] + counts[2] && counts[1] > 0 && counts[2] > 0, "the history buttons show " + string.Join(", ", counts));
        Click(tabs[0]);
        w.CheckOpen("health"); await settle(w);
        Is(!health.PastTabs.IsVisible, "the history buttons are on the health list too");

        w.CheckOpen("search:update"); await settle(w);
        var kinds = w.SearchKinds.Children.OfType<RadioButton>().Select(b => (string)b.Tag).ToList();
        Is(w.SearchKindBar.IsVisible && kinds.Count > 2, "the search has no kinds to choose from");
        foreach (var kind in kinds.Skip(1))
        {
            Click(w.SearchKinds.Children.OfType<RadioButton>().First(b => (string)b.Tag == kind));
            await settle(w);
            var items = w.SearchAllList.Items.Cast<object>().ToList();
            Is(items.Count > 0 && items.All(i => i is Place p ? PlaceSearch.Part(p.Kind) == kind : kind == PlaceSearch.Settings), $"search: {kind} shows something else");
            Is(w.SearchKinds.Children.OfType<RadioButton>().Single(b => b.IsChecked == true).Tag is string t && t == kind, $"search: {kind} isn't the marked one");
        }
        w.CheckOpen("search:"); await settle(w);
        Is(w.SearchPastPart.IsVisible && w.SearchPast.Items.Count > 1, "an empty search box doesn't show the last searches");
        Click(LogicalChild<Button>(w.SearchPast.ItemContainerGenerator.ContainerFromIndex(0))!);
        await settle(w);
        Is(!w.SearchPastPart.IsVisible && w.SearchAllList.Items.Count > 0, "a recent search doesn't search again");
        w.CheckOpen("apps"); await settle(w);
        w.CheckOpen("search:dns"); await settle(w);
        Is(w.SearchAllList.Items.Count > 5, "a new search is still narrowed to a kind it doesn't have");
    }

    /// <summary>The repair window: it closes by itself after good news, and never when there is something to read or while it runs.</summary>
    public static async Task Run(Window owner, List<string> problems)
    {
        void Is(bool ok, string what) { if (!ok) problems.Add("repair window: " + what); }
        RunWindow New(string name, bool measured = false)
        {
            var r = new RunWindow { Owner = owner, ShowActivated = false };
            r.Start(name, "\uE90F", "Example", new[] { "One", "Two" }, measured);
            r.Show();
            return r;
        }
        RunWindow good = New("good", true), bad = New("bad"), read = New("read"), busy = New("busy");
        good.Now(0);
        good.Percent(40); good.Percent(12);
        Is(good.Steps[0].Right == "40%" && good.BigText.Text == "20%", $"the percentage runs backwards ({good.Steps[0].Right}, {good.BigText.Text})");
        good.End(0, RunState.Good, "Fine"); good.Now(1);
        Is(good.BigText.Text == "50%", $"half way reads {good.BigText.Text}");
        good.End(1, RunState.Good); good.Finish("Done", "All good", true, false);
        bad.Now(0); bad.End(0, RunState.Bad, "No"); bad.Finish("Failed", "Try again", false, true, "Try again", () => { });
        Is(bad.Steps[1] is { State: RunState.Skip, Said: "Not reached" }, "a step that never ran doesn't say so");
        read.Details(true); read.Now(0); read.Finish("Done", "All good", true, false);
        busy.Now(0); busy.Close();
        Is(busy.IsVisible, "it can be closed while a repair runs");
        await Task.Delay(1200);
        Is(good.IsVisible && good.ClosingText.Text.StartsWith("Closes by itself in"), "it doesn't say when it closes");
        await Task.Delay(TimeSpan.FromSeconds(RunWindow.StaysFor));
        Is(!good.IsVisible, "it doesn't close after good news");
        Is(bad.IsVisible && read.IsVisible && busy.IsVisible, "it closed although there was something to read or to finish");
        busy.Finish("x", "", true, false);
        foreach (var r in new[] { good, bad, read, busy }) r.Close();
    }

    static T? LogicalChild<T>(DependencyObject at) where T : DependencyObject
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(at); i++)
        {
            var c = System.Windows.Media.VisualTreeHelper.GetChild(at, i);
            if (c is T t) return t;
            if (LogicalChild<T>(c) is { } deeper) return deeper;
        }
        return null;
    }
}
