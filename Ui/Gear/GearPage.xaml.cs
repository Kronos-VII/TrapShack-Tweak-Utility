using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using TrapShack.Core;
using TrapShack.Core.Gear;

namespace TrapShack.Ui.Gear;

/// <summary>
/// Test my gear: mouse, keyboard, controller, screen and sound. It only watches and listens while the page is open and the app is
/// in front and changes nothing. It keeps only the outcome ("1000 Hz"): not which keys were pressed, not what the microphone heard.
/// </summary>
public partial class GearPage : UserControl
{
    static readonly (string Key, string Title, string Glyph, string Desc)[] Tests =
    {
        ("mouse", "Mouse", "\uE962", "Move it in quick circles on this page to see how often it really reports"),
        ("keys", "Keyboard", "\uE765", "Press every key once. A key that doesn't light up isn't coming through"),
        ("pad", "Controller", "\uE7FC", "Move both sticks and press every button"),
        ("screen", "Screen", "monitor", "The screen's true refresh rate, how motion looks, and dead pixels"),
        ("sound", "Sound & mic", "\uE767", "Left and right, and how your microphone sounds to others"),
    };

    IPageHost? _host;
    string _key = "mouse";
    bool _building, _open;
    /// <summary>The mouse and keyboard tests are waiting for exactly the buttons and keys that go back a page elsewhere.</summary>
    internal bool TestsButtons => IsVisible && _key is "mouse" or "keys";
    readonly DispatcherTimer _timer = new(DispatcherPriority.Render);

    public GearPage()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => Tick();
        Motion.Measured += OnDrawn;
        Map.Chosen += s => { if (!_open) return; _pick = s.Device; _moved = true; TickScreen(); };
        IsVisibleChanged += (_, _) => { if (IsVisible) Open(); else Close(); };
    }

    public void Init(IPageHost host)
    {
        _host = host;
        Keys.KeySize = host.Cfg.KeyboardSize;
        ShowSizes();
        ShowRail();
        ShowPane();
        host.Win.Activated += (_, _) => Front(true);
        host.Win.Deactivated += (_, _) => Front(false);
        host.Win.Closed += (_, _) => Close();
        host.Win.StateChanged += (_, _) => { if (host.Win.WindowState == WindowState.Minimized) Close(); else if (IsVisible) Open(); };
        host.Win.LocationChanged += (_, _) => { if (_open && _key == "screen") _moved = true; };
    }

    // ------------------------------------------------------------------ opening and closing a test

    void ShowRail()
    {
        _building = true;
        Rail.ItemsSource = _rail = Tests.Select(t => new RailVM { Key = t.Key, Title = t.Title, Glyph = t.Glyph, Selected = t.Key == _key, Count = Runs.GetValueOrDefault(t.Key)?.How ?? "Not tested" }).ToList();
        _building = false;
    }

    List<RailVM> _rail = new();
    Dictionary<string, ToolRun>? _example;
    Dictionary<string, ToolRun> Runs => _example ?? _host?.Cfg.GearRuns ?? new();

    /// <summary>Remembers how a part did, and shows it under its name.</summary>
    void Keep(string part, string? how)
    {
        if (how == null || _host == null || MainWindow.CheckMode) return;
        _host.Cfg.GearRuns[part] = new(DateTime.Now, how);
        _host.Cfg.Save();
        if (_rail.FirstOrDefault(r => r.Key == part) is { } chip) chip.Count = how;
        if (part == _key) ShowLast();
    }

    void ShowLast()
    {
        var last = Runs.GetValueOrDefault(_key);
        LastBox.Visibility = last == null ? Visibility.Collapsed : Visibility.Visible;
        LastHow.Text = last?.How ?? "";
        LastAt.Text = last == null ? "" : "Tested " + Words.Day(last.At);
    }

    /// <summary>The mouse in a word. Only when it was moved fast and steadily enough to tell, or when a button clicks twice by itself.</summary>
    public static string? MouseWord(List<double> rates, int doubles)
    {
        if (doubles > 0) return "Clicks double";
        var step = rates.Count < 30 ? 0 : MouseMeter.StepOf(MouseMeter.Typical(rates));
        return step > 0 && MouseMeter.StepOf(rates.Max()) == step ? $"{step} Hz" : null;
    }

    public static string? DriftWord(Rest? rest, bool hasRight) =>
        rest is not { Left: { } left } r || hasRight && r.Right == null ? null : Math.Max(left, r.Right ?? 0) switch { < 0.08 => "No drift", < 0.2 => "A little drift", _ => "Drifts" };

    public static string MicWord(string? problem, double loudest) =>
        problem != null ? "Mic not working" : loudest <= 0 ? "Mic is silent" : loudest < 0.35 ? "Mic is quiet" : loudest > 0.97 ? "Mic too loud" : "Mic works";

    void OnRailChecked(object sender, RoutedEventArgs e)
    {
        if (_building || ((FrameworkElement)sender).DataContext is not RailVM r || r.Key == _key) return;
        Close();
        _key = r.Key;
        ShowPane();
        Open();
        Scroller.ScrollToTop();
        Fx.Appear(Scroller);
    }

    void ShowPane()
    {
        var t = Tests.First(x => x.Key == _key);
        PaneGlyph.Glyph = t.Glyph; PaneTitle.Text = t.Title; PaneDesc.Text = Words.Line(t.Desc);
        foreach (var (key, pane) in new[] { ("mouse", MousePane), ("keys", KeysPane), ("pad", PadPane), ("screen", ScreenPane), ("sound", SoundPane) })
            pane.Visibility = key == _key ? Visibility.Visible : Visibility.Collapsed;
        ShowLast();
        AgainBtn.Visibility = _key is "mouse" or "keys" or "pad" ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Starts the test that is showing. Only one runs at a time, and only while you can see it.</summary>
    void Open()
    {
        if (_open || _host == null || MainWindow.CheckMode) return;
        _open = true;
        try
        {
            switch (_key)
            {
                case "mouse": ClearMouse(); _mouse = new MouseMeter { Active = _host.Win.IsActive, Over = MousePane.IsMouseOver }; Every(100); break;
                case "keys": Keys.Clear(); ShowKeys(); break;
                case "pad": _pad = new PadReader(); ShowDrift(null); Every(16); break;
                case "screen": _moved = true; Every(500); Tick(); break;
                case "sound": ShowMic(); Every(50); break;
            }
        }
        catch (Exception ex) { Log.Error($"Gear test {_key}: {ex}"); }
    }

    void Every(int ms) { _timer.Interval = TimeSpan.FromMilliseconds(ms); _timer.Start(); }

    void Close()
    {
        if (!_open) return;
        _open = false;
        _timer.Stop();
        if (_key == "mouse") Keep("mouse", MouseWord(_rates, _bounces.Sum()));
        if (_key == "keys" && Keys.Seen >= 10) Keep("keys", $"{Keys.Seen} keys work");
        _mouse?.Dispose(); _mouse = null;
        StopKeys();
        _pad?.Dispose(); _pad = null;
        Motion.Stop(); _measure?.Cancel(); _measure = null; _device = _pick = _home = null; _names = null;
        _mic?.Dispose(); _mic = null; _heard = null; _levels = Array.Empty<float>(); MicWave.Set(_levels);
        Silence(); Headset.Clear();
    }

    void Front(bool front)
    {
        if (_mouse != null) { _mouse.Active = front; if (!front) Array.Clear(_down); }
        if (!front) { Keys.LetGo(); if (_keysOn) StopKeys(); if (_mic is { Running: true }) _mic.Stop(); }   // nothing listens in the background
    }

    void Tick()
    {
        if (!_open) return;
        switch (_key)
        {
            case "mouse": TickMouse(); break;
            case "pad": TickPad(); break;
            case "screen": TickScreen(); break;
            case "sound": TickSound(); TickMic(); break;
        }
    }

    void OnAgain(object sender, RoutedEventArgs e)
    {
        switch (_key)
        {
            case "mouse": ClearMouse(); break;
            case "keys": Keys.Clear(); ShowKeys(); break;
            case "pad": Pad.Clear(); ShowDrift(null); break;
        }
    }

    // ------------------------------------------------------------------ mouse

    MouseMeter? _mouse;
    readonly List<double> _rates = new();
    readonly int[] _clicks = new int[5], _bounces = new int[5];
    readonly bool[] _down = new bool[5];
    double _most;
    int _way, _wayFor;

    void ClearMouse()
    {
        _rates.Clear(); _most = 0; Array.Clear(_clicks); Array.Clear(_bounces); Array.Clear(_down);
        if (_mouse != null) { _mouse.Presses.Clear(); _mouse.Wheel = 0; _mouse.Turned(); }
        _way = _wayFor = 0;
        MouseGraph.Clear();
        ShowMouse(0, 0);
    }

    void TickMouse()
    {
        if (_mouse == null) return;
        _mouse.Over = MousePane.IsMouseOver;
        while (_mouse.Presses.TryDequeue(out var p))
        {
            _down[p.Button] = p.Down;
            if (p.Down) { _clicks[p.Button]++; if (p.Bounced) _bounces[p.Button]++; }
        }
        var rate = _mouse.Rate();
        if (rate > 0) { _rates.Add(rate); if (_rates.Count > 600) _rates.RemoveAt(0); _most = Math.Max(_most, rate); }
        MouseGraph.Add(rate);
        // the arrow stays a moment, or a single step would only flash by
        if (_mouse.Turned() is not 0 and var way) (_way, _wayFor) = (way, 3); else if (_wayFor > 0 && --_wayFor == 0) _way = 0;
        ShowMouse(rate, _mouse.Wheel);
    }

    void ShowMouse(double rate, int wheel)
    {
        MouseNow.Text = $"{rate:0} Hz";
        MouseMost.Text = $"{_most:0} Hz";
        MouseWheelText.Text = wheel.ToString();
        var typical = _rates.Count < 10 ? 0 : MouseMeter.Typical(_rates);
        var step = MouseMeter.StepOf(typical);
        MouseSet.Text = typical == 0 ? "Keep moving" : step > 0 ? $"{step} Hz" : $"{typical:0} Hz";
        MouseLook.Set(_clicks, _bounces, _down, wheel, _way);
        var worn = Enumerable.Range(0, 5).Where(b => _bounces[b] > 0).Select(b => MouseView.Names[b].ToLowerInvariant()).ToList();
        MouseSaid.Text = worn.Count > 0
            ? $"The {string.Join(" and ", worn)} button clicked twice within {MouseMeter.BounceMs:0} ms, faster than a finger can. If it keeps happening with single clicks, its switch is worn: check the warranty, or raise the debounce time in the mouse's own software."
            : "The rate drops when you move slowly, so go fast. If it stays far below what the mouse is sold with, look in its own software, try another USB port, or move a wireless receiver closer. "
              + "Then click each button over this page: one that clicks twice by itself is counted as double.";
    }

    // ------------------------------------------------------------------ keyboard

    bool _keysOn, _ctrlSeen;
    int _ctrlTime, _ctrlMost;
    long _escAt;

    void OnKeysStart(object sender, RoutedEventArgs e)
    {
        if (_keysOn) { StopKeys(); return; }
        if (!_open) return;
        _keysOn = true; _escAt = 0;
        ComponentDispatcher.ThreadFilterMessage += OnKeyMessage;
        ShowKeys();
    }

    void StopKeys()
    {
        if (_keysOn) ComponentDispatcher.ThreadFilterMessage -= OnKeyMessage;
        _keysOn = false;
        Keys.LetGo();
        ShowKeys();
    }

    /// <summary>
    /// Sees the app's own key messages before anything else in the app does, so Tab, Space and the app's shortcuts light up
    /// instead of doing something. Keys pressed in other programs never come by here. Alt+F4 still closes the app.
    /// </summary>
    void OnKeyMessage(ref MSG m, ref bool handled)
    {
        if (m.message is not (0x100 or 0x101 or 0x104 or 0x105)) return;
        var info = m.lParam.ToInt64();
        var code = KeyboardView.CodeOf(info);
        var down = m.message is 0x100 or 0x104;
        if (m.message == 0x104 && (int)m.wParam == 0x73) return;   // Alt+F4
        handled = true;
        if (!down) { Keys.Up(code); ShowKeys(); return; }
        if ((info & 1L << 30) != 0) return;   // it is only being held
        // AltGr presses Ctrl as well, at the very same moment
        if (code == 0x138 && _ctrlTime == m.time) Keys.Forget(0x1D, _ctrlSeen, _ctrlMost);
        if (code == 0x1D) { _ctrlTime = m.time; _ctrlSeen = Keys.HasSeen(code); _ctrlMost = Keys.Most; }
        Keys.Down(code, KeyboardView.NameFrom(info));
        if (code == 1)
        {
            var now = Environment.TickCount64;
            if (now - _escAt < 700) { StopKeys(); return; }
            _escAt = now;
        }
        ShowKeys();
    }

    void ShowSizes()
    {
        _building = true;
        KeySizes.ItemsSource = KeyboardView.Sizes.Select(s => new RailVM { Key = s.Name, Title = s.About, Selected = s.Name == Keys.KeySize }).ToList();
        _building = false;
    }

    void OnKeySize(object sender, RoutedEventArgs e)
    {
        if (_building || ((FrameworkElement)sender).DataContext is not RailVM r || r.Key == Keys.KeySize) return;
        Keys.KeySize = r.Key;
        ShowKeys();
        if (_host == null || MainWindow.CheckMode) return;
        _host.Cfg.KeyboardSize = r.Key;
        _host.Cfg.Save();
    }

    void ShowKeys()
    {
        KeysSeen.Text = Keys.Seen.ToString(); KeysHeld.Text = Keys.Held.ToString(); KeysMost.Text = Keys.Most.ToString();
        KeysBtn.Content = _keysOn ? "Stop" : "Start";
        var others = Keys.Others.Count > 0 ? $" Also working: {string.Join(", ", Keys.Others.Take(8))}." : "";
        if (Keys.NotShown > 0) others += $" {Words.Count(Keys.NotShown, "key")} came through that this size doesn't have.";
        KeysSaid.Text = (_keysOn
            ? "Press every key once, then hold as many as you can. Esc twice stops. The Fn key, and special keys that only its own software knows, can't be seen by any app."
            : Keys.Seen == 0 ? "While the test runs, keys only light up here and do nothing else in the app. The Windows key still opens Start. Which keys you press isn't kept."
            : Keys.Most < 6 ? $"{Keys.Most} keys at once is the most that was seen. Cheap keyboards stop at a few. Hold six or more to find its limit."
            : $"{Keys.Most} keys at once came through, which is enough for any game.") + others;
    }

    // ------------------------------------------------------------------ controller

    PadReader? _pad;
    bool _measuring;

    void TickPad()
    {
        var s = _pad?.State;
        var here = s != null;
        PadNone.Visibility = here ? Visibility.Collapsed : Visibility.Visible;
        PadLive.Visibility = here ? Visibility.Visible : Visibility.Collapsed;
        PaneTitle.Text = s?.Name ?? "Controller";
        ShakeBtn.Visibility = _pad?.CanShake == true ? Visibility.Visible : Visibility.Collapsed;
        Pad.Set(s);
    }

    async void OnShake(object sender, RoutedEventArgs e)
    {
        if (_pad is not { } pad || _measuring) return;
        _measuring = true; DriftBtn.IsEnabled = ShakeBtn.IsEnabled = false;
        try
        {
            var ok = await pad.ShakeAsync(said => { if (_pad == pad) DriftSaid.Text = said; });
            if (_pad == pad) DriftSaid.Text = ok ? "Felt both? Then both motors work. If one stayed still, charge the controller and try again. If it still doesn't move, that motor is worn out."
                                                 : "The controller didn't take the vibration. Wake it up and try again.";
        }
        finally { _measuring = false; DriftBtn.IsEnabled = ShakeBtn.IsEnabled = true; }
    }

    async void OnDrift(object sender, RoutedEventArgs e)
    {
        if (_pad is not { } pad || _measuring) return;
        _measuring = true; DriftBtn.IsEnabled = ShakeBtn.IsEnabled = false;
        DriftSaid.Text = "Hands off the sticks for three seconds…";
        try
        {
            await Task.Delay(700);   // time to let go
            var rest = await pad.MeasureRestAsync();
            if (_pad == pad) { ShowDrift(rest, true); Keep("pad", DriftWord(rest, pad.State?.RightStick ?? true)); }
        }
        finally { _measuring = false; DriftBtn.IsEnabled = ShakeBtn.IsEnabled = true; }
    }

    void ShowDrift(Rest? rest, bool measured = false) => DriftSaid.Text = !measured
        ? "Puts a number on stick drift. Put the controller down first, so that nothing touches the sticks." : SayDrift(rest, _pad?.State?.RightStick ?? true);

    /// <summary>What a measurement means. Every stick rests a little off the middle; games ignore the first few percent.</summary>
    public static string SayDrift(Rest? rest, bool hasRight)
    {
        if (rest is not { } r) return "The controller didn't answer for long enough. Wake it up and try again.";
        if (r.Left == null || hasRight && r.Right == null) return "A stick moved meanwhile. Put the controller down and try again.";
        var worst = Math.Max(r.Left.Value, r.Right ?? 0);
        var said = $"At rest the left stick is {r.Left * 100:0.0}% off the middle" + (r.Right is { } right ? $", the right one {right * 100:0.0}%. " : ". ");
        return said + (worst < 0.08 ? "That is normal: games ignore this much."
            : worst < 0.2 ? $"That is a little drift. A deadzone of {PadReader.DeadzoneFor(worst)}% in your games hides it."
            : $"That stick drifts. A deadzone of {PadReader.DeadzoneFor(worst)}% hides it for now, but the stick is worn: clean it, or check the warranty.");
    }

    // ------------------------------------------------------------------ screen

    CancellationTokenSource? _measure;
    string? _device;
    int _set;
    double _real, _drawn, _missed;
    bool _moved;

    /// <summary>Follows the window to another screen, or a new refresh rate.</summary>
    void TickScreen()
    {
        if (!_moved && _device != null && Environment.TickCount64 % 4000 > 520) return;
        _moved = false;
        if (ScreenMeter.On(new WindowInteropHelper(_host!.Win).Handle) is not { } here) { ScreenSize.Text = ScreenSet.Text = ScreenReal.Text = "Can't tell"; return; }
        if (here.Device != _home) { _home = here.Device; _pick = null; }
        var all = ScreenMeter.All(NameOf);
        var other = all.FirstOrDefault(x => x.Device == _pick && x.Device != _home);
        if (other == null) _pick = null;
        (string Device, int Width, int Height, int Hz, ScreenMeter.RECT Area) s = other == null ? here
            : (other.Device, other.Area.Right - other.Area.Left, other.Area.Bottom - other.Area.Top, other.Hz, other.Area);
        _chosen = s.Area;
        ShowMap(all, s.Device);
        if (s.Device == _device && s.Hz == _set) return;
        (_device, _set, _real) = (s.Device, s.Hz, 0);
        ScreenSize.Text = $"{s.Width} x {s.Height}";
        ScreenSet.Text = s.Hz > 0 ? $"{s.Hz} Hz" : "Not said";
        ScreenReal.Text = "Measuring";
        ScreenDrawn.Text = other == null ? "Measuring" : "Other screen";
        (_drawn, _missed) = (0, 0);
        Motion.Stop(); Motion.Start(here.Hz > 0 ? here.Hz : 60);
        _ = MeasureAsync(s.Device);
        SayScreen();
    }

    async Task MeasureAsync(string device)
    {
        _measure?.Cancel();
        var stop = _measure = new CancellationTokenSource();
        double real = 0;
        // a thread of its own: it waits for the screen, and a screen that was just switched off can keep it waiting
        try { real = await Task.Factory.StartNew(() => ScreenMeter.Measure(device, 2000, stop.Token), TaskCreationOptions.LongRunning); }
        catch (Exception ex) { Log.Error("Screen test: " + ex.Message); }
        if (stop.IsCancellationRequested || !_open || device != _device) return;
        _real = real;
        ScreenReal.Text = real > 0 ? $"{real:0.0} Hz" : "Can't tell";
        if (_set == 0 && real > 0 && _pick == null) { Motion.Stop(); Motion.Start(real); }
        if (real > 0 && (_pick == null || _main)) Keep("screen", $"{real:0} Hz");
        SayScreen();
    }

    void OnDrawn(double fps, double missed)
    {
        if (_pick != null) return;   // the squares are on the screen this window is on, not on the one being tested
        (_drawn, _missed) = (fps, missed);
        ScreenDrawn.Text = $"{fps:0} a second";
        SayScreen();
    }

    void SayScreen() => ScreenSaid.Text = SayScreen(_set, _real, _drawn, _missed) + (_pick == null ? "" : "The moving squares are on the screen this window is on. Drag the window over to see motion on the chosen one.");

    string? _home, _pick;                 // the screen the window is on, and another one that was clicked
    bool _main;
    ScreenMeter.RECT _chosen;
    Dictionary<string, string>? _names;

    string NameOf(string device)
    {
        if (_names?.ContainsKey(device) != true)
        {
            var fresh = ScreenRefresh.Names();
            foreach (var k in (_names?.Keys.ToList() ?? new()).Append(device)) fresh.TryAdd(k, "");   // one without a name isn't looked up again and again
            _names = fresh;
        }
        return _names[device];
    }

    void ShowMap(List<ScreenPlace> all, string chosen)
    {
        _main = all.Any(s => s.Main && s.Device == chosen);
        MapPart.Visibility = all.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        Pane.SetJoined(ScreenMain, all.Count <= 1);   // the first panel hangs under the strip
        MapSaid.Text = $"{Words.Number(all.Count)} screens, the way Windows has them arranged. Click one to test it.";
        Map.Set(all, chosen);
    }

    public static string SayScreen(int set, double real, double drawn, double missed)
    {
        var first = real <= 0 ? "" : set == 0 || Math.Abs(real - set) <= set * 0.03 ? "The screen runs at the rate it is set to. "
            : $"The screen is set to {set} Hz but runs at {real:0}. With G-Sync or FreeSync on, it can change by itself. ";
        if (drawn <= 0) return first;
        // Windows draws every window at the pace of the fastest screen, so on a slower one the squares would skip without anything being wrong
        if (set > 0 && drawn > set * 1.1) return first + "Another screen of yours is faster, and Windows draws this test at that screen's pace. The squares can only show skipped pictures there, so move the app to it for that check.";
        return first + (missed > 0.02 ? "This test can't draw every picture on this PC right now, so gaps in the squares come from the test and not from the screen. Close other programs and try again."
            : "One square lights up for each picture. To check for skipped pictures, take a photo of the squares with a shutter time of about 1/10 second: the lit squares should form one row without gaps.");
    }

    void OnPixels(object sender, RoutedEventArgs e)
    {
        if (!_open || _host == null || _device == null) return;
        new SolidScreens(_chosen) { Owner = _host.Win }.ShowDialog();
    }

    // ------------------------------------------------------------------ sound and microphone

    SoundPlayer? _player;
    MicMeter? _mic;
    byte[]? _heard;
    double _loudest;
    string? _micProblem;

    bool Play(byte[] wav)
    {
        Silence();
        try { _player = new SoundPlayer(new MemoryStream(wav)); _player.Play(); return true; }
        catch (Exception ex) { Log.Error("Sound test: " + ex.Message); Dialogs.Info(_host!.Win, "Sound", "Windows couldn't play a sound. Check that a headset or speakers are connected."); return false; }
    }

    void Silence()
    {
        _player?.Stop(); _player?.Dispose(); _player = null;
        (_tone, _playing) = ("", false);
        Headset.Rest(); MicWave.Playing = double.NaN;
    }

    // what is playing now, so the drawings can follow it
    readonly System.Diagnostics.Stopwatch _since = new();
    string _tone = "";
    bool _playing;
    float[] _levels = Array.Empty<float>();

    void TickSound()
    {
        var at = _since.Elapsed.TotalSeconds;
        if (_tone != "")
        {
            if (at < TestTone.Seconds) Headset.Play(_tone.Contains('L'), _tone.Contains('R'), at);
            else { _tone = ""; Headset.Rest(); }
        }
        if (!_playing) return;
        if (at < (double)_levels.Length / MicMeter.PerSecond) MicWave.Playing = at;
        else { _playing = false; MicWave.Playing = double.NaN; }
    }

    void OnTone(object sender, RoutedEventArgs e)
    {
        if (!_open || _mic is { Running: true } || ((FrameworkElement)sender).Tag is not string side) return;
        if (Play(TestTone.Make(side.Contains('L'), side.Contains('R')))) { _tone = side; _since.Restart(); }
    }

    void OnSoundSettings(object sender, RoutedEventArgs e) => CommandRunner.Open("ms-settings:sound");
    void OnMicSettings(object sender, RoutedEventArgs e) => CommandRunner.Open("ms-settings:privacy-microphone");

    void OnMic(object sender, RoutedEventArgs e)
    {
        if (!_open) return;
        if (_mic is { Running: true }) { _mic.Stop(); return; }
        Silence();
        _heard = null; _micProblem = null; _loudest = 0;
        _mic = new MicMeter();
        ShowMic();
    }

    void OnMicPlay(object sender, RoutedEventArgs e) { if (_heard != null && _mic is not { Running: true } && Play(_heard)) { _playing = true; _since.Restart(); } }

    void TickMic()
    {
        if (_mic is not { } mic) return;
        MicWave.Set(_levels = mic.Levels());
        Headset.Listen(mic.Running);
        if (mic.Running) { MicSaid.Text = $"Listening. Say something. {MicMeter.LongestSeconds - mic.Seconds:0} seconds left."; return; }
        // it has ended: keep what was heard for playing back, until you leave
        (_loudest, _micProblem) = (mic.Peak, mic.Problem);
        _heard = mic.Seconds > 0.3 && mic.Peak > 0 ? mic.Recording() : null;
        _mic = null;
        ShowMic(true);
        Keep("sound", MicWord(_micProblem, _loudest));
    }

    void ShowMic(bool done = false)
    {
        var on = _mic is { Running: true };
        MicBtn.Content = on ? "Stop" : "Record";
        MicPlay.IsEnabled = _heard != null;
        MicSaid.Text = done ? SayMic(_micProblem, _loudest) : on ? "Listening. Say something."
            : "Records up to ten seconds, so you can hear yourself the way others do. The recording stays in memory and is gone when you leave this page.";
    }

    public static string SayMic(string? problem, double loudest) =>
        problem != null ? problem + " Check that it is plugged in and that Windows lets apps use it."
        : loudest <= 0 ? "Windows only passes on silence. The microphone is muted, or apps aren't allowed to use it. If you turned on \"Block all apps from using the microphone\" in this app, switch that off."
        : loudest < 0.35 ? "It is very quiet. Move closer, or turn up its level under Choose another device."
        : loudest > 0.97 ? "It is too loud and will sound distorted. Move back a little, or turn its level down."
        : "It works, at a good level. Play it back to hear how you sound.";

    // ------------------------------------------------------------------ for the pictures

    /// <summary>Made-up readings: nothing is listened to or measured.</summary>
    internal void ShowExample(string key)
    {
        (key, var size) = key.Split('-') is { Length: 2 } two ? (two[0], two[1]) : (key, null);
        _example = new() { ["mouse"] = new(DateTime.Today.AddHours(9.5), "1000 Hz"), ["screen"] = new(DateTime.Today.AddHours(9.6), "165 Hz"), ["sound"] = new(DateTime.Today.AddDays(-1).AddHours(20), "Mic works") };
        _key = key; ShowRail(); ShowPane();
        switch (key)
        {
            case "mouse":
                ClearMouse();
                for (var i = 0; i < 100; i++) { var v = i % 37 < 4 ? 420 + i : 985 + i * 7 % 23; MouseGraph.Add(v); _rates.Add(v); }
                _most = 1007; _clicks[0] = 14; _clicks[1] = 6; _clicks[2] = 2; _bounces[0] = 2;
                ShowMouse(998, 23); break;
            case "keys":
                Keys.KeySize = size ?? ""; ShowSizes();
                Keys.Clear();
                foreach (var c in new[] { 0x10, 0x12, 0x13, 0x21, 0x02, 0x03, 0x04, 0x01, 0x148, 0x14B, 0x150, 0x14D }) { Keys.Down(c, ""); Keys.Up(c); }
                foreach (var c in new[] { 0x11, 0x1E, 0x1F, 0x20, 0x2A, 0x39 }) Keys.Down(c, "");
                ShowKeys(); break;
            case "pad":
                PadNone.Visibility = Visibility.Collapsed; PadLive.Visibility = Visibility.Visible; PaneTitle.Text = "Xbox controller";
                Pad.Set(new(PadKind.Xbox, "", 0, 0, 0, 0, 0, 0, new() { 1, 2, 4, 10 }));
                for (var a = 0.0; a < 6.3; a += 0.1) Pad.Set(new(PadKind.Xbox, "", Math.Cos(a), Math.Sin(a), a > 4.2 ? 0 : Math.Cos(a) * 0.97, a > 4.2 ? 0 : Math.Sin(a) * 0.97, 0, 0, new()));
                Pad.Set(new(PadKind.Xbox, "", -0.42, 0.61, 0.03, -0.02, 0.7, 0, new() { 0, 5 }));
                DriftSaid.Text = SayDrift(new(0.031, 0.114), true); break;
            case "screen":
                ShowMap(new() { new("1", "Example 27\"", 165, true, new(0, 0, 2560, 1440)), new("2", "Example 24\"", 144, false, new(-1920, 260, 0, 1340)), new("3", "Example bar", 60, false, new(0, 1440, 2560, 1900)) }, "1");
                ScreenSize.Text = "2560 x 1440"; ScreenSet.Text = "165 Hz"; ScreenReal.Text = "164.9 Hz"; ScreenDrawn.Text = "165 a second";
                ScreenSaid.Text = SayScreen(165, 164.9, 165, 0); Motion.Start(165); Motion.Stop(); Motion.InvalidateVisual(); break;
            case "sound":
                _heard = Array.Empty<byte>(); ShowMic(); MicSaid.Text = SayMic(null, 0.7); 
                MicWave.Set(Enumerable.Range(0, 128).Select(i => (float)(i % 41 is > 32 ? 0.24 + i % 3 * 0.02 : 0.52 + 0.3 * Math.Abs(Math.Sin(i * 0.31) * Math.Cos(i * 0.87)))).ToArray());
                Headset.Play(true, false, 0.4); break;
        }
    }
}
