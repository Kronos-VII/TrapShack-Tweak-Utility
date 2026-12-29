using System.Windows;
using System.Windows.Controls;
using TrapShack.Core;
using TrapShack.Ui;

namespace TrapShack;

/// <summary>Settings: Appearance, Profiles, Safety and Updates on one page, each with what is chosen in its header.</summary>
public partial class MainWindow
{
    /// <summary>What a link calls each section: "settings:Safety".</summary>
    internal static readonly string[] SettingsSections = { "Appearance", "Profiles", "Safety", "Updates" };

    /// <summary>The page opened: the figures in the headers, and what the sections read off this PC.</summary>
    void ShowSettings()
    {
        ShowPanel(SettingsPanel);
        BuildSwatches();
        ShowRestorePointSetting();
        ShowUpdateSetting();
        ShowProfiles();
        _ = ShowSafetyAsync();
        RefreshShortcutStatus();
        _ = RefreshNeedsAsync();
        if (SetUpdates.Figure.Length == 0) SayUpdates(CheckMode ? "Up to date" : "Checks by itself");
    }

    /// <summary>Something else in the app leads here: opens the section, and points out the row the link was about.</summary>
    void ShowSettingsSection(string key, FrameworkElement? row = null)
    {
        _setDeck.GoTo("Set" + key);
        if (row == null) return;
        row.BringIntoView();
        SectionDeck.Mark(row);
    }

    void SayUpdates(string figure, bool isNew = false) { SetUpdates.Figure = figure; SetUpdates.Hot = isNew; }

    /// <summary>"Near black, Red": the look in use.</summary>
    static string LookFigure()
    {
        var code = AccentTheme.ToHex(AccentTheme.Current);
        var colour = AccentTheme.Swatches.FirstOrDefault(s => code.Equals(s.Hex, StringComparison.OrdinalIgnoreCase)).Name ?? code;
        return (TrapShack.Ui.ThemeMode.IsLight ? "Light" : Grounds.All.First(g => g.Key == TrapShack.Ui.ThemeMode.Ground).Name) + ", " + colour;
    }

    /// <summary>The way back that matters most, in two or three words.</summary>
    internal static string PointFigure(bool on, RestorePointInfo? newest)
    {
        if (!on) return "System Restore is off";
        if (newest == null || newest.Created == DateTime.MinValue) return newest == null ? "No restore point yet" : "Restore point ready";
        return "Restore point " + Words.Day(newest.Created.ToLocalTime()).Split(", ")[0];
    }
}
