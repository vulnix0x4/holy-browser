using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HolyBrowser;

public static class Artwork
{
    public static readonly string[] Symbols = ["\uE77B","\uE821","\uE707","\uE719","\uE943","\uE734","\uE8D6","\uE80F"];
    public static SolidColorBrush Brush(string color) => new((Color)ColorConverter.ConvertFromString(color));
    internal static Stream OpenOrbit() => typeof(Artwork).Assembly.GetManifestResourceStream("HolyBrowser.orbit.png")!;
    private static readonly Lazy<ImageSource> Background = new(() =>
    {
        using var stream = OpenOrbit();
        var image = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        image.Freeze();
        return image;
    });
    public static ImageSource Orbit => Background.Value;
}
