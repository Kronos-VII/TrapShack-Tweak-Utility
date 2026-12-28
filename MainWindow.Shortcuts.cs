using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using TrapShack.Core;
using TrapShack.Ui;

namespace TrapShack;

/// <summary>Settings → Updates: the shortcut card and the "what TrapShack needs" card.</summary>
public partial class MainWindow
{
    const string ShortcutName = "TrapShack Tweak Utility.lnk";

    static string DesktopShortcut => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ShortcutName);
    static string StartShortcut => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), ShortcutName);

    void RefreshShortcutStatus()
    {
        var exe = Environment.ProcessPath ?? "";
        bool Points(string lnk) => File.Exists(lnk) && string.Equals(ShortcutTarget(lnk), exe, StringComparison.OrdinalIgnoreCase);
        var d = Points(DesktopShortcut);
        var s = Points(StartShortcut);
        ShortcutStatus.Text = d && s
            ? "Shortcuts are on the desktop and in the Start menu, pointing at this copy of the app."
            : (d || s)
                ? $"There's a shortcut {(d ? "on the desktop" : "in the Start menu")} only. Create shortcuts adds the other one."
                : "Adds TrapShack to the desktop and the Start menu, pointing at this copy of the app.";
        ShortcutBtn.Content = d && s ? "Create again" : "Create shortcuts";
    }

    void OnCreateShortcuts(object sender, RoutedEventArgs e)
    {
        var exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
        {
            Dialogs.Info(this, "Couldn't make shortcuts", "TrapShack couldn't find its own file.");
            return;
        }
        var made = new List<string>();
        var failed = new List<string>();
        var why = "";
        foreach (var (lnk, where) in new[] { (DesktopShortcut, "desktop"), (StartShortcut, "Start menu") })
        {
            try { MakeShortcut(lnk, exe); made.Add(where); }
            catch (Exception ex) { failed.Add(where); why = ex.Message; Log.Error($"Shortcut ({where}): {ex.Message}"); }
        }
        Log.Info($"Shortcuts created: {string.Join(", ", made)}");
        RefreshShortcutStatus();
        if (failed.Count > 0)
            Dialogs.Info(this, "Shortcuts", made.Count > 0
                ? $"Added to the {made[0]}, but Windows refused the {failed[0]} one: {why}"
                : "Windows refused to create the shortcuts: " + why);
        else if (IsTemporaryPlace(exe))
            Dialogs.Info(this, "Shortcuts added",
                "Done. The app is running from your Downloads or a temporary folder, so the shortcuts stop working if that file is moved or deleted. " +
                "Moving the app somewhere permanent first (for example a TrapShack folder in Documents) and then making the shortcuts again avoids that.");
    }

    static bool IsTemporaryPlace(string path)
    {
        var temp = Path.GetTempPath();
        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        return path.StartsWith(temp, StringComparison.OrdinalIgnoreCase) || path.StartsWith(downloads, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Makes a normal Windows shortcut with the same COM object Windows' own scripts use.</summary>
    static void MakeShortcut(string lnk, string exe)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("Windows Script Host isn't available.");
        dynamic shell = Activator.CreateInstance(type)!;
        try
        {
            dynamic sc = shell.CreateShortcut(lnk);
            sc.TargetPath = exe;
            sc.WorkingDirectory = Path.GetDirectoryName(exe);
            sc.IconLocation = exe + ",0";
            sc.Description = "TrapShack Tweak Utility";
            sc.Save();
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(sc);
        }
        finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
    }

    static string? ShortcutTarget(string lnk)
    {
        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type == null) return null;
            dynamic shell = Activator.CreateInstance(type)!;
            try { return (string)shell.CreateShortcut(lnk).TargetPath; }
            finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
        }
        catch { return null; }
    }

    // ---------------------------------------------------------------- what TrapShack needs

    void OnCheckNeeds(object sender, RoutedEventArgs e) => _ = RefreshNeedsAsync();

    async Task RefreshNeedsAsync()
    {
        NeedsList.Children.Clear();
        NeedsList.Children.Add(NeedRow(null, "Checking…", ""));
        var rows = await Task.Run(() => new (bool? Ok, string Title, string Note)[]
        {
            (true, "The app itself", "Built in. Nothing else to install."),
            (WingetService.Available, "Windows Package Manager",
                WingetService.Available
                    ? "Found. Installs and updates your apps."
                    : "Not found. Only Install apps needs it: get \"App Installer\" from the Microsoft Store."),
            (Sensors.HasDriver ? true : (bool?)null,
                "PawnIO driver",
                Sensors.HasDriver
                    ? "Found. Reads your processor's temperature."
                    : "Optional, not installed. Only the processor's temperature needs it: the Temperatures page has a button for it."),
            (true, "Game runtimes", "Only games need these. Find them in Install apps."),
        });
        NeedsList.Children.Clear();
        foreach (var r in rows) NeedsList.Children.Add(NeedRow(r.Ok, r.Title, r.Note));
    }

    FrameworkElement NeedRow(bool? ok, string title, string note)
    {
        var icon = new SectionIcon { Glyph = ok == true ? "tick" : ok == false ? "warn" : "info", Style = (Style)FindResource("PanelIcon") };
        icon.SetResourceReference(SectionIcon.ForegroundProperty, ok == null ? "MutedBrush" : ok == true ? "AccentBrush" : "AmberBrush");
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 8, 0, 9) };
        text.Children.Add(new TextBlock { Text = title, Style = (Style)FindResource("PanelRowTitle") });
        if (note.Length > 0) text.Children.Add(new TextBlock { Text = note, Style = (Style)FindResource("PanelRowSub") });
        var row = new DockPanel();
        row.Children.Add(new Border { Style = (Style)FindResource("RowIcon"), Child = icon });
        row.Children.Add(text);
        return new Border { Style = (Style)FindResource("PanelRow"), Child = row };
    }
}
