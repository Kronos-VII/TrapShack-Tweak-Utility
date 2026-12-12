using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace TrapShack.Ui;

/// <summary>
/// The TrapShack logo, coloured by the current accent. It is drawn in two layers: the parts that never change colour
/// (black case, chrome, glass) and a mask of where the accent goes and how strongly (fans, LED edges, bolt, the dose,
/// the glow). The mask is painted with the live AccentBrush, so the logo follows every accent and theme change at once.
/// <see cref="Small"/> picks the version made for small spots.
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

    public AccentLogo()
    {
        UseLayoutRounding = true;
        Build();
    }

    void Build()
    {
        Children.Clear();
        var name = Small ? "logo-small" : "logo";

        // the images are drawn at about twice the size they're shown, then scaled down with the best filter
        var neutral = new Image { Source = Load(name + "-base.png"), Stretch = Stretch.Uniform, SnapsToDevicePixels = true };
        RenderOptions.SetBitmapScalingMode(neutral, BitmapScalingMode.Fant);

        var mask = new ImageBrush(Load(name + "-accent.png")) { Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(mask, BitmapScalingMode.Fant);
        var accent = new Rectangle { OpacityMask = mask, SnapsToDevicePixels = true };
        accent.SetResourceReference(Shape.FillProperty, "AccentBrush");
        RenderOptions.SetBitmapScalingMode(accent, BitmapScalingMode.Fant);

        Children.Add(neutral);
        Children.Add(accent);
    }

    // read once and shared by every logo in the app (splash, menu, Home and its reflection, System info)
    static readonly Dictionary<string, ImageSource> Images = new();

    static ImageSource Load(string file)
    {
        if (Images.TryGetValue(file, out var have)) return have;
        var img = new BitmapImage(new Uri($"pack://application:,,,/Assets/Brand/{file}"));
        img.Freeze();
        return Images[file] = img;
    }
}
