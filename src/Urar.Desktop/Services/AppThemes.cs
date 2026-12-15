using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace Urar.Desktop.Services;

/// <summary>One colour theme: the nine greys the whole interface is drawn with, plus the error colours.</summary>
public sealed record ThemePalette(
    string Id, string Name, bool IsLight,
    string Bg, string Sidebar, string Surface1, string Surface2, string Surface3, string Line,
    string Text, string Text2, string Text3,
    string PrimaryHover, string ErrorBg, string ErrorLine, string ErrorText);

/// <summary>The themes URAR ships with, and how one is switched on while the app runs.</summary>
public static class AppThemes
{
    public static readonly ThemePalette Carbon = new("carbon", "Carbon", false,
        "#0B0B0C", "#0F0F10", "#121213", "#1A1A1C", "#232326", "#2C2C30",
        "#F4F4F5", "#B4B4BA", "#8A8A92",
        "#DADADE", "#2A1512", "#5C2B22", "#E98468");

    public static readonly ThemePalette PitchOled = new("oled", "Pitch OLED", false,
        "#000000", "#000000", "#080808", "#111111", "#1B1B1B", "#262626",
        "#FFFFFF", "#BDBDBD", "#8C8C8C",
        "#D6D6D6", "#220F0C", "#552720", "#EE8B70");

    public static readonly ThemePalette Graphite = new("graphite", "Graphite", false,
        "#1C1D21", "#18191C", "#222328", "#2B2C32", "#35363D", "#41434A",
        "#ECECEF", "#B9BAC1", "#93949C",
        "#D0D0D6", "#33201D", "#693A32", "#EE9279");

    /// <summary>A warm paper white instead of pure white: less glare, and cards still stand out as true white.</summary>
    public static readonly ThemePalette Light = new("light", "Light", true,
        "#F3F2EE", "#E8E7E1", "#FFFFFF", "#F0EFEA", "#DEDDD6", "#C4C3BB",
        "#141416", "#383840", "#55555E",
        "#34343A", "#FBE9E4", "#E4B4A8", "#B13A1E");

    public static IReadOnlyList<ThemePalette> All { get; } = [Carbon, PitchOled, Graphite, Light];

    public static ThemePalette Current { get; private set; } = Carbon;

    public static ThemePalette Find(string? id) => All.FirstOrDefault(t => t.Id == id) ?? Carbon;

    /// <summary>Switches every colour of the running app. Brushes change in place, so open pages update at once.</summary>
    public static void Apply(string? id)
    {
        var theme = Find(id);
        Current = theme;
        if (Avalonia.Application.Current is not { } app)
        {
            return;
        }

        app.RequestedThemeVariant = theme.IsLight ? ThemeVariant.Light : ThemeVariant.Dark;
        Set(app, "BgBrush", theme.Bg);
        Set(app, "SidebarBrush", theme.Sidebar);
        Set(app, "Surface1Brush", theme.Surface1);
        Set(app, "Surface2Brush", theme.Surface2);
        Set(app, "Surface3Brush", theme.Surface3);
        Set(app, "LineBrush", theme.Line);
        Set(app, "TextBrush", theme.Text);
        Set(app, "Text2Brush", theme.Text2);
        Set(app, "Text3Brush", theme.Text3);
        Set(app, "PrimaryHoverBrush", theme.PrimaryHover);
        Set(app, "ErrorBgBrush", theme.ErrorBg);
        Set(app, "ErrorLineBrush", theme.ErrorLine);
        Set(app, "ErrorTextBrush", theme.ErrorText);

        // The stock controls (text boxes, drop-downs) read their colours from the theme too, so they follow it.
        foreach (var key in new[] { "TextControlPlaceholderForeground", "TextControlPlaceholderForegroundPointerOver", "TextControlPlaceholderForegroundFocused" })
        {
            Set(app, key, theme.Text3);
        }

        foreach (var key in new[] { "TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused", "ComboBoxBackground", "ComboBoxDropDownBackground" })
        {
            Set(app, key, theme.Surface1);
        }

        Set(app, "ComboBoxBackgroundPointerOver", theme.Surface2);
        Set(app, "ComboBoxBackgroundPressed", theme.Surface2);
        foreach (var key in new[] { "TextControlBorderBrush", "TextControlBorderBrushPointerOver", "ComboBoxBorderBrush", "ComboBoxBorderBrushPointerOver", "ComboBoxDropDownBorderBrush" })
        {
            Set(app, key, theme.Line);
        }

        Set(app, "TextControlBorderBrushFocused", theme.Text3);
    }

    private static void Set(Avalonia.Application app, string key, string hex)
    {
        var color = Color.Parse(hex);
        if (app.Resources.TryGetValue(key, out var existing) && existing is SolidColorBrush brush)
        {
            brush.Color = color;
        }
        else
        {
            app.Resources[key] = new SolidColorBrush(color);
        }
    }

    /// <summary>
    /// Six tame, dusty colours (slate blue, sage, sand, rose, teal, mauve). Each has a deeper twin for the Light theme.
    /// A colour is only used for one kind of thing on a page, so it always means the same.
    /// </summary>
    public static IBrush[] ChartColors()
    {
        string[] dark = ["#7C93B5", "#86A58A", "#C2A878", "#B58590", "#6FA3A0", "#9A8AB5"];
        string[] light = ["#4F6A91", "#5B8060", "#8F7340", "#8F5A66", "#3F7C79", "#6E5C8F"];
        return (Current.IsLight ? light : dark).Select(h => (IBrush)new SolidColorBrush(Color.Parse(h))).ToArray();
    }

    /// <summary>The grey for "Other" in the chart, which is no one genre.</summary>
    public static IBrush OtherColor() => new SolidColorBrush(Color.Parse(Current.IsLight ? "#A4A4AB" : "#5E5E5E"));
}
