using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace TrapShack.Core.Gear;

/// <summary>A mouse button going down or up. <paramref name="Bounced"/>: it went down again faster than a finger can.</summary>
public readonly record struct MousePress(int Button, bool Down, bool Bounced);

/// <summary>
/// Counts how often the mouse reports, straight from Windows' raw input. A window's own mouse messages are bundled together,
/// so they can't show it. It runs on a thread of its own, because an 8000 Hz mouse sends more than a page can take in.
/// Only the time and the button of a report are looked at, and only while the test is open.
/// </summary>
public sealed class MouseMeter : IDisposable
{
    /// <summary>A button that comes back within this time bounced: the quickest fingers need more than twice as long.</summary>
    public const double BounceMs = 25;
    static readonly double Tick = 1000.0 / Stopwatch.Frequency;

    readonly Thread _thread;
    readonly WndProc _proc;   // kept here, so it isn't cleaned up while Windows still calls it
    readonly ManualResetEventSlim _ready = new();
    readonly object _lock = new();
    readonly Dictionary<IntPtr, Queue<long>> _moves = new();
    readonly long[] _up = new long[6];
    IntPtr _window;
    volatile bool _over;

    public ConcurrentQueue<MousePress> Presses { get; } = new();
    /// <summary>Buttons only count while the pointer is over the test area.</summary>
    public bool Over { get => _over; set => _over = value; }
    /// <summary>Reports only count while the app is in front.</summary>
    public volatile bool Active = true;
    public int Wheel;
    int _turned;
    /// <summary>Which way the wheel turned since this was last asked: 1 up, -1 down, 0 not at all.</summary>
    public int Turned() => Interlocked.Exchange(ref _turned, 0);

    public MouseMeter()
    {
        _proc = OnMessage;
        _thread = new Thread(Run) { IsBackground = true, Name = "Mouse test", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    /// <summary>Reports per second over the last quarter second, from the mouse that moves most; 0 while it rests.</summary>
    public double Rate()
    {
        var now = Stopwatch.GetTimestamp();
        lock (_lock)
        {
            var best = 0.0;
            foreach (var q in _moves.Values)
            {
                while (q.Count > 0 && (now - q.Peek()) * Tick > 250) q.Dequeue();
                best = Math.Max(best, RateOf(q.Select(t => t * Tick).ToList(), now * Tick));
            }
            return best;
        }
    }

    /// <summary>From the times of the reports, in ms. Too few of them, or a pause, says nothing about the mouse.</summary>
    public static double RateOf(List<double> at, double now)
    {
        if (at.Count < 12 || now - at[^1] > 60) return 0;
        // only the unbroken movement up to now counts
        var from = at.Count - 1;
        while (from > 0 && at[from] - at[from - 1] < 30) from--;
        var span = at[^1] - at[from];
        return at.Count - from < 12 || span < 80 ? 0 : (at.Count - 1 - from) * 1000 / span;
    }

    static readonly int[] Steps = { 125, 250, 500, 1000, 2000, 4000, 8000 };

    /// <summary>The rate a mouse is set to, from what was measured: the nearest step, or 0 when it isn't near one.</summary>
    public static int StepOf(double rate) => Steps.FirstOrDefault(s => Math.Abs(rate - s) <= s * 0.12);

    /// <summary>The rate the mouse reaches when it is moved properly: high, but not a single lucky reading.</summary>
    public static double Typical(List<double> rates)
    {
        if (rates.Count == 0) return 0;
        var sorted = rates.OrderBy(r => r).ToList();
        return sorted[(int)Math.Floor((sorted.Count - 1) * 0.85)];
    }

    void Run()
    {
        var name = "TrapShackMouseTest" + Environment.TickCount64;
        var cls = new WNDCLASS { lpfnWndProc = _proc, hInstance = GetModuleHandle(null), lpszClassName = name };
        try
        {
            if (RegisterClass(ref cls) == 0) return;
            _window = CreateWindowEx(0, name, "", 0, 0, 0, 0, 0, new IntPtr(-3), IntPtr.Zero, cls.hInstance, IntPtr.Zero);   // -3: a window that never shows
            if (_window == IntPtr.Zero || !Listen(0x100, _window)) return;   // 0x100: this hidden window is never the one in front
        }
        finally { _ready.Set(); }
        while (GetMessage(out var m, IntPtr.Zero, 0, 0) > 0) DispatchMessage(ref m);
        UnregisterClass(name, cls.hInstance);
    }

    static bool Listen(int flags, IntPtr window) => RegisterRawInputDevices(new[] { new RAWINPUTDEVICE { Page = 1, Usage = 2, Flags = flags, Target = window } }, 1, Marshal.SizeOf<RAWINPUTDEVICE>());

    readonly byte[] _data = new byte[128];

    IntPtr OnMessage(IntPtr w, uint msg, IntPtr wp, IntPtr lp)
    {
        if (msg == 0x00FF && Active) Read(lp);            // WM_INPUT
        if (msg == 0x0010) { Listen(1, IntPtr.Zero); DestroyWindow(w); return IntPtr.Zero; }   // WM_CLOSE: stop listening first
        if (msg == 0x0002) PostQuitMessage(0);            // WM_DESTROY
        return DefWindowProc(w, msg, wp, lp);
    }

    void Read(IntPtr input)
    {
        var now = Stopwatch.GetTimestamp();
        var head = 8 + 2 * IntPtr.Size;
        var size = _data.Length;
        if (GetRawInputData(input, 0x10000003, _data, ref size, head) is var got && (got < head + 20 || BitConverter.ToInt32(_data, 0) != 0)) return;   // type 0 is a mouse
        if (BitConverter.ToInt32(_data, head + 12) != 0 || BitConverter.ToInt32(_data, head + 16) != 0)
        {
            var device = new IntPtr(BitConverter.ToInt64(_data, 8));
            lock (_lock)
            {
                if (!_moves.TryGetValue(device, out var q)) _moves[device] = q = new();
                q.Enqueue(now);
                if (q.Count > 6000) q.Dequeue();
            }
        }
        int what = BitConverter.ToUInt16(_data, head + 4);
        if (what == 0 || !_over) return;
        for (var b = 0; b < 5; b++)
        {
            if ((what & 1 << b * 2) != 0)
            {
                Presses.Enqueue(new(b, true, Bounced(_up[b] == 0 ? -1 : (now - _up[b]) * Tick)));
            }
            if ((what & 2 << b * 2) != 0) { _up[b] = now; Presses.Enqueue(new(b, false, false)); }
        }
        if ((what & 0x0400) != 0) { Interlocked.Increment(ref Wheel); Interlocked.Exchange(ref _turned, Math.Sign(BitConverter.ToInt16(_data, head + 6))); }
    }

    /// <param name="sinceUp">Ms since the button was let go; below 0: it wasn't pressed before.</param>
    public static bool Bounced(double sinceUp) => sinceUp is >= 0 and < BounceMs;

    public void Dispose()
    {
        _ready.Wait(1000);
        if (_window != IntPtr.Zero) PostMessage(_window, 0x0010, IntPtr.Zero, IntPtr.Zero);
        _window = IntPtr.Zero;
        _thread.Join(500);   // it stops listening before a new test can start, or it would switch that one off
    }

    delegate IntPtr WndProc(IntPtr w, uint msg, IntPtr wp, IntPtr lp);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WNDCLASS { public uint style; public WndProc lpfnWndProc; public int cbClsExtra, cbWndExtra; public IntPtr hInstance, hIcon, hCursor, hbrBackground; public string? lpszMenuName; public string lpszClassName; }
    [StructLayout(LayoutKind.Sequential)] struct RAWINPUTDEVICE { public ushort Page, Usage; public int Flags; public IntPtr Target; }
    [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClass(ref WNDCLASS c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool UnregisterClass(string name, IntPtr instance);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr w);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProc(IntPtr w, uint msg, IntPtr wp, IntPtr lp);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetMessage(out MSG m, IntPtr w, uint min, uint max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DispatchMessage(ref MSG m);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool PostMessage(IntPtr w, uint msg, IntPtr wp, IntPtr lp);
    [DllImport("user32.dll")] static extern void PostQuitMessage(int code);
    [DllImport("user32.dll")] static extern bool RegisterRawInputDevices([In] RAWINPUTDEVICE[] d, int n, int size);
    [DllImport("user32.dll")] static extern int GetRawInputData(IntPtr input, uint what, [Out] byte[] data, ref int size, int head);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string? name);
}
