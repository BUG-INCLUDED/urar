using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Urar.Desktop.ViewModels;

namespace Urar.Desktop.Views;

public partial class LibraryView : UserControl
{
    public LibraryView() => InitializeComponent();

    private void OnScrimPressed(object? sender, PointerPressedEventArgs e) => CloseQuickView();

    private void OnCloseQuickViewClick(object? sender, RoutedEventArgs e) => CloseQuickView();

    private void OnQuickMoreClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control button && DataContext is LibraryViewModel { SelectedDetails: { } details })
        {
            GameMenu.Open(button, details.IsHidden, details.RunAsync);
        }
    }

    private void OnCardContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (e.Source is Control source && source.DataContext is GameCardViewModel card && DataContext is LibraryViewModel vm)
        {
            e.Handled = true;
            GameMenu.Open(source, card.IsHidden, action => vm.RunGameActionAsync(card.Id, action));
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
