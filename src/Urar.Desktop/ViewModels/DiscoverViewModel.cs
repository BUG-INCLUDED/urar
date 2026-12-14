using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Urar.Application.Discover;
using Urar.Desktop.Services;

namespace Urar.Desktop.ViewModels;

/// <summary>One recommendation as the Discover page shows it.</summary>
public sealed partial class DiscoverCardViewModel : ObservableObject
{
    private readonly DiscoverItem _item;
    private readonly IShell _shell;
    private readonly Action<DiscoverCardViewModel> _dismiss;

    public DiscoverCardViewModel(DiscoverItem item, IShell shell, Action<DiscoverCardViewModel> dismiss, Action<DiscoverCardViewModel> open)
    {
        _portrait = item.Portrait;
        _item = item;
        _shell = shell;
        _dismiss = dismiss;
        OpenCommand = new RelayCommand(() => open(this));
        Name = item.Name;
        Why = string.Join(" · ", item.Reasons.Take(3).Select(r => r.StartsWith("You play a lot of ", StringComparison.Ordinal) ? "You play a lot of " + Short(r["You play a lot of ".Length..]) : r));
        Description = item.Description ?? string.Empty;
        Price = item.Price ?? string.Empty;
        _ = LoadImageAsync(item.ImageFile);
        ArtBrush = PlaceholderArt.Brush(item.Name, wide: true);

        ReleaseText = item.ReleaseDate?.ToString("MMM d, yyyy", CultureInfo.InvariantCulture)
            ?? item.Year?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

        var facts = new List<string>();
        if (!string.IsNullOrWhiteSpace(item.Developer))
        {
            facts.Add(item.Developer!);
        }

        if (item.Genres.Count > 0)
        {
            facts.Add(string.Join(", ", item.Genres.Take(3).Select(Short)));
        }

        Facts = string.Join(" · ", facts);
    }

    public DiscoverItem Item => _item;
    public string Key => _item.Key;
    public string ReleaseText { get; }
    public string Name { get; }
    public string Facts { get; }
    public string Why { get; }
    public string Description { get; }
    public string Price { get; }
    private readonly bool _portrait;

    /// <summary>The picture is decoded off the UI thread, so a page of eighty cards opens at once.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasImage), nameof(HasNoImage), nameof(ImageStretch))]
    private Bitmap? _image;

    public IBrush ArtBrush { get; }
    public IRelayCommand OpenCommand { get; }
    public bool HasImage => Image is not null;
    public Stretch ImageStretch => Stretch.UniformToFill;

    /// <summary>Under the cover: developer and genres, as on the card.</summary>
    public string GenresText => string.Join(", ", _item.Genres.Take(3).Select(Short));
    public string DeveloperText => _item.Developer ?? string.Empty;
    public bool HasPrice => Price.Length > 0;
    public bool HasDescription => Description.Length > 0;
    public bool HasNoStore => !HasSteam && !HasGog && !HasEpic;

    private async Task LoadImageAsync(string? file)
    {
        if (string.IsNullOrWhiteSpace(file))
        {
            return;
        }

        var bitmap = await Task.Run(() => ImageLoader.Load(file, 420));
        Image = bitmap;
    }
    public bool HasSteam => _item.SteamAppId is not null && StoreRules.ShowsButton(_item.SteamAvailability);
    public bool IsDlc => _item.Kind == ItemKind.Dlc;

    /// <summary>GAME, DLC or EXPANSION, shown on the cover.</summary>
    public string KindLabel => _item.Kind != ItemKind.Dlc ? "GAME"
        : _item.Name.Contains("expansion", StringComparison.OrdinalIgnoreCase) ? "EXPANSION" : "DLC";

    /// <summary>The year, with NEW for a release in the last 90 days and EARLY for one that is not out yet.</summary>
    public string BadgeText
    {
        get
        {
            var year = _item.ReleaseDate?.Year ?? _item.Year;
            if (year is null)
            {
                return string.Empty;
            }

            var tag = string.Empty;
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            if (_item.SteamAvailability == StoreAvailability.ComingSoon || _item.ReleaseDate > today)
            {
                tag = " · EARLY";
            }
            else if (_item.ReleaseDate is { } released && today.DayNumber - released.DayNumber <= 90)
            {
                tag = " · NEW";
            }

            return year.Value.ToString(CultureInfo.InvariantCulture) + tag;
        }
    }

    public bool HasBadge => BadgeText.Length > 0;
    public string TitleCaps => _item.Name.ToUpperInvariant();

    /// <summary>"Strategy / RPG · $29.99" under the cover.</summary>
    public string PriceLine =>
        _item.PriceCents == 0 ? "FREE"
        : Price.Length > 0 ? Price
        : _item.SteamAvailability == StoreAvailability.ComingSoon ? "COMING SOON"
        : "Price unknown";

    public string CardMeta => PriceLine;

    /// <summary>"2025 · NEW · STRATEGY / RPG · $29.99" at the top of the pop-up.</summary>
    public string PopupMeta => string.Join(" · ", new[] { BadgeText, PriceLine }.Where(t => t.Length > 0)).ToUpperInvariant();
    public string EpicSearchUrl => DiscoverLinks.EpicSearch(_item.Name);
    public bool ShowEpicSearch => !HasEpic;
    public bool ShowSteamSearch => !HasSteam;
    public bool ShowGogSearch => !HasGog;

    [RelayCommand]
    private void SearchSteam() => _shell.OpenUrl($"https://store.steampowered.com/search/?term={Uri.EscapeDataString(_item.Name)}");

    [RelayCommand]
    private void SearchGog() => _shell.OpenUrl($"https://www.gog.com/en/games?query={Uri.EscapeDataString(_item.Name)}");

    [RelayCommand]
    private void SearchEpic() => _shell.OpenUrl(EpicSearchUrl);
    public string KindBadge => _item.BaseGame is { Length: > 0 } ? "DLC" : "Add-on";
    public string BaseGameLine => _item.BaseGame is { Length: > 0 } b ? $"Expansion of {b}" : "Expansion or add-on";
    public string EditionLine => _item.EditionName is { Length: > 0 } e ? $"Latest version: {e}" : string.Empty;
    public bool HasEditionLine => EditionLine.Length > 0;
    public string SteamStatus => _item.SteamAvailability == StoreAvailability.ComingSoon ? "Coming soon on Steam" : string.Empty;
    public bool HasGog => DiscoverLinks.GogSlug(_item.GogSlug) is not null;
    public bool HasEpic => _item.EpicSlug is { Length: > 0 };
    public bool HasNoImage => Image is null;

    /// <summary>"Platformer" stays, "Action RPG (ARPG)" becomes "Action RPG".</summary>
    private static string Short(string genre)
    {
        var open = genre.IndexOf(" (", StringComparison.Ordinal);
        return open > 0 ? genre[..open] : genre;
    }

    [RelayCommand]
    private void OpenSteam()
    {
        if (_item.SteamAppId is { } id)
        {
            _shell.OpenUrl(DiscoverLinks.Steam(id));
        }
    }

    [RelayCommand]
    private void OpenGog()
    {
        if (DiscoverLinks.GogSlug(_item.GogSlug) is { } slug)
        {
            _shell.OpenUrl(DiscoverLinks.Gog(slug));
        }
    }

    [RelayCommand]
    private void OpenEpic()
    {
        if (_item.EpicSlug is { Length: > 0 } slug)
        {
            _shell.OpenUrl(DiscoverLinks.Epic(slug));
        }
    }

    [RelayCommand]
    private void NotInterested() => _dismiss(this);
}

public sealed record SortChoice(string Name, DiscoverSort Sort);

public sealed partial class DiscoverViewModel(DiscoverService service, IShell shell, ViewOptions options) : ViewModelBase
{
    private IReadOnlyList<DiscoverItem> _visible = [];

    private static readonly SortChoice[] SortList =
    [
        new("Best match", DiscoverSort.BestMatch),
        new("Newest first", DiscoverSort.Newest),
        new("Oldest first", DiscoverSort.Oldest),
        new("Price: low to high", DiscoverSort.PriceLow),
        new("Price: high to low", DiscoverSort.PriceHigh),
        new("Name", DiscoverSort.Name),
    ];

    public IReadOnlyList<SortChoice> Sorts => SortList;
    public ViewOptions Options => options;

    [ObservableProperty]
    private SortChoice _selectedSort = SortList[0];

    partial void OnSelectedSortChanged(SortChoice value) => Arrange();

    /// <summary>Applies the "Hide DLC and expansions" switch without asking any store again.</summary>
    public void Rearrange() => Arrange();

    private CancellationTokenSource? _cancel;
    private bool _shown;
    private bool _checked;

    /// <summary>Shows the last run straight away, without asking any store. Pictures fill in as they are decoded.</summary>
    public void ShowCached()
    {
        if (_shown || service.Cached is not { } cached)
        {
            return;
        }

        _shown = true;
        Show(cached);
    }

    /// <summary>Called a minute after URAR starts. Does nothing when the user turned it off or the last run is recent.</summary>
    public async Task StartInBackgroundAsync()
    {
        if (!options.DiscoverInBackground || IsBusy)
        {
            return;
        }

        await LoadAsync();
    }

    public ObservableCollection<DiscoverCardViewModel> Items { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy), nameof(ShowEmpty))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string _status = string.Empty;

    [ObservableProperty]
    private string _note = string.Empty;

    [ObservableProperty]
    private string _refreshTip = "Look for new games";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmpty))]
    private bool _hasItems;

    /// <summary>The recommendation open in the pop-up, if any.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetailsOpen))]
    private DiscoverCardViewModel? _selected;

    public bool IsDetailsOpen => Selected is not null;

    [RelayCommand]
    private void CloseDetails() => Selected = null;

    public bool IsNotBusy => !IsBusy;
    public bool ShowEmpty => !HasItems && !IsBusy;

    /// <summary>Shows the last run. When there is none, or it is over a week old, a new run starts by itself.</summary>
    public async Task LoadAsync()
    {
        ShowCached();
        if (_checked || IsBusy)
        {
            return;
        }

        _checked = true;
        if (service.IsStale(service.Cached))
        {
            await RunAsync();
        }
    }

    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private Task RefreshAsync() => RunAsync();

    [RelayCommand]
    private void Cancel() => _cancel?.Cancel();

    private async Task RunAsync()
    {
        IsBusy = true;
        Note = string.Empty;
        _cancel = new CancellationTokenSource();
        try
        {
            var progress = new Progress<string>(text => Status = text);
            var token = _cancel.Token;
            Show(await Task.Run(() => service.BuildAsync(progress, token, early => Avalonia.Threading.Dispatcher.UIThread.Post(() => Show(early)))));
            Status = string.Empty;
        }
        catch (OperationCanceledException)
        {
            Status = "Stopped. What was found before stays as it was.";
        }
        catch (Exception ex) when (ex is DiscoverException or HttpRequestException)
        {
            Note = ex.Message;
            Status = string.Empty;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Show(DiscoverResult result)
    {
        _visible = service.Visible(result);
        Arrange();
        Note = result.Note ?? string.Empty;
        var age = DateTime.UtcNow - result.GeneratedAtUtc;
        var when = age.TotalHours < 1 ? "just now" : age.TotalDays < 1 ? "today" : $"{(int)age.TotalDays} days ago";
        var owned = result.LeftOutOwned > 0 ? $" Left out {result.LeftOutOwned} games you already have." : string.Empty;
        var stats = string.IsNullOrEmpty(result.Stats) ? string.Empty : " " + result.Stats;

        // Nothing stays on the page once the search is over; the details live in the Refresh button's tooltip.
        RefreshTip = $"Updated {when}, based on your {result.SeedCount} most played games.{owned}{stats}";
    }

    /// <summary>Lays the recommendations out in the chosen order, without asking any source again.</summary>
    private void Arrange()
    {
        Items.Clear();
        foreach (var item in DiscoverSorting.Apply(_visible, SelectedSort.Sort))
        {
            if (options.HideDlc && item.Kind == ItemKind.Dlc)
            {
                continue;
            }

            Items.Add(new DiscoverCardViewModel(item, shell, Dismiss, Open));
        }

        HasItems = Items.Count > 0;
    }

    private void Open(DiscoverCardViewModel card) => Selected = card;

    private void Dismiss(DiscoverCardViewModel card)
    {
        Selected = null;
        service.Dismiss(card.Key);
        _visible = _visible.Where(i => i.Key != card.Key).ToList();
        Items.Remove(card);
        HasItems = Items.Count > 0;
    }
}
