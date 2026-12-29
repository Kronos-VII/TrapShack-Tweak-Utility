using System.Windows;
using TrapShack.Core;
using TrapShack.Ui;

namespace TrapShack;

/// <summary>Settings, Profiles: save which settings are on to a file, and look through a file before turning on what is in it.</summary>
public partial class MainWindow
{
    List<string> SettingsOn => _vms.Where(v => v.IsOn && !v.T.OneShot).Select(v => v.T.Id).ToList();

    /// <summary>One profile file you saved or loaded before.</summary>
    public sealed record RecentProfile(string Path, DateTime Saved, int Settings = 0)
    {
        public string Name => NameIn(Path);
        public string Holds => Settings > 0 ? Words.Count(Settings, "setting") : "";
        public string Where => $"Saved {Words.Day(Saved)}, in {System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(Path)) switch { null or "" => System.IO.Path.GetPathRoot(Path), var d => d }}";
    }

    /// <summary>A profile's name, out of the name of its file.</summary>
    static string NameIn(string path) => System.IO.Path.GetFileNameWithoutExtension(path) is var n && n.EndsWith(" - TrapShack profile", StringComparison.OrdinalIgnoreCase) ? n[..^" - TrapShack profile".Length] : n;

    const int MostProfiles = 5;

    void RememberProfile(string path)
    {
        _settings.RecentProfiles = WithNewest(_settings.RecentProfiles, path, MostProfiles);
        _settings.Save();
        _ = ShowRecentAsync();
    }

    /// <summary>Lists the files that are still there. One on a drive that isn't plugged in stays remembered, but isn't shown.</summary>
    async Task ShowRecentAsync()
    {
        var paths = _settings.RecentProfiles.ToList();
        var found = CheckMode
            ? new() { new(@"C:\Users\You\Documents\My gaming setup - TrapShack profile.tsprofile", DateTime.Today.AddDays(-2), 187), new(@"D:\Backups\Quiet and private.tsprofile", DateTime.Today.AddDays(-19), 64) }
            : await Task.Run(() =>
            {
                var list = new List<RecentProfile>();
                foreach (var p in paths)
                    try { if (System.IO.File.Exists(p)) list.Add(new(p, System.IO.File.GetLastWriteTime(p), Held(p))); }
                    catch (Exception ex) { Log.Error("Recent profile: " + ex.Message); }
                return list;
            });
        RecentList.ItemsSource = found;
        ShowRecentPart();
    }

    /// <summary>How many settings a profile file holds; 0 when it can't be read, which opening it explains.</summary>
    static int Held(string path) { try { return ProfileFile.Load(path).On.Count; } catch { return 0; } }

    /// <summary>An open profile has the page to itself.</summary>
    void ShowRecentPart() => RecentPart.Visibility = RecentList.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

    void OnRecentProfile(object sender, RoutedEventArgs e)
    {
        if (!_busy && !CheckMode && ((FrameworkElement)sender).DataContext is RecentProfile r) _ = LoadProfileAsync(r.Path);
    }

    void OnForgetProfile(object sender, RoutedEventArgs e)
    {
        if (CheckMode || ((FrameworkElement)sender).DataContext is not RecentProfile r) return;
        _settings.RecentProfiles.RemoveAll(p => p.Equals(r.Path, StringComparison.OrdinalIgnoreCase));
        _settings.Save();
        _ = ShowRecentAsync();
    }

    /// <summary>Lists what the file would turn on. Nothing changes until the button there is pressed.</summary>
    async Task LoadProfileAsync(string path)
    {
        if (DriversInstalling()) return;
        ProfileStatus.Text = ProfileHint;
        try
        {
            var p = ProfileFile.Load(path);
            RememberProfile(path);
            var name = p.Name.Length > 0 ? p.Name : ProfileFile.Clean(NameIn(path), ProfileFile.NameLength);
            var plan = ProfilePlan.For(p, _vms);
            if (plan.Ready.Count + plan.ReadFirst.Count == 0)
            {
                ProfileStatus.Text = $"\u201c{name}\u201d has nothing to turn on here{(plan.LeftOut.Length > 0 ? ": " + plan.LeftOut : "")}.";
                return;
            }
            if (Dialogs.Choose(this, ProfileQuestion(p, name, plan), plan.Ready, ProfileShelf(plan)) is not { Settings: { Count: > 0 } picked }) return;
            await ApplyRecommendedAsync(null, picked, profileName: name);
            var on = picked.Count(v => v.IsOn);
            ShowProfiles();
            if (on > 0) ProfileStatus.Text = $"\u201c{name}\u201d: {on} of {Words.Count(picked.Count, "setting")} turned on.";
        }
        catch (FormatException ex) { ProfileStatus.Text = ex.Message; }
        catch (Exception ex) { Log.Error("Load profile: " + ex); ProfileStatus.Text = "That file couldn't be opened. " + PlainError.Say(ex); }
    }

    internal PickText ProfileQuestion(ProfileFile p, string name, ProfilePlan plan)
    {
        var (one, first) = (plan.Ready.Count + plan.ReadFirst.Count == 1, plan.ReadFirst.Count);
        var intro = (p.About.Length > 0 ? p.About + "\n\n" : "") + (p.Day is { } d ? $"Saved {d:d MMM yyyy}. " : "") +
                    (plan.Ready.Count == 0 ? "What is in it is worth reading first, so nothing is ticked for you."
                     : (one ? "" : "Untick anything you don't want.") + (first > 0 ? $" {(first == 1 ? "One is" : $"{first} are")} under Read first, and not ticked for you." : ""));
        return new($"Load \u201c{name}\u201d?", intro.Trim(),
            (plan.LeftOut.Length > 0 ? $"Left out: {plan.LeftOut}. " : "") + "A profile only turns settings on, never off. A registry backup is made first.", "Turn on", Note: TakesPlace);
    }

    internal PickShelf ProfileShelf(ProfilePlan plan) => new(plan.ReadFirst, AskFirst, Shares, plan.On, plan.NotHere, FromFile: true);

    void ShowProfiles() { SayHolds(); _ = ShowRecentAsync(); }

    void SayHolds() => ProfileHolds.Text =
        $"{Words.Count(SettingsOn.Count, "setting")} {(SettingsOn.Count == 1 ? "is" : "are")} on now. The file holds those, the name and the description. Nothing about you or your PC.";

    void OnExportProfile(object sender, RoutedEventArgs e)
    {
        var p = ProfileFile.Create(ProfileNameBox.Text, ProfileAboutBox.Text, SettingsOn);
        if (p.On.Count == 0) { SaySaved("No settings are on yet, so there is nothing to save."); return; }
        if (SaveProfile(this, p) is { } says) SaySaved(says);
    }

    /// <summary>Asks where to, and says how it went. Null when you changed your mind.</summary>
    string? SaveProfile(Window owner, ProfileFile p)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save profile", Filter = "TrapShack profile (*.tsprofile)|*.tsprofile", FileName = ProfileFile.FileName(p.Name),
        };
        if (dlg.ShowDialog(owner) != true) return null;
        if (p.Name.Length == 0) p.Name = ProfileFile.Clean(NameIn(dlg.FileName), ProfileFile.NameLength);
        try
        {
            SafeFile.Write(dlg.FileName, p.ToJson());
            RememberProfile(dlg.FileName);
            return $"Saved {Words.Count(p.On.Count, "setting")} to {System.IO.Path.GetFileName(dlg.FileName)}.";
        }
        catch (Exception ex) { Log.Error("Save profile: " + ex); return "It couldn't be saved there. " + PlainError.Say(ex) + " Try another folder."; }
    }

    /// <summary>From the list before an apply: how this PC would be after it, without applying anything.</summary>
    string? SaveTicks(Window owner, IReadOnlyList<TweakVM> ticked) => SaveProfile(owner, ProfileFile.Create("", "", OnWith(ticked)));

    /// <summary>What is on now and what is ticked, without what a ticked one takes the place of. One-time jobs are never in a profile.</summary>
    internal List<string> OnWith(IReadOnlyList<TweakVM> ticked) =>
        _vms.Where(v => !v.T.OneShot && (ticked.Contains(v) || v.IsOn && !ticked.Any(t => Shares(t, v)))).Select(v => v.T.Id).ToList();

    void SaySaved(string text) { ProfileSaved.Text = text; ProfileSaved.Visibility = Visibility.Visible; }

    void OnImportProfile(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Load profile", Filter = "TrapShack profile (*.tsprofile)|*.tsprofile|All files|*.*" };
        if (dlg.ShowDialog(this) != true) return;
        _ = LoadProfileAsync(dlg.FileName);
    }

    const string ProfileHint = "You see everything in the file first, and choose what to turn on.";

    /// <summary>A made-up profile for the pictures.</summary>
    internal void ShowProfileExample()
    {
        var p = ExampleProfile(9);
        (ProfileNameBox.Text, ProfileAboutBox.Text) = (p.Name, p.About);
    }

    internal ProfileFile ExampleProfile(int each) => ProfileFile.Create("My gaming setup", "What I use on my own PC. Safe for any desktop.",
        _vms.Where(v => !v.T.OneShot).Where((_, i) => i % each == 0).Select(v => v.T.Id).Append("from.a-newer-version"));
}
