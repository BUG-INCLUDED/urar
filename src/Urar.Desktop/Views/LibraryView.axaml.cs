using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Urar.Desktop.ViewModels;

namespace Urar.Desktop.Views;

public partial class LibraryView : UserControl
{
    public LibraryView() => InitializeComponent();

    private void OnScrimPressed(object? sender, PointerPressedEventArgs e) => CloseQuickView();

    private void OnScrimPressedButton(object? sender, RoutedEventArgs e) => CloseQuickView();

    private void OnQuickDetailsClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is LibraryViewModel vm)
        {
            vm.OpenFullDetailsCommand.Execute(null);
        }
    }

    private void CloseQuickView()
    {
        if (DataContext is LibraryViewModel vm)
        {
            vm.CloseQuickViewCommand.Execute(null);
        }
    }
}
