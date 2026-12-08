using Avalonia.Media.Imaging;

namespace Urar.Desktop.ViewModels;

public static class ImageLoader
{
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
