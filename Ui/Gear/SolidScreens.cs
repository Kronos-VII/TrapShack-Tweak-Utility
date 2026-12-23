using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using TrapShack.Core.Gear;

namespace TrapShack.Ui.Gear;

/// <summary>
/// Fills one screen with plain colours, one after another, so a dead or stuck pixel stands out. The colours are the test itself,
/// so they are the only ones in the app that don't follow the theme. A click or a key goes on, Esc closes.
/// </summary>
public sealed class SolidScreens : Window
{
    static readonly Color[] Plain = { Colors.Black, Colors.White, Color.FromRgb(255, 0, 0), Color.FromRgb(0, 255, 0), Color.FromRgb(0, 0, 255), Color.FromRgb(128, 128, 128) };
    readonly TextBlock _hint = new()
    {
        Text = "Look for a dot that doesn't match. Click for the next colour, Esc to close.", FontSize = 18, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(20, 0, 20, 60), TextWrapping = TextWrapping.Wrap,
    };
    readonly DispatcherTimer _hide = new() { Interval = TimeSpan.FromSeconds(4) };
    readonly ScreenMeter.RECT _area;
    int _at;

    public SolidScreens(ScreenMeter.RECT area)
    {
        _area = area;
        Title = "Dead pixel test";
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; Cursor = Cursors.None;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Content = new Grid { Children = { _hint } };
        Background = new SolidColorBrush(Plain[0]);
        _hide.Tick += (_, _) => { _hide.Stop(); _hint.Visibility = Visibility.Collapsed; };
        SourceInitialized += (_, _) => Fill();
        Loaded += (_, _) => { Fill(); _hide.Start(); if (ShowActivated) { Activate(); Focus(); } };
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Fill);   // Windows resizes it when it lands on a screen with another scale
        Deactivated += (_, _) => { if (IsLoaded && !_closing) Close(); };   // never stays on top of something you switched to
        Closing += (_, _) => { _closing = true; _hide.Stop(); };
        MouseLeftButtonUp += (_, _) => Next(1);
        MouseRightButtonUp += (_, _) => Close();
        KeyDown += (_, e) => { e.Handled = true; if (e.Key == Key.Escape) Close(); else Next(e.Key is Key.Left or Key.Back ? -1 : 1); };
    }

    bool _closing;

    /// <summary>Covers the screen exactly, in the screen's own pixels.</summary>
    void Fill() { if (!_closing) SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero, _area.Left, _area.Top, _area.Right - _area.Left, _area.Bottom - _area.Top, 0x14); }

    void Next(int step)
    {
        if (_at + step < 0) return;
        _at += step;
        if (_at >= Plain.Length) { Close(); return; }
        _hint.Visibility = Visibility.Collapsed;
        Background = new SolidColorBrush(Plain[_at]);
    }

    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr w, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
