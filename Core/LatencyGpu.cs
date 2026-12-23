using System.Runtime.InteropServices;

namespace TrapShack.Core;

/// <summary>
/// NVIDIA: "Maximum pre-rendered frames" = 1 in the global driver profile, through NVIDIA's published interface
/// (nvapi.h, NvApiDriverSettings.h).
/// </summary>
public sealed class NvidiaLowLatency : DeviceSwitch
{
    const uint PreRenderLimit = 0x007BA09E;
    const int NotSet = -1, SettingNotFound = -160, AccessDenied = -175;
    /// <summary>Windows Sandbox shares the PC's driver but not the right to save its settings.</summary>
    internal const string Locked = "Windows didn't let the NVIDIA driver save its settings, so nothing was changed.";
    // NVDRS_SETTING_V1: size and places as printed by NVIDIA's own header
    const int Size = 12320, Version = 0x13020, AtId = 4100, AtLocation = 4108, AtValue = 8220;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Query(uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Plain();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Out(out IntPtr handle);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int One(IntPtr session);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Profile(IntPtr session, out IntPtr profile);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int GetSetting(IntPtr session, IntPtr profile, uint id, IntPtr setting);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SetSetting(IntPtr session, IntPtr profile, IntPtr setting);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DropSetting(IntPtr session, IntPtr profile, uint id);

    Query? _query;

    T Fn<T>(uint id) where T : Delegate
    {
        var p = _query!(id);
        return p == IntPtr.Zero ? throw new TweakException("This NVIDIA driver doesn't offer the setting.") : Marshal.GetDelegateForFunctionPointer<T>(p);
    }

    static void Must(int status, string what)
    {
        if (status != 0) throw new TweakException($"The NVIDIA driver refused ({what}, code {status}).");
    }

    /// <summary>Opens the driver's settings, runs the work on the global profile and closes them again. Null without an NVIDIA driver.</summary>
    T? With<T>(Func<IntPtr, IntPtr, T> work) where T : class
    {
        if (_query == null)
        {
            var lib = SystemLibrary("nvapi64.dll");
            if (lib == IntPtr.Zero) return null;
            _query = Call<Query>(lib, "nvapi_QueryInterface");
        }
        if (Fn<Plain>(0x0150E828)() != 0) return null;   // the library is there but no NVIDIA card is
        Must(Fn<Out>(0x0694D52E)(out var session), "open");
        try
        {
            Must(Fn<One>(0x375DBD6B)(session), "load");
            Must(Fn<Profile>(0x617BFF9F)(session, out var profile), "global profile");
            return work(session, profile);
        }
        finally { Fn<One>(0xDAD9CFF8)(session); }
    }

    int Value(IntPtr session, IntPtr profile)
    {
        var s = Marshal.AllocHGlobal(Size);
        try
        {
            Marshal.Copy(new byte[Size], 0, s, Size);
            Marshal.WriteInt32(s, Version);
            var status = Fn<GetSetting>(0x73BF8338)(session, profile, PreRenderLimit, s);
            if (status == SettingNotFound) return NotSet;
            Must(status, "read");
            return Marshal.ReadInt32(s, AtLocation) != 0 ? NotSet : Marshal.ReadInt32(s, AtValue);   // 0: set in this very profile
        }
        finally { Marshal.FreeHGlobal(s); }
    }

    void Write(IntPtr session, IntPtr profile, int value)
    {
        if (value == NotSet)
        {
            var status = Fn<DropSetting>(0xE4A26362)(session, profile, PreRenderLimit);
            if (status != SettingNotFound) Must(status, "reset");
            return;
        }
        var s = Marshal.AllocHGlobal(Size);
        try
        {
            Marshal.Copy(new byte[Size], 0, s, Size);
            Marshal.WriteInt32(s, Version);
            Marshal.WriteInt32(s, AtId, unchecked((int)PreRenderLimit));
            Marshal.WriteInt32(s, AtValue, value);
            Must(Fn<SetSetting>(0x577DD202)(session, profile, s), "write");
        }
        finally { Marshal.FreeHGlobal(s); }
    }

    void Save(int value) => With<object>((session, profile) =>
    {
        if (Value(session, profile) == value) return this;
        Write(session, profile, value);
        var saved = Fn<One>(0xFCBC7E14)(session);
        if (saved == AccessDenied) throw new TweakException(Locked);
        Must(saved, "save");
        return this;
    });

    public override Dictionary<string, int> Read() =>
        With((session, profile) => new Dictionary<string, int> { ["global"] = Value(session, profile) }) ?? new();

    public override bool Wanted(string device, int value) => value == 1;
    public override void SwitchOn() => Save(1);
    public override void PutBack(Dictionary<string, int>? original) => Save(original != null && original.TryGetValue("global", out var v) ? v : NotSet);

    /// <summary>For the hardware check: writes and removes the value in a copy in memory. Nothing is saved to the driver.</summary>
    internal string Probe() => With((session, profile) =>
    {
        var before = Value(session, profile);
        Write(session, profile, 1); var on = Value(session, profile);
        Write(session, profile, NotSet); var off = Value(session, profile);
        Write(session, profile, before); var back = Value(session, profile);
        return $"now {before}, switched on {on}, reset {off}, put back {back} (in memory only)";
    }) ?? "no NVIDIA driver";
}

/// <summary>AMD: Radeon Anti-Lag, through ADLX, AMD's published interface. The numbers are each function's place in its interface table.</summary>
public sealed class AmdAntiLag : DeviceSwitch
{
    const ulong Version = (2UL << 48) | 125;   // 2.0.0.125

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Initialize(ulong version, out IntPtr system);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Terminate();
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Release(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate uint Count(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Get(IntPtr self, out IntPtr item);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int At(IntPtr self, uint index, out IntPtr item);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int For(IntPtr self, IntPtr gpu, out IntPtr item);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetBool(IntPtr self, out byte value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetBool(IntPtr self, byte value);

    static T Fn<T>(IntPtr self, int place) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(self), place * IntPtr.Size));

    static void Free(IntPtr item) { if (item != IntPtr.Zero) Fn<Release>(item, 1)(item); }

    /// <summary>Runs the work on every Radeon whose driver says it supports Anti-Lag.</summary>
    static void Each(Action<string, IntPtr> work)
    {
        var lib = SystemLibrary("amdadlx64.dll");
        if (lib == IntPtr.Zero) return;
        if (Call<Initialize>(lib, "ADLXInitialize")(Version, out var system) is not (0 or 1 or 2) || system == IntPtr.Zero) return;
        IntPtr services = default, gpus = default;
        try
        {
            if (Fn<Get>(system, 7)(system, out services) != 0 || Fn<Get>(system, 1)(system, out gpus) != 0) return;
            var count = Fn<Count>(gpus, 3)(gpus);
            for (uint i = 0; i < count; i++)
            {
                IntPtr gpu = default, lag = default;
                try
                {
                    if (Fn<At>(gpus, 11)(gpus, i, out gpu) != 0) continue;
                    if (Fn<For>(services, 3)(services, gpu, out lag) != 0 || lag == IntPtr.Zero) continue;
                    if (Fn<GetBool>(lag, 3)(lag, out var supported) != 0 || supported == 0) continue;
                    var id = Fn<Get>(gpu, 9)(gpu, out var text) == 0 ? Marshal.PtrToStringAnsi(text) : null;
                    work(string.IsNullOrEmpty(id) ? "gpu" + i : id, lag);
                }
                finally { Free(lag); Free(gpu); }
            }
        }
        finally { Free(gpus); Free(services); Call<Terminate>(lib, "ADLXTerminate")(); }
    }

    static bool IsOn(IntPtr lag) => Fn<GetBool>(lag, 4)(lag, out var on) == 0 ? on != 0 : throw new TweakException("The AMD driver didn't say whether Anti-Lag is on.");

    static void Set(IntPtr lag, bool on)
    {
        if (IsOn(lag) == on) return;
        var result = Fn<SetBool>(lag, 5)(lag, (byte)(on ? 1 : 0));
        if (result is not (0 or 1)) throw new TweakException($"The AMD driver refused the change (code {result}).");
    }

    public override Dictionary<string, int> Read()
    {
        var d = new Dictionary<string, int>();
        Each((id, lag) => d[id] = IsOn(lag) ? 1 : 0);
        return d;
    }

    public override bool Wanted(string device, int value) => value == 1;
    public override void SwitchOn() => Each((_, lag) => Set(lag, true));
    public override void PutBack(Dictionary<string, int>? original) =>
        Each((id, lag) => { if (original == null) Set(lag, false); else if (original.TryGetValue(id, out var v)) Set(lag, v == 1); });
}

/// <summary>Intel: low latency mode, through Intel's Graphics Control Library. Sizes and places as printed by Intel's own header.</summary>
public sealed class IntelLowLatency : DeviceSwitch
{
    const int LowLatency = 16, EnumValue = 4, Off = 0, On = 1;
    const int InitSize = 36, CapsSize = 24, DetailsSize = 72, GetSetSize = 56;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Init(IntPtr args, out IntPtr api);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Close(IntPtr api);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DeviceList(IntPtr api, ref uint count, [In, Out] IntPtr[]? devices);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Feature(IntPtr device, IntPtr args);

    static IntPtr Zeroed(int size, int declare = 0)
    {
        var p = Marshal.AllocHGlobal(size);
        Marshal.Copy(new byte[size], 0, p, size);
        if (declare > 0) Marshal.WriteInt32(p, declare);
        return p;
    }

    /// <summary>Runs the work on every Intel graphics chip whose driver says it supports low latency mode.</summary>
    static void Each(Action<string, IntPtr, Feature> work)
    {
        var lib = SystemLibrary("ControlLib.dll");
        if (lib == IntPtr.Zero) return;
        var args = Zeroed(InitSize, InitSize);
        try
        {
            Marshal.WriteInt32(args, 8, (1 << 16) | 1);   // written for version 1.1
            if (Call<Init>(lib, "ctlInit")(args, out var api) != 0 || api == IntPtr.Zero) return;
            try
            {
                var list = Call<DeviceList>(lib, "ctlEnumerateDevices");
                uint count = 0;
                if (list(api, ref count, null) != 0 || count is 0 or > 64) return;
                var devices = new IntPtr[count];
                if (list(api, ref count, devices) != 0) return;
                var caps = Call<Feature>(lib, "ctlGetSupported3DCapabilities");
                var feature = Call<Feature>(lib, "ctlGetSet3DFeature");
                for (var i = 0; i < Math.Min((int)count, devices.Length); i++)
                    if (Supported(devices[i], caps)) work("gpu" + i, devices[i], feature);
            }
            finally { Call<Close>(lib, "ctlClose")(api); }
        }
        finally { Marshal.FreeHGlobal(args); }
    }

    static bool Supported(IntPtr device, Feature caps)
    {
        IntPtr c = Zeroed(CapsSize, CapsSize), details = default;
        try
        {
            if (caps(device, c) != 0) return false;
            var n = Marshal.ReadInt32(c, 8);
            if (n is <= 0 or > 1000) return false;
            details = Zeroed(n * DetailsSize);
            Marshal.WriteIntPtr(c, 16, details);
            if (caps(device, c) != 0) return false;
            for (var i = 0; i < Math.Min(n, Marshal.ReadInt32(c, 8)); i++)
                if (Marshal.ReadInt32(details, i * DetailsSize) == LowLatency)
                    return (Marshal.ReadInt64(details, i * DetailsSize + 8) & (1 << On)) != 0;
            return false;
        }
        finally { Marshal.FreeHGlobal(c); if (details != default) Marshal.FreeHGlobal(details); }
    }

    static int GetSet(IntPtr device, Feature feature, int? value)
    {
        IntPtr s = Zeroed(GetSetSize, GetSetSize), allApps = Zeroed(1);
        try
        {
            Marshal.WriteInt32(s, 8, LowLatency);
            Marshal.WriteIntPtr(s, 16, allApps);   // an empty name means the global setting
            Marshal.WriteByte(s, 25, (byte)(value.HasValue ? 1 : 0));
            Marshal.WriteInt32(s, 28, EnumValue);
            Marshal.WriteInt32(s, 32, value ?? 0);
            var result = feature(device, s);
            if (result != 0) throw new TweakException($"The Intel driver refused (code 0x{result:X}).");
            return Marshal.ReadInt32(s, 32);
        }
        finally { Marshal.FreeHGlobal(s); Marshal.FreeHGlobal(allApps); }
    }

    public override Dictionary<string, int> Read()
    {
        var d = new Dictionary<string, int>();
        Each((id, device, feature) => d[id] = GetSet(device, feature, null));
        return d;
    }

    public override bool Wanted(string device, int value) => value >= On;   // On, or On with Boost
    public override void SwitchOn() => Each((_, device, feature) => { if (GetSet(device, feature, null) < On) GetSet(device, feature, On); });
    public override void PutBack(Dictionary<string, int>? original) =>
        Each((id, device, feature) => { if (original == null) GetSet(device, feature, Off); else if (original.TryGetValue(id, out var v)) GetSet(device, feature, v); });
}
