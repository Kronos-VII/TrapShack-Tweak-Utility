using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using TrapShack.Core;

namespace TrapShack.Ui;

public abstract class Notify : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Raise([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? n = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value; Raise(n); return true;
    }
}

/// <summary>Draws the logo tile for an app: the brand mark on the brand colour, or a clean monogram when there is no mark.</summary>
public sealed class TileArt : Notify
{
    public Geometry? Icon { get; }
    Brush _tile = Brushes.Transparent;
    public Brush Tile { get => _tile; private set => Set(ref _tile, value); }
    public Brush Glyph { get; }
    public string Mono { get; }
    public System.Windows.Media.ImageSource? Photo { get; }
    public bool HasIcon => Icon != null;

    System.Windows.Media.ImageSource? _real;
    /// <summary>The installed program's own icon, used when there is no logo file or brand mark (instead of a monogram).</summary>
    public System.Windows.Media.ImageSource? RealIcon => _real;
    public bool NeedsRealIcon => Photo == null && Icon == null;
    public void UseRealIcon(System.Windows.Media.ImageSource img)
    {
        if (!NeedsRealIcon) return;
        _real = img;
        Recolour();
        Raise(nameof(RealIcon)); Raise(nameof(RealVisible)); Raise(nameof(MonoVisible));
    }
    /// <summary>The tile behind a real icon follows the dark or light look.</summary>
    public void Recolour() { if (_real != null) Tile = Application.Current?.TryFindResource("CardHoverBrush") as Brush ?? Tile; }
    public Visibility RealVisible => _real != null ? Visibility.Visible : Visibility.Collapsed;
    public Visibility PhotoVisible => Photo != null ? Visibility.Visible : Visibility.Collapsed;
    public Visibility IconVisible => Photo == null && HasIcon ? Visibility.Visible : Visibility.Collapsed;
    public Visibility MonoVisible => Photo == null && !HasIcon && _real == null ? Visibility.Visible : Visibility.Collapsed;

    static double Lum(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;

    public TileArt(string id, string name, string? mono = null)
    {
        Mono = mono ?? MakeMono(name);
        // A logo file dropped into Assets/AppLogos (named after the app id, as a .png) wins over everything else.
        try
        {
            var uri = new Uri($"pack://application:,,,/Assets/AppLogos/{id}.png");
            if (Application.GetResourceStream(uri) != null)
            {
                var bi = new System.Windows.Media.Imaging.BitmapImage();
                bi.BeginInit(); bi.UriSource = uri; bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bi.EndInit(); bi.Freeze();
                Photo = bi;
                Tile = Brushes.Transparent;   // the logo file is already a rounded square and fills the whole tile
                Glyph = Brushes.White;
                return;
            }
        }
        catch { /* no logo file: fall through to the built-in mark or monogram */ }
        if (AppIcons.Map.TryGetValue(id, out var ic))
        {
            try
            {
                var g = Geometry.Parse(ic.Path); g.Freeze(); Icon = g;
                var c = (Color)ColorConverter.ConvertFromString("#" + ic.Hex.TrimStart('#'));
                var l = Lum(c);
                if (l < 0.1)
                    Tile = new LinearGradientBrush(Color.FromRgb(0x2A, 0x2A, 0x33), Color.FromRgb(0x1B, 0x1B, 0x21), 90);
                else Tile = new SolidColorBrush(c);
                Glyph = new SolidColorBrush(l > 0.72 ? Color.FromRgb(0x14, 0x14, 0x18) : Colors.White);
                Tile.Freeze(); Glyph.Freeze();
                return;
            }
            catch { Icon = null; }
        }
        // Monogram: a calm dark tile with a hue taken from the name, so every app keeps the same look each time.
        var h = 0; foreach (var ch in name) h = (h * 31 + ch) & 0xFFFFFF;
        var hue = h % 360;
        Tile = new SolidColorBrush(FromHsl(hue, 0.32, 0.26)); Tile.Freeze();
        Glyph = new SolidColorBrush(FromHsl(hue, 0.55, 0.80)); Glyph.Freeze();
    }

    static string MakeMono(string name)
    {
        var words = Regex.Matches(name, @"[A-Za-z0-9]+").Select(m => m.Value).Where(w => w.Length > 0).ToList();
        if (words.Count == 0) return "?";
        return words.Count == 1 ? words[0][..Math.Min(2, words[0].Length)] : (words[0][0].ToString() + words[1][0]);
    }

    static Color FromHsl(double h, double s, double l)
    {
        double c = (1 - Math.Abs(2 * l - 1)) * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = l - c / 2;
        double r, g, b;
        if (h < 60) (r, g, b) = (c, x, 0); else if (h < 120) (r, g, b) = (x, c, 0); else if (h < 180) (r, g, b) = (0, c, x);
        else if (h < 240) (r, g, b) = (0, x, c); else if (h < 300) (r, g, b) = (x, 0, c); else (r, g, b) = (c, 0, x);
        return Color.FromRgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
    }
}

/// <summary>One installable app (or one architecture of a runtime).</summary>
public sealed class AppCardVM : DetailRow
{
    public override Details Details => new(Name, Words.Line(Def.Desc),
        new("Not available right now", Unavailable ? "Windows' package list doesn't have it, so it can't be installed from here. " + (HasPage ? "Its own website still has it." : "Apps do come back, so look again another day.") : "", true),
        new("On this PC", _phase.Length > 0 ? _phase : _installed ? "Installed" : "Not installed"),
        new("Update", HasUpdate ? $"From {_update!.Installed.TrimStart('<', '>', ' ')} to {_update.Available}" : ""),
        new("Good to know", Def.Dep ? "Games and programs need this to start. It is kept off the uninstall tick, so nothing breaks by accident." : ""),
        new("Before you install", Def.Group == AppsPage.MoreKey && !_installed ? "TrapShack hasn't checked this app. Its package name starts with who makes it, so make sure that is who you expect." : ""),
        new("Where it comes from", "Downloaded from its maker through Windows' own package manager."), DetailPart.Technical("Package name", new[] { Package }));

    public AppDef Def { get; }
    public TileArt Art { get; }
    public Action<AppCardVM>? Changed;

    bool _installed, _selected, _busy, _failed;
    string _phase = "";
    double _cardW = 300;

    public AppCardVM(AppDef d) { Def = d; Art = new TileArt(d.Id, d.Name); }

    public string Id => Def.Id;
    public string Name => Def.Name;
    public string Desc => !Unavailable ? Words.Line(Def.Desc) : HasPage ? "Not in Windows' package list right now. Its own website has it" : "Not in Windows' package list right now. Look again another day";
    public string Package => Def.Winget;
    public string Group => Def.Group;
    public bool IsDep => Def.Dep;

    public double CardW { get => _cardW; set => Set(ref _cardW, value); }

    public bool Installed
    {
        get => _installed;
        set
        {
            if (!Set(ref _installed, value)) return;
            // ticked to install, or ticked to uninstall: either way it is done
            if (_selected) { _selected = false; Raise(nameof(Selected)); }
            Raise(nameof(CanSelect)); Raise(nameof(ShowInstalled)); Raise(nameof(CanUninstall)); Raise(nameof(NotInstalled)); Raise(nameof(ShowTick)); Raise(nameof(HasUpdate)); Raise(nameof(NoUpdate)); Raise(nameof(Details));
            if (_missing) { Raise(nameof(Unavailable)); Raise(nameof(HasPage)); Raise(nameof(Desc)); }
            Marks();
            Changed?.Invoke(this);
        }
    }

    /// <summary>Its mark: on this PC, or what its tick does. None while it has an Update button or is being worked on.</summary>
    public string MarkWord => _busy ? "" : _selected ? _installed ? "Will be removed" : "Will be installed" : _installed && !HasUpdate ? "Installed" : "";
    public string MarkKind => _selected && _installed ? "goes" : _installed ? "good" : "rec";
    public string MarkGlyph => _selected && !_installed ? "down" : "";
    public string MarkSays => _selected ? _installed ? "It goes when you press Uninstall at the top." : "It is added when you press Install at the top." : "It is on this PC.";
    void Marks() { foreach (var n in new[] { nameof(MarkKind), nameof(MarkGlyph), nameof(MarkSays), nameof(MarkWord) }) Raise(n); }

    /// <summary>Ticked: to install when it isn't here, to uninstall when it is. Runtimes are only uninstalled from the Uninstall list, which says what they are for.</summary>
    public bool Selected
    {
        get => _selected;
        set { if (value && (Unavailable || _installed && Def.Dep)) return; if (Set(ref _selected, value)) { Marks(); Changed?.Invoke(this); } }
    }

    bool _missing;
    /// <summary>Windows' package list doesn't have it, so a tick could only end in an error.</summary>
    public bool Missing
    {
        get => _missing;
        set
        {
            if (!Set(ref _missing, value)) return;
            if (Unavailable) Selected = false;
            foreach (var n in new[] { nameof(Unavailable), nameof(CanSelect), nameof(ShowTick), nameof(HasPage), nameof(Desc), nameof(Details) }) Raise(n);
        }
    }
    public bool Unavailable => _missing && !_installed;
    /// <summary>It can still be had from its maker, whose page is known.</summary>
    public bool HasPage => Unavailable && Page != null;
    public string? Page => WingetService.OwnPages.GetValueOrDefault(Def.Id);

    AppUpdate? _update;
    /// <summary>The newer version that is out for it, when there is one you didn't skip.</summary>
    public AppUpdate? Update { get => _update; set { if (Set(ref _update, value)) { Raise(nameof(HasUpdate)); Raise(nameof(NoUpdate)); Raise(nameof(UpdateTip)); Marks(); } } }
    public bool HasUpdate => _update != null && _installed;
    public bool NoUpdate => !HasUpdate;
    public string? UpdateTip => _update is { } u ? $"{u.Installed} to {u.Available}" : null;
    public bool NotBusy => !_busy;

    public bool Busy { get => _busy; set { if (Set(ref _busy, value)) { Raise(nameof(CanSelect)); Raise(nameof(CanUninstall)); Raise(nameof(NotBusy)); Marks(); } } }
    public bool Failed { get => _failed; set { if (Set(ref _failed, value)) Raise(nameof(FailedVisible)); } }
    public string Phase { get => _phase; set { if (Set(ref _phase, value)) { Raise(nameof(HasPhase)); Raise(nameof(Subline)); Raise(nameof(Details)); } } }

    /// <summary>The small line at the bottom of a card: what it is doing right now, or else its package id.</summary>
    public string Subline => _phase.Length > 0 ? _phase : Def.Winget;

    public bool NotInstalled => !_installed;
    public bool CanSelect => !_busy && !Unavailable && !(_installed && Def.Dep);
    public bool ShowTick => !Unavailable && !(_installed && Def.Dep);
    public bool HasPhase => _phase.Length > 0;
    public Visibility ShowInstalled => _installed ? Visibility.Visible : Visibility.Collapsed;
    public Visibility FailedVisible => _failed ? Visibility.Visible : Visibility.Collapsed;
    public bool CanUninstall => _installed && !Def.Dep && !_busy;

    public bool Matches(string q) =>
        q.Length == 0 || Def.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
        Def.Desc.Contains(q, StringComparison.OrdinalIgnoreCase) || Def.Winget.Contains(q, StringComparison.OrdinalIgnoreCase);
}

/// <summary>A runtime that comes in 64-bit and 32-bit builds, shown as one card with two check boxes.</summary>
public sealed class PairCardVM : DetailRow
{
    public override Details Details => new(Title, Desc, new("On this PC", $"64-bit: {(X64.Installed ? "installed" : "not installed")}. 32-bit: {(X86.Installed ? "installed" : "not installed")}."),
        new("Where it comes from", "Downloaded from Microsoft through Windows' own package manager."), DetailPart.Technical("Package names", new[] { X64.Package, X86.Package }));

    public AppCardVM X64 { get; }
    public AppCardVM X86 { get; }
    public TileArt Art { get; }
    double _cardW = 300;

    public PairCardVM(AppCardVM x64, AppCardVM x86)
    {
        X64 = x64; X86 = x86;
        Title = Regex.Replace(x64.Name, @"\s*\((x64|x86)\)\s*$", "");
        Art = new TileArt(x64.Id, Title, "C++");
        x64.PropertyChanged += (_, _) => { Raise(nameof(Details)); Raise(nameof(AllInstalled)); Raise(nameof(MarkWord)); Raise(nameof(NoneYet)); };
        x86.PropertyChanged += (_, _) => { Raise(nameof(Details)); Raise(nameof(AllInstalled)); Raise(nameof(MarkWord)); Raise(nameof(NoneYet)); };
    }

    public string Title { get; }
    public string Desc => "Needed by many games and programs. Most want both the 64-bit and the 32-bit build.";
    public double CardW { get => _cardW; set => Set(ref _cardW, value); }
    public string MarkWord => AllInstalled ? "Installed" : "";
    public bool AllInstalled => X64.Installed && X86.Installed;
    /// <summary>Not on this PC and not ticked either: its logo steps back.</summary>
    public bool NoneYet => !X64.Installed && !X86.Installed && !X64.Selected && !X86.Selected;
    public bool Matches(string q) => q.Length == 0 || Title.Contains(q, StringComparison.OrdinalIgnoreCase) || X64.Matches(q);
}

/// <summary>One removable Windows app on the Debloat apps page.</summary>
public sealed class WinAppVM : DetailRow
{
    public override Details Details => new(Name, Desc,
        new("If you remove it", _removed ? "" : Warning ?? "", true),
        new(_removed ? "Getting it back" : Def.Tier switch { RemoveTier.Protected => "Required by Windows", RemoveTier.Core => "Best kept", RemoveTier.Perm => "Can't be reinstalled", RemoveTier.Optional => "Optional", _ => "Safe to remove" },
            _removed ? CanGetBack ? BackTip + "." : "The Microsoft Store no longer offers this app." : Hint, !_removed && Def.Tier == RemoveTier.Perm),
        DetailPart.Technical("Package name", new[] { Def.Appx }));

    public WinAppDef Def { get; }
    bool _selected, _busy, _removed;
    string _phase = "";

    public WinAppVM(WinAppDef d)
    {
        Def = d;
        Warning = d.Tier == RemoveTier.Protected ? null : WinAppCatalog.WarningFor(d);
        var (glyph, hex) = WinAppArt.For(d);
        Glyph = glyph;
        var c = (Color)ColorConverter.ConvertFromString(hex);
        Tile = new LinearGradientBrush(Mix(c, Colors.White, 0.10), Mix(c, Colors.Black, 0.30), 90); Tile.Freeze();
        GlyphFg = Brushes.White;
    }

    static Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    /// <summary>Icon character (Segoe Fluent Icons) and the tile colour behind it.</summary>
    public string Glyph { get; }

    static readonly Brush PhotoTile = Frozen(Color.FromRgb(0x1D, 0x1D, 0x24));
    static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    ImageSource? _photo;
    /// <summary>The app's own icon, read from its package folder on this PC. Null until found (the tile shows the icon character meanwhile).</summary>
    public ImageSource? Photo
    {
        get => _photo;
        set { if (Set(ref _photo, value)) { Raise(nameof(HasPhoto)); Raise(nameof(NoPhoto)); Raise(nameof(TileBg)); } }
    }
    /// <summary>The tile behind the app's icon follows the dark or light look.</summary>
    public void Recolour() => Raise(nameof(TileBg));
    TileArt? _art;
    /// <summary>The same brand logo the Apps page uses, for apps that are on both pages (Spotify, Teams ...). Wins over the package icon.</summary>
    public TileArt? Art
    {
        get => _art;
        set { if (Set(ref _art, value)) { Raise(nameof(HasPhoto)); Raise(nameof(NoPhoto)); Raise(nameof(TileBg)); Raise(nameof(HasArt)); } }
    }
    public Visibility HasArt => _art != null ? Visibility.Visible : Visibility.Collapsed;
    public Visibility HasPhoto => _photo != null && _art == null ? Visibility.Visible : Visibility.Collapsed;
    public Visibility NoPhoto => _photo == null && _art == null ? Visibility.Visible : Visibility.Collapsed;
    public Brush TileBg => _art != null ? Brushes.Transparent : _photo != null ? (Application.Current?.TryFindResource("CardHoverBrush") as Brush ?? PhotoTile) : Tile;
    public Brush Tile { get; }
    public Brush GlyphFg { get; }
    /// <summary>The word before the tick box is only shown when it matters: core apps, apps that can't come back, locked apps.</summary>
    public bool ShowTag => _removed ? !CanGetBack : (Goes || Def.Tier != RemoveTier.Ok || HasWarning);

    /// <summary>Ticked, and there is no warning that matters more: the word before the tick box says what the tick does.</summary>
    bool Goes => _selected && !_removed && (Def.Tier == RemoveTier.Core || Def.Tier is RemoveTier.Ok or RemoveTier.Optional && !HasWarning);

    /// <summary>What stops working if this app is removed (null when nothing noticeable does).</summary>
    public string? Warning { get; }
    public bool HasWarning => !_removed && !string.IsNullOrEmpty(Warning);
    public string Tip => _removed ? Desc : HasWarning ? Hint + "\n\nIf you remove it: " + Warning : Hint;

    public string Name => Def.Name;
    public string Desc => Words.Line(Def.Desc);
    public string Group => Def.Group;
    public bool Locked => Def.Tier == RemoveTier.Protected;
    public bool CanSelect => !Locked && !_busy && !_removed;
    public Action<WinAppVM>? Changed;

    public bool Selected
    {
        get => _selected;
        set { if (Locked && value) return; if (Set(ref _selected, value)) { Raise(nameof(Quiet)); Raise(nameof(TagKind)); Raise(nameof(ShortTag)); Raise(nameof(ShowTag)); Raise(nameof(MarkWord)); Raise(nameof(MarkKind)); Raise(nameof(MarkSays)); Changed?.Invoke(this); } }
    }
    /// <summary>In the list of removed apps: the button that opens the Store. "" when the Store stopped offering the app.</summary>
    public string BackText => !_removed || Def.Tier == RemoveTier.Perm ? "" : Def.Store is { Length: > 0 } ? "Get it back" : "Search the Store";
    public bool CanGetBack => BackText.Length > 0;
    public string BackTip => Def.Store is { Length: > 0 } ? "Opens this app in the Microsoft Store, where you press Install" : "Its page isn't known, so this looks for its name in the Microsoft Store";
    public bool ShowLock => Locked && !_removed;
    public bool ShowTick => !Locked && !_removed;
    /// <summary>It can go, and it isn't ticked: its logo steps back.</summary>
    public bool Quiet => ShowTick && !_selected && Def.Tier != RemoveTier.Core;
    public bool Busy { get => _busy; set { if (Set(ref _busy, value)) Raise(nameof(CanSelect)); } }
    public bool Removed
    {
        get => _removed;
        set { if (Set(ref _removed, value)) { Raise(nameof(Details)); if (value) { _selected = false; Raise(nameof(Selected)); } Raise(nameof(Quiet)); Raise(nameof(CanSelect)); Raise(nameof(TagKind)); Raise(nameof(ShortTag)); Raise(nameof(ShowTag)); Raise(nameof(MarkWord)); Raise(nameof(MarkKind)); Raise(nameof(MarkSays)); } }
    }
    public string Phase { get => _phase; set { if (Set(ref _phase, value)) Raise(nameof(HasPhase)); } }
    public bool HasPhase => _phase.Length > 0;

    /// <summary>"goes", "reinstall", "core", "perm" or "keep": decides the colour of the tag.</summary>
    public string TagKind => _removed ? "done" : Goes ? "goes" : Def.Tier switch
    {
        RemoveTier.Ok => HasWarning ? "warn" : "reinstall", RemoveTier.Core => "core", RemoveTier.Perm => "perm",
        RemoveTier.Optional => HasWarning ? "warn" : "optional", _ => "keep",
    };

    /// <summary>Short label for the tile; the full wording is in the tooltip.</summary>
    public string ShortTag => _removed ? "Not in the Store" : Goes ? "Will be removed" : Def.Tier switch
    {
        RemoveTier.Ok => HasWarning ? WinAppCatalog.ReasonFor(Def) : "",
        RemoveTier.Core => "Best kept",
        RemoveTier.Perm => "No reinstall",
        RemoveTier.Optional => HasWarning ? WinAppCatalog.ReasonFor(Def) : "Optional",
        _ => "Required",
    };

    /// <summary>Its mark. None for the best kept and required ones: the heading over them says it already.</summary>
    public string MarkWord => ShowTag && TagKind is not ("core" or "keep") ? ShortTag : "";
    public string MarkKind => TagKind switch { "goes" => "goes", "warn" or "perm" => "warn", _ => "info" };
    public string MarkSays => _removed ? "The Microsoft Store stopped offering this app, so there is no page to get it back from."
        : Goes ? "It goes when you press Remove apps." : TagKind == "perm" && HasWarning && Warning != Hint ? Hint + " " + Warning : HasWarning ? "If you remove it: " + Warning : Hint;

    public string Hint => Def.Tier switch
    {
        RemoveTier.Perm => "The Microsoft Store no longer offers this app, so once it is removed it can't be reinstalled from there.",
        RemoveTier.Core => "Part of everyday Windows. You can reinstall it from the Store, but most people want it.",
        RemoveTier.Protected => "Windows and other apps depend on this. TrapShack never removes it.",
        RemoveTier.Optional => "Only remove it if you don't use it. \u201cTick the safe ones\u201d leaves it out.",
        _ => "You can get this back from the Microsoft Store whenever you want.",
    };

    public bool Matches(string q) =>
        q.Length == 0 || Def.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || Def.Desc.Contains(q, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Picks an icon and a colour for each Windows app. The icons are plain Windows icon characters, not logos.</summary>
public static class WinAppArt
{
    static readonly Dictionary<string, (string Glyph, string Hex)> ById = new()
    {
        ["app-microsoft-windowscalculator"] = ("\uE8EF", "#3A4A5C"),
        ["app-microsoft-windowsalarms"] = ("\uE916", "#2F6D8A"),
        ["app-microsoft-windowscamera"] = ("\uE722", "#3B5B8C"),
        ["app-clipchamp-clipchamp"] = ("\uE714", "#6E3EC1"),
        ["app-microsoft-windowsmaps"] = ("\uE707", "#1F8A70"),
        ["app-microsoft-windowsterminal"] = ("\uE756", "#2B2B33"),
        ["app-microsoft-windowsfeedbackhub"] = ("\uE946", "#8A4B2F"),
        ["app-microsoft-windows-photos"] = ("\uE8B9", "#0F6CBD"),
        ["app-microsoft-paint"] = ("\uE70F", "#3B7DD8"),
        ["app-microsoft-mspaint"] = ("\uE70F", "#7A3BD8"),
        ["app-microsoft-screensketch"] = ("\uE70F", "#0F6CBD"),
        ["app-microsoft-windowsnotepad"] = ("\uE70F", "#2F8AB5"),
        ["app-microsoft-microsoftstickynotes"] = ("\uE70B", "#B8941F"),
        ["app-microsoft-todos"] = ("\uE73E", "#2564CF"),
        ["app-microsoft-getstarted"] = ("\uE946", "#B87A1F"),
        ["app-microsoft-gethelp"] = ("\uE946", "#2F6D8A"),
        ["app-microsoft-yourphone"] = ("\uE717", "#0F6CBD"),
        ["app-microsoftcorporationii-quickassist"] = ("\uE77B", "#0F6CBD"),
        ["app-microsoft-windowscommunicationsapps"] = ("\uE715", "#0F6CBD"),
        ["app-microsoft-outlookforwindows"] = ("\uE715", "#0A64AD"),
        ["app-microsoft-skypeapp"] = ("\uE717", "#00A0D8"),
        ["app-msteams"] = ("\uE716", "#5059C9"),
        ["app-microsoftcorporationii-microsoftfamily"] = ("\uE77B", "#2F8A5B"),
        ["app-microsoft-people"] = ("\uE716", "#2F6D8A"),
        ["app-microsoft-microsoftofficehub"] = ("\uE71D", "#C4401F"),
        ["app-microsoft-office-onenote"] = ("\uE70F", "#7719AA"),
        ["app-microsoft-powerautomatedesktop"] = ("\uE768", "#2564CF"),
        ["app-microsoft-microsoftsolitairecollection"] = ("\uE7FC", "#2F7A4B"),
        ["app-microsoft-gamingapp"] = ("\uE7FC", "#107C10"),
        ["app-microsoft-xboxgamingoverlay"] = ("\uE7FC", "#107C10"),
        ["app-microsoft-xboxgameoverlay"] = ("\uE7FC", "#107C10"),
        ["app-microsoft-xboxidentityprovider"] = ("\uE77B", "#107C10"),
        ["app-microsoft-xbox-tcui"] = ("\uE7FC", "#107C10"),
        ["app-microsoft-windowsstore"] = ("\uE719", "#0F6CBD"),
        ["app-microsoft-desktopappinstaller"] = ("\uE719", "#0F6CBD"),
        ["app-microsoft-zunemusic"] = ("\uE768", "#C4401F"),
        ["app-microsoft-zunevideo"] = ("\uE714", "#7A2FB5"),
        ["app-microsoft-windowssoundrecorder"] = ("\uE720", "#8A2F3B"),
        ["app-microsoft-bingsearch"] = ("\uE721", "#0F6CBD"),
        ["app-microsoft-bingnews"] = ("\uE8A5", "#8A2F3B"),
        ["app-microsoft-bingweather"] = ("\uE706", "#2F6DB5"),
        ["app-microsoft-549981c3f5f10"] = ("\uE720", "#2F6DB5"),
        ["app-microsoft-microsoft3dviewer"] = ("\uE71D", "#6B3FA0"),
        ["app-microsoft-mixedreality-portal"] = ("\uE71D", "#6B3FA0"),
        ["app-microsoft-windows-devhome"] = ("\uE713", "#3A4A5C"),
    };

    static readonly Dictionary<string, string> GroupHex = new(StringComparer.OrdinalIgnoreCase)
    {
        ["AI"] = "#5B4BB5", ["Windows"] = "#3A4A5C",
        ["Games"] = "#107C10", ["Media"] = "#7A2FB5", ["Office"] = "#C4401F", ["Communication"] = "#2564CF",
        ["PC maker apps"] = "#3A4A5C", ["Microsoft apps"] = "#0F6CBD", ["Third-party apps"] = "#5B4BB5",
    };

    // Third-party apps: a fitting icon from the kind of app (these are Windows icon characters, not brand logos)
    static readonly (string[] Words, string Glyph, string Hex)[] Kinds =
    {
        (new[] { "netflix", "hulu", "primevideo", "disney.", "slingtv", "spotify", "pandora", "iheart", "tunein", "acgmediaplayer", "cyberlink" }, "\uE768", "#8A2F3B"),
        (new[] { "candycrush", "bubblewitch", "asphalt", "farmville", "hiddencity", "marchofempires", "royalrevolt", "cookingfever", "caesars", "disneymagic", "nytcrossword" }, "\uE7FC", "#2F7A4B"),
        (new[] { "facebook", "instagram", "tiktok", "linkedin", "flipboard" }, "\uE716", "#2564CF"),
        (new[] { "photoshop", "picsart", "polarr", "phototastic", "sketchbook", "drawboard" }, "\uE8B9", "#6E3EC1"),
        (new[] { "copilot", "aihub" }, "\uE945", "#5B4BB5"),
        (new[] { "teams", "messaging", "oneconnect" }, "\uE8BD", "#5059C9"),
        (new[] { "whiteboard", "journal", "sway", "onecalendar" }, "\uE70F", "#2F6D8A"),
        (new[] { "widgets", "webexperience", "startexperiences" }, "\uE71D", "#2F6DB5"),
        (new[] { "remotedesktop", "windows365", "crossdevice", "glidex", "quickshare", "multicontrol", "secondscreen", "flux" }, "\uE772", "#2F6D8A"),
        (new[] { "amazon.com", "winzip", "duolingo", "actipro" }, "\uE719", "#B87A1F"),
    };

    public static (string Glyph, string Hex) For(WinAppDef d)
    {
        if (ById.TryGetValue(d.Id, out var v)) return v;
        var key = d.Appx.ToLowerInvariant();
        foreach (var k in Kinds)
            if (k.Words.Any(w => key.Contains(w))) return (k.Glyph, k.Hex);
        if (d.Group == "PC maker apps") return ("\uE772", "#3A4A5C");
        var hex = GroupHex.TryGetValue(d.Group, out var g) ? g : "#3A4A5C";
        var glyph = d.Group.Equals("AI", StringComparison.OrdinalIgnoreCase) ? "\uE945" : "\uE71D";
        return (glyph, hex);
    }
}
