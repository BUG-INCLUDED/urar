using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Urar.Application.Games;
using Urar.Domain.Games;

namespace Urar.Desktop.ViewModels;

public sealed partial class GameDetailsViewModel : ObservableObject
{
    private readonly Game _game;
    private readonly IGameRepository _repository;
    private readonly Func<Task> _onChanged;
    private readonly Action<Game> _onEdit;
    private readonly Func<Game, Task> _onPlay;

    public GameDetailsViewModel(Game game, IGameRepository repository, Func<Task> onChanged, Action<Game> onEdit, Func<Game, Task> onPlay)
    {
        _onEdit = onEdit;
        _onPlay = onPlay;
        _game = game;
        _repository = repository;
        _onChanged = onChanged;
        _isFavorite = game.IsFavorite;

        Name = game.Name;
        Developer = string.IsNullOrWhiteSpace(game.Developer) ? "Unknown developer" : game.Developer;
        ReleaseText = game.ReleaseDate?.ToString("MMM d, yyyy", CultureInfo.InvariantCulture) ?? "Release date unknown";
        GenresText = game.Genres.Count > 0 ? string.Join(", ", game.Genres) : "No genres";
        Description = string.IsNullOrWhiteSpace(game.Description) ? "No description yet." : game.Description;
        PlayedText = game.TotalPlaytime > TimeSpan.Zero ? $"{(int)game.TotalPlaytime.TotalHours} h" : "Never";
        LastPlayedText = FormatLastPlayed(game.LastPlayedAtUtc);
        LaunchesText = game.LaunchCount.ToString(CultureInfo.InvariantCulture);
        HeroBrush = PlaceholderArt.Brush(game.Name, wide: true);
        HeroImage = ImageLoader.Load(game.HeroPath, 1400);
        LogoImage = ImageLoader.Load(game.LogoPath, 600);
        ShotItems =
        [
            .. Enumerable.Range(0, 3).Select(i => new ShotItem(
                PlaceholderArt.Brush(game.Name + (i + 1), wide: true),
                i < game.ScreenshotPaths.Count ? ImageLoader.Load(game.ScreenshotPaths[i], 640) : null)),
        ];
    }

    public Guid Id => _game.Id;
    public string Name { get; }
    public string Developer { get; }
    public string ReleaseText { get; }
    public string GenresText { get; }
    public string Description { get; }
    public string PlayedText { get; }
    public string LastPlayedText { get; }
    public string LaunchesText { get; }
    public string DeveloperAndYear => ReleaseYear is null ? Developer : $"{Developer} · {ReleaseYear}";
    private int? ReleaseYear => _game.ReleaseDate?.Year;
    public IBrush HeroBrush { get; }
    public Bitmap? HeroImage { get; }
    public Bitmap? LogoImage { get; }
    public bool HasLogo => LogoImage is not null;
    public bool ShowHeroTitle => LogoImage is null && HeroImage is null;
    public IReadOnlyList<ShotItem> ShotItems { get; }

    [ObservableProperty]
    private bool _isFavorite;

    [RelayCommand]
    private Task Play() => _onPlay(_game);

    [RelayCommand]
    private void Edit() => _onEdit(_game);

    [RelayCommand]
    private async Task ToggleFavoriteAsync()
    {
        _game.IsFavorite = !_game.IsFavorite;
        await _repository.UpdateAsync(_game);
        IsFavorite = _game.IsFavorite;
        await _onChanged();
    }

    private static string FormatLastPlayed(DateTime? utc)
    {
        if (utc is null)
        {
            return "Never";
        }

        var local = DateTime.SpecifyKind(utc.Value, DateTimeKind.Utc).ToLocalTime();
        var days = (DateTime.Now.Date - local.Date).Days;
        return days switch
        {
            <= 0 => "Today",
            1 => "Yesterday",
            < 30 => $"{days} days ago",
            _ => local.ToString("MMM d, yyyy", CultureInfo.InvariantCulture),
        };
    }
}

public sealed record ShotItem(IBrush Brush, Bitmap? Image);
