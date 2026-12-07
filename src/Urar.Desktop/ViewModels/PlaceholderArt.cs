using Avalonia;
using Avalonia.Media;

namespace Urar.Desktop.ViewModels;

/// <summary>Grey gradients used until real artwork exists. The same name always gets the same shade.</summary>
public static class PlaceholderArt
{
    public static IBrush Brush(string name, bool wide = false)
    {
        var hash = 17;
        foreach (var ch in name)
        {
            hash = unchecked(hash * 31 + ch);
        }

        var tone = (byte)(0x32 + (uint)hash % 0x24);
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = wide
                ? new RelativePoint(1, 0.4, RelativeUnit.Relative)
                : new RelativePoint(1, 1, RelativeUnit.Relative),
        };
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(tone, tone, (byte)(tone + 6)), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x10, 0x10, 0x11), 1));
        return brush;
    }
}
