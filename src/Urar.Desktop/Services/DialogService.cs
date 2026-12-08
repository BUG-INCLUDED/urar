using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;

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
