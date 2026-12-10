using System.Globalization;
using System.Windows.Input;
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

    public GameDetailsViewModel(Game game, Func<GameAction, Task> run, Action<IReadOnlyList<string>, int>? openViewer = null)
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
        Facts = BuildFacts(game);
    }

    private static List<DetailFact> BuildFacts(Game game)
    {
        var facts = new List<DetailFact>();
        void Add(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                facts.Add(new DetailFact(label, value));
            }
        }

        Add("Publisher", game.Publisher);
        Add("Series", game.Series);
        Add("Franchise", game.Franchise);
        Add("Tags", game.Tags.Count > 0 ? string.Join(", ", game.Tags) : null);
        Add("Store", game.SourceStore switch
        {
            SourceStore.Steam => "Steam",
            SourceStore.Epic => "Epic Games",
            SourceStore.Gog => "GOG",
            SourceStore.Folder => "Found in a games folder",
            _ => "Added by hand",
        });
        Add("Install folder", game.InstallPath is { } path ? (game.IsMissing ? $"{path} (not found)" : path) : "Not installed");
        Add("Program", game.ExecutablePath is { } exe ? Path.GetFileName(exe) : null);
        Add("Added to URAR", game.CreatedAtUtc.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.InvariantCulture));
        Add("Information from", InfoSources(game));
        Add("Edited by you", game.OverriddenFields.Count > 0 ? string.Join(", ", game.OverriddenFields) : null);
        return facts;
    }

    private static string InfoSources(Game game)
    {
        var ids = game.FieldSources
            .Select(e => e.Split('=', 2))
            .Where(p => p.Length == 2)
            .Select(p => p[1])
            .Distinct()
            .Select(id => id switch { "steam" => "Steam", "gog" => "GOG", "igdb" => "IGDB", _ => id })
            .ToList();
        if (ids.Count > 0)
        {
            return string.Join(", ", ids);
        }

        return game.MetadataSource switch
        {
            MetadataSourceKind.Igdb => "IGDB",
            MetadataSourceKind.SteamStore => "Steam",
            MetadataSourceKind.Gog => "GOG",
            MetadataSourceKind.Manual => "You, by hand",
            _ => "No information yet",
        };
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
    public IReadOnlyList<DetailFact> Facts { get; }
    public bool HasShots => ShotItems.Count > 0;

    public Task RunAsync(GameAction action) => _run(action);

    [RelayCommand] private Task Play() => _run(GameAction.Play);
    [RelayCommand] private Task Edit() => _run(GameAction.Edit);
    [RelayCommand] private Task ToggleFavorite() => _run(GameAction.ToggleFavorite);
    [RelayCommand] private Task ChooseExecutable() => _run(GameAction.ChooseExecutable);
}

public sealed record DetailFact(string Label, string Value);

public sealed record ShotItem(Bitmap Image, Stretch Fit, ICommand OpenCommand);
