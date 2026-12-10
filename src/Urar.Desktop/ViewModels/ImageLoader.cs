using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Urar.Desktop.ViewModels;

public static class ImageLoader
{
    /// <summary>Every cover is shown in a 2:3 frame and every screenshot in a 16:9 frame.</summary>
    public const double CoverRatio = 2.0 / 3.0;
    public const double ScreenshotRatio = 16.0 / 9.0;

    /// <summary>
    /// A picture close to the frame's shape fills it (a sliver is cropped, which nobody notices).
    /// A picture of a very different shape is shown whole instead of being cut up.
    /// </summary>
    public static Stretch FitFor(Bitmap? image, double frameRatio, double tolerance = 0.15)
    {
        if (image is null || image.PixelSize.Height == 0)
        {
            return Stretch.UniformToFill;
        }

        var ratio = (double)image.PixelSize.Width / image.PixelSize.Height;
        return Math.Abs(ratio - frameRatio) / frameRatio <= tolerance ? Stretch.UniformToFill : Stretch.Uniform;
    }

    /// <summary>Loads an image scaled down to the given width. A missing or broken file just gives null.</summary>
    public static Bitmap? Load(string? path, int width)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        try
        {
            using var stream = File.OpenRead(path);
            return Bitmap.DecodeToWidth(stream, width);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
