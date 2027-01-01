using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>One startup program on the page.</summary>
public sealed class StartupVM : DetailRow, IFindable
{
    public override Details Details => new(Name, Sub,
        new("Startup time", Removed != null || !E.Enabled ? "" : E.DelayMs > 0 ? Impact + " last time." : "Windows recorded no delay for it."),
        new(Advice == StartupPage.Keep ? "Best kept on" : Advice == StartupPage.Safe ? "Safe to switch off" : "Good to know", Removed != null || E.Leftover ? "" : AdviceTip ?? "Nothing is known that depends on it. Switch it on again if you miss something.", Advice == StartupPage.Keep),
        new("Leftover", Removed == null && E.Leftover ? "The program is gone and only this entry is left. Removing it changes nothing else, and it can be put back." : ""),
        DetailPart.Technical("What starts it", E.Command.Length > 0 ? new[] { E.Command } : null));

    string IFindable.Words => $"{Name} {Sub} {Note}";
    /// <summary>The section it is in. A switch doesn't move it, so it stays under the mouse; it moves when you leave the page.</summary>
    internal string? Place { get; set; }
    public StartupVM(StartupEntry e) { E = e; }
    /// <summary>One that was removed and can be put back.</summary>
    public StartupVM(RemovedStartup r) : this(new StartupEntry { Name = r.Name, Command = r.Command, Where = $"Removed on {r.When:d MMMM yyyy}. Its program was no longer there." }) { Removed = r; }
    public StartupEntry E { get; }
    public RemovedStartup? Removed { get; }
    public bool HasSwitch => Removed == null;
    public bool HasAction => Removed != null || E.Leftover;
    public string Action => Removed != null ? "Put back" : "Remove";
    public string ActionTip => Removed != null ? "Puts this entry back as it was" : "Removes this leftover entry. You can put it back under Removed";
    public string Name => E.Name;
    public string Sub => string.IsNullOrEmpty(E.Publisher) || E.Where.Length == 0 ? E.Where : E.Publisher + ", " + (E.Where.StartsWith("Microsoft") ? E.Where : char.ToLowerInvariant(E.Where[0]) + E.Where[1..]);
    /// <summary>What switching it off would cost, where that is known, and the command that starts it.</summary>
    public string Tip => (E.Enabled && !E.Leftover && Removed == null && AdviceTip is { } why ? why + "\n\n" : "") + E.Command;

    ImageSource? _icon;
    public ImageSource? Icon { get => _icon; set { if (Set(ref _icon, value)) Raise(nameof(NoIcon)); } }
    public bool NoIcon => _icon == null;

    public bool Enabled => E.Enabled;
    bool _busy;
    public bool NotBusy { get => !_busy && !E.Locked; set { _busy = !value; Raise(); } }
    public void Refresh() { Raise(nameof(Details)); Raise(nameof(Advice)); Raise(nameof(Note)); Raise(nameof(HasNote)); Raise(nameof(AdviceGlyph)); Raise(nameof(MarkKind)); Raise(nameof(MarkSays)); Raise(nameof(Enabled)); Raise(nameof(Impact)); Raise(nameof(HasImpact)); }

    /// <summary>"Keep this on" or "Safe to switch off", only where that is certain and only while it is on.</summary>
    public string Advice => !E.Enabled || Removed != null || E.Leftover ? "" : StartupPage.AdviceFor(this);
    /// <summary>What stands on its row: the advice, or that only the entry was left behind.</summary>
    public string Note => Removed == null && E.Leftover ? "Its program is gone" : Advice;
    public bool HasNote => Note.Length > 0;
    public string AdviceGlyph => Note != Advice ? "info" : Advice == StartupPage.Keep ? "shield" : "\uE7E8";
    public string MarkKind => Note == StartupPage.Safe ? "good" : "info";
    public string MarkSays => Note == Advice ? AdviceTip ?? "" : "The program isn't on this PC any more. Remove only takes this entry away, and you can put it back.";
    public string? AdviceTip => Advice == StartupPage.Safe ? "Nothing in Windows needs it. It still works when you open it yourself, but it can't notify you until then." : StartupPage.StartupWarning(this);
    public string TagKind => "optional";

    public string Impact => E.DelayMs <= 0 ? (E.Enabled ? "No startup delay recorded" : "Off: doesn't start with Windows")
        : $"Slowed startup by {(E.DelayMs >= 1000 ? $"{E.DelayMs / 1000.0:0.#} s" : $"{E.DelayMs} ms")}";
    public bool HasImpact => E.DelayMs > 0;
}

/// <summary>The Startup apps page.</summary>
public partial class StartupPage : UserControl, ISectionPage
{
    List<StartupVM> _all = new(), _removed = new();
    readonly Dictionary<string, ImageSource?> _icons = new(StringComparer.OrdinalIgnoreCase);
    bool _loading, _again;
    string _bootText = "";

    public SectionDeck Deck { get; }

    public StartupPage()
    {
        InitializeComponent();
        Deck = new(PageList, OpenAllBtn); Work.Follow(Deck);
        foreach (var s in new[] { SecSlow, SecOn, SecOff, SecRemoved }) s.Has = false;
        Deck.Keep(Search, SearchHint, NoneFound, SecSlow, SecOn, SecOff, SecRemoved);
        // what you switched moves to its new section once you have left the page
        IsVisibleChanged += (_, _) => { if (!IsVisible) { foreach (var v in _all) v.Place = null; Refresh(); } };
    }

    public void FocusSearch() => Search.Focus();

    public async Task LoadAsync()
    {
        if (_loading) { _again = true; return; }   // something changed meanwhile: read once more afterwards
        _loading = true;
        // the list from last time stays on screen while it's re-read, so the page is ready at once
        Loading.Visibility = _all.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        try
        {
            var (items, boot, removed) = await Task.Run(() => (StartupApps.Read(), StartupApps.LastBootTime(), StartupRemoval.All()));
            _removed = removed.Select(r => new StartupVM(r)).ToList();
            var before = _all;
            _all = items.Select(e => before.FirstOrDefault(v => v.E.SameAs(e)) ?? new StartupVM(e)).ToList();   // a program that hasn't changed keeps its row
            foreach (var vm in _all) if (vm.E.FilePath is { } fp && _icons.TryGetValue(fp, out var known)) vm.Icon = known;
            _bootText = boot is TimeSpan t ? $"Last startup took {t.TotalSeconds:0} seconds. " : "";
            Refresh();
            // icons come in the background
            foreach (var vm in _all.ToList())
            {
                var path = vm.E.FilePath;
                if (path != null && _icons.ContainsKey(path)) continue;   // already shown from last time
                vm.Icon = await Task.Run(() => { return vm.E.Kind == StartupKind.Store ? Picture(path) : ShellIcon.For(path); });
                if (path != null) _icons[path] = vm.Icon;
            }
        }
        catch (Exception ex) { Log.Error("Startup apps: " + ex); Empty.Text = "The startup programs couldn't be read. " + PlainError.Say(ex); Empty.Action = "Try again"; Empty.Visibility = Visibility.Visible; }
        finally { _loading = false; Loading.Visibility = Visibility.Collapsed; }
        if (_again) { _again = false; await LoadAsync(); }
    }

    /// <summary>A Store app's own icon file.</summary>
    static ImageSource? Picture(string? file)
    {
        if (file == null) return null;
        try
        {
            using var fs = System.IO.File.OpenRead(file);   // read the bytes directly: works for files inside WindowsApps too
            var bi = new System.Windows.Media.Imaging.BitmapImage();
            bi.BeginInit();
            bi.StreamSource = fs;
            bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bi.EndInit();
            bi.Freeze();
            return bi;
        }
        catch { return null; }
    }

    // ------------------------------------------------------------------ the sections
    internal const string Slow = "Slow to start", On = "Switched on", Off = "Switched off", Gone = "Removed";

    /// <summary>The one section a program belongs in.</summary>
    internal static string PlaceOf(StartupVM v) => v.Removed != null ? Gone : !v.E.Enabled ? Off : v.E.DelayMs >= 400 && !v.E.Leftover ? Slow : On;

    /// <summary>In a section: the slowest first, then what you can do without, and what to keep on last.</summary>
    internal static List<StartupVM> Under(string place, IEnumerable<StartupVM> all) => all.Where(v => (v.Place ??= PlaceOf(v)) == place)
        .OrderByDescending(v => v.E.DelayMs).ThenByDescending(v => v.E.Leftover).ThenBy(v => AdviceFor(v) switch { Safe => 0, "" => 1, _ => 2 })
        .ThenBy(v => v.Name, StringComparer.OrdinalIgnoreCase).ToList();

    void Refresh()
    {
        foreach (var (place, section, list) in new[] { (Slow, SecSlow, SlowList), (On, SecOn, OnList), (Off, SecOff, OffList), (Gone, SecRemoved, RemovedList) })
        {
            var rows = Under(place, _all.Concat(_removed));
            if (list.ItemsSource is not List<StartupVM> now || !now.SequenceEqual(rows)) list.ItemsSource = rows;
            section.Has = rows.Count > 0;
        }
        var none = _all.Count + _removed.Count == 0;
        Empty.Visibility = none ? Visibility.Visible : Visibility.Collapsed;
        if (none) { Empty.Text = "Nothing starts with Windows on this PC."; Empty.Action = ""; }
        UpdateFigures();
        Deck.Fit();
    }

    /// <summary>For Home: the delay the enabled programs added to the last start, how many of them are slow, and how many are on.</summary>
    public (int Ms, int Slow, int On)? Added { get; private set; }
    public event Action? Counted;

    void UpdateFigures()
    {
        var on = _all.Count(v => v.E.Enabled);
        Added = ((int)_all.Where(v => v.E.Enabled).Sum(v => (long)Math.Max(0, v.E.DelayMs)), _all.Count(v => v.E.Enabled && v.E.DelayMs >= 400), on);
        Counted?.Invoke();
        var secs = Regex.Match(_bootText, @"\d+").Value;
        (StatBoot.Figure, StatBoot.Says) = secs.Length > 0 ? ($"{secs} seconds", "Measured by Windows") : ("", "");
        (StatOn.Figure, StatOn.Says) = ($"{on} / {_all.Count}", $"{_all.Count - on} switched off");
        (StatSlow.Figure, StatSlow.Says) = (Added.Value.Slow.ToString(), Added.Value.Ms > 0 ? $"{Added.Value.Ms / 1000.0:0.0} s measured in all" : "");
        // only what Windows measured; with neither there is nothing to say that the line above and the sections don't
        StatBoot.Visibility = secs.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        StatSlow.Visibility = _all.Any(v => v.E.DelayMs > 0) ? Visibility.Visible : Visibility.Collapsed;
        Stats.Visibility = StatBoot.Visibility == Visibility.Visible || StatSlow.Visibility == Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
        StatLine.Text = (_all.Count > 0 ? $"{on} of {Words.Count(_all.Count, "program")} start with Windows." : "");   // many PCs don't record how long it took
        // what is true now, also right after a switch
        var slow = SlowList.Items.SourceCollection.OfType<StartupVM>().Count(v => v.E.Enabled);
        (SecSlow.Figure, SecSlow.Hot) = slow > 0 ? ($"{slow} slow", true) : ("All switched off", false);
        SecOn.Figure = Words.Count(OnList.Items.SourceCollection.OfType<StartupVM>().Count(v => v.E.Enabled), "program");
        SecOff.Figure = Words.Count(OffList.Items.SourceCollection.OfType<StartupVM>().Count(v => !v.E.Enabled), "program");
        SecRemoved.Figure = Words.Count(_removed.Count, "entry", "entries");
    }

    /// <summary>Another try at reading the list.</summary>
    async void OnEmptyAct(object sender, RoutedEventArgs e)
    {
        Empty.Visibility = Visibility.Collapsed;
        await LoadAsync();
    }

    /// <summary>What a startup item does that people would miss, matched on its name, publisher and command.</summary>
    internal static string? StartupWarning(StartupVM vm) => Judge(vm).Why;

    internal const string Keep = "Keep this on", Safe = "Safe to switch off";

    /// <summary>Launchers, chat, music and browsers: programs that open just as well by themselves later. By their own program file.</summary>
    static readonly HashSet<string> SafeFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "steam.exe", "epicgameslauncher.exe", "battle.net.exe", "battle.net launcher.exe", "eadesktop.exe", "ealauncher.exe", "ubisoftconnect.exe", "upc.exe", "galaxyclient.exe",
        "riotclientservices.exe", "launcherpatcher.exe", "overwolflauncher.exe", "overwolf.exe", "curseforge.exe",
        "discord.exe", "slack.exe", "zoom.exe", "skype.exe", "telegram.exe", "signal.exe", "whatsapp.exe", "teams.exe", "ms-teams.exe",
        "spotify.exe", "ituneshelper.exe", "deezer.exe", "msedge.exe", "chrome.exe", "opera.exe", "brave.exe", "vivaldi.exe", "firefox.exe", "utorrent.exe", "qbittorrent.exe",
    };
    /// <summary>The same for Store apps, which say their name instead of a file.</summary>
    static readonly HashSet<string> SafeStoreApps = new(StringComparer.OrdinalIgnoreCase)
    {
        "Spotify", "Spotify Music", "Microsoft Teams", "Teams", "WhatsApp", "Discord", "Telegram Desktop", "Slack", "Skype", "Xbox", "Copilot", "Microsoft Copilot", "iTunes", "Apple Music",
    };

    /// <summary>What to say about a startup item, or "" when it isn't certain.</summary>
    internal static string AdviceFor(StartupVM vm)
    {
        var (why, keep) = Judge(vm);
        if (keep) return Keep;
        if (why != null) return "";   // switching it off costs something, so that is your choice
        if (vm.E.Kind == StartupKind.Store) return SafeStoreApps.Contains(vm.Name) ? Safe : "";
        // Discord starts through its updater and names itself as an option: "Update.exe" --processStart Discord.exe
        var named = Regex.Match(vm.E.Command, @"--processStart[ =]+""?([^\s""]+)", RegexOptions.IgnoreCase).Groups[1].Value;
        return SafeFiles.Contains(named) || Regex.Matches(vm.E.Command, @"[^\\/""]+\.exe\b", RegexOptions.IgnoreCase).Any(m => SafeFiles.Contains(m.Value.Trim())) ? Safe : "";
    }

    static (string? Why, bool Keep) Judge(StartupVM vm)
    {
        // the program and its maker only: a folder with somebody's name, or an option such as "--open-at-login", says nothing about it
        var files = Regex.Matches(vm.E.Command, @"[^\\/""]+\.(?:exe|dll)\b|(?<=\\Program Files(?: \(x86\))?\\|%ProgramFiles(?:\(x86\))?%\\)[^\\/""]+", RegexOptions.IgnoreCase).Select(m => m.Value);
        var t = (vm.Name + " | " + vm.E.Publisher + " | " + string.Join(" | ", files)).ToLowerInvariant();
        bool Has(string starts) => Regex.IsMatch(t, @"\b(?:" + starts + ")");
        if (Has("securityhealth|windows security|windows defender"))
            return ("This is Windows Security's tray icon and alerts. Protection keeps running, but you won't see warnings about threats or problems.", true);
        if (t.Contains("antivirus") || Has(@"malwarebytes|avast|norton|bitdefender|kaspersky|eset\b|mcafee"))
            return ("This looks like security software. Switching it off can leave the PC unprotected until you open it yourself.", true);
        if (t.Contains("audio") || Has("realtek|rtkaud|nahimic|waves|dolby"))
            return ("This is part of your sound driver. Audio effects, jack detection or the sound control app may stop working.", true);
        if (t.Contains("touchpad") || Has(@"synaptics|elan\b|elantech|precision"))
            return ("This is part of your touchpad driver. Gestures and touchpad settings may stop working.", true);
        if (t.Contains("onedrive") || t.Contains("dropbox") || t.Contains("google drive") || t.Contains("icloud"))
            return ("Your files stop syncing until you open the app yourself.", false);
        if (Has("nvidia|amd(?!64)|radeon|intel(?!li)|igfx"))
            return ("This belongs to your graphics or chipset driver. Its control panel, hotkeys or overlay may stop working until you open it.", false);
        if (Has("logi(?!n|c)|razer|corsair|steelseries|icue|armoury|openrgb|signalrgb"))
            return ("This runs your mouse, keyboard or lighting software. Custom buttons, DPI and RGB settings may not load until you open it.", false);
        if (t.Contains("process lasso"))
            return ("This keeps Process Lasso's rules for your programs working.", true);
        if (t.Contains("edgeupdate") || t.Contains("googleupdate") || t.Contains("google updater") || t.Contains("braveupdate") || t.Contains("mozilla maintenance"))
            return ("This keeps your browser up to date. Without it, security fixes can arrive later.", true);
        if (vm.E.Kind == StartupKind.Task && vm.E.Where.EndsWith("Windows starts"))
            return ("This starts together with Windows, often as part of a driver or a program's service. If something stops working, switch it back on.", false);
        return (null, false);
    }

    async void OnSwitch(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not StartupVM vm) return;
        var tb = (ToggleButton)sender;
        var want = tb.IsChecked == true;
        // some startup items do real work: say what stops before switching them off
        var why = want ? null : StartupWarning(vm);
        if (why != null && Window.GetWindow(this) is Window w &&
            !Dialogs.Confirm(w, $"Switch off {vm.Name}?", why + "\n\nYou can switch it back on here any time.", "Switch off", "Keep it on"))
        {
            tb.SetCurrentValue(ToggleButton.IsCheckedProperty, vm.Enabled);
            return;
        }
        vm.NotBusy = false;
        var err = await Task.Run(() => StartupApps.SetEnabled(vm.E, want));
        vm.NotBusy = true;
        if (err != null)
        {
            Log.Error($"Startup switch {vm.Name}: {err}");
            if (Window.GetWindow(this) is Window win) Dialogs.Info(win, vm.Name, $"Windows didn't let TrapShack turn {vm.Name} {(want ? "on" : "off")}. " + err);
        }
        vm.Refresh();
        tb.SetCurrentValue(ToggleButton.IsCheckedProperty, vm.Enabled);   // the switch shows the real state (keeps its binding)
        UpdateFigures();
    }

    /// <summary>Removes a leftover entry, or puts a removed one back.</summary>
    async void OnAction(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not StartupVM { NotBusy: true } vm) return;
        vm.NotBusy = false;
        var err = await Task.Run(() => vm.Removed is { } gone ? StartupRemoval.PutBack(gone) : StartupRemoval.Remove(vm.E));
        vm.NotBusy = true;
        if (err != null)
        {
            Log.Error($"Startup entry {vm.Name}: {err}");
            if (Window.GetWindow(this) is Window win) Dialogs.Info(win, vm.Name, (vm.Removed != null ? vm.Name + " couldn't be put back. " : vm.Name + " couldn't be removed. ") + err);
        }
        await LoadAsync();
    }

    /// <summary>For the pictures: one removed entry, made up.</summary>
    internal void ShowRemovedExample()
    {
        _removed = new() { new(new RemovedStartup { Name = "Old program", When = new DateTime(2026, 1, 3, 14, 5, 0) }) };
        Refresh(); Deck.GoTo(nameof(SecRemoved));
    }
}
