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

        var facts = new List<string>();
        if (item.Year is { } y)
        {
            facts.Add(y.ToString(CultureInfo.InvariantCulture));
        }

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

    public string Key => _item.Key;
    public string Name { get; }
    public string Facts { get; }
    public string Why { get; }
    public string Description { get; }
    public string Price { get; }
    public Bitmap? Image { get; }
    public IBrush ArtBrush { get; }
    public bool HasImage => Image is not null;
    public bool HasSteam => _item.SteamAppId is not null;
    public bool HasGog => _item.GogSlug is { Length: > 0 };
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
            _shell.OpenUrl($"https://store.steampowered.com/app/{id}");
        }
    }

    [RelayCommand]
    private void OpenGog()
    {
        if (_item.GogSlug is { Length: > 0 } slug)
        {
            _shell.OpenUrl($"https://www.gog.com/game/{Uri.EscapeDataString(slug)}");
        }
    }

    [RelayCommand]
    private void OpenEpic()
    {
        if (_item.EpicSlug is { Length: > 0 } slug)
        {
            _shell.OpenUrl($"https://store.epicgames.com/en-US/p/{Uri.EscapeDataString(slug)}");
        }
    }

    [RelayCommand]
    private void NotInterested() => _dismiss(this);
}

public sealed partial class DiscoverViewModel(DiscoverService service, IShell shell) : ViewModelBase
{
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
        Items.Clear();
        foreach (var item in service.Visible(result))
        {
            Items.Add(new DiscoverCardViewModel(item, shell, Dismiss));
        }

        HasItems = Items.Count > 0;
        Note = result.Note ?? string.Empty;
        var age = DateTime.UtcNow - result.GeneratedAtUtc;
        var when = age.TotalHours < 1 ? "just now" : age.TotalDays < 1 ? "today" : $"{(int)age.TotalDays} days ago";
        var owned = result.LeftOutOwned > 0 ? $" Left out {result.LeftOutOwned} games you already have." : string.Empty;
        Status = $"Updated {when}, based on your {result.SeedCount} most played games.{owned}";
    }

    private void Dismiss(DiscoverCardViewModel card)
    {
        service.Dismiss(card.Key);
        Items.Remove(card);
        HasItems = Items.Count > 0;
    }
}
