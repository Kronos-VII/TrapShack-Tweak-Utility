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

    async Task LiveTickAsync()
    {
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
