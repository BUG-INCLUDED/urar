using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Urar.Desktop.Services;

namespace Urar.Desktop.ViewModels;

/// <summary>One theme card in Settings → Appearance: a small preview painted with that theme's own colours.</summary>
public sealed partial class ThemeChoiceViewModel : ObservableObject
{
    public ThemeChoiceViewModel(ThemePalette palette, bool selected)
    {
        Palette = palette;
        IsSelected = selected;
        Bg = Brush(palette.Bg);
        Panel = Brush(palette.Surface1);
        Raised = Brush(palette.Surface3);
        Line = Brush(palette.Line);
        Text = Brush(palette.Text);
        Muted = Brush(palette.Text3);
    }

    public ThemePalette Palette { get; }
    public string Id => Palette.Id;
    public string Name => Palette.Name;
    public IBrush Bg { get; }
    public IBrush Panel { get; }
    public IBrush Raised { get; }
    public IBrush Line { get; }
    public IBrush Text { get; }
    public IBrush Muted { get; }

    [ObservableProperty]
    private bool _isSelected;

    private static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));
}
