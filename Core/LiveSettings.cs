using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace TrapShack.Core;

/// <summary>
/// Makes a change count straight away. Windows reads many personal settings only when you sign in, so writing the value
/// alone does nothing until then. After settings were switched on or off, this hands Windows the values as they now are,
/// through the calls Microsoft documents for them, and tells open windows that something changed. It never writes a
/// setting itself: what is saved stays exactly what the switch (or its undo) put there.
/// </summary>
public static class LiveSettings
{
    const string Desktop = @"control panel\desktop", Metrics = Desktop + @"\windowmetrics", Mouse = @"control panel\mouse",
        Keyboard = @"control panel\keyboard", Access = @"control panel\accessibility\", Taskbar = @"software\microsoft\windows\currentversion\explorer\stuckrects3";

    /// <summary>One thing Windows can be told: which saved values it belongs to, how to tell it, and what Windows uses now.</summary>
    internal sealed record Live(string Name, Func<string, string, bool> Covers, Action Tell, Func<string> InUse, Func<string> Saved);

    static readonly object Gate = new();

    // ---- the saved values, with Windows' own default for one that isn't there
    static string? Text(string path, string name) => RegUtil.ReadString(RegistryHive.CurrentUser, path, name);

    static int Number(string path, string name, int normal) =>
        int.TryParse(Text(path, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : normal;

    static Func<string, string, bool> Is(string path, params string[] names) =>
        (p, n) => p == path && names.Contains(n, StringComparer.OrdinalIgnoreCase);

    static Live Value(string name, string path, string value, int normal, uint get, Action<int> tell) => new(name, Is(path, value),
        () => tell(Number(path, value, normal)), () => Get(get).ToString(CultureInfo.InvariantCulture), () => Number(path, value, normal).ToString(CultureInfo.InvariantCulture));

    /// <summary>A visual effect kept as one bit of UserPreferencesMask. Windows numbers their calls in the same order as the bits.</summary>
    static Live Effect(string name, int bit)
    {
        uint get = 0x1000u + (uint)bit * 2;
        bool? Now() => RegUtil.Read(RegistryHive.CurrentUser, Desktop, "UserPreferencesMask") is byte[] b && b.Length > bit / 8 ? (b[bit / 8] & (1 << (bit % 8))) != 0 : null;
        return new(name, Is(Desktop, "UserPreferencesMask"), () => { if (Now() is bool on) Set(get + 1, 0, on ? 1 : 0); },
            () => (Get(get) != 0).ToString(), () => Now()?.ToString() ?? "");
    }

    /// <summary>A keyboard shortcut for an accessibility feature. Only its options are handed over, never whether the feature itself is on.</summary>
    static Live Shortcut(string name, string key, uint get, int size, int options, int normal) => new(name, Is(Access + key, "Flags"),
        () => Flags(get, size, now => (now & ~options) | (Number(Access + key, "Flags", normal) & options)),
        () => (Flags(get, size, null) & options).ToString(CultureInfo.InvariantCulture),
        () => (Number(Access + key, "Flags", normal) & options).ToString(CultureInfo.InvariantCulture));

    internal static readonly IReadOnlyList<Live> All = new Live[]
    {
        new("Mouse acceleration", Is(Mouse, "MouseSpeed", "MouseThreshold1", "MouseThreshold2"),
            () => SystemParametersInfo(0x0004, 0, MouseSaved(), 0),
            () => { var v = new int[3]; SystemParametersInfo(0x0003, 0, v, 0); return string.Join(",", v); }, () => string.Join(",", MouseSaved())),
        new("Hover time", Is(Mouse, "MouseHoverTime"), () => Set(0x0067, (uint)HoverSaved(), 0), () => Get(0x0066).ToString(CultureInfo.InvariantCulture), () => HoverSaved().ToString(CultureInfo.InvariantCulture)),
        Value("Menu delay", Desktop, "MenuShowDelay", 400, 0x006A, v => Set(0x006B, (uint)Math.Max(0, v), 0)),
        Value("Window snapping", Desktop, "WindowArrangementActive", 1, 0x0082, v => Set(0x0083, v == 0 ? 0u : 1u, v == 0 ? 0 : 1)),
        Value("Contents while dragging", Desktop, "DragFullWindows", 1, 0x0026, v => Set(0x0025, v == 0 ? 0u : 1u, 0)),
        Value("Keyboard delay", Keyboard, "KeyboardDelay", 1, 0x0016, v => Set(0x0017, (uint)Math.Clamp(v, 0, 3), 0)),
        new("Smooth text", Is(Desktop, "FontSmoothing"), () => Set(0x004B, Number(Desktop, "FontSmoothing", 2) == 0 ? 0u : 1u, 0),
            () => (Get(0x004A) != 0).ToString(), () => (Number(Desktop, "FontSmoothing", 2) != 0).ToString()),
        new("Minimise and maximise", Is(Metrics, "MinAnimate"), () => Animation(Number(Metrics, "MinAnimate", 1) != 0),
            () => Animation(null).ToString(), () => (Number(Metrics, "MinAnimate", 1) != 0).ToString()),
        Effect("Menu animation", 1), Effect("Drop-down lists", 2), Effect("List scrolling", 3), Effect("Menu item fade", 10),
        Effect("Tooltips", 11), Effect("Pointer shadow", 13), Effect("Window shadows", 18), Effect("Animations inside windows", 33),
        new("Hiding the taskbar", Is(Taskbar, "Settings"), () => { if (HideSaved() is bool hide) Bar(10, (Bar(4, 0) & ~1) | (hide ? 1 : 0)); },
            () => ((Bar(4, 0) & 1) != 0).ToString(), () => HideSaved()?.ToString() ?? ""),
        Shortcut("Sticky Keys shortcut", "stickykeys", 0x003A, 8, 0x7E, 510),
        Shortcut("Toggle Keys shortcut", "togglekeys", 0x0034, 8, 0x3E, 62),
        Shortcut("Mouse Keys shortcut", "mousekeys", 0x0036, 28, 0x3E, 62),
        Shortcut("Filter Keys shortcut", "keyboard response", 0x0032, 24, 0x7E, 126),
    };

    /// <summary>10 ms is the shortest Windows takes.</summary>
    static int HoverSaved() => Math.Max(10, Number(Mouse, "MouseHoverTime", 400));

    static bool? HideSaved() => RegUtil.Read(RegistryHive.CurrentUser, Taskbar, "Settings") is byte[] b && b.Length > 8 ? (b[8] & 1) != 0 : null;

    /// <summary>Asks the taskbar how it behaves (4) or tells it (10).</summary>
    static int Bar(uint what, int how)
    {
        var data = new APPBARDATA { Size = Marshal.SizeOf<APPBARDATA>(), Param = how };
        return (int)SHAppBarMessage(what, ref data);
    }

    static int[] MouseSaved() => new[] { Number(Mouse, "MouseThreshold1", 6), Number(Mouse, "MouseThreshold2", 10), Number(Mouse, "MouseSpeed", 1) };

    /// <summary>The registry values a setting changes, as (hive, key, value name).</summary>
    static IEnumerable<(RegistryHive Hive, string Path, string Name)> Values(Tweak t) => t.Actions.SelectMany(a => a switch
    {
        RegistryAction r => new[] { (r.Hive, r.Path, r.ValueName) },
        RegistryBitAction r => new[] { (r.Hive, r.Path, r.ValueName) },
        RegistryDeleteAction r => new[] { (r.Hive, r.Path, r.ValueName) },
        RegistryKeyAction r => new[] { (r.Hive, r.Path, "") },
        _ => Array.Empty<(RegistryHive, string, string)>(),
    });

    /// <summary>What has to be said after these settings changed: the values to hand over, and the words to call out.</summary>
    internal static (List<Live> Tell, List<string> Say) Plan(IEnumerable<Tweak> changed)
    {
        var tell = new List<Live>();
        var say = new List<string>();
        foreach (var (hive, path, name) in changed.SelectMany(Values).Distinct())
        {
            var p = path.ToLowerInvariant();
            if (hive == RegistryHive.CurrentUser) tell.AddRange(All.Where(l => l.Covers(p, name) && !tell.Contains(l)));
            if (p.Contains(@"\policies\")) Add("Policy");
            else if (p.EndsWith(@"\themes\personalize") || p.EndsWith(@"\windows\dwm")) Add("ImmersiveColorSet");
            else if (p.Contains(@"\currentversion\explorer") || p.Contains(@"\currentversion\search")) { Add("ShellState"); Add("TraySettings"); }   // open folders read their options again; the taskbar
        }
        return (tell, say);

        void Add(string word) { if (!say.Contains(word)) say.Add(word); }
    }

    /// <summary>Tells Windows about the settings that were just switched. Blocking (a moment): call it off the UI thread.</summary>
    public static void Tell(IEnumerable<Tweak> changed)
    {
        if (RegUtil.DryRunRoot != null) return;
        try
        {
            var (tell, say) = Plan(changed);
            if (tell.Count + say.Count == 0) return;
            // with another account's rights these values belong to that account, not to the desktop on the screen
            if (Privileges.OtherSignedInUser() != null) return;
            lock (Gate)   // one at a time, so what is handed over last is what is saved now
            {
                foreach (var l in tell)
                    try { l.Tell(); } catch (Exception ex) { Log.Error($"Telling Windows about {l.Name}: {ex.Message}"); }
                if (tell.Any(l => l.Name == "Animations inside windows")) Call(0x1043, null);
                foreach (var word in say) Call(0, word);
            }
        }
        catch (Exception ex) { Log.Error("Telling Windows about a change: " + ex.Message); }
    }

    /// <summary>To every open window: a setting changed. One that doesn't answer is passed over.</summary>
    static void Call(uint what, string? word) => SendMessageTimeout(new IntPtr(0xFFFF), 0x001A, new IntPtr(what), word, 0x0002 /* skip hung windows */, 300, out _);

    static int Get(uint what)
    {
        var v = 0;
        return SystemParametersInfo(what, 0, ref v, 0) ? v : -1;
    }

    static void Set(uint what, uint number, int value)
    {
        if (!SystemParametersInfo(what, number, new IntPtr(value), 0)) Log.Error($"Windows didn't take setting 0x{what:X} (error {Marshal.GetLastWin32Error()})");
    }

    static bool Animation(bool? on)
    {
        var info = new[] { 8, 0 };   // the size, then the value
        if (on is not bool to) { SystemParametersInfo(0x0048, 8, info, 0); return info[1] != 0; }
        info[1] = to ? 1 : 0;
        SystemParametersInfo(0x0049, 8, info, 0);
        return to;
    }

    /// <summary>The options of an accessibility feature: reads them as Windows has them, and hands back the changed ones with everything else untouched.</summary>
    static int Flags(uint get, int size, Func<int, int>? change)
    {
        var data = new int[size / 4];
        data[0] = size;
        if (!SystemParametersInfo(get, (uint)size, data, 0)) return -1;
        if (change == null) return data[1];
        var to = change(data[1]);
        if (to != data[1]) { data[1] = to; SystemParametersInfo(get + 1, (uint)size, data, 0); }
        return to;
    }

    [DllImport("user32.dll", SetLastError = true, EntryPoint = "SystemParametersInfoW")] static extern bool SystemParametersInfo(uint what, uint number, IntPtr value, uint save);
    [DllImport("user32.dll", SetLastError = true, EntryPoint = "SystemParametersInfoW")] static extern bool SystemParametersInfo(uint what, uint number, ref int value, uint save);
    [DllImport("user32.dll", SetLastError = true, EntryPoint = "SystemParametersInfoW")] static extern bool SystemParametersInfo(uint what, uint number, [In, Out] int[] value, uint save);
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")]
    static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr what, string? word, uint how, uint wait, out IntPtr result);
    [StructLayout(LayoutKind.Sequential)]
    struct APPBARDATA { public int Size; public IntPtr Window; public uint Callback, Edge; public int Left, Top, Right, Bottom; public nint Param; }
    [DllImport("shell32.dll")] static extern nuint SHAppBarMessage(uint what, ref APPBARDATA data);
}
