using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace TrapShack.Ui;

/// <summary>
/// While something is being changed or installed, an idle PC doesn't fall asleep, and signing out or shutting down first
/// shows on Windows' own screen that TrapShack is still working. "Shut down anyway" there, and choosing Sleep, keep working.
/// </summary>
public sealed class KeepGoing
{
    const int WM_QUERYENDSESSION = 0x0011;

    readonly Func<bool> _awake;
    readonly Func<string?> _wait;
    readonly Action _leaving;
    IntPtr _window;
    bool _told;

    /// <param name="awake">True while the PC shouldn't fall asleep by itself.</param>
    /// <param name="wait">Why Windows should wait before signing out, or null when it can go ahead.</param>
    /// <param name="leaving">Windows is signing out and nothing holds it back.</param>
    public KeepGoing(Window window, Func<bool> awake, Func<string?> wait, Action leaving)
    {
        _awake = awake; _wait = wait; _leaving = leaving;
        // Windows asks every window; WPF has a hidden one of its own that would close the whole app
        SessionEndingCancelEventHandler asked = (_, e) => { if (_wait() != null) e.Cancel = true; };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        timer.Tick += (_, _) => Look();
        window.SourceInitialized += (_, _) =>
        {
            _window = new WindowInteropHelper(window).Handle;
            HwndSource.FromHwnd(_window)?.AddHook(Hook);
            if (Application.Current is { } app) app.SessionEnding += asked;
            timer.Start();
        };
        window.Closed += (_, _) => { timer.Stop(); if (Application.Current is { } app) app.SessionEnding -= asked; };
    }

    void Look()
    {
        if (_awake()) SetThreadExecutionState(1);   // 1 = the PC is in use: starts Windows' idle clock again, nothing to switch back later
        if (_told && _wait() == null) { ShutdownBlockReasonDestroy(_window); _told = false; }
    }

    IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WM_QUERYENDSESSION) return IntPtr.Zero;
        if (_wait() is not { } why) { _leaving(); return IntPtr.Zero; }
        _told = ShutdownBlockReasonCreate(hwnd, why);
        handled = true;
        return IntPtr.Zero;   // "not yet"
    }

    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint state);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool ShutdownBlockReasonCreate(IntPtr window, string reason);
    [DllImport("user32.dll")] static extern bool ShutdownBlockReasonDestroy(IntPtr window);
}
