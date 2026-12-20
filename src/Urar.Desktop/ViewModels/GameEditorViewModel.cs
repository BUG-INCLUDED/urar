using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Urar.Application.Artwork;
using Urar.Application.Games;
using Urar.Desktop.Services;
using Urar.Domain.Games;

namespace Urar.Desktop.ViewModels;

public sealed partial class GameEditorViewModel : ObservableObject
{
    private const string DateFormat = "yyyy-MM-dd";

    private readonly Game _game;
    private readonly IGameRepository _repository;
    private readonly IArtworkStore _artwork;
    private readonly IImagePicker _picker;
    private readonly Func<bool, Task> _close;
    private readonly List<string> _screenshotPaths;
    private string? _coverPath;
    private string? _heroPath;
    private string? _logoPath;

    public GameEditorViewModel(Game game, IGameRepository repository, IArtworkStore artwork, IImagePicker picker, Func<bool, Task> close)
    {
        _game = game;
        _repository = repository;
        _artwork = artwork;
        _picker = picker;
        _close = close;

        _coverPath = game.CoverPath;
        _heroPath = game.HeroPath;
        _logoPath = game.LogoPath;
        _screenshotPaths = [.. game.ScreenshotPaths];
        _coverImage = ImageLoader.Load(_coverPath, 400);
        _heroImage = ImageLoader.Load(_heroPath, 1000);
        _logoImage = ImageLoader.Load(_logoPath, 400);
        foreach (var path in _screenshotPaths)
        {
            if (ImageLoader.Load(path, 320) is { } thumb)
            {
                Screenshots.Add(thumb);
            }
        }

        _screenshotsLabel = $"Screenshots ({_screenshotPaths.Count})";

        _name = game.Name;
        _developer = game.Developer ?? string.Empty;
        _publisher = game.Publisher ?? string.Empty;
        _releaseDateText = game.ReleaseDate?.ToString(DateFormat, CultureInfo.InvariantCulture) ?? string.Empty;
        _genresText = string.Join(", ", game.Genres);
        _tagsText = string.Join(", ", game.Tags);
        _series = game.Series ?? string.Empty;
        _franchise = game.Franchise ?? string.Empty;
        _description = game.Description ?? string.Empty;

        var checks = new (string Label, bool Ok)[]
        {
            ("Name", !string.IsNullOrWhiteSpace(game.Name)),
            ("Description", !string.IsNullOrWhiteSpace(game.Description)),
            ("Developer", !string.IsNullOrWhiteSpace(game.Developer)),
            ("Release date", game.ReleaseDate is not null),
            ("Genres", game.Genres.Count > 0),
            ("Cover", !string.IsNullOrWhiteSpace(game.CoverPath)),
        };
        Quality = [.. checks.Select(c => new QualityItem(c.Label, c.Ok))];
        QualityText = $"{checks.Count(c => c.Ok) * 100 / checks.Length}%";
        SourceText = game.MetadataSource switch
        {
            MetadataSourceKind.Igdb => "IGDB",
            MetadataSourceKind.Manual => "Manual",
            _ => "None yet",
        };
    }

    public IReadOnlyList<QualityItem> Quality { get; }
    public string QualityText { get; }
    public string SourceText { get; }
    public string Title => $"Edit {_game.Name}";

    public ObservableCollection<Bitmap> Screenshots { get; } = [];

    [ObservableProperty] private Bitmap? _coverImage;
    [ObservableProperty] private Bitmap? _heroImage;
    [ObservableProperty] private Bitmap? _logoImage;
    [ObservableProperty] private string _screenshotsLabel;

    [ObservableProperty] private string _name;
    [ObservableProperty] private string _developer;
    [ObservableProperty] private string _publisher;
    [ObservableProperty] private string _releaseDateText;
    [ObservableProperty] private string _genresText;
    [ObservableProperty] private string _tagsText;
    [ObservableProperty] private string _series;
    [ObservableProperty] private string _franchise;
    [ObservableProperty] private string _description;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string _errorText = string.Empty;

    public bool HasError => ErrorText.Length > 0;

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            ErrorText = "A game needs a name.";
            return;
        }

        DateOnly? release = null;
        if (!string.IsNullOrWhiteSpace(ReleaseDateText))
        {
            if (!DateOnly.TryParseExact(ReleaseDateText.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                ErrorText = "Release date must look like 2020-12-31.";
                return;
            }

            release = parsed;
        }

        _game.ApplyEdit(new GameEdit(Name, Developer, Publisher, Description, release,
            Split(GenresText), Split(TagsText), Series, Franchise));

        _game.ApplyArtwork(_coverPath, _heroPath, _logoPath, _screenshotPaths);

        await _repository.UpdateDetailsAsync(_game);
        await _close(true);
    }

    [RelayCommand]
    private Task CancelAsync() => _close(false);

    [RelayCommand]
    private async Task ReplaceCoverAsync()
    {
        if (await PickAsync(ArtworkKind.Cover) is { } path)
        {
            _coverPath = path;
            CoverImage = ImageLoader.Load(path, 400);
        }
    }

    [RelayCommand]
    private async Task ReplaceBannerAsync()
    {
        if (await PickAsync(ArtworkKind.Hero) is { } path)
        {
            _heroPath = path;
            HeroImage = ImageLoader.Load(path, 1000);
        }
    }

    [RelayCommand]
    private async Task ReplaceLogoAsync()
    {
        if (await PickAsync(ArtworkKind.Logo) is { } path)
        {
            _logoPath = path;
            LogoImage = ImageLoader.Load(path, 400);
        }
    }

    [RelayCommand]
    private void RemoveLogo()
    {
        _logoPath = null;
        LogoImage = null;
    }

    [RelayCommand]
    private async Task AddScreenshotsAsync()
    {
        foreach (var source in await _picker.PickAsync(allowMultiple: true))
        {
            var path = await ImportAsync(ArtworkKind.Screenshot, source);
            if (path is not null && ImageLoader.Load(path, 320) is { } thumb)
            {
                _screenshotPaths.Add(path);
                Screenshots.Add(thumb);
            }
        }

        ScreenshotsLabel = $"Screenshots ({_screenshotPaths.Count})";
    }

    [RelayCommand]
    private void ClearScreenshots()
    {
        _screenshotPaths.Clear();
        Screenshots.Clear();
        ScreenshotsLabel = "Screenshots (0)";
    }

    private async Task<string?> PickAsync(ArtworkKind kind)
    {
        var picked = await _picker.PickAsync(allowMultiple: false);
        return picked.Count == 0 ? null : await ImportAsync(kind, picked[0]);
    }

    private async Task<string?> ImportAsync(ArtworkKind kind, string source)
    {
        try
        {
            ErrorText = string.Empty;
            return await _artwork.ImportAsync(_game.Id, kind, source);
        }
        catch (IOException ex)
        {
            ErrorText = $"Could not copy the image: {ex.Message}";
            return null;
        }
        catch (UnauthorizedAccessException ex)
        {
            ErrorText = $"Could not copy the image: {ex.Message}";
            return null;
        }
    }

    private static string[] Split(string text) =>
        text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
}

public sealed record QualityItem(string Label, bool Ok)
{
    public string Mark => Ok ? "✓" : "Missing";
}
