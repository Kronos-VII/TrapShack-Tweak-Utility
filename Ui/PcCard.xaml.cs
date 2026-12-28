using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>Your PC's specs as a picture to share. It follows the app's accent, theme and background.</summary>
public partial class PcCard : UserControl
{
    /// <summary>The picture is saved larger than it is drawn, 1920 x 1080, so it stays sharp when someone opens it.</summary>
    const double Scale = 1.6;

    public PcCard() => InitializeComponent();

    public PcCard(List<InfoSection> info, SystemInfo sys) : this()
    {
        WindowsLine.Text = PcCardFacts.Windows(sys);
        Boxes.ItemsSource = PcCardFacts.From(info, sys);
    }

    /// <summary>A new card, laid out off the screen and turned into a picture.</summary>
    public static BitmapSource Picture(List<InfoSection> info, SystemInfo sys)
    {
        var card = new PcCard(info, sys);
        var size = new Size(card.Width, card.Height);
        card.Measure(size); card.Arrange(new Rect(size)); card.UpdateLayout();
        var bmp = new RenderTargetBitmap((int)(size.Width * Scale), (int)(size.Height * Scale), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        bmp.Render(card);
        bmp.Freeze();
        return bmp;
    }

    public static byte[] Png(BitmapSource picture)
    {
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(picture));
        using var into = new MemoryStream();
        png.Save(into);
        return into.ToArray();
    }

    /// <summary>For the clipboard: as a PNG for the programs that read one, and as a plain picture for all others.</summary>
    public static DataObject ForClipboard(BitmapSource picture)
    {
        var data = new DataObject();
        data.SetData("PNG", new MemoryStream(Png(picture)), false);
        data.SetImage(new FormatConvertedBitmap(picture, PixelFormats.Bgr32, null, 0));
        return data;
    }
}
