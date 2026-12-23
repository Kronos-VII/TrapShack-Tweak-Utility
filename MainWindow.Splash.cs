using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using TrapShack.Ui;

namespace TrapShack;

/// <summary>The startup screen: the logo lights up over one bar that fills as the app gets ready, then it becomes Home's own.</summary>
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

    /// <summary>The startup screen is a little bigger in a big window.</summary>
    void OnSplashSized(object sender, SizeChangedEventArgs e)
    {
        var zoom = Math.Clamp(Math.Min(Splash.ActualHeight / 760, Splash.ActualWidth / 1180), 1, 1.6);   // bigger in a big window
        SplashZoom.ScaleX = SplashZoom.ScaleY = SplashScene.Zoom = zoom;
    }

    /// <summary>The letters light up calmly, then the bar appears under them and starts to fill.</summary>
    internal void PlaySplash()
    {
        if (!Moves) return;
        _splashShown.Restart();
        SplashScene.Progress = 0;
        SplashLogo.BeginAnimation(OpacityProperty, Along((0, 0), (420, 1)));
        SplashLogo.BeginAnimation(AccentLogo.LightsProperty, new DoubleAnimation(0.25, 1, TimeSpan.FromMilliseconds(750)) { EasingFunction = Soft });
        var grow = new DoubleAnimation(0.95, 1, TimeSpan.FromMilliseconds(900)) { EasingFunction = Soft };
        SplashScale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        SplashScale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        SplashScene.BeginAnimation(OpacityProperty, Along((0, 0), (180, 0), (560, 1)));
        SplashScene.BeginAnimation(StartScene.TurnProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(1.7)) { RepeatBehavior = RepeatBehavior.Forever });
        SplashWords.BeginAnimation(OpacityProperty, Along((0, 0), (320, 0), (700, 1)));
    }

    readonly System.Diagnostics.Stopwatch _splashShown = new();

    /// <summary>
    /// On a fast PC the checks are done before the lights are even on. The bar then takes its time to fill, so the startup
    /// is seen from dark to ready; on a slow PC it fills at once.
    /// </summary>
    internal async Task FinishSplashAsync()
    {
        const int Shown = 2300, Closing = 340;
        var left = Shown - (int)_splashShown.ElapsedMilliseconds;
        if (left > Closing * 2)
        {
            SplashStatus.Text = "Getting everything ready";
            SplashScene.BeginAnimation(StartScene.ProgressProperty, To(1, left - Closing, Glide));
            await Task.Delay(left - Closing);
            SplashStatus.Text = "Ready";
        }
        else SetSplash("Ready", 1);
        await Task.Delay(Closing);
    }

    internal void SetSplash(string text, double progress)
    {
        SplashStatus.Text = text;
        if (!Moves) { SplashScene.Progress = progress; return; }
        SplashStatus.BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(260)));
        if (progress >= 1) { SplashScene.BeginAnimation(StartScene.ProgressProperty, To(1, 300)); return; }
        // a fast PC finishes the first steps before the bar is even on screen: it starts low, so it is seen filling from the start
        if (_splashShown.ElapsedMilliseconds < 600) progress = Math.Min(progress, 0.16);
        // quickly to this step's place, then on slowly while the step takes its time, so the bar never stands still
        var fill = new DoubleAnimationUsingKeyFrames();
        fill.KeyFrames.Add(new EasingDoubleKeyFrame(progress, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(800)), Soft));
        fill.KeyFrames.Add(new EasingDoubleKeyFrame(Math.Min(progress + 0.2, 0.97), KeyTime.FromTimeSpan(TimeSpan.FromSeconds(6)), Soft));
        SplashScene.BeginAnimation(StartScene.ProgressProperty, fill);
    }

    /// <summary>The bar fades, and the logo glides to where Home has it while Home appears behind.</summary>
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

        SplashScene.BeginAnimation(OpacityProperty, To(0, 240));
        SplashWords.BeginAnimation(OpacityProperty, To(0, 200));
        SplashBack.BeginAnimation(OpacityProperty, To(0, 560, Glide));

        Point Middle(FrameworkElement e) => e.TranslatePoint(new Point(e.ActualWidth / 2, e.ActualHeight / 2), Splash);
        Point from = Middle(SplashLogo), to = Middle(HomeLogo);
        var zoom = SplashZoom.ScaleX;   // the logo moves inside the zoomed part
        var size = HomeLogo.ActualWidth * ShellZoom.ScaleX / (SplashLogo.ActualWidth * zoom);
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
        foreach (var part in new UIElement[] { Splash, SplashBack, SplashLogo, SplashScene, SplashWords, SplashStatus }) part.BeginAnimation(OpacityProperty, null);
        SplashLogo.BeginAnimation(AccentLogo.LightsProperty, null);
        foreach (var moving in new[] { StartScene.TurnProperty, StartScene.ProgressProperty }) SplashScene.BeginAnimation(moving, null);
        SplashScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        SplashScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        SplashMove.BeginAnimation(TranslateTransform.XProperty, null);
        SplashMove.BeginAnimation(TranslateTransform.YProperty, null);
    }
}
