namespace TrapShack.Ui;

/// <summary>
/// The icon and the one plain line of every section of settings, in one place. The other pages' sections have theirs where the
/// page makes them. A line says what is inside, in at most sixty characters.
/// </summary>
public static class SectionTexts
{
    public const string Missing = "Not on this PC", More = "More settings", All = "Settings", Tool = "Tool", Danger = "Danger zone";

    /// <summary>By tab ("gaming", "Safe") and heading.</summary>
    static readonly Dictionary<(string Tab, string Heading), (string Glyph, string About)> Known = new()
    {
        [("gaming", "Gaming")] = ("\uE7FC", "Game Mode, recording, mouse and controller"),
        [("gaming", "Graphics")] = ("gpu", "Scheduling, latency and overlay fixes for your graphics card"),
        [("gaming", "System & responsiveness")] = ("\uE945", "Background apps, search, menus and memory"),
        [("gaming", "Visual effects")] = ("\uE790", "Animations, shadows and how smooth text looks"),
        [("gaming", "System services")] = ("gear", "Windows services most gaming PCs never use"),

        [("privacy", "Tracking & feedback")] = ("\uE9D9", "Usage data, typing history and feedback questions"),
        [("privacy", "Ads & promotional content")] = ("\uE8EC", "Suggested apps, tips and offers"),
        [("privacy", "App permissions")] = ("\uE72E", "Camera, microphone and account details"),
        [("privacy", "Windows AI")] = ("\uE99A", "Recall, Copilot, and AI in Notepad and Paint"),
        [("privacy", "AI in Edge & Office")] = ("sparks", "Copilot and AI extras in Edge, Word, Excel and OneNote"),
        [("privacy", "Telemetry scheduled tasks")] = ("\uE81C", "Reports Windows sends in the background on a schedule"),
        [("privacy", "Security")] = ("shield", "Remote help, encryption and protection. Read before changing"),

        [("notifications", "Notifications")] = ("\uEA8F", "Pop-ups, sounds, the bell and the lock screen"),

        [("power", "Processor")] = ("chip", "Speed, boost, cores and fans"),
        [("power", "Graphics & devices")] = ("gpu", "Graphics card, USB ports and video playback"),
        [("power", "Sleep, screen & buttons")] = ("\uE7E8", "When the PC sleeps, and what the power buttons do"),

        [("sound", "Sound")] = ("\uE767", "Volume during calls, voice activation and warning sounds"),

        [("updates", "Update behaviour")] = ("update", "Restarts, drivers and which updates you get"),
        [("updates", "Danger zone")] = ("warn", "Stops all Windows updates, security fixes too"),

        [("customize", "Start menu")] = ("start", "Layout, pinned apps and what is recommended"),
        [("customize", "Taskbar & clock")] = ("\uE75B", "Position, size, buttons and the clock"),
        [("customize", "Desktop & lock screen")] = ("\uE7F4", "Colours, desktop icons, wallpaper and signing in"),
        [("customize", "File Explorer")] = ("\uE8B7", "What it opens to, what it lists and how files look"),
        [("customize", "Right-click menu")] = ("list", "The classic menu, and what is on it"),
        [("customize", "Navigation pane & This PC")] = ("pane", "Folders and drives at the side of File Explorer"),
        [("customize", "Windows & snapping")] = ("apps", "Snapping, Alt+Tab and scroll bars"),
        [("customize", "Mouse, keyboard & accessibility")] = ("\uE962", "Hover, Num Lock, clipboard and shortcut keys"),
        [("customize", "Starting up & devices")] = ("rocket", "Startup sound, sign-in, AutoPlay and lighting"),

        [("Safe", "Start here")] = ("\uE81C", "Make a way back before you change anything"),
        [("Safe", "Tracking, ads & suggestions")] = ("\uE8EC", "Data collection, tips and sponsored apps"),
        [("Safe", "Windows AI")] = ("\uE99A", "Copilot, Recall and Click to Do"),
        [("Safe", "Search, Start & taskbar")] = ("start", "Web results, widgets and taskbar buttons"),
        [("Safe", "File Explorer")] = ("\uE8B7", "File extensions and the side pane"),
        [("Safe", "Browsers")] = ("\uE774", "Extras in Edge, Chrome and Brave"),
        [("Safe", "Speed, network & updates")] = ("\uE945", "Background services, animations and update sharing"),
        [("Safe", "One-time clean-ups")] = ("\uE74D", "Run once to free up space"),

        [("Advanced", "How Windows works")] = ("\uE7F4", "Hibernation, BitLocker, search indexing and storage"),
        [("Advanced", "Gaming")] = ("\uE7FC", "Power plan and Game Bar pop-ups"),
        [("Advanced", "Removes apps")] = ("\uE74D", "OneDrive, Edge and Recall"),
        [("Advanced", "Turns features off")] = ("\uE7E8", "Location, notifications and Store results"),
        [("Advanced", "Other makers' software")] = ("wrench", "Razer, Logitech and Adobe extras"),
        [("Advanced", "Network")] = ("\uE701", "Teredo and IPv6"),
        [("Advanced", "For a few people")] = ("\uE716", "Remote Desktop files and dual boot"),
    };

    public static (string Glyph, string About) For(string tab, string heading) =>
        Known.TryGetValue((tab, heading), out var known) ? known : heading switch
        {
            Missing => ("info", "Needs hardware or a Windows version this PC doesn't have"),
            More => ("more", "A few more, each on its own"),
            Tool => ("\uE72E", "A free privacy tool by its own maker"),
            _ => ("gear", ""),
        };

    /// <summary>For the check that every section has its own icon and line.</summary>
    internal static IReadOnlyDictionary<(string Tab, string Heading), (string Glyph, string About)> Listed => Known;
}
