using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Urar.Domain.Games;

namespace Urar.Desktop.ViewModels;

public sealed partial class GameCardViewModel : ObservableObject
{
    public GameCardViewModel(Game game, Action<GameCardViewModel> onSelect)
    {
        Id = game.Id;
        Name = game.Name;
        CoverTitle = game.Name.ToUpperInvariant();
        IsMissing = game.IsMissing;
        HasPlaytime = game.TotalPlaytime > TimeSpan.Zero;
        PlaytimeText = HasPlaytime ? $"{(int)game.TotalPlaytime.TotalHours} h" : "Never played";
        CoverBrush = PlaceholderBrush(game.Name);
        SelectCommand = new RelayCommand(() => onSelect(this));
    }

    public Guid Id { get; }
    public string Name { get; }
    public string CoverTitle { get; }
    public string PlaytimeText { get; }
    public bool HasPlaytime { get; }
    public bool IsMissing { get; }
    public IBrush CoverBrush { get; }
    public IRelayCommand SelectCommand { get; }

    [ObservableProperty]
    private bool _isSelected;

    // Grey gradient until real artwork exists. The same name always gets the same shade.
    private static IBrush PlaceholderBrush(string name)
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
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        };
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(tone, tone, (byte)(tone + 6)), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x10, 0x10, 0x11), 1));
        return brush;
    }
}
