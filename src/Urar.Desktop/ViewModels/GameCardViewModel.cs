using Avalonia.Media;
using Avalonia.Media.Imaging;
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
        IsHidden = game.IsHidden;
        HasPlaytime = game.TotalPlaytime > TimeSpan.Zero;
        PlaytimeText = HasPlaytime ? $"{(int)game.TotalPlaytime.TotalHours} h" : "Never played";
        CoverBrush = PlaceholderArt.Brush(game.Name);
        CoverImage = ImageLoader.Load(game.CoverPath, 264);
        SelectCommand = new RelayCommand(() => onSelect(this));
    }

    public Guid Id { get; }
    public string Name { get; }
    public string CoverTitle { get; }
    public string PlaytimeText { get; }
    public bool HasPlaytime { get; }
    public bool IsMissing { get; }
    public bool IsHidden { get; }
    public IBrush CoverBrush { get; }
    public Bitmap? CoverImage { get; }
    public bool HasCover => CoverImage is not null;
    public IRelayCommand SelectCommand { get; }

    [ObservableProperty]
    private bool _isSelected;
}
