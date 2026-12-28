using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>One line of the drive view: a folder, a file, or what is too small to list.</summary>
public sealed class DriveRowVM
{
    public required string Name { get; init; }
    public required string Sub { get => field; init => field = value.Contains(":\\") ? value : Words.Line(value); }
    public required long Bytes { get; init; }
    /// <summary>Its part of what is shown, 0 to 1.</summary>
    public double Share { get; init; }
    public string Glyph { get; init; } = "\uE8B7";
    /// <summary>Set for a folder that can be opened here.</summary>
    public DriveUse.Node? Node { get; init; }
    /// <summary>What "Show" picks in File Explorer.</summary>
    public string? Path { get; init; }
    public string SizeText => CleanScan.Format(Bytes);
    public bool CanOpen => Node != null;
    public bool CanShow => Path != null;
    public Cursor Hand => CanOpen ? Cursors.Hand : Cursors.Arrow;
    public string? Tip => CanOpen ? "Look inside" : Path;
}

/// <summary>"Drive space" on the PC Cleaner page: which folders and files take up a drive. It only shows them; nothing is deleted here.</summary>
public partial class CleanerPage
{
    public const string DriveKey = "Drive space";
    readonly CleanCategoryVM _driveChip = new() { Name = DriveKey, Glyph = "\uEDA2", Figure = "" };
    readonly Dictionary<string, (DriveUse Use, DateTime At)> _looked = new(StringComparer.OrdinalIgnoreCase);
    bool _onDrive, _files, _drivesReady;
    string _drive = "";
    DriveUse.Node? _node;
    CancellationTokenSource? _driveCts;

    /// <summary>Opens the page on the drive view.</summary>
    public void ShowDrive()
    {
        if (Search.Text.Length > 0) Search.Text = "";
        PickDrive(true);
    }

    /// <summary>Opens the page on the cleaning rules.</summary>
    public void ShowRules() { if (_onDrive) PickDrive(false); }

    /// <summary>Changes between the cleaning rules and the drive view.</summary>
    void PickDrive(bool on)
    {
        _onDrive = on;
        CleanBar.Visibility = PaneScroll.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        DriveBar.Visibility = DriveScroll.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (on && !_drivesReady) ListDrives();
        Rebuild();
        if (on) ShowDrivePane();
    }

    void ListDrives()
    {
        _drivesReady = true;
        if (MainWindow.CheckMode) { ExampleDrive(); return; }
        try
        {
            var all = DriveUse.Drives();
            var windows = System.IO.Path.GetPathRoot(Environment.SystemDirectory) ?? "";
            _drive = (all.FirstOrDefault(d => d.Name.Equals(windows, StringComparison.OrdinalIgnoreCase)) ?? all.FirstOrDefault())?.Name ?? "";
            ShowDriveTabs(all.Select(d => d.Name).ToList());
        }
        catch (Exception ex) { Log.Error("Drives: " + ex.Message); }
    }

    void ShowDriveTabs(List<string> names)
    {
        DriveTabs.Children.Clear();
        if (names.Count < 2) return;
        foreach (var n in names)
        {
            var b = new RadioButton { Style = (Style)FindResource("FilterKey"), Content = n.TrimEnd('\\'), GroupName = "drives", IsChecked = n == _drive, Tag = n };
            b.Checked += (_, _) => { if (_driveCts != null) return; _drive = (string)b.Tag; _node = null; _files = false; ShowDrivePane(); };
            DriveTabs.Children.Add(b);
        }
    }

    async void OnDriveScan(object sender, RoutedEventArgs e)
    {
        if (MainWindow.CheckMode) return;
        if (_driveCts != null) { _driveCts.Cancel(); return; }
        if (_drive.Length == 0) return;
        using var cts = _driveCts = new CancellationTokenSource();
        var drive = _drive;
        var meter = new DriveUse.Meter();
        long used = 0;
        try { var d = new DriveInfo(drive); used = d.TotalSize - d.TotalFreeSpace; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) =>
        {
            DriveLine.Text = $"{CleanScan.Format(meter.Bytes)} in {meter.Files:N0} files so far";
            DriveWork.Value = used > 0 ? Math.Min(0.99, (double)meter.Bytes / used) : 0;
        };
        DriveTabs.IsEnabled = false;
        DriveWork.Value = 0; DriveWork.Visibility = Visibility.Visible;
        DriveScanText.Text = "Stop"; DriveScanIcon.Glyph = "\uE711";
        DriveTitle.Text = $"Looking through {drive.TrimEnd('\\')}";
        DriveLine.Text = "Reading folders";
        timer.Start();
        string? said = null;
        try
        {
            var use = await Task.Run(() => DriveUse.Look(drive, meter, cts.Token));
            _looked[drive] = (use, DateTime.Now);
            _node = use.Top; _files = false;
        }
        catch (OperationCanceledException) { said = "Stopped. Nothing was changed."; }
        catch (Exception ex) { Log.Error("Drive space: " + ex); said = "The drive couldn't be read. " + ex.Message; }
        finally { timer.Stop(); _driveCts = null; DriveTabs.IsEnabled = true; DriveWork.Visibility = Visibility.Collapsed; }
        ShowDrivePane();
        if (said != null) DriveLine.Text = said;
    }

    /// <summary>The bar with the drive's figures, and the list under it.</summary>
    void ShowDrivePane()
    {
        var has = _looked.TryGetValue(_drive, out var seen);
        if (_driveCts == null)
        {
            long size = seen.Use?.Size ?? 0, used = seen.Use?.Used ?? 0;
            if (!has) try { var d = new DriveInfo(_drive); size = d.TotalSize; used = size - d.TotalFreeSpace; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
            DriveMark.Level = size > 0 ? (double)used / size : -1;
            DriveTitle.Text = size > 0 ? $"{CleanScan.Format(used)} of {CleanScan.Format(size)} used" : "No drive to look at";
            DriveLine.Text = has ? $"{CleanScan.Format(size - used)} free. Looked at {Words.Day(seen.At)}" : $"{CleanScan.Format(size - used)} free. Press Scan to see what takes up the space";
            DriveScanText.Text = has ? "Scan again" : "Scan"; DriveScanIcon.Glyph = "\uE721";
            DriveScanBtn.IsEnabled = size > 0;
        }
        DriveCard.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
        DriveEmpty.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
        if (!has) { DriveRows.ItemsSource = null; return; }

        var use = seen.Use!;
        var node = _node ??= use.Top;
        DriveUp.Visibility = !_files && node.Parent != null ? Visibility.Visible : Visibility.Collapsed;
        DriveFilesBtn.Content = _files ? "Show folders" : "Show biggest files";
        if (_files)
        {
            DrivePaneGlyph.Glyph = "\uE8A5"; DrivePaneTitle.Text = "Biggest files";
            DrivePaneSub.Text = Words.Line($"The {use.Biggest.Count} biggest files on {use.Drive}. Only delete what you know");
            DriveRows.ItemsSource = use.Biggest.Select(f => FileRow(f, use.Biggest.Count > 0 ? use.Biggest[0].Bytes : 0, true)).ToList();
            Chapter.Total(DrivePill, use.Biggest.Count, "file", "files");
            return;
        }
        var path = node.Path;
        DrivePaneGlyph.Glyph = node.Parent == null ? "\uEDA2" : "\uE8B7";
        DrivePaneTitle.Text = path;
        var about = DriveUse.About(path);
        DrivePaneSub.Text = Words.Line((about.Length > 0 ? about + ". " : "") + $"{CleanScan.Format(node.Bytes)} in {Words.Count(node.Files, "file")}" + (node.Parent == null && use.Closed > 0 ? $". Windows kept {Words.Count(use.Closed, "folder")} closed" : ""));
        var most = Math.Max(1, node.Parent == null ? Math.Max(node.Bytes, use.Used) : node.Bytes);
        double Part(long b) => Math.Clamp((double)b / most, 0, 1);
        var rows = node.Kids.Select(k => { var p = k.Path; return new DriveRowVM { Name = k.Name, Sub = DriveUse.About(p) is { Length: > 0 } a ? a : Words.Count(k.Files, "file"), Bytes = k.Bytes, Share = Part(k.Bytes), Node = k, Path = p }; }).ToList();
        var big = use.Biggest.Where(f => string.Equals(System.IO.Path.GetDirectoryName(f.Path), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) || string.Equals(System.IO.Path.GetDirectoryName(f.Path), path, StringComparison.OrdinalIgnoreCase)).ToList();
        rows.AddRange(big.Select(f => FileRow(f, most, false)));
        rows = rows.OrderByDescending(r => r.Bytes).ToList();
        var others = node.OwnFiles - big.Count;
        var otherBytes = Math.Max(0, node.OwnBytes - big.Sum(f => f.Bytes));
        if (others > 0) rows.Add(new() { Name = big.Count > 0 ? "Other files right in this folder" : "Files right in this folder", Sub = Words.Count(others, "file"), Bytes = otherBytes, Share = Part(otherBytes), Glyph = "\uE8A5" });
        if (node.SmallCount > 0) rows.Add(new() { Name = Words.Count(node.SmallCount, "small folder"), Sub = "Each under 1 MB", Bytes = node.SmallBytes, Share = Part(node.SmallBytes) });
        if (node.Parent == null && use.Hidden > 0) rows.Add(new() { Name = "Not in any file you can see", Sub = "Restore points, and the lists Windows keeps about the drive", Bytes = use.Hidden, Share = Part(use.Hidden), Glyph = "info" });
        DriveRows.ItemsSource = rows;
        Chapter.Total(DrivePill, node.Kids.Count + node.SmallCount, "folder", "folders");
    }

    static DriveRowVM FileRow(DriveUse.BigFile f, long most, bool where)
    {
        var about = DriveUse.About(f.Path);
        var day = f.Changed.Year > 1980 ? $"last changed {f.Changed:d MMM yyyy}" : "";
        return new()
        {
            Name = System.IO.Path.GetFileName(f.Path), Bytes = f.Bytes, Share = most > 0 ? Math.Clamp((double)f.Bytes / most, 0, 1) : 0, Glyph = "\uE8A5", Path = f.Path,
            Sub = about.Length > 0 ? about : where ? (System.IO.Path.GetDirectoryName(f.Path) ?? "") + (day.Length > 0 ? ", " + day : "") : day.Length > 0 ? char.ToUpper(day[0]) + day[1..] : "A file",
        };
    }

    void OnDriveRow(object sender, MouseButtonEventArgs e) => OpenDriveRow(sender);

    void OnDriveOpen(object sender, RoutedEventArgs e) { OpenDriveRow(sender); KeepKeyboard(); }

    /// <summary>The rows are new after going in or back, so the keyboard gets a place among them again.</summary>
    void KeepKeyboard() => Dispatcher.BeginInvoke(() =>
    {
        if (DriveUp.IsVisible) DriveUp.Focus(); else DriveRows.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }, System.Windows.Threading.DispatcherPriority.Input);

    void OpenDriveRow(object sender)
    {
        if (((FrameworkElement)sender).DataContext is not DriveRowVM { Node: { } n }) return;
        _node = n;
        ShowDrivePane();
        DriveScroll.ScrollToTop();
        Fx.Appear(DriveRows);
    }

    void OnDriveUp(object sender, RoutedEventArgs e) { if (_node?.Parent is { } p) { _node = p; ShowDrivePane(); DriveScroll.ScrollToTop(); Fx.Appear(DriveRows); KeepKeyboard(); } }

    void OnDriveFiles(object sender, RoutedEventArgs e) { _files = !_files; ShowDrivePane(); DriveScroll.ScrollToTop(); Fx.Appear(DriveRows); }

    void OnDriveReveal(object sender, RoutedEventArgs e)
    {
        if (!MainWindow.CheckMode && ((FrameworkElement)sender).DataContext is DriveRowVM { Path: { } p }) DriveUse.Reveal(p);
    }

    /// <summary>A made-up drive for the pictures.</summary>
    void ExampleDrive()
    {
        const long Gb = 1L << 30;
        DriveUse.Node N(string name, double gb, int files, params DriveUse.Node[] kids)
        {
            var n = new DriveUse.Node { Name = name, Bytes = (long)(gb * Gb), Files = files, Kids = kids.ToList() };
            foreach (var k in kids) k.Parent = n;
            return n;
        }
        var top = N(@"C:\", 611, 812_440,
            N("Program Files (x86)", 318, 96_210, N("Steam", 301, 71_030)), N("Users", 141, 402_118), N("XboxGames", 62, 8_204), N("Windows", 34, 214_377), N("Program Files", 27, 61_402), N("Windows.old", 14.6, 28_011), N("ProgramData", 6.2, 1_940));
        top.OwnFiles = 4; top.OwnBytes = 8 * Gb + 21; top.SmallCount = 6; top.SmallBytes = 2 << 20;
        _drive = @"C:\";
        _looked[_drive] = (new DriveUse
        {
            Drive = "C:", Top = top, Size = 931L * Gb, Used = 619L * Gb, Closed = 2,
            Biggest = new() { new(@"C:\Users\You\Videos\Holiday 2025.mkv", 48 * Gb, new(2025, 9, 2)), new(@"C:\pagefile.sys", 8 * Gb, new(2026, 6, 1)), new(@"C:\Users\You\Downloads\big-setup.iso", 6 * Gb, new(2026, 2, 11)) },
        }, new DateTime(2026, 6, 1, 14, 5, 0));
        _node = top;
        ShowDriveTabs(new() { @"C:\", @"D:\" });
    }

    /// <summary>For the pictures: the folders, or the biggest files.</summary>
    internal void ShowDriveExample(bool files) { ShowDrive(); _node = null; _files = files; ShowDrivePane(); }
}
