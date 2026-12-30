using System.Diagnostics;
using System.IO;
using System.Media;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using TrapShack.Core;
using TrapShack.Core.Gear;
using TrapShack.Tweaks;
using TrapShack.Ui;
using TrapShack.Ui.Gear;

namespace TrapShack.DryRun;

/// <summary>"Something stopped working?", the FPS check and "Test my gear".</summary>
static class GearChecks
{
    public static void Troubles(Action<bool, string> check, List<Tweak> all)
    {
        var byId = all.ToDictionary(t => t.Id);
        var tools = UtilityCatalog.Tools.Select(u => u.Id).ToHashSet();
        var list = Core.Troubles.All;
        check(list.Select(t => t.Key).Distinct().Count() == list.Length && list.Select(t => t.Title).Distinct().Count() == list.Length, "two problems share a name");
        foreach (var t in list)
        {
            check(t.Causes.Length > 0 && (t.Tools.Length > 0 || t.Open != null), $"{t.Key}: nothing to try");
            check(t.Causes.Select(c => c.Id).Distinct().Count() == t.Causes.Length, $"{t.Key}: a setting is listed twice");
            check(t.Open == null || t.OpenLabel.Length > 0, $"{t.Key}: its Windows page has no name");
            foreach (var id in t.Tools) check(tools.Contains(id), $"{t.Key}: there is no repair tool {id}");
            foreach (var c in t.Causes)
            {
                check(byId.TryGetValue(c.Id, out var s) && !s.OneShot, $"{t.Key}: {c.Id} isn't a setting that can be undone");
                check(c.Why.Length > 20 && c.Why.EndsWith('.'), $"{t.Key}: {c.Id} has no proper reason");
            }
        }
    }

    /// <summary>Debloat's two lists: nothing with a warning may be under Safe.</summary>
    public static void Debloat(Action<bool, string> check, List<Tweak> all)
    {
        var page = all.Where(t => PageDefs.KeyOf(t) == "debloat").ToList();
        foreach (var id in Catalog.DebloatSafe.Concat(Catalog.DebloatAdvanced)) check(page.Any(t => t.Id == id), $"{id} has a place on the Debloat page but isn't on it");
        check(page.Count(t => Catalog.DebloatList(t.Id) == "Tool") == 1, "the privacy tool has lost its box");
        foreach (var t in page.Where(t => t.Id != Catalog.DebloatTool)) check(Catalog.DebloatRank(t.Id) != int.MaxValue, $"{t.Id} has no place in Debloat's lists");
        check(Catalog.DebloatSafe[0] == "extra.restore-point", "the restore point isn't first");
        foreach (var list in new[] { "Safe", "Advanced" })
            check(page.Any(t => Catalog.DebloatList(t.Id) == list && !t.OneShot && t.Evaluate(Program.Pc()).Fit == Fit.Recommended), $"the recommended button on {list} would do nothing");
        var pcs = new[] { Program.Pc(), Program.Pc("Intel(R) Core(TM) i7-13700H", "Intel(R) UHD Graphics", true, 8), Program.Pc("Intel(R) Core(TM) i5-8400", "AMD Radeon RX 580", false, 8, false, 19045) };
        foreach (var t in page.Where(t => Catalog.DebloatList(t.Id) == "Safe"))
        {
            check(t.Risk == Risk.Safe, $"{t.Id} is marked advanced but listed under Safe");
            foreach (var pc in pcs) check(t.Evaluate(pc) is var v && v.Fit != Fit.Caution, $"{t.Id} is under Safe but warns: {v.Note}");
        }
    }

    public static void Fps(Action<bool, string> check)
    {
        FullSpeed.Slot A(string bank, string place) => new(bank, place, 8);
        int? Sticks(int places, params FullSpeed.Slot[] s) => FullSpeed.Channels(s.ToList(), places)?.Count;
        check(Sticks(4) == null, "no memory information is called fine");
        check(Sticks(4, A("P0 CHANNEL A", "DIMM 1")) == 1, "a single stick isn't noticed");
        check(Sticks(1, A("P0 CHANNEL A", "DIMM 1")) == null, "a board with one place is told to add a stick");
        check(Sticks(4, A("P0 CHANNEL A", "DIMM 1"), A("P0 CHANNEL B", "DIMM 1")) == 0, "a proper pair is called wrong");
        check(Sticks(4, A("P0 CHANNEL A", "DIMM 0"), A("P0 CHANNEL A", "DIMM 1")) == 1, "two sticks on one channel aren't noticed");
        check(Sticks(4, A("BANK 0", "DIMM_X"), A("BANK 1", "DIMM_Y")) == 0, "sticks that don't say their channel are called wrong");
        check(Sticks(4, new FullSpeed.Slot("", "", 0)) == null, "soldered memory is judged");

        const string amd = "AMD Ryzen 7 9800X3D 8-Core Processor", nv = "NVIDIA GeForce RTX 5080";
        const ulong small = 256UL << 20, big = 16UL << 30;
        List<Found>? Bar(string card, ulong bytes, string cpu = amd, bool laptop = false, bool bios = false) => FullSpeed.Resizable(new() { new(card, bytes) }, cpu, laptop, bios);
        check(Bar(nv, big)?.Count == 0, "Resizable BAR on isn't recognised");
        check(Bar(nv, small)?.Count == 1, "Resizable BAR off isn't noticed");
        check(Bar(nv, 0) == null, "an unknown window is called off");
        check(Bar("NVIDIA GeForce GTX 1060", small) == null, "a card that can't do it is told to turn it on");
        check(Bar("AMD Radeon RX 7800 XT", small)?.Count == 1 && Bar("Intel(R) Arc(TM) B580 Graphics", small, "Intel(R) Core(TM) i5-13600K")?.Count == 1, "AMD or Intel cards aren't judged");
        check(Bar(nv, small, laptop: true) == null, "a laptop is told to change its BIOS");
        check(Bar(nv, small, bios: true)![0].Fix!.Contains("Don't just turn off CSM"), "someone in BIOS mode isn't warned");
        foreach (var (cpu, can) in new[] { (amd, true), ("AMD Ryzen 5 3600 6-Core Processor", true), ("AMD Ryzen 5 2600 Six-Core Processor", false), ("Intel(R) Core(TM) i7-7700K CPU @ 4.20GHz", false), ("Intel(R) Core(TM) i5-10400F CPU @ 2.90GHz", true), ("Intel(R) Core(TM) Ultra 7 265K", true) })
            check(FullSpeed.ProcessorTakesIt(cpu) == can, $"Resizable BAR on {cpu} should be {can}");

        FullSpeed.Check C(params Found[]? f) => new("k", "n", "", f?.ToList());
        var note = Found.Note("x", "y", "z") with { Key = "speed:a" };
        check(FpsPage.Count(new() { C(), C(note) }, Array.Empty<string>()) == 1 && FpsPage.Count(new() { C(), C(note) }, new[] { "speed:a" }) == 0, "hidden lines are still counted");
        // a BIOS setting only changes with a restart: what was read before it is not shown as if it were now
        var at = new DateTime(2026, 6, 1, 12, 0, 0);
        check(Age.BeforeRestart(at.AddHours(-2), at, 3_600_000) && !Age.BeforeRestart(at.AddMinutes(-30), at, 3_600_000), "a result from before the restart is still trusted");
        check(FpsPage.Count(new() { C(null), C(null) }, Array.Empty<string>()) == -1, "a PC where nothing can be judged reads as all good");
    }

    public static void Gear(Action<bool, string> check)
    {
        // mouse
        List<double> Every(double ms, int n, double from = 0) => Enumerable.Range(0, n).Select(i => from + i * ms).ToList();
        foreach (var hz in new[] { 125, 500, 1000, 8000 })
        {
            var t = Every(1000.0 / hz, hz / 4);
            check(MouseMeter.StepOf(MouseMeter.RateOf(t, t[^1])) == hz, $"a {hz} Hz mouse reads as {MouseMeter.RateOf(t, t[^1]):0}");
        }
        var moving = Every(1, 100);
        check(MouseMeter.RateOf(moving, moving[^1] + 100) == 0 && MouseMeter.RateOf(Every(1, 5), 5) == 0, "a resting mouse has a rate");
        check(Math.Abs(MouseMeter.RateOf(Every(1, 50).Concat(Every(1, 120, 130)).ToList(), 249) - 1000) < 1, "a pause lowers the rate");
        check(MouseMeter.StepOf(720) == 0 && MouseMeter.StepOf(0) == 0, "a rate between two steps is rounded to one");
        check(MouseMeter.Bounced(8) && !MouseMeter.Bounced(60) && !MouseMeter.Bounced(-1), "a fast finger counts as a worn button, or the other way round");

        // keyboard: the messages Windows sends
        long K(int scan, bool ext = false) => (long)scan << 16 | (ext ? 1L << 24 : 0) | 1;
        foreach (var (l, want, what) in new[] { (K(0x1E), 0x1E, "A"), (K(0x48, true), 0x148, "Up"), (K(0x48), 0x48, "8 on the number pad"), (K(0x2A, true), 0, "the Shift the keyboard adds itself"), (K(0x36, true), 0x36, "right Shift"),
            (K(0x45), 0x45, "Pause"), (K(0x45, true), 0x145, "Num Lock"), (K(0x46, true), 0x45, "Ctrl+Pause"), (K(0x54), 0x137, "Alt+Print Screen"), (K(0x1C, true), 0x11C, "Enter on the number pad") })
            check(KeyboardView.CodeOf(l) == want, $"{what} is read as {KeyboardView.CodeOf(l):X}");

        // controller
        var still = Enumerable.Range(0, 100).Select(i => (0.03 + i % 2 * 0.002, -0.04)).ToList();
        check(PadReader.RestOf(still) is { } r && Math.Abs(r - 0.0512) < 0.001, "a resting stick is measured wrong");
        check(PadReader.RestOf(still.Append((0.5, 0)).ToList()) == null, "a moved stick is measured");
        check(PadReader.DeadzoneFor(0.114) == 14, "the deadzone is wrong");
        check(GearPage.SayDrift(new(0.03, 0.04), true).Contains("normal") && GearPage.SayDrift(new(0.03, 0.12), true).Contains("little drift") && GearPage.SayDrift(new(0.3, 0.02), true).Contains("worn"), "a drift is judged wrong");
        check(GearPage.SayDrift(new(0.03, null), false).Contains("normal") && GearPage.SayDrift(new(0.03, null), true).Contains("moved") && GearPage.SayDrift(null, true).Contains("didn't answer"), "a controller without a readable right stick can't be measured");

        // screen
        var signals = Every(1000 / 143.98, 280);
        check(Math.Abs(ScreenMeter.RateOf(signals) - 143.98) < 0.01, "a screen's rate is off");
        signals.RemoveAt(100); signals.RemoveAt(180);
        check(Math.Abs(ScreenMeter.RateOf(signals) - 143.98) < 0.01, "a missed signal changes a screen's rate");
        check(GearPage.SayScreen(144, 143.98, 144, 0).Contains("rate it is set to") && GearPage.SayScreen(144, 60, 60, 0).Contains("runs at 60") && !GearPage.SayScreen(0, 0, 0, 0).Contains("Hz"), "a screen is judged wrong");
        check(GearPage.SayScreen(180, 180, 360, 0).Contains("Another screen") && GearPage.SayScreen(360, 360, 300, 0.17).Contains("not from the screen"), "a screen is blamed for the test's own gaps");

        // sound
        foreach (var (l, rr) in new[] { (true, false), (false, true), (true, true) })
        {
            var wav = TestTone.Make(l, rr);
            var s = MemoryMarshal.Cast<byte, short>(wav.AsSpan(44)).ToArray();
            int left = s.Where((_, i) => i % 2 == 0).Max(v => Math.Abs((int)v)), right = s.Where((_, i) => i % 2 == 1).Max(v => Math.Abs((int)v));
            check(left > 0 == l && right > 0 == rr && Math.Max(left, right) < 8000, $"the sound for {(l ? "left " : "")}{(rr ? "right" : "")} is on the wrong side or too loud");
            using var p = new SoundPlayer(new MemoryStream(wav));
            p.Load();   // only reads it, plays nothing
            check(p.IsLoadCompleted && BitConverter.ToInt32(wav, 4) == wav.Length - 8, "the sound isn't a proper file");
        }
        check(MicMeter.LevelOf(new short[100]) == 0 && MicMeter.LevelOf(Enumerable.Repeat(short.MaxValue, 100).ToArray()) > 0.99 && Math.Abs(MicMeter.LevelOf(Enumerable.Repeat((short)1036, 100).ToArray()) - 0.5) < 0.01, "the microphone's level is off");
        check(GearPage.SayMic(null, 0).Contains("silence") && GearPage.SayMic(null, 0.7).Contains("works") && GearPage.SayMic("No microphone was found.", 0).StartsWith("No microphone"), "a microphone is judged wrong");
        check(Catalog.Build().Any(t => GearPage.SayMic(null, 0).Contains(t.Title)), "the microphone advice names a setting that doesn't exist");
    }

    // ------------------------------------------------------------------ on this PC

    /// <summary>Answers only what the gear page asks for; anything else would stop the test.</summary>
    public class Host : DispatchProxy
    {
        public Window Win = null!;
        readonly Settings _cfg = new();   // never saved
        protected override object? Invoke(MethodInfo? m, object?[]? args) => m!.Name == "get_Win" ? Win : m.Name == "get_Cfg" ? _cfg : throw new NotSupportedException(m.Name);
    }

    [DllImport("user32.dll")] static extern void mouse_event(uint flags, int x, int y, uint data, IntPtr extra);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w, out ScreenMeter.RECT r);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc proc, IntPtr p);
    delegate bool MonitorProc(IntPtr m, IntPtr dc, ref ScreenMeter.RECT r, IntPtr p);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr w, int what, ref int value, int size);

    /// <summary>
    /// The page for real, off the screen: the keyboard gets made-up messages, the mouse is nudged back and forth by one dot.
    /// The microphone isn't opened and nothing is played.
    /// </summary>
    public static int Real()
    {
        Log.Dir = Directory.CreateTempSubdirectory("ts-gear-").FullName;
        Assembly.SetEntryAssembly(typeof(App).Assembly);
        App.LayoutTest = true;
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.InitializeComponent();
        app.Dispatcher.BeginInvoke(async () => { try { await Live(); } catch (Exception ex) { Console.WriteLine("STOPPED: " + ex); } app.Shutdown(); });
        app.Run();
        foreach (var f in Directory.GetFiles(Log.Dir)) Console.WriteLine("log: " + File.ReadAllText(f));
        return 0;
    }

    static async Task Live()
    {
        var threads = Process.GetCurrentProcess().Threads.Count;
        var page = new GearPage();
        var w = new Window { Content = page, Left = -8000, Top = 0, Width = 1400, Height = 850, ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None };
        var host = DispatchProxy.Create<IPageHost, Host>();
        ((Host)(object)host).Win = w;
        page.Init(host);
        w.Show();
        await Task.Delay(400);
        string T(string name) => ((TextBlock)page.FindName(name)).Text;
        async Task Go(string title, int ms) { Rail(page, title).IsChecked = true; await Task.Delay(ms); }

        var meter = (MouseMeter)typeof(GearPage).GetField("_mouse", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(page)!;
        meter.Active = true;
        await Task.Run(() => { var c = Stopwatch.StartNew(); long n = 0; while (c.ElapsedMilliseconds < 1500) if (c.Elapsed.TotalMilliseconds > n) { mouse_event(1, n % 2 == 0 ? 1 : -1, 0, 0, IntPtr.Zero); n++; } });
        Console.WriteLine($"mouse, nudged 1000 times a second: now {T("MouseNow")}, highest {T("MouseMost")}, set to about {T("MouseSet")}");

        await Go("Keyboard", 200);
        ((Button)page.FindName("KeysBtn")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        bool Send(int msg, int vk, int scan, bool ext = false, bool again = false, int time = 1)
        {
            var m = new MSG { hwnd = new WindowInteropHelper(w).Handle, message = msg, wParam = vk, lParam = (IntPtr)((long)scan << 16 | (ext ? 1L << 24 : 0) | (again ? 1L << 30 : 0) | 1), time = time };
            return ComponentDispatcher.RaiseThreadMessage(ref m);
        }
        var swallowed = Send(0x100, 0x41, 0x1E) & Send(0x100, 0x41, 0x1E, again: true) & Send(0x100, 0x09, 0x0F) & Send(0x100, 0x20, 0x39);
        Console.WriteLine($"keyboard: A, Tab and Space held: works {T("KeysSeen")}, held {T("KeysHeld")}, most {T("KeysMost")}, kept from the app: {swallowed}");
        Send(0x101, 0x41, 0x1E); Send(0x101, 0x09, 0x0F); Send(0x101, 0x20, 0x39);
        Send(0x100, 0x11, 0x1D, time: 50); Send(0x104, 0x12, 0x38, true, time: 50);
        Console.WriteLine($"keyboard: AltGr counts as one key: works {T("KeysSeen")} (4), held {T("KeysHeld")} (1)");
        Send(0x105, 0x12, 0x38, true);
        Console.WriteLine($"keyboard: Alt+F4 is left alone: {!Send(0x104, 0x73, 0x3E)}");
        Send(0x100, 0x1B, 1); Send(0x101, 0x1B, 1); Send(0x100, 0x1B, 1);
        Console.WriteLine($"keyboard: Esc twice stops: {!Send(0x100, 0x42, 0x30)}, button says {((Button)page.FindName("KeysBtn")).Content}");

        await Go("Controller", 1500);
        Console.WriteLine($"controller: {T("PaneTitle")}, shown: {((UIElement)page.FindName("PadLive")).IsVisible}");
        if (((UIElement)page.FindName("PadLive")).IsVisible) { ((Button)page.FindName("DriftBtn")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); await Task.Delay(3600); Console.WriteLine("  " + T("DriftSaid")); }
        await Go("Screen", 4500);
        Console.WriteLine($"screen: {T("ScreenSize")}, set to {T("ScreenSet")}, really {T("ScreenReal")}, drawn {T("ScreenDrawn")}\n  {T("ScreenSaid")}");
        await Go("Sound & mic", 300);
        Console.WriteLine("sound: " + T("MicSaid"));
        w.Hide();
        await Task.Delay(700);
        Console.WriteLine($"left the page: threads of ours still running: {string.Join(", ", new[] { "_mouse", "_pad", "_mic" }.Where(f => typeof(GearPage).GetField(f, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(page) != null).DefaultIfEmpty("none"))} ({threads} threads before, {Process.GetCurrentProcess().Threads.Count} after)");

        var areas = new List<ScreenMeter.RECT>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr _, IntPtr _, ref ScreenMeter.RECT r, IntPtr _) => { areas.Add(r); return true; }, IntPtr.Zero);
        foreach (var a in areas)
        {
            var s = new SolidScreens(a) { ShowActivated = false };
            s.SourceInitialized += (_, _) => { var on = 1; DwmSetWindowAttribute(new WindowInteropHelper(s).Handle, 13, ref on, 4); };   // never actually visible
            s.Show();
            await Task.Delay(250);
            var h = new WindowInteropHelper(s).Handle;
            GetWindowRect(h, out var r);
            var on = ScreenMeter.On(h);
            var real = await Task.Run(() => ScreenMeter.Measure(on!.Value.Device, 1500, default));
            Console.WriteLine($"plain colours on {a.Right - a.Left} x {a.Bottom - a.Top} at {VisualTreeHelper.GetDpi(s).DpiScaleX:0.00}: covers it exactly: {r.Equals(a)}; set to {on!.Value.Hz} Hz, really {real:0.00}");
            s.Close();
        }
        w.Close();
    }

    static RadioButton Rail(DependencyObject at, string title)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++)
        {
            var c = VisualTreeHelper.GetChild(at, i);
            if (c is RadioButton { DataContext: RailVM r } b && r.Title == title) return b;
            if (Rail(c, title) is { } found) return found;
        }
        return null!;
    }
}
