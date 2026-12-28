namespace TrapShack.Ui;

/// <summary>
/// Picks an icon for a setting from what it is about (its title, id and group), so cards aren't all the same gear.
/// First match wins, so the more specific words come first.
/// </summary>
public static partial class TweakGlyph
{
    static readonly (string[] Words, string Glyph)[] Map =
    {
        // ---- things with a name of their own
        // the Notifications page: what each one is about, not the same bell twelve times
        (new[] { "notification sounds" }, "\uE767"),
        (new[] { "notifications on the lock screen" }, "\uE72E"),
        (new[] { "reminders and calls" }, "\uE787"),
        (new[] { "finish setting up" }, "\uE73E"),
        (new[] { "startup app notifications" }, "\uE7E8"),
        (new[] { "capability access" }, "\uE928"),
        (new[] { "ask for your location" }, "\uE81D"),
        (new[] { "clock change" }, "\uE823"),
        (new[] { "security and maintenance notifications" }, "wrench"),
        (new[] { "windows security notifications" }, "\uEA18"),
        (new[] { "notification bell" }, "\uE7ED"),
        (new[] { "mmcss", "multimedia class", "task scheduling" }, "\uE90F"),
        (new[] { "copilot", "recall", " ai ", " ai-", "ai.", "click to do", "generative", "cocreator", "image creator", "paint " }, "\uE99A"),
        (new[] { "onedrive" }, "\uE753"),
        (new[] { "recycle bin" }, "\uE74D"),
        // one Windows Update page of the same arrows would say nothing, so the kind of update decides
        (new[] { "store apps", "microsoft products" }, "\uE719"),
        (new[] { "drivers out" }, "chip"),
        (new[] { "extra software", "companion apps" }, "\uE88E"),
        (new[] { "data limit", "limited data" }, "\uE701"),
        (new[] { "security updates only" }, "\uEA18"),
        (new[] { "automatic restarts", "restart early", "restart is needed" }, "\uE7E8"),
        (new[] { "restore", "activity history", "recent files", "recently added", "last window" }, "\uE81C"),
        (new[] { " phone", "telephony" }, "\uE8EA"),
        (new[] { "outlook" }, "\uE715"),
        (new[] { "sms ", "chat", "feedback" }, "\uE8BD"),
        (new[] { "wallet", "payments" }, "\uE8C7"),
        (new[] { "biometric" }, "\uE928"),
        (new[] { "maps " }, "\uE81D"),
        (new[] { "parental", "family safety" }, "\uE716"),
        (new[] { "remote desktop", "remote assistance", "remote access" }, "\uE8AF"),
        (new[] { "powershell", "terminal" }, "\uE756"),
        (new[] { "high contrast" }, "\uE706"),
        (new[] { "usb" }, "\uE88E"),
        (new[] { " fans " }, "\uE9CA"),
        (new[] { "print screen" }, "\uE722"),
        (new[] { "printer", "print service" }, "\uE749"),
        (new[] { "power plan", "ultimate-power", "power throttling" }, "\uE945"),
        // ---- what it is about
        (new[] { "notification", "toast", "focus assist", "do not disturb", "badge", "flashing", "reminders", "don't notify" }, "\uEA8F"),
        (new[] { "sound", "audio", "volume", "spatial" }, "\uE767"),
        (new[] { "microphone", "speech", "voice", "narrator", "dictation" }, "\uE720"),
        (new[] { "camera" }, "\uE722"),
        (new[] { "location", "find my device" }, "\uE81D"),
        (new[] { "advert", " ads", "promotional", "suggest", " tips", "consumer feature", "content delivery", "spotlight", "recommendation", "get started", "nudges", "pre-installed", "installing themselves" }, "\uE8EC"),
        (new[] { "update" }, "\uE895"),
        (new[] { "telemetry", "diagnostic", "ceip", "error report", "quality metrics", "customer experience", "sensor" }, "\uE9D9"),
        (new[] { "firmware", "processor", "sysmain", "svchost", "prefetch" }, "chip"),
        (new[] { "hags", "gpu", "nvidia", "radeon", "graphics", "intel low latency", "overlay" }, "gpu"),
        (new[] { "xbox", "game", "gaming" }, "\uE7FC"),
        (new[] { "windowed", "fullscreen" }, "\uE7F4"),
        (new[] { "bitlocker", "lock screen", "being locked", "hide lock" }, "\uE72E"),
        (new[] { "vbs", "virtualization based", "memory integrity", "defender", "smart app control", "smartscreen", "uac", "security" }, "\uEA18"),
        (new[] { "wi-fi", "hotspot" }, "\uE701"),
        (new[] { "network", "dns", "ipv4", "ipv6", "teredo", "background connections" }, "\uE839"),
        (new[] { "edge ads", "microsoft edge", "edge running", "edge devtools", "edge sidebar", "browser", "brave", "chrome", "firefox", "websites" }, "\uE774"),
        (new[] { "mouse", "pointer", "cursor", "hover" }, "\uE962"),
        (new[] { "inking", "typing", "keyboard", "sticky keys", "filter keys", "toggle keys", "num lock", "shortcuts (" }, "\uE765"),
        (new[] { "clipboard" }, "\uE77F"),
        (new[] { "drivers", "device", "companion apps" }, "\uE895"),
        (new[] { " store ", "retail demo" }, "\uE719"),
        (new[] { "search", "bing", "cortana", "index" }, "\uE721"),
        (new[] { "sign-in", "sign in", "account", "your name" }, "\uE77B"),
        (new[] { "right-click", "always show menus", "all apps", "alt+f4" }, "\uE8FD"),
        (new[] { "clock", "delay", "waiting time", "utc" }, "\uE823"),
        (new[] { "battery" }, "\uE83F"),
        (new[] { "sleep", "hibernat", "stay awake" }, "\uE708"),
        (new[] { "power button", "fast startup", "wake the pc", "start power" }, "\uE7E8"),
        (new[] { "video" }, "\uE714"),
        (new[] { "music" }, "\uE8D6"),
        (new[] { "pictures", "wallpaper", "thumbnail", "gallery" }, "\uE8B9"),
        (new[] { "documents" }, "\uE8A5"),
        (new[] { "downloads" }, "\uE896"),
        (new[] { "hard drives", "empty drives", "drive letters", "storage", "spot verifier" }, "drive"),
        (new[] { "disk cleanup", "temporary" }, "\uE74D"),
        (new[] { "autoplay" }, "\uE768"),
        (new[] { "lighting" }, "\uE706"),
        (new[] { "shar" }, "\uE72D"),
        (new[] { "arrow on shortcuts", "aliases" }, "\uE71B"),
        (new[] { "maintenance", "compatibility" }, "wrench"),
        (new[] { "snap", "maximised", "shake a window", "alt+tab", "windows from every" }, "\uE78B"),
        (new[] { "pinned" }, "\uE718"),
        (new[] { "in start", "start menu", "start layout" }, "start"),
        (new[] { "taskbar", "system tray" }, "\uE75B"),
        (new[] { "widgets", "task view", "news and interests" }, "\uE7C4"),
        (new[] { "explorer", "file ext", "folder", "file paths", "hidden files", "this pc", "navigation pane", "home page", "status bar" }, "\uE8B7"),
        (new[] { "visual effects", "animation", "transparen", "dark theme", "theme", "colour", "smooth text", "shadow" }, "\uE790"),
        (new[] { "display", "screen", "refresh rate", "desktop", "scrollbars" }, "\uE7F4"),
        (new[] { "startup app", "startup delay" }, "\uE823"),
        (new[] { "performance", "boost", "priority", "prioritise", "foreground", "latency", "instantly", "responsive", "background", "speed" }, "\uE945"),
        (new[] { "power", "energy" }, "\uE7E8"),
        (new[] { "privacy", "permission", "access", "activity", "history", "tracking" }, "\uE72E"),
    };

    /// <summary>An icon for a whole group: from its name when that says what it is, else the icon most of its settings use.</summary>
    public static string ForGroup(string group, IReadOnlyCollection<TweakVM> items)
    {
        if (Match(group) is { } glyph) return glyph;
        return items.Count == 0 ? "\uE713" : items.GroupBy(v => v.RowGlyph).OrderByDescending(g => g.Count()).First().Key;
    }

    /// <summary>Its title says best what a setting is about; its group only counts when the title doesn't say.</summary>
    public static string For(TrapShack.Core.Tweak t)
    {
        if (Own.TryGetValue(t.ChoiceGroup ?? t.Title, out var own)) return own;
        foreach (var part in new[] { t.ChoiceGroup ?? t.Title, t.Title, t.Id[(t.Id.IndexOf('.') + 1)..].Replace('-', ' '), t.Group })
            if (Match(part) is { } glyph) return glyph;
        return t.OneShot ? "\uE768" : "\uE713";
    }

    static string? Match(string words)
    {
        var text = " " + words.ToLowerInvariant() + " ";
        foreach (var (about, glyph) in Map)
            if (about.Any(w => text.Contains(w))) return glyph;
        return null;
    }
}
