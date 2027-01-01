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

    internal const double Wide = 362, High = 108;
    internal static readonly Geometry Deep = Outline("M58.84,65.98 51.81,93.00 37.95,104.00 18.95,104.00 25.56,78.58 Z M182.84,65.98 175.81,93.00 161.95,104.00 142.95,104.00 149.56,78.58 Z M333.82,94.58 321.95,104.00 308.94,104.00 Z");

    internal static readonly Geometry Face = Outline("M7.95,4.00 111.95,4.00 105.19,30.00 68.19,30.00 60.02,61.42 26.74,74.02 38.19,30.00 12.19,30.00 4.05,19.00 Z M66.63,86.00 83.63,86.00 78.95,104.00 61.95,104.00 Z M131.95,4.00 235.95,4.00 229.19,30.00 192.19,30.00 184.02,61.42 150.74,74.02 162.19,30.00 136.19,30.00 128.05,19.00 Z M190.63,86.00 207.63,86.00 202.95,104.00 185.95,104.00 Z M257.95,4.00 288.95,4.00 270.23,76.00 308.23,76.00 326.95,4.00 357.95,4.00 335.65,89.78 298.10,104.00 239.95,104.00 234.03,96.00 Z");

    void Build()
    {
        Children.Clear();
        if (Word)
        {
            // two layers in the accent: the deeper lower parts under, the letters' faces over
            Children.Add(Layer(Deep, "AccentDeepBrush"));
            Children.Add(Layer(Face, "AccentBrush"));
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

    // Original polygons from branding/ttu-wordmark.svg. Both layers must share
    // its entire viewBox so the diagonal cuts stay registered at every DPI.
    static Geometry Outline(string data)
    {
        var geometry = Geometry.Parse(data);
        geometry.Freeze();
        return geometry;
    }

    static Viewbox Layer(Geometry geometry, string brush)
    {
        var path = new System.Windows.Shapes.Path { Data = geometry };
        path.SetResourceReference(Shape.FillProperty, brush);
        var canvas = new Canvas { Width = Wide, Height = High };
        canvas.Children.Add(path);
        return new Viewbox { Child = canvas, Stretch = Stretch.Uniform };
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
