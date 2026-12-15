using Avalonia.Media.Imaging;

namespace Urar.Desktop.ViewModels;

/// <summary>
/// Keeps the covers that were recently shown, and no more. Covers are loaded when a card first appears on screen,
/// so a library of thousands of games never holds thousands of pictures in memory.
/// </summary>
public static class CoverCache
{
    private const int Capacity = 150;
    private static readonly Dictionary<string, Bitmap?> Items = [];
    private static readonly LinkedList<string> Recent = new();
    private static readonly object Gate = new();

    public static Bitmap? Get(string? path, int width)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var key = $"{width}|{path}";
        lock (Gate)
        {
            if (Items.TryGetValue(key, out var hit))
            {
                Recent.Remove(key);
                Recent.AddFirst(key);
                return hit;
            }
        }

        var bitmap = ImageLoader.Load(path, width);
        lock (Gate)
        {
            Items[key] = bitmap;
            Recent.AddFirst(key);
            while (Items.Count > Capacity && Recent.Last is { } oldest)
            {
                Recent.RemoveLast();
                Items.Remove(oldest.Value);
            }
        }

        return bitmap;
    }
}
