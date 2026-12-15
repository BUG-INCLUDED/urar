using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Urar.Data;

namespace Urar.Desktop.Services;

/// <summary>
/// The friendly error window. Built in code with fixed colours so it still works when the rest of the interface
/// could not start. Nothing is sent anywhere; the person can open the log or copy the details themselves.
/// </summary>
internal sealed class CrashWindow : Window
{
    public CrashWindow(CrashReport report)
    {
        Title = "URAR";
        Width = 600;
        Height = 460;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new SolidColorBrush(Color.Parse("#141414"));

        var text = new SolidColorBrush(Color.Parse("#EDEDED"));
        var muted = new SolidColorBrush(Color.Parse("#A0A0A0"));

        var details = new TextBox
        {
            Text = report.Details,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Consolas, Cascadia Mono, monospace"),
            FontSize = TypeScale.Caption,
            Background = new SolidColorBrush(Color.Parse("#1C1C1C")),
            Foreground = muted,
            Height = 190,
        };

        var openLog = new Button { Content = "Open log folder" };
        openLog.Click += (_, _) => OpenFolder(AppLog.DefaultDirectory);
        var copy = new Button { Content = "Copy details" };
        copy.Click += async (_, _) =>
        {
            if (Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(report.Details);
            }
        };
        var close = new Button { Content = report.IsFatal ? "Close URAR" : "Continue" };
        close.Click += (_, _) => Close();

        Content = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = report.Title, FontSize = TypeScale.Title, FontWeight = FontWeight.Bold, Foreground = text },
                new TextBlock { Text = report.Message, TextWrapping = TextWrapping.Wrap, Foreground = text },
                new TextBlock
                {
                    Text = "Nothing is sent anywhere. The details below are only for you, or for a bug report if you choose to make one.",
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = muted,
                    FontSize = TypeScale.Caption,
                },
                details,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { openLog, copy, close },
                },
            },
        };
    }

    private static void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLog.Warn("Could not open the log folder", ex);
        }
    }
}
