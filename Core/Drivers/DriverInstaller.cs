namespace TrapShack.Core.Drivers;

/// <summary>Installs the drivers you ticked, one at a time, after backing up each one being replaced.</summary>
public static class DriverInstaller
{
    public sealed record Step(int Index, int Total, string Device, string Stage, double Fraction, DriverOffer? Offer = null, Outcome? Finished = null);
    public sealed record Outcome(DriverOffer Offer, bool Ok, string Message);

    /// <summary>Makes a System Restore point first (turning System Restore on for the Windows drive if it's off).</summary>
    public static (bool Ok, string Message) CreateRestorePoint()
    {
        if (!RestorePoints.IsEnabled())
        {
            var en = RestorePoints.Enable();
            if (!en.Ok) return (false, "System Restore is off and couldn't be turned on: " + en.Message);
        }
        return RestorePoint.Create("TrapShack - before driver updates");
    }

    /// <param name="liftPolicy">The scan lifted the "no drivers from Windows Update" policy; it's lifted again while installing and then restored.</param>
    public static async Task<(List<Outcome> Results, bool Reboot)> InstallAsync(IReadOnlyList<DriverOffer> offers, Action<Step> progress, bool liftPolicy = false)
    {
        var lift = liftPolicy && WuDriverPolicy.IsOn() && offers.Any(o => o.Source == OfferSource.WindowsUpdate);
        if (!lift) return await InstallCoreAsync(offers, progress);

        progress(new Step(0, offers.Count, "Windows Update", "Allowing Microsoft's drivers for this install", 0));
        var guard = await Task.Run(WuDriverPolicy.Lift);
        try
        {
            // the update service was restarted, so fresh copies of the chosen updates are fetched first
            progress(new Step(0, offers.Count, "Windows Update", "Getting the chosen drivers ready", 0));
            var (hits, error) = await Task.Run(WindowsUpdateDrivers.Search);
            var byId = hits.Where(h => h.UpdateId.Length > 0).GroupBy(h => h.UpdateId, StringComparer.OrdinalIgnoreCase)
                           .ToDictionary(g => g.Key, g => g.First().Update, StringComparer.OrdinalIgnoreCase);
            foreach (var o in offers.Where(o => o.Source == OfferSource.WindowsUpdate))
                o.WuUpdate = byId.TryGetValue(o.WuUpdateId, out var u) ? u : null;
            if (error != null) Log.Error("[Drivers] Refresh before install: " + error);
            return await InstallCoreAsync(offers, progress);
        }
        finally { await Task.Run(guard.Dispose); }
    }

    static async Task<(List<Outcome> Results, bool Reboot)> InstallCoreAsync(IReadOnlyList<DriverOffer> offers, Action<Step> progress)
    {
        var results = new List<Outcome>();
        var reboot = false;
        // the chipset goes first: other drivers can depend on it
        var ordered = offers.OrderBy(o => o.Source == OfferSource.AmdChipset ? 0 : 1).ToList();
        var backupDir = new Lazy<string>(DriverBackup.NewFolder);   // only made when there's something to back up

        for (var i = 0; i < ordered.Count; i++)
        {
            var o = ordered[i];
            void Report(string stage, double f, Outcome? finished = null) =>
                progress(new Step(i, ordered.Count, o.DeviceName, stage, (i + Math.Clamp(f, 0, 1)) / ordered.Count, o, finished));
            Log.Info($"[Drivers] Installing {o.DeviceName}: {o.CurrentVersion} -> {o.NewVersion} ({o.Source})");

            var saved = true;
            if (o.InfToBackup.Length > 0)
            {
                Report("Backing up your current driver", 0.02);
                saved = await Task.Run(() => DriverBackup.Export(o.InfToBackup, () => backupDir.Value));
                if (saved && backupDir.IsValueCreated)
                    SavedDrivers.Describe(backupDir.Value, o.InfToBackup, o.DeviceName, o.Id, o.CurrentVersion, o.CurrentDate, "");
            }

            (bool Ok, bool Reboot, string Message) r;
            if (!saved)
                r = (false, false, "Windows couldn't back up your current driver, so it was left alone.");
            else if (o.Source == OfferSource.AmdChipset)
                r = await AmdChipset.InstallAsync(new AmdChipset.Latest(o.NewVersion, o.DownloadUrl), (s, f) => Report(s, 0.05 + f * 0.9), CancellationToken.None);
            else if (o.WuUpdate != null)
            {
                var update = o.WuUpdate;
                r = await Task.Run(() => WindowsUpdateDrivers.Install(update, s => Report(s, s.StartsWith("Install") ? 0.6 : 0.2)));
            }
            else r = (false, false, "Windows Update no longer offers this driver. Nothing was changed.");

            reboot |= r.Reboot;
            var outcome = new Outcome(o, r.Ok, r.Message);
            results.Add(outcome);
            Log.Info($"[Drivers] {o.DeviceName}: {(r.Ok ? "OK" : "FAILED")} - {r.Message}");
            Report(r.Ok ? "Done" : "Not installed", 1, outcome);
        }
        return (results, reboot);
    }
}
