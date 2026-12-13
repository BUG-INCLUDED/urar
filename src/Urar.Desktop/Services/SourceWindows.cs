using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Urar.Application.Metadata;
using Urar.Domain.Games;

namespace Urar.Desktop.Services;

internal static class WindowParts
{
    public static readonly IBrush Grey = new SolidColorBrush(Color.Parse("#8A8A92"));
    public static readonly IBrush Red = new SolidColorBrush(Color.Parse("#E98468"));
    public static readonly IBrush Line = new SolidColorBrush(Color.Parse("#2A2A2E"));
    public static readonly IBrush Panel = new SolidColorBrush(Color.Parse("#19191B"));
    public static readonly IBrush Chosen = new SolidColorBrush(Color.Parse("#E8E8EA"));
    public static readonly IBrush Page = new SolidColorBrush(Color.Parse("#121213"));

    public static TextBlock Muted(string text, double size = 12) =>
        new() { Text = text, FontSize = size, Foreground = Grey, TextWrapping = TextWrapping.Wrap };

    public static Button Action(string text)
    {
        var b = new Button { Content = text, Height = 36, Padding = new Thickness(16, 0), VerticalContentAlignment = VerticalAlignment.Center };
        return b;
    }
}

/// <summary>Which sources are switched on, and which one wins each field.</summary>
internal sealed class SourcesWindow : Window
{
    private static readonly string[] PresetIds = [MetadataPreferences.Best, MetadataPreferences.PreferSteam, MetadataPreferences.PreferIgdb, MetadataPreferences.Custom];

    private readonly MetadataProviderCatalog _catalog;
    private readonly Dictionary<string, CheckBox> _boxes = [];
    private readonly ComboBox _preset = new() { MinWidth = 260 };
    private readonly StackPanel _custom = new() { Spacing = 8 };
    private readonly Dictionary<string, ComboBox> _fieldBoxes = [];
    private readonly TextBlock _status = WindowParts.Muted(string.Empty);

    public SourcesWindow(MetadataProviderCatalog catalog)
    {
        _catalog = catalog;
        Title = "Information sources";
        Width = 560;
        SizeToContent = SizeToContent.Height;
        MaxHeight = 760;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = WindowParts.Page;
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;

        var prefs = catalog.Preferences;
        var enabledNow = catalog.Enabled.Select(p => p.Id).ToHashSet();

        var list = new StackPanel { Spacing = 6 };
        foreach (var p in catalog.All)
        {
            var locked = p.NeedsKey && !p.IsConfigured;
            var box = new CheckBox
            {
                Content = locked ? $"{p.Name} (add your key in Settings first)" : $"{p.Name}{(p.NeedsKey ? " (your key)" : " (no key needed)")}",
                IsChecked = enabledNow.Contains(p.Id) && !locked,
                IsEnabled = !locked,
            };
            _boxes[p.Id] = box;
            list.Children.Add(box);
        }

        _preset.ItemsSource = new[] { "Best quality (recommended)", "Prefer Steam", "Prefer IGDB", "Custom, per field" };
        _preset.SelectedIndex = Math.Max(0, Array.IndexOf(PresetIds, prefs.Preset));
        _preset.SelectionChanged += (_, _) => _custom.IsVisible = _preset.SelectedIndex == 3;

        _custom.IsVisible = _preset.SelectedIndex == 3;
        var choices = new List<string> { "Automatic" };
        choices.AddRange(catalog.All.Select(p => p.Name));
        foreach (var (field, label) in MetadataMerger.Fields)
        {
            var combo = new ComboBox { ItemsSource = choices, MinWidth = 180 };
            var chosen = prefs.Preferred.GetValueOrDefault(field);
            var index = chosen is null ? 0 : catalog.All.ToList().FindIndex(p => p.Id == chosen) + 1;
            combo.SelectedIndex = Math.Max(0, index);
            _fieldBoxes[field] = combo;

            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("140,*") };
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(combo, 1);
            row.Children.Add(combo);
            _custom.Children.Add(row);
        }

        var automatic = WindowParts.Action("Use automatic");
        automatic.Click += (_, _) =>
        {
            _catalog.SavePreferences(new MetadataPreferences());
            Close(true);
        };
        var chain = string.Join(", then ", catalog.AutomaticChain.Select(p => p.Name));
        var autoNote = WindowParts.Muted(catalog.IsAutomatic
            ? $"Automatic is on: URAR asks {chain}, moving to the next one only when a source does not know the game or cannot be reached."
            : $"Automatic would ask {chain}. Press Use automatic to go back to it.");

        var save = WindowParts.Action("Save");
        save.Classes.Add("primary");
        save.Click += (_, _) => Save();
        var cancel = WindowParts.Action("Cancel");
        cancel.Click += (_, _) => Close(false);

        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(24),
                Spacing = 14,
                Children =
                {
                    new TextBlock { Text = "Information sources", FontSize = 22, FontWeight = FontWeight.Bold },
                    autoNote,
                    WindowParts.Muted("Every game is looked up at each source you switch on. With one source on, only that one is asked. With several on, URAR asks them all and picks each detail from the best one."),
                    list,
                    WindowParts.Muted("Which source wins each detail"),
                    _preset,
                    _custom,
                    _status,
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { save, automatic, cancel } },
                },
            },
        };
    }

    private void Save()
    {
        var enabled = _boxes.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToList();
        if (enabled.Count == 0)
        {
            _status.Text = "Switch on at least one source.";
            _status.Foreground = WindowParts.Red;
            return;
        }

        var prefs = new MetadataPreferences
        {
            EnabledSources = enabled,
            Preset = PresetIds[Math.Max(0, _preset.SelectedIndex)],
        };
        var all = _catalog.All.ToList();
        foreach (var (field, combo) in _fieldBoxes)
        {
            if (combo.SelectedIndex > 0)
            {
                prefs.Preferred[field] = all[combo.SelectedIndex - 1].Id;
            }
        }

        _catalog.SavePreferences(prefs);
        Close(true);
    }
}

/// <summary>What each source said about one game, side by side. Pick one per detail.</summary>
internal sealed class InformationWindow : Window
{
    private static readonly HttpClient Http = CreateHttp();

    private readonly MetadataService _service;
    private readonly Guid _gameId;
    private readonly StackPanel _body = new() { Spacing = 14, Margin = new Thickness(24) };
    private readonly TextBlock _status = WindowParts.Muted(string.Empty);

    public InformationWindow(MetadataService service, Guid gameId)
    {
        _service = service;
        _gameId = gameId;
        Title = "Game information";
        Width = 760;
        Height = 700;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = WindowParts.Page;
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
        Content = new ScrollViewer { Content = _body };
        Opened += async (_, _) => await ReloadAsync();
    }

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("URAR (game library; open source)");
        return http;
    }

    private async Task ReloadAsync()
    {
        GameInformation? info;
        try
        {
            info = await _service.GetInformationAsync(_gameId);
        }
        catch (Exception ex) when (ex is MetadataException or InvalidOperationException)
        {
            Say(ex.Message, true);
            return;
        }

        _body.Children.Clear();
        if (info is null)
        {
            _body.Children.Add(WindowParts.Muted("That game is no longer in your library."));
            return;
        }

        var refresh = WindowParts.Action("Ask the sources again");
        refresh.Click += async (_, _) =>
        {
            refresh.IsEnabled = false;
            Say("Asking the sources…", false);
            try
            {
                await _service.RefreshGameAsync(_gameId);
                Say(string.Empty, false);
            }
            catch (MetadataException ex)
            {
                Say(ex.Message, true);
            }

            await ReloadAsync();
        };

        _body.Children.Add(new TextBlock { Text = info.GameName, FontSize = 22, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap });
        var summary = string.Join(", ", info.Sources.Select(s => s.Answered ? $"{s.Name} answered" : $"{s.Name} has nothing yet"));
        _body.Children.Add(WindowParts.Muted(summary + ". Pick a source for any detail. A detail you edited by hand shows as locked."));
        _body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { refresh } });
        _body.Children.Add(_status);

        foreach (var field in info.Fields)
        {
            _body.Children.Add(FieldRow(field));
        }

        foreach (var group in info.Artwork)
        {
            _body.Children.Add(ArtworkRow(group));
        }
    }

    private Control FieldRow(FieldInformation field)
    {
        var rows = new StackPanel { Spacing = 4 };
        var heading = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        heading.Children.Add(new TextBlock { Text = field.Label, FontWeight = FontWeight.SemiBold });
        heading.Children.Add(WindowParts.Muted(SourceNote(field.Locked, field.CurrentSourceId, field.PinnedSourceId)));
        if (field.Locked || field.PinnedSourceId is not null)
        {
            var reset = new Button { Content = "Reset to automatic", Padding = new Thickness(10, 0), Height = 26, FontSize = 12 };
            reset.Click += async (_, _) => await RunAsync(() => _service.ResetFieldAsync(_gameId, field.Field));
            heading.Children.Add(reset);
        }

        rows.Children.Add(heading);
        if (field.Values.Count == 0)
        {
            rows.Children.Add(WindowParts.Muted("No source has this."));
        }

        var selected = field.Locked ? null : field.PinnedSourceId ?? field.CurrentSourceId;
        foreach (var value in field.Values)
        {
            var radio = new RadioButton
            {
                GroupName = field.Field,
                IsChecked = value.SourceId == selected,
                Content = new TextBlock { Text = $"{value.SourceName}: {Shorten(value.Text)}", TextWrapping = TextWrapping.Wrap, MaxWidth = 640 },
            };
            radio.Click += async (_, _) => await RunAsync(() => _service.PinAsync(_gameId, field.Field, value.SourceId));
            rows.Children.Add(radio);
        }

        return new Border { Background = WindowParts.Panel, BorderBrush = WindowParts.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(14), Child = rows };
    }

    private Control ArtworkRow(ArtworkGroup group)
    {
        var rows = new StackPanel { Spacing = 8 };
        var heading = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        heading.Children.Add(new TextBlock { Text = group.Label, FontWeight = FontWeight.SemiBold });
        heading.Children.Add(WindowParts.Muted(SourceNote(group.Locked, group.CurrentSourceId, group.PinnedSourceId)));
        if (group.Locked || group.PinnedSourceId is not null)
        {
            var reset = new Button { Content = "Reset to automatic", Padding = new Thickness(10, 0), Height = 26, FontSize = 12 };
            reset.Click += async (_, _) => await RunAsync(() => _service.ResetFieldAsync(_gameId, group.Field));
            heading.Children.Add(reset);
        }

        rows.Children.Add(heading);
        if (group.Options.Count == 0)
        {
            rows.Children.Add(WindowParts.Muted("No source has pictures for this."));
        }

        var selected = group.Locked ? null : group.PinnedSourceId ?? group.CurrentSourceId;
        var tall = group.Field == Game.Fields.Cover;
        var height = tall ? 150.0 : group.Field == Game.Fields.Logo ? 60.0 : 90.0;
        foreach (var option in group.Options)
        {
            var strip = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var url in option.Urls)
            {
                var image = new Image { Height = height, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 6, 6) };
                strip.Children.Add(image);
                _ = LoadAsync(image, url);
            }

            var card = new Border
            {
                BorderThickness = new Thickness(2),
                BorderBrush = option.SourceId == selected ? WindowParts.Chosen : WindowParts.Line,
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8),
                Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
                Child = new StackPanel { Spacing = 6, Children = { WindowParts.Muted(option.SourceName), strip } },
            };
            card.PointerPressed += async (_, _) => await RunAsync(() => _service.PinAsync(_gameId, group.Field, option.SourceId));
            rows.Children.Add(card);
        }

        return new Border { Background = WindowParts.Panel, BorderBrush = WindowParts.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(14), Child = rows };
    }

    private async Task RunAsync(Func<Task> action)
    {
        try
        {
            Say("Saving…", false);
            await action();
            Say(string.Empty, false);
        }
        catch (MetadataException ex)
        {
            Say(ex.Message, true);
        }

        await ReloadAsync();
    }

    private static async Task LoadAsync(Image target, string url)
    {
        try
        {
            var bytes = await Http.GetByteArrayAsync(url);
            target.Source = new Bitmap(new MemoryStream(bytes));
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException or ArgumentException)
        {
            // A thumbnail that will not load is just left empty.
        }
    }

    private string SourceNote(bool locked, string? current, string? pinned) =>
        locked ? "edited by you" : pinned is not null ? $"you chose {pinned}" : current is not null ? $"automatic, from {current}" : string.Empty;

    private static string Shorten(string text) => text.Length > 260 ? text[..260] + "…" : text;

    private void Say(string text, bool error)
    {
        _status.Text = text;
        _status.Foreground = error ? WindowParts.Red : WindowParts.Grey;
    }
}
