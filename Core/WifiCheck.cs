using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;

namespace TrapShack.Core;

/// <summary>
/// "Check my Wi-Fi": how strong the signal is, which band and channel it uses, how many neighbours share that channel, and
/// whether a slow or uneven connection comes from the Wi-Fi or from the internet provider. Nothing is changed.
/// </summary>
public static class WifiCheck
{
    /// <summary>One network in reach. <paramref name="Strength"/> in dBm: -40 is right beside the router, -80 hardly works.</summary>
    /// <param name="Mhz">The middle of its channel.</param>
    public sealed record Seen(string Name, string Station, int Strength, int Mhz);

    public sealed class Facts
    {
        public bool HasWifi, Connected, RadioOff;
        /// <summary>Windows' own Wi-Fi service is stopped, so nobody can say whether there is an adapter.</summary>
        public bool ServiceOff;
        public string Network = "", Station = "";
        /// <summary>In dBm; 0 when the adapter doesn't say.</summary>
        public int Strength;
        public int Channel, Mhz;
        /// <summary>The slower of the two directions, in Mbps.</summary>
        public int Rate;
        /// <summary>Windows only shows the networks nearby to programs that may know the location.</summary>
        public bool Denied;
        public List<Seen> Nearby = new();
        /// <summary>The internet comes in through a cable or something else, not through this Wi-Fi.</summary>
        public string? OtherWay;
        public bool Vpn;
        public NetDiagnosis.Pings Router = new(0, new()), Internet = new(0, new());
        public bool LossIsReal;
    }

    // ------------------------------------------------------------------ channels
    /// <summary>The channel of a frequency in MHz, and its band: "2.4", "5" or "6" GHz.</summary>
    public static (int Channel, string Band) ChannelOf(int mhz) => mhz switch
    {
        2484 => (14, "2.4"),
        >= 2412 and <= 2472 => ((mhz - 2407) / 5, "2.4"),
        >= 5160 and <= 5895 => ((mhz - 5000) / 5, "5"),
        5935 => (2, "6"),
        >= 5945 and <= 7125 => ((mhz - 5950) / 5, "6"),
        _ => (0, ""),
    };

    /// <summary>The band, or "" when it can't be told: channels 36 and up exist at 5 and at 6 GHz.</summary>
    static string BandOf(Facts f) => f.Mhz > 0 ? ChannelOf(f.Mhz).Band : "";

    /// <summary>The other networks that share the air with this one: the same channel, or at 2.4 GHz one that overlaps it.</summary>
    public static List<Seen> Sharing(Facts f, int channel)
    {
        var band = BandOf(f);
        return f.Nearby.Where(n => n.Strength > -85 && !Ours(f, n) && ChannelOf(n.Mhz) is var c && c.Band == band && (band == "2.4" ? Math.Abs(c.Channel - channel) < 5 : c.Channel == channel)).ToList();
    }

    /// <summary>The own network: its name, or another one sent out by the same router (those stations differ in a digit or two).</summary>
    static bool Ours(Facts f, Seen n) => n.Name.Length > 0 && n.Name == f.Network || n.Station == f.Station
        || f.Station.Length == 17 && n.Station.Length == 17 && n.Station[3..14] == f.Station[3..14];

    // ------------------------------------------------------------------ conclusions
    public static List<Found> Decide(Facts f)
    {
        var found = new List<Found>();
        if (f.ServiceOff)
        {
            found.Add(Found.Note("Windows' Wi-Fi service isn't running", "Wi-Fi can't work without it, and it can't be told whether this PC has any. On a PC that only uses a cable that is fine.",
                "To use Wi-Fi: open Services, set WLAN AutoConfig to Automatic and start it, then run this again."));
            return found;
        }
        if (!f.HasWifi) { found.Add(Found.Note("This PC has no Wi-Fi", "Diagnose my network checks a cable connection.")); return found; }
        if (f.RadioOff) { found.Add(Found.Note("Wi-Fi is switched off", null, "Turn it on in the network menu beside the clock, then run this again.")); return found; }
        if (!f.Connected) { found.Add(Found.Note("This PC isn't connected to a Wi-Fi network", "There is nothing to measure until it is.", "Connect to your Wi-Fi, then run this again.")); return found; }

        var band = BandOf(f);
        var weak = f.Strength != 0 && f.Strength < -70;
        if (f.Strength == 0) found.Add(new(FoundLevel.Unknown, "The Wi-Fi adapter doesn't say how strong the signal is"));
        else if (f.Strength >= -60) found.Add(Found.Good($"The signal is strong ({f.Strength} dBm)"));
        else if (!weak) found.Add(Found.Good($"The signal is good enough ({f.Strength} dBm)"));
        else found.Add(Found.Problem($"The signal is {(f.Strength < -80 ? "very " : "")}weak ({f.Strength} dBm)", "The Wi-Fi gets slow and loses data when the router is this far away or behind walls.", "Move closer to the router, or put the router higher and in the open. A mesh point or a cable solves it for good."));

        if (band == "2.4") found.Add(Found.Note($"You're on the 2.4 GHz band, channel {f.Channel}", "It reaches far, but it is slow and shared with Bluetooth, microwaves and most neighbours.",
            f.Strength >= -65 && f.Strength != 0 ? "You're close enough for 5 GHz: connect to the router's 5 GHz network. If both have one name, give them separate names in the router." : null));
        else if (band != "") found.Add(Found.Good($"You're on the fast {band} GHz band, channel {f.Channel}"));
        else if (f.Channel > 0) found.Add(Found.Good($"You're on channel {f.Channel}" + (f.Channel > 14 ? ", on one of the fast bands" : "")));
        if (f.Rate > 0) found.Add(f.Rate < 50 ? Found.Note($"The Wi-Fi link runs at only {f.Rate} Mbps", "Everything on this PC shares that.") : Found.Good($"The Wi-Fi link runs at {f.Rate:N0} Mbps"));

        if (f.Denied) found.Add(new(FoundLevel.Unknown, "Windows doesn't let TrapShack see the networks nearby", "So crowded channels couldn't be checked. To allow it: Settings, Privacy & security, Location, then turn on Location services and access for desktop apps."));
        else if (band != "" && f.Nearby.Count > 0) Crowd(f, band, found);

        if (f.OtherWay != null) { found.Add(Found.Note($"Your internet comes in through {f.OtherWay}, not through this Wi-Fi", "So there is no point in comparing the Wi-Fi with your provider now.", "Turn that off or unplug it, and run this again to test the Wi-Fi.")); return found; }
        Blame(f, found, weak);
        if (f.Vpn) found.Add(Found.Note("A VPN is on", "It adds its own delay to the internet figures.", "Turn it off and run this again if the provider seems to be the problem."));
        return found;
    }

    static void Crowd(Facts f, string band, List<Found> found)
    {
        var here = Sharing(f, f.Channel);
        // only as strong as your own signal, or nearly, does a neighbour really get in the way
        var loud = here.Count(n => f.Strength == 0 || n.Strength > f.Strength - 20);
        if (band == "2.4")
        {
            // 1, 6 and 11 are the only ones that don't overlap each other
            double Load(int channel) => Sharing(f, channel).Sum(n => Math.Pow(10, n.Strength / 10.0));
            var best = new[] { 1, 6, 11 }.OrderBy(Load).First();
            if (loud >= 3) found.Add(Found.Note($"Your channel is crowded: {loud} other networks use it or overlap it", "They all take turns, so everybody gets slower.",
                Load(best) * 2 < Load(f.Channel) && Math.Abs(best - f.Channel) >= 3 ? $"Set the router's 2.4 GHz channel to {best}, or use 5 GHz." : "The other channels are just as full: use the router's 5 GHz network."));
            else found.Add(Found.Good(loud == 0 ? "No strong neighbour is on your channel" : $"Only {(loud == 1 ? "1 other network overlaps" : $"{loud} other networks overlap")} your channel"));
        }
        else if (loud >= 3) found.Add(Found.Note($"Your channel is crowded: {loud} other networks use channel {f.Channel}", "They all take turns, so everybody gets slower.", "Let the router pick a channel by itself (Auto), or choose another one in its settings."));
        else found.Add(Found.Good(loud == 0 ? "No strong neighbour is on your channel" : $"Only {loud} other network{(loud == 1 ? "" : "s")} on your channel"));
    }

    /// <summary>The point of it all: is it the Wi-Fi or the provider?</summary>
    static void Blame(Facts f, List<Found> found, bool weak)
    {
        var router = f.Router; var net = f.Internet;
        if (router.Ms.Count == 0 && net.Ms.Count == 0)
        { found.Add(Found.Problem("Neither the router nor the internet answered", "The Wi-Fi is connected, but nothing comes through.", "Restart the router, then run Diagnose my network.")); return; }
        if (router.Ms.Count == 0)
        {
            found.Add(new(FoundLevel.Unknown, "Your router doesn't answer tests, so the Wi-Fi and the provider can't be told apart", f.LossIsReal && net.Lossy ? $"{net.Lost} of {net.Sent} messages to the internet got lost somewhere on the way." : null));
            return;
        }
        // on a good Wi-Fi the router answers in a few milliseconds, and evenly
        var wifiLoss = f.LossIsReal && router.Lossy;
        var wifiSlow = router.Average > 30 || router.Jitter > 15;
        if (wifiLoss || wifiSlow)
        {
            found.Add(Found.Problem("The problem is your Wi-Fi, not your provider",
                wifiLoss ? $"{router.Lost} of {router.Sent} messages already got lost on the way to your own router." : $"Your own router takes {router.Average:0} ms to answer and jumps by {router.Jitter:0} ms. It should be a few.",
                weak ? "Start with the weak signal." : "Use a cable to compare. If that is fine, try another Wi-Fi channel, pause downloads on other devices, and update the Wi-Fi driver on the Drivers page."));
            return;
        }
        if (net.Ms.Count == 0) { found.Add(Found.Problem("The Wi-Fi works, but the internet doesn't answer", $"Your router answers in {router.Average:0} ms.", "Restart the modem and router. If other devices are offline too, contact your provider.")); return; }
        if (f.LossIsReal && net.Lossy || net.Jitter > 20 || net.Average - router.Average > 120)
        {
            found.Add(Found.Problem("Your Wi-Fi is fine: the problem is behind your router",
                f.LossIsReal && net.Lossy ? $"Your router answered every time that matters, but {net.Lost} of {net.Sent} messages to the internet got lost." : $"Your router answers in {router.Average:0} ms, but the internet takes {net.Average:0} ms and jumps by {net.Jitter:0} ms.",
                "Pause downloads and streams on every device and test again. If it stays, restart the modem and show this to your provider."));
            return;
        }
        found.Add(Found.Good($"The Wi-Fi and the internet are both steady: {router.Average:0} ms to your router, {net.Average:0} ms to the internet"));
    }

    // ------------------------------------------------------------------ measuring
    public static async Task<Facts> MeasureAsync(Action<string> doing, CancellationToken token)
    {
        var f = new Facts();
        doing("Reading the Wi-Fi adapter…");
        Read(f, scan: true, token);
        if (!f.Connected) return f;
        var line = NetDiagnosis.Line(out f.Vpn);
        if (line == null) return f;
        if (!line.Wireless) { f.OtherWay = line.Name; return f; }
        doing("Testing the router and the internet (about 15 seconds)…");
        (f.Router, f.Internet, f.LossIsReal) = await NetDiagnosis.CompareAsync(line, token);
        // the signal moves about: what counts is how it is on average while it was used
        var before = f.Strength;
        Read(f, scan: false, token);
        if (before != 0 && f.Strength != 0) f.Strength = (before + f.Strength) / 2;
        return f;
    }

    static void Read(Facts f, bool scan, CancellationToken token)
    {
        try
        {
            var opened = WlanOpenHandle(2, IntPtr.Zero, out _, out var handle);
            if (opened == 0) Read(f, handle, scan, token);
            else if (opened == 1062) f.ServiceOff = true;   // ERROR_SERVICE_NOT_ACTIVE
        }
        catch (DllNotFoundException) { }   // Windows without its Wi-Fi part
    }

    static void Read(Facts f, IntPtr handle, bool scan, CancellationToken token)
    {
        IntPtr list = IntPtr.Zero;
        try
        {
            if (WlanEnumInterfaces(handle, IntPtr.Zero, out list) != 0) return;
            var count = Marshal.ReadInt32(list);
            if (count == 0) return;
            f.HasWifi = true;
            // WLAN_INTERFACE_INFO: a GUID, a name of 256 characters and the state (1 = connected)
            var use = -1;
            for (var i = 0; i < count; i++) if (Marshal.ReadInt32(list, 8 + i * 532 + 528) == 1) { use = i; break; }
            if (use < 0)
            {
                f.RadioOff = Enumerable.Range(0, count).All(i => IsOff(handle, Marshal.PtrToStructure<Guid>(list + 8 + i * 532)));
                return;
            }
            f.Connected = true;
            var id = Marshal.PtrToStructure<Guid>(list + 8 + use * 532);
            if (Query(handle, id, 8, out var channel)) f.Channel = BitConverter.ToInt32(channel);          // wlan_intf_opcode_channel_number
            if (Query(handle, id, 0x10000102, out var rssi)) f.Strength = Sensible(BitConverter.ToInt32(rssi));   // wlan_intf_opcode_rssi
            var answer = QueryRaw(handle, id, 7, out var now);                                              // wlan_intf_opcode_current_connection
            if (answer == 5) f.Denied = true;
            if (answer == 0 && now.Length >= 588)
            {
                // WLAN_CONNECTION_ATTRIBUTES: state, mode, profile name (512 bytes), then the association
                var length = Math.Clamp(BitConverter.ToInt32(now, 520), 0, 32);
                f.Network = Encoding.UTF8.GetString(now, 524, length);
                f.Station = StationOf(now.AsSpan(560, 6));
                var quality = BitConverter.ToInt32(now, 576);
                if (f.Strength == 0 && quality is > 0 and <= 100) f.Strength = quality / 2 - 100;   // Microsoft's own scale
                long down = BitConverter.ToUInt32(now, 580), up = BitConverter.ToUInt32(now, 584);
                f.Rate = (int)(Math.Min(down, up) / 1000);
            }
            if (!scan) return;
            if (Around(handle, id, token) is not { } near) { f.Denied = true; return; }
            f.Nearby = near;
            if (near.FirstOrDefault(n => n.Station == f.Station) is { } own)
            {
                f.Mhz = own.Mhz;
                if (ChannelOf(own.Mhz).Channel is > 0 and var c) f.Channel = c;
                if (f.Strength == 0) f.Strength = Sensible(own.Strength);
            }
            // 1 to 14 is only unclear when 6 GHz is in reach as well; 5 GHz starts at 36
            if (f.Mhz == 0 && f.Channel is > 0 and <= 13 && f.Nearby.All(n => ChannelOf(n.Mhz).Band != "6") && f.Nearby.Count > 0) f.Mhz = 2407 + f.Channel * 5;
        }
        finally
        {
            if (list != IntPtr.Zero) WlanFreeMemory(list);
            WlanCloseHandle(handle, IntPtr.Zero);
        }
    }

    /// <summary>The networks in reach; null when Windows doesn't allow it.</summary>
    static List<Seen>? Around(IntPtr handle, Guid id, CancellationToken token)
    {
        // a fresh look takes the adapter up to four seconds
        if (WlanScan(handle, ref id, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) == 0 && token.WaitHandle.WaitOne(4000)) token.ThrowIfCancellationRequested();
        var r = WlanGetNetworkBssList(handle, ref id, IntPtr.Zero, 3, false, IntPtr.Zero, out var near);
        if (r != 0) return r == 5 ? null : new();
        try { return Networks(near); } finally { WlanFreeMemory(near); }
    }

    /// <summary>For the tests: what the first adapter sees, connected or not.</summary>
    internal static List<Seen>? Around()
    {
        if (WlanOpenHandle(2, IntPtr.Zero, out _, out var handle) != 0) return new();
        try
        {
            if (WlanEnumInterfaces(handle, IntPtr.Zero, out var list) != 0) return new();
            try { return Marshal.ReadInt32(list) == 0 ? new() : Around(handle, Marshal.PtrToStructure<Guid>(list + 8), CancellationToken.None); } finally { WlanFreeMemory(list); }
        }
        finally { WlanCloseHandle(handle, IntPtr.Zero); }
    }

    static int Sensible(int dbm) => dbm is < 0 and >= -110 ? dbm : 0;

    static List<Seen> Networks(IntPtr list)
    {
        // WLAN_BSS_LIST: its size, how many, then entries of 360 bytes
        var all = new List<Seen>();
        var count = Marshal.ReadInt32(list, 4);
        for (var i = 0; i < count; i++)
        {
            var e = new byte[360];
            Marshal.Copy(list + 8 + i * 360, e, 0, e.Length);
            var length = Math.Clamp(BitConverter.ToInt32(e, 0), 0, 32);
            all.Add(new(Encoding.UTF8.GetString(e, 4, length).TrimEnd('\0'), StationOf(e.AsSpan(40, 6)), BitConverter.ToInt32(e, 56), (int)(BitConverter.ToUInt32(e, 92) / 1000)));
        }
        return all;
    }

    static string StationOf(ReadOnlySpan<byte> mac) => string.Join(":", mac.ToArray().Select(b => b.ToString("x2")));

    static bool IsOff(IntPtr handle, Guid id)
    {
        // WLAN_RADIO_STATE: how many radios, then per radio its number, its software and its hardware state (2 = off)
        if (!Query(handle, id, 4, out var state) || state.Length < 16) return false;
        var count = Math.Min(BitConverter.ToInt32(state, 0), (state.Length - 4) / 12);
        return count > 0 && Enumerable.Range(0, count).All(i => BitConverter.ToInt32(state, 8 + i * 12) == 2 || BitConverter.ToInt32(state, 12 + i * 12) == 2);
    }

    static bool Query(IntPtr handle, Guid id, uint what, out byte[] data) => QueryRaw(handle, id, what, out data) == 0 && data.Length >= 4;

    static uint QueryRaw(IntPtr handle, Guid id, uint what, out byte[] data)
    {
        data = Array.Empty<byte>();
        var r = WlanQueryInterface(handle, ref id, what, IntPtr.Zero, out var size, out var p, IntPtr.Zero);
        if (r != 0) return r;
        data = new byte[size];
        Marshal.Copy(p, data, 0, size);
        WlanFreeMemory(p);
        return 0;
    }

    [DllImport("wlanapi.dll")] static extern uint WlanOpenHandle(uint version, IntPtr reserved, out uint negotiated, out IntPtr handle);
    [DllImport("wlanapi.dll")] static extern uint WlanCloseHandle(IntPtr handle, IntPtr reserved);
    [DllImport("wlanapi.dll")] static extern uint WlanEnumInterfaces(IntPtr handle, IntPtr reserved, out IntPtr list);
    [DllImport("wlanapi.dll")] static extern uint WlanQueryInterface(IntPtr handle, ref Guid id, uint what, IntPtr reserved, out int size, out IntPtr data, IntPtr kind);
    [DllImport("wlanapi.dll")] static extern uint WlanScan(IntPtr handle, ref Guid id, IntPtr ssid, IntPtr ie, IntPtr reserved);
    [DllImport("wlanapi.dll")] static extern uint WlanGetNetworkBssList(IntPtr handle, ref Guid id, IntPtr ssid, int kind, bool secure, IntPtr reserved, out IntPtr list);
    [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr memory);
}
