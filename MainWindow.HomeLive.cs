using System.Windows;
using System.Windows.Threading;
using System.Windows.Media;
using TrapShack.Core;
using TrapShack.Ui;

namespace TrapShack;

/// <summary>
/// The live figure in the top bar under Temperatures: processor and graphics temperature, from the same sensors as the
/// Temperatures page. It reads every 2 seconds while TrapShack is the window in front, every 10 seconds behind another
/// window (a game, say) or while minimised, so Temperatures can show the last hour. While Temperatures is open that page reads
/// the sensors itself, so this one waits. Reading sensors never changes anything on the PC.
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

    // Share the existing sensor poll. Each chart shows up to 30 real samples,
    // with no synthetic history before the first reading or across sensor loss.
    readonly Queue<double> _cpuSamples = new(), _gpuSamples = new();

    static void Plot(HistoryGraph graph, Queue<double> samples, double fraction)
    {
        const int capacity = 30;
        if (fraction < 0)
        {
            samples.Clear();
            graph.Points = null;
            return;
        }
        if (samples.Count == capacity) samples.Dequeue();
        samples.Enqueue(fraction);
        // the line is drawn around the recent readings, so small changes can be seen; the figure beside it says how high it is
        double low = samples.Min(), high = samples.Max(), span = Math.Max(0.25, (high - low) * 1.25), floor = (low + high - span) / 2;
        var points = new PointCollection(capacity);
        int index = capacity - samples.Count;
        foreach (var sample in samples)
            points.Add(new Point((double)index++ / (capacity - 1), 1 - (sample - floor) / span));
        points.Freeze();
        graph.Points = points;
    }

    void ShowHomeLive(IReadOnlyList<SensorReading> readings)
    {
        var cpu = readings.FirstOrDefault(x => x.Label == "CPU load" && x.Pct >= 0);
        var gpu = readings.FirstOrDefault(x => (x.Label == "GPU load" || x.Label.StartsWith("GPU 1 ")) && x.Label.EndsWith(" load") && x.Pct >= 0);
        var ram = readings.FirstOrDefault(x => x.Label == "RAM used" && x.Pct >= 0);

        static double Level(SensorReading? reading) => reading == null ? -1 : Math.Clamp(reading.Pct / 100, 0, 1);
        HomeRamBar.Value = Math.Max(0, Level(ram));
        HomeRamVal.Text = RamUsed.Text = ram?.Value.Replace(" / ", " GB / ") ?? "—";
        CpuReading.Text = cpu == null ? "—" : $"{cpu.Pct:0}%";
        GpuReading.Text = gpu == null ? "—" : $"{gpu.Pct:0}%";
        RamReading.Text = ram == null ? "—" : $"{ram.Pct:0}%";
        Plot(CpuTrend, _cpuSamples, Level(cpu));
        Plot(GpuTrend, _gpuSamples, Level(gpu));
    }

    /// <summary>The Dashboard's hardware boxes: what each part is, before any live reading arrives.</summary>
    void ShowHomeHardware()
    {
        var os = _sys.OsName.StartsWith("Windows ") ? _sys.OsName[8..] : _sys.OsName;
        HomeOsVal.Text = string.IsNullOrWhiteSpace(os) ? "—" : os;
        HomeOsTile.ToolTip = _sys.OsName;
        var cpu = ShortPart(_sys.Cpu);
        if (cpu.Length > 0) { HomeCpuName.Text = WithoutMaker(cpu); HomeCpuTile.ToolTip = _sys.Cpu; }
        var gpu = _sys.Gpus.FirstOrDefault() ?? "";
        HomeGpuTile.Visibility = gpu.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (gpu.Length > 0) { HomeGpuName.Text = WithoutMaker(ShortPart(gpu)); HomeGpuTile.ToolTip = gpu; }
        if (_sys.RamGb > 0) HomeRamTile.ToolTip = $"{Math.Round(_sys.RamGb)} GB memory";
        try
        {
            var d = new System.IO.DriveInfo(System.IO.Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
            var total = d.TotalSize;
            var bytesUsed = total - d.TotalFreeSpace;
            if (total <= 0) throw new System.IO.IOException("Drive capacity unavailable.");
            var used = (double)bytesUsed / total;
            HomeDiskBar.Value = Math.Clamp(used, 0, 1);
            DiskName.Text = d.Name.TrimEnd('\\');
            DiskUsed.Text = $"{Size(bytesUsed)} / {Size(total)}";
            HomeDiskVal.Text = $"{DiskUsed.Text} ({used * 100:0}%)";
            DiskReading.Text = $"{used * 100:0}%";
            HomeDiskTile.ToolTip = _sys.Storage;
        }
        catch { HomeDiskBar.Value = 0; DiskReading.Text = DiskUsed.Text = "—"; HomeDiskVal.Text = _sys.Storage; }

        // "931 GB", "1.8 TB": short enough for a box
        static string Size(long bytes)
        {
            double gb = bytes / (double)(1L << 30);
            return gb >= 1000 ? $"{gb / 1024:0.0} TB" : $"{gb:0} GB";
        }
    }

    /// <summary>"AMD Ryzen 7 9800X3D" is "Ryzen 7 9800X3D" in its box: the maker is in the tooltip.</summary>
    static string WithoutMaker(string part)
    {
        foreach (var maker in new[] { "AMD ", "NVIDIA ", "Intel ", "Qualcomm " })
            if (part.StartsWith(maker, StringComparison.OrdinalIgnoreCase) && part.Length > maker.Length + 3) return part[maker.Length..];
        return part;
    }

    /// <summary>System info's live rings: memory in use follows along while the page is open.</summary>
    void ShowSystemGauges()
    {
        if (_info?.FirstOrDefault(s => s.Title == "Memory")?.Gauge is { } mem) mem.ShowMemory();
    }

    HeatWatch? _heat;

    /// <summary>One quiet Windows notification when the processor or graphics card stays too hot.</summary>
    void WatchHeat(List<SensorReading> readings)
    {
        if (!_settings.HeatWarning || CheckMode) { _heat = null; return; }
        _heat ??= new(_sys.Cpu);
        if (_heat.Feed(DateTime.Now, readings) is not { } w) return;
        Log.Info(w.Title + ". " + w.Text);
        Notice.Show(new System.Windows.Interop.WindowInteropHelper(this).Handle, w.Title, w.Text);
    }

    void OnHeatToggled(object sender, RoutedEventArgs e)
    {
        if (!_effectsReady) return;
        _settings.HeatWarning = HeatCheck.IsChecked == true; _settings.Save();
    }

    async Task LiveTickAsync()
    {
        if (_open == "system" && WindowState != WindowState.Minimized) ShowSystemGauges();
        if (_liveBusy || _open == "temps") return;
        if ((!IsActive || WindowState == WindowState.Minimized || _open == "system") && ++_liveSkip % 5 != 0) return;
        _liveBusy = true;
        try
        {
            var r = await MonitorPanel.ReadOnceAsync();
            if (r == null)
            {
                ShowHomeLive(Array.Empty<SensorReading>());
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
