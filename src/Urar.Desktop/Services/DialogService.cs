using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Urar.Application.Metadata;

namespace Urar.Desktop.Services;

public sealed class DialogService(MetadataProviderCatalog catalog, MetadataService metadata) : IDialogService
{
    public async Task ShowSourcesAsync()
    {
        var owner = (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (owner is not null)
        {
            await new SourcesWindow(catalog).ShowDialog<bool>(owner);
        }
    }

    public async Task ShowInformationAsync(Guid gameId)
    {
        var owner = (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (owner is not null)
        {
            await new InformationWindow(metadata, gameId).ShowDialog(owner);
        }
    }

    public async Task<bool> ConfirmAsync(string title, string message, string confirmText)
    {
        var owner = (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (owner is null)
        {
            return false;
        }

        var dialog = new ConfirmWindow(title, message, confirmText);
        return await dialog.ShowDialog<bool>(owner);
    }

    public async Task<MatchPick?> PickMatchAsync(
        string gameName,
        IReadOnlyList<(string Id, string Name)> sources,
        Func<string, string, Task<IReadOnlyList<MetadataMatch>>> search)
    {
        var owner = (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (owner is null)
        {
            return null;
        }

        var dialog = new MatchWindow(gameName, sources, search);
        return await dialog.ShowDialog<MatchPick?>(owner);
    }

    public async Task<int> ReviewMatchesAsync(
        IReadOnlyList<ReviewItem> items,
        Func<string, Task<IReadOnlyList<MetadataMatch>>> search,
        Func<Guid, MetadataMatch, Task> apply)
    {
        var owner = (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (owner is null || items.Count == 0)
        {
            return 0;
        }

        var dialog = new ReviewWindow(items, search, apply);
        await dialog.ShowDialog(owner);
        return dialog.Applied;
    }
}

/// <summary>One page per game that was not recognised. Matches are applied as you go, so closing early loses nothing.</summary>
internal sealed class ReviewWindow : Window
{
    private static readonly IBrush Grey = new SolidColorBrush(Color.Parse("#8A8A92"));
    private static readonly IBrush Red = new SolidColorBrush(Color.Parse("#E98468"));

    private readonly IReadOnlyList<ReviewItem> _items;
    private readonly Func<string, Task<IReadOnlyList<MetadataMatch>>> _search;
    private readonly Func<Guid, MetadataMatch, Task> _apply;

    private readonly TextBlock _progress = new() { FontSize = 12, Foreground = Grey };
    private readonly TextBlock _name = new() { FontSize = 22, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _folder = new() { FontSize = 12, Foreground = Grey, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBox _query = new() { PlaceholderText = "Search by name", Height = 40, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly ListBox _results = new() { Height = 240 };
    private readonly TextBlock _status = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private readonly Button _use = new() { Content = "Use this match", Height = 40, Padding = new Thickness(22, 0), VerticalContentAlignment = VerticalAlignment.Center, IsEnabled = false };
    private readonly Button _skip = new() { Content = "Skip", Height = 40, Padding = new Thickness(22, 0), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly Button _stop = new() { Content = "Stop", Height = 40, Padding = new Thickness(22, 0), VerticalContentAlignment = VerticalAlignment.Center };

    private IReadOnlyList<MetadataMatch> _found = [];
    private int _index;

    public int Applied { get; private set; }

    public ReviewWindow(IReadOnlyList<ReviewItem> items, Func<string, Task<IReadOnlyList<MetadataMatch>>> search, Func<Guid, MetadataMatch, Task> apply)
    {
        _items = items;
        _search = search;
        _apply = apply;

        Title = "Games URAR did not recognise";
        Width = 560;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.Parse("#121213"));
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;

        var find = new Button { Content = "Search", Height = 40, Padding = new Thickness(18, 0), VerticalContentAlignment = VerticalAlignment.Center };
        find.Click += async (_, _) => await RunSearchAsync();
        _query.KeyDown += async (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                await RunSearchAsync();
            }
        };

        _use.Classes.Add("primary");
        _use.Click += async (_, _) => await UseSelectedAsync();
        _results.SelectionChanged += (_, _) => _use.IsEnabled = _results.SelectedIndex >= 0;
        _results.DoubleTapped += async (_, _) => await UseSelectedAsync();
        _skip.Click += (_, _) => Next();
        _stop.Click += (_, _) => Close();

        var searchRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        searchRow.Children.Add(_query);
        Grid.SetColumn(find, 1);
        searchRow.Children.Add(find);

        Content = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 12,
            Children =
            {
                _progress,
                _name,
                _folder,
                new TextBlock { Text = "Pick what this game really is, or skip it. You can match it later from the ••• menu.", TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = Grey },
                searchRow,
                _results,
                _status,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 10,
                    Children = { _stop, _skip, _use },
                },
            },
        };

        Opened += async (_, _) => await ShowPageAsync();
    }

    private async Task ShowPageAsync()
    {
        var item = _items[_index];
        _progress.Text = $"Game {_index + 1} of {_items.Count}";
        _name.Text = item.Name;
        _folder.Text = item.Folder ?? string.Empty;
        _folder.IsVisible = !string.IsNullOrEmpty(item.Folder);
        _query.Text = item.Name;
        _found = [];
        _results.ItemsSource = null;
        _use.IsEnabled = false;
        await RunSearchAsync();
    }

    private async Task RunSearchAsync()
    {
        var text = _query.Text?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        SetStatus("Searching…", error: false);
        try
        {
            _found = await _search(text);
            _results.ItemsSource = _found.Select(m =>
                string.Join("  ·  ", new[] { m.Name, m.Year?.ToString(System.Globalization.CultureInfo.InvariantCulture), m.Developer }.Where(p => !string.IsNullOrEmpty(p)))).ToList();
            SetStatus(_found.Count == 0 ? "Nothing found. Try a shorter name, or skip this game." : string.Empty, error: false);
        }
        catch (MetadataException ex)
        {
            _found = [];
            _results.ItemsSource = null;
            SetStatus(ex.Message, error: true);
        }
    }

    private async Task UseSelectedAsync()
    {
        if (_results.SelectedIndex < 0 || _results.SelectedIndex >= _found.Count)
        {
            return;
        }

        _use.IsEnabled = false;
        SetStatus("Saving…", error: false);
        try
        {
            await _apply(_items[_index].Id, _found[_results.SelectedIndex]);
            Applied++;
            Next();
        }
        catch (MetadataException ex)
        {
            SetStatus(ex.Message, error: true);
            _use.IsEnabled = _results.SelectedIndex >= 0;
        }
    }

    private async void Next()
    {
        _index++;
        if (_index >= _items.Count)
        {
            Close();
            return;
        }

        await ShowPageAsync();
    }

    private void SetStatus(string text, bool error)
    {
        _status.Text = text;
        _status.Foreground = error ? Red : Grey;
    }
}

internal sealed class MatchWindow : Window
{
    private readonly Func<string, string, Task<IReadOnlyList<MetadataMatch>>> _search;
    private readonly IReadOnlyList<(string Id, string Name)> _sources;
    private readonly ComboBox _source = new() { MinWidth = 200 };
    private readonly TextBox _query = new() { PlaceholderText = "Game name", Height = 40, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly ListBox _results = new() { Height = 260 };
    private readonly TextBlock _status = new() { FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#8A8A92")), TextWrapping = TextWrapping.Wrap };
    private readonly Button _use = new() { Content = "Use this match", Height = 40, Padding = new Thickness(22, 0), VerticalContentAlignment = VerticalAlignment.Center, IsEnabled = false };
    private IReadOnlyList<MetadataMatch> _found = [];

    public MatchWindow(string gameName, IReadOnlyList<(string Id, string Name)> sources, Func<string, string, Task<IReadOnlyList<MetadataMatch>>> search)
    {
        _search = search;
        _sources = sources;
        _source.ItemsSource = sources.Select(s => s.Name).ToList();
        _source.SelectedIndex = 0;
        _source.SelectionChanged += async (_, _) => await RunSearchAsync();
        Title = "Match game";
        Width = 520;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.Parse("#121213"));
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
        _query.Text = gameName;

        var find = new Button { Content = "Search", Height = 40, Padding = new Thickness(18, 0), VerticalContentAlignment = VerticalAlignment.Center };
        find.Click += async (_, _) => await RunSearchAsync();
        _query.KeyDown += async (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                await RunSearchAsync();
            }
        };

        _use.Classes.Add("primary");
        _use.Click += (_, _) => Close(Pick());
        _results.SelectionChanged += (_, _) => _use.IsEnabled = _results.SelectedIndex >= 0;
        _results.DoubleTapped += (_, _) =>
        {
            if (_results.SelectedIndex >= 0)
            {
                Close(Pick());
            }
        };

        var cancel = new Button { Content = "Cancel", Height = 40, Padding = new Thickness(22, 0), VerticalContentAlignment = VerticalAlignment.Center };
        cancel.Click += (_, _) => Close(null);

        var searchRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        searchRow.Children.Add(_query);
        Grid.SetColumn(find, 1);
        searchRow.Children.Add(find);

        Content = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 14,
            Children =
            {
                new TextBlock { Text = "Pick the game this really is. Anything you edited by hand is kept.", TextWrapping = TextWrapping.Wrap, FontSize = 14 },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 10,
                    IsVisible = sources.Count > 0,
                    Children = { new TextBlock { Text = "Search in", VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(Color.Parse("#8A8A92")) }, _source },
                },
                searchRow,
                _results,
                _status,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 10,
                    Children = { cancel, _use },
                },
            },
        };

        Opened += async (_, _) => await RunSearchAsync();
    }

    private MatchPick? Pick() =>
        _results.SelectedIndex >= 0 && _found.Count > _results.SelectedIndex
            ? new MatchPick(_sources[Math.Max(0, _source.SelectedIndex)].Id, _found[_results.SelectedIndex])
            : null;

    private async Task RunSearchAsync()
    {
        var text = _query.Text?.Trim();
        if (string.IsNullOrEmpty(text) || _sources.Count == 0)
        {
            return;
        }

        _status.Text = "Searching…";
        try
        {
            _found = await _search(_sources[Math.Max(0, _source.SelectedIndex)].Id, text);
            _results.ItemsSource = _found.Select(m =>
                string.Join("  ·  ", new[] { m.Name, m.Year?.ToString(System.Globalization.CultureInfo.InvariantCulture), m.Developer }.Where(p => !string.IsNullOrEmpty(p)))).ToList();
            _status.Text = _found.Count == 0 ? "Nothing found. Try a shorter name." : string.Empty;
        }
        catch (MetadataException ex)
        {
            _found = [];
            _results.ItemsSource = null;
            _status.Text = ex.Message;
        }
    }
}

internal sealed class ConfirmWindow : Window
{
    public ConfirmWindow(string title, string message, string confirmText)
    {
        Title = title;
        Width = 440;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.Parse("#121213"));
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;

        var confirm = new Button { Content = confirmText, Height = 40, Padding = new Thickness(22, 0), VerticalContentAlignment = VerticalAlignment.Center };
        confirm.Classes.Add("primary");
        confirm.Click += (_, _) => Close(true);

        var cancel = new Button { Content = "Cancel", Height = 40, Padding = new Thickness(22, 0), VerticalContentAlignment = VerticalAlignment.Center };
        cancel.Click += (_, _) => Close(false);

        Content = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 22,
            Children =
            {
                new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, FontSize = 14 },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 10,
                    Children = { cancel, confirm },
                },
            },
        };
    }
}
