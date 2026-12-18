using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace TrapShack.Ui;

/// <summary>
/// The T.T.U mark, coloured by the current accent. It is drawn in two layers: the black tile, which never changes colour,
/// and a mask of where the accent goes and how strongly (the letters, and their deeper lower parts at 58 %). Over the
/// black tile the deeper parts come out as a deep shade of the same accent. The mask is painted with the live AccentBrush,
/// so the mark follows every accent and theme change at once. <see cref="Small"/> picks the version with bigger letters,
/// made for small spots.
/// </summary>
public sealed class AccentLogo : Grid
{
    public static readonly DependencyProperty SmallProperty = DependencyProperty.Register(
        nameof(Small), typeof(bool), typeof(AccentLogo), new PropertyMetadata(false, (d, _) => ((AccentLogo)d).Build()));

    public bool Small
    {
        get => (bool)GetValue(SmallProperty);
        set => SetValue(SmallProperty, value);
    }

    /// <summary>The T.T.U letters on their own, without the tile: the wide logo for the Dashboard and the startup screen.</summary>
    public static readonly DependencyProperty WordProperty = DependencyProperty.Register(
        nameof(Word), typeof(bool), typeof(AccentLogo), new PropertyMetadata(false, (d, _) => ((AccentLogo)d).Build()));

    public bool Word
    {
        get => (bool)GetValue(WordProperty);
        set => SetValue(WordProperty, value);
    }

    /// <summary>How brightly the letters burn: 0 is switched off, 1 is on.</summary>
    public static readonly DependencyProperty LightsProperty = DependencyProperty.Register(
        nameof(Lights), typeof(double), typeof(AccentLogo), new PropertyMetadata(1.0, (d, _) => ((AccentLogo)d).Light()));
    public double Lights { get => (double)GetValue(LightsProperty); set => SetValue(LightsProperty, value); }

    void Light()
    {
        if (Children.Count < 2) return;
        Children[0].Opacity = 0.12 + 0.88 * Lights;   // the tile is only dimly seen in the dark
        Children[1].Opacity = Lights;
    }

    public AccentLogo()
    {
        UseLayoutRounding = true;
        Build();
    }

    void Build()
    {
        Children.Clear();
        if (Word)
        {
            // two layers in the accent: the deeper lower parts under, the letters' faces over
            Children.Add(Layer("wordmark-deep.png", "AccentDeepBrush"));
            Children.Add(Layer("wordmark-face.png", "AccentBrush"));
            if (Lights < 1) Light();
            return;
        }
        var name = Small ? "mark-small" : "mark";

        // the images are drawn larger than they're shown, then scaled down with the best filter
        var neutral = new Image { Source = Load(name + "-base.png"), Stretch = Stretch.Uniform, SnapsToDevicePixels = true };
        RenderOptions.SetBitmapScalingMode(neutral, BitmapScalingMode.Fant);

        var mask = new ImageBrush(Load(name + "-accent.png")) { Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(mask, BitmapScalingMode.Fant);
        var accent = new Rectangle { OpacityMask = mask, SnapsToDevicePixels = true };
        accent.SetResourceReference(Shape.FillProperty, "AccentBrush");
        RenderOptions.SetBitmapScalingMode(accent, BitmapScalingMode.Fant);

        Children.Add(neutral);
        Children.Add(accent);
        if (Lights < 1) Light();
    }

    static Rectangle Layer(string file, string brush)
    {
        var mask = new ImageBrush(Load(file)) { Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(mask, BitmapScalingMode.Fant);
        var r = new Rectangle { OpacityMask = mask, SnapsToDevicePixels = true };
        r.SetResourceReference(Shape.FillProperty, brush);
        RenderOptions.SetBitmapScalingMode(r, BitmapScalingMode.Fant);
        return r;
    }

    // read once and shared by every mark in the app (splash, menu, Home and its reflection, System info)
    static readonly Dictionary<string, ImageSource> Images = new();

    static ImageSource Load(string file)
    {
        if (Images.TryGetValue(file, out var have)) return have;
        var img = new BitmapImage(new Uri($"pack://application:,,,/Assets/Brand/{file}"));
        img.Freeze();
        return Images[file] = img;
    }
}
