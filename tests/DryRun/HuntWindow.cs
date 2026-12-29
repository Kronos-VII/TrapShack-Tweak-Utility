using System.Reflection;
using TrapShack.Core;
using TrapShack.Ui;

namespace TrapShack.DryRun;

/// <summary>The search for the setting behind a problem in the real window, with made-up settings that only exist in memory.</summary>
static class HuntWindow
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    /// <summary>A setting that is a yes or no in memory.</summary>
    sealed class Pretend
    {
        public bool On, WontGoOff; public string? WontGoOn;
        public TweakVM Vm;
        public Pretend(int i, bool restart)
        {
            var t = new Tweak { Id = "hunt.s" + i, Category = default, Title = "Example " + i, Summary = "Example.", RestartRequired = restart };
            t.Actions.Add(new CustomAction("example", () => On, () => { if (WontGoOn is { } why) throw new TweakException(why); On = true; }, _ => { if (!WontGoOff) On = false; }, () => "was off"));
            Vm = new TweakVM(t, Verdict.Rec());
        }
    }

    public static async Task Run(MainWindow w, Action<bool, string> check)
    {
        object? Field(object of, string name) => of.GetType().GetField(name, Any)!.GetValue(of);
        IPageHost host = w;
        var cfg = host.Cfg;
        var engine = (TweakEngine)Field(w, "_engine")!;
        var vms = (List<TweakVM>)Field(w, "_vms")!;
        var page = (UtilitiesPage)typeof(MainWindow).GetProperty("UtilitiesPanel", Any)!.GetValue(w)!;
        Task Do(HuntDo what) => (Task)typeof(MainWindow).GetMethod("HuntCoreAsync", Any)!.Invoke(w, new object[] { what })!;
        List<object> Rows() { MainWindow.CheckMode = false; try { return (List<object>)typeof(UtilitiesPage).GetMethod("HuntRows", Any)!.Invoke(page, null)!; } finally { MainWindow.CheckMode = true; } }
        string Asked() => string.Join(" | ", Rows().OfType<HuntVM>().Select(r => r.Title));

        // in the smallest window too, the question is in full view when its link is followed
        var (wide, high) = (w.Width, w.Height);
        (w.Width, w.Height) = (w.MinWidth, w.MinHeight);
        await Task.Delay(600);
        w.CheckOpen("hunt:round"); await Task.Delay(900);
        var section = (SectionVM)w.CheckDeckNow!.Sections.First(s => s.Key == UtilitiesPage.HuntKey);
        var scroll = (System.Windows.Controls.ScrollViewer)page.FindName("PageList");
        var question = page.Deck.RowShown(UtilitiesPage.HuntKey, section.Items[0]);
        var (top, head) = question is null ? (-1, 0) : (question.TranslatePoint(default, scroll).Y, page.Deck.HeadOf(UtilitiesPage.HuntKey));
        Console.WriteLine($"   smallest window: the question starts at {top:0}, under a header of {head:0}");
        check(top >= head - 1 && top + question!.ActualHeight <= scroll.ViewportHeight + 1, "in the smallest window the question is partly hidden");
        w.CheckOpen("hunt:start");
        (w.Width, w.Height) = (wide, high);
        await Task.Delay(400);

        var all = Enumerable.Range(0, 13).Select(i => new Pretend(i, i >= 9)).ToList();
        vms.AddRange(all.Select(p => p.Vm));
        try
        {
            void Begin() { foreach (var p in all) { (p.WontGoOff, p.WontGoOn) = (false, null); engine.Apply(p.Vm.T); p.Vm.SetOn(p.On); } cfg.Hunt = CauseHunt.Start(all.Select(p => p.Vm.T), Array.Empty<string>()); }
            bool AsAsked() { var off = cfg.Hunt!.OffNow(); return all.Where(p => !cfg.Hunt.Untested.Contains(p.Vm.T.Id)).All(p => p.On != off.Contains(p.Vm.T.Id) && p.Vm.IsOn == p.On); }

            // from the first round to the result, for a cause that counts at once and one that needs a restart
            foreach (var cause in new[] { all[4], all[11] })
            {
                Begin();
                var stubborn = all[2]; stubborn.WontGoOff = true;
                await Do(HuntDo.Retry);
                check(cfg.Hunt!.Untested.SequenceEqual(new[] { stubborn.Vm.T.Id }) && stubborn.On && engine.Originals(stubborn.Vm.T).SequenceEqual(new[] { ("hunt.s2/0", "was off") }), "a setting that won't go off isn't left out, or loses its undo");
                check(Asked().Contains("Restart the PC"), "it doesn't ask for the restart: " + Asked());
                var rounds = 0;
                while (!cfg.Hunt.Over && ++rounds < 20)
                {
                    check(AsAsked() && cfg.Hunt.SetAt != null && !host.Busy, $"round {rounds}: the settings aren't as this round needs them");
                    if (cfg.Hunt.WaitsForRestart()) await Do(HuntDo.Restarted);
                    check(Asked().StartsWith("Is the problem gone?"), $"round {rounds}: it doesn't ask: {Asked()}");
                    if (rounds == 2)
                    {
                        // the place is on the drive, exactly
                        var read = Settings.Load().Hunt;
                        check(read != null && read.Answers.SequenceEqual(cfg.Hunt.Answers) && read.OffNow().SetEquals(cfg.Hunt.OffNow()) && read.SetAt != null, "after a restart it isn't at the same round");
                        // something else is switched meanwhile: that answer doesn't count
                        var odd = all.First(p => p != stubborn); odd.On = !odd.On;
                        await Do(HuntDo.Gone);
                        check(cfg.Hunt.Answers.Count == 1 && AsAsked() && cfg.Hunt.Note?.Contains("changed during this round") == true, "an answer counts although a setting was changed in between");
                        // a wrong answer and back again
                        var was = cfg.Hunt.OffNow();
                        if (cfg.Hunt.WaitsForRestart()) await Do(HuntDo.Restarted);
                        await Do(HuntDo.Still); await Do(HuntDo.Back);
                        check(cfg.Hunt.Answers.Count == 1 && was.SetEquals(cfg.Hunt.OffNow()) && AsAsked(), "going back a round");
                        if (cfg.Hunt.WaitsForRestart()) await Do(HuntDo.Restarted);
                    }
                    await Do(cause.On ? HuntDo.Still : HuntDo.Gone);
                }
                check(cfg.Hunt.Next().Kind == HuntKind.Found && all.All(p => p.On == (p != cause)) && rounds <= CauseHunt.Rounds(12), $"found: off are {string.Join(", ", all.Where(p => !p.On).Select(p => p.Vm.Title))}, after {rounds} rounds");
                check(Asked().StartsWith("Found it") && Rows().OfType<FoundVM>().Single().Setting == cause.Vm, "the page doesn't name it");
                check(cause.Vm.V.Fit != Fit.Recommended, "Apply recommended would switch it on again");
                await Do(HuntDo.Stop);
                check(cfg.Hunt == null && !cause.On && Settings.Load().Hunt == null, "Done doesn't put the result away, or switches something");
            }

            // not TrapShack: one round, and everything is on again
            Begin(); await Do(HuntDo.Retry); await Do(HuntDo.Restarted); await Do(HuntDo.Still);
            check(cfg.Hunt!.Next().Kind == HuntKind.NotHere && all.All(p => p.On) && Asked().StartsWith("None of the 13"), "when it isn't a setting, not everything is back on: " + Asked());
            await Do(HuntDo.Stop);

            // one that won't come back on: no question until it is, and Stop always ends it
            Begin(); await Do(HuntDo.Retry); await Do(HuntDo.Restarted);
            all[12].WontGoOn = "Another program is in the way.";
            await Do(HuntDo.Gone);
            check(cfg.Hunt!.SetAt == null && Asked().StartsWith("This round isn't ready") && cfg.Hunt.Note!.Contains("Example 12") && cfg.Hunt.Note.Contains("in the way"), "a round that isn't right still asks: " + Asked() + " / " + cfg.Hunt.Note);
            await Do(HuntDo.Still);
            check(cfg.Hunt.Answers.Count == 1, "an answer counts for a round that isn't ready");
            all[12].WontGoOn = null; await Do(HuntDo.Retry);
            check(cfg.Hunt.SetAt != null && AsAsked() && cfg.Hunt.NeedsRestart, "Try again doesn't finish the round, or forgets the restart");
            await Do(HuntDo.Back); all[12].WontGoOn = "No."; await Do(HuntDo.Stop);
            check(cfg.Hunt == null && all.Take(12).All(p => p.On) && !host.Busy, "Stop leaves settings off, or can't end the search");
            all[12].WontGoOn = null;

            // stopped halfway through switching, as after a power cut
            Begin(); foreach (var p in all.Take(5)) { engine.Revert(p.Vm.T); }
            check(Asked().StartsWith("This round wasn't finished"), "a round that was cut off asks its question: " + Asked());
            await Do(HuntDo.Retry); check(AsAsked(), "carrying on after a power cut");
            await Do(HuntDo.Stop); check(all.All(p => p.On) && cfg.Hunt == null, "stopping after a power cut");

            Begin(); foreach (var p in all) p.WontGoOff = true;
            await Do(HuntDo.Retry);
            check(cfg.Hunt!.Groups.Count == 0 && all.All(p => p.On) && cfg.Hunt.Over, "nothing goes off, and it still looks");
        }
        finally
        {
            cfg.Hunt = null; cfg.Save(); host.Dock.Dismiss();
            foreach (var p in all) vms.Remove(p.Vm);
            ((HashSet<string>)Field(w, "_restartIds")!).Clear();
            await Task.Delay(4000);   // a restart bar that was on its way
            typeof(MainWindow).GetMethod("HideRestartBar", Any)!.Invoke(w, null);
        }
    }
}
