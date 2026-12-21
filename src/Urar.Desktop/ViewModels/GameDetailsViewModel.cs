using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Urar.Application.Steam;
using Urar.Domain.Games;

namespace Urar.Desktop.ViewModels;

/// <summary>What the details panel and the quick view show for one game. Every button goes through <see cref="RunAsync"/>.</summary>
public sealed partial class GameDetailsViewModel : ObservableObject
{
    private readonly Game _game;
    private readonly Func<GameAction, Task> _run;
    private readonly Action? _close;

    public GameDetailsViewModel(Game game, Func<GameAction, Task> run, Action<IReadOnlyList<string>, int>? openViewer = null, ViewOptions? options = null,
        Func<Game, Task<IReadOnlyList<SteamAchievement>?>>? loadAchievements = null, Action? close = null)
    {
        _close = close;
        Options = options ?? new ViewOptions();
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
        StatusText = Formatting.Status(game) is { Length: > 0 } status ? status : "—";
        IsFinished = game.Status == PlayStatus.Completed;
        StatusPill = game.IsRemoved ? "Removed" : game.IsMissing ? "Missing" : Formatting.Badge(game) is { Length: > 0 } badge ? badge : "No status";
        PublisherText = string.IsNullOrWhiteSpace(game.Publisher) ? "Unknown" : game.Publisher;
        InfoLine = string.Join(" • ", new[] { game.Developer, game.ReleaseDate?.ToString("MMM d, yyyy", CultureInfo.InvariantCulture) }.Where(t => !string.IsNullOrWhiteSpace(t)));
        Chips = game.Genres.Concat(new[] { game.Publisher, "Windows" }).Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t!).Distinct().ToList();
        HeroRatio = BannerFrames.RatioFor(game);
        IsFavorite = game.IsFavorite;
        IsHidden = game.IsHidden;
        IsRemoved = game.IsRemoved;
        NeedsExecutableCheck = game.NeedsExecutableCheck;
        HeroBrush = PlaceholderArt.Brush(game.Name, wide: true);
        HeroImage = ImageLoader.Load(game.HeroPath, 1400);
        LogoImage = ImageLoader.Load(game.LogoPath, 600);

        // Only screenshots that exist are shown, each in the same 16:9 frame, and a click opens it large.
        var paths = game.ScreenshotPaths.Where(File.Exists).ToList();
        var shots = new List<ShotItem>();
        for (var i = 0; i < paths.Count; i++)
        {
            var image = ImageLoader.Load(paths[i], 640);
            if (image is null)
            {
                continue;
            }

            var index = i;
            shots.Add(new ShotItem(
                image,
                ImageLoader.FitFor(image, ImageLoader.ScreenshotRatio),
                new RelayCommand(() => openViewer?.Invoke(paths, index))));
        }

        ShotItems = shots;

        if (loadAchievements is not null)
        {
            _ = LoadAchievementsAsync(loadAchievements);
        }
    }

    private const int AchievementLimit = 40;

    public ObservableCollection<AchievementItem> AchievementItems { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowAchievements))]
    private string _achievementsSummary = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowAchievements))]
    private string _achievementsProblem = string.Empty;

    [ObservableProperty]
    private string _achievementsMore = string.Empty;

    /// <summary>The section appears only when Steam has something to say about this game.</summary>
    public bool ShowAchievements => AchievementsSummary.Length > 0 || AchievementsProblem.Length > 0;

    private async Task LoadAchievementsAsync(Func<Game, Task<IReadOnlyList<SteamAchievement>?>> load)
    {
        try
        {
            if (await load(_game) is not { Count: > 0 } list)
            {
                return;
            }

            var unlocked = list.Count(a => a.Unlocked);
            AchievementsSummary = $"{unlocked} of {list.Count} unlocked";
            foreach (var a in list.Take(AchievementLimit))
            {
                AchievementItems.Add(AchievementItem.From(a));
            }

            AchievementsMore = list.Count > AchievementLimit ? $"and {list.Count - AchievementLimit} more" : string.Empty;
        }
        catch (SteamApiException ex)
        {
            AchievementsProblem = ex.Message;
        }
        catch (Exception)
        {
            AchievementsProblem = "Could not read achievements from Steam.";
        }
    }

    public ViewOptions Options { get; }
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
    public string StatusPill { get; }
    public string PublisherText { get; }
    public string InfoLine { get; }
    public string PlatformText => "Windows";
    public IReadOnlyList<string> Chips { get; }
    public bool IsFinished { get; }
    public double HeroRatio { get; }
    public bool IsFavorite { get; }
    public bool IsHidden { get; }
    public bool IsRemoved { get; }
    public bool NeedsExecutableCheck { get; }
    public IBrush HeroBrush { get; }
    public Bitmap? HeroImage { get; }
    public Bitmap? LogoImage { get; }
    public bool HasLogo => LogoImage is not null;
    public bool ShowHeroTitle => LogoImage is null && HeroImage is null;
    public IReadOnlyList<ShotItem> ShotItems { get; }
    public bool HasShots => ShotItems.Count > 0;

    public Task RunAsync(GameAction action) => _run(action);

    [RelayCommand] private void Close() => _close?.Invoke();
    [RelayCommand] private Task Play() => _run(GameAction.Play);
    [RelayCommand] private Task FetchInfo() => _run(GameAction.FetchInfo);
    [RelayCommand] private Task Edit() => _run(GameAction.Edit);
    [RelayCommand] private Task ToggleFavorite() => _run(GameAction.ToggleFavorite);
    [RelayCommand] private Task ChooseExecutable() => _run(GameAction.ChooseExecutable);
}

public sealed record AchievementItem(string Name, string Description, string Mark, string Detail, double Opacity)
{
    public static AchievementItem From(SteamAchievement a)
    {
        var parts = new List<string>();
        if (a.Unlocked && a.UnlockedAtUtc is { } at)
        {
            parts.Add($"Unlocked {at.ToLocalTime():MMM d, yyyy}");
        }

        if (a.GlobalPercent is { } p)
        {
            parts.Add($"{p.ToString("0.#", CultureInfo.InvariantCulture)}% of players");
        }

        return new AchievementItem(a.Name, a.Description, a.Unlocked ? "✓" : "○", string.Join(" · ", parts), a.Unlocked ? 1.0 : 0.6);
    }
}

public sealed record ShotItem(Bitmap Image, Stretch Fit, ICommand OpenCommand);
