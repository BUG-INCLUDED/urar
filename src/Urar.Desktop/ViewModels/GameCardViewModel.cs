using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Urar.Domain.Games;

namespace Urar.Desktop.ViewModels;

public sealed partial class GameCardViewModel : ObservableObject
{
    public GameCardViewModel(Game game, Action<GameCardViewModel> onSelect, Action<GameCardViewModel> onToggleFavorite)
    {
        Id = game.Id;
        Name = game.Name;
        CoverTitle = game.Name.ToUpperInvariant();
        IsMissing = game.IsMissing;
        IsHidden = game.IsHidden;
        HasPlaytime = game.TotalPlaytime > TimeSpan.Zero;
        PlaytimeText = HasPlaytime ? Formatting.Playtime(game.TotalPlaytime) : "Never played";
        CoverBrush = PlaceholderArt.Brush(game.Name);
        CoverImage = ImageLoader.Load(game.CoverPath, 360);
        CoverStretch = ImageLoader.FitFor(CoverImage, ImageLoader.CoverRatio);
        FrameBrush = CoverImage is null ? CoverBrush : new SolidColorBrush(Color.Parse("#1A1A1C"));
        IsFavorite = game.IsFavorite;
        DeveloperText = string.IsNullOrWhiteSpace(game.Developer) ? string.Empty : game.Developer;
        LastPlayedText = Formatting.LastPlayed(game.LastPlayedAtUtc);
        StatusText = Formatting.Status(game.Status);
        PlayedText = Formatting.Playtime(game.TotalPlaytime);
        ReleaseText = game.ReleaseDate?.ToString("MMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture) ?? "";
        GenresText = string.Join(", ", game.Genres);
        LaunchesText = game.LaunchCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
        SelectCommand = new RelayCommand(() => onSelect(this));
        ToggleFavoriteCommand = new RelayCommand(() => onToggleFavorite(this));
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
    public Stretch CoverStretch { get; }

    /// <summary>Behind a cover that does not fill its frame: plain dark, not the placeholder gradient.</summary>
    public IBrush FrameBrush { get; }
    public bool IsFavorite { get; }
    public string DeveloperText { get; }
    public string LastPlayedText { get; }
    public string StatusText { get; }
    public string PlayedText { get; }
    public string ReleaseText { get; }
    public string GenresText { get; }
    public string LaunchesText { get; }

    /// <summary>Which of the optional list columns fit. Set by the library as the window changes size.</summary>
    [ObservableProperty]
    private bool _showRelease;

    [ObservableProperty]
    private bool _showGenres;

    [ObservableProperty]
    private bool _showLaunches;

    public void SetColumns(bool release, bool genres, bool launches)
    {
        ShowRelease = release;
        ShowGenres = genres;
        ShowLaunches = launches;
    }
    public IRelayCommand SelectCommand { get; }
    public IRelayCommand ToggleFavoriteCommand { get; }

    [ObservableProperty]
    private double _cardWidth = 132;

    [ObservableProperty]
    private double _coverHeight = 198;

    public void SetSize(double width)
    {
        CardWidth = width;
        CoverHeight = Math.Round(width * 3 / 2);
    }

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private bool _isRunning;
}
