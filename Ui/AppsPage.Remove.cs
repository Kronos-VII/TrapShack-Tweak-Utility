using System.Windows;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>Removing installed apps from the lists of Install apps: one with its button, or several ticked ones in one go.</summary>
public partial class AppsPage
{
    /// <summary>Installed apps that are ticked, to be uninstalled together.</summary>
    List<AppCardVM> Leaving => _apps.Concat(_extra).Where(a => a.Selected && a.Installed).ToList();

    async void OnUninstallClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is AppCardVM a) await UninstallAppsAsync(new() { a });
    }

    /// <summary>The bar's Uninstall button: the ticked programs on the Uninstall list, the ticked apps everywhere else.</summary>
    async void OnRemovePicks(object sender, RoutedEventArgs e)
    {
        if (_group == UninstallKey) await UninstallAsync(Ticked); else await UninstallAppsAsync(Leaving);
    }

    /// <summary>The one question before anything is removed.</summary>
    internal static string RemoveQuestion(IReadOnlyList<string> names) =>
        names.Count == 1
            ? $"{names[0]} will be uninstalled from this PC. If it is open it may be closed, so save your work first.\n\nYou can install it again from this page."
            : string.Join("\n", names.Take(12).Select(n => "•  " + n)) + (names.Count > 12 ? $"\n…and {names.Count - 12} more" : "") +
              "\n\nThey go one after another. An app that is open may be closed, so save your work first. You can install them again from this page.";

    /// <summary>What the window says when it is over.</summary>
    internal static (string Title, string Note) RemoveOutcome(IReadOnlyList<WingetService.Removal> all)
    {
        int gone = all.Count(r => r.Gone), failed = all.Count(r => r.Result is { Ok: false }), rest = all.Count(r => r.Result == null);
        if (all.Count == 1) return gone == 1 ? ("Uninstalled", $"{all[0].App.Name} is uninstalled.") : failed == 1 ? ("Couldn't uninstall it", $"{all[0].App.Name} is still installed. {all[0].Result!.Message}") : ("Stopped", $"{all[0].App.Name} is still installed.");
        string Names(Func<WingetService.Removal, bool> which) { var l = all.Where(which).Select(r => r.App.Name).ToList(); return string.Join(", ", l.Take(5)) + (l.Count > 5 ? $" and {l.Count - 5} more" : ""); }
        var note = $"{gone} of {all.Count} apps uninstalled." + (failed > 0 ? $" Still installed: {Names(r => r.Result is { Ok: false })}." : "") + (rest > 0 ? $" Not started, and still ticked: {Names(r => r.Result == null)}." : "");
        return (gone == all.Count ? "Uninstalled" : rest > 0 ? "Stopped" : gone > 0 ? $"{gone} of {all.Count} apps uninstalled" : "None of the apps could be uninstalled", note);
    }

    /// <summary>Made-up picks for the pictures: installed apps ticked, with or without one to install.</summary>
    internal void ExampleTicks(bool both)
    {
        _building = true;
        foreach (var a in _apps) { a.Selected = false; a.Installed = a.Name is "Steam" or "Epic Games Launcher" or "EA app" or "GOG Galaxy" or "Discord"; }
        Scanned = true; _group = "Game launchers"; Search.Text = "";
        foreach (var a in _apps.Where(a => a.Group == _group && a.Installed).Take(2)) a.Selected = true;
        if (both && _apps.FirstOrDefault(a => a.Group == _group && !a.Installed) is { } add) add.Selected = true;
        _building = false;   // until here, so nothing of theirs is saved
        Rebuild();
    }

    async Task UninstallAppsAsync(List<AppCardVM> queue)
    {
        if (_host == null || _working || _host.Busy || MainWindow.CheckMode) return;
        queue = queue.Where(a => a.CanUninstall).ToList();
        if (queue.Count == 0) return;
        if (!WingetService.Available) { Dialogs.Info(_host.Win, "Uninstalling isn't available here", "Windows' package manager (winget) wasn't found on this PC. The Uninstall list on this page works without it."); return; }
        if (!Dialogs.Confirm(_host.Win, queue.Count == 1 ? $"Uninstall {queue[0].Name}?" : $"Uninstall {queue.Count} apps?", RemoveQuestion(queue.Select(a => a.Name).ToList()),
                queue.Count == 1 ? "Uninstall" : $"Uninstall {queue.Count}", "Cancel") || _working || _host.Busy) return;

        _working = _removing = true; _host.Busy = true;
        foreach (var a in queue) { a.Failed = false; a.Phase = "Waiting"; a.Busy = true; }
        UpdateStats();
        var dock = _host.Dock;
        dock.Begin(queue.Count == 1 ? $"Uninstalling {queue[0].Name}" : $"Uninstalling {queue.Count} apps", queue.Select(a => (a.Name, a.Package)).ToList(), queue.Count > 1);
        using var cts = new CancellationTokenSource();
        var watch = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        watch.Tick += (_, _) => { if (dock.CancelRequested) cts.Cancel(); };
        watch.Start();
        var results = new List<WingetService.Removal>();
        var broke = "";
        var plain = queue.Count > 1 ? "Stop starts no more of them" : "Uninstalling";
        var heard = new Progress<DlProgress>(p =>
        {
            if (_removing && p.Phase is (WingetService.OwnWindowOpen or "Uninstalling")) dock.SetStepProgress(0.4, p.Phase == WingetService.OwnWindowOpen ? "Its own window is open. Follow the steps there" : plain);
        });
        try
        {
            results = await WingetService.UninstallAllAsync(queue.Select(a => a.Def).ToList(), cts.Token,
                i => { dock.StartStep(i, queue[i].Name); dock.SetStepProgress(0.4, plain); queue[i].Phase = "Uninstalling…"; },
                (i, r) =>
                {
                    var a = queue[i];
                    a.Busy = false; a.Selected = false;   // what was tried isn't ticked any more; what never started still is
                    a.Failed = !r.Ok; a.Phase = r.Ok ? "" : "Couldn't uninstall it";
                    if (r.Ok) a.Installed = false;
                    dock.EndStep(i);
                }, progress: heard);
        }
        catch (Exception ex) { Log.Error("Uninstall run failed: " + ex); broke = ex.Message; }
        finally
        {
            watch.Stop();
            foreach (var a in queue) { a.Busy = false; if (a.Phase is "Waiting" or "Uninstalling…") a.Phase = ""; }
            _working = _removing = false; _host.Busy = false;
        }

        var off = results.Where(r => r.Gone).Select(r => r.App.Name).ToList();
        if (off.Count > 0) Journal.Add(Journal.Change, off.Count == 1 ? off[0] + " uninstalled" : $"{off.Count} apps uninstalled", off.Count == 1 ? null : string.Join(", ", off));
        var (title, note) = results.Count > 0 ? RemoveOutcome(results) : ("The uninstall stopped", "TrapShack ran into an error, so nothing more was started: " + broke);
        dock.Finish(title, note, off.Count, results.Count(r => r.Result is { Ok: false }), off.Count == queue.Count);
        SavePicks();
        if (off.Count > 0 && _group is not (UninstallKey or UpdatesKey)) Rebuild(false);   // what is gone moves to its own part
        UpdateSectionCounters(); UpdateStats(); ScanFinished?.Invoke();
    }
}
