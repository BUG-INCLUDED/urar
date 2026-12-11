using Avalonia;
using Avalonia.Controls;

namespace Urar.Desktop.Controls;

/// <summary>A frame that is as wide as it is given and as tall as its width and shape allow, never taller than a limit.</summary>
public sealed class AspectFrame : Decorator
{
    public static readonly StyledProperty<double> RatioProperty =
        AvaloniaProperty.Register<AspectFrame, double>(nameof(Ratio), 3.1);

    public static readonly StyledProperty<double> MaxFrameHeightProperty =
        AvaloniaProperty.Register<AspectFrame, double>(nameof(MaxFrameHeight), 400);

    static AspectFrame()
    {
        AffectsMeasure<AspectFrame>(RatioProperty, MaxFrameHeightProperty);
    }

    /// <summary>Width divided by height.</summary>
    public double Ratio
    {
        get => GetValue(RatioProperty);
        set => SetValue(RatioProperty, value);
    }

    public double MaxFrameHeight
    {
        get => GetValue(MaxFrameHeightProperty);
        set => SetValue(MaxFrameHeightProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 800 : availableSize.Width;
        var height = Math.Min(width / (Ratio > 0 ? Ratio : 3.1), MaxFrameHeight);
        Child?.Measure(new Size(width, height));
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Child?.Arrange(new Rect(finalSize));
        return finalSize;
    }
}
