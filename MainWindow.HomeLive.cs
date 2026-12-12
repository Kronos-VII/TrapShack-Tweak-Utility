using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using TrapShack.Core;

namespace TrapShack;

/// <summary>
/// Home's live readings: processor and graphics temperature and load, and memory in use. They come from the same
/// sensors as the Temperatures page and only update while Home is on screen (every 2 seconds), so nothing runs in
/// the background on other pages. Reading sensors never changes anything on the PC.
/// </summary>
public partial class MainWindow
{
    readonly DispatcherTimer _liveTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    bool _liveHooked;
    int _liveSkip;

    void HookHomeLive()
    {
        if (_liveHooked) return;
        _liveHooked = true;
        _liveTimer.Tick += async (_, _) => await LiveTickAsync();
        HomePanel.IsVisibleChanged += async (_, _) =>
        {
            if (HomePanel.IsVisible) { await LiveTickAsync(); _liveTimer.Start(); }
            else _liveTimer.Stop();
        };
        if (HomePanel.IsVisible) { _ = LiveTickAsync(); _liveTimer.Start(); }
    }

    async Task LiveTickAsync()
    {
        if (!HomePanel.IsVisible) { _liveTimer.Stop(); return; }
        if (WindowState == WindowState.Minimized) return;
        // while another window is in front (a game, say), the figures update every 10 seconds instead of every 2
        if (!IsActive && ++_liveSkip % 5 != 0) return;
        ShowRam(Sensors.Ram());   // Windows knows this at once; the temperatures follow as soon as the sensors are up
        var r = await MonitorPanel.ReadOnceAsync();
        if (!HomePanel.IsVisible) return;
        if (r == null)
        {
            if (MonitorPanel.SensorsFailed)
            {
                LiveCpuSub.Text = LiveGpuSub.Text = "Sensors unavailable";
            }
            return;
        }

        SensorReading? Find(string device, string kind) =>
            r.FirstOrDefault(x => x.Label == $"{device} {kind}")
            ?? (device == "GPU" ? r.FirstOrDefault(x => x.Label.StartsWith("GPU 1 ") && x.Label.EndsWith(" " + kind)) : null);

        ShowDevice("CPU", LiveCpuValue, LiveCpuUnit, LiveCpuSub, LiveCpuBar,
            "This processor did not report a temperature (it needs the optional PawnIO driver, see Temperatures).");
        ShowDevice("GPU", LiveGpuValue, LiveGpuUnit, LiveGpuSub, LiveGpuBar, "No temperature reported");

        void ShowRam(SensorReading? ram)
        {
            if (ram == null) return;
            LiveRamValue.Text = ram.Pct >= 0 ? $"{ram.Pct:0}" : "—";
            LiveRamUnit.Visibility = ram.Pct >= 0 ? Visibility.Visible : Visibility.Collapsed;
            LiveRamSub.Text = ram.Value;
            LiveRamBar.Value = Math.Clamp(ram.Pct / 100, 0, 1);
            Warn(LiveRamValue, ram.Hot);
        }

        void ShowDevice(string device, TextBlock value, TextBlock unit, TextBlock sub, System.Windows.Controls.ProgressBar bar, string noTemp)
        {
            var t = Find(device, "temperature");
            var load = Find(device, "load");
            // the temperature is the big figure; on a PC that doesn't report one, the load takes its place
            value.Text = t != null ? t.Value.Replace(" °C", "") : load != null ? load.Value.Replace(" %", "") : "—";
            unit.Text = t != null ? "°C" : "% load";
            unit.Visibility = t != null || load != null ? Visibility.Visible : Visibility.Collapsed;
            value.ToolTip = t == null ? noTemp : null;
            Warn(value, t?.Hot == true);
            sub.Text = t == null && load != null ? "" : load != null ? $"{load.Value.Replace(" %", "%")} load" : t == null ? "Not reported" : "";
            // the line fills with the temperature (100 °C is full); without one, with the load
            var fill = t != null && double.TryParse(value.Text, out var c) ? c : load?.Pct ?? 0;
            bar.Value = Math.Clamp(fill / 100, 0, 1);
        }

        void Warn(TextBlock tb, bool hot) => tb.SetResourceReference(TextBlock.ForegroundProperty, hot ? "AmberBrush" : "TextBrush");
    }
}
