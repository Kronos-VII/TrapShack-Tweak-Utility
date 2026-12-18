using System.IO;
using System.Text.Json;

namespace TrapShack.Core;

/// <summary>Small user settings file, kept next to the undo data so it survives updates and restarts.</summary>
public sealed class Settings
{
    public string Accent { get; set; } = DefaultAccent;

    /// <summary>The app's red: a deep, true red (not orange, not pink).</summary>
    public const string DefaultAccent = "#E50920";

    /// <summary>True once the earlier default reds (#E5213B and Crimson #C8102E) have been moved to the new red, once.</summary>
    public bool AccentRedUpdated { get; set; }

    /// <summary>GitHub repository (owner/name) the Update button checks for new releases.</summary>
    public string UpdateRepo { get; set; } = "Kronos-VII/TrapShack-Tweak-Utility";

    /// <summary>True once the one-time "create a restore point first?" question has been answered.</summary>
    public bool RestorePointAsked { get; set; }

    /// <summary>Apps ticked on the Apps page, kept between runs. Installed apps are dropped from it.</summary>
    public List<string> AppPicks { get; set; } = new();

    /// <summary>The soft glow, rise-in and drifting haze. On by default.</summary>
    public bool LiveEffects { get; set; } = true;
    /// <summary>The PC powering up when the app opens. Its own switch: "Animated effects" is about the pages.</summary>
    public bool StartAnimation { get; set; } = true;
    /// <summary>Soft grey light theme instead of the dark one.</summary>
    public bool LightTheme { get; set; }
    /// <summary>Show the console under the progress panel (the commands TrapShack runs, live).</summary>
    public bool ShowConsole { get; set; }

    /// <summary>What the last cleaner scan found, so Home can show it the moment the app opens.</summary>
    public long LastCleanBytes { get; set; } = -1;
    public DateTime? LastCleanAt { get; set; }
    /// <summary>The same for Home's Drivers and Startup figures. -1 = never read yet.</summary>
    public int LastDriverCount { get; set; } = -1;
    public int LastBootMs { get; set; } = -1;
    public int LastBootSlow { get; set; }
    public int LastBootOn { get; set; }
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
                return JsonSerializer.Deserialize<Settings>(SafeFile.Read(FilePath)) ?? new Settings();
        }
        catch (Exception ex) { Log.Error("Could not read settings: " + ex.Message); }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Log.Dir);
            SafeFile.Write(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { Log.Error("Could not save settings: " + ex.Message); }
    }
}
