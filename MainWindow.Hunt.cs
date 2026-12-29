using TrapShack.Core;
using TrapShack.Ui;

namespace TrapShack;

/// <summary>"Find the setting that causes a problem" on Repair tools: switching the settings for each round. The search itself is Core/CauseHunt.cs.</summary>
public partial class MainWindow
{
    /// <summary>What a search would test now, and what is on but can't be switched back and forth.</summary>
    (List<TweakVM> Test, List<TweakVM> Not) IPageHost.HuntSettings
    {
        get
        {
            var ours = _vms.Where(v => v.IsOn && !v.T.OneShot && _engine.ChangedByUs(v.T)).ToList();
            return (ours.Where(v => CauseHunt.CanTest(v.T)).ToList(), ours.Where(v => !CauseHunt.CanTest(v.T)).ToList());
        }
    }

    Task IPageHost.HuntAsync(HuntDo what) => CheckMode ? Task.CompletedTask : Changing(() => HuntCoreAsync(what));

    async Task HuntCoreAsync(HuntDo what)
    {
        if (((IPageHost)this).Busy) return;
        if (what == HuntDo.Start) { await HuntStartAsync(); return; }
        if (_settings.Hunt is not { } hunt) return;
        switch (what)
        {
            case HuntDo.Restarted:
                hunt.NeedsRestart = false;
                _settings.Save();
                return;
            case HuntDo.Gone or HuntDo.Still:
                if (hunt.Over || hunt.SetAt == null) return;
                // an answer only counts for the settings it was asked about
                if (await HuntDiffersAsync(hunt) is { Count: > 0 } moved)
                {
                    Log.Info("Changed during this round: " + string.Join(", ", moved.Select(v => v.T.Id)));
                    await HuntSwitchAsync(hunt);
                    if (hunt.SetAt != null) hunt.Note = $"{NameSome(moved)} changed during this round, so it was set up again. Test once more.";
                    _settings.Save();
                    return;
                }
                hunt.Answers.Add(what == HuntDo.Gone);
                break;
            case HuntDo.Back:
                if (hunt.Answers.Count == 0) return;
                hunt.Answers.RemoveAt(hunt.Answers.Count - 1);
                break;
            case HuntDo.Retry: break;
            case HuntDo.Stop:
                if (hunt.Over && hunt.SetAt != null) { _settings.Hunt = null; _settings.Save(); return; }   // only the result is put away
                await HuntStopAsync(hunt);
                return;
        }
        await HuntSwitchAsync(hunt);
        if (hunt.Over && hunt.SetAt != null) HuntDone(hunt);
    }

    async Task HuntStartAsync()
    {
        var (test, not) = ((IPageHost)this).HuntSettings;
        if (test.Count == 0) return;
        var hunt = CauseHunt.Start(test.Select(v => v.T), not.Select(v => v.T.Id));
        if (!Dialogs.Confirm(this, "Find the setting that causes a problem",
                $"First TrapShack switches off {(test.Count == 1 ? "the one setting" : $"all {test.Count} settings")} it can test. You check whether the problem is gone, and it narrows down from there.\n\n" +
                "Check that the problem is there right now. If it isn't, there is nothing to compare with.\n\n" +
                "A registry backup is made first, and Stop puts everything back on at any time.", "Start"))
            return;

        _busy = true;
        var backupError = await Task.Run(() =>
        {
            try { RegBackup.Create(test.Select(v => v.T), RegBackup.HuntLabel); return null; }
            catch (Exception ex) { Log.Error("Registry backup: " + ex); return PlainError.Say(ex); }
        });
        _busy = false;
        // the list of what has to go back on must be on the drive before anything goes off
        _settings.Hunt = hunt;
        if (backupError != null || !_settings.Save())
        {
            _settings.Hunt = null;
            Dialogs.Info(this, "Nothing was changed", "TrapShack couldn't save how your settings are now, so it stopped before changing anything.\n\n" + (backupError ?? "Check that the drive isn't full or write-protected."));
            return;
        }
        Journal.Add(Journal.Change, "Started looking for the setting that causes a problem", $"{Words.Count(test.Count, "setting")} to test");
        await HuntSwitchAsync(hunt);
        if (hunt.Groups.Count > 0) return;
        _settings.Hunt = null;
        _settings.Save();
        Dialogs.Info(this, "Nothing to test", "None of these settings goes off when it is switched off, so they were left on.");
    }

    async Task HuntStopAsync(CauseHunt hunt)
    {
        // one that Windows won't switch on any more mustn't keep the search open for ever: the window named it, and so does the history
        var left = await HuntSwitchAsync(hunt, new HashSet<string>());
        _settings.Hunt = null;
        _settings.Save();
        Journal.Add(Journal.Change, "Stopped looking for the setting that causes a problem", left.Count > 0 ? "Still off: " + NameSome(left) : "Every tested setting is back on");
        SetStatus(left.Count > 0 ? "Stopped. Still off: " + NameSome(left) : "Stopped. Every tested setting is back on");
        QueueRestartPrompt();
    }

    void HuntDone(CauseHunt hunt)
    {
        var step = hunt.Next();
        var found = step.Kind == HuntKind.Found ? HuntVms(step.Off.SelectMany(i => hunt.Groups[i])) : new();
        foreach (var v in found)   // it stays off: nothing recommends it or puts it back behind your back
        {
            _engine.State.Set(KeepWindowsKey + v.T.Id, "1");
            v.SetVerdict(Judge(v.T));
        }
        Journal.Add(found.Count > 0 ? Journal.Solved : Journal.Change,
            found.Count > 0 ? $"Found what caused a problem: {NameSome(found)}" : "Looked for the setting that causes a problem",
            found.Count > 0 ? "Switched off. The other tested settings are back on" : "No single setting causes it. Every tested setting is back on");
        RefreshViews();
        QueueRestartPrompt();
    }

    List<TweakVM> HuntVms(IEnumerable<string> ids) => ids.Select(id => _vms.FirstOrDefault(v => v.T.Id == id)).OfType<TweakVM>().ToList();

    Task<List<bool>> ReadAsync(List<TweakVM> settings) => Task.Run(() =>
        settings.AsParallel().AsOrdered().WithDegreeOfParallelism(4).Select(v => _engine.IsApplied(v.T)).ToList());

    /// <summary>Settings that aren't how this round needs them.</summary>
    async Task<List<TweakVM>> HuntDiffersAsync(CauseHunt hunt, IReadOnlySet<string>? off = null)
    {
        off ??= hunt.OffNow();
        var all = HuntVms(hunt.All());
        var on = await ReadAsync(all);
        for (var i = 0; i < all.Count; i++) if (all[i].IsOn != on[i]) all[i].SetOn(on[i]);
        return all.Where((v, i) => on[i] == off.Contains(v.T.Id)).ToList();
    }

    /// <summary>
    /// Puts every setting where this round needs it, reads all of them back and notes that the round is ready. What
    /// didn't work is returned, and stays noted on the page. The place in the search is saved before anything changes.
    /// </summary>
    async Task<List<TweakVM>> HuntSwitchAsync(CauseHunt hunt, HashSet<string>? off = null)
    {
        var stopping = off != null;
        off ??= hunt.OffNow();
        var restartWaits = hunt.SetAt == null ? hunt.NeedsRestart : hunt.WaitsForRestart();   // also when the round before this never got ready
        (hunt.SetAt, hunt.Note) = (null, null);
        if (!_settings.Save()) Log.Error("The place in the search couldn't be saved");

        _busy = true;
        HideRestartBar();
        var errors = new Dictionary<string, string>();
        var touched = new HashSet<TweakVM>();
        var first = hunt.Answers.Count == 0 && !stopping;
        var wrong = await HuntDiffersAsync(hunt, off);
        var all = HuntVms(hunt.All());
        if (wrong.Count > 0)
        {
            var steps = CauseHunt.Steps(all.Select(v => v.T).ToList(), off, all.Where(v => v.IsOn).Select(v => v.T.Id).ToHashSet());
            // saved before the first switch: if the PC or the app stops halfway, it is still known afterwards
            hunt.NeedsRestart = restartWaits |= steps.Any(s => CauseHunt.AsksRestart(s.Setting));
            _settings.Save();
            Apply.Begin(stopping ? "Putting your settings back on" : hunt.Over ? "Finishing the search" : $"Setting up round {hunt.Round}",
                steps.Select(s => (s.Setting.Title, s.On ? "Back on" : "Off for this round")).ToList(), false);
            var originals = first ? all.ToDictionary(v => v, v => _engine.Originals(v.T)) : new();
            for (var i = 0; i < steps.Count; i++)
            {
                var (t, on) = steps[i];
                Apply.StartStep(i, (on ? "On: " : "Off: ") + t.Title);
                var error = await Task.Run(() => HuntSwitch(t, on));
                if (error != null) errors[t.Id] = error; else errors.Remove(t.Id);
                touched.Add(all.First(v => v.T == t));
                Apply.EndStep(i);
            }
            wrong = await HuntDiffersAsync(hunt, off);
            // before the first answer, what won't go off is left out: it is put back as it was and stays on for the whole search
            while (first && wrong.Count > 0)
            {
                foreach (var v in wrong)
                {
                    if (await Task.Run(() => HuntSwitch(v.T, true)) == null) _engine.KeepOriginals(originals[v]);   // its undo stays what it was
                    hunt.LeaveOut(v.T.Id);
                    Log.Info($"Left out of the search: {v.T.Title}. {errors.GetValueOrDefault(v.T.Id) ?? "It stays on when it is switched off."}");
                }
                wrong = await HuntDiffersAsync(hunt);
            }
            await Task.Run(() => LiveSettings.Tell(touched.Select(v => v.T)));
            foreach (var v in touched) if (off.Contains(v.T.Id) != v.IsOn) NoteRestart(v);
        }

        if (wrong.Count == 0) hunt.SetAt = DateTime.Now;
        else hunt.Note = $"{NameSome(wrong)} couldn't be switched {(off.Contains(wrong[0].T.Id) ? "off" : "back on")}." + (errors.GetValueOrDefault(wrong[0].T.Id) is { } why ? " " + why : "");
        hunt.NeedsRestart = restartWaits;
        _settings.Save();

        if (touched.Count > 0)
        {
            var step = hunt.Next();
            var (title, text) = wrong.Count > 0 ? ("Not everything could be switched", hunt.Note!)
                : stopping ? ("Everything is back on", "Every setting that was tested is on again.")
                : step.Kind == HuntKind.Found ? ("Found it", "The rest of your settings are back on.")
                : hunt.Over ? ("The search is done", "Every setting that was tested is on again.")
                : ($"Round {hunt.Round} is ready", hunt.NeedsRestart ? "Restart the PC, then see whether the problem is gone." : "See whether the problem is gone, then answer on the page.");
            Apply.Finish(title, text, touched.Count, wrong.Count, autoClose: wrong.Count == 0);
            await Apply.WaitClosedAsync();
        }
        _busy = false;
        RefreshViews();
        return wrong;
    }

    /// <summary>Null when it worked. A setting's own Undo and switch, without what those note for a choice you made yourself.</summary>
    string? HuntSwitch(Tweak t, bool on)
    {
        try { if (on) _engine.Apply(t); else _engine.Revert(t); return null; }
        catch (Exception ex) { Log.Error($"Search, {t.Id} {(on ? "on" : "off")}: {ex}"); return PlainError.Say(ex); }
    }
}
