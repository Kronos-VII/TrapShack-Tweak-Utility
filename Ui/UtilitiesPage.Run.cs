using System.Text;
using System.Windows;
using System.Windows.Controls;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>Running a repair tool or a diagnosis: every step, its result and what to do next are shown in the run window.</summary>
public partial class UtilitiesPage
{
    CancellationTokenSource? _cts;
    bool _running;

    // made the first time a tool runs
    RunWindow? _win;
    TerminalView Term => _win!.Term;

    void Say(string text, TermKind kind = TermKind.Info) => _win?.Term.Note(text, kind);

    RunWindow OpenRun(UtilVM vm, IEnumerable<string> steps, bool measured = false, string? sub = null)
    {
        if (_win == null)
        {
            _win = new RunWindow { Owner = _host!.Win };
            _win.StopRequested += () => _cts?.Cancel();
            _win.Closed += (_, _) => _win = null;
        }
        _win.Start(vm.Title, vm.Glyph, sub ?? (vm.Fact.EndsWith("min") ? $"Usually {vm.Fact[..^4]} minutes. You can keep using your PC." : "You can keep using your PC."), steps, measured);
        _win.Open();
        return _win;
    }

    void SetRunning(UtilVM vm, bool on)
    {
        _running = on; _host!.Busy = on;
        vm.IsRunning = on;
        ShowRunning(vm, on ? 0 : -1);
        foreach (var other in _all) other.Blocked = on;
    }

    /// <summary>The tools that print how far they are, so the window can show it.</summary>
    static bool Measured(UtilStep s) => s.File is "DISM.exe" or "sfc.exe" or "chkdsk.exe";

    /// <summary>The tool a sentence tells you to run ("Run Diagnose my network to see where it stops"), or null.</summary>
    internal static UtilTool? Named(string text, string? except = null) => UtilityCatalog.Tools.Where(t => t.Id != except && text.Contains(t.Title)).MaxBy(t => t.Title.Length);

    /// <summary>What a finished step says about itself, without repeating "code 0" and the like.</summary>
    static RunState StateOf(Outcome o) => o.Problem ? RunState.Bad : o.Kind == TermKind.Success ? RunState.Good : RunState.Note;

    /// <summary>True: it worked. False: something still needs doing. Null: it didn't run to the end, or only opened a window.</summary>
    async Task<bool?> RunAsync(UtilVM vm, bool again = false)
    {
        if (_host == null) return null;
        var tool = vm.Tool;

        if (vm.OpensWindow)
        {
            if (!CommandRunner.Open(tool.Open!, tool.OpenArgs))
                Dialogs.Info(_host.Win, tool.Title, "Windows couldn't open " + tool.Title + " on this PC.");
            return null;
        }

        if (_running || _host.Busy) return null;
        if (tool.Builtin)
        {
            await (tool.Id switch { "diagnose-pc" => DiagnosePcAsync(vm), "diagnose-network" => DiagnoseNetworkAsync(vm), "wifi-check" => CheckWifiAsync(vm), "dns-speed" => TestDnsAsync(vm), _ => RepairTweaksAsync(vm) });
            return tool.Id == "repair-tweaks" && !_declined ? true : null;   // whoever asked looks for itself what is left
        }
        if (tool.Confirm != null && !again && !Dialogs.Confirm(_host.Win, tool.Title, tool.Confirm, "Run", "Cancel")) return null;

        SetRunning(vm, true);
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        var win = OpenRun(vm, tool.Steps.Select(s => s.Label), tool.Steps.All(Measured));
        var bad = new List<(string Step, string Why)>();   // the steps that reported a problem
        var stopped = false;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var at = 0;
        try
        {
            for (at = 0; at < tool.Steps.Length; at++)
            {
                var step = tool.Steps[at];
                var args = UtilityCatalog.Expand(step.Args);
                win.Now(at);
                ShowRunning(vm, (double)at / tool.Steps.Length);
                Term.Note($"Step {at + 1} of {tool.Steps.Length}: {step.Label}", TermKind.Info);
                Term.Command(step.File.Equals("powershell.exe", StringComparison.OrdinalIgnoreCase)
                    ? "powershell  (" + step.Label + ")"
                    : System.IO.Path.GetFileNameWithoutExtension(step.File) + (args.Length > 0 ? " " + args : ""));
                var step0 = at;
                var (code, output, started) = await RunStepAsync(step.File, args, step.Unicode ? Encoding.Unicode : null, token, Measured(step) ? p => { win.Percent(p); ShowRunning(vm, (step0 + p / 100) / tool.Steps.Length); } : null);
                if (code == -2) { stopped = true; win.End(at, RunState.Skip, "Stopped"); break; }
                if (step.Judge != null && code != -1) win.Say("Checking the result…");
                var verdict = step.Judge == null || code == -1 ? null : await Task.Run(() => step.Judge(new(code, output, started)));
                if (verdict != null)
                {
                    Term.Note(verdict.Text, verdict.Kind);
                    win.End(at, StateOf(verdict), verdict.Text);
                    if (verdict.Problem) bad.Add((step.Label, verdict.Text));
                    if (verdict.SkipNext && at + 1 < tool.Steps.Length)
                    {
                        at++;
                        Term.Note($"Step {at + 1} of {tool.Steps.Length}: {tool.Steps[at].Label} isn't needed.", TermKind.Info);
                        win.End(at, RunState.Skip, "Not needed");
                    }
                }
                else if (code == 0 || step.AnyExitIsFine)
                {
                    Term.Note(code == 0 ? "Done" : $"Finished (code {code})", TermKind.Success);
                    win.End(at, RunState.Good, tool.Read ? "Listed below" : "Done");
                }
                else
                {
                    var why = code == -1 ? "Windows couldn't start this step." : $"Windows reported an error (code {code}). Show details has what it printed.";
                    bad.Add((step.Label, why));
                    Term.Note(why, TermKind.Warning);
                    win.End(at, RunState.Bad, why);
                }
            }
        }
        catch (Exception ex)
        {
            var plain = PlainError.Say(ex);
            bad.Add(("an error in TrapShack", plain));
            Log.Error($"Utility {tool.Id} failed: {ex}");
            Term.Note($"{tool.Title} stopped early. {plain}", TermKind.Error);
            if (at < tool.Steps.Length) win.End(at, RunState.Bad, plain);
        }
        var problems = bad.Count;
        SetRunning(vm, false);

        var took = clock.Elapsed.TotalMinutes >= 1 ? $"{(int)clock.Elapsed.TotalMinutes} min {clock.Elapsed.Seconds} s" : clock.Elapsed.TotalSeconds < 1 ? "less than a second" : $"{clock.Elapsed.Seconds} s";
        void Again() => _ = RunAsync(vm, again: true);
        if (stopped)
        {
            Term.Note("Stopped.", TermKind.Warning);
            win.Finish(tool.Title + " was stopped", "What was already done stays done. You can run it again at any time.", good: false, stay: false, "Run it again", Again, "Stopped");
        }
        else if (problems == 0)
        {
            Term.Note($"{tool.Title} finished in {took}.", TermKind.Success);
            if (tool.Read) win.Details(true);
            var check = _checkAgain; _checkAgain = null;
            win.Finish(tool.Title + " is done", (tool.Steps.Length > 1 ? $"All {tool.Steps.Length} steps are finished. " : "") + $"It took {took}." + (tool.Restart ? " Restart the PC to complete it." : ""),
                good: true, stay: tool.Read, check != null ? "Check again" : null, check);
        }
        else
        {
            Term.Note($"{tool.Title} finished in {took}, with a problem in: {Words.Names(bad.Select(b => b.Step))}.", TermKind.Warning);
            // when the result names another tool that helps, that is the button; otherwise it can be tried again
            var help = bad.Select(b => Named(b.Why, tool.Id)).FirstOrDefault(t => t != null);
            win.Finish(problems == 1 && tool.Steps.Length > 1 ? "One step needs attention" : problems > 1 ? $"{Words.Number(problems)} steps need attention" : tool.Title + " needs attention",
                (tool.Steps.Length > 1 ? $"{tool.Steps.Length - problems} of {tool.Steps.Length} steps worked. " : "") + "What to do is below. This window stays open until you close it.",
                good: false, stay: true, help != null ? "Run " + help.Title : "Try again",
                help != null ? () => RunHere(help.Id) : Again, tool.Steps.Length > 1 ? $"{tool.Steps.Length - problems} of {tool.Steps.Length}" : "");
        }

        if (!stopped && tool.OpenAfter != null && problems > 0 == tool.OpenOnlyIfNeeded) CommandRunner.Open(UtilityCatalog.Expand(tool.OpenAfter));
        if (!stopped) Remember(vm, problems == 0 ? "Worked" : "Needs attention");
        if (tool.Section == "DNS") await ShowDnsInUseAsync();
        if (!stopped) Journal.Add(Journal.Change, $"{tool.Title} ran", problems == 0 ? null : "Problem in: " + Words.Names(bad.Select(b => b.Step)));
        if (!stopped && tool.Restart) _host.SuggestRestart(tool.Title + " is finished. Restart to complete it.");
        return stopped ? null : problems == 0;
    }

    /// <summary>The run window with example steps, for the pictures. Nothing is run.</summary>
    internal static RunWindow RunExample(string which)
    {
        var tool = UtilityCatalog.Tools.First(t => t.Id == "repair-system");
        var win = new RunWindow();
        win.Start(tool.Title, tool.Glyph, "Usually 10 to 30 minutes. You can keep using your PC.", tool.Steps.Select(s => s.Label), measured: true);
        if (which == "found")
        {
            win.Show(new[]
            {
                new RunRow { State = RunState.Bad, Label = "Windows found file system damage twice in the last 30 days", Said = "Last on 12 Dec 2026, on drive C:\nRun Check the system drive.", ActText = "Fix", Act = () => { } },
                new RunRow { State = RunState.Note, Label = "2 updates failed in the last 30 days", Said = "Run Reset Windows Update if they keep failing.", ActText = "Fix", Act = () => { } },
                new RunRow { State = RunState.Good, Label = "Every drive reports that it is healthy" },
                new RunRow { State = RunState.Good, Label = "No crashes in the last 30 days" },
            });
            win.Finish("Found 1 problem", "The most important one is at the top. Also 1 thing worth knowing.", false, true, "Check again", () => { }, "");
            return win;
        }
        win.Now(0); win.End(0, RunState.Note, "The Windows image is damaged, and Windows can repair it.");
        win.Now(1);
        win.Term.Command("DISM /Online /English /Cleanup-Image /RestoreHealth"); win.Term.Line("[===========   62.3%             ]", true, TermKind.Output);
        if (which is "now" or "details") { win.Percent(62.3); win.Say("Downloading what is missing from Windows Update"); win.Details(which == "details"); return win; }
        var bad = which == "bad";
        win.End(1, bad ? RunState.Bad : RunState.Good, bad ? RepairVerdict.ImageRepair(new(unchecked((int)0x800F081F), "", DateTime.Now), false)!.Text : "The Windows image was repaired.");
        win.Now(2); win.End(2, RunState.Good, "Every system file is intact.");
        if (bad) win.Finish("One step needs attention", "2 of 3 steps worked. What to do is below. This window stays open until you close it.", false, true, "Run Reset Windows Update", () => { }, "2 of 3");
        else win.Finish(tool.Title + " is done", "All 3 steps are finished. It took 14 min 32 s.", true, false);
        return win;
    }

    /// <summary>Another tool, started from a button in the run window.</summary>
    void RunHere(string id)
    {
        if (_all.FirstOrDefault(v => v.Tool.Id == id) is { } vm) _ = RunAsync(vm);
    }

    /// <summary>Keeps when a tool ran and how it went, for its row.</summary>
    void Remember(UtilVM vm, string how)
    {
        if (MainWindow.CheckMode || _host == null) return;
        _host.Cfg.ToolRuns[vm.Tool.Id] = new ToolRun(DateTime.Now, how);
        _host.Cfg.Save();
        vm.Last = _host.Cfg.ToolRuns[vm.Tool.Id];
    }

    /// <summary>Runs one program and keeps what it printed, so its result can be read afterwards.</summary>
    async Task<(int Code, string Output, DateTime Started)> RunStepAsync(string file, string args, Encoding? encoding, CancellationToken token, Action<double>? percent = null)
    {
        var output = new StringBuilder();
        var started = DateTime.Now;
        var code = await CommandRunner.RunAsync(file, args, encoding, (text, live, kind) =>
        {
            if (!live) lock (output) output.AppendLine(text);
            if (percent != null && RunWindow.ReadPercent(text) is { } p) percent(p);
            Term.Line(text, live, kind);
        }, token);
        lock (output) return (code, output.ToString(), started);
    }

    // ------------------------------------------------------------------ Diagnose

    Action? _checkAgain;   // a tool started from a diagnosis offers to look once more

    /// <summary>One thing that was found, as a row with the button that puts it right.</summary>
    RunRow RowOf(Found f, UtilVM from)
    {
        var state = f.Level switch { FoundLevel.Good => RunState.Good, FoundLevel.Problem => RunState.Bad, _ => RunState.Note };
        var said = string.Join("\n", new[] { f.Detail, f.Fix }.Where(x => !string.IsNullOrEmpty(x)));
        var (text, act) = ((string, Action?))("", null);
        if (f.Level != FoundLevel.Good)
        {
            var tool = f.Do is { Kind: FixKind.Tool } d ? UtilityCatalog.Tools.FirstOrDefault(t => t.Id == d.Target) : f.Do == null && f.Fix != null ? Named(f.Fix, from.Tool.Id) : null;
            if (tool != null) (text, act) = (UtilityCatalog.ButtonFor(tool), () => { _checkAgain = () => _ = RunAsync(from); RunHere(tool.Id); });
            else if (f.Do is { Kind: FixKind.Page } p) (text, act) = (p.Label, () => { _win?.Hide(); _host!.GoTo(p.Target); });
            else if (f.Do is { Kind: FixKind.Open } o) (text, act) = (o.Label, () => { if (!CommandRunner.Open(o.Target)) Dialogs.Info(_host!.Win, f.Title, "Windows couldn't open this. " + f.Fix); });
        }
        return new RunRow { Label = f.Title, Said = said, State = state, ActText = text, Act = act };
    }

    /// <summary>Problems first, then what is worth knowing, then what couldn't be checked, and what is fine at the end.</summary>
    static IEnumerable<Found> InOrder(IEnumerable<Found> found) =>
        found.OrderBy(f => f.Level switch { FoundLevel.Problem => f.Serious ? 0 : 1, FoundLevel.Note => 2, FoundLevel.Unknown => 3, _ => 4 });

    /// <summary>Runs a diagnosis: it only reads, can be stopped at any time, and ends with what it found and what to do.</summary>
    async Task DiagnoseAsync(UtilVM vm, IEnumerable<string> parts, Func<RunWindow, List<Found>, CancellationToken, Task> look)
    {
        SetRunning(vm, true);
        _checkAgain = null;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        var win = OpenRun(vm, parts, sub: "This only reads. Nothing on your PC is changed.");
        var found = new List<Found>();
        var stopped = false;
        try
        {
            Say("This only reads. Nothing on your PC is changed.");
            await look(win, found, token);
        }
        catch (OperationCanceledException) { stopped = true; }
        catch (Exception ex)
        {
            Log.Error($"{vm.Tool.Id} failed: {ex}");
            found.Add(new(FoundLevel.Unknown, "The diagnosis stopped early", PlainError.Say(ex) + " Run it again to check the rest."));
            Say($"{vm.Tool.Title} stopped early. {PlainError.Say(ex)}", TermKind.Error);
        }
        if (stopped) Say("Stopped. What was found so far still counts.", TermKind.Warning);
        SetRunning(vm, false);
        ShowFindings(win, vm, found, stopped);
        var problems = found.Count(f => f.Level == FoundLevel.Problem);
        if (!stopped) Remember(vm, problems == 0 ? "No problems" : Words.Count(problems, "problem"));
        Log.Info($"{vm.Tool.Title}: {problems} problems, {found.Count(f => f.Level == FoundLevel.Note)} notes, {found.Count(f => f.Level == FoundLevel.Unknown)} not checked{(stopped ? ", stopped early" : "")}");
    }

    void ShowFindings(RunWindow win, UtilVM vm, List<Found> found, bool stopped)
    {
        var problems = found.Count(f => f.Level == FoundLevel.Problem);
        var notes = found.Count(f => f.Level == FoundLevel.Note);
        var unknown = found.Count(f => f.Level == FoundLevel.Unknown);
        win.Show(InOrder(found).Select(f => RowOf(f, vm)));
        var also = new List<string>();
        if (notes > 0) also.Add(Words.Count(notes, "thing") + " worth knowing");
        if (unknown > 0) also.Add(Words.Count(unknown, "check") + " couldn't be done");
        var rest = also.Count > 0 ? " Also " + string.Join(", and ", also) + "." : "";
        win.Finish(problems > 0 ? $"Found {Words.Count(problems, "problem")}" : stopped ? vm.Tool.Title + " was stopped" : "No problems found",
            (problems > 0 ? "The most important one is at the top." : stopped ? "What was checked so far is below." : "Everything that was checked is below.") + rest,
            good: problems == 0 && !stopped, stay: true, "Check again", () => _ = RunAsync(vm), stopped ? "Stopped" : problems > 0 ? "" : "Fine");
    }

    void Show(IEnumerable<Found> found)
    {
        foreach (var f in found)
        {
            Say(f.Title, f.Level switch { FoundLevel.Good => TermKind.Success, FoundLevel.Problem => TermKind.Error, FoundLevel.Unknown => TermKind.Warning, _ => TermKind.Info });
            if (f.Detail != null) Say("     " + f.Detail, TermKind.Output);
        }
    }

    /// <summary>A checked part's own row: its worst finding, or that it is fine.</summary>
    static void EndPart(RunWindow win, int i, List<Found> r)
    {
        var worst = InOrder(r).FirstOrDefault();
        win.End(i, worst == null || worst.Level == FoundLevel.Good ? RunState.Good : worst.Level == FoundLevel.Problem ? RunState.Bad : RunState.Note, worst?.Title ?? "Nothing found");
    }

    const string FullImage = "Every Windows component";

    Task DiagnosePcAsync(UtilVM vm) => DiagnoseAsync(vm, PcDiagnosis.Parts.Select(p => p.Name).Append(FullImage), async (win, found, token) =>
    {
        for (var i = 0; i < PcDiagnosis.Parts.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            win.Now(i, "Checking…");
            var part = PcDiagnosis.Parts[i];
            var r = await Task.Run(() => part.Run(token), token).WaitAsync(token);
            found.AddRange(r);
            Show(r);
            EndPart(win, i, r);
        }
        var last = PcDiagnosis.Parts.Length;
        // Windows' own quick mark can be out of date, so its files are gone through as well
        if (found.Any(f => f.Level == FoundLevel.Problem && f.Title.StartsWith("Windows' own files"))) { win.End(last, RunState.Skip, "Not needed"); return; }
        Say("Now going through every Windows component. This takes a few minutes. You can press Stop: everything above still counts.");
        win.Now(last, "This takes a few minutes. You can press Stop: everything above still counts.");
        var (code, output, _) = await RunStepAsync("DISM.exe", "/Online /English /Cleanup-Image /ScanHealth", null, token, win.Percent);
        token.ThrowIfCancellationRequested();
        var full = new DiagnosisPart(FullImage, _ => PcDiagnosis.Image(code, output)).Run(token);
        found.AddRange(full);
        Show(full);
        EndPart(win, last, full);
    });

    /// <summary>A check that tells what it is doing as it goes: every such line becomes a step.</summary>
    static Action<string> Steps(RunWindow win, Action<string> alsoSay) => text => win.Dispatcher.Invoke(() =>
    {
        alsoSay(text);
        if (win.Steps.Count > 0) win.End(win.Steps.Count - 1, RunState.Good, "");
        win.Add(new RunRow { Label = text.TrimEnd('…') });
        win.Now(win.Steps.Count - 1);
    });

    Task DiagnoseNetworkAsync(UtilVM vm) => DiagnoseAsync(vm, Array.Empty<string>(), async (win, found, token) =>
    {
        var facts = await Task.Run(() => NetDiagnosis.MeasureAsync(Steps(win, t => Say(t)), token), token);
        found.AddRange(NetDiagnosis.Decide(facts));
        Show(found);
    });

    // ------------------------------------------------------------------ Check my Wi-Fi

    Task CheckWifiAsync(UtilVM vm) => DiagnoseAsync(vm, Array.Empty<string>(), async (win, found, token) =>
    {
        var facts = await Task.Run(() => WifiCheck.MeasureAsync(Steps(win, t => Say(t)), token), token);
        found.AddRange(WifiCheck.Decide(facts));
        Show(found);
    });

    // ------------------------------------------------------------------ Repair harmful tweaks

    bool _declined;   // you said no to the repair

    async Task RepairTweaksAsync(UtilVM vm)
    {
        var tool = vm.Tool;
        _declined = false;
        SetRunning(vm, true);
        var win = OpenRun(vm, new[] { "Look for harmful tweaks" }, sub: "Nothing is changed until you say so.");
        win.CannotStop();
        var restart = false;
        string? how = null;
        void End(string title, string sub, bool good, bool stay, string big) { SetRunning(vm, false); win.Finish(title, sub, good, stay, _checkAgain != null && good ? "Check again" : null, _checkAgain, big); }
        try
        {
            win.Now(0, "Looks at: " + TweakDoctor.Covers);
            Say("Scanning (this only reads; nothing is changed yet)…");
            Say("Looks at: " + TweakDoctor.Covers, TermKind.Output);
            Say("Settings TrapShack itself manages are skipped: they're verified and have their own switch and Undo.", TermKind.Output);
            var found = await Task.Run(TweakDoctor.Scan);

            if (found.Count == 0)
            {
                const string fine = "Everything checked is at Windows' default or a verified setting.";
                Say("Nothing harmful found. " + fine, TermKind.Success);
                win.End(0, RunState.Good, fine);
                how = "Nothing found";
                End("Nothing to repair", "No harmful tweaks were found.", good: true, stay: false, "Fine");
                return;
            }

            win.End(0, RunState.Note, $"Found {Words.Count(found.Count, "problem")}");
            Say($"Found {found.Count} problem{(found.Count == 1 ? "" : "s")}:", TermKind.Warning);
            win.Add(new RunRow { Label = "Make a restore point" });
            foreach (var f in found)
            {
                win.Add(new RunRow { Label = f.Title, Said = f.Problem });
                Say($"•  {f.Title}  [{f.Area}]", TermKind.Warning);
                Say($"     Why it matters: {f.Problem}", TermKind.Output);
                Say($"     Fix: {f.Fix}", TermKind.Output);
            }

            var todo = found;
            bool yes;
            if (found.Count == 1)
                yes = Dialogs.Confirm(_host!.Win, "Repair harmful tweaks", $"{found[0].Title}.\n\n{found[0].Problem}\n\nTrapShack will put it back to Windows' default. A restore point is made first. Nothing else is changed.", "Repair", "Cancel");
            else
            {
                var ask = RepairPicks.Window(found);
                yes = Dialogs.Choose(_host!.Win, ask);
                if (yes) todo = ask.Chosen<TweakDoctor.Finding>();
            }
            if (!yes)
            {
                _declined = true;
                Say("Cancelled. Nothing was changed.", TermKind.Warning);
                End("Nothing was changed", "You chose not to repair these.", good: false, stay: false, "Cancelled");
                return;
            }

            win.Now(1);
            Say("Making a restore point first…");
            var rp = await Task.Run(() => RestorePoint.Create("TrapShack - before repairing tweaks"));
            if (rp.Ok) { Say("Restore point made.", TermKind.Success); win.End(1, RunState.Good, "Windows can go back to how it was"); }
            else
            {
                Say("Windows didn't make a restore point: " + rp.Message, TermKind.Warning);
                win.End(1, RunState.Note, "Windows didn't make one: " + rp.Message);
                if (!Dialogs.Confirm(_host.Win, "No restore point",
                        "Windows couldn't make a restore point (System Restore may be off). Repair anyway? Each fix only puts back Windows' own default.",
                        "Repair anyway", "Cancel"))
                {
                    _declined = true;
                    Say("Cancelled. Nothing was changed.", TermKind.Warning);
                    End("Nothing was changed", "You chose not to repair without a restore point.", good: false, stay: false, "Cancelled");
                    return;
                }
            }

            int fixedCount = 0, failed = 0;
            var kept = found.Count - todo.Count;
            for (var i = 0; i < found.Count; i++)
            {
                var f = found[i];
                if (!todo.Contains(f)) { win.End(i + 2, RunState.Skip, "Left as it is, as you chose"); Say("Left as it is: " + f.Title); continue; }
                win.Now(i + 2, f.Fix);
                Say("Repairing: " + f.Title);
                var (ok, error) = await Task.Run(() =>
                {
                    try { f.Repair(); return (!f.StillBad(), (string?)null); }
                    catch (Exception ex) { Log.Error($"Repair {f.Title}: {ex}"); return (false, (string?)PlainError.Say(ex)); }
                });
                if (ok)
                {
                    fixedCount++;
                    restart |= f.Restart;
                    Log.Info("Repair tool fixed: " + f.Id);
                    Say("   Fixed" + (f.Restart ? " (takes effect after a restart)" : ""), TermKind.Success);
                    win.End(i + 2, RunState.Good, "Fixed" + (f.Restart ? ". It takes effect after a restart" : ""));
                }
                else
                {
                    failed++;
                    var why = error ?? "Windows kept the old setting (a policy or security software may be holding it).";
                    Log.Error($"Repair tool couldn't fix {f.Id}: {error ?? "still set afterwards"}");
                    Say("   Couldn't fix this one: " + why, TermKind.Error);
                    win.End(i + 2, RunState.Bad, why);
                }
            }

            how = failed == 0 ? $"{fixedCount} repaired" : $"{failed} couldn't be fixed";
            Say(failed == 0 ? $"All {fixedCount} repaired." : $"{fixedCount} repaired, {failed} couldn't be fixed.", failed == 0 ? TermKind.Success : TermKind.Warning);
            End(failed == 0 ? $"{Words.Count(fixedCount, "tweak")} repaired" : $"{Words.Count(failed, "tweak")} couldn't be fixed",
                failed == 0 ? (kept > 0 ? "What you ticked is back at Windows' default" : "Each one is back at Windows' default") + (restart ? ". Restart the PC to complete it." : ".") + (kept > 0 ? $" {kept} left as {(kept == 1 ? "it is" : "they are")}." : "") : $"{fixedCount} of {todo.Count} are repaired. The reason is under each one that isn't.",
                failed == 0, stay: failed > 0, failed == 0 ? "Done" : $"{fixedCount} of {todo.Count}");
        }
        catch (Exception ex)
        {
            Log.Error("Repair tool failed: " + ex);
            Say($"{tool.Title} stopped early. {PlainError.Say(ex)}", TermKind.Error);
            End(tool.Title + " stopped", PlainError.Say(ex) + " What was already repaired stays repaired. Run it again for the rest.", good: false, stay: true, "Stopped");
        }
        finally
        {
            _checkAgain = null;
            if (_running) SetRunning(vm, false);
        }
        if (how != null) Remember(vm, how);
        if (restart) _host!.SuggestRestart("The repaired settings take effect after a restart.");
    }
}
