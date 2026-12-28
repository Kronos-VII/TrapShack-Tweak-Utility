using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using TrapShack.Core;
using TrapShack.Ui;

namespace TrapShack;

/// <summary>Settings, Profiles: save which settings are on to a file, and look through a file before turning its settings on.</summary>
public partial class MainWindow
{
    List<ProfileRow> _profileRows = new();
    string _profileName = "";

    List<string> SettingsOn => _vms.Where(v => v.IsOn && !v.T.OneShot).Select(v => v.T.Id).ToList();

    /// <summary>One profile file you saved or loaded before.</summary>
    public sealed record RecentProfile(string Path, DateTime Saved, int Settings = 0)
    {
        public string Name => System.IO.Path.GetFileNameWithoutExtension(Path) is var n && n.EndsWith(" - TrapShack profile", StringComparison.OrdinalIgnoreCase) ? n[..^" - TrapShack profile".Length] : n;
        public string Holds => Settings > 0 ? Words.Count(Settings, "setting") : "";
        public string Where => $"Saved {Words.Day(Saved)}, in {System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(Path)) switch { null or "" => System.IO.Path.GetPathRoot(Path), var d => d }}";
    }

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
    void ShowRecentPart() => RecentPart.Visibility = RecentList.Items.Count > 0 && ProfileReview.Visibility != Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;

    void OnRecentProfile(object sender, RoutedEventArgs e)
    {
        if (!_busy && !CheckMode && ((FrameworkElement)sender).DataContext is RecentProfile r) LoadProfile(r.Path);
    }

    void OnForgetProfile(object sender, RoutedEventArgs e)
    {
        if (CheckMode || ((FrameworkElement)sender).DataContext is not RecentProfile r) return;
        _settings.RecentProfiles.RemoveAll(p => p.Equals(r.Path, StringComparison.OrdinalIgnoreCase));
        _settings.Save();
        _ = ShowRecentAsync();
    }

    void LoadProfile(string path)
    {
        CloseProfile();
        try { ShowProfile(ProfileFile.Load(path), System.IO.Path.GetFileNameWithoutExtension(path)); RememberProfile(path); }
        catch (FormatException ex) { ProfileStatus.Text = ex.Message; }
        catch (Exception ex) { Log.Error("Load profile: " + ex); ProfileStatus.Text = "That file couldn't be read. " + ex.Message; }
    }

    void ShowProfiles() { SayHolds(); _ = ShowRecentAsync(); }

    void SayHolds() => ProfileHolds.Text =
        $"{Words.Count(SettingsOn.Count, "setting")} {(SettingsOn.Count == 1 ? "is" : "are")} on now. The file holds those, the name and the description. Nothing about you or your PC.";

    void OnExportProfile(object sender, RoutedEventArgs e)
    {
        var p = ProfileFile.Create(ProfileNameBox.Text, ProfileAboutBox.Text, SettingsOn);
        if (p.On.Count == 0) { SaySaved("No settings are on yet, so there is nothing to save."); return; }
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save profile", Filter = "TrapShack profile (*.tsprofile)|*.tsprofile", FileName = ProfileFile.FileName(p.Name),
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            SafeFile.Write(dlg.FileName, p.ToJson());
            SaySaved($"Saved {Words.Count(p.On.Count, "setting")} to {System.IO.Path.GetFileName(dlg.FileName)}.");
            RememberProfile(dlg.FileName);
        }
        catch (Exception ex) { Log.Error("Save profile: " + ex); SaySaved("It couldn't be saved there. " + ex.Message); }
    }

    void SaySaved(string text) { ProfileSaved.Text = text; ProfileSaved.Visibility = Visibility.Visible; }

    void OnImportProfile(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Load profile", Filter = "TrapShack profile (*.tsprofile)|*.tsprofile|All files|*.*" };
        if (dlg.ShowDialog(this) != true) return;
        LoadProfile(dlg.FileName);
    }

    /// <summary>Lists what the profile would turn on. Nothing changes until the button is pressed.</summary>
    internal void ShowProfile(ProfileFile p, string fileName)
    {
        var plan = ProfilePlan.For(p, _vms);
        _profileName = p.Name.Length > 0 ? p.Name : ProfileFile.Clean(fileName, ProfileFile.NameLength);
        var left = plan.LeftOut;
        if (plan.Rows.Count == 0)
        {
            ProfileStatus.Text = $"\u201c{_profileName}\u201d has nothing to turn on here{(left.Length > 0 ? ": " + left : "")}.";
            return;
        }
        ProfileStatus.Text = ProfileHint;
        _profileRows = plan.Rows;
        foreach (var r in _profileRows) r.Changed = CountPicked;
        LoadedTitle.Text = _profileName;
        LoadedAbout.Text = p.About; LoadedAbout.Visibility = p.About.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        LoadedNote.Text = (p.Day is { } d ? $"Saved {d:d MMM yyyy}. " : "") + (left.Length > 0 ? $"Left out: {left}. " : "") + "It only turns settings on, never off.";
        LoadedNote.ToolTip = plan.NotHere.Count > 0 ? "Not for this PC:\n" + string.Join("\n", plan.NotHere.Select(v => v.Title)) : null;
        var view = new ListCollectionView(_profileRows);
        view.GroupDescriptions.Add(new ResultGroups());
        ProfileList.ItemsSource = view;
        ProfileReview.Visibility = Visibility.Visible;
        ShowRecentPart();
        CountPicked();
        // its heading and button at the top of the page, whatever the size of the window
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (!CheckMode && ProfileReview.IsVisible) SettingsScroll.ScrollToVerticalOffset(SettingsScroll.VerticalOffset + ProfileReview.TranslatePoint(new Point(), SettingsScroll).Y - 8);
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    const string ProfileHint = "You see everything in the file first, and choose what to turn on.";

    void CountPicked()
    {
        var n = _profileRows.Count(r => r.Picked);
        ProfileApplyBtn.Content = $"Turn on {Words.Count(n, "setting")}";
        ProfileApplyBtn.IsEnabled = n > 0;
        ProfileAllBtn.Content = n == _profileRows.Count ? "Untick all" : "Tick all";
    }

    void OnProfileAll(object sender, RoutedEventArgs e)
    {
        var on = _profileRows.Any(r => !r.Picked);
        foreach (var r in _profileRows) r.Picked = on;
    }

    void OnProfileRow(object sender, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is ProfileRow r) { r.Picked = !r.Picked; e.Handled = true; }
    }

    void OnProfileClose(object sender, RoutedEventArgs e) => CloseProfile();

    void CloseProfile()
    {
        _profileRows = new();
        ProfileList.ItemsSource = null;
        ProfileReview.Visibility = Visibility.Collapsed;
        ShowRecentPart();
        ProfileStatus.Text = ProfileHint;
    }

    async void OnProfileApply(object sender, RoutedEventArgs e)
    {
        var picked = _profileRows.Where(r => r.Picked).Select(r => r.Vm).ToList();
        if (_busy || picked.Count == 0) return;
        await ApplyRecommendedAsync(null, picked, profileName: _profileName);
        var on = picked.Count(v => v.IsOn);
        if (on == 0) return;   // stopped before anything changed: the list stays
        var name = _profileName;
        CloseProfile();
        ShowProfiles();
        ProfileStatus.Text = $"\u201c{name}\u201d: {on} of {Words.Count(picked.Count, "setting")} turned on.";
    }

    /// <summary>A made-up profile for the pictures.</summary>
    internal void ShowProfileExample()
    {
        ProfileNameBox.Text = "My gaming setup";
        ProfileAboutBox.Text = "What I use on my own PC. Safe for any desktop.";
        ShowProfile(ProfileFile.Create("My gaming setup", "What I use on my own PC. Safe for any desktop.",
            _vms.Where(v => !v.T.OneShot).Where((_, i) => i % 9 == 0).Select(v => v.T.Id).Append("from.a-newer-version")), "example");
    }
}
