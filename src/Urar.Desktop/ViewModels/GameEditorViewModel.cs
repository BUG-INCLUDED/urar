using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Urar.Application.Games;
using Urar.Domain.Games;

namespace Urar.Desktop.ViewModels;

public sealed partial class GameEditorViewModel : ObservableObject
{
    private const string DateFormat = "yyyy-MM-dd";

    private readonly Game _game;
    private readonly IGameRepository _repository;
    private readonly Func<bool, Task> _close;

    public GameEditorViewModel(Game game, IGameRepository repository, Func<bool, Task> close)
    {
        _game = game;
        _repository = repository;
        _close = close;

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

        await _repository.UpdateAsync(_game);
        await _close(true);
    }

    [RelayCommand]
    private Task CancelAsync() => _close(false);

    private static string[] Split(string text) =>
        text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
}

public sealed record QualityItem(string Label, bool Ok)
{
    public string Mark => Ok ? "✓" : "Missing";
}
