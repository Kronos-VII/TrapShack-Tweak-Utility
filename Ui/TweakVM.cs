using System.ComponentModel;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>What one tweak card in the UI binds to.</summary>
public sealed class TweakVM : INotifyPropertyChanged, IDetails
{
    public Tweak T { get; }
    public Verdict V { get; private set; }

    bool _isOn;
    bool _busy;

    public TweakVM(Tweak tweak, Verdict verdict)
    {
        T = tweak;
        V = verdict;
        Tip = BuildTip();
        PageKey = PageDefs.KeyOf(tweak);
    }

    public string Title => T.Title;
    /// <summary>Set once by the main window: does this PC run on a battery at times?</summary>
    public static bool HasBattery { get; set; }
    public string Summary => HasBattery && T.BatteryNote is { } battery ? T.Summary + " " + battery : T.Summary;
    public string Group => T.Group;
    public string PageKey { get; }
    public bool IsOneShot => T.OneShot;
    public bool IsSwitch => !T.OneShot;
    public string PageTitle => PageDefs.Get(PageKey).Title;
    public bool IsAdvanced => T.Risk == Risk.Advanced;
    string? _glyph;
    public string RowGlyph => _glyph ??= TweakGlyph.For(T);
    public string Tip { get; }

    /// <summary>What there is to know beyond the line on its row. That line isn't said twice; "" when there is nothing more.</summary>
    public string DetailText => T.Detail is not { } d || d.Trim() == T.Summary ? "" : T.Summary.EndsWith('.') && d.StartsWith(T.Summary, StringComparison.Ordinal) ? d[T.Summary.Length..].Trim() : d;
    public bool HasDetail => DetailText.Length > 0;

    /// <summary>Everything it changes, a line each. It is only read when someone opens it, so none is left out.</summary>
    public List<string> ChangeLines => T.Actions.Select(a => a.Describe()).ToList();

    bool _picked;
    /// <summary>It is the row the panel at the right is about.</summary>
    public bool Picked { get => _picked; set { if (_picked == value) return; _picked = value; Raise(nameof(Picked)); } }

    /// <summary>What that panel says: what it does, what it costs, what it needs, how to undo it, and what it changes.</summary>
    public Details Details => new(Title, HasDetail ? DetailText : Summary,
        new("On this PC", _isOn ? "" : PcFacts.Now.About(T.Id)?.Says ?? "", PcFacts.Now.About(T.Id)?.How is Suits.Costs or Suits.NotYet),
        new(NoteWarns ? "Trade-off" : V.Fit == Fit.Unavailable && !_isOn ? "Not on this PC" : V.Fit == Fit.Recommended ? "Recommended for this PC" : "Good to know",
            Note ?? (V.Fit == Fit.Recommended && !_isOn ? T.OneShot ? _ran ? "" : "Apply recommended runs this once." : "Apply recommended turns this on." : ""), NoteWarns) { PickOn = PickOn },
        new("Needed afterwards", T.RestartRequired ? "Restart your PC for this to take effect." : T.SignOutRequired ? "Sign out of Windows and back in for this to take effect." : ""),
        new("Right now", StatusNote.StartsWith("Status: ") ? char.ToUpper(StatusNote[8]) + StatusNote[9..] : StatusNote),
        new("Restore", T.OneShot ? "" : T.StoreRestore ? "Reinstall the apps from the Microsoft Store to get them back."
            : _isOn ? "Switch it off to put it back. Quick actions can undo everything here at once." : "Once it is on, you can switch it off again."),
        DetailPart.Technical("What it changes", ChangeLines));

    /// <summary>Set once by the main window: does TrapShack hold the original value of this setting?</summary>
    public static Func<Tweak, bool> HasBackup { get; set; } = _ => false;

    public string StatusNote => TweakEngine.StatusText(V.Fit != Fit.Unavailable, T.OneShot, _isOn, HasBackup(T), NewValue(T));
    /// <summary>True for a setting that reads as off because an update of TrapShack changed what it sets.</summary>
    public static Func<Tweak, bool> NewValue = _ => false;

    /// <summary>The tile's bottom line: on or off, whether it can be undone, or why it can't be used here.</summary>
    public string StateLine =>
        T.OneShot ? V.Fit == Fit.Unavailable ? V.Note ?? "Not on this PC" : "Runs once, when you press Run"
        : _isOn ? HasBackup(T) ? "On  \u00b7  can be undone" : "On"
        : V.Fit == Fit.Unavailable ? V.Note ?? "Not on this PC" : "Off";
    public string StateTip => HasNote ? StatusNote + "\n" + Note : StatusNote;

    public bool IsOn => _isOn;

    /// <summary>
    /// What the badge shows. Once something is applied, "recommended" or "not available" no longer matter,
    /// so the card just shows the switch in its on position.
    /// </summary>
    Fit DisplayFit => _isOn && (V.Fit == Fit.Recommended || V.Fit == Fit.Unavailable) ? Fit.Optional : V.Fit;

    public string FitKind => DisplayFit.ToString();

    public string FitText => DisplayFit switch
    {
        Fit.Recommended => "Recommended",
        Fit.Caution => "Caution",
        Fit.Unavailable => "Not available",
        _ => "",
    };

    public string? Note => _isOn && V.Fit == Fit.Unavailable ? null : V.Note;
    public bool HasNote => !string.IsNullOrEmpty(Note);
    public bool NoteWarns => CautionWord.IsDownside(V.Fit, Note);

    /// <summary>Locked only when the tweak can't apply to this PC and isn't already on (so it can always be undone).</summary>
    public bool CanToggle => !_busy && (V.Fit != Fit.Unavailable || _isOn);

    /// <summary>Set while this row is on Debloat's Advanced list: the tab already says so, the row needn't.</summary>
    public bool OnAdvancedTab
    {
        get => _advancedTab;
        set { if (_advancedTab == value) return; _advancedTab = value; foreach (var n in new[] { nameof(Label), nameof(LabelKind), nameof(LabelGlyph), nameof(MarkSays), nameof(MarkMore) }) Raise(n); }
    }
    bool _advancedTab;

    string After => T.RestartRequired ? "Needs a restart" : T.SignOutRequired ? "Sign out required" : "";

    /// <summary>
    /// The one label a row shows, most important first: not available, why it has a warning,
    /// advanced, then what it needs. "warn" is amber, "info" grey, "" none.
    /// </summary>
    public (string Text, string Kind) RowTag =>
        DisplayFit == Fit.Unavailable ? ("Not available", "info") :
        DisplayFit == Fit.Caution ? (CautionWord.For(V.Note), "warn") :
        IsAdvanced && !_advancedTab ? ("Advanced", "warn") :
        After != "" ? (After, "info") :
        T.StoreRestore ? ("Store reinstall", "info") : ("", "");
    /// <summary>Recommended for this PC: the small T.T.U mark after its name.</summary>
    public bool IsPick => V.Fit == Fit.Recommended;
    /// <summary>The mark is lit: it is on, or for a clean-up, it has run.</summary>
    public bool PickOn => _isOn || _ran;
    public string PickSays => !IsPick ? "" : T.OneShot ? PickOn ? "Recommended for this PC, and done" : "Recommended for this PC. It hasn't run yet"
        : PickOn ? "Recommended for this PC, and on" : "Recommended for this PC. It is off right now";
    bool _ran;
    /// <summary>A one-time clean-up that has done its job.</summary>
    public bool Ran { get => _ran; set { if (_ran == value) return; _ran = value; Raise(nameof(PickOn)); Raise(nameof(PickSays)); Raise(nameof(Details)); } }
    public string AlsoTip => After == "" ? "" : T.RestartRequired ? "Needs a restart after you turn it on" : "You need to sign out after you turn it on";
    public string Label => RowTag.Text;
    public string LabelKind => RowTag.Kind;
    public string LabelGlyph => LabelKind switch
    {
        "warn" => "\uE7BA",
        "info" when Label == After => "again",
        "info" when Label == "Not available" => "\uE72E",
        "info" when Label == "Store reinstall" => "box",
        _ => "\uE946"
    };

    /// <summary>What the box of its mark says.</summary>
    public string MarkSays => Label == "" ? "" : Label == After ? (T.RestartRequired ? "It takes effect after you restart your PC." : "It takes effect after you sign out and in again.") : Label == "Store reinstall" ? "Switching it off doesn't bring these apps back. You get them from the Microsoft Store."
        : Note is { Length: > 0 } note ? note : Label == "Advanced" ? "It changes how Windows works. Read what it does before you turn it on." : "";
    /// <summary>A restart it needs as well.</summary>
    public string MarkMore => Label == "" || Label == After || After == "" || DisplayFit == Fit.Unavailable ? "" : AlsoTip + ".";

    public void SetOn(bool on)
    {
        _isOn = on;
        // Always raise, even if the value is unchanged, so a ToggleButton the user clicked snaps back to the real state.
        foreach (var name in new[] { nameof(IsOn), nameof(Details), nameof(CanToggle), nameof(FitKind), nameof(FitText), nameof(Note), nameof(HasNote), nameof(NoteWarns), nameof(Label), nameof(LabelKind), nameof(LabelGlyph), nameof(MarkSays), nameof(MarkMore), nameof(IsPick), nameof(PickOn), nameof(PickSays), nameof(StatusNote), nameof(StateLine), nameof(StateTip) })
            Raise(name);
    }

    /// <summary>Changes the verdict while the app is open (for example after Windows keeps resetting a setting).</summary>
    public void SetVerdict(Verdict v)
    {
        V = v;
        SetOn(_isOn);
    }

    public void SetBusy(bool busy)
    {
        _busy = busy;
        Raise(nameof(CanToggle));
    }

    string BuildTip()
    {
        var body = (T.Detail ?? T.Summary).Trim();
        if (body.Length > 230) body = body[..227].TrimEnd() + "…";
        var n = T.Actions.Count;
        var foot = new List<string> { n == 1 ? "1 change" : $"{n} changes" };
        foot.Add(T.StoreRestore ? "reinstall from Store to restore" : "fully reversible");
        if (T.RestartRequired) foot.Add("restart needed");
        else if (T.SignOutRequired) foot.Add("sign-out needed");
        return body + "\n\n" + string.Join(", ", foot);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
