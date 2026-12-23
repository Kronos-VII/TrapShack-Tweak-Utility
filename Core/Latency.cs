using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace TrapShack.Core;

/// <summary>
/// One latency switch that lives in hardware or its driver instead of the registry. Values are kept per device (a screen,
/// a graphics card, a network card), so undo puts each device back to its own original.
/// </summary>
public abstract class DeviceSwitch
{
    /// <summary>The devices' current values, or empty when this PC has nothing the switch works on.</summary>
    public abstract Dictionary<string, int> Read();
    /// <summary>Is this value the wanted one for this device?</summary>
    public abstract bool Wanted(string device, int value);
    /// <summary>Sets the wanted value on every device that doesn't have it yet.</summary>
    public abstract void SwitchOn();
    /// <summary>Puts the given values back. Null: no original is known, use the driver's own default.</summary>
    public abstract void PutBack(Dictionary<string, int>? original);

    readonly object _one = new();
    bool? _present;

    /// <summary>Asking a driver takes time, and cards don't come and go while the app is open: asked once.</summary>
    public bool Present { get { lock (_one) return _present ??= (_first = Devices()).Count > 0; } }

    Dictionary<string, int>? _first;   // the answer that came with Present, good for the one question that follows it at startup


    Dictionary<string, int> Devices()
    {
        try { return Read(); }
        catch (Exception ex) { Log.Error($"{GetType().Name}: {ex.Message}"); return new(); }
    }

    public TweakAction Action(string describe) => new CustomAction(describe,
        isApplied: () => { lock (_one) { var d = _first ?? Devices(); _first = null; return d.Count > 0 && d.All(x => Wanted(x.Key, x.Value)); } },
        apply: () => { lock (_one) { _first = null; SwitchOn(); } },
        revert: saved =>
        {
            lock (_one)
            {
                _first = null;
                var original = saved == null ? null : JsonSerializer.Deserialize<Dictionary<string, int>>(saved);
                // a driver that refused the change still has its old value: nothing to write, and it would only refuse again
                if (original != null && Read() is var now && now.Count == original.Count && now.All(x => original.TryGetValue(x.Key, out var v) && v == x.Value)) return;
                PutBack(original);
            }
        },
        capture: () => { lock (_one) return JsonSerializer.Serialize(Read()); },   // a failure here stops the apply: never change what can't be put back
        applicable: () => Present);

    /// <summary>The maker's own library, only ever from Windows' system folder (the app runs as administrator).</summary>
    protected static IntPtr SystemLibrary(string name)
    {
        var file = Path.Combine(Environment.SystemDirectory, name);
        return File.Exists(file) && NativeLibrary.TryLoad(file, out var lib) ? lib : IntPtr.Zero;
    }

    protected static T Call<T>(IntPtr lib, string name) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(lib, name));
}

/// <summary>The latency switches of this PC. The dry-run tests put pretend hardware here, so they never reach the real thing.</summary>
public static class Latency
{
    internal static Func<string, DeviceSwitch>? DryRun;

    static DeviceSwitch Get(string name, Func<DeviceSwitch> real) =>
        DryRun?.Invoke(name) ?? (RegUtil.DryRunRoot != null ? new NoDevice() : real());

    public static DeviceSwitch Screens => Get("screens", () => new ScreenRefresh());
    public static DeviceSwitch Nvidia => Get("nvidia", () => new NvidiaLowLatency());
    public static DeviceSwitch Amd => Get("amd", () => new AmdAntiLag());
    public static DeviceSwitch IntelArc => Get("intel", () => new IntelLowLatency());

    sealed class NoDevice : DeviceSwitch
    {
        public override Dictionary<string, int> Read() => new();
        public override bool Wanted(string device, int value) => false;
        public override void SwitchOn() { }
        public override void PutBack(Dictionary<string, int>? original) { }
    }
}

// ---------------------------------------------------------------------------------------------
// Wired network cards: Microsoft's standard *InterruptModeration driver setting
// ---------------------------------------------------------------------------------------------

public sealed class InterruptModeration : DeviceSwitch
{
    const string Cards = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}";
    const string Setting = "*InterruptModeration", Choices = @"Ndi\Params\" + Setting;
    const int NotSet = -1;

    static int? Number(object? v) => v switch { int i => i, string s when int.TryParse(s, out var n) => n, _ => null };

    /// <summary>Real, present Ethernet cards whose driver itself lists "Disabled" as a choice. Id → registry key.</summary>
    static Dictionary<string, string> Find()
    {
        var found = new Dictionary<string, string>();
        // cards that were taken out leave their key behind; the pretend registry of the tests has no such thing
        var present = RegUtil.DryRunRoot != null ? null : NetworkInterface.GetAllNetworkInterfaces().Select(n => n.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        using var root = RegUtil.Base(RegistryHive.LocalMachine);
        using var cards = root.OpenSubKey(Cards);
        if (cards == null) return found;
        foreach (var name in cards.GetSubKeyNames().Where(n => n.Length == 4 && n.All(char.IsAsciiDigit)))
        {
            using var k = cards.OpenSubKey(name);
            if (k?.GetValue("NetCfgInstanceId") is not string id) continue;
            if (Number(k.GetValue("*IfType")) != 6 || Number(k.GetValue("*PhysicalMediaType")) != 14) continue;   // Ethernet over a cable
            if (((Number(k.GetValue("Characteristics")) ?? 0) & 4) == 0) continue;                               // a physical card, not a virtual one
            if (present != null && !present.Contains(id)) continue;
            using var options = k.OpenSubKey(Choices + @"\enum");
            if (options?.GetValue("0") != null) found[id] = Cards + "\\" + name;
        }
        return found;
    }

    static int Value(string key) => Number(RegUtil.Read(RegistryHive.LocalMachine, key, Setting)) ?? NotSet;

    static void Write(string key, int value)
    {
        using var root = RegUtil.Base(RegistryHive.LocalMachine);
        using var k = root.OpenSubKey(key, true) ?? throw new TweakException("The network card's settings couldn't be opened.");
        if (value == NotSet) k.DeleteValue(Setting, false);
        else k.SetValue(Setting, value.ToString(), RegistryValueKind.String);
    }

    public override Dictionary<string, int> Read() => Find().ToDictionary(c => c.Key, c => Value(c.Value));
    public override bool Wanted(string device, int value) => value == 0;
    public override void SwitchOn() { foreach (var c in Find().Where(c => Value(c.Value) != 0)) Write(c.Value, 0); }

    public override void PutBack(Dictionary<string, int>? original)
    {
        foreach (var (id, key) in Find())
            if (original == null) Write(key, Number(RegUtil.Read(RegistryHive.LocalMachine, key + "\\" + Choices, "default")) ?? 1);
            else if (original.TryGetValue(id, out var v)) Write(key, v);
    }
}
