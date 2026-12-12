using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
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
    bool _liveHooked, _homeAllDone;
    int _liveSkip;

    void HookHomeLive()
    {
        if (_liveHooked) return;
        _liveHooked = true;
        _liveTimer.Tick += async (_, _) => await LiveTickAsync();
        HomePanel.IsVisibleChanged += async (_, _) =>
        {
            if (HomePanel.IsVisible) { PaintHomeRingGlow(); await LiveTickAsync(); _liveTimer.Start(); }
            else _liveTimer.Stop();
        };
        if (HomePanel.IsVisible) { _ = LiveTickAsync(); _liveTimer.Start(); }
    }

    /// <summary>The ring's soft glow matches its arc: green when everything is on, the accent otherwise.</summary>
    void PaintHomeRingGlow()
    {
        if (HomeRing.Effect is not DropShadowEffect fx) return;
        if (fx.IsFrozen) { fx = fx.Clone(); HomeRing.Effect = fx; }
        fx.Color = _homeAllDone ? ThemeGreen : Ui.AccentTheme.Current;
    }

    /// <summary>The theme's own green (it differs between dark and light).</summary>
    Color ThemeGreen => (TryFindResource("GreenBrush") as SolidColorBrush)?.Color ?? Colors.Green;

    async Task LiveTickAsync()
    {
        if (!HomePanel.IsVisible) { _liveTimer.Stop(); return; }
        if (WindowState == WindowState.Minimized) return;
        // while another window is in front (a game, say), the figures update every 10 seconds instead of every 2
        if (!IsActive && ++_liveSkip % 5 != 0) return;
        if (_monitorPage == null) return;   // the sensors start a few seconds after the window
        var r = await _monitorPage.ReadOnceAsync();
        if (!HomePanel.IsVisible) return;
        if (r == null)
        {
            if (_monitorPage.SensorsFailed)
            {
                _liveTimer.Stop();
                LiveCpuSub.Text = LiveGpuSub.Text = "Sensors unavailable on this PC";
            }
            return;
        }

        SensorReading? Find(string device, string kind) =>
            r.FirstOrDefault(x => x.Label == $"{device} {kind}")
            ?? (device == "GPU" ? r.FirstOrDefault(x => x.Label.StartsWith("GPU 1 ") && x.Label.EndsWith(" " + kind)) : null);

        ShowDevice("CPU", LiveCpuValue, LiveCpuSub, LiveCpuBar,
            "This processor did not report a temperature (it needs the optional PawnIO driver, see Temperatures).");
        ShowDevice("GPU", LiveGpuValue, LiveGpuSub, LiveGpuBar, "No temperature reported");

        var ram = r.FirstOrDefault(x => x.Label == "RAM used");
        if (ram != null)
        {
            LiveRamValue.Text = ram.Pct >= 0 ? $"{ram.Pct:0}%" : "–";
            LiveRamSub.Text = ram.Value + " in use";
            LiveRamBar.Value = Math.Clamp(ram.Pct / 100, 0, 1);
            Warn(LiveRamValue, ram.Hot);
        }

        void ShowDevice(string device, TextBlock value, TextBlock sub, ProgressBar bar, string noTemp)
        {
            var t = Find(device, "temperature");
            var load = Find(device, "load");
            value.Text = t != null ? t.Value.Replace(" °C", "°C") : "–";
            value.ToolTip = t == null ? noTemp : null;
            Warn(value, t?.Hot == true);
            sub.Text = load != null ? $"Load {load.Value.Replace(" %", "%")}" : t == null ? "No temperature reported" : "";
            bar.Value = load?.Pct >= 0 ? Math.Clamp(load.Pct / 100, 0, 1) : 0;
        }

        void Warn(TextBlock tb, bool hot) => tb.SetResourceReference(TextBlock.ForegroundProperty, hot ? "AmberBrush" : "TextBrush");
    }
}
