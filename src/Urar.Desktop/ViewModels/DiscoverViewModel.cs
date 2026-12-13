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

    public DiscoverCardViewModel(DiscoverItem item, IShell shell, Action<DiscoverCardViewModel> dismiss)
    {
        _item = item;
        _shell = shell;
        _dismiss = dismiss;
        Name = item.Name;
        Why = string.Join(" · ", item.Reasons.Take(3).Select(r => r.StartsWith("You play a lot of ", StringComparison.Ordinal) ? "You play a lot of " + Short(r["You play a lot of ".Length..]) : r));
        Description = item.Description ?? string.Empty;
        Price = item.Price ?? string.Empty;
        Image = ImageLoader.Load(item.ImageFile, 460);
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
    public Bitmap? Image { get; }
    public IBrush ArtBrush { get; }
    public bool HasImage => Image is not null;
    public bool HasSteam => _item.SteamAppId is not null;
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

    [ObservableProperty]
    private SortChoice _selectedSort = SortList[0];

    partial void OnSelectedSortChanged(SortChoice value) => Arrange();

    /// <summary>Called a minute after URAR starts. Does nothing when the user turned it off or the last run is recent.</summary>
    public async Task StartInBackgroundAsync()
    {
        if (!options.DiscoverInBackground || IsBusy)
        {
            return;
        }

        var cached = service.Cached;
        if (!_loaded && cached is not null)
        {
            _loaded = true;
            Show(cached);
        }

        if (service.IsStale(cached))
        {
            _loaded = true;
            await RunAsync();
        }
    }

    private CancellationTokenSource? _cancel;
    private bool _loaded;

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
    [NotifyPropertyChangedFor(nameof(ShowEmpty))]
    private bool _hasItems;

    public bool IsNotBusy => !IsBusy;
    public bool ShowEmpty => !HasItems && !IsBusy;

    /// <summary>Shows the last run. When there is none, or it is over a week old, a new run starts by itself.</summary>
    public async Task LoadAsync()
    {
        if (_loaded || IsBusy)
        {
            return;
        }

        _loaded = true;
        var cached = service.Cached;
        if (cached is not null)
        {
            Show(cached);
        }

        if (service.IsStale(cached))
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
            Show(await Task.Run(() => service.BuildAsync(progress, _cancel.Token)));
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
        Status = $"Updated {when}, based on your {result.SeedCount} most played games.{owned}";
    }

    /// <summary>Lays the recommendations out in the chosen order, without asking any source again.</summary>
    private void Arrange()
    {
        Items.Clear();
        foreach (var item in DiscoverSorting.Apply(_visible, SelectedSort.Sort))
        {
            Items.Add(new DiscoverCardViewModel(item, shell, Dismiss));
        }

        HasItems = Items.Count > 0;
    }

    private void Dismiss(DiscoverCardViewModel card)
    {
        service.Dismiss(card.Key);
        _visible = _visible.Where(i => i.Key != card.Key).ToList();
        Items.Remove(card);
        HasItems = Items.Count > 0;
    }
}
