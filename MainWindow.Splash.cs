using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using TrapShack.Ui;

namespace TrapShack;

/// <summary>The startup screen: the PC powers up inside a ring that fills as the app gets ready, then becomes Home's own logo.</summary>
public partial class MainWindow
{
    bool Moves => _settings.StartAnimation && !CheckMode || SplashPictures;
    /// <summary>The picture tool films the startup screen, so there it moves too.</summary>
    internal static bool SplashPictures;

    static readonly IEasingFunction Soft = new CubicEase { EasingMode = EasingMode.EaseOut };
    static readonly IEasingFunction Glide = new CubicEase { EasingMode = EasingMode.EaseInOut };

    static DoubleAnimation To(double to, int ms, IEasingFunction? ease = null) => new(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease ?? Soft };

    /// <summary>A value that follows set moments. It holds the first one from the very first frame, so nothing flashes up before its turn.</summary>
    static DoubleAnimationUsingKeyFrames Along(params (int Ms, double Value)[] points)
    {
        var a = new DoubleAnimationUsingKeyFrames();
        foreach (var (ms, value) in points) a.KeyFrames.Add(new LinearDoubleKeyFrame(value, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms))));
        return a;
    }

    /// <summary>The light sits behind the logo, as it does on Home.</summary>
    void OnSplashSized(object sender, SizeChangedEventArgs e)
    {
        const double Glow = 0.53;   // how far down its stage the light is centred (HomeBackdrop)
        var zoom = Math.Clamp(Splash.ActualHeight / 720, 1, 1.6);   // bigger in a big window
        SplashZoom.ScaleX = SplashZoom.ScaleY = zoom;
        SplashStack.UpdateLayout();
        var middle = (Splash.ActualHeight - SplashStack.ActualHeight * zoom) / 2 + 200 * zoom;
        SplashLight.StageHeight = 520 * zoom;
        SplashLight.StageTop = middle - 520 * zoom * Glow;
    }

    /// <summary>Case first, in the dark; then the fans and lights flicker on and the room lights up with them.</summary>
    internal void PlaySplash()
    {
        if (!Moves) return;
        _splashShown.Restart();
        SplashLogo.BeginAnimation(OpacityProperty, Along((0, 0), (260, 1)));
        SplashLogo.BeginAnimation(AccentLogo.LightsProperty, Along((0, 0), (300, 0), (350, 0.75), (410, 0.12), (500, 0.9), (560, 0.35), (760, 1)));
        SplashLight.BeginAnimation(OpacityProperty, Along((0, 0), (300, 0), (350, 0.5), (410, 0.1), (500, 0.6), (560, 0.3), (900, 1)));
        var grow = new DoubleAnimation(0.92, 1, TimeSpan.FromMilliseconds(900)) { EasingFunction = Soft };
        SplashScale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        SplashScale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        SplashRing.BeginAnimation(OpacityProperty, Along((0, 0), (150, 0), (600, 1)));
        SplashRing.BeginAnimation(PowerRing.TurnProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(9)) { RepeatBehavior = RepeatBehavior.Forever });
        SplashWords.BeginAnimation(OpacityProperty, Along((0, 0), (420, 0), (800, 1)));
        var rise = new DoubleAnimationUsingKeyFrames();
        rise.KeyFrames.Add(new DiscreteDoubleKeyFrame(14, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        rise.KeyFrames.Add(new DiscreteDoubleKeyFrame(14, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(420))));
        rise.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(900)), Soft));
        SplashWordsMove.BeginAnimation(TranslateTransform.YProperty, rise);
    }

    readonly System.Diagnostics.Stopwatch _splashShown = new();

    /// <summary>
    /// On a fast PC the checks are done before the lights are even on. The ring then takes its time to close, so the startup
    /// is seen from dark to ready; on a slow PC it closes at once.
    /// </summary>
    internal async Task FinishSplashAsync()
    {
        const int Shown = 2300, Closing = 340;
        var left = Shown - (int)_splashShown.ElapsedMilliseconds;
        if (left > Closing * 2)
        {
            SplashStatus.Text = "Getting everything ready";
            SplashRing.BeginAnimation(PowerRing.ProgressProperty, To(1, left - Closing, Glide));
            await Task.Delay(left - Closing);
            SplashStatus.Text = "Ready";
        }
        else SetSplash("Ready", 1);
        await Task.Delay(Closing);
    }

    internal void SetSplash(string text, double progress)
    {
        SplashStatus.Text = text;
        if (!Moves) { SplashRing.Progress = progress; return; }
        SplashStatus.BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(260)));
        if (progress >= 1) { SplashRing.BeginAnimation(PowerRing.ProgressProperty, To(1, 340)); return; }
        // quickly to this step's place, then on slowly while the step takes its time, so the ring never stands still
        var fill = new DoubleAnimationUsingKeyFrames();
        fill.KeyFrames.Add(new EasingDoubleKeyFrame(progress, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(650)), Soft));
        fill.KeyFrames.Add(new EasingDoubleKeyFrame(Math.Min(progress + 0.2, 0.97), KeyTime.FromTimeSpan(TimeSpan.FromSeconds(6)), Soft));
        SplashRing.BeginAnimation(PowerRing.ProgressProperty, fill);
    }

    /// <summary>The ring bursts outwards, and the logo glides to where Home has it while Home appears behind.</summary>
    internal void FadeOutSplash()
    {
        if (!Moves || !HomeLogo.IsVisible || HomeLogo.ActualWidth < 1)
        {
            var fade = To(0, 240);
            fade.Completed += (_, _) => { Splash.Visibility = Visibility.Collapsed; ResetSplash(); };
            Splash.BeginAnimation(OpacityProperty, fade);
            return;
        }
        Splash.IsHitTestVisible = false;
        HomeLogo.Opacity = 0;   // until the splash logo lands on it, or there would be two

        SplashRing.BeginAnimation(OpacityProperty, To(0, 420));
        foreach (var side in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) SplashRingScale.BeginAnimation(side, To(1.55, 480));
        SplashWords.BeginAnimation(OpacityProperty, To(0, 200));
        SplashBack.BeginAnimation(OpacityProperty, To(0, 560, Glide));

        Point Middle(FrameworkElement e) => e.TranslatePoint(new Point(e.ActualWidth / 2, e.ActualHeight / 2), Splash);
        Point from = Middle(SplashLogo), to = Middle(HomeLogo);
        var zoom = SplashZoom.ScaleX;   // the logo moves inside the zoomed part
        var size = HomeLogo.ActualWidth / (SplashLogo.ActualWidth * zoom);
        SplashScale.BeginAnimation(ScaleTransform.ScaleXProperty, To(size, 620, Glide));
        SplashScale.BeginAnimation(ScaleTransform.ScaleYProperty, To(size, 620, Glide));
        SplashMove.BeginAnimation(TranslateTransform.XProperty, To((to.X - from.X) / zoom, 620, Glide));
        var land = To((to.Y - from.Y) / zoom, 620, Glide);
        land.Completed += (_, _) =>
        {
            HomeLogo.Opacity = 1;
            Splash.Visibility = Visibility.Collapsed;
            ResetSplash();
        };
        SplashMove.BeginAnimation(TranslateTransform.YProperty, land);
    }

    /// <summary>Stops everything that moves on the startup screen; a hidden animation would keep drawing frames all session.</summary>
    void ResetSplash()
    {
        foreach (var part in new UIElement[] { Splash, SplashBack, SplashLight, SplashLogo, SplashRing, SplashWords, SplashStatus }) part.BeginAnimation(OpacityProperty, null);
        SplashLogo.BeginAnimation(AccentLogo.LightsProperty, null);
        SplashRing.BeginAnimation(PowerRing.TurnProperty, null);
        SplashRing.BeginAnimation(PowerRing.ProgressProperty, null);
        foreach (var scale in new[] { SplashScale, SplashRingScale })
        {
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        }
        SplashMove.BeginAnimation(TranslateTransform.XProperty, null);
        SplashMove.BeginAnimation(TranslateTransform.YProperty, null);
        SplashWordsMove.BeginAnimation(TranslateTransform.YProperty, null);
    }
}
