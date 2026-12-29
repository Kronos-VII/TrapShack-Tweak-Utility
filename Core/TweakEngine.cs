using System.Security;

namespace TrapShack.Core;

/// <summary>Applies, detects and reverts tweaks. All methods are blocking: call them off the UI thread.</summary>
public sealed class TweakEngine
{
    public StateStore State { get; } = new();

    /// <summary>Every setting of the app, so undoing one can look after the others that share something with it.</summary>
    public IReadOnlyList<Tweak> All { get; set; } = Array.Empty<Tweak>();

    static string Key(Tweak t, int index) => $"{t.Id}/{index}";

    /// <summary>The parts of a tweak that apply to this PC, each with its place in the tweak's own list (its undo key).</summary>
    static List<(TweakAction Action, int Index)> ApplicableActions(Tweak t) =>
        t.Actions.Select((a, i) => (Action: a, Index: i)).Where(x => x.Action.IsApplicable()).ToList();

    /// <summary>
    /// A tweak is "on" when every action that applies to this PC is currently in effect.
    /// This is read straight from Windows, so settings applied earlier (or by other tools) are detected too.
    /// </summary>
    public bool IsApplied(Tweak t)
    {
        try
        {
            var applicable = t.Actions.Where(a => a.IsApplicable()).ToList();
            return applicable.Count > 0 && applicable.All(a => a.IsApplied());
        }
        // a file another program holds open for a moment: not known to be on, so not shown as on, and the rest carries on
        catch (Exception ex) { Log.Error($"Reading {t.Id}: {ex.Message}"); return false; }
    }

    public bool IsAvailable(Tweak t) => t.Actions.Any(a => a.IsApplicable());

    /// <summary>True when TrapShack itself changed this tweak (so there is a backup to restore from).</summary>
    public bool HasBackup(Tweak t) => State.HasPrefix(t.Id + "/");

    /// <summary>True when TrapShack really changed something for it: not only parts that were like that already.</summary>
    public bool ChangedByUs(Tweak t) => Enumerable.Range(0, t.Actions.Count).Any(i => State.Get(Key(t, i)) is { } saved && saved != AlreadySet);

    /// <summary>The originals saved for a tweak, by its parts.</summary>
    public List<(string Part, string Original)> Originals(Tweak t) =>
        Enumerable.Range(0, t.Actions.Count).Select(i => (Key(t, i), State.Get(Key(t, i)))).Where(x => x.Item2 != null).Select(x => (x.Item1, x.Item2!)).ToList();

    /// <summary>
    /// Gives a tweak that is on again the originals it had before. Undoing forgets them, so one that stayed on all the same
    /// would otherwise count as "like this before TrapShack".
    /// </summary>
    public void KeepOriginals(IEnumerable<(string Part, string Original)> saved)
    {
        foreach (var (part, original) in saved) State.SetOriginal(part, original);
    }

    /// <summary>One plain sentence about where a tweak stands, for its details panel.</summary>
    public static string StatusText(bool available, bool oneShot, bool on, bool saved, bool newValue = false) =>
        oneShot ? "Status: a one-time action. It only runs when you press its button."
        : on ? saved ? "Status: on. Your original setting is saved, so switching it off puts it back."
                     : "Status: on already, before TrapShack. Switching it off sets Windows' own default."
        : !available ? "Status: not available on this PC, so it's locked."
        : newValue ? "Status: off. A TrapShack update gave this setting a new value. Switch it on to use it, or leave it off."
        : saved ? "Status: off. Windows or another program changed it back after TrapShack switched it on."
        : "Status: off. Nothing has been changed.";

    /// <summary>
    /// Applies every action. If anything fails, everything this call already touched is put back,
    /// so a tweak is never left half-applied. Applying twice is safe: parts already in effect are left alone.
    /// </summary>
    public void Apply(Tweak t, Action<int>? onStep = null)
    {
        Log.Info($"Apply {t.Id}");
        AskAgain(t);
        var actions = ApplicableActions(t);
        if (actions.Count == 0) throw new TweakException("This doesn't apply to your PC, so nothing was changed.");
        RequireAdmin(actions.Select(x => x.Action));

        var touched = new List<int>();
        var reached = new HashSet<int>();
        var ordinal = 0;
        var early = new List<(int Index, string Key, string? Before)>();
        try
        {
            // Written to disk before anything changes and removed when done: if the PC or the app goes down mid-way,
            // the next start knows which setting may be half-applied and offers to put it back. The originals of its registry
            // values go in with the same save, because a save per value is most of the time an apply takes. Every part is
            // still looked at again when its turn comes. (Putting back a value that wasn't changed yet changes nothing.)
            var first = new Dictionary<string, string?> { [PendingKey] = t.Id };
            foreach (var (action, i) in actions)
            {
                var (key, before) = (Key(t, i), State.Get(Key(t, i)));
                if (action is not (RegistryAction or RegistryDeleteAction) || before is not (null or AlreadySet)) continue;
                try { first[key] = action.IsApplied() ? AlreadySet : action.Capture() ?? ""; }
                catch (Exception ex) { Log.Quiet($"Reading {key} before its turn: {ex.Message}"); continue; }
                early.Add((i, key, before));
            }
            State.Change(first, must: true);

            foreach (var (action, i) in actions)
            {
                onStep?.Invoke(ordinal++);
                var key = Key(t, i);
                reached.Add(i);
                var saved = State.Get(key);
                var isEarly = early.Any(e => e.Index == i);
                if (action.IsApplied())
                {
                    // Already in the tweaked state (you set it yourself, Windows ships that way, or another setting that
                    // shares the value is on): TrapShack changes nothing, and undoing must not change it either.
                    if (saved == null || isEarly && saved != AlreadySet) State.SetOriginal(key, AlreadySet);
                    continue;
                }

                // A part that was "already set" last time but isn't any more has a new original worth keeping.
                if (saved is null or AlreadySet || isEarly)
                {
                    var original = action.Capture() ?? "";
                    if (original != saved) State.SetOriginal(key, original);
                }
                touched.Add(i);
                action.Apply();
            }
        }
        catch (Exception ex)
        {
            Log.Error($"Apply {t.Id} failed: {ex.Message}. Rolling back.");
            for (var n = touched.Count - 1; n >= 0; n--) TryPutBack(t, touched[n]);
            // parts it never got to keep the record they had
            State.Change(early.Where(e => !reached.Contains(e.Index)).Select(e => new KeyValuePair<string, string?>(e.Key, e.Before)));
            // parts that were already set and not touched need no record of a tweak that didn't go through
            if (touched.Count == 0 || actions.All(x => State.Get(Key(t, x.Index)) is null or AlreadySet)) State.RemovePrefix(t.Id + "/");
            throw Friendly(ex);
        }
        finally { State.Remove(PendingKey); }
    }

    /// <summary>Puts one part back to its saved original. The backup is only forgotten once that worked.</summary>
    bool TryPutBack(Tweak t, int index)
    {
        var key = Key(t, index);
        var saved = State.Get(key);
        try
        {
            if (saved != AlreadySet) t.Actions[index].Revert(string.IsNullOrEmpty(saved) ? null : saved);
            State.Remove(key);
            return true;
        }
        catch (Exception ex)
        {
            Log.Error($"Putting back {t.Id}/{index} failed: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Puts back only the parts of a setting that were actually changed (those with a saved original), and leaves
    /// the rest alone. Used after an apply was interrupted part-way.
    /// </summary>
    public void RevertSaved(Tweak t)
    {
        for (var i = t.Actions.Count - 1; i >= 0; i--)
            if (State.Has(Key(t, i))) TryPutBack(t, i);
    }

    /// <summary>
    /// When two switches for the same thing became one, the original saved by the one that is gone moves to the one that
    /// stays, so undo still puts back what was there before TrapShack.
    /// </summary>
    public void AdoptRetired(IEnumerable<Tweak> retired, IReadOnlyList<Tweak> live)
    {
        var pending = State.Get(PendingKey);
        foreach (var old in retired.Where(HasBackup))
        {
            if (old.Id == pending) continue;   // interrupted half-way: the next question puts it back with its own saved originals

            for (var i = 0; i < old.Actions.Count; i++)
            {
                if (State.Get(Key(old, i)) is not { } saved) continue;
                if (saved == AlreadySet) { State.Remove(Key(old, i)); continue; }
                var moved = false;
                foreach (var t in live)
                    for (var j = 0; j < t.Actions.Count; j++)
                        if (SameChange(old.Actions[i], t.Actions[j]))
                        {
                            // "DWord|4" / "disabled": the one that stays was applied second, so it only saw the other one's change
                            var have = State.Get(Key(t, j));
                            if (have is null or AlreadySet || (t.Actions[j] is ServiceAction && (have == "DWord|4" || have.StartsWith("disabled|", StringComparison.Ordinal))))
                                State.SetOriginal(Key(t, j), saved);
                            else if (have != saved) continue;   // two different originals: both stay, and this one's turn comes once the other is undone
                            moved = true;
                        }
                if (!moved) continue;
                State.Remove(Key(old, i));
                Log.Info($"{old.Id} is now part of another setting; its saved original moved there");
            }
        }
    }

    static bool SameChange(TweakAction a, TweakAction b) => (a, b) switch
    {
        (RegistryAction x, RegistryAction y) => x.ValueKey == y.ValueKey && x.TargetText == y.TargetText,
        (ServiceAction x, ServiceAction y) => x.ServiceName == y.ServiceName && x.TargetMode == y.TargetMode,
        _ => false,
    };

    /// <summary>
    /// Saved for a part of a setting that was already in the wanted state when it was applied. Undo leaves such a part
    /// untouched. (Older versions saved an empty text here; that still means "no original known, use Windows' default".)
    /// </summary>
    public const string AlreadySet = "=already-set";

    /// <summary>State key holding the id of a setting that was being applied when the app last stopped.</summary>
    public const string PendingKey = "app.pending-apply";

    /// <summary>
    /// Restores the original state. Safe to call when the tweak was never applied: parts that aren't in effect and have
    /// no saved original are left alone. A part that fails doesn't stop the others, and keeps its backup for another try.
    /// Returns a hint to show the user when there's something to know.
    /// </summary>
    public string? Revert(Tweak t, Action<int>? onStep = null)
    {
        Log.Info($"Revert {t.Id}");
        AskAgain(t);
        // Also the parts that were changed back when they counted here and no longer do (a feature or a Windows version
        // that came or went since): what was saved for them is put back as well.
        bool Saved(int i) => State.Get(Key(t, i)) is { } s && s != AlreadySet;
        var actions = t.Actions.Select((a, i) => (Action: a, Index: i))
            .Where(x => x.Action.IsApplicable() || (Saved(x.Index) && x.Action.CanPutBack())).ToList();
        // and the ones Windows won't tell about right now keep their backup for another try
        var unknown = Enumerable.Range(0, t.Actions.Count).Where(i => t.Actions[i].Unknown && Saved(i)).ToList();
        RequireAdmin(actions.Select(x => x.Action));

        // Applying records every part. With records for some parts only, the others were never TrapShack's: they were added
        // to the setting by an update, or the records came from a switch that was merged into this one.
        var ours = HasBackup(t);
        var ordinal = 0;
        var restored = 0;
        var leftAlone = 0;
        var errors = new List<string>();
        // What is back is forgotten with one save instead of one per part. If the PC goes down before it, the backup is still
        // there, and putting a registry value back twice does no harm; anything else is noted at once.
        var back = new Dictionary<string, string?>();
        void Forget() { State.Change(back); back.Clear(); }
        for (var n = actions.Count - 1; n >= 0; n--)   // last change first, the reverse of applying
        {
            var (action, index) = actions[n];
            onStep?.Invoke(ordinal++);
            var key = Key(t, index);
            var saved = State.Get(key);
            try
            {
                if (saved == AlreadySet) leftAlone++;                          // like this before TrapShack: leave it exactly as it is
                else if (saved != null || (!ours && action.IsApplied()))       // without either there is nothing to undo
                {
                    var others = string.IsNullOrEmpty(saved) ? new() : Corrections(t, action, saved);
                    action.Revert(string.IsNullOrEmpty(saved) ? null : saved);
                    foreach (var (k, original) in others) State.SetOriginal(k, original);
                    restored++;
                }
                back[key] = null;
                if (action is not (RegistryAction or RegistryDeleteAction) && saved != AlreadySet) Forget();
            }
            catch (Exception ex)
            {
                Log.Error($"Undo {t.Id}/{index} failed: {ex.Message}");
                errors.Add(Friendly(ex).Message);
            }
        }

        // everything went back: whatever else was noted for it goes in the same save
        if (unknown.Count == 0 && errors.Count == 0) for (var i = 0; i < t.Actions.Count; i++) back[Key(t, i)] = null;
        Forget();

        if (unknown.Count > 0)
            throw new TweakException("Windows' list of scheduled tasks couldn't be read, so " + (unknown.Count == 1 ? "one task" : $"{unknown.Count} tasks") +
                " couldn't be put back yet. The backup is kept, so restart the PC and switch it off again." + (errors.Count > 0 ? " " + errors[0] : ""));

        if (errors.Count > 0)
            throw new TweakException(errors.Count == actions.Count
                ? errors[0]
                : $"{restored} of {actions.Count} changes were put back. The rest failed, and their backups are kept so you can try again: {errors[0]}");

        State.RemovePrefix(t.Id + "/");
        if (t.StoreRestore) return "These apps were removed from Windows itself. To get them back, reinstall them from the Microsoft Store.";
        if (restored > 0 && actions.All(x => x.Action is RegistryAction r && r.IsApplied() && r.CurrentIsDefault(out _)))
            return "It is back to Windows' own value. That is the same as this setting, so it still shows as on.";
        if (restored == 0 && leftAlone > 0)
            return "This was already set before TrapShack (or by another switch that shares it), so it was left as it is. Switch it off once more to set Windows' default.";
        return null;
    }

    /// <summary>The saved originals of other settings that only saw what this one had changed, and what they should be.</summary>
    List<(string Key, string Original)> Corrections(Tweak t, TweakAction action, string saved)
    {
        var list = new List<(string, string)>();
        foreach (var o in All)
        {
            if (o.Id == t.Id || !HasBackup(o)) continue;
            for (var i = 0; i < o.Actions.Count; i++)
                if (State.Get(Key(o, i)) is { Length: > 0 } theirs && theirs != AlreadySet && action.Corrected(o.Actions[i], theirs, saved) is { } right && right != theirs)
                    list.Add((Key(o, i), right));
        }
        return list;
    }

    /// <summary>When Windows didn't say earlier which scheduled tasks there are, it is asked once more before anything is decided on that.</summary>
    static void AskAgain(Tweak t)
    {
        if (Shell.DryRunner == null && t.Actions.Any(a => a.Unknown)) Caches.RefreshTasks();
    }

    static void RequireAdmin(IEnumerable<TweakAction> actions)
    {
        if (!Privileges.IsAdmin && actions.Any(a => a.NeedsAdmin))
            throw new TweakException("This needs administrator rights, so nothing was changed. Close TrapShack, right-click it and choose Run as administrator.");
    }

    /// <summary>Turns Windows' own error into a sentence that says what to do. The original goes to the log.</summary>
    static TweakException Friendly(Exception ex) => ex switch
    {
        TweakException t => t,
        UnauthorizedAccessException or SecurityException => new TweakException(
            "Windows refused access. The setting may be protected by Windows, your antivirus or a work policy.", ex),
        _ => new TweakException(ex.Message, ex),
    };
}

/// <summary>An apply or undo that didn't work, with a message meant for the user.</summary>
public sealed class TweakException : Exception
{
    public TweakException(string message, Exception? inner = null) : base(message, inner) { }
}
