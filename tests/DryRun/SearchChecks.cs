using System.IO;
using System.Text;
using TrapShack.Core;
using TrapShack.Ui;

namespace TrapShack.DryRun;

/// <summary>The search that finds everything, and profiles made to be shared. Nothing on the PC is changed.</summary>
static class SearchChecks
{
    public static void Search(Action<bool, string> check, List<Tweak> all)
    {
        var places = PlaceSearch.All(true, WinAppCatalog.All);
        var vms = all.Select(t => new TweakVM(t, Verdict.Rec())).ToList();
        foreach (var p in places)
        {
            check(p.Title.Length > 0 && p.Sub.Length > 0 && p.Glyph.Length > 0, $"{p.Key}: a result with something missing");
            var found = PlaceSearch.Find(places, p.Title);
            check(found.Any(f => f.Place.Key == p.Key), $"searching for \"{p.Title}\" doesn't find it");
        }
        foreach (var d in places.GroupBy(p => p.Key).Where(g => g.Count() > 1)) check(false, $"{d.Key} is listed twice");
        check(!PlaceSearch.Find(places, "qqzz").Any(), "nonsense finds a page");

        // what somebody new would type, and what has to come out on top
        foreach (var (q, want) in new[]
        {
            ("drivers", "drivers"), ("restore point", "restore"), ("steam", "app:valve-steam"), ("temperatures", "temps"), ("startup", "startup"), ("profile", "settings:Profiles"),
            ("fps", "fps"), ("pc cleaner", "cleaner"), ("device manager", "wintool:Device Manager"), ("discord", "app:discord-discord"), ("dns", "tool:dns-cloudflare"),
        })
        {
            var hits = vms.Select(v => (Vm: v, Rank: SettingSearch.Rank(v, q))).Where(x => x.Rank < 4).ToList();
            var found = PlaceSearch.Find(places, q);
            var order = PlaceSearch.Order(found, hits);
            var top = (order.FirstOrDefault() as Place)?.Key ?? "a setting";
            Console.WriteLine($"   {q}: {string.Join(", ", order.Take(3).Select(o => o is Place p ? p.Key : "setting"))}  ({found.Count} + {hits.Count} settings)");
            if (q is "dns" or "discord") check(found.Any(f => f.Place.Key.StartsWith(q == "dns" ? "tool:" : "app:")), $"\"{q}\" finds nothing to open");
            else check(top == want, $"\"{q}\" puts {top} first");
            check(order.Count == found.Count + hits.Count, $"\"{q}\" lost results on the way");
        }
        // of settings that match equally well, the page with that name comes first
        check((PlaceSearch.Order(new(), vms.Select(v => (v, SettingSearch.Rank(v, "power"))).Where(x => x.Item2 < 4).ToList(), "power")[0] as TweakVM)?.PageTitle == "Power", "\"power\" doesn't put the Power settings first");
        foreach (var q in new[] { "taskbar", "telemetry" })
            check(PlaceSearch.Order(PlaceSearch.Find(places, q), vms.Select(v => (v, SettingSearch.Rank(v, q))).Where(x => x.Item2 < 4).ToList()).OfType<TweakVM>().Any(), $"\"{q}\" lost its settings");
        check(!PlaceSearch.Find(places, "launcher").Any(f => f.Place.Kind == PlaceSearch.Apps && !f.Place.Title.Contains("launcher", StringComparison.OrdinalIgnoreCase)), "an app is found by its description");
        check(PlaceSearch.Find(places, "a").GroupBy(f => f.Place.Kind).All(g => g.Count() <= 12), "too many of one kind");
        foreach (var t in UtilityCatalog.Tools.Where(t => t.Section == "DNS")) check(PlaceSearch.Find(places, "dns").Any(f => f.Place.Key == "tool:" + t.Id), $"\"dns\" leaves out {t.Title}");
        // every key leads somewhere
        foreach (var p in places)
        {
            var i = p.Key.IndexOf(':');
            var (kind, what) = i < 0 ? (p.Key, "") : (p.Key[..i], p.Key[(i + 1)..]);
            check(kind switch
            {
                "tool" => UtilityCatalog.Tools.Any(t => t.Id == what), "trouble" => Troubles.All.Any(t => t.Key == what), "wintool" => UtilityCatalog.WindowsTools.Any(t => t.Name == what),
                "app" => AppCatalog.All.Any(a => a.Id == what), "winapp" => true, "settings" => what is "Appearance" or "Profiles" or "Safety" or "Updates" or "heat",
                "apps" => what is "" or "updates" or "uninstall" or "list", "health" => what is "" or "history",
                _ => MainWindow.CheckPages().Any(c => c.Key == kind || c.Key.StartsWith(kind + ":")) || kind is "optimize",
            }, $"{p.Key} leads nowhere");
        }
    }

    public static void Profiles(Action<bool, string> check, List<Tweak> all)
    {
        var made = ProfileFile.Create("  My\r\nsetup \u202Eevil ", new string('x', 500), new[] { "b", "a" });
        var json = made.ToJson();
        check(!json.Contains(Environment.MachineName, StringComparison.OrdinalIgnoreCase) && !json.Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase) && !json.Contains("PcName"), "a profile says whose PC it came from");
        var back = ProfileFile.Parse(json);
        check(back.Name == "My setup evil" && back.About.Length == ProfileFile.AboutLength && back.On.SequenceEqual(new[] { "a", "b" }) && back.Day == DateTime.Today, $"read back differently: {back.Name}");
        // a file from an older version still loads, and the PC's name in it is dropped
        var old = ProfileFile.Parse("""{"App":"TrapShack Tweak Utility","Made":"2026-10-02 18:20","PcName":"SOMEONES-PC","On":["a","a",null,""]}""");
        check(old.On.SequenceEqual(new[] { "a" }) && old.Name == "" && old.Day == new DateTime(2026, 10, 2) && !old.ToJson().Contains("SOMEONES"), "an old profile");
        foreach (var bad in new[] { "", "null", "[]", "nonsense", "{}", """{"On":[]}""", """{"On":"x"}""", """{"On":[1]}""", """{"On":null,"Name":null}""" })
        {
            string? said = null;
            try { ProfileFile.Parse(bad); } catch (FormatException ex) { said = ex.Message; } catch (Exception ex) { said = null; Console.WriteLine($"   {bad}: {ex.GetType().Name}"); }
            check(said != null && said.EndsWith('.'), $"a bad file isn't explained: {bad}");
        }
        check(ProfileFile.Parse("""{"Name":null,"About":null,"Made":null,"On":["a"]}""").Day == null, "empty fields");
        check(ProfileFile.Clean("🎮🎮🎮", 5) == "🎮🎮", "an emoji was cut in half");
        check(ProfileFile.FileName("a/b:c*?") == "a b c - TrapShack profile.tsprofile" && ProfileFile.FileName(" .. ") == "TrapShack profile.tsprofile" && ProfileFile.FileName("CON").StartsWith("CON - "), "file names");
        var tmp = Path.Combine(Path.GetTempPath(), "trapshack-profile-test.tsprofile");
        try
        {
            SafeFile.Write(tmp, json); check(ProfileFile.Load(tmp).On.Count == 2, "a saved file doesn't load");
            File.WriteAllText(tmp, new string(' ', 1024 * 1024 + 1), Encoding.ASCII);
            try { ProfileFile.Load(tmp); check(false, "a huge file is read"); } catch (FormatException) { check(true, ""); }
        }
        finally { File.Delete(tmp); }

        // what a profile would do here
        var safe = all.Where(t => t is { OneShot: false, Risk: Risk.Safe, Confirm: null }).Take(4).ToList();
        var advanced = all.First(t => t is { OneShot: false, Risk: Risk.Advanced });
        var once = all.First(t => t.OneShot);
        var vms = new[] { new TweakVM(safe[0], Verdict.Rec()), new TweakVM(safe[1], Verdict.Opt()), new TweakVM(safe[2], Verdict.Rec()), new TweakVM(safe[3], new Verdict(Fit.Unavailable, "no")), new TweakVM(advanced, Verdict.Opt()), new TweakVM(once, Verdict.Rec()) };
        vms[2].SetOn(true);
        var plan = ProfilePlan.For(new ProfileFile { On = vms.Select(v => v.T.Id).Append("unknown.one").ToList() }, vms);
        check(plan.Rows.Count == 3 && plan.AlreadyOn == 1 && plan.NotHere.Count == 1 && plan.Unknown == 2, $"plan: {plan.Rows.Count} rows, {plan.LeftOut}");
        check(plan.Rows[0].Vm.T == advanced && !plan.Rows[0].Picked && plan.Rows.Skip(1).All(r => r.Picked), "an advanced setting has to be on top and not ticked");
        check(plan.Rows.All(r => !r.Vm.T.OneShot), "a file can start a one-time job");
        check(all.Where(t => !t.OneShot && t.Risk == Risk.Advanced).All(t => !new ProfileRow(new TweakVM(t, Verdict.Rec())).Picked), "an advanced setting is ticked by itself");
        var n = 0; plan.Rows[0].Changed = () => n++; plan.Rows[0].Picked = true; plan.Rows[0].Picked = true;
        check(n == 1, "ticking isn't counted once");
    }
}
