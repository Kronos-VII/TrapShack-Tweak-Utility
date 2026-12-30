using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>One stat on a device's card: "Load 22 %".</summary>
public sealed record MonitorStat(string Label, string Value);

/// <summary>
/// One device's readings: every one of the last minute, and one per ten seconds for the last hour. For temperatures that one is
/// the highest, so a short hot moment is still there an hour later; for load it is the average.
/// </summary>
public sealed class ReadingHistory
{
    const double Kept = 80;   // seconds of single readings: the graph's minute and what is sliding out of it
    public const double Step = 10, Longest = 3700;
    readonly bool _highest;
    readonly List<LivePoint> _recent = new(), _steps = new(), _open = new();
    double _slot = double.NaN;
    IReadOnlyList<LivePoint>? _joined;

    public ReadingHistory(bool highest) { _highest = highest; }

    public void Add(double at, double? value)
    {
        _recent.RemoveAll(p => p.At < at - Kept);
        _steps.RemoveAll(p => p.At < at - Longest);
        _joined = null;
        var slot = Math.Floor(at / Step);
        if (slot != _slot)
        {
            if (_open.Count > 0) _steps.Add(new((_slot + 0.5) * Step, _highest ? _open.Max(p => p.Value) : _open.Average(p => p.Value)));
            _open.Clear();
            _slot = slot;
        }
        if (value is not { } v) return;
        _recent.Add(new(at, v));
        _open.Add(new(at, v));
    }

    /// <summary>The points to draw for this many seconds. A longer stretch ends with the readings of the step that isn't finished yet.</summary>
    public IReadOnlyList<LivePoint> For(double span) => span <= 60 ? _recent : _joined ??= _steps.Concat(_open).ToList();
}

/// <summary>One device on the Temperatures page (processor, a graphics card, memory, the drives), with its last readings.</summary>
public sealed class MonitorDeviceVM : Notify
{
    readonly bool _isTemp;

    public MonitorDeviceVM(string key, string title, string name, string glyph, bool isTemp, LineInk ink)
    {
        Key = key; Title = title; Name = name; Glyph = glyph; _isTemp = isTemp; Ink = ink;
    }

    public string Key { get; }
    public string Title { get; }
    string _name = "";
    public string Name { get => _name; set => Set(ref _name, value); }
    public string Glyph { get; }
    /// <summary>How this device's line is drawn on the graph.</summary>
    public LineInk Ink { get; }

    readonly ReadingHistory _temperatures = new(true), _loads = new(false);
    string _head = "–", _level = "none", _levelText = "", _peak = "", _now = "";
    double _peakValue = double.MinValue, _gauge, _load = -1;
    bool _noTemperature, _noLoad;   // the last pass got nothing: the past stays on the graph, but is not shown as the reading of now
    List<MonitorStat> _stats = new();

    string Headline { set { if (Set(ref _head, value)) { Raise(nameof(Big)); Raise(nameof(Unit)); } } }
    /// <summary>The figure, and the quieter part beside it: "52" and "°C", "15.1" and "/ 31.6 GB", or a dash when there is no reading.</summary>
    public string Big => HasFigure ? _head[.._head.IndexOf(' ')] : "—";
    public string Unit => HasFigure ? _head[(_head.IndexOf(' ') + 1)..] : _head.Contains(' ') ? "no reading" : "";
    bool HasFigure => _head.Length > 0 && char.IsDigit(_head[0]) && _head.Contains(' ');
    /// <summary>"ok", "warm", "hot" or "none": decides the colour of the big figure and the chip.</summary>
    public string Level { get => _level; private set => Set(ref _level, value); }
    public string LevelText { get => _levelText; private set => Set(ref _levelText, value); }
    public string Peak { get => _peak; private set => Set(ref _peak, value); }
    public List<MonitorStat> Stats { get => _stats; private set => Set(ref _stats, value); }
    /// <summary>Where the reading sits on the card's fixed scale (20-100 °C, or 0-100 %), from 0 to 1.</summary>
    public double Gauge { get => _gauge; private set => Set(ref _gauge, value); }
    /// <summary>The live load (memory: how full), 0 to 1, for the ring around the icon; -1 when the part doesn't report one.</summary>
    public double Load { get => _load; private set => Set(ref _load, value); }
    /// <summary>The latest figure of what the graph is showing, for its legend.</summary>
    public string Now { get => _now; private set => Set(ref _now, value); }

    /// <summary>The readings behind the graph: the temperature, or how hard the part works (memory: how full it is).</summary>
    public IReadOnlyList<LivePoint> Line(bool load, double span = 60) => (load ? _loads : _temperatures).For(span);
    public void ShowNow(bool load) => Now = (load ? _noLoad : _noTemperature) ? "—" : Line(load) is { Count: > 0 } p ? $"{p[^1].Value:0}{(load ? " %" : " °C")}" : "—";

    /// <summary>Takes this device's readings from one sensor pass.</summary>
    public void Update(double at, double? temperature, double? load, string headline, string level, List<MonitorStat> stats)
    {
        _temperatures.Add(at, temperature);
        _loads.Add(at, load);
        _noTemperature = temperature == null;
        _noLoad = load == null;
        Headline = headline;
        Load = load is { } pct ? Math.Clamp(pct / 100, 0, 1) : -1;
        Level = level;
        LevelText = level switch { "ok" => _isTemp ? "Cool" : "Normal", "warm" => _isTemp ? "Warm" : "Busy", "hot" => _isTemp ? "Hot" : "Nearly full", _ => "" };
        if (!Stats.SequenceEqual(stats)) Stats = stats;
        if ((_isTemp ? temperature : load) is not { } v) { Gauge = 0; return; }
        _peakValue = Math.Max(_peakValue, v);
        Peak = _isTemp ? $"Peak {_peakValue:0} °C" : $"Peak {_peakValue:0} %";
        Gauge = _isTemp ? Math.Clamp((v - 20) / 80, 0, 1) : Math.Clamp(v / 100, 0, 1);
    }
}

/// <summary>
/// Live temperatures and load: the last minute, ten minutes or hour of every device on one graph, and a card per device with the details.
/// The Dashboard's readings are kept too, so the graph already has a past when this page opens.
/// </summary>
public partial class MonitorPage : UserControl
{
    Sensors? _sensors;
    Task? _start;
    bool _failed, _busy;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly List<MonitorDeviceVM> _devices = new();
    string _cpu = "Processor", _ram = "System memory";
    List<string> _gpus = new();

    public MonitorPage()
    {
        InitializeComponent();
        _timer.Tick += async (_, _) => await TickAsync();
    }

    public void Init(SystemInfo sys)
    {
        _cpu = string.IsNullOrWhiteSpace(sys.Cpu) ? "Processor" : MainWindow.ShortPart(sys.Cpu);
        _gpus = SystemInfo.CardsFirst(sys.Gpus, g => g);
        if (sys.RamGb > 0) _ram = $"{sys.RamGb:0.#} GB usable";
    }

    /// <summary>Starts the sensor driver in the background (it takes a moment), so the page opens with figures.</summary>
    public Task Preload() => _start ??= StartAsync();

    async Task StartAsync()
    {
        _sensors = await Sensors.StartEarly();
        _failed = _sensors.Problem != null;
    }

    public async void Show()
    {
        DriveTemps.Watched = true;
        _hasDriver = null;
        await Preload();
        if (!IsVisible) return;
        if (_failed)
        {
            Loading.Visibility = Visibility.Collapsed;
            MonitorHeading.Tag = "Live temperatures and load.";
            HeatTitle.Text = "The sensors couldn't start on this PC";
            HeatLine.Text = _sensors?.Problem ?? "The reason isn't known";
            return;
        }
        ShowGraph();
        await TickAsync();
        if (IsVisible) _timer.Start();
    }

    void OnGraphTab(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized) return;
        ShowGraph();
        Fx.Appear(Graph);
    }

    double Span => HourTab.IsChecked == true ? 3600 : TenTab.IsChecked == true ? 600 : 60;

    /// <summary>The graph and its legend: only the devices that report what is being shown.</summary>
    void ShowGraph()
    {
        var load = LoadTab.IsChecked == true;
        var span = Span;
        GraphTitle.Text = (load ? "Load" : "Temperature") + (span > 600 ? ", last hour" : span > 60 ? ", last 10 minutes" : ", last minute");
        var shown = _devices.Where(d => d.Line(load, span).Count > 0).ToList();
        foreach (var d in shown) d.ShowNow(load);
        if (!Legend.Items.OfType<MonitorDeviceVM>().SequenceEqual(shown)) Legend.ItemsSource = shown;
        Graph.Show(shown.Select(d => new LiveLine(d.Title, d.Ink, d.Line(load, span))).ToList(), load, Window.GetWindow(this) is { IsActive: true }, span);
    }

    public void Hide() { _timer.Stop(); DriveTemps.Watched = false; }

    /// <summary>True once the sensors have tried to start and could not.</summary>
    public bool SensorsFailed => _failed;

    /// <summary>One reading for the Dashboard, also kept for the graph here. Returns null while the sensors start, or if they can't.</summary>
    public async Task<List<SensorReading>?> ReadOnceAsync()
    {
        await Preload();
        if (_failed || _sensors == null || _busy) return null;
        _busy = true;
        try
        {
            var readings = await Task.Run(() => _sensors.Read());
            Apply(readings);
            Measured?.Invoke(readings);
            return readings;
        }
        catch (Exception ex) { Log.Error("Home readings failed: " + ex.Message); return null; }
        finally { _busy = false; }
    }

    public void Shutdown() { _timer.Stop(); _sensors?.Dispose(); _sensors = null; }

    /// <summary>Every real set of readings, whichever page asked for it.</summary>
    public event Action<List<SensorReading>>? Measured;

    int _skip;

    async Task TickAsync()
    {
        if (_sensors == null || _busy) return;
        // while another window is in front (a game, say), read every 5 seconds instead of every second
        if (Window.GetWindow(this) is { IsActive: false } && ++_skip % 5 != 0) return;
        _busy = true;
        try
        {
            var readings = await Task.Run(() => _sensors.Read());
            Measured?.Invoke(readings);
            if (!IsVisible) { Hide(); return; }
            Apply(readings);
            ShowGraph();
        }
        catch (Exception ex) { Log.Error("Temperatures update failed: " + ex.Message); }
        finally { _busy = false; }
    }

    MonitorDeviceVM Device(string key, string title, string name, string glyph, bool isTemp, LineInk ink)
    {
        var d = _devices.FirstOrDefault(x => x.Key == key);
        if (d != null) return d;
        d = new MonitorDeviceVM(key, title, name, glyph, isTemp, ink);
        _devices.Add(d);
        _devices.Sort((a, b) => string.CompareOrdinal(Place(a), Place(b)));   // processor, graphics, memory, drives
        return d;

        static string Place(MonitorDeviceVM x) => (x.Key == "CPU" ? "0" : x.Key.StartsWith("GPU") ? "1" : x.Key == "RAM" ? "2" : "3") + x.Key;
    }

    /// <summary>A minute of example readings, for the page pictures only.</summary>
    internal void ShowExample(double span = 60, bool noDriver = false)
    {
        _devices.Clear();
        _hasDriver = !noDriver;
        (span > 600 ? HourTab : span > 60 ? TenTab : MinuteTab).IsChecked = true;
        for (var ago = span <= 60 ? 70 : (int)(span * 0.9); ago >= 0; ago -= span <= 60 ? 1 : 5)
        {
            double wave = Math.Sin(ago / 7.0 * 60 / span), slow = Math.Sin(ago / 17.0 * 60 / span + 1);
            SensorReading Temp(string part, double v) => new(part + " temperature", $"{v:0} °C", false, Exact: v);
            SensorReading Load(string part, double v) => new(part + " load", $"{v:0} %", false, v);
            Apply(new()
            {
                noDriver ? new("CPU clock", "5.20 GHz", false) : Temp("CPU", 56 + 6 * wave + 4 * slow), Load("CPU", 38 + 20 * wave + 9 * slow), noDriver ? new("CPU cores", "8", false) : new("CPU clock", "5.20 GHz", false), new("CPU power", "74 W", false),
                Temp("GPU", 47 + 5 * slow), Load("GPU", 55 + 24 * slow), new("GPU clock", "2.61 GHz", false), new("GPU power", "182 W", false), new("GPU memory", "6.1 / 16.0 GB", false, 38),
                new("RAM used", "15.1 / 31.6 GB", false, 48),
                Sensors.Of(new DriveHeat(0, "Example SSD 2TB", "C:", (int)(46 + 2 * slow), 80)), Sensors.Of(new DriveHeat(1, "Example SSD 1TB", "D:, E:", 41, 80)),
            }, LiveChart.Clock - ago);
        }
        ShowGraph();
    }

    void Apply(List<SensorReading> readings, double? at = null)
    {
        Loading.Visibility = Visibility.Collapsed;
        var count = _devices.Count;
        var now = at ?? LiveChart.Clock;
        static string Kind(string label) => label[(label.LastIndexOf(' ') + 1)..];
        static string Cap(string w) => w.Length == 0 ? w : char.ToUpperInvariant(w[0]) + w[1..];

        // "CPU temperature", "GPU 2 load", "RAM used": everything before the last word names the device
        if (readings.Where(r => r.Part != null).ToList() is { Count: > 0 } drives) ShowDrives(drives, now);
        foreach (var g in readings.Where(r => r.Part == null).GroupBy(r => r.Label.Contains(' ') ? r.Label[..r.Label.LastIndexOf(' ')] : r.Label))
        {
            var rows = g.ToList();
            if (g.Key == "RAM")
            {
                var used = rows[0];
                var dev = Device("RAM", "Memory", _ram, "", false, LineInk.Quiet);
                var pct = used.Pct >= 0 ? used.Pct : (double?)null;
                var lvl = pct is null ? "none" : pct >= 90 ? "hot" : pct >= 75 ? "warm" : "ok";
                dev.Update(now, null, pct, used.Value.Replace(" GB", "") + " GB", lvl,
                    FreeOf(used.Value) is { } free ? new() { new("In use", pct is null ? "–" : $"{pct:0} %"), new("Free", free) } : new() { new("In use", pct is null ? "–" : $"{pct:0} %") });
                continue;
            }
            var isCpu = g.Key == "CPU";
            var gpuIndex = isCpu ? -1 : g.Key == "GPU" ? 0 : int.TryParse(g.Key.Replace("GPU", "").Trim(), out var n) ? n - 1 : 0;
            var sensorGpus = _sensors?.GpuNames ?? new List<string>();
            var name = isCpu ? _cpu
                     : gpuIndex >= 0 && gpuIndex < sensorGpus.Count ? sensorGpus[gpuIndex]
                     : gpuIndex >= 0 && gpuIndex < _gpus.Count ? _gpus[gpuIndex] : "Graphics card";
            var device = Device(g.Key, isCpu ? "Processor" : g.Key == "GPU" ? "Graphics" : "Graphics " + (gpuIndex + 1), name, isCpu ? "" : "gpu", true, isCpu ? LineInk.Accent : gpuIndex <= 0 ? LineInk.Strong : LineInk.StrongDashed);

            var temp = rows.FirstOrDefault(r => Kind(r.Label) == "temperature");
            var t = temp?.Exact;
            double? work = rows.FirstOrDefault(r => Kind(r.Label) == "load") is { Pct: >= 0 } l ? l.Pct : null;
            var hot = isCpu ? 85 : 83;
            var level = t is null ? "none" : t >= hot ? "hot" : t >= hot - 15 ? "warm" : "ok";
            var stats = rows.Where(r => r != temp).Select(r => new MonitorStat(Kind(r.Label) == "memory" ? "VRAM" : Cap(Kind(r.Label)), r.Value)).ToList();
            device.Update(now, t, work, t is null ? "No reading" : $"{t:0} °C", level, stats);
        }

        // a part that stopped answering no longer has a reading: a graphics card whose driver was just replaced, for example
        var here = readings.Select(r => r.Part != null ? Drives : r.Label.Contains(' ') ? r.Label[..r.Label.LastIndexOf(' ')] : r.Label).ToHashSet();
        foreach (var gone in _devices.Where(d => !here.Contains(d.Key))) gone.Update(now, null, null, "No reading", "none", new());

        if (_devices.Count != count)
            Cards.ItemsSource = _devices.ToList();

        (HeatTitle.Text, HeatLine.Text) = SayHeat(_devices.Where(d => d.Key != "RAM" && d.Level != "none").Select(d => (d.Title, d.Level,
            // the card shows the drive closest to its own limit; the highest reading can be another one's
            d.Key == Drives ? readings.Where(r => r.Part != null).Select(r => r.Exact ?? 0).DefaultIfEmpty().Max() : double.TryParse(d.Big, out var v) ? v : 0)).ToList(), readings.Any(r => r.Label == "CPU temperature"));

        var cpuTemp = readings.Any(r => r.Label == "CPU temperature");
        MonitorHeading.Tag = readings.Count == 0
            ? "No sensors reported anything. Virtual machines and some laptops hide them."
            : cpuTemp ? "Updates every second while this page is open, and keeps the last hour while TrapShack runs. Peaks count from when you opened it."
            : "Updates every second while this page is open. This processor's temperature isn't reported.";
        if (!_installing && !_installed) NeedDriver.Visibility = NeedsDriver(readings.Count > 0, cpuTemp, _hasDriver ??= Sensors.HasDriver) ? Visibility.Visible : Visibility.Collapsed;
    }

    bool? _hasDriver;   // looked up once each time the page opens
    bool _installing, _installed;

    /// <summary>The driver is only offered when it is what is missing: other sensors work, the processor's doesn't, and it isn't installed.</summary>
    public static bool NeedsDriver(bool anySensors, bool cpuTemperature, bool hasDriver) => anySensors && !cpuTemperature && !hasDriver;

    async void OnInstallDriver(object sender, RoutedEventArgs e)
    {
        if (MainWindow.CheckMode || _installing || Window.GetWindow(this) is not IPageHost host || host.Busy) return;
        if (!WingetService.Available)
        {
            TrapShack.Core.Drivers.AppFinder.OpenUrl("https://pawnio.eu");
            return;
        }
        // a driver runs deep inside Windows, so this one is asked
        if (!Dialogs.Confirm(host.Win, "Install the PawnIO driver?", "Programs use it to read hardware sensors. It comes from its maker, through Windows' own package manager, and you can remove it any time under Installed programs.", "Install", "Cancel")) return;
        _installing = true; host.Busy = true; NeedBtn.IsEnabled = false;
        try
        {
            NeedTitle.Text = "Installing the driver"; NeedLine.Text = "Starting";
            var done = await WingetService.InstallAsync(Sensors.Driver, new Progress<DlProgress>(p => { if (_installing) NeedLine.Text = p.Phase == "Downloading" ? $"Downloading  {p.Fraction * 100:0}%" : p.Phase; }), CancellationToken.None);
            if (!done.Ok) { NeedTitle.Text = "The driver couldn't be installed"; NeedLine.Text = done.Message; NeedBtn.Content = "Try again"; return; }
            Journal.Add(Journal.Change, "PawnIO driver installed", "For the processor's temperature");
            _installed = true; NeedBtn.Visibility = Visibility.Collapsed; NeedTitle.Text = "Driver installed"; NeedLine.Text = "Looking for the processor's temperature";
            while (_busy) await Task.Delay(50);   // a reading is still on its way
            _busy = true;
            List<SensorReading> now;
            try { now = _sensors is { } s ? await Task.Run(() => s.Restart() ? s.Read() : new()) : new(); }
            finally { _busy = false; }
            if (now.Count > 0) Apply(now);
            if (now.Any(r => r.Label == "CPU temperature")) NeedDriver.Visibility = Visibility.Collapsed;
            else NeedLine.Text = done.Restart ? "Restart the PC to see the processor's temperature." : "Open TrapShack again to see the processor's temperature. If it still isn't there, this processor doesn't report one.";
        }
        catch (Exception ex) { Log.Error("PawnIO: " + ex); NeedTitle.Text = "The driver couldn't be installed"; NeedLine.Text = PlainError.Say(ex) + " Try again."; }
        finally { _installing = false; host.Busy = false; NeedBtn.IsEnabled = true; }
    }

    /// <summary>The page in one line: what is hot or warm, or that nothing is, and the highest reading.</summary>
    public static (string Title, string Line) SayHeat(List<(string Part, string Level, double At)> parts, bool all)
    {
        if (parts.Count == 0) return ("No temperatures to show", "This PC's sensors didn't report any");
        static string Are(List<string> names, string how) => $"{Words.Names(names, 3)} {(names.Count > 1 || names[0] == Drives ? "are" : "is")} {how}";
        var top = parts.OrderByDescending(p => p.At).First();
        var highest = $"Highest now: {top.Part}, {top.At:0} °C";
        var hot = parts.Where(p => p.Level == "hot").Select(p => p.Part).ToList();
        if (hot.Count > 0) return (Are(hot, "hot"), highest + ". Fine for a short while in a heavy game. At rest, check the fans and dust");
        var warm = parts.Where(p => p.Level == "warm").Select(p => p.Part).ToList();
        return warm.Count > 0 ? (Are(warm, "warm"), highest + ". Normal while gaming") : (all ? "Everything is cool" : "All that can be measured is cool", highest);
    }

    const string Drives = "Drives";

    /// <summary>What is left of "15.1 / 31.6 GB", or null when it doesn't read like that.</summary>
    internal static string? FreeOf(string value)
    {
        var both = value.Replace(" GB", "").Split('/');
        return both.Length == 2 && double.TryParse(both[0], out var used) && double.TryParse(both[1], out var all) && all >= used ? $"{all - used:0.0} GB" : null;
    }

    /// <summary>Every drive on one card: the warmest one big, then each by its letters. The warmest is also the line on the graph.</summary>
    void ShowDrives(List<SensorReading> drives, double now)
    {
        var card = Device(Drives, "Drives", "", "\uEDA2", true, LineInk.Quiet);
        // the one closest to its own limit decides the colour, and is the one shown
        var top = drives.OrderByDescending(d => d.Exact - d.Part!.Value.HotAt).First();
        var part = top.Part!.Value;
        card.Name = part.Letters.Length > 0 ? $"{part.Letters} {part.Name}" : part.Name;
        var t = top.Exact!.Value;
        card.Update(now, t, null, $"{t:0} °C", t >= part.HotAt ? "hot" : t >= part.HotAt - 12 ? "warm" : "ok",
            drives.Count == 1 ? new() { new("Hot from", $"{part.HotAt} °C") }
                              : drives.OrderBy(d => d.Part!.Value.Letters.Length == 0).ThenBy(d => d.Part!.Value.Letters, StringComparer.OrdinalIgnoreCase)
                                      .Select(d => new MonitorStat(d.Part!.Value.Letters.Length > 0 ? d.Part.Value.Letters : d.Part.Value.Name, d.Value)).ToList());
    }
}
