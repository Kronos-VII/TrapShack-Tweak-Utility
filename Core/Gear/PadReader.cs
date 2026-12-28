using System.Runtime.InteropServices;

namespace TrapShack.Core.Gear;

public enum PadKind { Xbox, PlayStation, Other }

/// <summary>What a controller reports right now. Sticks run from -1 to 1 (up is positive), triggers from 0 to 1.</summary>
/// <param name="Buttons">The buttons held, by their place in <see cref="PadReader.ButtonsOf"/>.</param>
/// <param name="RightStick">False when this kind of controller doesn't say which figures are its right stick.</param>
public sealed record PadState(PadKind Kind, string Name, double LX, double LY, double RX, double RY, double LT, double RT, HashSet<int> Buttons, bool RightStick = true, bool Triggers = true);

/// <summary>How far a resting stick is from the middle, as a share of its full way. Null when the stick was moved meanwhile.</summary>
public readonly record struct Rest(double? Left, double? Right);

/// <summary>
/// Reads a controller about a hundred times a second, on a thread of its own: Xbox controllers and everything that acts like one
/// through XInput, others (PlayStation and older ones) through Windows' joystick functions. The only thing it ever sends is the
/// vibration test, and only when that is asked for.
/// </summary>
public sealed class PadReader : IDisposable
{
    static readonly string[] XboxButtons = { "A", "B", "X", "Y", "LB", "RB", "View", "Menu", "Left stick", "Right stick", "Up", "Down", "Left", "Right" };
    static readonly int[] XboxBits = { 0x1000, 0x2000, 0x4000, 0x8000, 0x100, 0x200, 0x20, 0x10, 0x40, 0x80, 1, 2, 4, 8 };
    static readonly string[] SonyButtons = { "Square", "Cross", "Circle", "Triangle", "L1", "R1", "L2", "R2", "Share", "Options", "L3", "R3", "PS", "Touchpad", "Up", "Down", "Left", "Right" };
    static readonly string[] OtherButtons = Enumerable.Range(1, 16).Select(i => i.ToString()).Concat(new[] { "Up", "Down", "Left", "Right" }).ToArray();

    public static string[] ButtonsOf(PadKind kind) => kind switch { PadKind.Xbox => XboxButtons, PadKind.PlayStation => SonyButtons, _ => OtherButtons };

    readonly Thread _thread;
    volatile bool _stop;
    volatile PadState? _state;
    readonly object _lock = new();
    List<PadState>? _samples;

    public PadState? State => _state;

    public PadReader()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "Controller test" };
        _thread.Start();
    }

    /// <summary>Watches the resting sticks for a while. Null when no controller answered.</summary>
    public async Task<Rest?> MeasureRestAsync(int ms = 2500)
    {
        lock (_lock) _samples = new();
        await Task.Delay(ms);
        List<PadState> s;
        lock (_lock) { s = _samples ?? new(); _samples = null; }
        if (s.Count < 20) return null;
        return new(RestOf(s.Select(p => (p.LX, p.LY)).ToList()), s[0].RightStick ? RestOf(s.Select(p => (p.RX, p.RY)).ToList()) : null);
    }

    /// <summary>The furthest a resting stick is from the middle, or null when it clearly moved while it was watched.</summary>
    public static double? RestOf(List<(double X, double Y)> at)
    {
        if (at.Count == 0 || at.Max(p => p.X) - at.Min(p => p.X) > 0.12 || at.Max(p => p.Y) - at.Min(p => p.Y) > 0.12) return null;
        return Math.Min(1, at.Max(p => Math.Sqrt(p.X * p.X + p.Y * p.Y)));
    }

    /// <summary>The deadzone that hides a drift, in percent: a little more than the stick is off.</summary>
    public static int DeadzoneFor(double rest) => (int)Math.Ceiling(rest * 100 + 2);

    volatile int _xbox = -1;   // which Xbox controller is being read, or -1
    int _shaking = -1;
    /// <summary>Only controllers that work like an Xbox one can be made to vibrate this way.</summary>
    public bool CanShake => _xbox >= 0;

    /// <summary>The strong left motor, then the light right one. False when the controller didn't take it. The motors are always stopped again.</summary>
    public async Task<bool> ShakeAsync(Action<string> now)
    {
        var pad = _xbox;
        if (pad < 0 || _shaking >= 0) return false;
        _shaking = pad;
        try
        {
            foreach (var (left, right, said) in new (ushort, ushort, string)[] { (50_000, 0, "Left motor: a deep, strong shake"), (0, 50_000, "Right motor: a light buzz") })
            {
                if (_stop || !Shake(pad, left, right)) return false;
                now(said);
                await Task.Delay(1200);
                Shake(pad, 0, 0);
                if (_stop) return false;
                await Task.Delay(400);
            }
            return true;
        }
        finally { Shake(pad, 0, 0); _shaking = -1; }
    }

    static bool Shake(int pad, ushort left, ushort right)
    {
        try { var v = new XINPUT_VIBRATION { Left = left, Right = right }; return XInputSetState(pad, ref v) == 0; }
        catch (Exception ex) { Log.Error("Vibration test: " + ex.Message); return false; }
    }

    void Run()
    {
        int x = -1, joy = -1;
        JOYCAPS caps = default;
        var looked = -10_000L;
        while (!_stop)
        {
            try
            {
                PadState? now = null;
                if (x >= 0) { now = ReadX(x); if (now == null) x = -1; }
                else if (joy >= 0)
                {
                    // Xbox controllers show up here as well, a moment before XInput knows them
                    if (Environment.TickCount64 - looked > 2000) { looked = Environment.TickCount64; now = FindX(out x); }
                    now ??= ReadJoy(joy, caps);
                    if (now == null || x >= 0) joy = -1;
                }
                // asking for controllers that aren't there is slow, so that only happens every two seconds
                if (now == null && Environment.TickCount64 - looked > 2000)
                {
                    looked = Environment.TickCount64;
                    now = FindX(out x);
                    if (now == null)
                    {
                        joyConfigChanged(0);   // otherwise Windows doesn't notice one that was plugged in later
                        for (var i = 0; i < Math.Min(16, joyGetNumDevs()) && now == null; i++)
                            if (joyGetDevCaps(new IntPtr(i), out caps, Marshal.SizeOf<JOYCAPS>()) == 0 && (now = ReadJoy(i, caps)) != null) joy = i;
                    }
                }
                _xbox = now != null ? x : -1;
                _state = now;
                if (now != null) lock (_lock) _samples?.Add(now);
            }
            catch (Exception ex) { Log.Error("Controller test: " + ex.Message); _state = null; _xbox = x = joy = -1; if (ex is DllNotFoundException or EntryPointNotFoundException) return; }
            Thread.Sleep(_state == null ? 200 : 8);
        }
    }

    static PadState? FindX(out int x)
    {
        for (x = 0; x < 4; x++) if (ReadX(x) is { } s) return s;
        x = -1;
        return null;
    }

    static double Stick(short v) => Math.Max(-1, v / 32767.0);

    static PadState? ReadX(int i)
    {
        if (XInputGetState(i, out var s) != 0) return null;
        var held = new HashSet<int>();
        for (var b = 0; b < XboxBits.Length; b++) if ((s.Buttons & XboxBits[b]) != 0) held.Add(b);
        return new(PadKind.Xbox, "Xbox controller", Stick(s.LX), Stick(s.LY), Stick(s.RX), Stick(s.RY), s.LT / 255.0, s.RT / 255.0, held);
    }

    static PadState? ReadJoy(int i, JOYCAPS caps)
    {
        var j = new JOYINFOEX { Size = Marshal.SizeOf<JOYINFOEX>(), Flags = 0xFF };   // everything it has
        if (joyGetPosEx(i, ref j) != 0) return null;
        static double Axis(uint v, uint min, uint max) => max <= min ? 0 : Math.Clamp((v - (double)min) / (max - (double)min) * 2 - 1, -1, 1);
        var kind = caps.Maker == 0x054C ? PadKind.PlayStation : PadKind.Other;
        var names = ButtonsOf(kind);
        var held = new HashSet<int>();
        for (var b = 0; b < names.Length - 4; b++) if ((j.Buttons & 1u << b) != 0) held.Add(b);
        if (j.Pov is >= 0 and < 36000)
        {
            var a = j.Pov / 100.0;
            var first = names.Length - 4;   // up, down, left, right
            if (a is >= 315 or <= 45) held.Add(first);
            if (a is >= 135 and <= 225) held.Add(first + 1);
            if (a is >= 225 and <= 315) held.Add(first + 2);
            if (a is >= 45 and <= 135) held.Add(first + 3);
        }
        // PlayStation controllers put their right stick on Z and R; for others that isn't certain
        return new(kind, kind == PadKind.PlayStation ? "PlayStation controller" : "Controller", Axis(j.X, caps.XMin, caps.XMax), -Axis(j.Y, caps.YMin, caps.YMax),
            Axis(j.Z, caps.ZMin, caps.ZMax), -Axis(j.R, caps.RMin, caps.RMax), 0, 0, held, kind == PadKind.PlayStation, false);
    }

    public void Dispose()
    {
        _stop = true;
        if (_shaking is >= 0 and var pad) Shake(pad, 0, 0);   // leaving the page ends the shaking at once
    }

    [StructLayout(LayoutKind.Sequential)] struct XINPUT_VIBRATION { public ushort Left, Right; }
    [DllImport("xinput1_4.dll")] static extern int XInputSetState(int user, ref XINPUT_VIBRATION vibration);

    [StructLayout(LayoutKind.Sequential)] struct XINPUT_STATE { public uint Packet; public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [DllImport("xinput1_4.dll")] static extern int XInputGetState(int user, out XINPUT_STATE state);

    [StructLayout(LayoutKind.Sequential)] struct JOYINFOEX { public int Size, Flags; public uint X, Y, Z, R, U, V, Buttons, ButtonNumber; public int Pov; public uint Reserved1, Reserved2; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct JOYCAPS
    {
        public ushort Maker, Product;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        public uint XMin, XMax, YMin, YMax, ZMin, ZMax, NumButtons, PeriodMin, PeriodMax, RMin, RMax, UMin, UMax, VMin, VMax, Caps, MaxAxes, NumAxes, MaxButtons;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string RegKey;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string OemVxD;
    }
    [DllImport("winmm.dll")] static extern int joyGetNumDevs();
    [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "joyGetDevCapsW")] static extern int joyGetDevCaps(IntPtr id, out JOYCAPS caps, int size);
    [DllImport("winmm.dll")] static extern int joyGetPosEx(int id, ref JOYINFOEX info);
    [DllImport("winmm.dll")] static extern int joyConfigChanged(int flags);
}
