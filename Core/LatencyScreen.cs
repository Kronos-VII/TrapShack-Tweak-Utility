using System.Runtime.InteropServices;

namespace TrapShack.Core;

/// <summary>Screens: the highest refresh rate each one reports at the resolution in use.</summary>
public sealed class ScreenRefresh : DeviceSwitch
{
    const int Current = -1, Attached = 1, Primary = 4, Mirroring = 8, Interlaced = 2;
    const int FieldsSizeDepthRate = 0x40000 | 0x80000 | 0x100000 | 0x400000;
    const uint Test = 2, UpdateRegistry = 1;

    sealed record Screen(string Device, string Monitor, DEVMODE Mode, int Highest, bool OnCard);

    /// <summary>Screens worth showing: faster than an ordinary 60 Hz one, or running below what they can do.</summary>
    static List<Screen> Screens(bool all = false)
    {
        var list = new List<Screen>();
        for (uint i = 0; ; i++)
        {
            var card = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            if (!EnumDisplayDevices(null, i, ref card, 0)) break;
            if ((card.StateFlags & Attached) == 0 || (card.StateFlags & Mirroring) != 0) continue;
            var mode = NewMode();
            if (!EnumDisplaySettings(card.DeviceName, Current, ref mode) || mode.dmDisplayFrequency <= 1) continue;
            var highest = mode.dmDisplayFrequency;
            var m = NewMode();
            for (var n = 0; EnumDisplaySettings(card.DeviceName, n, ref m); n++)   // only modes the screen itself reports
                if (m.dmPelsWidth == mode.dmPelsWidth && m.dmPelsHeight == mode.dmPelsHeight && m.dmBitsPerPel == mode.dmBitsPerPel && (m.dmDisplayFlags & Interlaced) == 0)
                    highest = Math.Max(highest, m.dmDisplayFrequency);
            var monitor = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            var id = EnumDisplayDevices(card.DeviceName, 0, ref monitor, 1) && monitor.DeviceID.Length > 0 ? monitor.DeviceID : card.DeviceName;
            if (all || highest > 61 || Below(mode.dmDisplayFrequency, highest)) list.Add(new(card.DeviceName, id, mode, highest, card.DeviceID.StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase)));
        }
        return list;
    }

    /// <summary>For PC Health: every real screen, now and at its best. Made-up screens of remote and streaming apps aren't on a graphics card.</summary>
    internal static List<FullSpeed.Rate> Rates() => Screens(all: true).Where(s => s.OnCard).GroupBy(s => s.Monitor).Select(g => g.First())
        .Select(s => new FullSpeed.Rate(s.Monitor, s.Mode.dmPelsWidth, s.Mode.dmPelsHeight, s.Mode.dmDisplayFrequency, s.Highest)).ToList();

    /// <summary>For System info: every screen that is on, the main one first.</summary>
    internal static List<ScreenNow> Now()
    {
        var list = new List<ScreenNow>();
        var names = ScreenNames.Read();
        for (uint i = 0; ; i++)
        {
            var card = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            if (!EnumDisplayDevices(null, i, ref card, 0)) break;
            if ((card.StateFlags & Attached) == 0 || (card.StateFlags & Mirroring) != 0) continue;
            var mode = NewMode();
            if (!EnumDisplaySettings(card.DeviceName, Current, ref mode)) continue;
            var before = list.Count;
            for (uint n = 0; ; n++)   // two screens showing the same picture hang on one output
            {
                var m = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
                if (!EnumDisplayDevices(card.DeviceName, n, ref m, 1)) break;
                if ((m.StateFlags & Attached) == 0) continue;
                Add(names.GetValueOrDefault(m.DeviceID) ?? (m.DeviceString.StartsWith("Generic", StringComparison.OrdinalIgnoreCase) ? "" : m.DeviceString));
            }
            if (list.Count == before) Add("");
            void Add(string name) => list.Add(new(name, mode.dmPelsWidth, mode.dmPelsHeight, mode.dmDisplayFrequency, (card.StateFlags & Primary) != 0));
        }
        return list.OrderByDescending(s => s.Main).ToList();
    }

    /// <summary>The screens' own names by the output they hang on ("\\.\DISPLAY1").</summary>
    internal static Dictionary<string, string> Names()
    {
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var names = ScreenNames.Read();
        for (uint i = 0; ; i++)
        {
            var card = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            if (!EnumDisplayDevices(null, i, ref card, 0)) return found;
            if ((card.StateFlags & Attached) == 0) continue;
            var here = new List<string>();
            for (uint n = 0; ; n++)
            {
                var m = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
                if (!EnumDisplayDevices(card.DeviceName, n, ref m, 1)) break;
                if ((m.StateFlags & Attached) != 0 && names.TryGetValue(m.DeviceID, out var name)) here.Add(name);
            }
            if (here.Count > 0) found[card.DeviceName] = string.Join(" and ", here.Distinct());
        }
    }

    /// <summary>59 and 60 (or 143 and 144) are the same rate, rounded.</summary>
    static bool Below(int now, int highest) => now < highest - 1;

    Dictionary<string, int> _highest = new();

    public override Dictionary<string, int> Read()
    {
        var s = Screens().GroupBy(x => x.Monitor).Select(g => g.First()).ToList();
        _highest = s.ToDictionary(x => x.Monitor, x => x.Highest);
        return s.ToDictionary(x => x.Monitor, x => x.Mode.dmDisplayFrequency);
    }

    public override bool Wanted(string device, int value) => !_highest.TryGetValue(device, out var top) || !Below(value, top);

    public override void SwitchOn()
    {
        foreach (var s in Screens().Where(s => Below(s.Mode.dmDisplayFrequency, s.Highest))) Set(s, s.Highest);
    }

    public override void PutBack(Dictionary<string, int>? original)
    {
        if (original == null) throw new TweakException("Windows has no standard refresh rate to go back to. Choose one in Settings > System > Display > Advanced display.");
        foreach (var s in Screens())   // a screen that isn't plugged in any more has nothing to put back
            if (original.TryGetValue(s.Monitor, out var hz) && hz != s.Mode.dmDisplayFrequency) Set(s, hz);
    }

    static void Set(Screen s, int hz)
    {
        var mode = s.Mode;
        mode.dmDisplayFrequency = hz;
        mode.dmFields = FieldsSizeDepthRate;
        var result = ChangeDisplaySettingsEx(s.Device, ref mode, IntPtr.Zero, Test, IntPtr.Zero);   // asked first, changed only when accepted
        if (result == 0) result = ChangeDisplaySettingsEx(s.Device, ref mode, IntPtr.Zero, UpdateRegistry, IntPtr.Zero);
        if (result != 0) throw new TweakException($"The screen didn't accept {hz} Hz, so it was left as it was.");
        Log.Info($"Screen set from {s.Mode.dmDisplayFrequency} to {hz} Hz");
    }

    /// <summary>For the hardware check: would Windows accept the highest rate? Changes nothing.</summary>
    internal static IEnumerable<string> Probe()
    {
        foreach (var s in Screens())
        {
            var mode = s.Mode; mode.dmDisplayFrequency = s.Highest; mode.dmFields = FieldsSizeDepthRate;
            yield return $"{s.Mode.dmPelsWidth}x{s.Mode.dmPelsHeight} at {s.Mode.dmDisplayFrequency} Hz, highest {s.Highest} Hz, accepted: {ChangeDisplaySettingsEx(s.Device, ref mode, IntPtr.Zero, Test, IntPtr.Zero) == 0}";
        }
    }

    static DEVMODE NewMode() => new() { dmSize = (short)Marshal.SizeOf<DEVMODE>(), dmDeviceName = "", dmFormName = "" };

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string? device, uint index, ref DISPLAY_DEVICE info, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string device, ref DEVMODE mode, IntPtr window, uint flags, IntPtr param);
}
