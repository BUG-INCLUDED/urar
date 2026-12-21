using Avalonia.Controls;
using Avalonia.Interactivity;
using Urar.Desktop.ViewModels;

namespace Urar.Desktop.Views;

public partial class GameDetailsView : UserControl
{
    public GameDetailsView() => InitializeComponent();

    private void OnMoreClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control button && DataContext is GameDetailsViewModel vm)
        {
            GameMenu.Open(button, vm.IsHidden, vm.IsFinished, vm.IsRemoved, vm.RunAsync);
        }
    }
}
