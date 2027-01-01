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
        foreach (var (key, name) in Grounds.All)
        {
            check(Grounds.Known(key) == key && name.Length > 0, $"background \"{key}\"");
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
        // a long list in the details panel: every line is in one half or the other, in order, and a short one is never cut
        foreach (var n in new[] { 0, 1, 6, 7, 40 })
        {
            var lines = Enumerable.Range(1, n).Select(i => "line " + i).ToList();
            var part = new DetailPart("What it changes", "", false, lines);
            check(part.FirstLines.Concat(part.MoreLines).SequenceEqual(lines) && part.HasMore == n > 6 && part.MoreLines.Any() == part.HasMore && (!part.HasMore || part.AllText == $"Show all {n}"), $"{n} lines in the details panel");
        }
        check(DetailPart.Technical("What it changes", new[] { "a", "b", "c", "d", "e", "f", "g", "h" }) is { HasMore: false, Plain: false } shut && shut.FirstLines.Count() == 8, "what a setting changes: opening it doesn't show all of it");
        check(new Details("t", "", DetailPart.Technical("Package name", new[] { "x" }), new DetailPart("Restore", "y"), DetailPart.Technical("Folder", null)).Shown.Select(p => p.Head).SequenceEqual(new[] { "Restore", "Package name" }), "technical lines aren't last in the details panel");
        // two rows side by side where there is room, one under the other where there isn't, an odd last one across
        foreach (var (width, halves) in new[] { (1290.0, new[] { RowHalf.Left, RowHalf.Right, RowHalf.Whole }), (900.0, new[] { RowHalf.Whole, RowHalf.Whole, RowHalf.Whole }) })
        {
            var grid = new AdaptiveGrid { Columns = 2, MinItemWidth = 560, Gap = 0 };
            for (var i = 0; i < 3; i++) grid.Children.Add(new System.Windows.Controls.Border { Height = 50 });
            grid.Measure(new System.Windows.Size(width, double.PositiveInfinity)); grid.Arrange(new System.Windows.Rect(grid.DesiredSize));
            var got = grid.Children.Cast<System.Windows.UIElement>().ToList();
            check(got.Select(AdaptiveGrid.GetHalf).SequenceEqual(halves) && AdaptiveGrid.GetLastRow(got[2]) && !AdaptiveGrid.GetLastRow(got[0]), $"rows side by side at {width}: " + string.Join(", ", got.Select(AdaptiveGrid.GetHalf)));
        }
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
            check(vm.IsPick && vm.PickOn && vm.PickSays.Length > 0, $"{t.Id} is on and recommended, and its mark isn't lit");
            var after = t.RestartRequired ? "Needs a restart" : t.SignOutRequired ? "Sign out required" : "";
            var quiet = vm.LabelKind != "warn" && vm.FitKind != nameof(Fit.Unavailable);
            check(!quiet || after == "" || vm.Label == after, $"{t.Id} is on and says {vm.Label} instead of {after}");
            var off = new TweakVM(t, new Verdict(Fit.Recommended, ""));
            check(off.IsPick && !off.PickOn && off.PickSays != vm.PickSays && (off.LabelKind == "warn" || after == "" || off.Label == after || off.Label == "Not available"), $"{t.Id} is off and recommended, its mark says \"{off.PickSays}\", its row {off.Label}");
            check(!new TweakVM(t, new Verdict(Fit.Optional, "")).IsPick, $"{t.Id} isn't recommended and has the mark");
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

        // every drop-down says what it changes
        foreach (var t in all.Select(t => t.ChoiceGroup).OfType<string>().Distinct()) check(ChoiceTexts.For(t) is { Length: > 10 }, $"the drop-down {t} has no line of its own");

        // sections: every tool and every app is in exactly one of them
        foreach (var tool in UtilityCatalog.Tools) check(UtilityCatalog.Sections.Count(s => s.Name == tool.Section) == 1, $"{tool.Title} has no section");
        var apps = WinAppCatalog.All.Select(d => new WinAppVM(d)).ToList();
        foreach (var a in apps)
        {
            check(DebloatAppsPage.SectionOf(a.Def) is { Length: > 0 } s && s != "Removed", $"{a.Name} is in no section");
            check(a.ShowTag == (a.Def.Tier != RemoveTier.Ok || a.HasWarning), $"{a.Name} is missing its label");
            check(!a.Locked || a.ShortTag == "Required" && !a.ShowTick, $"{a.Name} doesn't say Windows needs it");
            // ticked, the word says what the tick does, unless a warning matters more; unticked it is back
            var (was, warned) = (a.ShortTag, a.TagKind is "warn" or "perm");
            a.Selected = true;
            check(a.Locked ? !a.Selected && a.ShortTag == was : a.ShowTag && a.ShortTag == (warned ? was : "Will be removed"), $"{a.Name}, ticked, says \"{a.ShortTag}\"");
            a.Selected = false;
            check(a.ShortTag == was && a.ShortTag != "Will be removed", $"{a.Name}, not ticked any more, says \"{a.ShortTag}\"");
            // one the Store no longer offers can be a safe pick too; its label says so
            check(!WinAppCatalog.IsSafePick(a.Def) || a.Def.Tier is RemoveTier.Ok or RemoveTier.Perm && WinAppCatalog.LossOf(a.Def) == null && a.HasWarning == (a.Def.Tier == RemoveTier.Perm), $"{a.Name} counts as safe, but something stops working without it");
        }

        // "Tick the safe ones" leaves alone what someone may have installed, unless it came with the PC
        {
            WinAppVM Row(string name) => new(WinAppCatalog.All.First(d => d.Name == name));
            var rows = new[] { Row("Spotify"), Row("PC Manager"), Row("Solitaire Collection"), Row("Candy Crush Saga"), Row("Clipchamp") };
            string Names(IEnumerable<WinAppVM> l) => string.Join(",", l.Select(a => a.Name));
            var (go, yours) = DebloatAppsPage.SafePicks(rows, new[] { "king.com.CandyCrushSaga" });
            check(Names(go) == "Solitaire Collection,Candy Crush Saga,Clipchamp" && Names(yours) == "Spotify,PC Manager", $"the safe ones: {Names(go)}; left alone: {Names(yours)}");
            check(Names(DebloatAppsPage.SafePicks(rows, new[] { "SpotifyAB.SpotifyMusic", "Microsoft.MicrosoftPCManager" }).Yours) == "Candy Crush Saga", "an app that came with the PC counts as your own");
            check(WinAppCatalog.All.Where(d => d.Group == "Windows").All(d => !WinAppCatalog.MayBeYours(d, Array.Empty<string>())), "one of Windows' own apps counts as yours");
        }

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
        progs[2].E.DelayMs = 2400; progs[3].E.DelayMs = 3000;
        progs.Add(new StartupVM(new RemovedStartup { Name = "Old", Command = "C:\\x\\old.exe", When = DateTime.Now }));
        var places = new[] { StartupPage.Slow, StartupPage.On, StartupPage.Off, StartupPage.Gone };
        var listed = places.Select(p => p + ": " + string.Join(", ", StartupPage.Under(p, progs).Select(v => v.Name))).ToList();
        check(string.Join("|", listed) == "Slow to start: My tool|Switched on: Gone, Steam, SecurityHealth|Switched off: Discord|Removed: Old", "startup sections: " + string.Join("|", listed));
        check(places.SelectMany(p => StartupPage.Under(p, progs)).OrderBy(v => v.Name).SequenceEqual(progs.OrderBy(v => v.Name)), "a startup program is missing from the sections, or in two of them");
        // one you switch off stays where it is until you leave the page
        progs[0].E.Enabled = false;
        check(StartupPage.Under(StartupPage.On, progs).Contains(progs[0]) && !StartupPage.Under(StartupPage.Off, progs).Contains(progs[0]), "a row moves away as soon as it is switched");
        progs[0].Place = null;
        check(StartupPage.Under(StartupPage.Off, progs).Contains(progs[0]), "a program that was switched off doesn't move to its section after leaving the page");

        check(StartupPage.AdviceFor(Prog("Discord", "\"C:\\Users\\Someone\\AppData\\Local\\Discord\\Update.exe\" --processStart Discord.exe --process-start-args \"--start-inactive\"")) == "Safe to switch off", "Discord's own startup entry isn't recognised");
        check(StartupPage.AdviceFor(Prog("DiscordRamLimiter", "\"E:\\Apps\\DiscordRamLimiter.exe\" --minimized")) == "", "a program with a similar name is taken for Discord");

        // what this PC has comes first, and nothing is lost
        var shelf = AppCatalog.All.Take(4).Select(a => (object)new AppCardVM(a)).ToList();
        check(AppsPage.HereFirst(shelf).SequenceEqual(shelf), "a list with nothing installed changes its order");
        ((AppCardVM)shelf[2]).Installed = true;
        check(AppsPage.HereFirst(shelf).SequenceEqual(new[] { shelf[2], shelf[0], shelf[1], shelf[3] }), "installed apps aren't first");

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
        w.CheckDeck.OpenAll();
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
        var toggles = All<ToggleButton>(w.TweakScroll).Where(t => t is not SectionHead).ToList();
        // the details button stands next to what is at the end of its row: a mark, or the switch where there is none. It shows on the row in use only
        var keys = toggles.Where(t => t.Name == "InfoBtn").ToList();
        foreach (var bare in new[] { true, false })
            Is(keys.Where(t => t.DataContext is TweakVM vm && vm.LabelKind.Length == 0 == bare).Select(Right).Distinct().Count() <= 1, $"{key}: the details buttons of rows {(bare ? "without" : "with")} a mark aren't in one line");
        Is(keys.All(t => t.Opacity > 0 == (((TweakVM)t.DataContext).Picked || t.IsMouseOver || t.IsKeyboardFocused)), $"{key}: {keys.Count(t => t.Opacity > 0)} details buttons show");
        var controls = toggles.Where(t => t.Name != "InfoBtn").Concat<FrameworkElement>(All<Button>(w.TweakScroll).Where(b => b.Content is "Run")).Select(Right).Distinct().ToList();
        var marks = All<RowMark>(w.TweakScroll).Where(m => m.DataContext is TweakVM).Select(Right).Distinct().ToList();
        Is(marks.Count <= 1, $"{key}: the marks sit in {marks.Count} places");
        Is(controls.Count > 0 && controls.Max() - controls.Min() <= 1, $"{key}: switches, buttons and drop-downs end in {controls.Count} places: {string.Join(", ", controls)}");
        var tabs = All<RadioButton>(w.PageTabs).Select(t => (Math.Round(t.ActualWidth, 1), Math.Round(t.ActualHeight, 1))).Distinct().ToList();
        Is(tabs.Count == 1, $"{key}: the places at the left are {string.Join(", ", tabs)} in size");
        Is(All<FrameworkElement>(w.PageTabs).All(t => t.TranslatePoint(new Point(0, t.ActualHeight), w.TweakWork).Y <= w.TweakWork.ActualHeight + 0.5), $"{key}: the list at the left goes on below its panel");
        double edge = Right(w.PageApplyBtn), frame = Right(w.TweakWork), list = Right(All<Section>(w.TweakScroll).First());
        Is(Math.Abs(edge - frame) < 1 && list < frame && Right(w.PageTabs) < All<Section>(w.TweakScroll).First().TranslatePoint(new Point(), w.TweakPanel).X, $"{key}: the page ends at {frame}, its button at {edge}, its list at {list}, the places at {Right(w.PageTabs)}");
        // the words of a row start under the name of its section
        double Left(FrameworkElement e) => e.TranslatePoint(new Point(), w.TweakPanel).X;
        var names = All<TextBlock>(w.TweakScroll).Where(t => t.Text.Length > 0 && w.CheckGroups.Any(g => g.Title == t.Text) && !t.Name.Equals("Ttl")).Select(Left).Take(1).ToList();
        var titles = All<TextBlock>(w.TweakScroll).Where(t => t.Name == "Ttl").Select(Left).Select(x => Math.Round(x, 1)).Distinct().ToList();
        Is(titles.Count <= 1 && (w.CheckGroups.Count < 2 || titles.All(x => Math.Abs(x - names[0]) < 1)), $"{key}: the rows start at {string.Join(", ", titles)}, their section's name at {string.Join(", ", names)}");
        w.CheckDeck.CloseAll();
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
            Is((string)w.PageApplyBtn.Content == (left.Count > 0 ? left.All(v => v.T.OneShot) ? left.Count == 1 ? "Run 1 clean-up" : $"Run {left.Count} clean-ups" : $"Apply {left.Count} recommended" : w.RecommendedSet(w.CheckTabScope).Count > 0 ? "All recommended on" : "Nothing to recommend") && w.PageApplyBtn.IsEnabled == left.Count > 0, $"{key}: the button says {w.PageApplyBtn.Content} with {left.Count} left");
            Is(w.StillToApply(w.CheckPageScope).All(v => v.PageKey != "customize"), $"{key}: Quick actions would apply Customization");
            var tabs = w.PageTabs.Items.Cast<object>().Select(t => t is MainWindow.RailItem r ? r.Title : ((TweakVM)t).Title).ToList();
            Is(!debloat || tabs.Count == 4 && tabs[0] == "Safe" && tabs[1] == "Advanced" && tabs[2] == "Debloat apps" && tabs[3].Contains("ShutUp10"), $"{key}: the tabs are {string.Join(", ", tabs)}");
        }

        // every section starts closed, and nothing in it is built yet; opening one closes the other
        SectionDeck deck = w.CheckDeck;
        MainWindow.PaneGroup G(string t) => w.CheckGroups.Single(g => g.Title == t);
        string Open() => string.Join(",", deck.Sections.Where(s => s.Open).Select(s => ((SectionVM)s).Title));
        void Press(string t) { deck.Shown(G(t))!.Head!.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }
        async Task Fold(string t) { var head = deck.Shown(G(t))!.Head!; head.IsChecked = head.IsChecked != true; Press(t); await settle(w); }
        w.CheckOpen("gaming"); await settle(w); deck.CloseAll(); await settle(w);
        Is(Open() == "" && (string)w.OpenAllBtn.Content == "Expand all", "these start open: " + Open());
        await Fold("Gaming"); Is(Open() == "Gaming" && (string)w.OpenAllBtn.Content == "Collapse all", "after opening Gaming, open are: " + Open());
        await Fold("Graphics"); Is(Open() == "Graphics", "opening Graphics leaves open: " + Open());
        // what is open is remembered for each tab, and on the way back
        w.CheckOpen("power"); await settle(w); Is(Open() == "", "Power was left with everything closed, and shows open: " + Open());
        w.CheckOpen("gaming"); await settle(w); Is(Open() == "Graphics", "back on Gaming & Performance, open are: " + Open());
        // a search opens what it finds, says how much, and brings the rest back when it is cleared
        w.SearchBox.Text = "game"; await settle(w);
        Is(w.CheckGroups.Count > 0 && w.CheckGroups.All(g => g.Open) && w.FoundText.IsVisible && w.FoundText.Text.Contains("game") && !w.FilterBox.IsVisible, "a search leaves a section closed, or its result isn't said");
        w.SearchBox.Text = ""; await settle(w);
        Is(Open() == "Graphics", "after a search, open are: " + Open());
        // after Open all each one stands on its own
        w.OpenAllBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await settle(w);
        Is(Open() == "" && (string)w.OpenAllBtn.Content == "Expand all", "Close all leaves open: " + Open());
        w.OpenAllBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await settle(w);
        Is(w.CheckGroups.All(g => g.Open), "Open all leaves one closed");
        await Fold("Gaming"); Is(!G("Gaming").Open && w.CheckGroups.Count(g => !g.Open) == 1, "after Open all, closing one closes others");
        await Fold("Gaming"); Is(w.CheckGroups.All(g => g.Open), "after Open all, opening one closes others");
        w.OpenAllBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await settle(w);
        Is(Open() == "", "Close all leaves open: " + Open());
        // one opened at the bottom of the window comes up, with its header in view. Its rows are more than the window shows
        w.CheckOpen("customize"); await settle(w); deck.CloseAll(); await settle(w);
        await Fold(w.CheckGroups[^1].Title);
        var last = deck.Shown(w.CheckGroups[^1])!;
        var at = last.Head!.TranslatePoint(new Point(), w.TweakScroll).Y;
        Is(at >= -0.5 && at < w.TweakScroll.ViewportHeight - last.HeadHeight, $"the header of the last section is at {at:0} of {w.TweakScroll.ViewportHeight:0} once it is open");
        // and stays there while its rows go by
        deck.CloseAll(); await settle(w);
        var most = w.CheckGroups.MaxBy(g => g.Laid.Count)!;
        await Fold(most.Title); last = deck.Shown(most)!;
        w.TweakScroll.ScrollToVerticalOffset(w.TweakScroll.VerticalOffset + last.Head!.TranslatePoint(new Point(), w.TweakScroll).Y + 160); await settle(w);
        at = last.Head!.TranslatePoint(new Point(), w.TweakScroll).Y;
        Is(last.Stuck && Math.Abs(at) < 0.6, $"the header of a long section is at {at:0.0} while its rows go by");
        deck.CloseAll(); await settle(w);
        // a link to a setting opens its section and shows its row
        foreach (var id in new[] { "opt.power.press-sleep-key", "cz.no-auto-play", "advanced.utc-clock", "debloat.shutup10" })
        {
            if (w.CheckVms.FirstOrDefault(v => v.T.Id == id) is not { } v) continue;
            w.ShowSetting(v); await settle(w);
            var group = w.CheckGroups.FirstOrDefault(g => g.Has(v));
            if (group == null) continue;
            var row = Pane.RowOf(deck.Shown(group)!, (object?)group.Rows.FirstOrDefault(r => ReferenceEquals(r, v)) ?? group.Rows.OfType<ChoiceVM>().First(c => c.Options.Any(o => o.Vm == v)));
            var y = row?.TranslatePoint(new Point(), w.TweakScroll).Y ?? -1;
            Is(group.Open && row != null && y >= deck.Shown(group)!.HeadHeight - 1 && y + row.ActualHeight <= w.TweakScroll.ViewportHeight + 1, $"a link to {id} shows its row at {y:0}");
        }
        // a section's own button: its settings, all of them, and nothing else. Closed sections count too
        foreach (var key in PageDefs.AreaOrder.Concat(new[] { "debloat:Safe", "debloat:Advanced" }))
        {
            w.CheckOpen(key); await settle(w);
            var whole = w.StillToApply(w.CheckTabScope);
            var parts = w.CheckGroups.Select(g => (Group: g, Left: w.StillToApply(g.Has))).ToList();
            Is(parts.All(p => p.Left.All(p.Group.Has) && !parts.Any(o => o.Group != p.Group && p.Left.Any(o.Group.Has))), $"{key}: a section's button would change another section");
            Is(parts.SelectMany(p => p.Left).ToHashSet().SetEquals(whole) && parts.Sum(p => p.Left.Count) == whole.Count, $"{key}: its sections have {parts.Sum(p => p.Left.Count)} left to apply, the tab {whole.Count}");
            foreach (var (g, left) in parts) Is(g.Todo == (left.Count > 0 ? left.All(v => v.T.OneShot) ? $"{left.Count} to run" : $"{left.Count} recommended" : "") && (g.Act.Length > 0) == left.Count > 0 && g.Done == (left.Count == 0 && w.RecommendedSet(g.Has).Count > 0), $"{key}, {g.Title}: says \"{g.Todo}\" with {left.Count} left");
            foreach (var g in w.CheckGroups.Where(g => g.Title is not (SectionTexts.Missing or SectionTexts.More or SectionTexts.All)))
                Is(SectionTexts.Listed.ContainsKey((g.Tab, g.Title)), $"{key}: {g.Title} has no icon and line of its own");
        }

        Is(PlaceSearch.Find(w.CheckPlaces(), "optimise all drives").Any(x => x.Place.Title == "Optimize all drives"), "the other spelling doesn't find the drive tool");
        // the way back: pages and tabs in the order they were open, and forward again
        foreach (var key in new[] { "health", "drivers", "power", "gaming", "debloat:Safe", "debloat:Advanced", "winapps", "system" }) { w.CheckOpen(key); await settle(w); }
        var seen = new List<string>();
        for (var i = 0; i < 7; i++) { Is(w.Step(true), $"no way back after {string.Join(", ", seen)}"); await settle(w); seen.Add(w.Here); }
        Is(string.Join(" ", seen) == "winapps debloat|Advanced debloat|Safe optimize|gaming optimize|power drivers health", "the way back is " + string.Join(" ", seen));
        for (var i = 0; i < 6; i++) { w.Step(false); await settle(w); }
        Is(w.Here == "winapps", "forward again ends at " + w.Here);
        w.CheckOpen("cleaner"); await settle(w);
        Is(!w.Step(false), "there is a way forward after opening another page");
        // how to undo a setting is only said while it is on
        Is(w.CheckVms.Where(v => !v.T.OneShot && !v.T.StoreRestore).All(v => v.Details.Shown.Any(p => p.Head == "Restore" && p.Text.StartsWith("Switch it off") == v.IsOn)), "a setting doesn't say rightly how to undo it");
        // "Recommended on" never stands beside something that doesn't suit this PC, and what is recommended comes first
        w.CheckOpen("power"); await settle(w);
        var some = w.CheckGroups.First();
        some.Refresh(0, 5, 3); await settle(w);
        Is(!some.Done && some.Warn && some.Todo == "3 not advised" && some.Act == "Switch off 3 not advised", $"a section with 3 not advised says \"{some.Todo}\", \"{some.Act}\", done {some.Done}");
        Is(some.Picks == "All on" && some.PicksOn && deck.Shown(some)!.Says.EndsWith("3 not advised"), $"with 3 not advised it reads \"{deck.Shown(some)!.Says}\"");
        some.Refresh(2, 5, 3); Is(!some.Done && !some.Warn && some.Todo == "2 recommended" && some.Picks == "2 left" && !some.PicksOn, $"with 2 left to apply it says \"{some.Todo}\", \"{some.Picks}\"");
        some.Refresh(1, 5, 0, 1); Is(some.Picks == "1 to run", $"with a clean-up left it says \"{some.Picks}\"");
        some.Refresh(0, 0); Is(some.Picks == "" && !some.PicksOn, $"with nothing recommended it says \"{some.Picks}\"");
        some.Refresh(0, 5); Is(some.PicksOn && deck.Shown(some)!.Says.Contains("recommended all on"), $"a finished section reads \"{deck.Shown(some)!.Says}\"");
        Is(some.Done && !some.Warn && some.Todo == "" && some.Act == "", "a section where all is well has something to do");

        // the menu says how much is left on Debloat: the same as its two lists together
        var toGo = w.StillToApply(v => v.PageKey == "debloat").Count;
        Is(Dest.GetValue(w.TopDebloat) == (toGo == 0 ? "All done" : $"{toGo} to go"), $"the menu says \"{Dest.GetValue(w.TopDebloat)}\" for Debloat, its pages have {toGo} left");

        // the one-time clean-ups are asked for until they ran or PC Cleaner has cleaned, whatever was left out of it
        var cfg = ((IPageHost)w).Cfg; var cleaned = cfg.CleanedAt;
        try
        {
            cfg.CleanedAt = null; w.CheckOpen("home"); await settle(w);
            var waiting = w.CleanUpsLeft().Count; var settings = w.StillToApply(null).Count - waiting;
            Is(waiting > 0, "no clean-up is recommended on a PC that was never cleaned");
            Is(w.CleanUpsLeft().All(v => v.T.Id is "extra.disk-cleanup" or "extra.delete-temp"), "something that isn't a clean-up would be called one");
            Is(w.HomeCustomBtn.IsVisible && w.HomeAllOn.IsVisible != w.ApplyAllButton.IsVisible, "the Dashboard has no way to Custom setup, or says both all on and Apply All");
            Is(w.HomeQuickTiles.Children.Count == 4, $"Quick actions has {w.HomeQuickTiles.Children.Count} tiles, the card above it has 4");
            Is(w.HomeCleanNote.IsVisible == (settings == 0 && waiting > 0) && (!w.HomeCleanNote.IsVisible || (string)w.HomeCleanNote.Content == $"{waiting} clean-up{(waiting == 1 ? "" : "s")} left"),
                $"the Dashboard says \"{w.HomeCleanNote.Content}\" with {waiting} clean-ups and {settings} settings left");
            cfg.CleanedAt = DateTime.Now; w.CheckOpen("home"); await settle(w);
            Is(w.CleanUpsLeft().Count == 0 && !w.HomeCleanNote.IsVisible, "after a clean the Dashboard still asks for one");
            Is(w.StillToApply(null).Count == settings, "a clean changes which settings are left to apply");
            Is(Dest.GetValue(w.TopUtilities) != "Clean up", "after a clean the menu still says Clean up");
            // the button names what is left: clean-ups are run, settings are applied, and with both left it says settings
            cfg.CleanedAt = null; w.CheckOpen("home"); await settle(w); w.CheckOpen("debloat:Safe"); await settle(w);
            var jobs = w.CheckGroups.Single(g => g.Title == "One-time clean-ups");
            Is(jobs.Todo == $"{waiting} to run" && jobs.Act == (waiting == 1 ? "Run 1 clean-up" : $"Run {waiting} clean-ups") && jobs.Picks == $"{waiting} to run" && !jobs.PicksOn && !jobs.Done, $"the clean-ups say \"{jobs.Todo}\", \"{jobs.Act}\", \"{jobs.Figure}\"");
            Is(MainWindow.ApplyWords(2, 2) == "Run 2 clean-ups" && MainWindow.ApplyWords(1, 1) == "Run 1 clean-up" && MainWindow.ApplyWords(5, 2) == "Apply 5 recommended", "the apply button's words are wrong");
            cfg.CleanedAt = DateTime.Now; w.CheckOpen("home"); await settle(w); w.CheckOpen("debloat:Safe"); await settle(w);
            jobs = w.CheckGroups.Single(g => g.Title == "One-time clean-ups");
            Is(jobs.Done && jobs.Picks == "All done" && jobs.PicksOn && jobs.Todo == "" && !((string)w.PageApplyBtn.Content).StartsWith("Run"), $"after a clean the clean-ups say \"{jobs.Todo}\", \"{jobs.DoneSays}\", the button \"{w.PageApplyBtn.Content}\"");
        }
        finally { cfg.CleanedAt = cleaned; w.CheckOpen("home"); await settle(w); }

        // the Debloat apps page has the same row of tabs, and it leads back
        w.CheckOpen("winapps"); await settle(w);
        var apps = LogicalOf<DebloatAppsPage>(w.PageHost)!;
        Is(apps.Tabs.Items.Count == 4 && apps.Tabs.Items.OfType<MainWindow.RailItem>().Single(r => r.Selected).Key == "winapps", "Debloat apps has other tabs");
        // groups with nothing in them share one section at the bottom, and nothing of them is anywhere else
        for (var i = 0; i < 40 && apps.Deck.Sections.Count == 0; i++) { await Task.Delay(100); await settle(w); }
        var groups = apps.Deck.Sections.Cast<SectionVM>().ToList();
        Is(groups.Count > 0 && groups.SkipLast(1).All(s => s.Title != "Nothing to remove") && groups.Where(s => s.Title != "Nothing to remove").All(s => s.Items.Count > 0 && s.Items.All(i => i is WinAppVM or RowHead)), "Debloat apps shows an empty group by itself");
        if (groups.Count > 0 && groups[^1].Title == "Nothing to remove")
        {
            var names = groups[^1].Items.Cast<RowNote>().Select(n => n.Title).ToList();
            Is(names.Count > 0 && names.Distinct().Count() == names.Count && !groups.Any(s => names.Contains(s.Title)) && groups[^1].About.StartsWith(names[0]), "Nothing to remove lists " + string.Join(", ", names));
        }
        foreach (var s in groups.Where(s => s.Title != "Nothing to remove"))
        {
            var (kept, locked) = (s.Items.OfType<WinAppVM>().Count(a => a.Def.Tier == RemoveTier.Core), s.Items.OfType<WinAppVM>().Count(a => a.Locked));
            string Heads() => string.Join(", ", s.Items.OfType<RowHead>().Select(h => $"{h.Text} {h.Count}"));
            Is(s.Title == "Removed" || Heads() == string.Join(", ", new[] { kept > 0 ? $"Best kept {kept}" : "", locked > 0 ? $"Required {locked}" : "" }.Where(t => t != "")), $"{s.Title} has the small headings {Heads()}");
        }
        w.CheckPickTab(apps.Tabs.Items.OfType<MainWindow.RailItem>().Single(r => r.Key == "Advanced")); await settle(w);
        Is(w.TweakPanel.IsVisible && w.PageTabs.Items.OfType<MainWindow.RailItem>().Single(r => r.Selected).Key == "Advanced", "the Advanced tab on Debloat apps doesn't open Advanced");
        w.CheckPickTab(w.PageTabs.Items.OfType<MainWindow.RailItem>().Single(r => r.Key == "winapps")); await settle(w);
        Is(apps.IsVisible, "the Debloat apps tab doesn't open Debloat apps");
    }

    /// <summary>What a row keeps behind its arrow, the colours behind "Custom colour", and the rows that open with a click anywhere.</summary>
    /// <summary>What to know about a row is a mark on every page: one with words in its box, a name for a screen reader, and no tick when it is clicked.</summary>
    public static async Task Marks(MainWindow w, List<string> problems, Func<Window, Task> settle)
    {
        void Is(bool ok, string what) { if (!ok) problems.Add(what); }
        string InBox() => string.Join("|", LogicalTexts((DependencyObject)RowMark.Box.Content));
        static IEnumerable<string> LogicalTexts(DependencyObject at) => LogicalTreeHelper.GetChildren(at).OfType<DependencyObject>().SelectMany(c => c is TextBlock t ? new[] { t.Text } : LogicalTexts(c));
        var kinds = new HashSet<string>();
        foreach (var page in new[] { "gaming", "privacy", "power", "updates", "customize", "debloat:Safe", "debloat:Advanced", "custom:fresh", "winapps", "startup", "utilities", "cleaner", "drivers" })
        {
            w.CheckOpen(page); await settle(w);
            w.CheckDeckNow?.OpenAll(); await settle(w);
            var marks = Under<RowMark>(w).Where(m => m.IsVisible).ToList();
            foreach (var m in marks)
            {
                kinds.Add(m.Kind);
                m.Fill();
                var box = InBox();
                Is(box.StartsWith(m.Word) && (m.Says.Length == 0 || box.Contains(m.Says)) && (m.More.Length == 0 || box.Contains(m.More)), $"{page}: the box of {m.Word} says {box}");
                Is(m.Says.Length > 12 || page == "drivers" || page == "startup", $"{page}: the mark {m.Word} explains nothing");
                Is(m.Drawn.Length > 0 && (m.Kind == "warn") == (m.Drawn == "\uE7BA") , $"{page}: {m.Word} ({m.Kind}) has the wrong drawing");
                Is(m.Focusable == (m.Kind == "warn") && System.Windows.Automation.AutomationProperties.GetName(m) == m.Word, $"{page}: {m.Word} can't be read with the keyboard or a screen reader");
            }
            foreach (var row in Under<FrameworkElement>(w).Where(r => r.IsVisible && r.DataContext is TweakVM { LabelKind: "warn" } && r is Grid g && g.GetType().Name == "RowGrid"))
                Is(Under<RowMark>(row).Any(m => m.IsVisible && m.Kind == "warn"), $"{page}: {((TweakVM)row.DataContext).Title} doesn't show that it has a downside");
            foreach (var row in Under<CheckBox>(w).Where(c => c.IsVisible && c.DataContext is CustomRowVM { MarkKind: "warn", HasTag: true }))
                Is(marks.Any(m => m.DataContext == row.DataContext && m.Kind == "warn" && m.Says.Length > 12), $"{page}: {((CustomRowVM)row.DataContext).Title} doesn't show that it has a downside");
            // the T.T.U mark: on every recommended row and on no other, lit exactly when it is on
            var stamps = Under<PickMark>(w).Where(m => m.IsVisible).ToList();
            foreach (var v in Under<Border>(w).Where(b => b.IsVisible && b.Name == "Key").Select(b => b.DataContext).OfType<TweakVM>().Distinct())
            {
                var own = stamps.Where(m => m.DataContext == v).ToList();
                Is(own.Count == (v.V.Fit == Fit.Recommended ? 1 : 0), $"{page}: {v.Title} has {own.Count} marks, and is {v.V.Fit}");
                Is(own.All(m => m.Lit == (v.IsOn || v.Ran) && m.Says.StartsWith("Recommended") && m.ActualWidth is > 20 and < 40), $"{page}: the mark of {v.Title} is wrong");
            }
            foreach (var drop in Under<System.Windows.Controls.Primitives.ToggleButton>(w).Where(d => d.Name == "Drop" && d.DataContext is ChoiceVM).Select(d => (ChoiceVM)d.DataContext).Distinct())
                Is(stamps.Count(m => m.DataContext == drop) == (drop.HasPick ? 1 : 0) && stamps.Where(m => m.DataContext == drop).All(m => m.Lit == !drop.PickLeft), $"{page}: the mark of {drop.Title} is wrong");
            w.CheckDeckNow?.CloseAll(); await settle(w);
        }
        Is(new[] { "warn", "good", "info" }.All(kinds.Contains), $"only the marks {string.Join(", ", kinds)} were seen");
        // a click opens the box and leaves the tick alone
        w.CheckOpen("custom:fresh"); await settle(w);
        w.CheckDeckNow?.OpenAll(); await settle(w);
        if (Under<RowMark>(w).FirstOrDefault(m => m.IsVisible && m.Kind == "warn" && m.DataContext is CustomRowVM { Blocked: false }) is { } one)
        {
            var (vm, was) = ((CustomRowVM)one.DataContext, ((CustomRowVM)one.DataContext).Ticked);
            one.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
            Is(vm.Ticked == was && RowMark.Box.IsOpen, "a click on a mark ticks its row, or opens no box");
            RowMark.Box.IsOpen = false;
            w.CheckDeckNow?.CloseAll(); await settle(w);
        }
        else Is(false, "no warning to click on Custom setup");
    }

    public static async Task Folds(MainWindow w, List<string> problems, Func<Window, Task> settle)
    {
        void Is(bool ok, string what) { if (!ok) problems.Add(what); }
        // an app update: its versions and Update in the row, the notes and Skip behind the arrow
        w.CheckOpen("apps:updates"); await settle(w);
        var apps = LogicalOf<AppsPage>(w.PageHost)!;
        var rows = Under<ContentPresenter>(apps).Where(p => p.Content is UpdateVM).GroupBy(p => p.Content).Select(g => g.First()).ToList();
        Is(rows.Count >= 4, $"{rows.Count} updates are shown");
        foreach (var r in rows)
        {
            var vm = (UpdateVM)r.Content;
            string Keys() => string.Join(",", Under<Button>(r).Select(b => b.Content as string ?? System.Windows.Automation.AutomationProperties.GetName(b)));
            vm.ShowInfo = false; await settle(w);
            Is(Keys() == (vm.Skipped ? "Show again" : "Update"), $"{vm.Name}, closed, has the buttons {Keys()}");
            Is(Under<TextBlock>(r).Any(t => t.Text == vm.To) && Under<TextBlock>(r).Any(t => t.Text == vm.Line), $"{vm.Name} doesn't show its version or what is happening");
            var arrow = Under<System.Windows.Controls.Primitives.ToggleButton>(r).Single();
            arrow.IsChecked = true; await settle(w);
            Is(vm.ShowInfo && Keys().Contains("What's new") == vm.HasNews && Keys().Contains("Skip this app") == !vm.Skipped, $"{vm.Name}, open, has the buttons {Keys()}");
            arrow.IsChecked = false;
        }
        Is(new UpdateVM(new("A.B", "B", "1", "2", "winget"), false) { Phase = "It's open." }.Line == "It's open.", "what went wrong with an update isn't in its row");

        // the colours: closed until asked for, and a search finds what is behind the arrow
        w.CheckOpen("settings:Appearance"); await settle(w);
        w.ColourOpen.IsChecked = false; await settle(w);
        Is(!w.HueBar.IsVisible && !w.AccentHex.IsVisible && w.SwatchRow.IsVisible, "the colour bars show before they are asked for");
        w.ColourOpen.IsChecked = true; await settle(w);
        Is(w.HueBar.IsVisible && w.RichBar.IsVisible && w.BrightBar.IsVisible && w.AccentHex.IsVisible, "Custom colour doesn't open the bars and the code");
        w.ColourOpen.IsChecked = false;
        w.SetSearch.Text = "richness"; await settle(w);
        Is(w.RichBar.IsVisible && !w.BrightBar.IsVisible, "a search for richness doesn't find its bar");
        w.SetSearch.Text = ""; await settle(w);
        Is(!w.RichBar.IsVisible && w.SwatchRow.IsVisible, "after a search the bars stay open");

        // what stopped working: the arrow has the row's name, and it opens the topic
        w.CheckOpen("utilities:trouble"); await settle(w);
        var tools = LogicalOf<UtilitiesPage>(w.PageHost)!;
        var topics = Under<ContentPresenter>(tools).Where(p => p.Content is TroubleVM).GroupBy(p => p.Content).Select(g => g.First()).ToList();
        Is(topics.Count > 20 && topics.All(t => Under<Button>(t).Single() is { Focusable: true } b && System.Windows.Automation.AutomationProperties.GetName(b) == ((TroubleVM)t.Content).Title), "a topic has no arrow with its name");
        if (topics.Count > 0)
        {
            var first = (TroubleVM)topics[0].Content;
            var row = Under<Border>(topics[0]).First();
            row.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
            await settle(w);
            Is(Under<ContentPresenter>(tools).Any(p => p.Content is PickedVM v && v.Title == first.Title), "a click on a topic doesn't open it");
        }

        // System info: two beside each other where there is room
        w.CheckOpen("system"); await settle(w);
        w.CheckDeckNow!.OpenAll(); await settle(w);
        var grids = Under<AdaptiveGrid>(w.SpecList).Where(g => g.Columns == 2 && g.Children.Count > 1).ToList();
        Is(grids.Count > 3 && grids.All(g => g.ActualWidth < 860 || AdaptiveGrid.GetHalf(g.Children[1]) == RowHalf.Right), "System info leaves half of a section empty");

        // progress: what a driver install says
        Is(TrapShack.Ui.Drivers.DriversPage.StageOf("Realtek Audio", "Installing", 2, 3) == "2 of 3: Realtek Audio, installing" && TrapShack.Ui.Drivers.DriversPage.StageOf("Realtek Audio", "Installing", 1, 1) == "Realtek Audio, installing", "the line of a driver install is wrong");
        w.CheckOpen("home"); await settle(w);
    }

    static IEnumerable<T> Under<T>(DependencyObject at) where T : FrameworkElement
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(at); i++)
        {
            var c = System.Windows.Media.VisualTreeHelper.GetChild(at, i);
            if (c is UIElement { IsVisible: false }) continue;
            if (c is T t) yield return t;
            foreach (var d in Under<T>(c)) yield return d;
        }
    }

    /// <summary>
    /// Every page made of sections: all closed at first, opening one closes the other, Open all and Close all, and a search that opens
    /// what it finds and puts everything back. What a page's main button counts doesn't depend on what is open.
    /// </summary>
    public static async Task Decks(MainWindow w, List<string> problems, Func<Window, Task> settle)
    {
        // on the first visit every section of a page is closed
        foreach (var key in new[] { "gaming", "customize", "power", "debloat:Safe", "debloat:Advanced" })
        {
            w.CheckOpen(key); await settle(w);
            var open = w.CheckGroups.Where(g => g.Open).Select(g => g.Title).ToList();
            if (w.CheckGroups.Count > 1 && open.Count > 0) problems.Add($"{key}: the first visit opens \"{string.Join(", ", open)}\"");
        }
        void Is(bool ok, string what) { if (!ok) problems.Add(what); }
        // a section of settings: what is recommended comes first, nothing is lost, and its header lines up with its rows
        void Parts(MainWindow.PaneGroup g, Section shown, string key)
        {
            static bool Pick(object r) => r is TweakVM v ? v.V.Fit == Fit.Recommended : ((ChoiceVM)r).Options.Any(o => o.IsPick);
            var at = $"{key}, {g.Title}";
            var laid = g.Laid; var rows = laid.Where(r => r is not PartHead).ToList(); var heads = laid.OfType<PartHead>().ToList();
            Is(rows.Count == g.Items.Count && rows.ToHashSet().SetEquals(g.Items), $"{at}: a setting is missing or there twice");
            Is(g.Items.All(r => Pane.RowOf(shown, r) is { ActualHeight: > 20 }), $"{at}: a setting has no row");
            if (g.Title != SectionTexts.Missing)
            {
                var picks = rows.TakeWhile(Pick).Count();
                Is(picks == rows.Count(Pick), $"{at}: something optional comes before something recommended");
                Is(heads.Count == (rows.Count >= 4 && picks > 0 && picks < rows.Count ? 2 : 0), $"{at}: {heads.Count} lines between {picks} recommended and {rows.Count - picks} optional settings");
                if (heads.Count == 2)
                {
                    var free = rows.Skip(picks).OfType<TweakVM>().Where(v => !v.T.OneShot && v.FitKind != "Unavailable").ToList();
                    Is(ReferenceEquals(laid[picks + 1], heads[1]) && heads.All(h => h.Count == "") && (free.Count == 0 || g.Rest.StartsWith($"{free.Count(v => v.IsOn)} of {free.Count} ")), $"{at}: its header says {g.Picks} and {g.Rest}");
                }
                Is(!(g.Free && g.Title == SectionTexts.Danger), $"{at}: is called optional");
                Is(!g.Free || picks == 0, $"{at}: says Optional with {picks} recommended");
            }
            Is(new[] { g.Done, g.Free, g.Todo.Length > 0 }.Count(x => x) <= 1, $"{at}: says two things at once");
            var words = Under<TextBlock>(shown).Where(t => t.IsVisible && t.ActualWidth > 0).ToList();
            // no bar: what is recommended and what is optional each in a few words, and a lit mark only when nothing is left
            var left = w.StillToApply(g.Has); var some = w.RecommendedSet(g.Has).Count;
            Is(!Under<LevelLine>(shown).Any(l => l.IsVisible), $"{at}: has a bar");
            Is(g.PicksOn == (some > 0 && left.Count == 0) && (g.Picks.Length > 0) == (some > 0), $"{at}: says \"{g.Picks}\" with {left.Count} of {some} left");
            Is((g.Title == SectionTexts.Missing) == (g.Picks + g.Rest == ""), $"{at}: says \"{g.Picks}\" and \"{g.Rest}\"");
            foreach (var (name, text) in new[] { ("PickText", g.Picks), ("RestText", g.Rest) })
                Is(words.Count(t => t.Name == name && t.Text == text && t.TextTrimming == TextTrimming.None) == (text.Length > 0 ? 1 : 0), $"{at}: \"{text}\" isn't in its header");
            Is(!words.Any(t => t.DataContext is TweakVM v && t.Text.Length > 0 && t.Text == v.Label), $"{at}: a row writes out what its mark says");
        }
        // the same in a small window, where the columns are narrower
        var (wide, high) = (w.Width, w.Height);
        (w.Width, w.Height) = (1100, 760); await settle(w); await Task.Delay(300);
        foreach (var key in new[] { "gaming", "power", "debloat:Advanced" })
        {
            w.CheckOpen(key); await settle(w); await Task.Delay(250);
            if (w.CheckDeckNow is not { } small) { problems.Add($"{key}: no sections in a small window"); continue; }
            Is(PageFit.GetSmall(small.Shown(small.Sections[0])!), "a window of 1100 wide isn't a small one");
            small.OpenAll(); await settle(w);
            foreach (var g in small.Sections.OfType<MainWindow.PaneGroup>()) Parts(g, small.Shown(g)!, key + " in a small window");
            small.CloseAll(); await settle(w);
        }
        // the short names on the Temperatures cards stay on one line, small window or not
        async Task OneLine(string at)
        {
            w.CheckOpen("temps:600"); await settle(w); await Task.Delay(250);
            var names = Under<TextBlock>(w).Where(t => t.IsVisible && t.DataContext is MonitorStat s && t.Text == s.Label && t.Text is "Load" or "Clock" or "Power" or "VRAM" or "In use").ToList();
            Is(names.Any(t => t.Text == "VRAM"), $"Temperatures {at}: no graphics card with its memory");
            foreach (var t in names) Is(t.ActualHeight < t.FontSize * 1.9, $"Temperatures {at}: \"{t.Text}\" is broken over two lines");
        }
        await OneLine("in a small window");
        (w.Width, w.Height) = (wide, high); await settle(w);
        await OneLine("in a normal window");
        // a setting that stops being recommended while the app is open moves to the other part, and back
        w.CheckOpen("gaming"); await settle(w);
        if (w.CheckDeckNow is { } live && live.Sections.OfType<MainWindow.PaneGroup>().First(g => g.Laid.OfType<PartHead>().Any()) is var group)
        {
            live.OpenAll(); await settle(w);
            var moved = group.Laid.OfType<TweakVM>().First(v => v.V.Fit == Fit.Recommended); var verdict = moved.V;
            double At(object row) => Pane.RowOf(live.Shown(group)!, row)!.TranslatePoint(default, live.Shown(group)!).Y;
            var before = At(moved);
            moved.SetVerdict(new Verdict(Fit.Optional, "")); group.Refresh(0, 5); await settle(w);
            Is(At(moved) > before + 60, $"{moved.Title} is no longer recommended and stays among what is");
            Parts(group, live.Shown(group)!, "gaming after a change");
            moved.SetVerdict(verdict); group.Refresh(0, 5); await settle(w);
            Is(Math.Abs(At(moved) - before) < 1, $"{moved.Title} is recommended again and doesn't go back");
            live.CloseAll(); await settle(w);
        }
        foreach (var key in new[] { "gaming", "customize", "power", "notifications", "debloat:Safe", "debloat:Advanced", "winapps", "cleaner", "drivers:saved", "startup", "apps", "utilities", "restore", "health", "fps", "system", "settings" })
        {
            w.CheckOpen(key); await settle(w); await Task.Delay(250); await settle(w);
            if (w.CheckDeckNow is not { } deck) { problems.Add($"{key}: not made of sections"); continue; }
            // what the page is opened for has no header and is always in view; only these four pages have that, and everything else starts closed
            void AlwaysThere(string when) => Is(deck.Sections.Where(s => s.Shown && s.Flat).All(s => s.Open && s.Solo), $"{key}: {when}, what the page is opened for is closed");
            Is(deck.Sections.Count(s => s.Shown && s.Flat) <= (key is "restore" or "health" or "fps" or "drivers:saved" ? 1 : 0), $"{key}: a section is always open that shouldn't be");
            AlwaysThere("at first");
            var shown = deck.Sections.Where(s => s.Shown && !s.Flat).ToList();
            if (shown.Count == 0) { problems.Add($"{key}: no section shows"); continue; }
            string Open() => string.Join(", ", deck.Sections.Where(s => s.Shown && s.Open && !s.Flat).Select(s => s.Key));
            if (shown.Count == 1) { Is(shown[0].Solo && shown[0].Open, $"{key}: the only section has a header, or is closed"); continue; }
            Is(Open() == "", $"{key}: these start open: {Open()}");
            // the list at the left finds its size once and then rests
            foreach (var row in Under<SideColumn>(w))
            {
                var before = row.Measured; await Task.Delay(120); await settle(w);
                Is(row.Measured - before <= 2, $"{key}: the list at its left was measured {row.Measured - before} times while nothing happened");
            }
            // an icon of its own for each; the cleaner's browsers and players share theirs, they are of one kind
            if (key != "cleaner")
                foreach (var twins in shown.Select(s => deck.Shown(s)!).GroupBy(s => s.Glyph is "\uE71D" ? "start" : s.Glyph is "\uE8FD" ? "list" : s.Glyph is "\uE950" ? "chip" : s.Glyph).Where(g => g.Count() > 1))
                    problems.Add($"{key}: {string.Join(" and ", twins.Select(s => s.Title))} have the same icon");
            // one left and one right edge for the whole page: the cards, the line above them, "Open all" and the note under them
            var card = deck.Shown(shown[0])!;
            double Left(FrameworkElement e) => e.TranslatePoint(default, w.RootGrid).X; double Right(FrameworkElement e) => e.TranslatePoint(new Point(e.ActualWidth, 0), w.RootGrid).X;
            double cardLeft = Left(card), cardRight = Right(card);
            foreach (var note in Under<TextBlock>(w).Where(t => t.IsVisible && t.Text.Length > 0 && ReferenceEquals(t.Style, t.TryFindResource("PageFoot"))))
                Is(Math.Abs(Left(note) - cardLeft) <= 1.1, $"{key}: \"{note.Text}\" starts at {Left(note):0.0}, the cards at {cardLeft:0.0}");
            // one line over the list: its heading starts where the cards do, and what there is to say comes right after it, level with it
            var work = Workspace.Of(card)!;
            var heads = Under<TextBlock>(work).Where(t => t.IsVisible && t.Name == "Beside").ToList();
            Is(heads.Count == 1 && heads[0].Text == work.Title && Math.Abs(Left(heads[0]) - cardLeft) <= 2.5, $"{key}: the heading over the list isn't where the cards start");
            double Mid(FrameworkElement e) => e.TranslatePoint(new Point(0, e.ActualHeight / 2), w.RootGrid).Y;
            foreach (var note in Under<TextBlock>(work).Where(t => t.IsVisible && t.Text.Length > 0 && ReferenceEquals(t.Style, t.TryFindResource("PageBarText")) && !PageFit.GetInset(t)))
                Is(heads.Count == 1 && Left(note) - Right(heads[0]) is > 8 and < 24 && Math.Abs(Mid(note) - Mid(heads[0])) <= 3, $"{key}: \"{note.Text}\" isn't beside the heading");
            // what a finding means is read beside the list, so its arrow is only there for something else to do
            foreach (var arrow in Under<ToggleButton>(w).Where(t => t.Name == "Arrow"))
                Is(!work.Reads || !arrow.IsVisible || arrow.DataContext is HealthRowVM { HasSecond: true } or FpsRowVM { HasSecond: true }, $"{key}: an arrow opens nothing");
            Is(Under<StatCard>(w).Where(s => s.IsVisible).All(s => s.Figure.Length > 0 && s.Says.Length > 0), $"{key}: a box on top says nothing");
            foreach (var all in Under<Button>(w).Where(b => b.IsVisible && b.Content as string is "Expand all" or "Collapse all").SelectMany(Under<TextBlock>))
                Is(Math.Abs(Right(all) - cardRight) <= 1.6, $"{key}: \"Open all\" ends at {Right(all):0.0}, the cards at {cardRight:0.0}");
            var quiet = shown.Select(s => deck.Shown(s)!.Quiet).ToList();
            Is(quiet.SequenceEqual(quiet.OrderBy(q => q)), $"{key}: a section with nothing in it comes before one with something");
            async Task Press(ISection s) { var head = deck.Shown(s)!.Head!; head.IsChecked = head.IsChecked != true; head.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await settle(w); }
            Button? Main() => ((FrameworkElement?)w.PageHost.Children.OfType<ISectionPage>().FirstOrDefault(p => ((UIElement)p).IsVisible) ?? w.TweakPanel) is { IsVisible: true } page
                ? Under<Button>(page).FirstOrDefault(b => ReferenceEquals(b.Style, b.TryFindResource("RecommendButton"))) : null;
            var says = Main()?.Content as string;
            deck.CloseAll(); await settle(w);
            await Press(shown[0]); Is(Open() == shown[0].Key, $"{key}: after opening {shown[0].Key}, open are: {Open()} ({deck.Shown(shown[0])?.Open}, {deck.Sections.Contains(shown[0])}, {deck.Shown(shown[0])?.Head?.IsChecked})");
            await Press(shown[1]); Is(Open() == shown[1].Key, $"{key}: opening {shown[1].Key} leaves open: {Open()}");
            deck.OpenAll(); await settle(w);
            foreach (var s in deck.Sections.Where(s => s.Shown).Select(s => deck.Shown(s)!))
                Is(Math.Abs(Right(s) - cardRight) < 0.6 && Math.Abs(Left(s) - cardLeft) < 0.6, $"{key}: {s.Title} open goes from {Left(s):0.0} to {Right(s):0.0}, closed from {cardLeft:0.0} to {cardRight:0.0}");
            foreach (var g in deck.Sections.OfType<MainWindow.PaneGroup>()) Parts(g, deck.Shown(g)!, key);
            Is(deck.Sections.Where(s => s.Shown).All(s => s.Open), $"{key}: Open all leaves one closed");
            Is(Main()?.Content as string == says, $"{key}: its button says \"{says}\" with everything closed, \"{Main()?.Content}\" with everything open");
            deck.CloseAll(); await settle(w); Is(Open() == "", $"{key}: Close all leaves open: {Open()}"); AlwaysThere("after Collapse all");
            // the page's own search
            await Press(shown[1]);
            var root = (DependencyObject?)w.PageHost.Children.OfType<ISectionPage>().FirstOrDefault(p => ((UIElement)p).IsVisible)
                ?? (w.SystemPanel.IsVisible ? w.SystemPanel : w.SettingsPanel.IsVisible ? w.SettingsPanel : w.TweakPanel);
            if (Under<SearchSpot>(root).SelectMany(Under<TextBox>).FirstOrDefault() is not { } box) { problems.Add($"{key}: no search box"); continue; }
            var words = shown[^1] is Section last ? last.Title : ((SectionVM)shown[^1]).Title;
            box.Text = words; await settle(w); await Task.Delay(60); await settle(w);
            var found = deck.Sections.Where(s => s.Shown).ToList();
            Is(found.Count > 0 && found.All(s => s.Open), $"{key}: searching \"{words}\" shows {found.Count} sections, {found.Count(s => !s.Open)} of them closed");
            box.Text = "zzqx"; await settle(w); await Task.Delay(60); await settle(w);
            Is(!deck.Sections.Any(s => s.Shown) && Under<EmptyNote>(root).Any(), $"{key}: a search that finds nothing doesn't say so");
            box.Text = ""; await settle(w); await Task.Delay(60); await settle(w);
            Is(Open() == shown[1].Key, $"{key}: after a search, open are: {Open()}");
            deck.CloseAll();
        }
        // a link to a part of Settings opens that part only, and shows its row
        foreach (var (link, section, row) in new[] { ("settings:Appearance", w.SetAppearance, (FrameworkElement?)null), ("settings:Profiles", w.SetProfiles, null), ("settings:Safety", w.SetSafety, w.RowQuestion), ("settings:heat", w.SetSafety, w.RowHeat), ("settings:Updates", w.SetUpdates, w.RowUpdate) })
        {
            ((IPageHost)w).GoTo(link); await settle(w);
            Is(w.CheckDeckNow!.Sections.Where(s => s.Open).SequenceEqual(new ISection[] { section }), $"{link} opens something else");
            if (row == null) continue;
            var y = row.TranslatePoint(new Point(), w.SettingsScroll).Y;
            Is(y >= -1 && y + row.ActualHeight <= w.SettingsScroll.ViewportHeight + 1, $"{link} shows its row at {y:0}");
        }
        // every startup program is in exactly one section
        w.CheckOpen("startup"); await settle(w);
        var startup = LogicalOf<StartupPage>(w.PageHost)!;
        const System.Reflection.BindingFlags own = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        List<StartupVM> Of(string field) => (List<StartupVM>)typeof(StartupPage).GetField(field, own)!.GetValue(startup)!;
        var listed = startup.Deck.Sections.OfType<Section>().SelectMany(ListsIn).SelectMany(l => l.Items.OfType<StartupVM>()).ToList();
        Is(listed.Count > 0 && listed.Distinct().Count() == listed.Count && listed.ToHashSet().SetEquals(Of("_all").Concat(Of("_removed"))), $"Startup apps: {Of("_all").Count + Of("_removed").Count} programs, {listed.Count} rows for {listed.Distinct().Count()} of them");
    }

    static IEnumerable<ItemsControl> ListsIn(DependencyObject at) => LogicalTreeHelper.GetChildren(at).OfType<DependencyObject>().SelectMany(c => c is ItemsControl l ? new[] { l } : ListsIn(c));

    static T? LogicalOf<T>(DependencyObject at) where T : DependencyObject => at as T ?? LogicalTreeHelper.GetChildren(at).OfType<DependencyObject>().Select(LogicalOf<T>).FirstOrDefault(x => x != null);

    /// <summary>The list with ticks before an apply or undo: nothing missing, nothing twice, and only what is ticked comes back.</summary>
    static void Picks(MainWindow w, Action<bool, string> Is)
    {
        var all = w.RecommendedSet(null).OrderBy(v => v.T.OneShot ? 1 : 0).ToList();
        var ask = new PickWindow(w.ApplyQuestion(all, false, false), all);
        var rows = ask.CheckGroups.SelectMany(g => g.Rows).ToList();
        Is(all.Count > 100 && rows.Count == all.Count && rows.Select(r => r.Vm).ToHashSet().SetEquals(all), "the list before Apply recommended isn't what it applies");
        Is(ask.CheckGroups.All(g => !g.Open && g.About.Length > 0 && g.Glyph.Length > 0) && ask.CheckGroups[^1].Title == PickList.CleanUps && ask.CheckGroups.Select(g => g.Title).Distinct().Count() == ask.CheckGroups.Count, "the sections of the list before an apply");
        Is(ask.Result().Settings.SequenceEqual(all) && ask.Result().Forget.Count == 0 && (string)ask.PrimaryButton.Content == $"Apply {all.Count}", "with everything ticked, everything is applied in its own order");

        var (first, second) = (ask.CheckGroups[0], ask.CheckGroups[1]);
        first.Rows[0].Picked = false;
        Is(first.All == null && ask.ForgetBox.Visibility == Visibility.Visible && ask.Result() is { Forget.Count: 0 } one && one.Settings.Count == all.Count - 1 && !one.Settings.Contains(first.Rows[0].Vm), "one unticked setting is still applied, or forgotten without asking");
        ask.ForgetBox.IsChecked = true;
        Is(ask.Result().Forget.SequenceEqual(new[] { first.Rows[0].Vm }), "the unticked one isn't the one that stops being recommended");
        first.All = true;
        Is(first.All == true && ask.ForgetBox.Visibility != Visibility.Visible && ask.Result().Forget.Count == 0, "a click on the dash doesn't tick the rest");
        second.All = false;
        Is(second.Count == 0 && ask.Result().Settings.Count == all.Count - second.Rows.Count && (string)ask.PrimaryButton.Content == $"Apply {all.Count - second.Rows.Count}", "unticking a section leaves some of it in");
        foreach (var g in ask.CheckGroups.Where(g => g.Count > 0)) g.All = false;
        Is(!ask.PrimaryButton.IsEnabled && ask.ForgetBox.Visibility != Visibility.Visible, "with nothing ticked there is still something to press");
        ask.Close();

        // ---- what can be added: every setting that is off and works here, once, and nothing ticked beforehand
        var shelf = w.ShelfFor(null, all);
        Is(shelf.Optional.All(v => !v.IsOn && !v.T.OneShot && v.V.Fit != Fit.Unavailable && !all.Contains(v)) && shelf.Optional.Distinct().Count() == shelf.Optional.Count, "something that is on, missing or in the list already can be added");
        shelf = shelf with { Optional = w.CheckAll.Where(v => !v.T.OneShot && !all.Contains(v)).ToList() };   // as if none of them were on
        ask = new PickWindow(w.ApplyQuestion(all, false, false, shelf), all, shelf);
        var extras = ask.CheckMore.SelectMany(g => g.Rows).ToList();
        PickRow Row(string id) => extras.Single(r => r.Vm.T.Id == id);
        Is(extras.Count == shelf.Optional.Count && extras.All(r => !r.Picked) && ask.Result().Settings.SequenceEqual(all), "an optional setting is ticked before you tick it");
        Is(ask.CheckMore.All(g => !g.Whole && g.About.Length > 0) && ask.CheckMore[0].Title == PickList.Security && ask.CheckMore[0].Rows.Any(r => r.Vm.T.Id == "opt.no-memory-integrity") && ask.CheckMore[0].Rows.Any(r => r.Vm.T.Id == "opt.no-virtualization-based-security")
            && ask.CheckMore[1].Rows.Any(r => r.Vm.T.Id == "browsers.edge-remove") && ask.CheckMore[1].Rows.Any(r => r.Vm.T.Id == "debloat.onedrive"), "VBS, Memory Integrity, Edge and OneDrive aren't on top of the optional ones");
        // Customization is in the sections of its own page, last and under its name, so no section is endless
        var custom = ask.CheckMore.SkipWhile(g => g.Over.Length == 0).ToList();
        Is(custom.Count > 5 && custom[0].Over == "Customization" && custom.Skip(1).All(g => g.Over == "") && custom.SelectMany(g => g.Rows).All(r => r.Vm.PageKey == "customize")
            && ask.CheckMore.Except(custom).SelectMany(g => g.Rows).All(r => r.Vm.PageKey != "customize") && ask.CheckMore.Max(g => g.Rows.Count) < 60 && ask.CheckMore.Select(g => g.Title).Distinct().Count() == ask.CheckMore.Count, "Customization isn't split into its own sections under Optional");
        // a profile made of ticks: how this PC would be after it, and never a one-time job
        var into = w.OnWith(ask.Result().Settings).ToHashSet();
        Is(all.Where(v => !v.T.OneShot).All(v => into.Contains(v.T.Id)) && all.Where(v => v.T.OneShot).All(v => !into.Contains(v.T.Id)) && ask.SaveBtn.Visibility == Visibility.Visible, "a profile made of ticks isn't what is ticked");
        Is(w.OnWith(Array.Empty<TweakVM>()).ToHashSet().SetEquals(w.CheckAll.Where(v => v.IsOn && !v.T.OneShot).Select(v => v.T.Id)), "a profile without ticks isn't what is on");
        // whatever asks before its own switch turns it on says the same here, once it is ticked
        foreach (var r in extras) Is((r.Vm.T.Confirm == null && r.Vm.V.Fit != Fit.Caution && r.Vm.T.Risk != Risk.Advanced || r.Warn.Length > 20) && r.Says == "", $"{r.Vm.T.Id}: no warning before it is added");
        Row("opt.no-memory-integrity").Picked = true;
        Is(Row("opt.no-memory-integrity").Says.Contains("anti-cheats") && ask.Result() is { Added.Count: 1 } plus && plus.Settings.Count == all.Count + 1 && (string)ask.PrimaryButton.Content == $"Apply {all.Count + 1}", "an added setting isn't applied, or its warning doesn't show");
        ask.MoreKey.IsChecked = true; ask.ListKey.IsChecked = true;
        Is(ask.CheckShown[0].Title == PickList.Added && ask.CheckShown[0].Rows.Count == 1 && ask.CheckShown.Count == ask.CheckGroups.Count + 1, "what you added isn't on top of the list");
        // two that can't be on together: the last one ticked counts
        foreach (var pair in extras.Where(r => r.Vm.T.ChoiceGroup != null).GroupBy(r => r.Vm.T.ChoiceGroup).Where(g => g.Count() > 1).Select(g => g.Take(2).ToList()))
        {
            pair[0].Picked = true; pair[1].Picked = true;
            Is(!pair[0].Picked && pair[1].Says.Contains(pair[0].Title), $"{pair[1].Title}: two options of one drop-down can both be ticked");
        }
        Row("advanced.disable-ipv6").Picked = true;
        Is(ask.Result().Settings.All(v => v.T.Id != "network.prefer-ipv4"), "two settings that write the same value are both ticked");
        // search goes through both, never applies anything by itself, and says when something is done already
        foreach (var (word, id) in new[] { ("memory integrity", "opt.no-memory-integrity"), ("vbs", "opt.no-virtualization-based-security"), ("remove edge", "browsers.edge-remove"), ("onedrive", "debloat.onedrive") })
        {
            ask.FindBox.Text = word;
            Is(ask.CheckShown.Any(g => g.Rows.Take(8).Any(r => r.Vm.T.Id == id)), $"searching for {word} before an apply doesn't find {id}");
        }
        var on = shelf.On.FirstOrDefault();
        if (on != null) { ask.FindBox.Text = on.Title; Is(ask.EmptyText.Text.Contains("Already on") && ask.EmptyText.Text.Contains(on.Title), "a setting that is on already is simply not found"); }
        ask.FindBox.Text = "";
        Is(ask.CheckShown.Count == ask.CheckGroups.Count + 1, "clearing the search doesn't bring the list back");
        ask.Close();
        // with everything recommended on, it opens on what can be added
        ask = new PickWindow(w.ApplyQuestion(new List<TweakVM>(), false, false, shelf), new List<TweakVM>(), shelf);
        Is(ask.MoreKey.IsChecked == true && !ask.PrimaryButton.IsEnabled, "with nothing left to recommend the optional ones aren't shown");
        ask.Close();

        // Windows apps: every one once, by what removing it means, with what goes with it in view
        var apps = WinAppCatalog.All.Where(d => d.Tier != RemoveTier.Protected).Select(d => new WinAppVM(d)).ToList();
        ask = AppPicks.Window(apps);
        var listed = ask.CheckGroups.SelectMany(g => g.Rows).ToList();
        Is(listed.Count == apps.Count && listed.Select(r => (WinAppVM)r.Item!).ToHashSet().SetEquals(apps) && ask.Chosen<WinAppVM>().Count == apps.Count && (string)ask.PrimaryButton.Content == $"Remove {apps.Count}", "the list before removing apps isn't what it removes");
        foreach (var r in listed)
        {
            var g = ask.CheckGroups.Single(g => g.Rows.Contains(r));
            var app = (WinAppVM)r.Item!; var d = app.Def;
            Is((g.Title == AppPicks.Gone) == (d.Tier == RemoveTier.Perm) && (g.Title == AppPicks.Rest || g.Open) && (WinAppCatalog.LossOf(d) is not { } loss || r.Says == TrapShack.Ui.Words.Line(loss)) && (g.Title != AppPicks.Rest || !app.HasWarning), $"{r.Title}: the list before removing it doesn't say what it means");
            Is(DebloatAppsPage.OneApp(app) is var alone && alone.Title.Contains(r.Title) && (d.Tier == RemoveTier.Perm) == alone.Message.Contains("can't be brought back") && (WinAppCatalog.LossOf(d) is not { } lost || alone.Message.Contains(lost)), $"{r.Title}: the question for it alone doesn't say what it means");
        }
        listed[0].Picked = false;
        Is(ask.Chosen<WinAppVM>().Count == apps.Count - 1 && !ask.Chosen<WinAppVM>().Contains((WinAppVM)listed[0].Item!) && ask.ForgetBox.Visibility != Visibility.Visible && ask.SaveBtn.Visibility != Visibility.Visible, "an unticked app is still removed");
        ask.Close();
        // programs: every one once, and what other things need or what protects the PC says so in view
        ProgramVM Prog(string name) => new(new(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64, name, name, "Maker", "1", 0, null, null, null, "x", false));
        var programs = new[] { "Tool", "NVIDIA Graphics Driver 581.1", "Malwarebytes", "Microsoft Visual C++ 2015-2022 Redistributable (x64)" }.Concat(Enumerable.Range(0, 80).Select(i => "Program " + i)).Select(Prog).ToList();
        ask = ProgramPicks.Window(programs, new[] { "Lost" });
        listed = ask.CheckGroups.SelectMany(g => g.Rows).ToList();
        Is(listed.Count == programs.Count && ask.Chosen<ProgramVM>().ToHashSet().SetEquals(programs) && (string)ask.PrimaryButton.Content == $"Uninstall {programs.Count}", "the list before uninstalling isn't what it uninstalls");
        Is(listed.All(r => r.Says == Programs.Caution(((ProgramVM)r.Item!).Program.Kind)) && ask.CheckGroups.All(g => g.Open || g.Rows.All(r => r.Warn == "")) && ask.CheckGroups.Count == 4 && ask.CheckGroups[^1].Title == ProgramPicks.Usual, "what a program is needed for isn't in view before it goes");
        Is(ask.IntroText.Text.Contains("missing: Lost.") && ask.FootText.Text.Contains("one after another") && ask.FootText.Text.Contains("choose later"), "the question before uninstalling leaves something out");
        listed[0].Picked = false;
        Is(!ask.Chosen<ProgramVM>().Contains((ProgramVM)listed[0].Item!) && ask.Chosen<ProgramVM>().Count == programs.Count - 1, "an unticked program is still uninstalled");
        ask.Close();
        var cards = AppCatalog.All.Take(20).Select(a => new AppCardVM(a)).ToList();
        ask = ProgramPicks.Window(cards);
        Is(ask.Chosen<AppCardVM>().SequenceEqual(cards) && ask.CheckGroups.All(g => g.Open) && ask.FootText.Text.Contains("save your work"), "the list before uninstalling apps isn't what it uninstalls");
        ask.Close();
        // updates: every one once, what went wrong last time in view, and an unticked one isn't updated
        var newer = Enumerable.Range(0, 30).Select(i => new UpdateVM(new("Maker.App" + i, "App " + i, "1." + i, "2.0", "winget"), false)).ToList();
        ask = UpdatePicks.Window(newer, u => u.Name == "App 3" ? "It is open." : "");
        listed = ask.CheckGroups.SelectMany(g => g.Rows).ToList();
        Is(ask.Chosen<AppUpdate>().SequenceEqual(newer.Select(u => u.Update)) && ask.CheckGroups.All(g => g.Open) && listed[4].Sub == "1.4 to 2.0" && listed.Single(r => r.Says != "").Says == "Last time: It is open." && (string)ask.PrimaryButton.Content == "Update 30" && ask.FootText.Text.Contains("save your work"), "the list before updating isn't what it updates");
        listed[2].Picked = false;
        Is(ask.Chosen<AppUpdate>().Count == 29 && !ask.Chosen<AppUpdate>().Contains(newer[2].Update), "an unticked app is still updated");
        ask.Close();
        // repairs: every finding once with the harm it does, and an unticked one isn't repaired
        var wrong = MainWindow.ExampleFindings();
        ask = RepairPicks.Window(wrong);
        listed = ask.CheckGroups.SelectMany(g => g.Rows).ToList();
        Is(ask.Chosen<TweakDoctor.Finding>().ToHashSet().SetEquals(wrong) && ask.CheckGroups.All(g => g.Open && g.About.Length > 0) && ask.CheckGroups[0].Title == "Security" && listed.All(r => r.Item is TweakDoctor.Finding f && r.Sub == TrapShack.Ui.Words.Line(f.Problem) && (r.Label == "Needs a restart") == f.Restart), "the list before repairing isn't what it repairs, or doesn't say why");
        listed[0].Picked = false;
        Is(ask.Chosen<TweakDoctor.Finding>().Count == wrong.Count - 1 && !ask.Chosen<TweakDoctor.Finding>().Contains((TweakDoctor.Finding)listed[0].Item!), "an unticked problem is still repaired");
        ask.Close();
        // cleaning: only what is ticked and found, the most first, with the size on the button following the ticks
        var dirty = CleanerPage.CheckExample();
        var (skipped, empty) = (dirty[0].Rules[^1], dirty[1].Rules[^1]);
        skipped.Checked = false; empty.Scan = new CleanScan { Rule = empty.Rule };
        var due = dirty.SelectMany(c => c.Rules).Where(r => r.Checked && r.HasFound).ToList();
        ask = CleanPicks.Window(dirty, "Brave and Steam");
        listed = ask.CheckGroups.SelectMany(g => g.Rows).ToList();
        Is(due.Count > 8 && listed.Count == due.Count && ask.Chosen<CleanRuleVM>().ToHashSet().SetEquals(due) && !ask.Chosen<CleanRuleVM>().Contains(skipped) && !ask.Chosen<CleanRuleVM>().Contains(empty), "the list before a clean isn't what it deletes");
        Is((string)ask.PrimaryButton.Content == "Clean " + CleanScan.Format(due.Sum(r => r.Bytes)) && ask.CheckGroups.Select(g => g.Rows.Sum(r => r.Bytes)).SequenceEqual(ask.CheckGroups.Select(g => g.Rows.Sum(r => r.Bytes)).OrderByDescending(b => b)) && ask.FootText.Text.Contains("Close them first"), "the list before a clean has the wrong sizes, or doesn't say what is open");
        Is(listed.All(r => ((CleanRuleVM)r.Item!).Rule.StartsUnticked == (r.Says != "")) && listed.Any(r => r.Says != ""), "a shader cache you ticked doesn't say what it costs");
        var freed = listed[0].Bytes;
        listed[0].Picked = false;
        Is((string)ask.PrimaryButton.Content == "Clean " + CleanScan.Format(due.Sum(r => r.Bytes) - freed) && !ask.Chosen<CleanRuleVM>().Contains((CleanRuleVM)listed[0].Item!), "an unticked rule is still cleaned, or counted");
        ask.Close();
        // a profile: what is in the file and nothing else; what asks first isn't ticked, and says so once it is
        var file = w.ExampleProfile(2);
        var plan = ProfilePlan.For(file, w.CheckAll);
        ask = new PickWindow(w.ProfileQuestion(file, file.Name, plan), plan.Ready, w.ProfileShelf(plan));
        Is(plan.Ready.Count > 40 && plan.ReadFirst.Count > 10 && plan.Ready.Concat(plan.ReadFirst).All(v => file.On.Contains(v.T.Id) && !v.IsOn && v.V.Fit != Fit.Unavailable) && ask.Result().Settings.SequenceEqual(plan.Ready), "a loaded profile ticks something it shouldn't");
        Is(ask.TitleText.Text.Contains(file.Name) && ask.IntroText.Text.Contains(file.About) && ask.FootText.Text.Contains("this version doesn't know") && ask.SaveBtn.Visibility != Visibility.Visible && ask.ForgetBox.Visibility != Visibility.Visible, "the question for a profile leaves something out");
        extras = ask.CheckMore.SelectMany(g => g.Rows).ToList();
        Is(extras.Select(r => r.Vm).ToHashSet().SetEquals(plan.ReadFirst) && ask.CheckMore.All(g => g.Whole) && extras.All(r => r.Warn.Length > 0 || r.LabelKind == "warn"), "what to read first in a profile isn't all there, or doesn't say why");
        ask.MoreKey.IsChecked = true;
        ask.CheckMore[0].All = true;
        Is(ask.CheckMore[0].Open && ask.Result().Settings.Count == plan.Ready.Count + ask.CheckMore[0].Rows.Count(r => r.Picked), "ticking a section to read first hides what it says");
        ask.AllBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Is(ask.CheckMore.All(g => g.Open) && ask.Result().Settings.Count > plan.Ready.Count + extras.Count * 3 / 4, "everything in a profile can't be ticked at once");
        ask.FindBox.Text = plan.Ready[0].Title;
        Is(ask.CheckShown.Any(g => g.Rows.Any(r => r.Vm == plan.Ready[0])), "searching a profile doesn't find what is in it");
        ask.Close();
        // without anything to read first there are no tabs, but a long one can still be searched
        var plain = plan with { ReadFirst = new() };
        ask = new PickWindow(w.ProfileQuestion(file, file.Name, plain), plain.Ready, w.ProfileShelf(plain));
        Is(ask.TabRow.Visibility == Visibility.Visible && ask.Tabs.Visibility != Visibility.Visible, "a profile without anything to read first can't be searched, or has an empty tab");
        ask.Close();
        // the details behind the i never start by repeating the row, and nothing else is lost
        foreach (var v in w.CheckAll)
            Is(!v.DetailText.StartsWith(v.T.Summary, StringComparison.Ordinal) && (v.T.Detail == null || v.T.Detail.Trim() == v.T.Summary || v.T.Detail.EndsWith(v.DetailText, StringComparison.Ordinal) && v.DetailText.Length >= v.T.Detail.Length - v.T.Summary.Length - 1), $"{v.T.Id}: its details repeat its row, or miss something");

        // a short one from a single tab is open, under that tab's own headings
        var few = all.Where(v => v.PageKey == "gaming" && !v.T.OneShot).Take(PickList.Short).ToList();
        Is(PickList.Of(few.Select(v => new PickRow(v)).ToList()) is var groups && groups.All(g => g.Open && g.Rows.Count > 0) && groups.All(g => g.Title != "Gaming & Performance"), "a short list isn't open, or has no headings");
        // what the question says fits what it does
        Is(w.ApplyQuestion(all.Where(v => v.T.OneShot).ToList(), false, false) is { Act: "Run" } && w.ApplyQuestion(few, true, false).Act == "Turn on" && !w.ApplyQuestion(few.Take(1).ToList(), false, false).CanForget, "the question before an apply says the wrong thing");
    }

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
            await Show("On");
            var on = Rows();
            Is(on.OfType<TweakVM>().All(v => v.IsOn) && on.OfType<ChoiceVM>().All(c => c.IsChanged), $"{key}: On shows something that is off");
            await Show("Off");
            var off = Rows();
            Is(off.OfType<TweakVM>().All(v => !v.IsOn && !v.T.OneShot) && off.OfType<ChoiceVM>().All(c => !c.IsChanged), $"{key}: Off shows something that is on");
            Is(!on.OfType<TweakVM>().Intersect(off.OfType<TweakVM>()).Any() && on.Count + off.Count == all.Count(r => MainWindow.Fits(r, "On") || MainWindow.Fits(r, "Off")), $"{key}: On and Off together aren't the list");
            Is(all.Where(r => !MainWindow.Fits(r, "On") && !MainWindow.Fits(r, "Off")).All(r => r is TweakVM v ? v.T.OneShot || v.V.Fit == Fit.Unavailable : r is ChoiceVM { CanPick: false }), $"{key}: a setting is under neither On nor Off");
            w.QuickShowBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await settle(w);
            Is(w.ShowPicks is { IsChecked: true, IsVisible: true }, $"{key}: the Recommended filter isn't marked while only the recommended ones show");
            Is(all.OfType<TweakVM>().Where(v => v.V.Fit == Fit.Recommended).All(Rows().Contains) && w.StillToApply(w.CheckTabScope).All(v => Rows().Contains(v) || Rows().OfType<ChoiceVM>().Any(c => c.Options.Any(o => o.Vm == v))), $"{key}: something Apply recommended would change isn't under Recommended");
            foreach (var c in Rows().OfType<ChoiceVM>()) Is(c.PickLeft == c.Options.Any(o => o.Vm.V.Fit == Fit.Recommended && !o.Vm.IsOn), $"{key}: {c.Title} has no star");
            Is(Rows().OfType<TweakVM>().All(v => v.V.Fit == Fit.Recommended), $"{key}: Recommended shows something that isn't");
            await Show("All");
            Is(Rows().Count == all.Count, $"{key}: All doesn't bring everything back");
            Is(w.ShowPicks.IsVisible == w.StillToApply(w.CheckTabScope).Count > 0, $"{key}: the Recommended filter shows with nothing left, or not while something is");
        }
        Picks(w, Is);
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
        int Lines() => health.PastList.Items.OfType<PastRowVM>().Count();
        var tabs = ((Panel)health.PastTabs.Child).Children.OfType<RadioButton>().ToList();
        var counts = new List<int>();
        foreach (var tab in tabs) { Click(tab); await settle(w); counts.Add(Lines()); }
        Is(health.PastTabs.IsVisible && counts[0] == counts[1] + counts[2] && counts[1] > 0 && counts[2] > 0, "the history buttons show " + string.Join(", ", counts));
        Click(tabs[0]);
        Is(health.PastList.Items.OfType<RowHead>().Count() > 2, "the history has no days");
        // each finding is in one section, and the good ones have a row each
        Is(health.GoodList.Items.Count == 7 && health.FixList.Items.Count > 0 && health.SecFix.Figure == $"{health.FixList.Items.Count} to fix", $"PC Health: {health.GoodList.Items.Count} good rows, {health.SecFix.Figure}");

        // the problems are in view without opening anything, and closing everything leaves them
        health.Deck.CloseAll(); await settle(w);
        Is(health.SecFix.Open && health.FixList.IsVisible && !health.SecNotes.Open && !health.SecGood.Open && !health.SecClear.IsVisible, "PC Health: the problems aren't in view while the rest is closed");
        health.Deck.OpenAll(); await settle(w);
        Is(health.SecGood.Open && health.SecFix.Open, "PC Health: Expand all leaves something closed");
        health.Deck.CloseAll();
        w.CheckOpen("restore"); await settle(w);
        var restoring = (RestorePage)typeof(MainWindow).GetProperty("RestorePanel", own)!.GetValue(w)!;
        Is(restoring.LastList.IsVisible && restoring.LastList.Items.Count == 3 && !restoring.SecPoints.Open && !restoring.SecBackups.Open, "Restore points: the last changes aren't in view");
        // a row of a driver update has what is new and Ignore inside it, and the sidebar points out what needs something
        w.CheckOpen("drivers:saved"); await settle(w);
        var drv = (TrapShack.Ui.Drivers.DriversPage)typeof(MainWindow).GetProperty("DriversPanel", own)!.GetValue(w)!;
        Is(drv.OffersList.IsVisible && Under<CheckBox>(drv.OffersList).Count(c => c.IsVisible) == drv.OffersList.Items.Count && Under<Button>(drv.OffersList).Count(b => b.IsVisible && b.Content as string == "Ignore this update") == 1, "Drivers: the updates aren't in view with their ticks, or Ignore isn't in the opened one");
        var places = Under<RadioButton>(drv).Where(r => r.IsVisible && Dest.GetValue(r).Length > 0).ToDictionary(r => r.Content as string ?? "", r => r);
        Is(Dest.GetNeeds(places["FPS check"]) && !Dest.GetNeeds(places["Test my gear"]) && !Dest.GetNeeds(places["Restore points"]), "the sidebar doesn't point out what needs something");
        w.CheckOpen("cleaner:before"); await settle(w);
        var cl = (TrapShack.Ui.CleanerPage)typeof(MainWindow).GetProperty("CleanerPanel", own)!.GetValue(w)!;
        Is(cl.StateLine.Text.Contains("Last clean: 3.1 GB"), $"PC Cleaner doesn't say when it last cleaned: {cl.StateLine.Text}");
        // a search reaches every app, and what was ticked stays when it is cleared
        w.CheckOpen("apps:found"); await settle(w);
        var more = (SectionVM)typeof(AppsPage).GetField("_more", own)!.GetValue(apps)!;
        var ticked = more.Items.OfType<AppCardVM>().FirstOrDefault(a => a.Selected);
        Is(more.Items.Count == 3 && ticked is { Package: "Microsoft.ImageCompositeEditor" } && ticked.Desc.Contains(ticked.Package), "the search doesn't find apps from the package list");
        Is(w.CheckAll.Count > 0 && ((IPageHost)w).Cfg.AppPicks.All(p => p != ticked?.Id), "an app from the package list is saved as one of TrapShack's own");
        ((AppsPage)apps).Search.Text = ""; await settle(w);
        Is(more.Items.Count == 1 && ReferenceEquals(more.Items[0], ticked) && !more.Open, "a ticked app is gone when the search is cleared");
        if (ticked != null) ticked.Selected = false;

        // a tab counts only what this PC can use, and what isn't on this PC is never "1 of 1 on"
        foreach (var page in new[] { "debloat:Safe", "gaming", "power" })
        {
            w.CheckOpen(page); await settle(w);
            var rail = (List<MainWindow.RailItem>)typeof(MainWindow).GetField("_rail", own)!.GetValue(w)!;
            foreach (var r in rail.Where(r => r.Figure == null))
            {
                var can = r.Items.Count(v => !v.T.OneShot && v.T.ChoiceGroup == null && v.FitKind != "Unavailable");
                Is(can == 0 || r.CountText.EndsWith($" / {can}"), $"{r.Name} says {r.CountText}, but {can} can be used here");
                var due = w.StillToApply(r.Items.Contains).Count;
                Is(r.PicksOn == (due == 0 && w.RecommendedSet(r.Items.Contains).Count > 0) && (due > 0 ? r.Left.StartsWith($"{due} ") : r.Left == ""), $"{r.Name} says \"{r.Left}\" with {due} left");
            }
            var groups = (List<MainWindow.PaneGroup>)typeof(MainWindow).GetField("_groups", own)!.GetValue(w)!;
            Is(groups.Where(g => g.Title == SectionTexts.Missing).All(g => g.Picks == "" && g.Rest == "" && !g.Figure.Contains(" on")), page + ": what isn't on this PC is counted as on");
        }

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
            r.Start(name, "Example", new[] { "One", "Two" }, measured);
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
