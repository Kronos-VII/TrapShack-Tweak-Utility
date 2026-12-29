using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using TrapShack.Core;
using TrapShack.Ui;

namespace TrapShack;

/// <summary>
/// Finding updates by itself: a quiet check a few seconds after the app opens and every 6 hours while it stays open.
/// When release.bat has published a newer version, a popup offers it (once per version each time the app runs);
/// "Later" asks again next time. It waits until nothing else is happening, so it never interrupts an apply.
/// </summary>
public partial class MainWindow
{
    DispatcherTimer? _updateTimer;
    string? _updateOffered;
    bool _updateChecking, _updateInstalling;

    void StartUpdateChecks()
    {
        if (CheckMode || !Updater.CanSelfUpdate) return;   // tests and development runs never update themselves
        _ = AutoCheckUpdateAsync(TimeSpan.FromSeconds(8));
        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };
        _updateTimer.Tick += (_, _) => _ = AutoCheckUpdateAsync(TimeSpan.Zero);
        _updateTimer.Start();
    }

    async Task AutoCheckUpdateAsync(TimeSpan delay)
    {
        if (_updateChecking || _updateInstalling) return;
        _updateChecking = true;
        try
        {
            if (delay > TimeSpan.Zero) await Task.Delay(delay);
            UpdateInfo? info;
            try { info = await Updater.CheckAsync(UpdateRepo); }
            catch (Exception ex) { Log.Info("Automatic update check: " + ex.Message); return; }   // offline etc.: stay quiet
            if (info == null) { SayUpdates("Up to date"); return; }

            _update = info;
            // Settings shows it as well, with its Install button
            UpdStatus.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "AmberBrush");
            UpdStatus.Text = "A new version is ready to install.";
            SayUpdates("New version ready", true);
            UpdInstall.Visibility = Visibility.Visible;

            if (_updateOffered == info.Tag) return;   // already asked about this one while the app has been open
            // wait for a quiet moment: no batch running, no other dialog open
            while (_busy || _driversPage is { IsInstalling: true } || OwnedWindows.Count > 0 || BusyOverlay.Visibility == Visibility.Visible)
                await Task.Delay(2000);
            _updateOffered = info.Tag;
            Log.Info("Update available: " + info.Tag);

            var notes = Updater.ReadableNotes(info.Notes);
            if (Dialogs.Confirm(this, "Update available",
                    "A new version of TrapShack is ready." +
                    (notes.Length > 0 ? "\n\nWhat's new: " + notes : "") +
                    "\n\nTrapShack downloads it, closes, and opens again by itself. Your settings and undo data are kept.",
                    "Update now", "Later"))
                await InstallUpdateAsync();
        }
        finally { _updateChecking = false; }
    }

    /// <summary>Downloads, checks and installs <see cref="_update"/>, showing progress over the whole window.</summary>
    async Task InstallUpdateAsync()
    {
        // updating restarts the app, so never while settings or drivers are being changed
        if (_update == null || _updateInstalling || _busy || DriversInstalling()) return;
        _updateInstalling = true;
        UpdInstall.IsEnabled = false; UpdCheck.IsEnabled = false;
        UpdBar.Value = 0; UpdBar.Visibility = Visibility.Visible;
        UpdStatus.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "MutedBrush");
        ShowBusy("Downloading the update…");
        try
        {
            var file = await Updater.DownloadAsync(_update, new Progress<(long Done, long Total)>(p =>
            {
                var text = p.Total <= 0
                    ? "Downloading the update…  " + WingetService.FormatMb(p.Done)
                    : $"Downloading the update…  {(int)((double)p.Done / p.Total * 100)}%";
                if (p.Total > 0) { UpdBar.Value = (double)p.Done / p.Total; TaskbarProgress.Show("busy", UpdBar.Value); }
                SetBusyText(text);
                UpdStatus.Text = text;
            }));
            SetBusyText("Installing and restarting…");
            UpdStatus.Text = "Installing and restarting…";
            Log.Info("Update downloaded and checked; restarting into " + _update.Tag);
            var tag = _update.Tag;
            await Task.Run(() => Updater.StartSwap(file, tag));
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            Log.Error("Update failed: " + ex);
            TaskbarProgress.End("busy", good: false);
            HideBusy();
            UpdStatus.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "MutedBrush");
            UpdStatus.Text = "TrapShack couldn't be updated. " + PlainError.Say(ex);
            UpdBar.Visibility = Visibility.Collapsed;
            UpdInstall.IsEnabled = true; UpdCheck.IsEnabled = true;
            _updateInstalling = false;
            Dialogs.Info(this, "Update didn't install",
                (ex is System.Net.Http.HttpRequestException ? "Couldn't reach GitHub. Check your internet connection." : PlainError.Say(ex)) +
                "\n\nTrapShack wasn't changed. You can try again from Settings → Updates.");
        }
    }
}
