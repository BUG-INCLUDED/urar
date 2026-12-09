using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.Input;
using Urar.Domain.Games;

namespace Urar.Desktop.ViewModels;

/// <summary>What the details panel and the quick view show for one game. Every button goes through <see cref="RunAsync"/>.</summary>
public sealed partial class GameDetailsViewModel
{
    private readonly Game _game;
    private readonly Func<GameAction, Task> _run;

    public GameDetailsViewModel(Game game, Func<GameAction, Task> run)
    {
        _game = game;
        _run = run;

        Name = game.Name;
        Developer = string.IsNullOrWhiteSpace(game.Developer) ? "Unknown developer" : game.Developer;
        ReleaseText = game.ReleaseDate?.ToString("MMM d, yyyy", CultureInfo.InvariantCulture) ?? "Release date unknown";
        GenresText = game.Genres.Count > 0 ? string.Join(", ", game.Genres) : "No genres";
        Description = string.IsNullOrWhiteSpace(game.Description) ? "No description yet." : game.Description;
        PlayedText = Formatting.Playtime(game.TotalPlaytime);
        LastPlayedText = Formatting.LastPlayed(game.LastPlayedAtUtc);
        LaunchesText = game.LaunchCount.ToString(CultureInfo.InvariantCulture);
        StatusText = Formatting.Status(game.Status);
        IsFavorite = game.IsFavorite;
        IsHidden = game.IsHidden;
        NeedsExecutableCheck = game.NeedsExecutableCheck;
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
    public string StatusText { get; }
    public bool IsFavorite { get; }
    public bool IsHidden { get; }
    public bool NeedsExecutableCheck { get; }
    public IBrush HeroBrush { get; }
    public Bitmap? HeroImage { get; }
    public Bitmap? LogoImage { get; }
    public bool HasLogo => LogoImage is not null;
    public bool ShowHeroTitle => LogoImage is null && HeroImage is null;
    public IReadOnlyList<ShotItem> ShotItems { get; }

    public Task RunAsync(GameAction action) => _run(action);

    [RelayCommand] private Task Play() => _run(GameAction.Play);
    [RelayCommand] private Task Edit() => _run(GameAction.Edit);
    [RelayCommand] private Task ToggleFavorite() => _run(GameAction.ToggleFavorite);
    [RelayCommand] private Task ChooseExecutable() => _run(GameAction.ChooseExecutable);
}

public sealed record ShotItem(IBrush Brush, Bitmap? Image);
