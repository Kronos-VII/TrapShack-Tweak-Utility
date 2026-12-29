using System.IO;
using System.Text.Json;

namespace TrapShack.Core;

/// <summary>One finished run of a repair tool: when, and how it went in a word or two ("Worked", "2 problems").</summary>
public sealed record ToolRun(DateTime At, string How);

/// <summary>Where the window was when the app closed, in the screen's own pixels (Ui/WindowPlace.cs).</summary>
public sealed record SavedWindow(int Left, int Top, int Width, int Height, bool Maximised);

/// <summary>Small user settings file, kept next to the undo data so it survives updates and restarts.</summary>
public sealed class Settings
{
    public string Accent { get; set; } = DefaultAccent;

    /// <summary>The app's red: a deep, true red (not orange, not pink).</summary>
    public const string DefaultAccent = "#E50920";

    /// <summary>True once the earlier default reds (#E5213B and Crimson #C8102E) have been moved to the new red, once.</summary>
    public bool AccentRedUpdated { get; set; }

    /// <summary>True once the default red before this one (#D3121F) has been moved to the new red, once.</summary>
    public bool AccentRedUpdated2 { get; set; }

    /// <summary>GitHub repository (owner/name) the Update button checks for new releases.</summary>
    public string UpdateRepo { get; set; } = "Kronos-VII/TrapShack-Tweak-Utility";

    /// <summary>True once the one-time "create a restore point first?" question has been answered.</summary>
    public bool RestorePointAsked { get; set; }

    /// <summary>Apps ticked on the Apps page, kept between runs. Installed apps are dropped from it.</summary>
    public List<string> AppPicks { get; set; } = new();

    /// <summary>The short opening animation with the T.T.U logo.</summary>
    public bool StartAnimation { get; set; } = true;
    /// <summary>The mouse wheel glides instead of jumping.</summary>
    public bool SmoothScrolling { get; set; } = true;
    public SavedWindow? Window { get; set; }
    /// <summary>Soft grey light theme instead of the dark one.</summary>
    public bool LightTheme { get; set; }
    /// <summary>The background of the dark look (Ui/Grounds.cs). Empty = near black, as the app was drawn.</summary>
    public string Background { get; set; } = "";
    /// <summary>One Windows notification when the processor or graphics card stays too hot, while TrapShack is open.</summary>
    public bool HeatWarning { get; set; } = true;
    /// <summary>Show the console under the progress panel (the commands TrapShack runs, live).</summary>
    public bool ShowConsole { get; set; }

    /// <summary>What the last cleaner scan found, so Home can show it the moment the app opens.</summary>
    public long LastCleanBytes { get; set; } = -1;
    /// <summary>What you left unticked in your last clean, by name: it stays unticked, and nothing counts it as left to clean.</summary>
    public List<string> CleanerLeftOut { get; set; } = new();
    public DateTime? LastCleanAt { get; set; }
    /// <summary>The same for Home's Drivers and Startup figures. -1 = never read yet.</summary>
    public int LastDriverCount { get; set; } = -1;
    public int LastBootMs { get; set; } = -1;
    public int LastBootSlow { get; set; }
    public int LastBootOn { get; set; }
    /// <summary>PC Health: the last score (-1 = never checked) and when.</summary>
    public int HealthScore { get; set; } = -1;
    public DateTime? HealthAt { get; set; }
    /// <summary>Problems from Windows' log you marked as solved, or that a repair took care of: only what happened later counts.</summary>
    public Dictionary<string, DateTime> HealthSolved { get; set; } = new();
    /// <summary>When each repair tool last ran and how it went, by its id.</summary>
    public Dictionary<string, ToolRun> ToolRuns { get; set; } = new();
    /// <summary>What Test my gear found last for the mouse, keyboard and so on. Only the outcome, never keys or sound.</summary>
    public Dictionary<string, ToolRun> GearRuns { get; set; } = new();
    /// <summary>The size of keyboard Test my gear draws.</summary>
    public string KeyboardSize { get; set; } = "";
    /// <summary>Notes you don't want to see again.</summary>
    public List<string> HealthIgnored { get; set; } = new();
    /// <summary>The problems the last check found, by key and title, so the history can say when one appeared and when it was gone.</summary>
    public Dictionary<string, string> HealthOpen { get; set; } = new();
    /// <summary>The FPS check: how many things it found (0 = all good, -1 = nothing could be judged, null = never checked) and when.</summary>
    public int? FpsCount { get; set; }
    public DateTime? FpsAt { get; set; }
    /// <summary>What the FPS check found, by name.</summary>
    public List<string> FpsNames { get; set; } = new();
    /// <summary>Settings undone under "Something stopped working?" and when, so they can be put back there after a restart too.</summary>
    public Dictionary<string, DateTime> TroubleUndone { get; set; } = new();
    /// <summary>The search for the setting behind a problem, while it runs and until its result is put away. It carries on after a restart.</summary>
    public CauseHunt? Hunt { get; set; }
    /// <summary>Apps whose updates you skip, by winget id, with their name.</summary>
    public Dictionary<string, string> SkippedUpdates { get; set; } = new();

    /// <summary>What you last searched for, newest first, and the profile files you last saved or loaded. Only kept here, on this PC.</summary>
    public List<string> RecentSearches { get; set; } = new();
    public List<string> RecentProfiles { get; set; } = new();

    /// <summary>When PC Cleaner last deleted something, and how much it freed.</summary>
    public DateTime? CleanedAt { get; set; }
    public long CleanedBytes { get; set; }

    /// <summary>
    /// The slow hardware checks (drive type, Recall, graphics names) from the last run, and the Windows build they were read on.
    /// On the same build the app starts with these at once and re-reads them quietly in the background.
    /// </summary>
    public string? ProbeKey { get; set; }
    public bool? ProbeSsd { get; set; }
    public string? ProbeRecall { get; set; }
    public List<string> ProbeGpus { get; set; } = new();

    static string FilePath => Path.Combine(Log.Dir, "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<Settings>(SafeFile.Read(FilePath)) ?? new Settings();
                foreach (var id in s.TroubleUndone.Keys.Where(k => SettingNames.Now(k) != k).ToList())   // saved under an earlier name
                {
                    s.TroubleUndone.TryAdd(SettingNames.Now(id), s.TroubleUndone[id]);
                    s.TroubleUndone.Remove(id);
                }
                if (s.Hunt is { } hunt)
                {
                    hunt.Groups = (hunt.Groups ?? new()).Select(g => g.Select(SettingNames.Now).ToList()).ToList();
                    hunt.Untested = (hunt.Untested ?? new()).Select(SettingNames.Now).ToList();
                    hunt.Answers ??= new();
                }
                return s;
            }
        }
        catch (Exception ex) { Log.Error("Could not read settings: " + ex.Message); }
        return new Settings();
    }

    /// <summary>False when it couldn't be written. Only what must not be lost asks for that.</summary>
    public bool Save()
    {
        try
        {
            Directory.CreateDirectory(Log.Dir);
            SafeFile.Write(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            return true;
        }
        catch (Exception ex) { Log.Error("Could not save settings: " + ex.Message); return false; }
    }
}
