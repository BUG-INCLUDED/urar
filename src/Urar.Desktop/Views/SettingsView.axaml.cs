using Avalonia.Controls;
using Avalonia.Interactivity;
using Urar.Desktop.ViewModels;

namespace Urar.Desktop.Views;

public partial class SettingsView : UserControl
{
    public SettingsView() => InitializeComponent();

    private void OnThemeClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ThemeChoiceViewModel choice } && DataContext is SettingsViewModel vm)
        {
            vm.SelectThemeCommand.Execute(choice);
        }
    }
}
