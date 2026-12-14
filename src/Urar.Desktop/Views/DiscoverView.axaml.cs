using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Urar.Desktop.ViewModels;

namespace Urar.Desktop.Views;

public partial class DiscoverView : UserControl
{
    public DiscoverView() => InitializeComponent();

    private void OnScrimPressed(object? sender, PointerPressedEventArgs e) => Close();

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void OnHideDlcClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is DiscoverViewModel vm)
        {
            vm.Rearrange();
        }
    }

    private void Close()
    {
        if (DataContext is DiscoverViewModel vm)
        {
            vm.CloseDetailsCommand.Execute(null);
        }
    }
}
