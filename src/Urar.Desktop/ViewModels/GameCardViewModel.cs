using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Urar.Domain.Games;

namespace Urar.Desktop.ViewModels;

public sealed partial class GameCardViewModel : ObservableObject
{
    public GameCardViewModel(Game game, ViewOptions options, ListColumns columns, Action<GameCardViewModel> onSelect, Action<GameCardViewModel> onToggleFavorite)
    {
        Options = options;
        Columns = columns;
        PublisherText = game.Publisher ?? string.Empty;
        Id = game.Id;
        Name = game.Name;
        CoverTitle = game.Name.ToUpperInvariant();
        IsMissing = game.IsMissing;
        IsHidden = game.IsHidden;
        HasPlaytime = game.TotalPlaytime > TimeSpan.Zero;
        PlaytimeText = HasPlaytime ? Formatting.Playtime(game.TotalPlaytime) : "Never played";
        CoverBrush = PlaceholderArt.Brush(game.Name);
        _coverPath = game.CoverPath;
        HasCover = !string.IsNullOrWhiteSpace(game.CoverPath) && File.Exists(game.CoverPath);
        CoverStretch = Stretch.UniformToFill;  // A wide cover fills the frame instead of leaving black bars.
        FrameBrush = HasCover ? new SolidColorBrush(Color.Parse("#1A1A1C")) : CoverBrush;
        IsFavorite = game.IsFavorite;
        DeveloperText = string.IsNullOrWhiteSpace(game.Developer) ? string.Empty : game.Developer;
        LastPlayedText = Formatting.LastPlayed(game.LastPlayedAtUtc);
        StatusText = Formatting.Status(game);
        _badge = game.IsMissing ? "Missing" : Formatting.Badge(game);
        IsFinished = game.Status == PlayStatus.Completed;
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
    private readonly string? _coverPath;

    /// <summary>Loaded the first time the card is drawn, from a small cache.</summary>
    public Bitmap? CoverImage => CoverCache.Get(_coverPath, 360);
    public bool HasCover { get; }
    public Stretch CoverStretch { get; }

    /// <summary>Behind a cover that does not fill its frame: plain dark, not the placeholder gradient.</summary>
    public IBrush FrameBrush { get; }
    public bool IsFavorite { get; }
    public string DeveloperText { get; }
    public string LastPlayedText { get; }
    public string StatusText { get; }
    public bool IsFinished { get; }
    public string PlayedText { get; }
    public string ReleaseText { get; }
    public string GenresText { get; }
    public string LaunchesText { get; }

    public ViewOptions Options { get; }
    public ListColumns Columns { get; }
    public string PublisherText { get; }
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

    private readonly string _badge;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BadgeText), nameof(HasBadge))]
    private bool _isRunning;

    /// <summary>What the badge over the cover says: Playing while running, otherwise the status.</summary>
    public string BadgeText => IsRunning ? "Playing" : _badge;
    public bool HasBadge => BadgeText.Length > 0;
}
