using System.Windows;
using System.Windows.Threading;
using TrapShack.Core;
using TrapShack.Ui;

namespace TrapShack;

/// <summary>
/// The live figure in the top bar under Temperatures: processor and graphics temperature, from the same sensors as the
/// Temperatures page. It reads every 2 seconds while TrapShack is the window in front, every 10 seconds behind another
/// window (a game, say), and not at all while minimised. While Temperatures or System info is open those pages read the
/// sensors themselves, so this one waits. Reading sensors never changes anything on the PC.
/// </summary>
public partial class MainWindow
{
    readonly DispatcherTimer _liveTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    bool _liveHooked, _liveBusy;
    int _liveSkip;

    void HookHomeLive()
    {
        if (_liveHooked) return;
        _liveHooked = true;
        _liveTimer.Tick += async (_, _) => await LiveTickAsync();
        _liveTimer.Start();
        _ = LiveTickAsync();
    }

    /// <summary>The Dashboard's live strip: processor and graphics load, and memory in use. A part that reports nothing is left out.</summary>
    void ShowHomeLive(IReadOnlyList<SensorReading> r)
    {
        var cpu = r.FirstOrDefault(x => x.Label == "CPU load" && x.Pct >= 0);
        var gpu = r.FirstOrDefault(x => (x.Label == "GPU load" || x.Label.StartsWith("GPU 1 ")) && x.Label.EndsWith(" load") && x.Pct >= 0);
        var ram = r.FirstOrDefault(x => x.Label == "RAM used" && x.Pct >= 0);
        void One(System.Windows.Controls.Border tile, LiveMark mark, System.Windows.Controls.TextBlock val, SensorReading? s, Func<SensorReading, string> text)
        {
            if (s == null) return;   // the box keeps what the PC is; only the live figure waits for a reading
            mark.Level = Math.Clamp(s.Pct / 100, 0, 1);
            val.Text = text(s);
        }
        One(HomeCpuTile, HomeCpuMark, HomeCpuVal, cpu, s => $"{s.Pct:0}% load");
        One(HomeGpuTile, HomeGpuMark, HomeGpuVal, gpu, s => $"{s.Pct:0}% load");
        One(HomeRamTile, HomeRamMark, HomeRamVal, ram, s => s.Value.Replace(" / ", " of "));
    }

    /// <summary>The Dashboard's hardware boxes: what each part is, before any live reading arrives.</summary>
    void ShowHomeHardware()
    {
        var os = _sys.OsName.StartsWith("Windows ") ? _sys.OsName[8..] : _sys.OsName;
        HomeOsVal.Text = string.IsNullOrWhiteSpace(os) ? "—" : os;
        HomeOsTile.ToolTip = _sys.OsName;
        var cpu = ShortPart(_sys.Cpu);
        if (cpu.Length > 0) { HomeCpuName.Text = cpu; HomeCpuTile.ToolTip = _sys.Cpu; }
        if (HomeCpuVal.Text == "—") HomeCpuVal.Text = "Processor";
        var gpu = _sys.Gpus.FirstOrDefault() ?? "";
        HomeGpuTile.Visibility = gpu.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (gpu.Length > 0) { HomeGpuName.Text = ShortPart(gpu); HomeGpuTile.ToolTip = gpu; }
        if (HomeGpuVal.Text == "—") HomeGpuVal.Text = "Graphics";
        if (_sys.RamGb > 0) { HomeRamName.Text = $"{Math.Round(_sys.RamGb)} GB memory"; if (HomeRamVal.Text == "—") HomeRamVal.Text = $"{Math.Round(_sys.RamGb)} GB"; }
        try
        {
            var d = new System.IO.DriveInfo(System.IO.Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
            var used = 1 - (double)d.TotalFreeSpace / d.TotalSize;
            HomeDiskMark.Level = Math.Clamp(used, 0, 1);
            HomeDiskVal.Text = $"{_sys.Storage}, {used * 100:0}% full";
        }
        catch { HomeDiskVal.Text = _sys.Storage; }
    }

    /// <summary>System info's live rings: memory in use follows along while the page is open.</summary>
    void ShowSystemGauges()
    {
        if (_info?.FirstOrDefault(s => s.Title == "Memory")?.Gauge is { } mem) mem.ShowMemory();
    }

    async Task LiveTickAsync()
    {
        if (_open == "system" && WindowState != WindowState.Minimized) ShowSystemGauges();
        if (_liveBusy || WindowState == WindowState.Minimized || _open is "temps" or "system") return;
        if (!IsActive && ++_liveSkip % 5 != 0) return;
        _liveBusy = true;
        try
        {
            var r = await MonitorPanel.ReadOnceAsync();
            if (r == null)
            {
                if (MonitorPanel.SensorsFailed) { Dest.SetValue(NavTemps, "Open"); NavTemps.ToolTip = "This PC's sensors could not be read. Open Temperatures to see why."; }
                return;
            }
            string? Temp(string device) =>
                (r.FirstOrDefault(x => x.Label == $"{device} temperature")
                 ?? (device == "GPU" ? r.FirstOrDefault(x => x.Label.StartsWith("GPU 1 ") && x.Label.EndsWith(" temperature")) : null))
                ?.Value.Replace(" °C", "°");
            var cpu = Temp("CPU");
            var gpu = Temp("GPU");
            static double Level(string? t) => t != null && double.TryParse(t.TrimEnd('°'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out var v) ? Math.Clamp(v / 100, 0, 1) : -1;
            Dest.SetLevel(NavTemps, Level(cpu));
            Dest.SetLevel2(NavTemps, Level(gpu));
            // the chip on System fills with the processor's live load
            Dest.SetLevel(NavSystem, r.FirstOrDefault(x => x.Label == "CPU load") is { Pct: >= 0 } load ? Math.Clamp(load.Pct / 100, 0, 1) : -1);
            ShowHomeLive(r);
            Dest.SetValue(NavTemps, (cpu, gpu) switch
            {
                (not null, not null) => $"{cpu} and {gpu}",
                (not null, null) => cpu,
                (null, not null) => gpu,
                _ => "Open",
            });
            NavTemps.ToolTip = cpu != null || gpu != null
                ? $"Processor {cpu ?? "not reported"}, graphics {gpu ?? "not reported"}"
                : "This processor did not report a temperature (it needs the optional PawnIO driver, see Temperatures).";
        }
        catch (Exception ex) { Log.Error("Top bar temperatures: " + ex.Message); }
        finally { _liveBusy = false; }
    }
}
