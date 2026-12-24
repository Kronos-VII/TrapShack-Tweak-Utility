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
/// in front, changes nothing, and keeps nothing: not which keys were pressed, not what the microphone heard.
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
    readonly DispatcherTimer _timer = new(DispatcherPriority.Render);

    public GearPage()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => Tick();
        Motion.Measured += OnDrawn;
        IsVisibleChanged += (_, _) => { if (IsVisible) Open(); else Close(); };
    }

    public void Init(IPageHost host)
    {
        _host = host;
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
        Rail.ItemsSource = Tests.Select(t => new RailVM { Key = t.Key, Title = t.Title, Glyph = t.Glyph, Selected = t.Key == _key }).ToList();
        _building = false;
    }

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
        PaneGlyph.Glyph = t.Glyph; PaneTitle.Text = t.Title; PaneDesc.Text = t.Desc;
        foreach (var (key, pane) in new[] { ("mouse", MousePane), ("keys", KeysPane), ("pad", PadPane), ("screen", ScreenPane), ("sound", SoundPane) })
            pane.Visibility = key == _key ? Visibility.Visible : Visibility.Collapsed;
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
        _mouse?.Dispose(); _mouse = null;
        StopKeys();
        _pad?.Dispose(); _pad = null;
        Motion.Stop(); _measure?.Cancel(); _measure = null; _device = null;
        _mic?.Dispose(); _mic = null; _heard = null; MicBar.Width = 0;
        Silence();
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
            case "sound": TickMic(); break;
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

    static readonly string[] ButtonNames = { "Left", "Right", "Middle", "Back", "Forward" };
    MouseMeter? _mouse;
    readonly List<double> _rates = new();
    readonly int[] _clicks = new int[5], _bounces = new int[5];
    readonly bool[] _down = new bool[5];
    double _most;
    readonly List<(Border Box, TextBlock Name, TextBlock Count)> _boxes = new();

    void ClearMouse()
    {
        _rates.Clear(); _most = 0; Array.Clear(_clicks); Array.Clear(_bounces); Array.Clear(_down);
        if (_mouse != null) { _mouse.Presses.Clear(); _mouse.Wheel = 0; }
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
        if (_boxes.Count == 0)
            foreach (var name in ButtonNames)
            {
                var title = new TextBlock { Text = name, FontSize = 14.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                var count = new TextBlock { FontSize = 13.5, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                var box = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Margin = new Thickness(3, 0, 3, 0), Padding = new Thickness(6, 9, 6, 10), Child = new StackPanel { Children = { title, count } } };
                MouseButtons.Children.Add(box);
                _boxes.Add((box, title, count));
            }
        for (var b = 0; b < 5; b++)
        {
            var (box, name, count) = _boxes[b];
            var used = _clicks[b] > 0;
            box.SetResourceReference(Border.BackgroundProperty, _down[b] ? "AccentBrush" : used ? "AccentSoftBrush" : "KeyFillBrush");
            box.SetResourceReference(Border.BorderBrushProperty, used ? "AccentPanelBorderBrush" : "KeyEdgeBrush");
            name.SetResourceReference(TextBlock.ForegroundProperty, _down[b] ? "OnAccentBrush" : "TextBrush");
            count.SetResourceReference(TextBlock.ForegroundProperty, _down[b] ? "OnAccentBrush" : "MutedBrush");
            count.Text = !used ? "Not pressed yet" : Words.Count(_clicks[b], "click") + (_bounces[b] > 0 ? $", {_bounces[b]} double" : "");
        }
        var worn = Enumerable.Range(0, 5).Where(b => _bounces[b] > 0).Select(b => ButtonNames[b].ToLowerInvariant()).ToList();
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

    void ShowKeys()
    {
        KeysSeen.Text = Keys.Seen.ToString(); KeysHeld.Text = Keys.Held.ToString(); KeysMost.Text = Keys.Most.ToString();
        KeysBtn.Content = _keysOn ? "Stop" : "Start";
        var others = Keys.Others.Count > 0 ? $" Also working: {string.Join(", ", Keys.Others.Take(8))}." : "";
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
        Pad.Set(s);
    }

    async void OnDrift(object sender, RoutedEventArgs e)
    {
        if (_pad is not { } pad || _measuring) return;
        _measuring = true; DriftBtn.IsEnabled = false;
        DriftSaid.Text = "Hands off the sticks for three seconds…";
        try
        {
            await Task.Delay(700);   // time to let go
            var rest = await pad.MeasureRestAsync();
            if (_pad == pad) ShowDrift(rest, true);
        }
        finally { _measuring = false; DriftBtn.IsEnabled = true; }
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
        if (ScreenMeter.On(new WindowInteropHelper(_host!.Win).Handle) is not { } s) { ScreenSize.Text = ScreenSet.Text = ScreenReal.Text = "Can't tell"; return; }
        if (s.Device == _device && s.Hz == _set) return;
        (_device, _set, _real) = (s.Device, s.Hz, 0);
        ScreenSize.Text = $"{s.Width} x {s.Height}";
        ScreenSet.Text = s.Hz > 0 ? $"{s.Hz} Hz" : "Not said";
        ScreenReal.Text = "Measuring";
        ScreenDrawn.Text = "Measuring";
        Motion.Start(s.Hz > 0 ? s.Hz : 60);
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
        if (_set == 0 && real > 0) { Motion.Stop(); Motion.Start(real); }
        SayScreen();
    }

    void OnDrawn(double fps, double missed)
    {
        (_drawn, _missed) = (fps, missed);
        ScreenDrawn.Text = $"{fps:0} a second";
        SayScreen();
    }

    void SayScreen() => ScreenSaid.Text = SayScreen(_set, _real, _drawn, _missed);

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
        if (!_open || _host == null || ScreenMeter.On(new WindowInteropHelper(_host.Win).Handle) is not { } s) return;
        new SolidScreens(s.Area) { Owner = _host.Win }.ShowDialog();
    }

    // ------------------------------------------------------------------ sound and microphone

    SoundPlayer? _player;
    MicMeter? _mic;
    byte[]? _heard;
    double _loudest;
    string? _micProblem;

    void Play(byte[] wav)
    {
        Silence();
        try { _player = new SoundPlayer(new MemoryStream(wav)); _player.Play(); }
        catch (Exception ex) { Log.Error("Sound test: " + ex.Message); Dialogs.Info(_host!.Win, "Sound", "Windows couldn't play a sound. Check that a headset or speakers are connected."); }
    }

    void Silence() { _player?.Stop(); _player?.Dispose(); _player = null; }

    void OnTone(object sender, RoutedEventArgs e)
    {
        if (!_open || _mic is { Running: true } || ((FrameworkElement)sender).Tag is not string side) return;
        Play(TestTone.Make(side.Contains('L'), side.Contains('R')));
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

    void OnMicPlay(object sender, RoutedEventArgs e) { if (_heard != null && _mic is not { Running: true }) Play(_heard); }

    void TickMic()
    {
        if (_mic is not { } mic) return;
        MicBar.Width = ((FrameworkElement)MicBar.Parent).ActualWidth * mic.Level;
        if (mic.Running) { MicSaid.Text = $"Listening. Say something. {MicMeter.LongestSeconds - mic.Seconds:0} seconds left."; return; }
        // it has ended: keep what was heard for playing back, until you leave
        (_loudest, _micProblem) = (mic.Peak, mic.Problem);
        _heard = mic.Seconds > 0.3 && mic.Peak > 0 ? mic.Recording() : null;
        _mic = null;
        MicBar.Width = 0;
        ShowMic(true);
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
        _key = key; ShowRail(); ShowPane();
        switch (key)
        {
            case "mouse":
                ClearMouse();
                for (var i = 0; i < 100; i++) { var v = i % 37 < 4 ? 420 + i : 985 + i * 7 % 23; MouseGraph.Add(v); _rates.Add(v); }
                _most = 1007; _clicks[0] = 14; _clicks[1] = 6; _clicks[2] = 2; _bounces[0] = 2;
                ShowMouse(998, 23); break;
            case "keys":
                Keys.Clear();
                foreach (var c in new[] { 0x10, 0x12, 0x13, 0x21, 0x02, 0x03, 0x04, 0x01, 0x148, 0x14B, 0x150, 0x14D }) { Keys.Down(c, ""); Keys.Up(c); }
                foreach (var c in new[] { 0x11, 0x1E, 0x1F, 0x20, 0x2A, 0x39 }) Keys.Down(c, "");
                ShowKeys(); break;
            case "pad":
                PadNone.Visibility = Visibility.Collapsed; PadLive.Visibility = Visibility.Visible; PaneTitle.Text = "Xbox controller";
                Pad.Set(new(PadKind.Xbox, "", 0, 0, 0, 0, 0, 0, new() { 1, 2, 4, 10 }));
                Pad.Set(new(PadKind.Xbox, "", -0.42, 0.61, 0.03, -0.02, 0.7, 0, new() { 0, 5 }));
                DriftSaid.Text = SayDrift(new(0.031, 0.114), true); break;
            case "screen":
                ScreenSize.Text = "2560 x 1440"; ScreenSet.Text = "165 Hz"; ScreenReal.Text = "164.9 Hz"; ScreenDrawn.Text = "165 a second";
                ScreenSaid.Text = SayScreen(165, 164.9, 165, 0); Motion.Start(165); Motion.Stop(); Motion.InvalidateVisual(); break;
            case "sound":
                _heard = Array.Empty<byte>(); ShowMic(); MicSaid.Text = SayMic(null, 0.7); MicBar.Width = 380; break;
        }
    }
}
