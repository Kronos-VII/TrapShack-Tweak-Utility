using System.Windows.Controls;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>What the DNS speed test found about one server, on that server's own row.</summary>
public sealed partial class UtilVM
{
    string? _said;
    bool _tested, _inUse, _fastest;
    double? _ms;
    double _bar;

    /// <summary>Words that stand in for the description, such as the test's result; null puts the description back.</summary>
    public string? Said { set { _said = value; Raise(nameof(Desc)); } }
    /// <summary>The speed test has measured this server.</summary>
    public bool Tested => _tested;
    public bool Fastest => _fastest;
    /// <summary>It didn't answer from here, so using it would leave you without websites. Windows' default can always be put back.</summary>
    public bool NoUse => _tested && _ms == null && Tool.Id != DnsSpeed.Automatic;
    public bool InUse { get => _inUse; set { _inUse = value; Raise(nameof(InUse)); Raise(nameof(ButtonText)); Raise(nameof(CanRun)); } }
    public string SpeedText => _ms is { } ms ? ms < 1 ? "under 1 ms" : $"{ms:0} ms" : "No answer";
    /// <summary>How long it takes next to the slowest one, 0 to 1.</summary>
    public double SpeedBar => _bar;

    public void Show(double? ms, double slowest, bool fastest)
    {
        (_tested, _ms, _fastest, _bar) = (true, ms, fastest, ms is { } v && slowest > 0 ? Math.Clamp(v / slowest, 0.03, 1) : 0);
        foreach (var name in new[] { nameof(Tested), nameof(HasFact), nameof(MarkWord), nameof(HasLast), nameof(Fastest), nameof(SpeedText), nameof(SpeedBar), nameof(ButtonText), nameof(CanRun) }) Raise(name);
    }
}

/// <summary>"Test DNS speed": the result is shown on the rows of the servers themselves, where one click uses the one you want.</summary>
public partial class UtilitiesPage
{
    UtilVM? Dns(string id) => _all.FirstOrDefault(v => v.Tool.Id == id);

    async Task TestDnsAsync(UtilVM vm)
    {
        _running = true;
        vm.IsRunning = true;
        ShowRunning(vm, 0.5);
        vm.Said = "Asking each server for the same websites…";
        foreach (var other in _all) other.Blocked = true;
        try
        {
            var now = await Task.Run(DnsSpeed.Now);
            var ask = DnsSpeed.Servers.Select(s => s.Server).Concat(new[] { now.Network, now.Set }.OfType<string>()).ToList();
            var times = await Task.Run(() => DnsSpeed.MeasureAsync(ask));
            var byTool = DnsSpeed.Servers.ToDictionary(s => s.Tool, s => times[s.Server]);
            if (now.Network != null) byTool[DnsSpeed.Automatic] = times[now.Network];
            ShowDns(byTool, DnsSpeed.ToolInUse(now), now.Set != null ? times[now.Set] : null);
            Log.Info("DNS speed: " + string.Join(", ", byTool.Select(x => $"{x.Key} {(x.Value is { } ms ? $"{ms:0.0} ms" : "no answer")}")));
        }
        catch (Exception ex) { Log.Error("DNS speed: " + ex); vm.Said = "The test couldn't finish: " + ex.Message; }
        finally
        {
            vm.IsRunning = false;
            ShowRunning(vm, -1);
            foreach (var other in _all) other.Blocked = false;
            _running = false;
        }
    }

    void ShowDns(Dictionary<string, double?> byTool, string inUse, double? custom)
    {
        var slowest = byTool.Values.Max() ?? 0;
        var best = byTool.Where(x => x.Value != null).OrderBy(x => x.Value).Select(x => x.Key).FirstOrDefault();
        foreach (var (tool, ms) in byTool)
        {
            Dns(tool)?.Show(ms, slowest, tool == best);
            if (Dns(tool) is { } row) row.InUse = tool == inUse;
        }
        if (Dns("dns-speed") is { } test) test.Said = DnsSpeed.Verdict(byTool, inUse, custom);
    }

    /// <summary>After switching: the rows say which server is in use now. Before any test there is nothing to update.</summary>
    async Task ShowDnsInUseAsync()
    {
        if (!_all.Any(v => v.Tested)) return;
        var inUse = DnsSpeed.ToolInUse(await Task.Run(DnsSpeed.Now));
        foreach (var v in _all.Where(v => v.Tested)) v.InUse = v.Tool.Id == inUse;
        if (Dns("dns-speed") is { } test) test.Said = inUse == DnsSpeed.Custom ? null : $"You now use {(inUse == DnsSpeed.Automatic ? "your network's own DNS" : DnsSpeed.NameOf(inUse))}. Test again any time.";
    }

    /// <summary>Example results for the pictures; nothing is measured.</summary>
    internal void ShowDnsExample()
    {
        Deck.GoTo("DNS");
        ShowDns(new() { ["dns-cloudflare"] = 8, ["dns-google"] = 14, ["dns-quad9"] = null, [DnsSpeed.Automatic] = 23 }, DnsSpeed.Automatic, null);
    }
}
