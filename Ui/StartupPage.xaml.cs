using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>One startup program on the page.</summary>
public sealed class StartupVM : Notify
{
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
    public void Refresh() { Raise(nameof(Advice)); Raise(nameof(HasAdvice)); Raise(nameof(Enabled)); Raise(nameof(Impact)); Raise(nameof(ImpactLevel)); Raise(nameof(ImpactShort)); Raise(nameof(ImpactFill)); }

    /// <summary>"Keep this on" or "Safe to switch off", only where that is certain and only while it is on.</summary>
    public string Advice => !E.Enabled || Removed != null || E.Leftover ? "" : StartupPage.AdviceFor(this);
    /// <summary>It stands under a heading that already says it, so the row doesn't repeat it.</summary>
    public bool Grouped { get => _grouped; set { if (Set(ref _grouped, value)) Raise(nameof(HasAdvice)); } }
    bool _grouped;
    public bool HasAdvice => Advice.Length > 0 && !_grouped;
    public string AdviceGlyph => Advice == StartupPage.Keep ? "shield" : "tick";
    public string? AdviceTip => Advice == StartupPage.Safe ? "Nothing in Windows needs it. It still works when you open it yourself, but it can't notify you until then." : StartupPage.StartupWarning(this);
    public string TagKind => "optional";

    public string Impact => E.DelayMs <= 0 ? (E.Enabled ? "No startup delay recorded" : "Off: doesn't start with Windows")
        : $"Slowed startup by {(E.DelayMs >= 1000 ? $"{E.DelayMs / 1000.0:0.#} s" : $"{E.DelayMs} ms")}";
    public string ImpactShort => E.DelayMs <= 0 ? "" : $"+{(E.DelayMs >= 1000 ? $"{E.DelayMs / 1000.0:0.#} s" : $"{E.DelayMs} ms")} at startup";
    /// <summary>The slim bar next to it: full at five seconds or more.</summary>
    public double ImpactFill => Math.Clamp(E.DelayMs / 5000.0, 0.04, 1);
    public string ImpactLevel => E.DelayMs >= 1500 ? "high" : E.DelayMs >= 400 ? "medium" : E.DelayMs > 0 ? "low" : "none";
}

/// <summary>The Startup apps page.</summary>
public partial class StartupPage : UserControl
{
    List<StartupVM> _all = new(), _removed = new();
    readonly Dictionary<string, ImageSource?> _icons = new(StringComparer.OrdinalIgnoreCase);
    bool _loading, _again;
    string _bootText = "";

    public StartupPage() { InitializeComponent(); }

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
            _bootText = boot is TimeSpan t ? $"{t.TotalSeconds:0.#} s" : "";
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
        catch (Exception ex) { Log.Error("Startup apps: " + ex.Message); Empty.Text = "Couldn't read the startup programs: " + ex.Message; Empty.Action = "Try again"; Empty.Visibility = Visibility.Visible; }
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

    // ------------------------------------------------------------------ what to show (the list on the left)
    static readonly (string Key, string Glyph, string Desc)[] Views =
    {
        ("All programs", "\uE7E8", "Everything that opens when Windows starts, slowest first"),
        ("Slow to start", "\uEC4A", "Programs Windows measured slowing your startup down"),
        ("Switched on", "\uE73E", "Programs that open with Windows right now"),
        ("Switched off", "\uE711", "Programs you've stopped from opening with Windows"),
        ("Removed", "\uE81C", "Leftover entries you removed. Put one back any time"),
    };
    string _view = "All programs";
    readonly List<RailVM> _rail = new();
    bool _building;

    static bool In(string view, StartupVM v) => v.Removed != null ? view == "Removed" : view switch
    {
        "Removed" => false,
        "Slow to start" => v.E.DelayMs >= 400,
        "Switched on" => v.E.Enabled,
        "Switched off" => !v.E.Enabled,
        _ => true,
    };

    void OnRailChecked(object sender, RoutedEventArgs e)
    {
        if (_building || ((FrameworkElement)sender).DataContext is not RailVM r) return;
        if (r.Key == _view && Search.Text.Length == 0) return;
        _view = r.Key;
        if (Search.Text.Length > 0) { Search.Text = ""; return; }
        Refresh();
        Scroller.ScrollToTop();
        Fx.Appear(Scroller);
    }

    void Refresh()
    {
        var q = Search.Text.Trim();
        if (_view == "Removed" && _removed.Count == 0) _view = "All programs";
        _rail.Clear();
        foreach (var v in Views.Where(v => v.Key == Views[0].Key || v.Key == _view || CountOf(v.Key) != "0"))   // only where there is something in it
            _rail.Add(new RailVM { Key = v.Key, Title = v.Key, Glyph = v.Glyph, Count = CountOf(v.Key), Selected = q.Length == 0 && v.Key == _view });
        _building = true; Rail.ItemsSource = null; Rail.ItemsSource = _rail; _building = false;
        RailRow.Visibility = _rail.Count > 1 ? Visibility.Visible : Visibility.Collapsed;   // one button alone is nothing to choose from

        var shown = _all.Concat(_removed).Where(v => q.Length > 0
                ? v.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || v.Sub.Contains(q, StringComparison.OrdinalIgnoreCase)
                : In(_view, v))
            .OrderByDescending(v => v.E.DelayMs).ThenByDescending(v => v.E.Enabled).ThenBy(v => v.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var grouped = q.Length == 0 && _view is "All programs" or "Switched on";
        foreach (var v in shown) v.Grouped = grouped;
        var want = grouped ? InGroups(shown) : shown.Cast<object>().ToList();
        if (Tiles.ItemsSource is not List<object> rows || !rows.SequenceEqual(want)) Tiles.ItemsSource = want;
        var view = Views.First(x => x.Key == _view);
        PaneGlyph.Glyph = q.Length > 0 ? "\uE721" : view.Glyph;
        PaneTitle.Text = q.Length > 0 ? $"Results for \u201c{q}\u201d" : view.Key;
        PaneDesc.Text = Words.Line(q.Length > 0 ? $"{shown.Count} program{(shown.Count == 1 ? "" : "s")} found" : view.Desc);
        Chapter.Total(ChapterBig, shown.Count, "program", "programs");
        Empty.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Empty.Text = q.Length > 0 ? "Nothing matches that." : _all.Count == 0 ? "Nothing starts with Windows on this PC." : "Nothing here.";
        Empty.Action = q.Length > 0 ? "Clear search" : "";
        UpdateChips();
    }

    /// <summary>What to do with each, as headings over the rows: the ones you can switch off without missing anything come first.</summary>
    internal static List<object> InGroups(List<StartupVM> shown)
    {
        var rows = new List<object>();
        void Part(string title, string about, Func<StartupVM, bool> which)
        {
            var part = shown.Where(which).ToList();
            if (part.Count == 0) return;
            rows.Add(new GroupHead(title, part.Count.ToString(), about));
            rows.AddRange(part);
        }
        bool Live(StartupVM v) => v.E.Enabled && !v.E.Leftover;
        Part(Safe, "Opens just as well when you start it yourself", v => Live(v) && AdviceFor(v) == Safe);
        Part("Your choice", "Switch off what you don't need right away", v => Live(v) && AdviceFor(v) == "");
        Part("Keep on", "Protection, sound, updates and the like", v => Live(v) && AdviceFor(v) == Keep);
        Part("Program is gone", "Only the entry was left behind", v => v.E.Leftover);
        Part("Switched off", "Doesn't open with Windows", v => !v.E.Enabled && !v.E.Leftover);
        return rows;
    }

    string CountOf(string view) => (view == "Removed" ? _removed.Count : _all.Count(x => In(view, x))).ToString();

    /// <summary>For Home: the delay the enabled programs added to the last start, how many of them are slow, and how many are on.</summary>
    public (int Ms, int Slow, int On)? Added { get; private set; }
    public event Action? Counted;

    void UpdateChips()
    {
        var on = _all.Count(v => v.E.Enabled);
        Added = ((int)_all.Where(v => v.E.Enabled).Sum(v => (long)Math.Max(0, v.E.DelayMs)), _all.Count(v => v.E.Enabled && v.E.DelayMs >= 400), on);
        Counted?.Invoke();
        StatBoot.Text = _bootText;
        StatBoot.Visibility = StatBootLabel.Visibility = _bootText.Length > 0 ? Visibility.Visible : Visibility.Collapsed;   // many PCs don't record it
        StatOn.Text = $"{on} of {_all.Count}";
        foreach (var r in _rail) r.Count = CountOf(r.Key);
    }

    /// <summary>The button of an empty list: an end to the search, or another try at reading it.</summary>
    async void OnEmptyAct(object sender, RoutedEventArgs e)
    {
        if (Search.Text.Length > 0) { Search.Text = ""; return; }
        Empty.Visibility = Visibility.Collapsed;
        await LoadAsync();
    }

    void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Refresh();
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
        UpdateChips();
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
        _view = "Removed"; Refresh();
    }
}
