using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>One stat on a device's card: "Load 22 %".</summary>
public sealed record MonitorStat(string Label, string Value);

/// <summary>One device on the Temperatures page (processor, a graphics card, memory), with its last readings.</summary>
public sealed class MonitorDeviceVM : Notify
{
    const double Kept = 80;   // seconds of readings: the graph's minute and what is sliding out of it
    readonly bool _isTemp;

    public MonitorDeviceVM(string key, string title, string name, string glyph, bool isTemp, LineInk ink)
    {
        Key = key; Title = title; Name = name; Glyph = glyph; _isTemp = isTemp; Ink = ink;
    }

    public string Key { get; }
    public string Title { get; }
    public string Name { get; }
    public string Glyph { get; }
    /// <summary>How this device's line is drawn on the graph.</summary>
    public LineInk Ink { get; }

    readonly List<LivePoint> _temperatures = new(), _loads = new();
    string _head = "–", _level = "none", _levelText = "", _peak = "", _now = "";
    double _peakValue = double.MinValue, _gauge, _load = -1;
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
    public IReadOnlyList<LivePoint> Line(bool load) => load ? _loads : _temperatures;
    public void ShowNow(bool load) => Now = Line(load) is { Count: > 0 } p ? $"{p[^1].Value:0}{(load ? " %" : " °C")}" : "—";

    /// <summary>Takes this device's readings from one sensor pass.</summary>
    public void Update(double at, double? temperature, double? load, string headline, string level, List<MonitorStat> stats)
    {
        Keep(_temperatures, at, temperature);
        Keep(_loads, at, load);
        Headline = headline;
        Load = load is { } pct ? Math.Clamp(pct / 100, 0, 1) : -1;
        Level = level;
        LevelText = level switch { "ok" => _isTemp ? "Cool" : "Normal", "warm" => _isTemp ? "Warm" : "Busy", "hot" => _isTemp ? "Hot" : "Nearly full", _ => "" };
        if (!Stats.SequenceEqual(stats)) Stats = stats;
        if ((_isTemp ? temperature : load) is not { } v) return;
        _peakValue = Math.Max(_peakValue, v);
        Peak = _isTemp ? $"Peak {_peakValue:0} °C" : $"Peak {_peakValue:0} %";
        Gauge = _isTemp ? Math.Clamp((v - 20) / 80, 0, 1) : Math.Clamp(v / 100, 0, 1);
    }

    static void Keep(List<LivePoint> list, double at, double? value)
    {
        if (value is { } v) list.Add(new LivePoint(at, v));
        list.RemoveAll(p => p.At < at - Kept);
    }
}

/// <summary>
/// Live temperatures and load: the last minute of every device on one graph, and a card per device with the details.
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
        _cpu = string.IsNullOrWhiteSpace(sys.Cpu) ? "Processor" : sys.Cpu;
        _gpus = sys.Gpus.ToList();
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
        await Preload();
        if (!IsVisible) return;
        if (_failed)
        {
            Loading.Visibility = Visibility.Collapsed;
            MonitorHeading.Tag = "Live sensors could not start on this PC (" + (_sensors?.Problem ?? "unknown reason") + ").";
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

    /// <summary>The graph and its legend: only the devices that report what is being shown.</summary>
    void ShowGraph()
    {
        var load = LoadTab.IsChecked == true;
        var shown = _devices.Where(d => d.Line(load).Count > 0).ToList();
        foreach (var d in shown) d.ShowNow(load);
        if (!Legend.Items.OfType<MonitorDeviceVM>().SequenceEqual(shown)) Legend.ItemsSource = shown;
        Graph.Show(shown.Select(d => new LiveLine(d.Title, d.Ink, d.Line(load))).ToList(), load, Window.GetWindow(this) is { IsActive: true });
    }

    public void Hide() => _timer.Stop();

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
            return readings;
        }
        catch (Exception ex) { Log.Error("Home readings failed: " + ex.Message); return null; }
        finally { _busy = false; }
    }

    public void Shutdown() { _timer.Stop(); _sensors?.Dispose(); _sensors = null; }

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
            if (!IsVisible) { _timer.Stop(); return; }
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
        _devices.Sort((a, b) => string.CompareOrdinal(Place(a), Place(b)));   // processor, graphics, memory
        return d;

        static string Place(MonitorDeviceVM x) => (x.Key == "CPU" ? "0" : x.Key.StartsWith("GPU") ? "1" : "2") + x.Key;
    }

    /// <summary>A minute of example readings, for the page pictures only.</summary>
    internal void ShowExample()
    {
        _devices.Clear();
        for (var ago = 70; ago >= 0; ago--)
        {
            double wave = Math.Sin(ago / 7.0), slow = Math.Sin(ago / 17.0 + 1);
            SensorReading Temp(string part, double v) => new(part + " temperature", $"{v:0} °C", false, Exact: v);
            SensorReading Load(string part, double v) => new(part + " load", $"{v:0} %", false, v);
            Apply(new()
            {
                Temp("CPU", 56 + 6 * wave + 4 * slow), Load("CPU", 38 + 20 * wave + 9 * slow), new("CPU clock", "5.20 GHz", false), new("CPU power", "74 W", false),
                Temp("GPU", 47 + 5 * slow), Load("GPU", 55 + 24 * slow), new("GPU clock", "2.61 GHz", false), new("GPU power", "182 W", false), new("GPU memory", "6.1 / 16.0 GB", false, 38),
                new("RAM used", "15.1 / 31.6 GB", false, 48),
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
        foreach (var g in readings.GroupBy(r => r.Label.Contains(' ') ? r.Label[..r.Label.LastIndexOf(' ')] : r.Label))
        {
            var rows = g.ToList();
            if (g.Key == "RAM")
            {
                var used = rows[0];
                var dev = Device("RAM", "Memory", _ram, "", false, LineInk.Quiet);
                var pct = used.Pct >= 0 ? used.Pct : (double?)null;
                var lvl = pct is null ? "none" : pct >= 90 ? "hot" : pct >= 75 ? "warm" : "ok";
                dev.Update(now, null, pct, used.Value.Replace(" GB", "") + " GB", lvl,
                    new List<MonitorStat> { new("In use", pct is null ? "–" : $"{pct:0} %") });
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
            var stats = rows.Where(r => r != temp).Select(r => new MonitorStat(Cap(Kind(r.Label)), r.Value)).ToList();
            device.Update(now, t, work, t is null ? "No reading" : $"{t:0} °C", level, stats);
        }

        if (_devices.Count != count)
            Cards.ItemsSource = _devices.ToList();

        var cpuTemp = readings.Any(r => r.Label == "CPU temperature");
        MonitorHeading.Tag = readings.Count == 0
            ? "No sensors reported anything. Virtual machines and some laptops hide them."
            : cpuTemp ? "Updates every second while this page is open. Peaks count from when you opened TrapShack."
            : "This processor did not report a temperature. Reading it needs the PawnIO driver (pawnio.eu), which can be installed once.";
    }
}
