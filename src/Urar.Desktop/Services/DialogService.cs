using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Urar.Application.Metadata;

namespace Urar.Desktop.Services;

public sealed class DialogService : IDialogService
{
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

    public async Task<MetadataMatch?> PickMatchAsync(string gameName, Func<string, Task<IReadOnlyList<MetadataMatch>>> search)
    {
        var owner = (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (owner is null)
        {
            return null;
        }

        var dialog = new MatchWindow(gameName, search);
        return await dialog.ShowDialog<MetadataMatch?>(owner);
    }
}

internal sealed class MatchWindow : Window
{
    private readonly Func<string, Task<IReadOnlyList<MetadataMatch>>> _search;
    private readonly TextBox _query = new() { PlaceholderText = "Game name", Height = 40, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly ListBox _results = new() { Height = 260 };
    private readonly TextBlock _status = new() { FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#8A8A92")), TextWrapping = TextWrapping.Wrap };
    private readonly Button _use = new() { Content = "Use this match", Height = 40, Padding = new Thickness(22, 0), VerticalContentAlignment = VerticalAlignment.Center, IsEnabled = false };
    private IReadOnlyList<MetadataMatch> _found = [];

    public MatchWindow(string gameName, Func<string, Task<IReadOnlyList<MetadataMatch>>> search)
    {
        _search = search;
        Title = "Match game";
        Width = 520;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.Parse("#121213"));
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
        _use.Click += (_, _) => Close(_results.SelectedIndex >= 0 ? _found[_results.SelectedIndex] : null);
        _results.SelectionChanged += (_, _) => _use.IsEnabled = _results.SelectedIndex >= 0;
        _results.DoubleTapped += (_, _) =>
        {
            if (_results.SelectedIndex >= 0)
            {
                Close(_found[_results.SelectedIndex]);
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

    private async Task RunSearchAsync()
    {
        var text = _query.Text?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        _status.Text = "Searching…";
        try
        {
            _found = await _search(text);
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
