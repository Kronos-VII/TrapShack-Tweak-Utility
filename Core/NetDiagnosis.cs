using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Win32;

namespace TrapShack.Core;

/// <summary>
/// "Diagnose my network": follows a connection step by step (adapter, address, router, internet, DNS, web, sign-in page,
/// clock) and names the first place it stops, so you fix the right thing. Nothing is changed. It contacts only the same
/// public addresses Windows and the DNS tools use: 1.1.1.1 and 8.8.8.8 (or their IPv6 addresses), and Microsoft's connection test page.
/// </summary>
public static class NetDiagnosis
{
    public sealed record Adapter(string Name, bool Wireless, bool Virtual, long Speed, List<string> V4, List<string> Gateways, List<string> Dns, bool HasV6)
    {
        /// <summary>It has an IPv4 address of its own (169.254… is what Windows makes up when it got none).</summary>
        public bool HasV4 => V4.Any(a => !a.StartsWith("169.254."));
    }
    /// <summary>A row of pings: how many were sent and the time of each answer.</summary>
    public sealed record Pings(int Sent, List<double> Ms)
    {
        public int Lost => Sent - Ms.Count;
        /// <summary>It answers, but at least two answers and 5% of them went missing. One lost answer means nothing.</summary>
        public bool Lossy => Ms.Count > 0 && Lost >= 2 && Lost * 20 >= Sent;
        public double Average => Ms.Count == 0 ? 0 : Ms.Average();
        /// <summary>How much the time jumps from one answer to the next.</summary>
        public double Jitter => Ms.Count < 2 ? 0 : Ms.Zip(Ms.Skip(1), (a, b) => Math.Abs(a - b)).Average();
    }
    public enum Web { Ok, SignIn, Failed }

    /// <summary>Everything measured, before any conclusion is drawn.</summary>
    public sealed class Facts
    {
        public List<Adapter> Adapters = new();
        public Pings Router = new(0, new());
        public Pings Internet = new(0, new());
        /// <summary>Real connections lost data as well, so missing pings aren't just a router ignoring them.</summary>
        public bool LossIsReal;
        public bool InternetReached;
        /// <summary>The PC has an IPv4 address, but only IPv6 gets through.</summary>
        public bool V4Down;
        public bool NamesWork; public double NamesMs;
        public List<(string Server, bool Ok)> Servers = new();
        public bool PublicDnsWorks;
        public Web Page; public bool SecureWorks; public TimeSpan? ClockOff;
        public string? Proxy; public bool ProxyAnswers = true;
        public int HostsLines; public List<string> HostsBlocks = new();
        public List<string> StoppedServices = new();
        public List<string> Vpns = new();
    }

    // ------------------------------------------------------------------ conclusions
    const string Quick = "Run Quick network fix.";

    /// <summary>Turns the measurements into plain answers. The first problem is the one that matters: later steps depend on it.</summary>
    public static List<Found> Decide(Facts f)
    {
        var found = new List<Found>();
        if (f.StoppedServices.Count > 0)
            found.Add(Found.Problem($"Network services that should run have stopped: {string.Join(", ", f.StoppedServices)}", null, "Run Repair harmful tweaks, then restart the PC."));

        var real = f.Adapters.Where(a => !a.Virtual).ToList();
        if (f.Adapters.Count == 0)
        {
            found.Add(Found.Problem("This PC isn't connected to any network", "No cable is plugged in and no Wi-Fi is joined.", "Plug in the cable or join a Wi-Fi network. If your adapter is missing, install its driver from the Drivers page."));
            return Extras(f, found);
        }
        var used = f.Adapters.FirstOrDefault(a => a.Gateways.Count > 0) ?? real.FirstOrDefault() ?? f.Adapters[0];
        if (used.Gateways.Count == 0)
        {
            found.Add(used.V4.Count == 0 || used.V4.All(a => a.StartsWith("169.254."))
                ? Found.Problem($"{used.Name} is connected, but the router gave it no address", "Without an address nothing can work.", "Restart the router, then run Quick network fix.")
                : Found.Problem($"{used.Name} has an address but no router to go through", "A manually set address is often the reason.", "Set the adapter back to automatic (DHCP) in Settings > Network, then run Quick network fix."));
            return Extras(f, found);
        }
        found.Add(Found.Good($"{used.Name} is connected{(used.Speed > 0 ? $" at {Speed(used.Speed)}" : "")} and has an address"));

        if (!f.InternetReached)
        {
            found.Add(f.Router.Ms.Count > 0
                ? Found.Problem("The router answers, but the internet doesn't", "The fault is between your router and your provider, not in this PC.", "Restart the modem and router. If other devices are offline too, contact your provider.")
                : Found.Problem("Neither the router nor the internet answers", used.Wireless ? "The Wi-Fi signal may be too weak, or the router is stuck." : "The cable, the port or the router may be at fault.", "Restart the router" + (used.Wireless ? " and move closer" : " and try another cable or port") + ". If other devices work, run Full network reset."));
            return Extras(f, found);
        }
        found.Add(Found.Good($"The internet answers{(f.Internet.Ms.Count > 0 ? $" in {f.Internet.Average:0} ms" : "")}"));
        if (f.V4Down) found.Add(Found.Problem("Only part of the internet can be reached", "IPv6 works, but IPv4 doesn't. Many websites and most games still need IPv4.", "Restart the modem and router. If it stays, contact your provider."));
        Quality(f, used, found);

        if (!f.NamesWork)
        {
            found.Add(f.PublicDnsWorks
                ? Found.Problem("Your DNS server doesn't answer", $"The internet works, but website names can't be looked up through {string.Join(", ", used.Dns.Take(2))}.", "Pick Cloudflare, Google or Quad9 under DNS.")
                : Found.Problem("Website names can't be looked up at all", "Every DNS server is blocked. A VPN, firewall or security program usually causes this.", "Turn the VPN or security program off for a moment and try again, then run Clear DNS cache."));
            return Extras(f, found);
        }
        var dead = f.Servers.Where(s => !s.Ok).Select(s => s.Server).ToList();
        if (dead.Count > 0 && f.Servers.Any(s => s.Ok)) found.Add(Found.Note($"One of your DNS servers doesn't answer: {string.Join(", ", dead)}", "Windows waits for it before trying the next, so some pages open slowly.", "Pick Cloudflare, Google or Quad9 under DNS."));
        else if (f.NamesMs > 250) found.Add(Found.Note($"Looking up website names is slow ({f.NamesMs:0} ms)", null, "Run Test DNS speed and pick the fastest."));
        else found.Add(Found.Good("Website names are looked up properly"));

        if (f.Page == Web.SignIn)
            found.Add(Found.Problem("This network wants you to sign in first", "Hotels, schools and cafés show a sign-in page before they let you online.", "Open a browser and sign in on the page that appears."));
        else if (f.ClockOff is { } off && Math.Abs(off.TotalMinutes) >= 5)
            found.Add(Found.Problem($"This PC's clock is wrong by {Span(off)}", "Secure websites, sign-ins and online games refuse a wrong clock.", "Turn on \"Set time automatically\" in Settings > Time & language and press Sync now."));
        else if (f.Proxy != null && !f.ProxyAnswers)
            found.Add(Found.Problem($"Windows sends web traffic through a proxy that isn't there ({f.Proxy})", "A removed VPN, ad blocker or malware often leaves this behind.", "Turn the proxy off in Settings > Network & internet > Proxy."));
        else if (f.Page == Web.Failed && !f.SecureWorks)
            found.Add(Found.Problem("The internet answers, but web pages are blocked", "A firewall, proxy, VPN or security program usually causes this.", "Turn the VPN or security program off for a moment and try again. If that isn't it, run Full network reset."));
        else if (!f.SecureWorks)
            found.Add(Found.Problem("Secure websites (https) don't open", "A security program or proxy that inspects traffic usually causes this.", "Turn it off for a moment and try again."));
        else found.Add(Found.Good("Web pages open"));
        return Extras(f, found);
    }

    static void Quality(Facts f, Adapter used, List<Found> found)
    {
        if (f.LossIsReal && f.Router.Lossy)
            found.Add(Found.Problem($"{f.Router.Lost} of {f.Router.Sent} messages to your own router got lost", "The weak spot is inside your home, not at your provider.", used.Wireless ? "Move closer to the router, use the 5 or 6 GHz network, or use a cable." : "Try another network cable and router port."));
        else if (f.LossIsReal && f.Internet.Lossy)
            found.Add(Found.Problem($"{f.Internet.Lost} of {f.Internet.Sent} messages to the internet got lost", f.Router.Ms.Count > 0 ? "Your router answers fine, so the loss is on your provider's side. Games will stutter and rubber-band." : "Games will stutter and rubber-band.", "Restart the modem and router. If it stays, show this to your provider."));
        else if (f.Internet.Ms.Count >= 10 && f.Internet.Jitter > 20)
            found.Add(Found.Note($"The connection is uneven (it jumps by {f.Internet.Jitter:0} ms)", "Games and calls feel this more than downloads.", used.Wireless ? "Use a cable, or the 5 or 6 GHz Wi-Fi network." : "Pause downloads on other devices and test again."));
        else if (f.Internet.Ms.Count >= 10) found.Add(Found.Good("The connection is steady, with no losses that matter"));
        if (!used.Wireless && !used.Virtual && used.Speed is > 0 and <= 100_000_000)
            found.Add(Found.Note($"The cable connection runs at only {Speed(used.Speed)}", "Almost every PC and router can do 1 Gbps. A damaged or old cable is the usual reason.", "Try another cable (Cat 5e or newer) and another router port."));
    }

    static List<Found> Extras(Facts f, List<Found> found)
    {
        if (f.HostsBlocks.Count > 0) found.Add(Found.Note($"The hosts file blocks addresses Windows needs: {string.Join(", ", f.HostsBlocks.Take(3))}", "Updates or Windows' own internet check can fail because of this.", "Remove those lines from the hosts file if updates or the network icon don't work."));
        else if (f.HostsLines > 0) found.Add(Found.Note($"The hosts file redirects {f.HostsLines:N0} address{(f.HostsLines == 1 ? "" : "es")}", "Fine if you or an ad blocker set this. Those addresses can't be reached."));
        if (f.Proxy != null && f.ProxyAnswers) found.Add(Found.Note($"Web traffic goes through a proxy ({f.Proxy})", "Fine if you set this yourself."));
        if (f.Vpns.Count > 0) found.Add(Found.Note($"A VPN or virtual network is on: {string.Join(", ", f.Vpns.Take(3))}", "It can add delay. Turn it off and test again if something is slow or blocked."));
        return found;
    }

    static string Speed(long bits) => bits >= 1_000_000_000 ? $"{bits / 1e9:0.#} Gbps" : $"{bits / 1e6:0} Mbps";
    static string Span(TimeSpan t) { var m = Math.Abs(t.TotalMinutes); return m < 120 ? $"{m:0} minutes" : m < 2880 ? $"{m / 60:0} hours" : $"{m / 1440:0} days"; }

    // ------------------------------------------------------------------ measuring
    static readonly string[] PublicV4 = { "1.1.1.1", "8.8.8.8" }, PublicV6 = { "2606:4700:4700::1111", "2001:4860:4860::8888" };

    /// <summary>The public addresses to test with: IPv6 ones on a network that gives out nothing else.</summary>
    public static string[] Targets(Adapter used) => !used.HasV4 && used.HasV6 ? PublicV6 : PublicV4;

    public static async Task<Facts> MeasureAsync(Action<string> doing, CancellationToken token)
    {
        var f = new Facts();
        doing("Looking at your network adapters…");
        ReadAdapters(f);
        ReadServices(f); ReadProxy(f);
        try { ReadHosts(f, File.ReadAllLines(Path.Combine(Environment.SystemDirectory, "drivers", "etc", "hosts"))); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        var used = f.Adapters.FirstOrDefault(a => a.Gateways.Count > 0);
        if (used == null) return f;

        var targets = Targets(used);
        doing("Testing the router and the internet (about 15 seconds)…");
        (f.Router, f.Internet) = await PingBothAsync(used.Gateways[0], targets[0], 20, token);
        if (f.Router.Lossy || f.Internet.Lossy)
        {
            // routers and servers also drop pings on purpose, so real connections have to show the loss too
            doing("A few answers were missing. Checking with real connections…");
            f.LossIsReal = await LosesDataAsync(targets[0], token);
        }
        var second = f.Internet.Ms.Count > 0 ? f.Internet : (await PingBothAsync(null, targets[1], 4, token)).B;
        // some networks block pings but let everything else through
        f.InternetReached = f.Internet.Ms.Count > 0 || second.Ms.Count > 0 || await ConnectsAsync(targets[0], 443, token) || await ConnectsAsync(targets[1], 443, token);
        if (f.Internet.Ms.Count == 0) f.Internet = second;
        if (!f.InternetReached && targets == PublicV4 && used.HasV6)
            f.InternetReached = f.V4Down = await ConnectsAsync(PublicV6[0], 443, token) || await ConnectsAsync(PublicV6[1], 443, token);
        if (!f.InternetReached) return f;

        doing("Looking up website names…");
        var clock = Stopwatch.StartNew();
        // a made-up name in front would need a fresh lookup; these two are what Windows itself uses
        f.NamesWork = await ResolvesAsync("www.msftconnecttest.com", token) || await ResolvesAsync("www.microsoft.com", token);
        f.NamesMs = clock.Elapsed.TotalMilliseconds;
        foreach (var s in used.Dns.Distinct().Take(4)) f.Servers.Add((s, await AsksAsync(s, token) || await AsksAsync(s, token)));
        if (!f.NamesWork) { if (f.V4Down) targets = PublicV6; f.PublicDnsWorks = await AsksAsync(targets[0], token) || await AsksAsync(targets[1], token); return f; }

        doing("Opening a web page…");
        if (f.Proxy is { } p && p.Split(':') is [var host, var port] && int.TryParse(port, out var number)) f.ProxyAnswers = await ConnectsAsync(host, number, token);
        await WebAsync(f, token);
        return f;
    }

    /// <summary>This PC's own address on the connection Windows would use for the internet, or "". A UDP "connection" sends nothing.</summary>
    static string WayOut()
    {
        try { using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp); s.Connect(PublicV4[0], 53); return ((IPEndPoint)s.LocalEndPoint!).Address.ToString(); }
        catch (SocketException) { return ""; }
    }

    /// <summary>A real adapter is the better place to start than a VPN on top of it. With cable and Wi-Fi both connected, the one Windows uses comes first.</summary>
    internal static List<Adapter> InOrder(IEnumerable<Adapter> all, string wayOut) =>
        all.OrderBy(a => a.Virtual).ThenByDescending(a => a.Gateways.Count > 0).ThenByDescending(a => a.V4.Contains(wayOut)).ToList();

    /// <summary>The connection the internet goes through right now. <paramref name="tunnel"/>: a VPN is on top of it.</summary>
    internal static Adapter? Line(out bool tunnel)
    {
        tunnel = false;
        var f = new Facts();
        ReadAdapters(f);
        var ways = f.Adapters.Where(a => a.Gateways.Count > 0).ToList();
        var from = WayOut();
        if (from.Length == 0 || ways.FirstOrDefault(a => a.V4.Contains(from)) is not { } used) { tunnel = from.Length > 0; return ways.FirstOrDefault(a => !a.Virtual && a.Wireless) ?? ways.FirstOrDefault(); }
        if (!used.Virtual) return used;
        tunnel = true;
        return ways.FirstOrDefault(a => !a.Virtual && a.Wireless) ?? ways.FirstOrDefault(a => !a.Virtual) ?? used;
    }

    /// <summary>The router against the internet over this connection, and whether missing answers are real losses.</summary>
    internal static async Task<(Pings Router, Pings Internet, bool LossIsReal)> CompareAsync(Adapter used, CancellationToken token)
    {
        var target = Targets(used)[0];
        var (router, internet) = await PingBothAsync(used.Gateways[0], target, 20, token);
        return (router, internet, (router.Lossy || internet.Lossy) && await LosesDataAsync(target, token));
    }

    static readonly string[] VirtualWords = { "virtual", "hyper-v", "vmware", "vpn", "tap-", "wintun", "wireguard", "tailscale", "zerotier", "tunnel", "docker", "wsl", "npcap", "radmin", "hamachi" };

    static void ReadAdapters(Facts f)
    {
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            var ip = n.GetIPProperties();
            var v4 = ip.UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork).Select(a => a.Address.ToString()).ToList();
            var gateways = ip.GatewayAddresses.Select(g => g.Address).Where(g => !g.Equals(IPAddress.Any) && !g.Equals(IPAddress.IPv6Any))
                .OrderBy(g => g.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).Select(g => g.ToString()).ToList();
            var isVirtual = n.NetworkInterfaceType is NetworkInterfaceType.Tunnel or NetworkInterfaceType.Ppp || VirtualWords.Any(w => (n.Description + " " + n.Name).Contains(w, StringComparison.OrdinalIgnoreCase));
            if (n.NetworkInterfaceType == NetworkInterfaceType.Tunnel && v4.Count == 0) continue;   // Windows' own IPv6 helpers
            if (isVirtual) { if (gateways.Count > 0 || n.NetworkInterfaceType == NetworkInterfaceType.Ppp) f.Vpns.Add(n.Name); if (gateways.Count == 0) continue; }
            // fec0:… are placeholders Windows lists when no real IPv6 DNS server is set
            var dns = ip.DnsAddresses.Where(d => !d.IsIPv6SiteLocal).Select(d => d.ToString()).ToList();
            f.Adapters.Add(new(n.Name, n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211, isVirtual, n.Speed, v4, gateways, dns,
                ip.UnicastAddresses.Any(a => a.Address.AddressFamily == AddressFamily.InterNetworkV6 && !a.Address.IsIPv6LinkLocal)));
        }
        f.Adapters = InOrder(f.Adapters, WayOut());
    }

    static void ReadServices(Facts f)
    {
        try
        {
            var all = RepairVerdict.Services();
            foreach (var (name, display) in new[] { ("Dhcp", "DHCP Client"), ("Dnscache", "DNS Client"), ("nsi", "Network Store Interface") })
                if (all.TryGetValue(name, out var s) && s.State is not ("Running" or "Start Pending")) f.StoppedServices.Add(display);
        }
        catch (Exception ex) { Log.Error("Network diagnosis: services: " + ex.Message); }
    }

    static void ReadProxy(Facts f)
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings");
        if (k?.GetValue("ProxyEnable") is not 1 || k.GetValue("ProxyServer") is not string { Length: > 0 } server) return;
        // "host:port", or one per protocol: "http=host:port;https=host:port"
        var first = server.Split(';')[0];
        f.Proxy = first[(first.IndexOf('=') + 1)..].Replace("http://", "").TrimEnd('/');
    }

    static readonly string[] Needed = { "windowsupdate.com", "update.microsoft.com", "delivery.mp.microsoft.com", "msftconnecttest.com", "msftncsi.com", "download.microsoft.com" };

    public static void ReadHosts(Facts f, IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            var parts = line.Split('#')[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            foreach (var name in parts.Skip(1).Where(n => !n.Equals("localhost", StringComparison.OrdinalIgnoreCase)))
            {
                f.HostsLines++;
                if (Needed.Any(n => name.Equals(n, StringComparison.OrdinalIgnoreCase) || name.EndsWith("." + n, StringComparison.OrdinalIgnoreCase))) f.HostsBlocks.Add(name);
            }
        }
    }

    /// <summary>
    /// Pings two places in turn, never at the same moment: Windows mixes up replies when one program has several pings
    /// under way, and healthy connections then seem to lose some. Slowly too: routers and public servers start dropping
    /// pings that come faster than a few a second, which looks just like a bad line.
    /// </summary>
    static async Task<(Pings A, Pings B)> PingBothAsync(string? a, string b, int count, CancellationToken token)
    {
        var places = new[] { a, b };
        var ms = new[] { new List<double>(), new List<double>() };
        var sent = new int[2];
        var clock = Stopwatch.StartNew();
        using var ping = new Ping();
        // a bad line makes every try wait, so there is an end to it: what was measured by then is plenty
        for (var i = 0; i < count && clock.Elapsed < TimeSpan.FromSeconds(25); i++)
        {
            for (var p = 0; p < 2; p++)
            {
                token.ThrowIfCancellationRequested();
                // nothing at all after five tries: it doesn't answer, and waiting for the rest adds nothing
                if (places[p] is not { } address || sent[p] >= 5 && ms[p].Count == 0) continue;
                sent[p]++;
                try { var r = ping.Send(address, 1000); if (r.Status == IPStatus.Success) ms[p].Add(r.RoundtripTime); }
                catch (PingException) { }
            }
            if (i + 1 < count) await Task.Delay(700, token);
        }
        return (new(sent[0], ms[0]), new(sent[1], ms[1]));
    }

    /// <summary>
    /// Opens a row of real connections. When a packet of one gets lost, Windows waits a full second before it sends it
    /// again, so on a healthy line none takes that long.
    /// </summary>
    static async Task<bool> LosesDataAsync(string address, CancellationToken token)
    {
        var late = 0;
        for (var i = 0; i < 40 && late < 3; i++)
        {
            var clock = Stopwatch.StartNew();
            if (!await ConnectsAsync(address, 443, token) || clock.ElapsedMilliseconds >= 900) late++;
            await Task.Delay(60, token);
        }
        return late >= 2;
    }

    static async Task<bool> ConnectsAsync(string host, int port, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token); limit.CancelAfter(3000);
        try { using var c = new TcpClient(); await c.ConnectAsync(host, port, limit.Token); return true; }
        catch (Exception) when (!token.IsCancellationRequested) { return false; }
    }

    static async Task<bool> ResolvesAsync(string name, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token); limit.CancelAfter(8000);
        try { return (await Dns.GetHostAddressesAsync(name, limit.Token)).Length > 0; }
        catch (Exception) when (!token.IsCancellationRequested) { return false; }
    }

    /// <summary>One plain DNS question ("what is www.microsoft.com's address?"), sent straight to one server.</summary>
    public static byte[] Question(ushort id, string name)
    {
        var q = new List<byte> { (byte)(id >> 8), (byte)id, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
        foreach (var part in name.Split('.')) { q.Add((byte)part.Length); q.AddRange(System.Text.Encoding.ASCII.GetBytes(part)); }
        q.AddRange(new byte[] { 0, 0, 1, 0, 1 });
        return q.ToArray();
    }

    /// <summary>True for an answer to our question that isn't an error and holds at least one record.</summary>
    public static bool IsAnswer(byte[] reply, ushort id) =>
        reply.Length >= 12 && reply[0] == (byte)(id >> 8) && reply[1] == (byte)id && (reply[2] & 0x80) != 0 && (reply[3] & 0x0F) == 0 && (reply[6] | reply[7]) != 0;

    static async Task<bool> AsksAsync(string server, CancellationToken token)
    {
        if (!IPAddress.TryParse(server, out var ip)) return false;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token); limit.CancelAfter(2000);
        try
        {
            var id = (ushort)Random.Shared.Next(1, ushort.MaxValue);
            using var udp = new UdpClient(ip.AddressFamily);
            udp.Connect(ip, 53);
            await udp.SendAsync(Question(id, "www.microsoft.com"), limit.Token);
            return IsAnswer((await udp.ReceiveAsync(limit.Token)).Buffer, id);
        }
        catch (Exception) when (!token.IsCancellationRequested) { return false; }
    }

    static async Task WebAsync(Facts f, CancellationToken token)
    {
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(10) };
        try
        {
            using var r = await http.GetAsync("http://www.msftconnecttest.com/connecttest.txt", token);
            var text = await r.Content.ReadAsStringAsync(token);
            // Windows' own rule: an answer that isn't Microsoft's text means something in between answered
            f.Page = text.Trim() == "Microsoft Connect Test" ? Web.Ok : (int)r.StatusCode is >= 200 and < 400 or 511 ? Web.SignIn : Web.Failed;
            if (f.Page == Web.Ok && r.Headers.Date is { } date) f.ClockOff = DateTimeOffset.UtcNow - date;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException && !token.IsCancellationRequested) { f.Page = Web.Failed; }
        try
        {
            using var r = await http.SendAsync(new HttpRequestMessage(HttpMethod.Head, "https://www.microsoft.com/"), token);
            f.SecureWorks = true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException && !token.IsCancellationRequested) { f.SecureWorks = false; }
    }
}
