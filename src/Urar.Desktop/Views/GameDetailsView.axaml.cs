using Avalonia.Controls;
using Avalonia.Interactivity;
using Urar.Desktop.ViewModels;

namespace Urar.Desktop.Views;

public partial class GameDetailsView : UserControl
{
    public GameDetailsView() => InitializeComponent();

    private void OnEditMetadataClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is GameDetailsViewModel vm)
        {
            vm.EditCommand.Execute(null);
        }
    }
}
